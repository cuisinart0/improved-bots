using System;
using System.Collections.Generic;
using Barotrauma;
using Barotrauma.Items.Components;
using ImprovedBots.Common;
using ImprovedBots.Core.AutoRefillReactor;
using ImprovedBots.Loadout;

namespace ImprovedBots.AutoRefillReactor;

/// <summary>
/// AI objective that sends an unassigned bot to fetch a fuel rod, remove empty rods
/// from a powered-on reactor if needed, and insert the fresh fuel rod.
/// </summary>
public sealed class AutoRefillReactorObjective : AIObjective
{
    public override Identifier Identifier { get; set; } = "improvedbots.autorefillreactor".ToIdentifier();
    public override bool ForceRun => true;
    public override bool AllowMultipleInstances => false;
    protected override bool AllowOutsideSubmarine => false;
    protected override bool AllowInFriendlySubs => true;
    protected override bool RequireOneHandAvailable => true;

    /// <summary>
    /// Below <see cref="AIObjectiveManager.LowestOrderPriority"/> (50f) and emergencies,
    /// above idle/loadout/auto-build.
    /// </summary>
    public const float RefillPriority = 45f;

    private const double RenewIntervalSeconds = 5.0;

    private readonly ReactorBase _reactor;
    private readonly ItemContainer _reactorContainer;
    private Item? _fuelRod;
    private bool _holdingReactorReservation;
    private bool _holdingFuelRodReservation;
    private double _nextRenewTime;

    private AIObjectiveGetItem? _getItemObjective;
    private AIObjectiveGoTo? _goToObjective;
    private readonly List<Item> _emptyRodsBuffer = new();

    public ReactorBase Reactor => _reactor;
    public Item? FuelRod => _fuelRod;

    public AutoRefillReactorObjective(
        Character character,
        AIObjectiveManager objectiveManager,
        ReactorBase reactor,
        ItemContainer reactorContainer,
        Item? fuelRod,
        bool holdingReactorReservation,
        bool holdingFuelRodReservation,
        float priorityModifier = 1f)
        : base(character, objectiveManager, priorityModifier)
    {
        AbandonIfDisallowed = false;
        _reactor = reactor;
        _reactorContainer = reactorContainer;
        _fuelRod = fuelRod;
        _holdingReactorReservation = holdingReactorReservation;
        _holdingFuelRodReservation = holdingFuelRodReservation;
    }

    protected override float GetPriority()
    {
        if (!AutoRefillReactorSettings.Enabled || !IsAllowed)
        {
            return 0f;
        }

        if (character == null || character.Removed || character.IsDead || !character.IsBot ||
            character.IsUnconscious || character.BothHandsDisabled)
        {
            return 0f;
        }

        var reactorItem = _reactor?.Item;
        if (reactorItem == null || reactorItem.Removed || !_reactor!.PowerOn || reactorItem.Condition <= 0f)
        {
            return 0f;
        }

        if (HullSafetyHelpers.IsHullUnsafeForBot(reactorItem.CurrentHull, character))
        {
            return 0f;
        }

        return RefillPriority;
    }

    protected override void Act(float deltaTime)
    {
        double now = Timing.TotalTimeUnpaused;
        if (now >= _nextRenewTime)
        {
            _nextRenewTime = now + RenewIntervalSeconds;
            if (_holdingReactorReservation && _reactor?.Item != null && !_reactor.Item.Removed)
            {
                AutoRefillReactorCoordinator.ReactorReservations.Renew(
                    _reactor.Item.ID,
                    character.ID,
                    now,
                    AutoRefillReactorConfig.ReservationTtlSeconds);
            }
            if (_holdingFuelRodReservation && _fuelRod != null && !_fuelRod.Removed)
            {
                LoadoutCoordinator.Reservations.Renew(
                    _fuelRod.ID,
                    character.ID,
                    now,
                    AutoRefillReactorConfig.ReservationTtlSeconds);
            }
        }

        var reactorItem = _reactor?.Item;
        if (reactorItem == null || reactorItem.Removed || _reactorContainer?.Inventory == null)
        {
            AbandonAndRelease();
            return;
        }

        // If the reactor was already refilled by a player or another bot, store any carried rod and finish.
        if (!AutoRefillReactorCoordinator.DoesReactorNeedRefill(_reactor!))
        {
            if (_fuelRod != null && !_fuelRod.Removed && IsInBotInventory(_fuelRod))
            {
                (character.AIController as HumanAIController)?.StoreItem(_fuelRod);
            }
            CompleteAndRelease();
            return;
        }

        // Validate current fuel rod reservation and usability.
        if (!IsFuelRodStillValid(_fuelRod, now))
        {
            ReleaseFuelRodReservation();
            _getItemObjective = null;
            subObjectives.Clear();

            if (!AutoRefillReactorCoordinator.TryAcquireFuelRodForBot(character, _reactor!, out _fuelRod))
            {
                AbandonAndRelease();
                return;
            }
            _holdingFuelRodReservation = true;
        }

        // Step 1: Fetch the fuel rod into our inventory if not already carrying it.
        if (!IsInBotInventory(_fuelRod!))
        {
            TryAddSubObjective(ref _getItemObjective, () => new AIObjectiveGetItem(
                character,
                _fuelRod!,
                objectiveManager,
                equip: false)
            {
                AllowStealing = false,
                TakeWholeStack = false
            },
            onCompleted: () =>
            {
                RemoveSubObjective(ref _getItemObjective);
            },
            onAbandon: () =>
            {
                RemoveSubObjective(ref _getItemObjective);
                ReleaseFuelRodReservation();
                _fuelRod = null;
                AbandonAndRelease();
            });
            return;
        }

        // Step 2: Walk to the reactor if not yet in interaction range.
        if (!character.CanInteractWith(reactorItem))
        {
            TryAddSubObjective(ref _goToObjective, () => new AIObjectiveGoTo(
                reactorItem,
                character,
                objectiveManager)
            {
                CloseEnough = 80f,
                AllowGoingOutside = false
            },
            onCompleted: () =>
            {
                RemoveSubObjective(ref _goToObjective);
            },
            onAbandon: () =>
            {
                RemoveSubObjective(ref _goToObjective);
                AbandonAndRelease();
            });
            return;
        }

        // Step 3: Remove any empty rods from the reactor and insert the fresh rod.
        RemoveEmptyRodsFromReactor();

        bool inserted = _reactorContainer.Inventory.TryPutItem(_fuelRod!, user: character);
        if (inserted)
        {
            CompleteAndRelease();
        }
        else
        {
            AbandonAndRelease();
        }
    }

    private void RemoveEmptyRodsFromReactor()
    {
        var inv = _reactorContainer.Inventory;
        if (inv == null) { return; }

        _emptyRodsBuffer.Clear();
        foreach (var item in inv.AllItemsMod)
        {
            if (item != null && !item.Removed && item.Condition <= 0f)
            {
                _emptyRodsBuffer.Add(item);
            }
        }

        var hai = character.AIController as HumanAIController;
        for (int i = 0; i < _emptyRodsBuffer.Count; i++)
        {
            var emptyRod = _emptyRodsBuffer[i];
            if (emptyRod.Removed) { continue; }
            emptyRod.Drop(character);
            hai?.StoreItem(emptyRod);
        }
        _emptyRodsBuffer.Clear();
    }

    private bool IsInBotInventory(Item item) =>
        character.Inventory != null && item.GetRootInventoryOwner() == character;

    private bool IsFuelRodStillValid(Item? rod, double now)
    {
        if (rod == null || rod.Removed) { return false; }
        if (rod.ConditionPercentage < AutoRefillReactorConfig.MinReplacementRodConditionPercent) { return false; }

        Entity? rootOwner = rod.GetRootInventoryOwner();
        if (rootOwner is Character ownerChar && ownerChar != character) { return false; }
        if (rod.Container?.GetComponent<ReactorBase>() != null) { return false; }
        if (LoadoutCoordinator.Reservations.IsReservedByOther(rod.ID, character.ID, now)) { return false; }

        return true;
    }

    private void CompleteAndRelease()
    {
        ReleaseReservations();
        IsCompleted = true;
    }

    private void AbandonAndRelease()
    {
        ReleaseReservations();
        Abandon = true;
    }

    public void CancelAndRelease()
    {
        ReleaseReservations();
        subObjectives.Clear();
        _getItemObjective = null;
        _goToObjective = null;
        Abandon = true;
    }

    protected override void OnCompleted()
    {
        base.OnCompleted();
        ReleaseReservations();
    }

    protected override void OnAbandon()
    {
        base.OnAbandon();
        ReleaseReservations();
    }

    public override void Reset()
    {
        base.Reset();
        ReleaseReservations();
    }

    private void ReleaseReservations()
    {
        ReleaseFuelRodReservation();
        ReleaseReactorReservation();
    }

    private void ReleaseReactorReservation()
    {
        if (_holdingReactorReservation && _reactor?.Item != null)
        {
            AutoRefillReactorCoordinator.ReactorReservations.Release(_reactor.Item.ID, character.ID);
        }
        _holdingReactorReservation = false;
    }

    private void ReleaseFuelRodReservation()
    {
        if (_holdingFuelRodReservation && _fuelRod != null)
        {
            LoadoutCoordinator.Reservations.Release(_fuelRod.ID, character.ID);
        }
        _holdingFuelRodReservation = false;
    }

    protected override bool CheckObjectiveState() => IsCompleted;
}
