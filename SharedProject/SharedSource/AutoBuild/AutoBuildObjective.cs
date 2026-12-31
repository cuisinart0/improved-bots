using System;
using System.Collections.Generic;
using System.Linq;
using ImprovedBots.Common;
using ImprovedBots.Core.AutoBuild;
using ImprovedBots.Loadout;
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;

namespace ImprovedBots.AutoBuild;

/// <summary>
/// AI objective executing an assigned <see cref="AutoBuildJob"/>: hauling ingredients,
/// clearing machine space, starting/waiting on fabricators, storing outputs via
/// <see cref="HumanAIController.FindSuitableContainer"/>, and loading deconstructors.
/// </summary>
public sealed class AutoBuildObjective : AIObjective
{
    public const float DefaultBasePriority = AutoBuildPreemptionScan.BasePriority;
    public const float PowerLossYieldSeconds = 10f;

    public override Identifier Identifier { get; set; } = "improvedbots.autobuild".ToIdentifier();
    public override bool ForceRun => true;
    public override bool AllowMultipleInstances => false;
    protected override bool AllowOutsideSubmarine => false;
    protected override bool AllowInFriendlySubs => true;
    protected override bool RequireOneHandAvailable => true;
    protected override bool RequireBothHandsAvailable => _needBothHands;

    public Guid? ActiveJobId { get; private set; }

    private AIObjectiveGoTo? _goToObjective;
    private bool _needBothHands;
    private int _findContainerIndex;
    private Item? _targetStoreContainer;
    private readonly List<Item> _ignoredContainers = new();
    private readonly HashSet<Submarine> _allowedSubsBuffer = new();
    private readonly List<Item> _carriedBuffer = new();
    private readonly List<Item> _uncarriedBuffer = new();

    public AutoBuildObjective(Character character, AIObjectiveManager objectiveManager, float priorityModifier = 1f)
        : base(character, objectiveManager, priorityModifier)
    {
        AbandonIfDisallowed = false;
    }

    public void SetJob(Guid jobId)
    {
        if (ActiveJobId != jobId)
        {
            ActiveJobId = jobId;
            _goToObjective = null;
            subObjectives.Clear();
            _findContainerIndex = 0;
            _targetStoreContainer = null;
            _ignoredContainers.Clear();
            _needBothHands = false;
        }
    }

    public void ClearJob(bool resort = true)
    {
        ActiveJobId = null;
        _goToObjective = null;
        subObjectives.Clear();
        _findContainerIndex = 0;
        _targetStoreContainer = null;
        _ignoredContainers.Clear();
        _needBothHands = false;
        // Drop back to the standing Operate Reactor / turret order promptly, but never sort
        // objectives while the bot is dead/being removed or after GameSession teardown (e.g. mainmenu),
        // where vanilla AIObjective.IsIgnoredAtOutpost() dereferences GameMain.GameSession.
        if (resort &&
            GameMain.GameSession?.IsRunning == true &&
            character != null && !character.Removed && !character.IsDead)
        {
            objectiveManager.SortObjectives();
        }
    }

    protected override float GetPriority()
    {
        if (!IsAllowed || !ActiveJobId.HasValue) { return 0f; }
        if (AutoBuildHelpers.AnyEnemiesAboard) { return 0f; }

        var job = AutoBuildCoordinator.GetJob(ActiveJobId.Value);
        if (job == null || job.AssignedBotId != character.ID ||
            job.Phase is AutoBuildJobPhase.Completed or AutoBuildJobPhase.Cancelled)
        {
            return 0f;
        }

        if (character.Removed || character.IsDead || !character.IsBot || character.IsPlayer ||
            character.IsUnconscious || character.Stun > 0f || character.IsRagdolled || character.IsHandcuffed)
        {
            return 0f;
        }

#if CLIENT
        if (Character.Controlled == character) { return 0f; }
#endif

        // Same rule as IsBotBusyForAutoBuild: stay at base priority when a real order, gear-up,
        // repair, or other hard blocker is present. Otherwise sit just above background loadout
        // and an idle safe turret so those can be interrupted.
        return AutoBuildBotActivity.Scan(objectiveManager)
            .ResolveRunPriority(AIObjectiveManager.EmergencyObjectivePriority - 1f);
    }

    public override void Reset()
    {
        base.Reset();
        _goToObjective = null;
    }

    protected override bool CheckObjectiveState() => false;

    public override void OnDeselected()
    {
        base.OnDeselected();
        if (!ActiveJobId.HasValue) { return; }

        var job = AutoBuildCoordinator.GetJob(ActiveJobId.Value);
        if (job == null) { return; }

        if (!job.FabricationStarted)
        {
            AutoBuildCoordinator.DetachBotFromJob(job.Id, abortIfUnstarted: true);
            ClearJob(resort: false);
            return;
        }

        if (job.Phase is AutoBuildJobPhase.WaitingForFabricator or AutoBuildJobPhase.CollectingOutput or AutoBuildJobPhase.StoringOutput &&
            !AutoBuildCoordinator.IsProducedOutputCarriedByLivingCharacter(job))
        {
            // Leave fabricator/output alive and hand off collection to a free bot.
            // If this bot is already carrying the produced output in its own inventory,
            // keep AssignedBotId so no other bot gets sent to take items from a living crewmate.
            AutoBuildCoordinator.DetachBotFromJob(job.Id, abortIfUnstarted: false);
            ClearJob(resort: false);
        }
    }

    protected override void Act(float deltaTime)
    {
        if (!ActiveJobId.HasValue)
        {
            ClearJob();
            return;
        }

        var job = AutoBuildCoordinator.GetJob(ActiveJobId.Value);
        if (job == null || job.AssignedBotId != character.ID)
        {
            ClearJob();
            return;
        }

        SubmarineHelpers.FillAllowedSubmarines(_allowedSubsBuffer, character.TeamID);
        if (!AutoBuildHelpers.IsSubmarineBotEligible(character, _allowedSubsBuffer))
        {
            AutoBuildCoordinator.DetachBotFromJob(job.Id, abortIfUnstarted: true);
            ClearJob();
            return;
        }

        switch (job.Phase)
        {
            case AutoBuildJobPhase.GatheringIngredients:
                ActGatherIngredients(job, _allowedSubsBuffer);
                break;
            case AutoBuildJobPhase.ClearingMachine:
                ActClearMachineOutput(job);
                break;
            case AutoBuildJobPhase.StartingFabricator:
                ActStartFabricator(job);
                break;
            case AutoBuildJobPhase.WaitingForFabricator:
                ActWaitForFabricator(job);
                break;
            case AutoBuildJobPhase.CollectingOutput:
            case AutoBuildJobPhase.StoringOutput:
                ActCollectAndStoreOutput(job, _allowedSubsBuffer);
                break;
            case AutoBuildJobPhase.DeconstructingItem:
                ActDeconstructItem(job, _allowedSubsBuffer);
                break;
            default:
                ClearJob();
                break;
        }
    }

    private void ActGatherIngredients(AutoBuildJob job, HashSet<Submarine> allowedSubs)
    {
        var fab = GetFabricator(job.MachineItemId);
        if (fab == null || AutoBuildHelpers.IsSelectedByPlayer(fab.Item))
        {
            AbortJob(job);
            return;
        }

        // Collect all remaining reserved ingredients not yet in fabricator InputContainer or linked containers.
        var carried = _carriedBuffer;
        var uncarried = _uncarriedBuffer;
        carried.Clear();
        uncarried.Clear();
        for (int i = 0; i < job.ReservedIngredientIds.Count; i++)
        {
            var candidate = Entity.FindEntityByID(job.ReservedIngredientIds[i]) as Item;
            if (candidate == null || candidate.Removed)
            {
                AbortJob(job);
                return;
            }
            bool requireInputStaging = job.ExcludedIngredientIds is { Count: > 0 };
            if (requireInputStaging
                ? candidate.ParentInventory == fab.InputContainer.Inventory
                : AutoBuildHelpers.IsInFabricatorInputOrLinked(candidate, fab))
            {
                continue;
            }

            if (candidate.GetRootInventoryOwner() == character)
            {
                carried.Add(candidate);
            }
            else
            {
                uncarried.Add(candidate);
            }
        }

        if (carried.Count == 0 && uncarried.Count == 0)
        {
            job.Phase = AutoBuildJobPhase.ClearingMachine;
            return;
        }

        // Deposit any carried ingredients if we are already at the fabricator.
        if (carried.Count > 0 && IsWithinReach(fab.Item))
        {
            if (AutoBuildHelpers.IsSelectedByPlayer(fab.Item))
            {
                AbortJob(job);
                return;
            }

            for (int i = 0; i < carried.Count; i++)
            {
                var ing = carried[i];
                if (!EnsureContainerSpaceFor(fab.InputContainer, ing, job.ReservedIngredientIds) ||
                    !fab.InputContainer.Inventory.TryPutItem(ing, character, createNetworkEvent: true))
                {
                    AbortJob(job);
                    return;
                }
            }

            _needBothHands = false;
            if (uncarried.Count == 0)
            {
                job.Phase = AutoBuildJobPhase.ClearingMachine;
            }
            return;
        }

        // If carrying items and no uncarried items remain (or none are within reach), head to the fabricator.
        if (uncarried.Count == 0)
        {
            if (!HasActiveGoTo())
            {
                NavigateTo(fab.Item, null, () =>
                {
                    AutoBuildCoordinator.MarkEntityUnreachableForBot(character.ID, fab.Item.ID, Timing.TotalTimeUnpaused);
                    AbortJob(job);
                });
            }
            return;
        }

        if (carried.Count > 0)
        {
            if (!_needBothHands && TryAcquireReachableIngredients(uncarried, out bool pickedAny) && pickedAny)
            {
                return;
            }

            if (!HasActiveGoTo())
            {
                NavigateTo(fab.Item, null, () =>
                {
                    AutoBuildCoordinator.MarkEntityUnreachableForBot(character.ID, fab.Item.ID, Timing.TotalTimeUnpaused);
                    AbortJob(job);
                });
            }
            return;
        }

        // Nothing carried yet: pick up from the first uncarried ingredient's location (batching any others in reach).
        Item firstIng = uncarried[0];
        _needBothHands = RequiresTwoHands(firstIng);
        Entity rootOwner = firstIng.GetRootInventoryOwner() ?? firstIng;
        Hull? targetHull = (rootOwner as Item)?.CurrentHull ?? firstIng.CurrentHull;
        if (HullSafetyHelpers.IsHullHazardous(targetHull, character) || HullSafetyHelpers.HullHasEnemy(targetHull, character))
        {
            AbortJob(job);
            return;
        }

        if (IsInDirectReach(rootOwner, targetHull))
        {
            if (!TryAcquireReachableIngredients(uncarried, out bool pickedAny) || !pickedAny)
            {
                AbortJob(job);
            }
            return;
        }

        if (!HasActiveGoTo())
        {
            NavigateTo(rootOwner, () =>
            {
                TryAcquireReachableIngredients(_uncarriedBuffer, out _);
            }, () =>
            {
                AutoBuildCoordinator.MarkEntityUnreachableForBot(character.ID, rootOwner.ID, Timing.TotalTimeUnpaused);
                AbortJob(job);
            });
        }
    }

    private bool TryAcquireReachableIngredients(List<Item> uncarried, out bool pickedAny)
    {
        pickedAny = false;
        for (int i = 0; i < uncarried.Count; i++)
        {
            var ing = uncarried[i];
            if (ing == null || ing.Removed || ing.GetRootInventoryOwner() == character) { continue; }

            Entity root = ing.GetRootInventoryOwner() ?? ing;
            Hull? hull = (root as Item)?.CurrentHull ?? ing.CurrentHull;
            if (HullSafetyHelpers.IsHullHazardous(hull, character) || HullSafetyHelpers.HullHasEnemy(hull, character))
            {
                continue;
            }
            if (!IsInDirectReach(root, hull)) { continue; }

            bool twoHanded = RequiresTwoHands(ing);
            if (twoHanded && pickedAny)
            {
                break;
            }

            if (TryAcquireItem(ing))
            {
                pickedAny = true;
                if (twoHanded)
                {
                    _needBothHands = true;
                    break;
                }
            }
            else if (pickedAny)
            {
                // Inventory full for additional items; head back to deposit what we already grabbed.
                break;
            }
        }
        return pickedAny;
    }

    private void ActClearMachineOutput(AutoBuildJob job)
    {
        var fab = GetFabricator(job.MachineItemId);
        if (fab == null || AutoBuildHelpers.IsSelectedByPlayer(fab.Item))
        {
            AbortJob(job);
            return;
        }

        var recipes = FabricatorAccess.GetRecipes(fab);
        if (!recipes.TryGetValue(job.RecipeHash, out var recipe))
        {
            AbortJob(job);
            return;
        }

        // When exclusions are active, drop any unreserved excluded items from InputContainer
        // so Fabricator.StartFabricating cannot consume them (InputContainer has highest sort priority).
        if (job.ExcludedIngredientIds is { Count: > 0 })
        {
            List<Item>? excludedInInput = null;
            foreach (var item in fab.InputContainer.Inventory.AllItemsMod)
            {
                if (item == null || item.Removed || item.Illegitimate) { continue; }
                if (job.ReservedIngredientIds.Contains(item.ID)) { continue; }
                if (job.ExcludedIngredientIds.Contains(item.Prefab.Identifier.Value))
                {
                    excludedInInput ??= new List<Item>();
                    excludedInInput.Add(item);
                }
            }

            if (excludedInInput != null && excludedInInput.Count > 0)
            {
                if (!IsWithinReach(fab.Item))
                {
                    if (!HasActiveGoTo())
                    {
                        NavigateTo(fab.Item, null, () =>
                        {
                            AutoBuildCoordinator.MarkEntityUnreachableForBot(character.ID, fab.Item.ID, Timing.TotalTimeUnpaused);
                            AbortJob(job);
                        });
                    }
                    return;
                }

                for (int i = 0; i < excludedInInput.Count; i++)
                {
                    excludedInInput[i].Drop(character, createNetworkEvent: true);
                }
            }
        }

        bool needsOutputSpace =
            fab.OutputContainer.Inventory.IsFull(takeStacksIntoAccount: false) ||
            !fab.OutputContainer.Inventory.CanProbablyBePut(recipe.TargetItem, recipe.OutCondition * recipe.TargetItem.Health);

        if (needsOutputSpace)
        {
            if (!IsWithinReach(fab.Item))
            {
                if (!HasActiveGoTo())
                {
                    NavigateTo(fab.Item, null, () =>
                {
                    AutoBuildCoordinator.MarkEntityUnreachableForBot(character.ID, fab.Item.ID, Timing.TotalTimeUnpaused);
                    AbortJob(job);
                });
                }
                return;
            }

            // Drop blocking non-illegitimate items on floor to make output room (never touch outpost-owned items).
            var items = new List<Item>(fab.OutputContainer.Inventory.AllItemsMod);
            for (int i = items.Count - 1; i >= 0; i--)
            {
                var blocking = items[i];
                if (blocking != null && !blocking.Removed && !blocking.Illegitimate)
                {
                    blocking.Drop(character, createNetworkEvent: true);
                    if (!fab.OutputContainer.Inventory.IsFull(takeStacksIntoAccount: false) &&
                        fab.OutputContainer.Inventory.CanProbablyBePut(recipe.TargetItem, recipe.OutCondition * recipe.TargetItem.Health))
                    {
                        break;
                    }
                }
            }

            if (!fab.OutputContainer.Inventory.CanProbablyBePut(recipe.TargetItem, recipe.OutCondition * recipe.TargetItem.Health))
            {
                AbortJob(job);
                return;
            }
        }

        job.Phase = AutoBuildJobPhase.StartingFabricator;
    }

    private void ActStartFabricator(AutoBuildJob job)
    {
        var fab = GetFabricator(job.MachineItemId);
        if (fab == null || AutoBuildHelpers.IsSelectedByPlayer(fab.Item) || fab.IsActive)
        {
            AbortJob(job);
            return;
        }

        if (!IsWithinReach(fab.Item))
        {
            if (!HasActiveGoTo())
            {
                NavigateTo(fab.Item, null, () =>
                {
                    AutoBuildCoordinator.MarkEntityUnreachableForBot(character.ID, fab.Item.ID, Timing.TotalTimeUnpaused);
                    AbortJob(job);
                });
            }
            return;
        }

        if (!fab.HasPower)
        {
            AbortJob(job);
            return;
        }

        var recipes = FabricatorAccess.GetRecipes(fab);
        if (!recipes.TryGetValue(job.RecipeHash, out var recipe))
        {
            AbortJob(job);
            return;
        }

        AutoBuildCoordinator.HookFabricatorOutput(fab, job);
        FabricatorAccess.StartFabricating(fab, recipe, character);

        if (!fab.IsActive)
        {
            AbortJob(job);
            return;
        }

        job.FabricationStarted = true;
        job.Phase = AutoBuildJobPhase.WaitingForFabricator;
        job.PowerLostSince = 0.0;

        string itemName = recipe.TargetItem.Name.Value;
        if (job.Kind == AutoBuildActionKind.QualityReplace)
        {
            string msg = Localization.GetFormatted("improvedbots.autobuild.chat.upgrading", ("[itemname]", itemName)).Value;
            if (!string.IsNullOrWhiteSpace(msg))
            {
                character.Speak(msg, delay: 1f, identifier: "improvedbots.autobuild.start".ToIdentifier(), minDurationBetweenSimilar: 5f);
            }
        }
        else
        {
            string msg = Localization.GetFormatted("improvedbots.autobuild.chat.building", ("[itemname]", itemName)).Value;
            if (!string.IsNullOrWhiteSpace(msg))
            {
                character.Speak(msg, delay: 1f, identifier: "improvedbots.autobuild.start".ToIdentifier(), minDurationBetweenSimilar: 5f);
            }
        }
    }

    private void ActWaitForFabricator(AutoBuildJob job)
    {
        var fab = GetFabricator(job.MachineItemId);
        if (fab == null)
        {
            AutoBuildCoordinator.CancelJob(job.Id, cancelFabricatorIfActive: false);
            ClearJob();
            return;
        }

        if (job.ProducedItemIds.Count > 0)
        {
            job.Phase = AutoBuildJobPhase.CollectingOutput;
            return;
        }

        if (FabricatorAccess.IsPaused(fab))
        {
            double now = Timing.TotalTimeUnpaused;
            if (job.PowerLostSince <= 0.0)
            {
                job.PowerLostSince = now;
            }
            else if (now - job.PowerLostSince > PowerLossYieldSeconds)
            {
                // Yield bot so it can go fix the reactor, leaving ActiveFabricatorJob alive.
                AutoBuildCoordinator.DetachBotFromJob(job.Id, abortIfUnstarted: false);
                ClearJob();
                return;
            }
        }
        else
        {
            job.PowerLostSince = 0.0;
        }

        if (!IsWithinReach(fab.Item))
        {
            if (!HasActiveGoTo())
            {
                NavigateTo(fab.Item, null, () =>
                {
                    AutoBuildCoordinator.MarkEntityUnreachableForBot(character.ID, fab.Item.ID, Timing.TotalTimeUnpaused);
                    AutoBuildCoordinator.DetachBotFromJob(job.Id, abortIfUnstarted: false);
                    ClearJob(resort: false);
                });
            }
            return;
        }

        character.AIController.SteeringManager.Reset();
    }

    private void ActCollectAndStoreOutput(AutoBuildJob job, HashSet<Submarine> allowedSubs)
    {
        if (job.ProducedItemIds.Count == 0)
        {
            (character.AIController as HumanAIController)?.ReequipUnequipped();
            AutoBuildCoordinator.CompleteJob(job.Id);
            ClearJob();
            return;
        }

        ushort targetId = job.ProducedItemIds[0];
        if (Entity.FindEntityByID(targetId) is not Item outItem || outItem.Removed)
        {
            job.ProducedItemIds.RemoveAt(0);
            return;
        }

        // Quality replacement evaluation on produced output items.
        // Once a batch is judged failed (QualityReplaceFailed), every remaining item in
        // ProducedItemIds must also be deconstructed or dropped rather than stored as a success.
        if (job.Kind == AutoBuildActionKind.QualityReplace && (job.TargetOldItemId.HasValue || job.QualityReplaceFailed))
        {
            if (!job.QualityReplaceFailed && job.TargetOldItemId.HasValue && outItem.Quality > job.TargetOldItemQuality)
            {
                AutoBuildCoordinator.RetryTracker.RecordSuccess(job.TargetOldItemId.Value);
                if (!StoreSingleItem(outItem, allowedSubs, out bool waiting))
                {
                    if (waiting) { return; }
                }
                job.ProducedItemIds.RemoveAt(0);
                ResetStoreContainerSearch();

                if (job.ProducedItemIds.Count == 0)
                {
                    // Now deconstruct the old lower-quality item
                    var decons = AutoBuildHelpers.FindOnboardNormalDeconstructors(allowedSubs);
                    var freeDecon = decons.Find(d =>
                        !d.IsActive &&
                        !AutoBuildHelpers.IsSelectedByPlayer(d.Item) &&
                        !AutoBuildCoordinator.Reservations.IsMachineReservedByOtherJob(d.Item.ID, job.Id, Timing.TotalTimeUnpaused));
                    if (freeDecon != null &&
                        AutoBuildCoordinator.Reservations.TryReserveMachine(freeDecon.Item.ID, job.Id, character.ID, Timing.TotalTimeUnpaused))
                    {
                        job.MachineItemId = freeDecon.Item.ID;
                        job.TargetDeconstructItemId = job.TargetOldItemId;
                        job.TargetOldItemId = null;
                        job.Phase = AutoBuildJobPhase.DeconstructingItem;
                        ResetStoreContainerSearch();
                        return;
                    }

                    // No deconstructor currently free: finish cleanly; Max/next scan or manual cleanup handles old item.
                    (character.AIController as HumanAIController)?.ReequipUnequipped();
                    AutoBuildCoordinator.CompleteJob(job.Id);
                    ClearJob();
                }
                return;
            }
            else
            {
                if (!job.QualityReplaceFailed)
                {
                    job.QualityReplaceFailed = true;
                    if (job.TargetOldItemId.HasValue)
                    {
                        AutoBuildCoordinator.RetryTracker.RecordFailure(
                            job.TargetOldItemId.Value,
                            job.BotCapabilitySignature,
                            Timing.TotalTimeUnpaused);
                    }
                    job.TargetOldItemId = null;
                }

                job.ProducedItemIds.RemoveAt(0);

                var decons = AutoBuildHelpers.FindOnboardNormalDeconstructors(allowedSubs);
                var freeDecon = decons.Find(d =>
                    !d.IsActive &&
                    !AutoBuildHelpers.IsSelectedByPlayer(d.Item) &&
                    !AutoBuildCoordinator.Reservations.IsMachineReservedByOtherJob(d.Item.ID, job.Id, Timing.TotalTimeUnpaused));
                if (freeDecon != null &&
                    AutoBuildCoordinator.Reservations.TryReserveMachine(freeDecon.Item.ID, job.Id, character.ID, Timing.TotalTimeUnpaused))
                {
                    job.MachineItemId = freeDecon.Item.ID;
                    job.TargetDeconstructItemId = outItem.ID;
                    job.Phase = AutoBuildJobPhase.DeconstructingItem;
                    ResetStoreContainerSearch();
                    return;
                }

                // Fallback: drop failed roll next to fabricator if no deconstructor is free.
                // Keep processing remaining items in ProducedItemIds before completing the job.
                outItem.Drop(character, createNetworkEvent: true);
                ResetStoreContainerSearch();
                if (job.ProducedItemIds.Count == 0)
                {
                    (character.AIController as HumanAIController)?.ReequipUnequipped();
                    AutoBuildCoordinator.CompleteJob(job.Id);
                    ClearJob();
                }
                return;
            }
        }

        // Standard Build output storage
        if (!StoreSingleItem(outItem, allowedSubs, out bool isWaiting))
        {
            if (isWaiting) { return; }
        }

        job.ProducedItemIds.RemoveAt(0);
        ResetStoreContainerSearch();

        if (job.ProducedItemIds.Count == 0)
        {
            string msg = Localization.GetFormatted("improvedbots.autobuild.chat.finished", ("[itemname]", outItem.Prefab.Name.Value)).Value;
            if (!string.IsNullOrWhiteSpace(msg))
            {
                character.Speak(msg, identifier: "improvedbots.autobuild.finished".ToIdentifier(), minDurationBetweenSimilar: 5f);
            }

            (character.AIController as HumanAIController)?.ReequipUnequipped();
            AutoBuildCoordinator.CompleteJob(job.Id);
            ClearJob();
        }
    }

    private bool StoreSingleItem(Item outItem, HashSet<Submarine> allowedSubs, out bool waiting)
    {
        waiting = false;

        // First pick up the item if not carried by bot
        if (outItem.GetRootInventoryOwner() != character)
        {
            _needBothHands = RequiresTwoHands(outItem);
            Entity root = outItem.GetRootInventoryOwner() ?? outItem;
            Hull? targetHull = (root as Item)?.CurrentHull ?? outItem.CurrentHull;
            if (HullSafetyHelpers.IsHullHazardous(targetHull, character) || HullSafetyHelpers.HullHasEnemy(targetHull, character))
            {
                AutoBuildCoordinator.MarkEntityUnreachableForBot(character.ID, root.ID, Timing.TotalTimeUnpaused);
                if (ActiveJobId.HasValue)
                {
                    AutoBuildCoordinator.DetachBotFromJob(ActiveJobId.Value, abortIfUnstarted: false);
                }
                ClearJob(resort: false);
                waiting = true;
                return false;
            }
            if (!IsWithinReach(root))
            {
                waiting = true;
                if (!HasActiveGoTo())
                {
                    NavigateTo(root, () => { if (!outItem.Removed) { TryAcquireItem(outItem); } }, () =>
                    {
                        AutoBuildCoordinator.MarkEntityUnreachableForBot(character.ID, root.ID, Timing.TotalTimeUnpaused);
                        if (ActiveJobId.HasValue)
                        {
                            AutoBuildCoordinator.DetachBotFromJob(ActiveJobId.Value, abortIfUnstarted: false);
                        }
                        ClearJob(resort: false);
                    });
                }
                return false;
            }

            if (!TryAcquireItem(outItem))
            {
                outItem.Drop(character, createNetworkEvent: true);
                _needBothHands = false;
                return false;
            }
        }

        // Find suitable container using Barotrauma's HumanAIController.FindSuitableContainer
        if (_targetStoreContainer == null)
        {
            bool searchDone = HumanAIController.FindSuitableContainer(
                character,
                outItem,
                _ignoredContainers,
                ref _findContainerIndex,
                out _targetStoreContainer);

            if (!searchDone)
            {
                waiting = true;
                return false;
            }
        }

        Item? suitableContainer = _targetStoreContainer;
        if (suitableContainer != null &&
            (suitableContainer.Removed ||
             suitableContainer.Submarine == null ||
             !allowedSubs.Contains(suitableContainer.Submarine) ||
             AutoBuildHelpers.IsDisallowedStorageContainer(suitableContainer) ||
             HullSafetyHelpers.IsHullHazardous(suitableContainer.CurrentHull, character) ||
             HullSafetyHelpers.HullHasEnemy(suitableContainer.CurrentHull, character)))
        {
            return IgnoreStoreContainerAndRetry(suitableContainer, out waiting);
        }

        if (suitableContainer == null)
        {
            if (outItem.Removed)
            {
                _targetStoreContainer = null;
                _needBothHands = false;
                return true;
            }

            if (outItem.GetRootInventoryOwner() != character)
            {
                _targetStoreContainer = null;
                waiting = true;
                return false;
            }

            // No storage available on our sub: drop on our sub floor
            outItem.Drop(character, createNetworkEvent: true);
            _targetStoreContainer = null;
            _needBothHands = false;
            return true;
        }

        if (!IsWithinReach(suitableContainer))
        {
            waiting = true;
            if (!HasActiveGoTo())
            {
                NavigateTo(suitableContainer, null, () =>
                {
                    _ignoredContainers.Add(suitableContainer);
                    _targetStoreContainer = null;
                    _findContainerIndex = 0;
                });
            }
            return false;
        }

        var containerComp = suitableContainer.GetComponent<ItemContainer>();
        if (containerComp == null || !containerComp.Inventory.TryPutItem(outItem, character, createNetworkEvent: true))
        {
            return IgnoreStoreContainerAndRetry(suitableContainer, out waiting);
        }

        _targetStoreContainer = null;
        _needBothHands = false;
        return true;
    }

    private bool IgnoreStoreContainerAndRetry(Item container, out bool waiting)
    {
        _ignoredContainers.Add(container);
        _targetStoreContainer = null;
        _findContainerIndex = 0;
        waiting = true;
        return false;
    }

    private void ActDeconstructItem(AutoBuildJob job, HashSet<Submarine> allowedSubs)
    {
        if (!job.TargetDeconstructItemId.HasValue ||
            Entity.FindEntityByID(job.TargetDeconstructItemId.Value) is not Item targetItem ||
            targetItem.Removed)
        {
            FinishCurrentDeconstructOrContinue(job);
            return;
        }

        var machineItem = Entity.FindEntityByID(job.MachineItemId) as Item;
        var decon = machineItem?.GetComponent<Deconstructor>();
        if (decon == null || machineItem!.Removed || decon.DeconstructItemsSimultaneously ||
            AutoBuildHelpers.IsSelectedByPlayer(machineItem))
        {
            AbortJob(job);
            return;
        }

        if (targetItem.GetRootInventoryOwner() != character)
        {
            _needBothHands = RequiresTwoHands(targetItem);
            Entity root = targetItem.GetRootInventoryOwner() ?? targetItem;
            Hull? targetHull = (root as Item)?.CurrentHull ?? targetItem.CurrentHull;
            if (HullSafetyHelpers.IsHullHazardous(targetHull, character) || HullSafetyHelpers.HullHasEnemy(targetHull, character))
            {
                AbortJob(job);
                return;
            }

            if (IsInDirectReach(root, targetHull))
            {
                if (!TryAcquireItem(targetItem))
                {
                    AbortJob(job);
                }
                return;
            }

            if (!HasActiveGoTo())
            {
                NavigateTo(root, () => { if (!targetItem.Removed) { TryAcquireItem(targetItem); } }, () =>
                {
                    AutoBuildCoordinator.MarkEntityUnreachableForBot(character.ID, root.ID, Timing.TotalTimeUnpaused);
                    AbortJob(job);
                });
            }
            return;
        }

        if (!IsWithinReach(machineItem))
        {
            if (!HasActiveGoTo())
            {
                NavigateTo(machineItem, null, () =>
                {
                    AutoBuildCoordinator.MarkEntityUnreachableForBot(character.ID, machineItem.ID, Timing.TotalTimeUnpaused);
                    AbortJob(job);
                });
            }
            return;
        }

        if (!EnsureContainerSpaceFor(decon.InputContainer, targetItem, job.ReservedIngredientIds))
        {
            AbortJob(job);
            return;
        }

        if (!decon.InputContainer.Inventory.TryPutItem(targetItem, character, createNetworkEvent: true))
        {
            AbortJob(job);
            return;
        }

        decon.SetActive(true, character, createNetworkEvent: true);
        _needBothHands = false;
        FinishCurrentDeconstructOrContinue(job);
    }

    private void FinishCurrentDeconstructOrContinue(AutoBuildJob job)
    {
        job.TargetDeconstructItemId = null;
        if (job.Kind == AutoBuildActionKind.QualityReplace &&
            job.QualityReplaceFailed &&
            job.ProducedItemIds.Count > 0)
        {
            job.Phase = AutoBuildJobPhase.CollectingOutput;
            ResetStoreContainerSearch();
            return;
        }

        (character.AIController as HumanAIController)?.ReequipUnequipped();
        AutoBuildCoordinator.CompleteJob(job.Id);
        ClearJob();
    }

    private void ResetStoreContainerSearch()
    {
        _findContainerIndex = 0;
        _targetStoreContainer = null;
        _ignoredContainers.Clear();
    }

    private bool EnsureContainerSpaceFor(ItemContainer container, Item itemToPut, List<ushort> protectedIds)
    {
        if (container?.Inventory == null) { return false; }
        if (container.Inventory.CanBePut(itemToPut)) { return true; }
        if (AutoBuildHelpers.IsSelectedByPlayer(container.Item)) { return false; }

        var existing = new List<Item>(container.Inventory.AllItemsMod);
        for (int i = existing.Count - 1; i >= 0; i--)
        {
            var item = existing[i];
            if (item == null || item.Removed || item.Illegitimate) { continue; }
            if (protectedIds.Contains(item.ID)) { continue; }
            if (AutoBuildCoordinator.Reservations.IsItemReservedByAnyJob(item.ID, Timing.TotalTimeUnpaused)) { continue; }

            item.Drop(character, createNetworkEvent: true);
            if (container.Inventory.CanBePut(itemToPut))
            {
                return true;
            }
        }

        return container.Inventory.CanBePut(itemToPut);
    }

    private bool TryAcquireItem(Item item)
    {
        if (item == null || item.Removed || character.Inventory == null) { return false; }

        if (RequiresTwoHands(item))
        {
            StowOrDropNonProtectedHeldItems();
            if (character.Inventory.TryPutItem(item, character, new[] { InvSlotType.LeftHand | InvSlotType.RightHand }, createNetworkEvent: true))
            {
                return true;
            }
        }

        if (character.Inventory.TryPutItem(item, character, new[] { InvSlotType.Any, InvSlotType.LeftHand, InvSlotType.RightHand }, createNetworkEvent: true))
        {
            return true;
        }

        var bag = character.Inventory.GetItemInLimbSlot(InvSlotType.Bag);
        if (bag?.OwnInventory != null && bag.OwnInventory.TryPutItem(item, character, createNetworkEvent: true))
        {
            return true;
        }

        // Hand-only items (e.g. railguncanistershell with slots="LeftHand,RightHand") cannot go into
        // InvSlotType.Any or a bag; free a held hand if both hands are currently occupied.
        StowOrDropNonProtectedHeldItems();
        if (character.Inventory.TryPutItem(item, character, new[] { InvSlotType.LeftHand, InvSlotType.RightHand }, createNetworkEvent: true))
        {
            return true;
        }

        return false;
    }

    private void StowOrDropNonProtectedHeldItems()
    {
        var inv = character.Inventory;
        if (inv == null) { return; }

        var right = inv.GetItemInLimbSlot(InvSlotType.RightHand);
        if (right != null)
        {
            StowOrDropHeldItem(right);
        }

        var left = inv.GetItemInLimbSlot(InvSlotType.LeftHand);
        if (left != null && left != right)
        {
            StowOrDropHeldItem(left);
        }
    }

    private void StowOrDropHeldItem(Item held)
    {
        if (held.Removed) { return; }
        if (character.Inventory.TryPutItem(held, character, new[] { InvSlotType.Any }, createNetworkEvent: true))
        {
            return;
        }

        var bag = character.Inventory.GetItemInLimbSlot(InvSlotType.Bag);
        if (bag?.OwnInventory != null && bag.OwnInventory.TryPutItem(held, character, createNetworkEvent: true))
        {
            return;
        }

        // Sling bag-eligible 2H weapons (e.g. shotgun, assault rifle) onto an empty back slot
        // before considering dropping them — including Loadout-protected weapons, since slinging
        // keeps the item equipped on the bot instead of dropping it on the floor.
        if (bag == null && LoadoutHelpers.TrySlingToEmptyBagSlot(character, held))
        {
            return;
        }

        if (!LoadoutCoordinator.IsItemProtectedByLoadout(character, held) &&
            !IsItemBelongingToActiveJob(held))
        {
            held.Drop(character, createNetworkEvent: true);
        }
    }

    private bool IsItemBelongingToActiveJob(Item item)
    {
        var job = ActiveJobId.HasValue ? AutoBuildCoordinator.GetJob(ActiveJobId.Value) : null;
        if (job == null) { return false; }
        return job.ReservedIngredientIds.Contains(item.ID) ||
               job.ProducedItemIds.Contains(item.ID) ||
               job.TargetDeconstructItemId == item.ID;
    }

    private static bool RequiresTwoHands(Item item)
    {
        bool hasTwoHanded = false;
        if (item.AllowedSlots is HashSet<InvSlotType> slotSet)
        {
            foreach (var allowed in slotSet)
            {
                if (allowed == InvSlotType.Any)
                {
                    return false;
                }
                if (allowed == (InvSlotType.LeftHand | InvSlotType.RightHand))
                {
                    hasTwoHanded = true;
                }
            }
            return hasTwoHanded;
        }

        foreach (var allowed in item.AllowedSlots)
        {
            if (allowed == InvSlotType.Any)
            {
                return false;
            }
            if (allowed == (InvSlotType.LeftHand | InvSlotType.RightHand))
            {
                hasTwoHanded = true;
            }
        }
        return hasTwoHanded;
    }

    private bool HasActiveGoTo()
    {
        if (_goToObjective == null) { return false; }
        if (!subObjectives.Contains(_goToObjective))
        {
            _goToObjective = null;
            return false;
        }
        return true;
    }

    private void NavigateTo(Entity target, Action? onCompleted, Action? onAbandon)
    {
        TryAddSubObjective(
            ref _goToObjective,
            constructor: () => new AIObjectiveGoTo(
                target,
                character,
                objectiveManager,
                getDivingGearIfNeeded: false,
                minimumCloseEnoughDistance: AIObjectiveGetItem.DefaultReach)
            {
                AllowGoingOutside = false,
                SpeakIfFails = false,
                ExtraNodeFilter = node =>
                    node.Waypoint?.CurrentHull == null ||
                    (!HullSafetyHelpers.IsHullHazardous(node.Waypoint.CurrentHull, character) &&
                     !HullSafetyHelpers.HullHasEnemy(node.Waypoint.CurrentHull, character))
            },
            onCompleted: () =>
            {
                _goToObjective = null;
                onCompleted?.Invoke();
            },
            onAbandon: () =>
            {
                _goToObjective = null;
                onAbandon?.Invoke();
            });
    }

    private void AbortJob(AutoBuildJob job)
    {
        AutoBuildCoordinator.CancelJob(job.Id, cancelFabricatorIfActive: false);
        ClearJob();
    }

    private bool IsInDirectReach(Entity root, Hull? targetHull)
    {
        if (root == null || root.Removed) { return false; }
        if (root is Item rootItem && character.CanInteractWith(rootItem, checkLinked: false))
        {
            return true;
        }
        return IsWithinReach(root) && character.CurrentHull == targetHull;
    }

    private bool IsWithinReach(Entity target)
    {
        if (target == null || target.Removed) { return false; }
        if (target is Item targetItem && character.CanInteractWith(targetItem))
        {
            return true;
        }
        return Vector2.Distance(character.WorldPosition, target.WorldPosition) <= AIObjectiveGetItem.MaxReach;
    }

    private static Fabricator? GetFabricator(ushort itemId) =>
        Entity.FindEntityByID(itemId) is Item item && !item.Removed
            ? item.GetComponent<Fabricator>()
            : null;
}
