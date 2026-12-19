using System;
using System.Collections.Generic;
using System.Linq;
using ImprovedBots.Common;
using ImprovedBots.Core.Loot;
using ImprovedBots.Core.Looting;
using ImprovedBots.Core.Spatial;
using ImprovedBots.LootCorpses;
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;

namespace ImprovedBots.Loot;

/// <summary>
/// Multi-trip AI objective for assigned Looters.
/// Runs at HighestOrderPriority + 1 (71f) while actively looting, returning, stowing, or dropping off,
/// and yields cleanly (0f) when Idle so vanilla standing orders resume between looting runs.
/// </summary>
public sealed class LootObjective : AIObjective
{
    private const float RecheckIntervalSeconds = 1.0f;
    private const float StuckTimeoutSeconds = 12.0f;
    private const float StuckProgressThreshold = 40.0f;
    private const int MaxTargetGoToAttempts = 3;
    private const int MaxDryHullAttempts = 3;
    private const int MaxDropRetries = 6;
    private const float PrepareOxygenTimeoutSeconds = 15.0f;

    public override Identifier Identifier { get; set; } = "improvedbots.loot".ToIdentifier();
    public override bool ForceRun => true;
    public override bool AllowMultipleInstances => false;
    protected override bool AllowOutsideSubmarine => true;
    protected override bool AllowInAnySub => true;

    public override bool KeepDivingGearOn => Phase switch
    {
        LootPhase.PreparingOxygen => true,
        LootPhase.SelectingTarget => true,
        LootPhase.GoingToTarget => true,
        LootPhase.LootingTarget => true,
        LootPhase.ReturningToSub => true,
        LootPhase.MovingToDryHull => true,
        LootPhase.StowingDivingSuit => true,
        LootPhase.DroppingLoot => _keepSuitForNextTrip,
        LootPhase.PostDropSettle => _keepSuitForNextTrip,
        _ => false
    };

    public bool IsActiveWorkPhase => Phase is not (LootPhase.Idle or LootPhase.Completed);

    public bool IsOutsideLootingPhase => Phase is
        LootPhase.SelectingTarget or
        LootPhase.GoingToTarget or
        LootPhase.LootingTarget or
        LootPhase.ReturningToSub;

    public LootPhase Phase { get; private set; } = LootPhase.Idle;
    public string LastTransitionReason { get; private set; } = string.Empty;
    public bool DrainingOnUnassign => _drainingOnUnassign;
    public bool CanWakeFromIdle => Timing.TotalTimeUnpaused >= _noSuitRetryUntil;

    private Submarine? _homeSub;
    private readonly Character? _issuer;
    private Entity? _targetEntity;
    private readonly HashSet<ushort> _lootedItemIds = new();
    private readonly HashSet<ushort> _skippedTargetIds = new();
    private readonly Dictionary<ushort, int> _targetAttempts = new();
    private readonly HashSet<Submarine> _allowedSubsBuffer = new();

    private AIObjectiveGoTo? _goToObjective;
    private AIObjective? _returnObjective;
    private AIObjectiveMoveItem? _stowSuitObjective;
    private AIObjectiveFindDivingGear? _oxygenGearObjective;

    private bool _drainingOnUnassign;
    private bool _keepSuitForNextTrip;
    private bool _didAnyWorkThisRun;
    private float _recheckTimer;
    private float _stuckTimer;
    private float _retryGoToCooldown;
    private float _settleTimer;
    private float _oxygenPrepTimer;
    private bool _oxygenPrepAttemptedThisTrip;
    private double _noSuitRetryUntil;
    private int _dryHullAttempts;
    private int _dropRetries;
    private Vector2 _lastProgressPos;
    private bool _usingOutsideDirectSwim;
    private bool _navigatingClearanceWaypoint;
    private Vector2 _activeClearancePos;

    public LootObjective(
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

    public int TrackedLootCount => _lootedItemIds.Count;

    public void OnTaggedLootChanged()
    {
        _noSuitRetryUntil = 0d;
        _skippedTargetIds.Clear();
        _targetAttempts.Clear();
    }

    public void WakeUpForTaggedLoot()
    {
        if (_drainingOnUnassign || Phase == LootPhase.Completed) { return; }

        if (Phase == LootPhase.Idle)
        {
            _oxygenPrepAttemptedThisTrip = false;
            _noSuitRetryUntil = 0d;
            _skippedTargetIds.Clear();
            _targetAttempts.Clear();
            TransitionTo(LootPhase.SelectingTarget, "tagged_loot_available");
        }
    }

    public void BeginDrainOnUnassign()
    {
        if (Phase == LootPhase.Completed) { return; }

        _drainingOnUnassign = true;
        _keepSuitForNextTrip = false;
        ReleaseCurrentTargetReservation();
        _targetEntity = null;
        RemoveSubObjective(ref _goToObjective);
        RemoveSubObjective(ref _oxygenGearObjective);

        _homeSub = BotLootAndReturnHelpers.ResolveHomeSub(character, _allowedSubsBuffer);
        bool insideAllowedSub = character.CurrentHull != null &&
                                character.Submarine != null &&
                                _allowedSubsBuffer.Contains(character.Submarine);

        if (insideAllowedSub)
        {
            RemoveSubObjective(ref _returnObjective);
            bool hasLoot = HasAnyCarriedTrackedLoot();
            bool hasSuit = BotLootAndReturnHelpers.HasRemovableDivingSuit(character);

            if (!hasLoot && !hasSuit)
            {
                FinishCompletely("unassigned_while_idle");
                return;
            }

            if (hasSuit)
            {
                TransitionTo(LootPhase.StowingDivingSuit, "unassigned_stow_suit");
            }
            else if (hasLoot && !BotLootAndReturnHelpers.IsDrySafeHull(character.CurrentHull, character))
            {
                _dryHullAttempts = 0;
                TransitionTo(LootPhase.MovingToDryHull, "unassigned_move_dry_hull");
            }
            else
            {
                _dropRetries = 0;
                TransitionTo(LootPhase.DroppingLoot, "unassigned_drop_loot");
            }
            return;
        }

        TransitionTo(LootPhase.ReturningToSub, "unassigned_return_to_sub");
    }

    public void CancelImmediately()
    {
        ReleaseCurrentTargetReservation();
        _targetEntity = null;
        RemoveSubObjective(ref _goToObjective);
        RemoveSubObjective(ref _returnObjective);
        RemoveSubObjective(ref _stowSuitObjective);
        RemoveSubObjective(ref _oxygenGearObjective);
        ClearAllTrackedLootRegistrations();
        Phase = LootPhase.Completed;
        LastTransitionReason = "cancelled_immediately";
        Abandon = true;
        LootCoordinator.OnObjectiveFinished(character);
    }

    private void TransitionTo(LootPhase next, string reason)
    {
        if (next != LootPhase.GoingToTarget)
        {
            _navigatingClearanceWaypoint = false;
            _usingOutsideDirectSwim = false;
        }
        if (next is LootPhase.ReturningToSub or LootPhase.DroppingLoot or LootPhase.Idle)
        {
            _oxygenPrepAttemptedThisTrip = false;
        }
        LastTransitionReason = reason;
        Phase = next;
    }

    protected override float GetPriority()
    {
        if (!IsAllowed ||
            Phase is LootPhase.Idle or LootPhase.Completed ||
            character.Removed ||
            character.IsDead ||
            character.IsPlayer)
        {
            return 0f;
        }

        return AIObjectiveManager.HighestOrderPriority + 1f;
    }

    protected override bool CheckObjectiveState() => Phase == LootPhase.Completed;

    protected override void Act(float deltaTime)
    {
        if (character.Removed || character.IsDead || character.IsPlayer)
        {
            CancelImmediately();
            return;
        }

        switch (Phase)
        {
            case LootPhase.Idle:
            case LootPhase.Completed:
                break;

            case LootPhase.PreparingOxygen:
                ActPreparingOxygen(deltaTime);
                break;

            case LootPhase.SelectingTarget:
                ActSelectingTarget();
                break;

            case LootPhase.GoingToTarget:
                ActGoingToTarget(deltaTime);
                break;

            case LootPhase.LootingTarget:
                ActLootingTarget();
                break;

            case LootPhase.ReturningToSub:
                ActReturningToSub();
                break;

            case LootPhase.MovingToDryHull:
                ActMovingToDryHull();
                break;

            case LootPhase.StowingDivingSuit:
                ActStowingDivingSuit();
                break;

            case LootPhase.DroppingLoot:
                ActDroppingLoot();
                break;

            case LootPhase.PostDropSettle:
                ActPostDropSettle(deltaTime);
                break;
        }
    }

    private void ActPreparingOxygen(float deltaTime)
    {
        _homeSub = BotLootAndReturnHelpers.ResolveHomeSub(character, _allowedSubsBuffer);
        bool insideHomeSub = character.CurrentHull != null &&
                             character.Submarine != null &&
                             _allowedSubsBuffer.Contains(character.Submarine);

        _oxygenPrepTimer -= deltaTime;
        if (!insideHomeSub ||
            character.IsImmuneToPressure ||
            BotLootAndReturnHelpers.GetTotalOxygenRatio(character) >= LootConfig.MinOxygenOutboundRatio ||
            _oxygenPrepTimer <= 0f)
        {
            _oxygenPrepAttemptedThisTrip = true;
            RemoveSubObjective(ref _oxygenGearObjective);
            TransitionTo(LootPhase.SelectingTarget, "oxygen_ready_or_timeout");
            return;
        }

        if (_oxygenGearObjective == null)
        {
            TryAddSubObjective(
                ref _oxygenGearObjective,
                () => new AIObjectiveFindDivingGear(character, needsDivingSuit: true, objectiveManager),
                onCompleted: () =>
                {
                    RemoveSubObjective(ref _oxygenGearObjective);
                    TransitionTo(LootPhase.SelectingTarget, "oxygen_refilled");
                },
                onAbandon: () =>
                {
                    RemoveSubObjective(ref _oxygenGearObjective);
                    TransitionTo(LootPhase.SelectingTarget, "oxygen_refill_abandoned");
                });
        }
    }

    private void ActSelectingTarget()
    {
        if (_drainingOnUnassign)
        {
            BeginDrainOnUnassign();
            return;
        }

        _homeSub = BotLootAndReturnHelpers.ResolveHomeSub(character, _allowedSubsBuffer);
        if (_homeSub == null)
        {
            EnterIdleOrCleanup("no_home_sub");
            return;
        }

        bool insideHomeSub = character.CurrentHull != null &&
                             character.Submarine != null &&
                             _allowedSubsBuffer.Contains(character.Submarine);

        if (!insideHomeSub && BotLootAndReturnHelpers.IsLowOxygenOrHealth(
                character,
                LootConfig.MinHealthAbortPercent,
                LootConfig.MinOxygenAbortRatio))
        {
            TransitionTo(LootPhase.ReturningToSub, "low_oxygen_or_health");
            return;
        }

        double now = Timing.TotalTimeUnpaused;
        LootCoordinator.Reservations.PruneExpired(now);

        var bounds = BotLootAndReturnHelpers.GetSubWorldBounds(_homeSub);
        float rangeDisplay = LootSettings.RangeDisplayUnits;

        var snapshots = LootHelpers.GatherTargetSnapshots(
            character,
            _allowedSubsBuffer,
            out var approachById,
            out _,
            out _);

        var chosen = LootTargetSelector.SelectNearest(
            snapshots,
            character.WorldPosition.X,
            character.WorldPosition.Y,
            bounds,
            rangeDisplay,
            character.ID,
            LootCoordinator.Reservations,
            _skippedTargetIds,
            now);

        if (chosen.HasValue && approachById.TryGetValue(chosen.Value.TargetId, out var targetEntity))
        {
            // Between trips while suited aboard homeSub, top up oxygen once per trip if below outbound threshold.
            if (insideHomeSub &&
                !_oxygenPrepAttemptedThisTrip &&
                !character.IsImmuneToPressure &&
                HumanAIController.HasDivingSuit(character, conditionPercentage: 0f, requireOxygenTank: false, requireSuitablePressureProtection: false) &&
                BotLootAndReturnHelpers.GetTotalOxygenRatio(character) < LootConfig.MinOxygenOutboundRatio)
            {
                _oxygenPrepAttemptedThisTrip = true;
                _oxygenPrepTimer = PrepareOxygenTimeoutSeconds;
                TransitionTo(LootPhase.PreparingOxygen, "refill_oxygen_before_trip");
                return;
            }

            LootCoordinator.Reservations.TryReserve(targetEntity.ID, character.ID, now);
            _targetEntity = targetEntity;
            _lastProgressPos = character.WorldPosition;
            _stuckTimer = 0f;
            _recheckTimer = RecheckIntervalSeconds;
            _retryGoToCooldown = 0f;
            _usingOutsideDirectSwim = false;
            _navigatingClearanceWaypoint = false;
            RemoveSubObjective(ref _goToObjective);
            TransitionTo(LootPhase.GoingToTarget, "target_selected");
            return;
        }

        // No fitting tagged targets left right now.
        bool hasLoot = HasAnyCarriedTrackedLoot();
        if (!insideHomeSub || hasLoot)
        {
            TransitionTo(LootPhase.ReturningToSub, hasLoot ? "returning_with_loot" : "returning_no_targets");
            return;
        }

        if (_skippedTargetIds.Count > 0)
        {
            _noSuitRetryUntil = Timing.TotalTimeUnpaused + 15.0;
        }
        EnterIdleOrCleanup("no_targets_in_range");
    }

    private void ActGoingToTarget(float deltaTime)
    {
        if (_drainingOnUnassign)
        {
            BeginDrainOnUnassign();
            return;
        }

        if (_targetEntity == null || _targetEntity.Removed)
        {
            ReleaseCurrentTargetReservation();
            RemoveSubObjective(ref _goToObjective);
            _targetEntity = null;
            TransitionTo(LootPhase.SelectingTarget, "target_removed");
            return;
        }

        _homeSub = BotLootAndReturnHelpers.ResolveHomeSub(character, _allowedSubsBuffer);
        bool insideHomeSub = character.CurrentHull != null &&
                             character.Submarine != null &&
                             _allowedSubsBuffer.Contains(character.Submarine);

        if (!insideHomeSub && BotLootAndReturnHelpers.IsLowOxygenOrHealth(
                character,
                LootConfig.MinHealthAbortPercent,
                LootConfig.MinOxygenAbortRatio))
        {
            ReleaseCurrentTargetReservation();
            RemoveSubObjective(ref _goToObjective);
            _targetEntity = null;
            TransitionTo(LootPhase.ReturningToSub, "low_oxygen_or_health_en_route");
            return;
        }

        _recheckTimer -= deltaTime;
        if (_recheckTimer <= 0f)
        {
            _recheckTimer = RecheckIntervalSeconds;
            double now = Timing.TotalTimeUnpaused;
            LootCoordinator.Reservations.Renew(_targetEntity.ID, character.ID, now);

            if (!IsCurrentTargetStillValid(_allowedSubsBuffer, now))
            {
                ReleaseCurrentTargetReservation();
                RemoveSubObjective(ref _goToObjective);
                _targetEntity = null;
                TransitionTo(LootPhase.SelectingTarget, "target_invalidated");
                return;
            }
        }

        if (LootHelpers.IsWithinLootReach(character, _targetEntity))
        {
            RemoveSubObjective(ref _goToObjective);
            TransitionTo(LootPhase.LootingTarget, "arrived_within_reach");
            return;
        }

        if (_goToObjective != null)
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
                    if (character.CurrentHull == null && !_usingOutsideDirectSwim)
                    {
                        _usingOutsideDirectSwim = true;
                        _stuckTimer = 0f;
                        _lastProgressPos = character.WorldPosition;
                        RemoveSubObjective(ref _goToObjective);
                        return;
                    }

                    _skippedTargetIds.Add(_targetEntity.ID);
                    ReleaseCurrentTargetReservation();
                    RemoveSubObjective(ref _goToObjective);
                    _targetEntity = null;
                    TransitionTo(LootPhase.SelectingTarget, "stuck_timeout");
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
            var subBounds = BotLootAndReturnHelpers.GetSubWorldBounds(_homeSub);
            Vector2 targetPos = _targetEntity.WorldPosition;
            var clearance = SubClearanceNavigator.GetClearanceWaypoint(
                character.WorldPosition.X,
                character.WorldPosition.Y,
                targetPos.X,
                targetPos.Y,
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

            var target = _targetEntity;
            ISpatialEntity goToTarget = target is Character corpse
                ? LootCorpsesHelpers.FindBestApproachEntity(character, corpse)
                : target;
            bool directSwim = _usingOutsideDirectSwim;
            bool usePathingOutside = !directSwim || !character.CanSeeTarget(goToTarget);
            float reach = target is Character corpseReach
                ? LootCorpsesHelpers.GetCorpseLootReach(corpseReach) * 0.85f
                : Math.Max(
                    Character.MaxCharacterInteractionDistance * 0.75f,
                    target is Item targetItem ? targetItem.InteractDistance : Character.MaxCharacterInteractionDistance);

            // If we already wear a suit with usable oxygen and already tried topping up this trip,
            // don't let vanilla FindDivingGear loop/abandon trying to find a fuller tank.
            bool hasSuitedUsableOxygen =
                _oxygenPrepAttemptedThisTrip &&
                HumanAIController.HasDivingSuit(character, conditionPercentage: 0f, requireOxygenTank: false, requireSuitablePressureProtection: false) &&
                BotLootAndReturnHelpers.GetTotalOxygenRatio(character) >= LootConfig.MinOxygenAbortRatio;

            TryAddSubObjective(
                ref _goToObjective,
                () => new AIObjectiveGoTo(
                    goToTarget,
                    character,
                    objectiveManager,
                    repeat: directSwim,
                    getDivingGearIfNeeded: !hasSuitedUsableOxygen,
                    minimumCloseEnoughDistance: reach)
                {
                    AllowGoingOutside = true,
                    UsePathingOutside = usePathingOutside,
                    SpeakIfFails = false
                },
                onCompleted: () =>
                {
                    RemoveSubObjective(ref _goToObjective);
                    TransitionTo(LootPhase.LootingTarget, "goto_completed");
                },
                onAbandon: () =>
                {
                    RemoveSubObjective(ref _goToObjective);
                    _homeSub = BotLootAndReturnHelpers.ResolveHomeSub(character, out var subs);
                    bool inSub = character.CurrentHull != null &&
                                 character.Submarine != null &&
                                 subs.Contains(character.Submarine);
                    bool lacksDivingSuit = !character.IsImmuneToPressure &&
                                           !HumanAIController.HasDivingSuit(character, AIObjectiveFindDivingGear.GetMinOxygen(character), requireSuitablePressureProtection: false);

                    if (inSub && lacksDivingSuit)
                    {
                        character.Speak(
                            Localization.Get("improvedbots.loot.chat.nodivinggear", "Cannot go outside to loot without a diving suit and oxygen."),
                            identifier: "improvedbots.loot.nodivinggear".ToIdentifier(),
                            minDurationBetweenSimilar: 10f);
                        ReleaseCurrentTargetReservation();
                        _targetEntity = null;
                        _noSuitRetryUntil = Timing.TotalTimeUnpaused + 15.0;
                        TransitionTo(LootPhase.Idle, "goto_abandoned_no_suit");
                        return;
                    }

                    if (character.CurrentHull == null && !_usingOutsideDirectSwim)
                    {
                        _usingOutsideDirectSwim = true;
                        _stuckTimer = 0f;
                        _lastProgressPos = character.WorldPosition;
                        return;
                    }

                    if (_targetEntity != null)
                    {
                        int attempts = _targetAttempts.TryGetValue(_targetEntity.ID, out int prev) ? prev + 1 : 1;
                        _targetAttempts[_targetEntity.ID] = attempts;

                        if (attempts < MaxTargetGoToAttempts)
                        {
                            _retryGoToCooldown = 0.5f;
                            return;
                        }

                        _skippedTargetIds.Add(_targetEntity.ID);
                    }

                    ReleaseCurrentTargetReservation();
                    _targetEntity = null;
                    TransitionTo(LootPhase.SelectingTarget, "goto_abandoned_max_attempts");
                });
        }
    }

    private void ActLootingTarget()
    {
        if (_drainingOnUnassign)
        {
            BeginDrainOnUnassign();
            return;
        }

        if (_targetEntity == null || _targetEntity.Removed)
        {
            ReleaseCurrentTargetReservation();
            _targetEntity = null;
            TransitionTo(LootPhase.SelectingTarget, "target_gone_at_loot");
            return;
        }

        _homeSub = BotLootAndReturnHelpers.ResolveHomeSub(character, _allowedSubsBuffer);
        var itemsToLoot = ResolveItemsForApproachTarget(_targetEntity, _allowedSubsBuffer);

        if (itemsToLoot.Count == 0)
        {
            ReleaseCurrentTargetReservation();
            _targetEntity = null;
            TransitionTo(LootPhase.SelectingTarget, "target_empty");
            return;
        }

        var candidates = BotLootAndReturnHelpers.ToCandidateItems(
            itemsToLoot,
            allowZeroConditionPredicate: static it => TaggedLootRegistry.IsTagged(it.ID));
        var botSlots = BotLootAndReturnHelpers.BuildBotSlotSnapshots(
            character,
            itemsToLoot,
            out var containerMap,
            includeHandSlots: true);

        var plan = LootItemSelector.PlanLooting(candidates, botSlots, allowHandSlots: true);

        var itemById = new Dictionary<ushort, Item>(itemsToLoot.Count);
        for (int i = 0; i < itemsToLoot.Count; i++)
        {
            itemById[itemsToLoot[i].ID] = itemsToLoot[i];
        }

        var untaggedIds = new List<ushort>(plan.Placements.Count);
        int transferredCount = 0;

        for (int i = 0; i < plan.Placements.Count; i++)
        {
            var placement = plan.Placements[i];
            if (!itemById.TryGetValue(placement.ItemId, out var item)) { continue; }
            if (item.Removed ||
                LootHelpers.IsItemOnAllowedSub(item, _allowedSubsBuffer) ||
                LootHelpers.IsOwnedByLivingCharacter(item))
            {
                continue;
            }

            if (BotLootAndReturnHelpers.TryExecuteTransfer(character, item, placement, containerMap, allowHandFallback: true))
            {
                // Atomic untag + tracked-loot registration prevents any drop-off race condition.
                untaggedIds.Add(item.ID);
                _lootedItemIds.Add(item.ID);
                LootCoordinator.RegisterTrackedLootItem(item.ID);
                _didAnyWorkThisRun = true;
                transferredCount++;
            }
        }

        if (untaggedIds.Count > 0)
        {
            LootCoordinator.UntagPickedUpItems(untaggedIds);
        }

        ReleaseCurrentTargetReservation();
        _targetEntity = null;

        // If we ran out of space OR couldn't fit remaining items at this target, check if anything else fits
        // (e.g. pockets full but hands empty for an ammo box, or vice versa). Only return when nothing fits!
        if (plan.RanOutOfSpace || transferredCount == 0)
        {
            var postSlots = BotLootAndReturnHelpers.BuildBotSlotSnapshots(character, Array.Empty<Item>(), out _, includeHandSlots: true);
            if (!LootItemSelector.HasAnyEmptySlot(postSlots, includeHandSlots: true))
            {
                TransitionTo(LootPhase.ReturningToSub, "inventory_and_hands_full");
                return;
            }
        }

        TransitionTo(LootPhase.SelectingTarget, transferredCount > 0 ? "looted_items_continue" : "target_unfit_continue");
    }

    private void ActReturningToSub()
    {
        _homeSub = BotLootAndReturnHelpers.ResolveHomeSub(character, _allowedSubsBuffer);
        if (character.CurrentHull != null &&
            character.Submarine != null &&
            _allowedSubsBuffer.Contains(character.Submarine))
        {
            RemoveSubObjective(ref _returnObjective);
            DecidePostReturnPhase(_allowedSubsBuffer);
            return;
        }

        if (_returnObjective == null)
        {
            var targetSub = _homeSub;
            TryAddSubObjective(
                ref _returnObjective,
                () => BotLootAndReturnHelpers.CreateReturnObjective(character, _issuer, objectiveManager, targetSub),
                onCompleted: () =>
                {
                    RemoveSubObjective(ref _returnObjective);
                    _homeSub = BotLootAndReturnHelpers.ResolveHomeSub(character, out var subs);
                    DecidePostReturnPhase(subs);
                },
                onAbandon: () =>
                {
                    RemoveSubObjective(ref _returnObjective);
                });
        }
    }

    private void DecidePostReturnPhase(HashSet<Submarine> allowedSubs)
    {
        bool moreTrips = !_drainingOnUnassign &&
                         _homeSub != null &&
                         LootHelpers.HasAnyTaggedLootInRange(character, allowedSubs, _homeSub);

        _keepSuitForNextTrip = moreTrips;

        if (!moreTrips && BotLootAndReturnHelpers.HasRemovableDivingSuit(character))
        {
            TransitionTo(LootPhase.StowingDivingSuit, "final_return_stow_suit");
            return;
        }

        if (HasAnyCarriedTrackedLoot())
        {
            if (!BotLootAndReturnHelpers.IsDrySafeHull(character.CurrentHull, character))
            {
                _dryHullAttempts = 0;
                TransitionTo(LootPhase.MovingToDryHull, moreTrips ? "between_trips_dry_hull" : "final_return_dry_hull");
            }
            else
            {
                _dropRetries = 0;
                TransitionTo(LootPhase.DroppingLoot, moreTrips ? "between_trips_drop" : "final_return_drop");
            }
            return;
        }

        if (_drainingOnUnassign)
        {
            FinishCompletely("unassign_returned_empty");
            return;
        }

        if (moreTrips)
        {
            TransitionTo(LootPhase.SelectingTarget, "returned_empty_more_trips");
            return;
        }

        EnterIdleOrCleanup("returned_nothing_left");
    }

    private void ActMovingToDryHull()
    {
        _homeSub = BotLootAndReturnHelpers.ResolveHomeSub(character, out var allowedSubs);
        if (character.CurrentHull == null || character.Submarine == null || !allowedSubs.Contains(character.Submarine))
        {
            RemoveSubObjective(ref _goToObjective);
            TransitionTo(LootPhase.ReturningToSub, "left_sub_while_moving_dry");
            return;
        }

        if (BotLootAndReturnHelpers.IsDrySafeHull(character.CurrentHull, character))
        {
            RemoveSubObjective(ref _goToObjective);
            _dropRetries = 0;
            TransitionTo(LootPhase.DroppingLoot, "arrived_dry_hull");
            return;
        }

        if (_goToObjective == null)
        {
            Hull? dryHull = BotLootAndReturnHelpers.FindNearestDrySafeInteriorHull(character, character.Submarine);
            if (dryHull == null || dryHull == character.CurrentHull)
            {
                _dropRetries = 0;
                TransitionTo(LootPhase.DroppingLoot, "no_other_dry_hull");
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
                    _dropRetries = 0;
                    TransitionTo(LootPhase.DroppingLoot, "dry_hull_goto_completed");
                },
                onAbandon: () =>
                {
                    RemoveSubObjective(ref _goToObjective);
                    _dryHullAttempts++;
                    if (_dryHullAttempts >= MaxDryHullAttempts)
                    {
                        _dropRetries = 0;
                        TransitionTo(LootPhase.DroppingLoot, "dry_hull_abandoned");
                    }
                });
        }
    }

    private void ActStowingDivingSuit()
    {
        _homeSub = BotLootAndReturnHelpers.ResolveHomeSub(character, out var allowedSubs);
        if (!BotLootAndReturnHelpers.HasRemovableDivingSuit(character))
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
            Item? locker = BotLootAndReturnHelpers.FindDivingSuitLocker(character, divingSuit, allowedSubs);
            var lockerContainer = locker?.GetComponent<ItemContainer>();
            if (lockerContainer == null)
            {
                if (BotLootAndReturnHelpers.IsSafeToStowSuitHull(character.CurrentHull, character) &&
                    BotLootAndReturnHelpers.ShouldRemoveDivingSuit(character, character.CurrentHull, out _))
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
                        BotLootAndReturnHelpers.IsSafeToStowSuitHull(character.CurrentHull, character) &&
                        BotLootAndReturnHelpers.ShouldRemoveDivingSuit(character, character.CurrentHull, out _))
                    {
                        divingSuit.Drop(character);
                    }
                    HumanAIController.ReequipUnequipped();
                    TransitionAfterStowingSuit("suit_stow_abandoned");
                });
        }
    }

    private void TransitionAfterStowingSuit(string reason)
    {
        if (HasAnyCarriedTrackedLoot())
        {
            if (!BotLootAndReturnHelpers.IsDrySafeHull(character.CurrentHull, character))
            {
                _dryHullAttempts = 0;
                TransitionTo(LootPhase.MovingToDryHull, reason);
            }
            else
            {
                _dropRetries = 0;
                TransitionTo(LootPhase.DroppingLoot, reason);
            }
            return;
        }

        if (_drainingOnUnassign)
        {
            FinishCompletely("unassign_stowed_no_loot");
            return;
        }

        EnterIdleOrCleanup(reason);
    }

    private void ActDroppingLoot()
    {
        if (!_keepSuitForNextTrip &&
            BotLootAndReturnHelpers.ShouldRemoveDivingSuit(character, character.CurrentHull, out var leftoverSuit) &&
            leftoverSuit != null)
        {
            leftoverSuit.Drop(character);
            HumanAIController.ReequipUnequipped();
        }

        if (character.Inventory != null && _lootedItemIds.Count > 0)
        {
            var carried = character.Inventory
                .FindAllItems(it => it != null && !it.Removed && _lootedItemIds.Contains(it.ID), recursive: true)
                .ToList();

            for (int i = 0; i < carried.Count; i++)
            {
                Item item = carried[i];
                if (item.Removed) { continue; }
                item.Drop(character, createNetworkEvent: true, setTransform: true);
            }

            // Verification barrier: only release tracked IDs confirmed no longer in character's inventory.
            var stillCarriedIds = new HashSet<ushort>();
            foreach (Item remaining in character.Inventory.FindAllItems(
                         it => it != null && !it.Removed && _lootedItemIds.Contains(it.ID),
                         recursive: true))
            {
                stillCarriedIds.Add(remaining.ID);
            }

            var confirmedDropped = new List<ushort>();
            foreach (ushort id in _lootedItemIds)
            {
                if (!stillCarriedIds.Contains(id))
                {
                    confirmedDropped.Add(id);
                }
            }

            for (int i = 0; i < confirmedDropped.Count; i++)
            {
                ushort droppedId = confirmedDropped[i];
                _lootedItemIds.Remove(droppedId);
                LootCoordinator.UnregisterTrackedLootItem(droppedId);
            }

            if (stillCarriedIds.Count > 0 && _dropRetries < MaxDropRetries)
            {
                _dropRetries++;
                return;
            }

            // Safety fallback if an item refused to drop after MaxDropRetries.
            if (stillCarriedIds.Count > 0)
            {
                ClearAllTrackedLootRegistrations();
            }
        }

        _settleTimer = LootConfig.PostDropSettleSeconds;
        TransitionTo(LootPhase.PostDropSettle, "loot_verified_dropped");
    }

    private void ActPostDropSettle(float deltaTime)
    {
        _settleTimer -= deltaTime;
        if (_settleTimer > 0f)
        {
            return;
        }

        if (_drainingOnUnassign)
        {
            FinishCompletely("unassign_drop_settled");
            return;
        }

        _skippedTargetIds.Clear();
        _targetAttempts.Clear();

        _homeSub = BotLootAndReturnHelpers.ResolveHomeSub(character, out var allowedSubs);
        bool moreTrips = _homeSub != null && LootHelpers.HasAnyTaggedLootInRange(character, allowedSubs, _homeSub);

        if (moreTrips)
        {
            TransitionTo(LootPhase.SelectingTarget, "next_trip_after_settle");
            return;
        }

        // No more targets left; if we kept our suit on expecting another trip, stow it now!
        _keepSuitForNextTrip = false;
        if (BotLootAndReturnHelpers.HasRemovableDivingSuit(character))
        {
            TransitionTo(LootPhase.StowingDivingSuit, "nothing_left_stow_suit");
            return;
        }

        EnterIdleOrCleanup("nothing_left_after_drop");
    }

    private void EnterIdleOrCleanup(string reason)
    {
        _keepSuitForNextTrip = false;
        ReleaseCurrentTargetReservation();
        _targetEntity = null;

        if (_drainingOnUnassign)
        {
            FinishCompletely("draining_idle_finish");
            return;
        }

        if (_didAnyWorkThisRun)
        {
            _didAnyWorkThisRun = false;
            character.Speak(
                Localization.Get("improvedbots.loot.chat.nothingleft", "Nothing left to loot."),
                identifier: "improvedbots.loot.nothingleft".ToIdentifier(),
                minDurationBetweenSimilar: 5f);
        }

        TransitionTo(LootPhase.Idle, reason);
    }

    private void FinishCompletely(string reason)
    {
        ReleaseCurrentTargetReservation();
        _targetEntity = null;
        RemoveSubObjective(ref _goToObjective);
        RemoveSubObjective(ref _returnObjective);
        RemoveSubObjective(ref _stowSuitObjective);
        RemoveSubObjective(ref _oxygenGearObjective);
        ClearAllTrackedLootRegistrations();
        TransitionTo(LootPhase.Completed, reason);
        IsCompleted = true;
        LootCoordinator.OnObjectiveFinished(character);
    }

    private bool HasAnyCarriedTrackedLoot()
    {
        if (character.Inventory == null || _lootedItemIds.Count == 0)
        {
            return false;
        }

        return character.Inventory.FindItem(
            it => it != null && !it.Removed && _lootedItemIds.Contains(it.ID),
            recursive: true) != null;
    }

    private List<Item> ResolveItemsForApproachTarget(Entity approach, HashSet<Submarine> allowedSubs)
    {
        var result = new List<Item>();
        if (approach == null || approach.Removed) { return result; }

        if (approach is Character corpse)
        {
            if (LootHelpers.IsCorpseOnAllowedSub(corpse, allowedSubs) ||
                corpse.Inventory == null ||
                !corpse.IsInventoryAccessibleTo(character))
            {
                return result;
            }

            // Only individually tagged items inside the corpse inventory are loot targets.
            CollectTaggedItemsFromCorpseInventory(corpse, new HashSet<ushort>(), result);
            return result;
        }

        if (approach is not Item approachItem) { return result; }
        if (LootHelpers.IsItemOnAllowedSub(approachItem, allowedSubs) ||
            LootHelpers.IsOwnedByLivingCharacter(approachItem))
        {
            return result;
        }

        var itemSeen = new HashSet<ushort>();
        if (BotLootAndReturnHelpers.IsStorageContainerItem(approachItem, out _))
        {
            // Containers themselves are never tagged — collect only individually tagged items inside.
            CollectTaggedChildrenRecursive(approachItem, itemSeen, result, depth: 0);
        }
        else if (TaggedLootRegistry.IsTagged(approachItem.ID) &&
                 approachItem.GetComponent<Pickable>() != null &&
                 approachItem.IsInteractable(character) &&
                 !approachItem.IsHidden &&
                 !approachItem.IsStuckInHandSlot)
        {
            result.Add(approachItem);
        }

        return result;
    }

    private void CollectTaggedItemsFromCorpseInventory(Character corpse, HashSet<ushort> seen, List<Item> result)
    {
        if (corpse?.Inventory == null) { return; }

        var inv = corpse.Inventory;
        for (int i = 0; i < inv.Capacity; i++)
        {
            if (CharacterInventory.HealthInterfaceSlots.HasFlag(inv.SlotTypes[i]))
            {
                continue;
            }

            foreach (Item child in inv.GetItemsAt(i))
            {
                if (child == null || child.Removed) { continue; }
                if (!child.IsInteractable(character) || child.IsHidden || child.IsStuckInHandSlot) { continue; }

                if (BotLootAndReturnHelpers.IsStorageContainerItem(child, out _))
                {
                    CollectTaggedChildrenRecursive(child, seen, result, depth: 0);
                }
                else if (TaggedLootRegistry.IsTagged(child.ID) &&
                         child.GetComponent<Pickable>() != null &&
                         seen.Add(child.ID))
                {
                    result.Add(child);
                }
            }
        }
    }

    private void CollectTaggedChildrenRecursive(Item containerItem, HashSet<ushort> seen, List<Item> result, int depth)
    {
        if (containerItem == null || containerItem.Removed || depth > 5) { return; }
        if (!BotLootAndReturnHelpers.IsStorageContainerItem(containerItem, out var container) || container?.Inventory == null)
        {
            return;
        }

        var inv = container.Inventory;
        for (int i = 0; i < inv.Capacity; i++)
        {
            foreach (Item child in inv.GetItemsAt(i))
            {
                if (child == null || child.Removed) { continue; }
                if (!child.IsInteractable(character) || child.IsHidden || child.IsStuckInHandSlot) { continue; }

                if (BotLootAndReturnHelpers.IsStorageContainerItem(child, out _))
                {
                    CollectTaggedChildrenRecursive(child, seen, result, depth + 1);
                }
                else if (TaggedLootRegistry.IsTagged(child.ID) &&
                         child.GetComponent<Pickable>() != null &&
                         seen.Add(child.ID))
                {
                    result.Add(child);
                }
            }
        }
    }

    private bool IsCurrentTargetStillValid(HashSet<Submarine> allowedSubs, double now)
    {
        if (_targetEntity == null || _targetEntity.Removed || _homeSub == null) { return false; }

        var items = ResolveItemsForApproachTarget(_targetEntity, allowedSubs);
        if (items.Count == 0) { return false; }

        var candidates = BotLootAndReturnHelpers.ToCandidateItems(
            items,
            allowZeroConditionPredicate: static it => TaggedLootRegistry.IsTagged(it.ID));
        var botSlots = BotLootAndReturnHelpers.BuildBotSlotSnapshots(character, items, out _, includeHandSlots: true);
        bool canFit = LootItemSelector.CanAnyItemFit(candidates, botSlots, allowHandSlots: true);

        Vector2 pos = _targetEntity.WorldPosition;
        bool isMultiItemContainer =
            (_targetEntity is Item targetItem && BotLootAndReturnHelpers.IsStorageContainerItem(targetItem, out _) && items.Count > 1) ||
            (_targetEntity is Character && items.Count > 1);
        bool onForbiddenSub = _targetEntity is Item forbiddenItem
            ? LootHelpers.IsItemOnAllowedSub(forbiddenItem, allowedSubs)
            : _targetEntity is Character forbiddenCorpse &&
              LootHelpers.IsCorpseOnAllowedSub(forbiddenCorpse, allowedSubs);
        var snapshot = new LootTargetSnapshot(
            _targetEntity.ID,
            pos.X,
            pos.Y,
            IsOnAllowedSub: onForbiddenSub,
            HasLootableItems: true,
            CanFitInBotInventory: canFit,
            IsSharedContainerFallback: isMultiItemContainer);

        var bounds = BotLootAndReturnHelpers.GetSubWorldBounds(_homeSub);
        return LootTargetSelector.IsStillValidActiveTarget(
            in snapshot,
            bounds,
            LootSettings.RangeDisplayUnits,
            LootConfig.ActiveTargetHysteresisMeters * LootConfig.DisplayUnitsPerMeter,
            character.ID,
            LootCoordinator.Reservations,
            now);
    }

    private void ReleaseCurrentTargetReservation()
    {
        if (_targetEntity != null)
        {
            LootCoordinator.Reservations.Release(_targetEntity.ID, character.ID);
        }
    }

    private void ClearAllTrackedLootRegistrations()
    {
        foreach (ushort id in _lootedItemIds)
        {
            LootCoordinator.UnregisterTrackedLootItem(id);
        }
        _lootedItemIds.Clear();
    }
}
