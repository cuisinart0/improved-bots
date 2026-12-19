using System;
using System.Collections.Generic;
using System.Linq;
using ImprovedBots.Common;
using ImprovedBots.Core.LootCorpses;
using ImprovedBots.Core.Looting;
using ImprovedBots.Core.Spatial;
using ImprovedBots.Loadout;
using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics;
using Microsoft.Xna.Framework;

namespace ImprovedBots.LootCorpses;

/// <summary>
/// AI objective driving the Loot Corpses mission: outbound navigation to corpses,
/// 3-tier stack-preferring looting, safe return to sub, dry-hull diving suit stowing,
/// and dropping tracked loot on the floor.
/// </summary>
public sealed class LootCorpsesObjective : AIObjective
{
    private const float RecheckIntervalSeconds = 1.0f;
    private const float StuckTimeoutSeconds = 12.0f;
    private const float StuckProgressThreshold = 40.0f;
    private const int MaxCorpseGoToAttempts = 3;
    private const int MaxDryHullAttempts = 3;
    private const float GrabScooterTimeoutSeconds = 15f;
    private const float ReturnScooterTimeoutSeconds = 20f;
    private const int MaxReturnScooterAttempts = 2;

    public override Identifier Identifier { get; set; } = "improvedbots.lootcorpses".ToIdentifier();
    public override bool ForceRun => true;
    public override bool AllowMultipleInstances => false;
    protected override bool AllowOutsideSubmarine => true;
    protected override bool AllowInAnySub => true;

    public override bool KeepDivingGearOn => Phase is
        LootCorpsesPhase.SelectingCorpse or
        LootCorpsesPhase.GoingToCorpse or
        LootCorpsesPhase.LootingCorpse or
        LootCorpsesPhase.ReturningToSub or
        LootCorpsesPhase.MovingToDryHull or
        LootCorpsesPhase.StowingDivingSuit;

    public bool IsOutsideLootingPhase => Phase is
        LootCorpsesPhase.SelectingCorpse or
        LootCorpsesPhase.GoingToCorpse or
        LootCorpsesPhase.LootingCorpse or
        LootCorpsesPhase.ReturningToSub;

    public LootCorpsesPhase Phase { get; private set; } = LootCorpsesPhase.GrabbingScooter;
    public string LastTransitionReason { get; private set; } = string.Empty;

    private Submarine? _homeSub;
    private readonly Character? _issuer;
    private Character? _targetCorpse;
    private readonly HashSet<ushort> _lootedItemIds = new();
    private readonly HashSet<ushort> _skippedCorpseIds = new();
    private readonly Dictionary<ushort, int> _corpseAttempts = new();
    private readonly HashSet<Submarine> _allowedSubsBuffer = new();

    private Item? _borrowedScooter;
    private Item? _scooterOriginContainer;
    private Submarine? _scooterOriginSubmarine;
    private Hull? _scooterOriginHull;
    private Vector2 _scooterOriginLocalPos;
    private bool _scooterAttempted;
    private bool _holdingScooterReservation;

    private AIObjectiveGetItem? _getScooterObjective;
    private AIObjectiveGoTo? _goToObjective;
    private AIObjective? _returnObjective;
    private AIObjectiveMoveItem? _stowSuitObjective;
    private AIObjectiveMoveItem? _returnScooterMoveObjective;
    private AIObjectiveGoTo? _returnScooterGoToObjective;

    private float _recheckTimer;
    private float _stuckTimer;
    private float _retryGoToCooldown;
    private float _scooterPhaseTimer;
    private int _dryHullAttempts;
    private int _returnScooterAttempts;
    private Vector2 _lastProgressPos;
    private bool _selectedCorpseOnArrival;
    private bool _usingOutsideDirectSwim;
    private bool _navigatingClearanceWaypoint;
    private Vector2 _activeClearancePos;

    private void TransitionTo(LootCorpsesPhase next, string reason)
    {
        if (next != LootCorpsesPhase.GoingToCorpse)
        {
            _navigatingClearanceWaypoint = false;
        }
        LastTransitionReason = reason;
        Phase = next;
    }

    public LootCorpsesObjective(
        Character character,
        Character? issuer,
        Submarine? homeSub,
        AIObjectiveManager objectiveManager,
        float priorityModifier = 1f)
        : base(character, objectiveManager, priorityModifier)
    {
        _issuer = issuer;
        _homeSub = homeSub;
        _lastProgressPos = character.WorldPosition;
        AbandonIfDisallowed = false;
        AbandonWhenCannotCompleteSubObjectives = false;
    }

    protected override float GetPriority()
    {
        if (!IsAllowed ||
            Phase is LootCorpsesPhase.Completed or LootCorpsesPhase.Aborted ||
            character.Removed ||
            character.IsDead ||
            character.IsPlayer)
        {
            return 0f;
        }

        return AIObjectiveManager.HighestOrderPriority + 1f;
    }

    protected override bool CheckObjectiveState() =>
        Phase is LootCorpsesPhase.Completed or LootCorpsesPhase.Aborted;

    public void Recall()
    {
        if (Phase is LootCorpsesPhase.Completed or LootCorpsesPhase.Aborted)
        {
            return;
        }

        ReleaseCurrentCorpseReservation();
        ReleaseScooterReservation();
        RemoveSubObjective(ref _getScooterObjective);
        RemoveSubObjective(ref _goToObjective);
        _targetCorpse = null;

        if (Phase is LootCorpsesPhase.ReturningToSub or
            LootCorpsesPhase.MovingToDryHull or
            LootCorpsesPhase.StowingDivingSuit or
            LootCorpsesPhase.DroppingLoot or
            LootCorpsesPhase.ReturningScooter)
        {
            return;
        }

        character.Speak(
            Localization.Get("improvedbots.lootcorpses.chat.recalled", "Returning to the sub."),
            identifier: "improvedbots.lootcorpses.recalled".ToIdentifier(),
            minDurationBetweenSimilar: 3f);

        _homeSub ??= LootCorpsesHelpers.ResolveHomeSub(character, out _);
        if (character.CurrentHull != null && _homeSub != null && character.Submarine == _homeSub)
        {
            if (_lootedItemIds.Count > 0 ||
                LootCorpsesHelpers.HasRemovableDivingSuit(character) ||
                HasBorrowedScooter())
            {
                TransitionTo(LootCorpsesPhase.StowingDivingSuit, "recalled_inside");
            }
            else
            {
                FinishMission(LootCorpsesPhase.Aborted);
            }
        }
        else
        {
            Phase = LootCorpsesPhase.ReturningToSub;
        }
    }

    public void CancelImmediately()
    {
        ReleaseCurrentCorpseReservation();
        ReleaseScooterReservation();
        RemoveSubObjective(ref _getScooterObjective);
        RemoveSubObjective(ref _goToObjective);
        RemoveSubObjective(ref _returnObjective);
        RemoveSubObjective(ref _stowSuitObjective);
        RemoveSubObjective(ref _returnScooterMoveObjective);
        RemoveSubObjective(ref _returnScooterGoToObjective);
        _targetCorpse = null;
        FinishMission(LootCorpsesPhase.Aborted);
    }

    protected override void Act(float deltaTime)
    {
        switch (Phase)
        {
            case LootCorpsesPhase.GrabbingScooter:
                ActGrabbingScooter(deltaTime);
                break;
            case LootCorpsesPhase.SelectingCorpse:
                ActSelectingCorpse();
                break;
            case LootCorpsesPhase.GoingToCorpse:
                ActGoingToCorpse(deltaTime);
                break;
            case LootCorpsesPhase.LootingCorpse:
                ActLootingCorpse();
                break;
            case LootCorpsesPhase.ReturningToSub:
                ActReturningToSub();
                break;
            case LootCorpsesPhase.MovingToDryHull:
                ActMovingToDryHull();
                break;
            case LootCorpsesPhase.StowingDivingSuit:
                ActStowingDivingSuit();
                break;
            case LootCorpsesPhase.DroppingLoot:
                ActDroppingLoot();
                break;
            case LootCorpsesPhase.ReturningScooter:
                ActReturningScooter(deltaTime);
                break;
        }
    }

    private void ActGrabbingScooter(float deltaTime)
    {
        if (_scooterAttempted || !LootCorpsesSettings.UseDivingScooter || LootCorpsesHelpers.BotHasScooter(character))
        {
            ReleaseScooterReservation();
            _scooterAttempted = true;
            TransitionTo(LootCorpsesPhase.SelectingCorpse, "skip_scooter");
            return;
        }

        _homeSub = LootCorpsesHelpers.ResolveHomeSub(character, _allowedSubsBuffer);
        if (_borrowedScooter == null)
        {
            double now = Timing.TotalTimeUnpaused;
            var bounds = _homeSub != null ? LootCorpsesHelpers.GetSubWorldBounds(_homeSub) : default;
            Item? scooter = LootCorpsesHelpers.FindScooterToGrab(character, _homeSub, _allowedSubsBuffer, bounds, now);
            if (scooter == null || !LoadoutCoordinator.Reservations.TryReserve(scooter.ID, character.ID, now))
            {
                _scooterAttempted = true;
                TransitionTo(LootCorpsesPhase.SelectingCorpse, "no_scooter_available");
                return;
            }

            _borrowedScooter = scooter;
            _holdingScooterReservation = true;
            _scooterOriginContainer = scooter.Container;
            _scooterOriginSubmarine = scooter.Submarine;
            _scooterOriginHull = (scooter.GetRootInventoryOwner() as Item)?.CurrentHull ?? scooter.CurrentHull;
            _scooterOriginLocalPos = (scooter.GetRootInventoryOwner() as Item)?.Position ?? scooter.Position;
            _scooterPhaseTimer = GrabScooterTimeoutSeconds;
        }

        if (HasBorrowedScooter())
        {
            ReleaseScooterReservation();
            RemoveSubObjective(ref _getScooterObjective);
            _scooterAttempted = true;
            TransitionTo(LootCorpsesPhase.SelectingCorpse, "scooter_grabbed");
            return;
        }

        if (_borrowedScooter.Removed ||
            (_borrowedScooter.GetRootInventoryOwner() is Character owner && owner != character) ||
            _scooterPhaseTimer <= 0f)
        {
            ClearBorrowedScooterTracking();
            RemoveSubObjective(ref _getScooterObjective);
            _scooterAttempted = true;
            TransitionTo(LootCorpsesPhase.SelectingCorpse, "scooter_grab_failed");
            return;
        }

        _scooterPhaseTimer -= deltaTime;
        LoadoutCoordinator.Reservations.TryReserve(_borrowedScooter.ID, character.ID, Timing.TotalTimeUnpaused);

        if (_getScooterObjective == null)
        {
            Item targetScooter = _borrowedScooter;
            bool equipScooter = !targetScooter.AllowedSlots.Contains(InvSlotType.Any);

            TryAddSubObjective(
                ref _getScooterObjective,
                () => new AIObjectiveGetItem(character, targetScooter, objectiveManager, equip: equipScooter)
                {
                    AllowToFindDivingGear = false,
                    AllowStealing = false
                },
                onCompleted: () =>
                {
                    RemoveSubObjective(ref _getScooterObjective);
                    if (!HasBorrowedScooter())
                    {
                        ClearBorrowedScooterTracking();
                    }
                    else
                    {
                        ReleaseScooterReservation();
                    }
                    _scooterAttempted = true;
                    TransitionTo(LootCorpsesPhase.SelectingCorpse, "scooter_get_completed");
                },
                onAbandon: () =>
                {
                    RemoveSubObjective(ref _getScooterObjective);
                    if (!HasBorrowedScooter())
                    {
                        ClearBorrowedScooterTracking();
                    }
                    else
                    {
                        ReleaseScooterReservation();
                    }
                    _scooterAttempted = true;
                    TransitionTo(LootCorpsesPhase.SelectingCorpse, "scooter_get_abandoned");
                });
        }
    }

    private void ActSelectingCorpse()
    {
        _homeSub = LootCorpsesHelpers.ResolveHomeSub(character, _allowedSubsBuffer);
        if (_homeSub == null)
        {
            FinishMission(LootCorpsesPhase.Aborted);
            return;
        }

        if (character.CurrentHull == null && LootCorpsesHelpers.IsLowOxygenOrHealth(character))
        {
            TransitionTo(LootCorpsesPhase.ReturningToSub, "low_o2_or_health");
            return;
        }

        double now = Timing.TotalTimeUnpaused;
        LootCorpsesCoordinator.Reservations.PruneExpired(now);

        var bounds = LootCorpsesHelpers.GetSubWorldBounds(_homeSub);
        var snapshots = LootCorpsesHelpers.GatherCorpseSnapshots(character, _allowedSubsBuffer, out var corpseById);
        var chosen = CorpseTargetSelector.SelectNearest(
            snapshots,
            character.WorldPosition.X,
            character.WorldPosition.Y,
            bounds,
            LootCorpsesSettings.RangeDisplayUnits,
            character.ID,
            LootCorpsesCoordinator.Reservations,
            _skippedCorpseIds,
            now);

        if (chosen.HasValue &&
            corpseById.TryGetValue(chosen.Value.CharacterId, out var corpse) &&
            LootCorpsesCoordinator.Reservations.TryReserve(corpse.ID, character.ID, now))
        {
            _targetCorpse = corpse;
            _recheckTimer = RecheckIntervalSeconds;
            _stuckTimer = 0f;
            _lastProgressPos = character.WorldPosition;
            _selectedCorpseOnArrival = false;
            _usingOutsideDirectSwim = false;
            _navigatingClearanceWaypoint = false;
            TransitionTo(LootCorpsesPhase.GoingToCorpse, "selected_corpse");
            return;
        }

        if (character.CurrentHull != null && _allowedSubsBuffer.Contains(character.Submarine!))
        {
            if (_lootedItemIds.Count > 0 ||
                LootCorpsesHelpers.HasRemovableDivingSuit(character) ||
                HasBorrowedScooter())
            {
                TransitionTo(LootCorpsesPhase.StowingDivingSuit, "no_more_corpses_inside");
            }
            else
            {
                LastTransitionReason = "no_more_corpses_done";
                FinishMission(LootCorpsesPhase.Completed);
            }
        }
        else
        {
            TransitionTo(LootCorpsesPhase.ReturningToSub, "no_more_corpses_outside");
        }
    }

    private void ActGoingToCorpse(float deltaTime)
    {
        if (_targetCorpse == null || _targetCorpse.Removed)
        {
            ReleaseCurrentCorpseReservation();
            RemoveSubObjective(ref _goToObjective);
            TransitionTo(LootCorpsesPhase.SelectingCorpse, "target_removed");
            return;
        }

        _recheckTimer -= deltaTime;
        if (_recheckTimer <= 0f)
        {
            _recheckTimer = RecheckIntervalSeconds;
            double now = Timing.TotalTimeUnpaused;
            LootCorpsesCoordinator.Reservations.Renew(_targetCorpse.ID, character.ID, now);

            if (character.CurrentHull == null && LootCorpsesHelpers.IsLowOxygenOrHealth(character))
            {
                ReleaseCurrentCorpseReservation();
                RemoveSubObjective(ref _goToObjective);
                _targetCorpse = null;
                TransitionTo(LootCorpsesPhase.ReturningToSub, "low_o2_or_health");
                return;
            }

            _homeSub = LootCorpsesHelpers.ResolveHomeSub(character, _allowedSubsBuffer);
            if (_homeSub == null || !LootCorpsesHelpers.IsEligibleCorpseCharacter(_targetCorpse, character, _allowedSubsBuffer))
            {
                ReleaseCurrentCorpseReservation();
                RemoveSubObjective(ref _goToObjective);
                _targetCorpse = null;
                TransitionTo(LootCorpsesPhase.SelectingCorpse, "target_ineligible");
                return;
            }

            var bounds = LootCorpsesHelpers.GetSubWorldBounds(_homeSub);
            float hysteresisDisplay = LootCorpsesConfig.ActiveTargetHysteresisMeters * LootCorpsesConfig.DisplayUnitsPerMeter;
            var snapshot = new CorpseCandidateSnapshot(
                _targetCorpse.ID,
                _targetCorpse.WorldPosition.X,
                _targetCorpse.WorldPosition.Y,
                LootCorpsesHelpers.EnumerateLootableCorpseItems(_targetCorpse, character).Count > 0,
                IsFriendlyCrewOrOutpostNpc: false,
                IsInAllowedSubOrOutpost: false);

            if (!CorpseTargetSelector.IsStillValidActiveTarget(
                    in snapshot,
                    bounds,
                    LootCorpsesSettings.RangeDisplayUnits,
                    hysteresisDisplay,
                    character.ID,
                    LootCorpsesCoordinator.Reservations,
                    now))
            {
                ReleaseCurrentCorpseReservation();
                RemoveSubObjective(ref _goToObjective);
                _targetCorpse = null;
                TransitionTo(LootCorpsesPhase.SelectingCorpse, "target_out_of_range_or_empty");
                return;
            }
        }

        float reach = LootCorpsesHelpers.GetCorpseLootReach(_targetCorpse);

        if (LootCorpsesHelpers.IsWithinCorpseLootReach(character, _targetCorpse, reach))
        {
            RemoveSubObjective(ref _goToObjective);
            character.SelectCharacter(_targetCorpse);
            character.DeselectCharacter();
            _selectedCorpseOnArrival = true;
            TransitionTo(LootCorpsesPhase.LootingCorpse, "direct_swim_arrived");
            return;
        }

        if (character.CurrentHull == null && _goToObjective != null)
        {
            float movedSq = Vector2.DistanceSquared(character.WorldPosition, _lastProgressPos);
            if (movedSq >= StuckProgressThreshold * StuckProgressThreshold)
            {
                _lastProgressPos = character.WorldPosition;
                _stuckTimer = 0f;
            }
            else
            {
                _stuckTimer += deltaTime;
                if (_stuckTimer >= StuckTimeoutSeconds)
                {
                    if (!_usingOutsideDirectSwim)
                    {
                        _usingOutsideDirectSwim = true;
                        _stuckTimer = 0f;
                        _lastProgressPos = character.WorldPosition;
                        RemoveSubObjective(ref _goToObjective);
                        return;
                    }

                    _skippedCorpseIds.Add(_targetCorpse.ID);
                    ReleaseCurrentCorpseReservation();
                    RemoveSubObjective(ref _goToObjective);
                    _targetCorpse = null;
                    TransitionTo(LootCorpsesPhase.SelectingCorpse, "stuck_timeout");
                    return;
                }
            }
        }

        if (_retryGoToCooldown > 0f)
        {
            _retryGoToCooldown -= deltaTime;
            return;
        }

        if (character.CurrentHull == null && _homeSub != null)
        {
            ISpatialEntity approachCheckTarget = LootCorpsesHelpers.FindBestApproachEntity(character, _targetCorpse);
            var subBounds = LootCorpsesHelpers.GetSubWorldBounds(_homeSub);
            var clearance = SubClearanceNavigator.GetClearanceWaypoint(
                character.WorldPosition.X,
                character.WorldPosition.Y,
                approachCheckTarget.WorldPosition.X,
                approachCheckTarget.WorldPosition.Y,
                subBounds);

            if (clearance.HasValue)
            {
                var nextPos = new Vector2(clearance.Value.X, clearance.Value.Y);
                if (!_navigatingClearanceWaypoint || Vector2.DistanceSquared(_activeClearancePos, nextPos) > 150f * 150f)
                {
                    _navigatingClearanceWaypoint = true;
                    _activeClearancePos = nextPos;
                    RemoveSubObjective(ref _goToObjective);
                }
            }
            else if (_navigatingClearanceWaypoint)
            {
                _navigatingClearanceWaypoint = false;
                RemoveSubObjective(ref _goToObjective);
            }
        }

        if (_goToObjective == null)
        {
            if (_navigatingClearanceWaypoint)
            {
                Vector2 clearancePos = _activeClearancePos;
                TryAddSubObjective(
                    ref _goToObjective,
                    () => new AIObjectiveGoTo(
                        new OrderTarget(clearancePos, hull: null),
                        character,
                        objectiveManager,
                        repeat: false,
                        getDivingGearIfNeeded: true,
                        minimumCloseEnoughDistance: 120f)
                    {
                        AllowGoingOutside = true,
                        IgnoreIfTargetDead = false,
                        UsePathingOutside = false,
                        SpeakIfFails = false
                    },
                    onCompleted: () =>
                    {
                        RemoveSubObjective(ref _goToObjective);
                        _navigatingClearanceWaypoint = false;
                    },
                    onAbandon: () =>
                    {
                        RemoveSubObjective(ref _goToObjective);
                        _navigatingClearanceWaypoint = false;
                        _retryGoToCooldown = 0.25f;
                    });
                return;
            }

            var corpse = _targetCorpse;
            bool directSwim = _usingOutsideDirectSwim;
            ISpatialEntity approachTarget = character.CurrentHull == null
                ? LootCorpsesHelpers.FindBestApproachEntity(character, corpse)
                : corpse;
            bool usePathingOutside = !directSwim || !character.CanSeeTarget(approachTarget);

            TryAddSubObjective(
                ref _goToObjective,
                () => new AIObjectiveGoTo(
                    approachTarget,
                    character,
                    objectiveManager,
                    repeat: directSwim,
                    getDivingGearIfNeeded: true,
                    minimumCloseEnoughDistance: reach)
                {
                    AllowGoingOutside = true,
                    IgnoreIfTargetDead = false,
                    UsePathingOutside = usePathingOutside,
                    SpeakIfFails = false
                },
                onCompleted: () =>
                {
                    RemoveSubObjective(ref _goToObjective);
                    if (_targetCorpse != null && !_targetCorpse.Removed)
                    {
                        character.SelectCharacter(_targetCorpse);
                        character.DeselectCharacter();
                    }
                    _selectedCorpseOnArrival = true;
                    TransitionTo(LootCorpsesPhase.LootingCorpse, "goto_completed");
                },
                onAbandon: () =>
                {
                    RemoveSubObjective(ref _goToObjective);
                    _homeSub = LootCorpsesHelpers.ResolveHomeSub(character, out var allowedSubs);
                    bool insideHomeSub = character.CurrentHull != null &&
                                         character.Submarine != null &&
                                         allowedSubs.Contains(character.Submarine);
                    bool lacksDivingSuit = !character.IsImmuneToPressure &&
                                           !HumanAIController.HasDivingSuit(character, AIObjectiveFindDivingGear.GetMinOxygen(character), requireSuitablePressureProtection: false);

                    if (insideHomeSub && lacksDivingSuit)
                    {
                        character.Speak(
                            Localization.Get("improvedbots.lootcorpses.chat.nodivinggear", "Cannot go outside to loot without a diving suit and oxygen."),
                            identifier: "improvedbots.lootcorpses.nodivinggear".ToIdentifier(),
                            minDurationBetweenSimilar: 10f);
                        ReleaseCurrentCorpseReservation();
                        _targetCorpse = null;
                        LastTransitionReason = "goto_abandoned_no_suit";
                        FinishMission(LootCorpsesPhase.Aborted);
                        return;
                    }

                    if (character.CurrentHull == null && !_usingOutsideDirectSwim)
                    {
                        _usingOutsideDirectSwim = true;
                        _stuckTimer = 0f;
                        _lastProgressPos = character.WorldPosition;
                        return;
                    }

                    if (_targetCorpse != null)
                    {
                        int attempts = _corpseAttempts.TryGetValue(_targetCorpse.ID, out int prev) ? prev + 1 : 1;
                        _corpseAttempts[_targetCorpse.ID] = attempts;

                        if (attempts < MaxCorpseGoToAttempts)
                        {
                            _retryGoToCooldown = 0.5f;
                            return;
                        }

                        _skippedCorpseIds.Add(_targetCorpse.ID);
                    }
                    ReleaseCurrentCorpseReservation();
                    _targetCorpse = null;
                    TransitionTo(LootCorpsesPhase.SelectingCorpse, "goto_abandoned_max_attempts");
                });
        }
    }

    private void ActLootingCorpse()
    {
        if (_targetCorpse == null || _targetCorpse.Removed)
        {
            ReleaseCurrentCorpseReservation();
            _targetCorpse = null;
            TransitionTo(LootCorpsesPhase.SelectingCorpse, "target_removed");
            return;
        }

        if (!_selectedCorpseOnArrival)
        {
            character.SelectCharacter(_targetCorpse);
            character.DeselectCharacter();
            _selectedCorpseOnArrival = true;
            return; // Allow 1 tick for any OnLootCharacter talent spawns to materialize.
        }

        var rawItems = LootCorpsesHelpers.EnumerateLootableCorpseItems(_targetCorpse, character);
        var candidateItems = LootCorpsesHelpers.ToCandidateItems(rawItems);
        var botSlots = LootCorpsesHelpers.BuildBotSlotSnapshots(character, rawItems, out var containerMap);
        var plan = LootItemSelector.PlanLooting(candidateItems, botSlots);

        var itemById = new Dictionary<ushort, Item>(rawItems.Count);
        for (int i = 0; i < rawItems.Count; i++)
        {
            itemById[rawItems[i].ID] = rawItems[i];
        }

        for (int i = 0; i < plan.Placements.Count; i++)
        {
            var placement = plan.Placements[i];
            if (!itemById.TryGetValue(placement.ItemId, out var item)) { continue; }

            if (LootCorpsesHelpers.TryExecuteTransfer(character, item, placement, containerMap))
            {
                _lootedItemIds.Add(item.ID);
                LootCorpsesCoordinator.RegisterTrackedLootItem(item.ID);
            }
        }

        ReleaseCurrentCorpseReservation();
        _targetCorpse = null;

        if (plan.RanOutOfSpace)
        {
            character.Speak(
                Localization.Get("improvedbots.lootcorpses.chat.inventoryfull", "Inventory full, returning to the sub."),
                identifier: "improvedbots.lootcorpses.inventoryfull".ToIdentifier(),
                minDurationBetweenSimilar: 5f);
            TransitionTo(LootCorpsesPhase.ReturningToSub, "inventory_full");
            return;
        }

        TransitionTo(LootCorpsesPhase.SelectingCorpse, "corpse_emptied");
    }

    private void ActReturningToSub()
    {
        _homeSub = LootCorpsesHelpers.ResolveHomeSub(character, _allowedSubsBuffer);
        if (character.CurrentHull != null &&
            character.Submarine != null &&
            _allowedSubsBuffer.Contains(character.Submarine))
        {
            RemoveSubObjective(ref _returnObjective);
            TransitionTo(LootCorpsesPhase.StowingDivingSuit, "returned_to_sub");
            return;
        }

        if (_returnObjective == null)
        {
            var targetSub = _homeSub;
            TryAddSubObjective(
                ref _returnObjective,
                () => CreateReturnObjective(targetSub),
                onCompleted: () =>
                {
                    RemoveSubObjective(ref _returnObjective);
                    TransitionTo(LootCorpsesPhase.StowingDivingSuit, "returned_to_sub");
                },
                onAbandon: () =>
                {
                    RemoveSubObjective(ref _returnObjective);
                });
        }
    }

    private AIObjective CreateReturnObjective(Submarine? preferredTarget) =>
        BotLootAndReturnHelpers.CreateReturnObjective(character, _issuer, objectiveManager, preferredTarget);

    private void ActMovingToDryHull()
    {
        _homeSub = LootCorpsesHelpers.ResolveHomeSub(character, _allowedSubsBuffer);
        if (character.CurrentHull == null || character.Submarine == null || !_allowedSubsBuffer.Contains(character.Submarine))
        {
            RemoveSubObjective(ref _goToObjective);
            Phase = LootCorpsesPhase.ReturningToSub;
            return;
        }

        if (LootCorpsesHelpers.IsDrySafeHull(character.CurrentHull, character))
        {
            RemoveSubObjective(ref _goToObjective);
            TransitionTo(LootCorpsesPhase.DroppingLoot, "in_dry_hull");
            return;
        }

        if (_goToObjective == null)
        {
            Hull? dryHull = LootCorpsesHelpers.FindNearestDrySafeInteriorHull(character, character.Submarine);
            if (dryHull == null || dryHull == character.CurrentHull)
            {
                TransitionTo(LootCorpsesPhase.DroppingLoot, "no_other_dry_hull");
                return;
            }

            TryAddSubObjective(
                ref _goToObjective,
                () => new AIObjectiveGoTo(dryHull, character, objectiveManager, getDivingGearIfNeeded: false)
                {
                    AllowGoingOutside = false,
                    SpeakIfFails = false
                },
                onCompleted: () =>
                {
                    RemoveSubObjective(ref _goToObjective);
                    TransitionTo(LootCorpsesPhase.DroppingLoot, "arrived_dry_hull");
                },
                onAbandon: () =>
                {
                    RemoveSubObjective(ref _goToObjective);
                    _dryHullAttempts++;
                    if (_dryHullAttempts >= MaxDryHullAttempts)
                    {
                        TransitionTo(LootCorpsesPhase.DroppingLoot, "dry_hull_abandoned");
                    }
                });
        }
    }

    private void TransitionAfterStowingSuit(string reason)
    {
        if (_lootedItemIds.Count > 0 && !LootCorpsesHelpers.IsDrySafeHull(character.CurrentHull, character))
        {
            _dryHullAttempts = 0;
            TransitionTo(LootCorpsesPhase.MovingToDryHull, reason);
        }
        else
        {
            TransitionTo(LootCorpsesPhase.DroppingLoot, reason);
        }
    }

    private void ActStowingDivingSuit()
    {
        _homeSub = LootCorpsesHelpers.ResolveHomeSub(character, out var allowedSubs);
        if (!LootCorpsesHelpers.HasRemovableDivingSuit(character))
        {
            RemoveSubObjective(ref _stowSuitObjective);
            TransitionAfterStowingSuit("no_removable_suit");
            return;
        }

        Item? divingSuit = character.Inventory?.FindEquippedItemByTag(Tags.HeavyDivingGear);
        if (divingSuit == null)
        {
            RemoveSubObjective(ref _stowSuitObjective);
            TransitionAfterStowingSuit("no_suit_found");
            return;
        }

        if (_stowSuitObjective == null)
        {
            Item? locker = LootCorpsesHelpers.FindDivingSuitLocker(character, divingSuit, allowedSubs);
            var lockerContainer = locker?.GetComponent<ItemContainer>();
            if (lockerContainer == null)
            {
                if (LootCorpsesHelpers.IsSafeToStowSuitHull(character.CurrentHull, character) &&
                    LootCorpsesHelpers.ShouldRemoveDivingSuit(character, character.CurrentHull, out _))
                {
                    divingSuit.Drop(character);
                    HumanAIController.ReequipUnequipped();
                }
                TransitionAfterStowingSuit("suit_dropped_no_locker");
                return;
            }

            TryAddSubObjective(
                ref _stowSuitObjective,
                () => new AIObjectiveMoveItem(character, divingSuit, objectiveManager, targetContainer: lockerContainer)
                {
                    DropIfFails = false,
                    AllowToFindDivingGear = false
                },
                onCompleted: () =>
                {
                    RemoveSubObjective(ref _stowSuitObjective);
                    HumanAIController.ReequipUnequipped();
                    TransitionAfterStowingSuit("suit_stowed");
                },
                onAbandon: () =>
                {
                    RemoveSubObjective(ref _stowSuitObjective);
                    if (divingSuit != null && !divingSuit.Removed &&
                        character.HasEquippedItem(divingSuit) &&
                        LootCorpsesHelpers.IsSafeToStowSuitHull(character.CurrentHull, character) &&
                        LootCorpsesHelpers.ShouldRemoveDivingSuit(character, character.CurrentHull, out _))
                    {
                        divingSuit.Drop(character);
                    }
                    HumanAIController.ReequipUnequipped();
                    TransitionAfterStowingSuit("suit_stow_abandoned");
                });
        }
    }

    private void ActDroppingLoot()
    {
        if (LootCorpsesHelpers.ShouldRemoveDivingSuit(character, character.CurrentHull, out var leftoverSuit) &&
            leftoverSuit != null)
        {
            leftoverSuit.Drop(character);
            HumanAIController.ReequipUnequipped();
        }

        bool droppedAny = false;
        if (character.Inventory != null && _lootedItemIds.Count > 0)
        {
            var toDrop = character.Inventory
                .FindAllItems(it => it != null && !it.Removed && _lootedItemIds.Contains(it.ID), recursive: true)
                .ToList();

            for (int i = 0; i < toDrop.Count; i++)
            {
                toDrop[i].Drop(character);
                droppedAny = true;
            }
        }

        if (droppedAny)
        {
            character.Speak(
                Localization.Get("improvedbots.lootcorpses.chat.done", "Dropped off loot from outside."),
                identifier: "improvedbots.lootcorpses.done".ToIdentifier(),
                minDurationBetweenSimilar: 5f);
        }

        if (HasBorrowedScooter())
        {
            _returnScooterAttempts = 0;
            _scooterPhaseTimer = ReturnScooterTimeoutSeconds;
            TransitionTo(LootCorpsesPhase.ReturningScooter, "returning_scooter");
        }
        else
        {
            FinishMission(LootCorpsesPhase.Completed);
        }
    }

    private void ActReturningScooter(float deltaTime)
    {
        if (!HasBorrowedScooter())
        {
            RemoveSubObjective(ref _returnScooterMoveObjective);
            RemoveSubObjective(ref _returnScooterGoToObjective);
            FinishMission(LootCorpsesPhase.Completed);
            return;
        }

        _homeSub = LootCorpsesHelpers.ResolveHomeSub(character, out var allowedSubs);
        _scooterPhaseTimer -= deltaTime;

        if (_scooterPhaseTimer <= 0f || _returnScooterAttempts >= MaxReturnScooterAttempts)
        {
            if (character.CurrentHull != null)
            {
                _borrowedScooter!.Drop(character);
            }
            RemoveSubObjective(ref _returnScooterMoveObjective);
            RemoveSubObjective(ref _returnScooterGoToObjective);
            FinishMission(LootCorpsesPhase.Completed);
            return;
        }

        if (_returnScooterMoveObjective != null || _returnScooterGoToObjective != null)
        {
            return;
        }

        Item scooter = _borrowedScooter!;
        ItemContainer? targetContainer = null;

        if (_scooterOriginContainer != null &&
            !_scooterOriginContainer.Removed &&
            _scooterOriginContainer.Submarine != null &&
            allowedSubs.Contains(_scooterOriginContainer.Submarine) &&
            _scooterOriginContainer.HasAccess(character) &&
            _scooterOriginContainer.GetComponent<ItemContainer>() is { Inventory: not null } originCont &&
            originCont.CanBeContained(scooter) &&
            originCont.Inventory.CanBePut(scooter))
        {
            targetContainer = originCont;
        }
        else if (_scooterOriginContainer != null && !_scooterOriginContainer.Removed)
        {
            targetContainer = LootCorpsesHelpers.FindFallbackScooterContainer(character, scooter, _scooterOriginHull, allowedSubs);
        }

        if (targetContainer != null)
        {
            TryAddSubObjective(
                ref _returnScooterMoveObjective,
                () => new AIObjectiveMoveItem(character, scooter, objectiveManager, targetContainer: targetContainer)
                {
                    DropIfFails = false,
                    AllowToFindDivingGear = false
                },
                onCompleted: () =>
                {
                    RemoveSubObjective(ref _returnScooterMoveObjective);
                    FinishMission(LootCorpsesPhase.Completed);
                },
                onAbandon: () =>
                {
                    RemoveSubObjective(ref _returnScooterMoveObjective);
                    _returnScooterAttempts++;
                });
            return;
        }

        ISpatialEntity? goToTarget = null;
        if (_scooterOriginContainer != null &&
            !_scooterOriginContainer.Removed &&
            _scooterOriginContainer.Submarine != null &&
            allowedSubs.Contains(_scooterOriginContainer.Submarine))
        {
            goToTarget = _scooterOriginContainer;
        }
        else if (_scooterOriginHull != null &&
                 !_scooterOriginHull.Removed &&
                 _scooterOriginSubmarine != null &&
                 allowedSubs.Contains(_scooterOriginSubmarine))
        {
            goToTarget = new OrderTarget(_scooterOriginLocalPos, _scooterOriginHull, creatingFromExistingData: true);
        }

        if (goToTarget == null)
        {
            if (character.CurrentHull != null)
            {
                scooter.Drop(character);
            }
            FinishMission(LootCorpsesPhase.Completed);
            return;
        }

        TryAddSubObjective(
            ref _returnScooterGoToObjective,
            () => new AIObjectiveGoTo(goToTarget, character, objectiveManager, getDivingGearIfNeeded: false)
            {
                AllowGoingOutside = false,
                SpeakIfFails = false
            },
            onCompleted: () =>
            {
                RemoveSubObjective(ref _returnScooterGoToObjective);
                if (HasBorrowedScooter())
                {
                    scooter.Drop(character);
                }
                FinishMission(LootCorpsesPhase.Completed);
            },
            onAbandon: () =>
            {
                RemoveSubObjective(ref _returnScooterGoToObjective);
                _returnScooterAttempts++;
            });
    }

    private bool HasBorrowedScooter() =>
        _borrowedScooter != null &&
        !_borrowedScooter.Removed &&
        character.Inventory != null &&
        character.Inventory.Contains(_borrowedScooter);

    private void ReleaseScooterReservation()
    {
        if (_holdingScooterReservation && _borrowedScooter != null)
        {
            LoadoutCoordinator.Reservations.Release(_borrowedScooter.ID, character.ID);
        }
        _holdingScooterReservation = false;
    }

    private void ClearBorrowedScooterTracking()
    {
        ReleaseScooterReservation();
        _borrowedScooter = null;
        _scooterOriginContainer = null;
        _scooterOriginSubmarine = null;
        _scooterOriginHull = null;
        _scooterOriginLocalPos = Vector2.Zero;
    }

    private void ReleaseCurrentCorpseReservation()
    {
        if (_targetCorpse != null)
        {
            LootCorpsesCoordinator.Reservations.Release(_targetCorpse.ID, character.ID);
        }
        LootCorpsesCoordinator.Reservations.ReleaseAllForBot(character.ID);
    }

    private void FinishMission(LootCorpsesPhase finalPhase)
    {
        Phase = finalPhase;
        IsCompleted = true;
        ReleaseCurrentCorpseReservation();
        ClearBorrowedScooterTracking();
        LootCorpsesCoordinator.OnMissionFinished(character, _lootedItemIds);
        _lootedItemIds.Clear();
    }

    protected override void OnCompleted()
    {
        ReleaseCurrentCorpseReservation();
        ClearBorrowedScooterTracking();
        LootCorpsesCoordinator.OnMissionFinished(character, _lootedItemIds);
        base.OnCompleted();
    }

    protected override void OnAbandon()
    {
        ReleaseCurrentCorpseReservation();
        ClearBorrowedScooterTracking();
        LootCorpsesCoordinator.OnMissionFinished(character, _lootedItemIds);
        base.OnAbandon();
    }

    public override void Reset()
    {
        base.Reset();
        ReleaseCurrentCorpseReservation();
        ClearBorrowedScooterTracking();
        _getScooterObjective = null;
        _goToObjective = null;
        _returnObjective = null;
        _stowSuitObjective = null;
        _returnScooterMoveObjective = null;
        _returnScooterGoToObjective = null;
        _targetCorpse = null;
        _scooterAttempted = false;
    }
}
