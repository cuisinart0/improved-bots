using System;
using System.Collections.Generic;
using System.Linq;
using ImprovedBots.Common;
using ImprovedBots.Core.Loadout;
using ImprovedBots.Loot;
using ImprovedBots.LootCorpses;
using ImprovedBots.MineResources;
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;

namespace ImprovedBots.Loadout;

/// <summary>
/// AI objective handling both low-priority background loadout maintenance and the player-ordered "Gear up" command.
/// </summary>
public sealed class LoadoutObjective : AIObjective
{
    public override Identifier Identifier { get; set; } = "improvedbots.loadout".ToIdentifier();
    public override bool ForceRun => true;
    public override bool AllowMultipleInstances => false;
    protected override bool AllowOutsideSubmarine => false;
    protected override bool AllowInFriendlySubs => true;
    protected override bool RequireOneHandAvailable => true;

    public override bool KeepDivingGearOn => LoadoutCoordinator.IsWearingLoadoutDivingGear(character);

    /// <summary>
    /// Background maintenance priority. Auto-build runs one above this while a craft is assigned.
    /// Gear up uses order priority instead and is not preempted.
    /// </summary>
    public const float BackgroundPriority = 20f;

    private bool _isGearUp;
    public bool IsGearUp
    {
        get => _isGearUp;
        set
        {
            _isGearUp = value;
            if (!value)
            {
                _announcedGearUp = false;
            }
        }
    }

    private LoadoutTaskPlan? _activeTask;
    private Item? _targetItem;
    private AIObjectiveGoTo? _goToObjective;
    private bool _announcedGearUp;
    private readonly HashSet<Submarine> _allowedSubsBuffer = new();

    public LoadoutObjective(Character character, AIObjectiveManager objectiveManager, float priorityModifier = 1f)
        : base(character, objectiveManager, priorityModifier)
    {
        AbandonIfDisallowed = false;
    }

    public void SetTask(LoadoutTaskPlan? task, Item? targetItem, bool isGearUp)
    {
        bool sameTask = _activeTask != null &&
                        task != null &&
                        _targetItem == targetItem &&
                        _activeTask.Kind == task.Kind &&
                        _activeTask.TargetSlot == task.TargetSlot &&
                        _activeTask.SwapOutItemId == task.SwapOutItemId;

        if (!sameTask)
        {
            if (_targetItem != null && _targetItem != targetItem)
            {
                LoadoutCoordinator.Reservations.Release(_targetItem.ID, character.ID);
            }

            _goToObjective = null;
            subObjectives.Clear();
        }

        _activeTask = task;
        _targetItem = targetItem;
        IsGearUp |= isGearUp;

        if (IsGearUp && !_announcedGearUp)
        {
            _announcedGearUp = true;
            character.Speak(
                Localization.Get("improvedbots.loadout.chat.gearup", "Gearing up!"),
                delay: 1f,
                identifier: "improvedbots.loadout.gearup".ToIdentifier(),
                minDurationBetweenSimilar: 5f);
        }
    }

    public void ClearTask()
    {
        if (_targetItem != null)
        {
            LoadoutCoordinator.Reservations.Release(_targetItem.ID, character.ID);
        }
        _activeTask = null;
        _targetItem = null;
        _goToObjective = null;
        subObjectives.Clear();
    }

    protected override float GetPriority()
    {
        if (!IsAllowed || _activeTask == null || _targetItem == null || _targetItem.Removed)
        {
            return 0f;
        }

        if (!LoadoutAssignments.Has(character))
        {
            ClearTask();
            IsGearUp = false;
            return 0f;
        }

        if (LoadoutHelpers.ShouldSkipBotFast(character, IsGearUp, out bool shouldClearState))
        {
            if (shouldClearState)
            {
                ClearTask();
                IsGearUp = false;
                LoadoutCoordinator.Reservations.ReleaseAllForBot(character.ID);
            }
            return 0f;
        }

        // One-shot outside missions and active looting beat loadout fetch.
        if (MineResourcesCoordinator.IsBotMining(character) ||
            LootCorpsesCoordinator.IsBotLooting(character) ||
            (!IsGearUp && LootCoordinator.IsBotActivelyLooting(character)))
        {
            return 0f;
        }

        return IsGearUp
            ? AIObjectiveManager.LowestOrderPriority // 60: overrides idle & low-prio work, yields to combat & FindSafety (~80-100)
            : BackgroundPriority;                    // above Idle; Auto-build may preempt this
    }

    protected override bool CheckObjectiveState()
    {
        if (!IsGearUp)
        {
            // Background objective stays alive until nothing left to do for now.
            return false;
        }

        // Gear up finishes when no active task remains.
        return _activeTask == null;
    }

    protected override void Act(float deltaTime)
    {
        if (_activeTask == null || _targetItem == null || _targetItem.Removed)
        {
            ClearTask();
            LoadoutCoordinator.EvaluateBot(character, IsGearUp);
            return;
        }

        if (LoadoutHelpers.ShouldSkipBot(character, IsGearUp, _allowedSubsBuffer))
        {
            ClearTask();
            return;
        }

        // Fast-path: equipping a wearable item we already carry in our own inventory.
        if (_activeTask.Kind == LoadoutNeedKind.WearableEquipOwned && _targetItem.GetRootInventoryOwner() == character)
        {
            var effective = LoadoutAssignments.ResolveFor(character);
            TryEquipWearableOwned(_targetItem, _activeTask.TargetSlot!.Value, effective);
            ClearTask();
            LoadoutCoordinator.EvaluateBot(character, IsGearUp);
            return;
        }

        if (!LoadoutHelpers.IsAllowedSource(_targetItem, character, _allowedSubsBuffer))
        {
            HandleCandidateFailed(_activeTask.PrefabId, backoff: false);
            return;
        }

        Entity rootOwner = _targetItem.GetRootInventoryOwner() ?? _targetItem;
        Hull? targetHull = (rootOwner as Item)?.CurrentHull ?? _targetItem.CurrentHull;
        if (HullSafetyHelpers.IsHullHazardous(targetHull, character) || HullSafetyHelpers.HullHasEnemy(targetHull, character))
        {
            HandleCandidateFailed(_activeTask.PrefabId, backoff: true);
            return;
        }

        if (IsWithinReach(rootOwner, targetHull))
        {
            ExecuteTransfer(_activeTask, _targetItem, _allowedSubsBuffer);
            ClearTask();
            LoadoutCoordinator.EvaluateBot(character, IsGearUp);
            return;
        }

        if (_goToObjective != null)
        {
            if (!subObjectives.Contains(_goToObjective))
            {
                _goToObjective = null;
            }
            else
            {
                return;
            }
        }

        TryAddSubObjective(
            ref _goToObjective,
            constructor: () => new AIObjectiveGoTo(
                rootOwner,
                character,
                objectiveManager,
                getDivingGearIfNeeded: false,
                minimumCloseEnoughDistance: AIObjectiveGetItem.DefaultReach)
            {
                AllowGoingOutside = false,
                SpeakIfFails = false,
                ExtraNodeFilter = node =>
                    !HullSafetyHelpers.IsHullHazardous(node.Waypoint?.CurrentHull, character) &&
                    !HullSafetyHelpers.HullHasEnemy(node.Waypoint?.CurrentHull, character)
            },
            onCompleted: () =>
            {
                if (_activeTask == null || _targetItem == null || _targetItem.Removed)
                {
                    ClearTask();
                    return;
                }

                Entity currentOwner = _targetItem.GetRootInventoryOwner() ?? _targetItem;
                Hull? currentHull = (currentOwner as Item)?.CurrentHull ?? _targetItem.CurrentHull;
                if (IsWithinReach(currentOwner, currentHull))
                {
                    SubmarineHelpers.FillAllowedSubmarines(character, _allowedSubsBuffer);
                    ExecuteTransfer(_activeTask, _targetItem, _allowedSubsBuffer);
                }
                else
                {
                    HandleCandidateFailed(_activeTask.PrefabId, backoff: true);
                    return;
                }

                ClearTask();
                LoadoutCoordinator.EvaluateBot(character, IsGearUp);
            },
            onAbandon: () =>
            {
                string prefab = _activeTask?.PrefabId ?? string.Empty;
                HandleCandidateFailed(prefab, backoff: true);
            });
    }

    public override void OnSelected()
    {
        base.OnSelected();
        if (_activeTask != null && _targetItem != null && !_targetItem.Removed &&
            _activeTask.Kind != LoadoutNeedKind.WearableEquipOwned)
        {
            if (!LoadoutCoordinator.Reservations.TryReserve(_targetItem.ID, character.ID, Timing.TotalTimeUnpaused))
            {
                ClearTask();
                LoadoutCoordinator.EvaluateBot(character, IsGearUp);
            }
        }
    }

    public override void OnDeselected()
    {
        base.OnDeselected();
        LoadoutCoordinator.Reservations.ReleaseAllForBot(character.ID);
    }

    private void HandleCandidateFailed(string prefabId, bool backoff)
    {
        ushort failedItemId = _targetItem?.ID ?? 0;
        if (backoff && failedItemId != 0)
        {
            LoadoutCoordinator.RecordCandidateFailure(character.ID, failedItemId);
            ClearTask();
            LoadoutCoordinator.EvaluateBot(character, IsGearUp);
            if (!string.IsNullOrEmpty(prefabId) &&
                (_activeTask == null || !string.Equals(_activeTask.PrefabId, prefabId, StringComparison.OrdinalIgnoreCase)))
            {
                LoadoutCoordinator.Backoff.RecordMissing(character.ID, prefabId, Timing.TotalTimeUnpaused);
            }
            return;
        }

        ClearTask();
        if (!string.IsNullOrEmpty(prefabId) && backoff)
        {
            LoadoutCoordinator.RecordTaskFailure(character.ID, prefabId, backoff: true);
        }
        LoadoutCoordinator.EvaluateBot(character, IsGearUp);
    }

    private bool IsWithinReach(Entity target, Hull? targetHull)
    {
        if (target is Item targetItem && character.CanInteractWith(targetItem, checkLinked: false))
        {
            return true;
        }

        return Vector2.Distance(character.WorldPosition, target.WorldPosition) <= AIObjectiveGetItem.MaxReach &&
               (targetHull == null || character.CurrentHull == targetHull);
    }

    private void ExecuteTransfer(LoadoutTaskPlan task, Item targetItem, HashSet<Submarine> allowedSubs)
    {
        if (targetItem.Removed || !LoadoutHelpers.IsAllowedSource(targetItem, character, allowedSubs))
        {
            LoadoutCoordinator.RecordTaskFailure(character.ID, task.PrefabId, backoff: true);
            return;
        }

        ItemContainer? sourceContainer = targetItem.Container?.GetComponent<ItemContainer>();
        Item? swapOutItem = task.SwapOutItemId.HasValue
            ? character.Inventory.FindAllItems(recursive: true).FirstOrDefault(i => i.ID == task.SwapOutItemId.Value && !i.Removed)
            : null;

        if (swapOutItem != null &&
            task.Kind is LoadoutNeedKind.WearableUpgrade or LoadoutNeedKind.GeneralUpgrade)
        {
            string msg = Localization.GetFormatted(
                "improvedbots.loadout.chat.upgrade",
                ("[itemname]", targetItem.Prefab.Name.Value)).Value;
            if (!string.IsNullOrWhiteSpace(msg))
            {
                character.Speak(msg, identifier: "improvedbots.loadout.upgrade".ToIdentifier(), minDurationBetweenSimilar: 2f);
            }
        }

        var effective = LoadoutAssignments.ResolveFor(character);
        var desiredIds = LoadoutPlanner.GetDesiredOwnedItemIds(
            effective,
            LoadoutHelpers.BuildInventorySnapshots(character));

        // Detach swap-out item temporarily so slot or bag space is freed before picking up replacement.
        if (swapOutItem != null)
        {
            swapOutItem.Drop(character, createNetworkEvent: true);
        }

        bool acquired = task.TargetSlot.HasValue
            ? TryEquipIntoWearableSlot(targetItem, task.TargetSlot.Value, desiredIds, effective)
            : TryStoreGeneralItem(targetItem, desiredIds, effective);

        if (!acquired)
        {
            if (swapOutItem != null)
            {
                // Restore previous item if transfer failed.
                if (task.TargetSlot.HasValue)
                {
                    TryEquipIntoWearableSlot(swapOutItem, task.TargetSlot.Value, desiredIds, effective);
                }
                else
                {
                    TryStoreGeneralItem(swapOutItem, desiredIds, effective);
                }
            }
            LoadoutCoordinator.RecordTaskFailure(character.ID, task.PrefabId, backoff: true);
            return;
        }

        if (acquired && swapOutItem != null && !swapOutItem.Removed)
        {
            MigrateContainedItems(swapOutItem, targetItem, desiredIds);

            if (sourceContainer != null && !sourceContainer.Item.Removed)
            {
                if (!sourceContainer.Inventory.TryPutItem(swapOutItem, character, createNetworkEvent: true))
                {
                    swapOutItem.Drop(character, createNetworkEvent: true);
                }
            }
            else
            {
                swapOutItem.Drop(character, createNetworkEvent: true);
            }
        }
    }

    private bool TryEquipWearableOwned(Item item, LoadoutSlot slot, EffectiveLoadout effective)
    {
        var desiredIds = LoadoutPlanner.GetDesiredOwnedItemIds(
            effective,
            LoadoutHelpers.BuildInventorySnapshots(character));
        return TryEquipIntoWearableSlot(item, slot, desiredIds, effective);
    }

    private bool TryEquipIntoWearableSlot(Item item, LoadoutSlot slot, HashSet<ushort> desiredIds, EffectiveLoadout effective)
    {
        InvSlotType invSlot = slot.ToInvSlotType();
        int slotIndex = character.Inventory.FindLimbSlot(invSlot);
        if (slotIndex < 0) { return false; }

        InvSlotType targetCombo = item.AllowedSlots.FirstOrDefault(s => s.HasFlag(invSlot));
        if (targetCombo == InvSlotType.None)
        {
            targetCombo = invSlot;
        }

        // For multi-slot wearables (e.g. OuterClothes | RightHand), check extra hand slots before
        // vacating the primary wearable slot so failure is non-destructive.
        Item? extraRight = null;
        Item? extraLeft = null;
        if (targetCombo != invSlot)
        {
            if (targetCombo.HasFlag(InvSlotType.RightHand) && invSlot != InvSlotType.RightHand)
            {
                var right = character.Inventory.GetItemInLimbSlot(InvSlotType.RightHand);
                if (right != null && right != item)
                {
                    if (!CanClearHeldItem(right, desiredIds)) { return false; }
                    extraRight = right;
                }
            }
            if (targetCombo.HasFlag(InvSlotType.LeftHand) && invSlot != InvSlotType.LeftHand)
            {
                var left = character.Inventory.GetItemInLimbSlot(InvSlotType.LeftHand);
                if (left != null && left != item && left != extraRight)
                {
                    if (!CanClearHeldItem(left, desiredIds)) { return false; }
                    extraLeft = left;
                }
            }

            if (extraRight != null)
            {
                StowOrDropHeldItemForLoadout(extraRight, desiredIds);
            }
            if (extraLeft != null)
            {
                StowOrDropHeldItemForLoadout(extraLeft, desiredIds);
            }
        }

        // Vacate existing item in that wearable slot if needed.
        var existing = character.Inventory.GetItemInLimbSlot(invSlot);
        bool droppedExisting = false;
        if (existing != null && existing != item)
        {
            if (!character.Inventory.TryPutItem(existing, character, new[] { InvSlotType.Any }, createNetworkEvent: true) &&
                !TryPutInOwnedContainer(existing) &&
                !(desiredIds.Contains(existing.ID) && TryEquipIntoHands(existing, desiredIds)))
            {
                existing.Drop(character, createNetworkEvent: true);
                droppedExisting = true;
            }
        }

        bool equipped = targetCombo != invSlot
            ? character.Inventory.TryPutItem(item, character, new[] { targetCombo }, createNetworkEvent: true)
            : character.Inventory.TryPutItem(item, slotIndex, allowSwapping: false, allowCombine: false, user: character, createNetworkEvent: true) ||
              character.Inventory.TryPutItem(item, character, new[] { targetCombo }, createNetworkEvent: true);

        if (equipped)
        {
            if (droppedExisting && existing != null && !existing.Removed)
            {
                MigrateContainedItems(existing, item, desiredIds);
            }
            return true;
        }

        if (droppedExisting && existing != null && !existing.Removed)
        {
            character.Inventory.TryPutItem(existing, character, new[] { invSlot }, createNetworkEvent: true);
        }

        return false;
    }

    private void MigrateContainedItems(Item oldItem, Item? newItem, HashSet<ushort> desiredIds)
    {
        if (oldItem.Removed || oldItem.OwnInventory == null || character.Inventory == null) { return; }

        var children = oldItem.OwnInventory.AllItemsMod
            .Where(i => i != null && !i.Removed)
            .ToList();

        foreach (var child in children)
        {
            if (newItem?.OwnInventory != null &&
                newItem.OwnInventory.TryPutItem(child, character, createNetworkEvent: true))
            {
                continue;
            }

            if (child.AllowedSlots.Contains(InvSlotType.Any) &&
                character.Inventory.TryPutItem(child, character, new[] { InvSlotType.Any }, createNetworkEvent: true))
            {
                continue;
            }

            if (TryPutInOwnedContainerExcluding(child, oldItem))
            {
                continue;
            }

            if ((desiredIds.Contains(child.ID) || LoadoutHelpers.IsIdCard(child.Prefab)) &&
                child.AllowedSlots.Contains(InvSlotType.Any))
            {
                if (TryDropOneNonLoadoutItem(desiredIds))
                {
                    character.Inventory.TryPutItem(child, character, new[] { InvSlotType.Any }, createNetworkEvent: true);
                }
            }
        }
    }

    private bool TryStoreGeneralItem(Item item, HashSet<ushort> desiredIds, EffectiveLoadout effective)
    {
        if (item.AllowedSlots.Contains(InvSlotType.Any))
        {
            for (int attempt = 0; attempt < 8; attempt++)
            {
                if (character.Inventory.TryPutItem(item, character, new[] { InvSlotType.Any }, createNetworkEvent: true) ||
                    TryPutInOwnedContainer(item))
                {
                    return true;
                }

                // Inventory full: drop one non-loadout, non-protected item on the floor where we stand.
                if (!TryDropOneNonLoadoutItem(desiredIds))
                {
                    break;
                }
            }
            return false;
        }

        if (TryPutInOwnedContainer(item))
        {
            return true;
        }

        if (item.AllowedSlots.Contains(InvSlotType.Bag) &&
            !effective.Slots.ContainsKey(LoadoutSlot.Backpack))
        {
            var existingBag = character.Inventory.GetItemInLimbSlot(InvSlotType.Bag);
            if (existingBag == null)
            {
                if (character.Inventory.TryPutItem(item, character, new[] { InvSlotType.Bag }, createNetworkEvent: true))
                {
                    return true;
                }
            }
            else if (existingBag != item && CanVacateBagItem(existingBag, desiredIds))
            {
                if (!character.Inventory.TryPutItem(existingBag, character, new[] { InvSlotType.Any }, createNetworkEvent: true))
                {
                    existingBag.Drop(character, createNetworkEvent: true);
                }

                if (character.Inventory.TryPutItem(item, character, new[] { InvSlotType.Bag }, createNetworkEvent: true))
                {
                    return true;
                }

                character.Inventory.TryPutItem(existingBag, character, new[] { InvSlotType.Bag }, createNetworkEvent: true);
            }
        }

        return TryEquipIntoHands(item, desiredIds);
    }

    private bool CanVacateBagItem(Item existingBag, HashSet<ushort> desiredIds)
    {
        if (existingBag.Removed ||
            desiredIds.Contains(existingBag.ID) ||
            LoadoutHelpers.IsIdCard(existingBag.Prefab))
        {
            return false;
        }

        var snapshotsById = LoadoutHelpers.BuildInventorySnapshots(character)
            .ToDictionary(s => s.ItemId);

        if (snapshotsById.TryGetValue(existingBag.ID, out var bagSnap) && bagSnap.IsProtectedFromDrop)
        {
            return false;
        }

        if (existingBag.OwnInventory != null)
        {
            foreach (var contained in existingBag.OwnInventory.FindAllItems(recursive: true))
            {
                if (contained == null || contained.Removed) { continue; }
                if (desiredIds.Contains(contained.ID) || LoadoutHelpers.IsIdCard(contained.Prefab))
                {
                    return false;
                }
                if (snapshotsById.TryGetValue(contained.ID, out var containedSnap) && containedSnap.IsProtectedFromDrop)
                {
                    return false;
                }
            }
        }

        return true;
    }

    private bool TryPutInAllowedHandSlots(Item item)
    {
        if (item.AllowedSlots.Contains(InvSlotType.LeftHand | InvSlotType.RightHand) &&
            character.Inventory.TryPutItem(item, character, new[] { InvSlotType.LeftHand | InvSlotType.RightHand }, createNetworkEvent: true))
        {
            return true;
        }

        if ((item.AllowedSlots.Contains(InvSlotType.RightHand) || item.AllowedSlots.Contains(InvSlotType.LeftHand)) &&
            character.Inventory.TryPutItem(item, character, new[] { InvSlotType.RightHand, InvSlotType.LeftHand }, createNetworkEvent: true))
        {
            return true;
        }

        return false;
    }

    private bool TryEquipIntoHands(Item item, HashSet<ushort> desiredIds)
    {
        if (TryPutInAllowedHandSlots(item))
        {
            return true;
        }

        var inv = character.Inventory;
        if (inv == null) { return false; }

        bool requiresBothHands =
            item.AllowedSlots.Contains(InvSlotType.LeftHand | InvSlotType.RightHand) &&
            !item.AllowedSlots.Contains(InvSlotType.RightHand) &&
            !item.AllowedSlots.Contains(InvSlotType.LeftHand);

        var right = inv.GetItemInLimbSlot(InvSlotType.RightHand);
        var left = inv.GetItemInLimbSlot(InvSlotType.LeftHand);

        if (requiresBothHands)
        {
            if ((right != null && right != item && !CanClearHeldItem(right, desiredIds)) ||
                (left != null && left != item && left != right && !CanClearHeldItem(left, desiredIds)))
            {
                return false;
            }

            if (right != null && right != item)
            {
                StowOrDropHeldItemForLoadout(right, desiredIds);
            }
            if (left != null && left != item && left != right)
            {
                StowOrDropHeldItemForLoadout(left, desiredIds);
            }
            return TryPutInAllowedHandSlots(item);
        }

        if (right != null && right != item && CanClearHeldItem(right, desiredIds))
        {
            StowOrDropHeldItemForLoadout(right, desiredIds);
            if (TryPutInAllowedHandSlots(item))
            {
                return true;
            }
        }

        if (left != null && left != item && left != right && CanClearHeldItem(left, desiredIds))
        {
            StowOrDropHeldItemForLoadout(left, desiredIds);
            if (TryPutInAllowedHandSlots(item))
            {
                return true;
            }
        }

        return TryPutInAllowedHandSlots(item);
    }

    private bool CanClearHeldItem(Item held, HashSet<ushort> desiredIds)
    {
        if (held.Removed || character.Inventory == null) { return true; }

        if (held.AllowedSlots.Contains(InvSlotType.Any) &&
            character.Inventory.IsAnySlotAvailable(held))
        {
            return true;
        }

        if (CanPutInAnyOwnedContainer(held))
        {
            return true;
        }

        if (held.AllowedSlots.Contains(InvSlotType.Bag) &&
            character.Inventory.GetItemInLimbSlot(InvSlotType.Bag) == null)
        {
            return true;
        }

        if (held.AllowedSlots.Contains(InvSlotType.Any) && HasDroppableNonLoadoutItem(desiredIds))
        {
            return true;
        }

        return !desiredIds.Contains(held.ID) &&
               !LoadoutHelpers.IsIdCard(held.Prefab) &&
               !LoadoutHelpers.IsItemProtectedByActiveOrder(character, held);
    }

    private bool CanPutInAnyOwnedContainer(Item item)
    {
        var bag = character.Inventory.GetItemInLimbSlot(InvSlotType.Bag);
        if (bag?.OwnInventory?.CanBePut(item) == true)
        {
            return true;
        }

        foreach (var carried in character.Inventory.AllItemsMod)
        {
            if (carried != null && carried != item && carried != bag &&
                carried.OwnInventory?.CanBePut(item) == true)
            {
                return true;
            }
        }

        return false;
    }

    private bool HasDroppableNonLoadoutItem(HashSet<ushort> desiredIds)
    {
        var snapshotsById = LoadoutHelpers.BuildInventorySnapshots(character)
            .ToDictionary(s => s.ItemId);

        bool CanDrop(Item? candidate)
        {
            if (candidate == null || candidate.Removed) { return false; }
            if (desiredIds.Contains(candidate.ID)) { return false; }
            return !snapshotsById.TryGetValue(candidate.ID, out var snap) || !snap.IsProtectedFromDrop;
        }

        for (int i = 0; i < character.Inventory.Capacity; i++)
        {
            if (character.Inventory.SlotTypes[i] != InvSlotType.Any) { continue; }
            foreach (var item in character.Inventory.GetItemsAt(i))
            {
                if (CanDrop(item)) { return true; }
            }
        }

        var bag = character.Inventory.GetItemInLimbSlot(InvSlotType.Bag);
        if (bag?.OwnInventory != null)
        {
            foreach (var item in bag.OwnInventory.AllItemsMod)
            {
                if (CanDrop(item)) { return true; }
            }
        }

        return false;
    }

    private void StowOrDropHeldItemForLoadout(Item held, HashSet<ushort> desiredIds)
    {
        if (held.Removed || character.Inventory == null) { return; }

        if (character.Inventory.TryPutItem(held, character, new[] { InvSlotType.Any }, createNetworkEvent: true) ||
            TryPutInOwnedContainer(held))
        {
            return;
        }

        if (held.AllowedSlots.Contains(InvSlotType.Bag) &&
            character.Inventory.GetItemInLimbSlot(InvSlotType.Bag) == null &&
            character.Inventory.TryPutItem(held, character, new[] { InvSlotType.Bag }, createNetworkEvent: true))
        {
            return;
        }

        if (held.AllowedSlots.Contains(InvSlotType.Any))
        {
            for (int attempt = 0; attempt < 4; attempt++)
            {
                if (!TryDropOneNonLoadoutItem(desiredIds))
                {
                    break;
                }
                if (character.Inventory.TryPutItem(held, character, new[] { InvSlotType.Any }, createNetworkEvent: true) ||
                    TryPutInOwnedContainer(held))
                {
                    return;
                }
            }
        }

        if (!desiredIds.Contains(held.ID) &&
            !LoadoutHelpers.IsIdCard(held.Prefab) &&
            !LoadoutHelpers.IsItemProtectedByActiveOrder(character, held))
        {
            held.Drop(character, createNetworkEvent: true);
        }
    }

    private bool TryPutInOwnedContainer(Item item) =>
        TryPutInOwnedContainerExcluding(item, excluded: null);

    private bool TryPutInOwnedContainerExcluding(Item item, Item? excluded)
    {
        var bag = character.Inventory.GetItemInLimbSlot(InvSlotType.Bag);
        if (bag != excluded && bag?.OwnInventory != null &&
            bag.OwnInventory.TryPutItem(item, character, createNetworkEvent: true))
        {
            return true;
        }

        foreach (var carried in character.Inventory.AllItemsMod)
        {
            if (carried != null && carried != item && carried != bag && carried != excluded &&
                carried.OwnInventory != null &&
                carried.OwnInventory.TryPutItem(item, character, createNetworkEvent: true))
            {
                return true;
            }
        }

        return false;
    }

    private bool TryDropOneNonLoadoutItem(HashSet<ushort> desiredIds)
    {
        var snapshotsById = LoadoutHelpers.BuildInventorySnapshots(character)
            .ToDictionary(s => s.ItemId);

        bool CanDrop(Item? candidate)
        {
            if (candidate == null || candidate.Removed) { return false; }
            if (desiredIds.Contains(candidate.ID)) { return false; }
            return !snapshotsById.TryGetValue(candidate.ID, out var snap) || !snap.IsProtectedFromDrop;
        }

        // Only drop items directly in pocket slots (InvSlotType.Any) or inside the equipped Bag/Toolbelt,
        // never nested batteries/tanks inside headsets, tools, or suits.
        for (int i = 0; i < character.Inventory.Capacity; i++)
        {
            if (character.Inventory.SlotTypes[i] != InvSlotType.Any) { continue; }
            foreach (var item in character.Inventory.GetItemsAt(i))
            {
                if (CanDrop(item))
                {
                    item.Drop(character, createNetworkEvent: true);
                    return true;
                }
            }
        }

        var bag = character.Inventory.GetItemInLimbSlot(InvSlotType.Bag);
        if (bag?.OwnInventory != null)
        {
            foreach (var item in bag.OwnInventory.AllItemsMod)
            {
                if (CanDrop(item))
                {
                    item.Drop(character, createNetworkEvent: true);
                    return true;
                }
            }
        }

        return false;
    }
}
