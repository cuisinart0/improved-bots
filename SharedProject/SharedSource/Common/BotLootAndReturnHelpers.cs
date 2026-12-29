using System;
using System.Collections.Generic;
using System.Linq;
using ImprovedBots.Core.Looting;
using ImprovedBots.Core.Spatial;
using ImprovedBots.Loadout;
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;

namespace ImprovedBots.Common;

/// <summary>
/// Shared Barotrauma adapters for submarine bounds, storage wearable discovery, slot snapshotting
/// (including optional hand slots), item transfer execution, oxygen/health safety checks,
/// dry interior hull selection, and diving suit stowing.
/// Used by both <c>LootCorpses</c> and <c>Loot</c>.
/// </summary>
public static class BotLootAndReturnHelpers
{
    public readonly record struct StorageContainerInfo(
        Item ContainerItem,
        ItemContainer Container,
        List<int> AllowedSlotIndices);

    public static Submarine? ResolveHomeSub(Character bot, out HashSet<Submarine> allowedSubs)
    {
        allowedSubs = new HashSet<Submarine>();
        return ResolveHomeSub(bot, allowedSubs);
    }

    public static Submarine? ResolveHomeSub(Character bot, HashSet<Submarine> allowedSubsBuffer)
    {
        LoadoutHelpers.FillAllowedSubmarines(bot, allowedSubsBuffer);
        if (bot.Submarine != null && allowedSubsBuffer.Contains(bot.Submarine))
        {
            return bot.Submarine;
        }

        if (Submarine.MainSub != null && allowedSubsBuffer.Contains(Submarine.MainSub))
        {
            return Submarine.MainSub;
        }

        foreach (var sub in allowedSubsBuffer)
        {
            return sub;
        }

        return Submarine.MainSub;
    }

    public static Rectangle GetDockedBordersIgnoreOutposts(Submarine sub)
    {
        var ports = sub.ConnectedDockingPorts;
        if (ports == null || ports.Count == 0)
        {
            return sub.Borders;
        }

        foreach (var kvp in ports)
        {
            if (kvp.Key != null && !kvp.Key.Info.IsOutpost)
            {
                return sub.GetDockedBorders(ignoreOutposts: true);
            }
        }

        return sub.Borders;
    }

    public static WorldBounds GetSubWorldBounds(Submarine sub)
    {
        Rectangle borders = GetDockedBordersIgnoreOutposts(sub);
        float minX = sub.WorldPosition.X + borders.X;
        float maxX = minX + borders.Width;
        float minY = sub.WorldPosition.Y + borders.Y - borders.Height;
        float maxY = minY + borders.Height;
        return new WorldBounds(minX, minY, maxX, maxY);
    }

    public static bool IsUnstorableOrBulky(Item item)
    {
        if (item == null || item.Removed) { return true; }
        return !item.AllowedSlots.Contains(InvSlotType.Any);
    }

    private static readonly InvSlotType[] BagSlotOnly = [InvSlotType.Bag];

    /// <summary>
    /// If the bot has an empty Bag slot and is holding a weapon that only fits in Bag (not Any pockets),
    /// stows that weapon into the Bag slot so hands are freed without dropping it.
    /// </summary>
    public static bool TryStowBagEligibleHeldWeapon(Character bot)
    {
        if (bot?.Inventory == null || bot.Inventory.GetItemInLimbSlot(InvSlotType.Bag) != null)
        {
            return false;
        }

        if (TryStowBagEligibleHeldWeaponSlot(bot, bot.Inventory.GetItemInLimbSlot(InvSlotType.RightHand)))
        {
            return true;
        }

        var left = bot.Inventory.GetItemInLimbSlot(InvSlotType.LeftHand);
        return left != bot.Inventory.GetItemInLimbSlot(InvSlotType.RightHand) &&
               TryStowBagEligibleHeldWeaponSlot(bot, left);
    }

    private static bool TryStowBagEligibleHeldWeaponSlot(Character bot, Item? held)
    {
        if (held == null || held.Removed || held.Prefab == null || !held.HasTag(Tags.Weapon))
        {
            return false;
        }

        var allowed = LoadoutHelpers.GetPrefabAllowedSlots(held.Prefab);
        if ((allowed & InvSlotType.Any) == InvSlotType.None &&
            (allowed & InvSlotType.Bag) != InvSlotType.None)
        {
            return bot.Inventory.TryPutItem(held, bot, BagSlotOnly, createNetworkEvent: true);
        }

        return false;
    }

    /// <summary>
    /// Returns true if the bot is holding an item in either hand that cannot be stowed into an available
    /// <see cref="InvSlotType.Any"/> pocket OR an empty <see cref="InvSlotType.Bag"/> slot.
    /// </summary>
    public static bool HasUnstowableHeldItem(Character bot)
    {
        if (bot?.Inventory == null) { return false; }

        bool bagEmpty = bot.Inventory.GetItemInLimbSlot(InvSlotType.Bag) == null;
        var right = bot.Inventory.GetItemInLimbSlot(InvSlotType.RightHand);
        if (IsHeldItemUnstowable(bot, right, bagEmpty))
        {
            return true;
        }

        var left = bot.Inventory.GetItemInLimbSlot(InvSlotType.LeftHand);
        return left != right && IsHeldItemUnstowable(bot, left, bagEmpty);
    }

    private static bool IsHeldItemUnstowable(Character bot, Item? held, bool bagEmpty)
    {
        if (held == null || held.Removed) { return false; }

        bool canFitAny = held.AllowedSlots.Contains(InvSlotType.Any) && bot.Inventory.IsAnySlotAvailable(held);
        bool canFitBag = held.AllowedSlots.Contains(InvSlotType.Bag) && bagEmpty;
        return !canFitAny && !canFitBag;
    }

    public static bool RequiresBothHands(Item item)
    {
        if (item == null || item.Removed) { return false; }

        bool hasBothHands = false;
        bool hasSingleHand = false;
        if (item.AllowedSlots is HashSet<InvSlotType> slotSet)
        {
            foreach (var slot in slotSet)
            {
                if (slot.HasFlag(CharacterInventory.HandSlots))
                {
                    hasBothHands = true;
                }
                else if (slot is InvSlotType.LeftHand or InvSlotType.RightHand or InvSlotType.Any)
                {
                    hasSingleHand = true;
                }
            }
        }
        else
        {
            foreach (var slot in item.AllowedSlots)
            {
                if (slot.HasFlag(CharacterInventory.HandSlots))
                {
                    hasBothHands = true;
                }
                else if (slot is InvSlotType.LeftHand or InvSlotType.RightHand or InvSlotType.Any)
                {
                    hasSingleHand = true;
                }
            }
        }

        return hasBothHands && !hasSingleHand;
    }

    public static bool FitsInSingleHand(Item item)
    {
        if (item == null || item.Removed) { return false; }
        if (item.AllowedSlots is HashSet<InvSlotType> slotSet)
        {
            foreach (var slot in slotSet)
            {
                if (slot is InvSlotType.LeftHand or InvSlotType.RightHand or InvSlotType.Any)
                {
                    return true;
                }
            }
            return false;
        }

        foreach (var slot in item.AllowedSlots)
        {
            if (slot is InvSlotType.LeftHand or InvSlotType.RightHand or InvSlotType.Any)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Returns true if <paramref name="item"/> is a non-functional storage container (cabinet, locker, crate,
    /// briefcase, backpack, toolbelt, shelf, ammo rack, etc.) rather than a weapon, tool, diving suit, or ammo box.
    /// </summary>
    public static bool IsStorageContainerItem(Item? item, out ItemContainer? container)
    {
        container = null;
        if (item == null || item.Removed) { return false; }

        var c = item.GetComponent<ItemContainer>();
        if (c == null || !c.DrawInventory || !c.AllowDragAndDrop || c.AutoInject)
        {
            return false;
        }

        if (item.HasTag(Tags.HeavyDivingGear) ||
            item.HasTag(Tags.LightDivingGear) ||
            item.HasTag(Tags.Weapon) ||
            item.HasTag("ammobox".ToIdentifier()) ||
            item.HasTag("railgunammo".ToIdentifier()) ||
            item.HasTag("depthchargeammo".ToIdentifier()) ||
            item.HasTag("turretammo".ToIdentifier()) ||
            item.GetComponent<Projectile>() != null ||
            item.GetComponent<RangedWeapon>() != null ||
            item.GetComponent<RepairTool>() != null ||
            item.GetComponent<WifiComponent>() != null ||
            item.Components.Any(comp => comp.GetType().Name is "MeleeWeapon" or "Sprayer" or "Sonar" or "StatusMonitor"))
        {
            return false;
        }

        container = c;
        return true;
    }

    public static List<StorageContainerInfo> GetBotStorageContainers(Character bot)
    {
        var result = new List<StorageContainerInfo>();
        if (bot?.Inventory == null) { return result; }

        var seen = new HashSet<ushort>();

        // Bag slot first, then any other carried storage containers (toolbelts, bandoliers, uniform/vest storage, cargo scooters).
        int bagSlot = bot.Inventory.FindLimbSlot(InvSlotType.Bag);
        if (bagSlot >= 0 && bot.Inventory.GetItemAt(bagSlot) is { } bagItem)
        {
            TryAddStorageContainer(bagItem, seen, result);
        }

        for (int i = 0; i < bot.Inventory.Capacity; i++)
        {
            foreach (Item item in bot.Inventory.GetItemsAt(i))
            {
                TryAddStorageContainer(item, seen, result);
            }
        }

        return result;
    }

    private static void TryAddStorageContainer(
        Item item,
        HashSet<ushort> seen,
        List<StorageContainerInfo> result)
    {
        if (item == null || item.Removed || !seen.Add(item.ID)) { return; }

        if (!IsStorageContainerItem(item, out var container) || container == null)
        {
            return;
        }

        var allowedSlots = new List<int>();
        bool isScooter = item.HasTag(Tags.Scooter);
        int batterySubSlot = isScooter && container.HasSubContainers
            ? (container.FindSuitableSubContainerIndex(Tags.MobileBattery) ?? -1)
            : -1;

        for (int i = 0; i < container.Capacity; i++)
        {
            if (isScooter && (i == batterySubSlot || IsBatteryOnlySlot(container, i)))
            {
                continue;
            }
            allowedSlots.Add(i);
        }

        if (allowedSlots.Count > 0)
        {
            result.Add(new StorageContainerInfo(item, container, allowedSlots));
        }
    }

    public static bool IsBatteryOnlySlot(ItemContainer container, int slotIndex)
    {
        if (!ItemPrefab.Prefabs.TryGet("batterycell".ToIdentifier(), out var batteryPrefab) ||
            !ItemPrefab.Prefabs.TryGet("wrench".ToIdentifier(), out var wrenchPrefab))
        {
            return false;
        }

        return container.CanBeContained(batteryPrefab, slotIndex) &&
               !container.CanBeContained(wrenchPrefab, slotIndex);
    }

    public static bool TryCreateCandidateItem(
        Item? item,
        out LootCandidateItem candidate,
        Func<Item, bool>? allowZeroConditionPredicate = null)
    {
        if (item == null || item.Removed || item.Prefab == null)
        {
            candidate = default;
            return false;
        }

        float maxHealth = Math.Max(1f, item.MaxCondition);
        float condRatio = Math.Clamp(item.Condition / maxHealth, 0f, 1f);
        bool isIdCard = LoadoutHelpers.IsIdCard(item.Prefab);
        bool isUnstorable = IsUnstorableOrBulky(item);
        bool allowZero = allowZeroConditionPredicate != null && allowZeroConditionPredicate(item);

        candidate = new LootCandidateItem(
            item.ID,
            item.Prefab.Identifier.Value,
            item.Quality,
            condRatio,
            item.Prefab.GetMaxStackSize(item.ParentInventory),
            isIdCard,
            isUnstorable,
            item.AllowedSlots.Contains(InvSlotType.Any),
            FitsInSingleHand: FitsInSingleHand(item),
            RequiresBothHands: RequiresBothHands(item),
            AllowZeroCondition: allowZero);
        return true;
    }

    public static List<LootCandidateItem> ToCandidateItems(
        IReadOnlyList<Item> items,
        Func<Item, bool>? allowZeroConditionPredicate = null)
    {
        var list = new List<LootCandidateItem>(items.Count);
        for (int i = 0; i < items.Count; i++)
        {
            if (TryCreateCandidateItem(items[i], out var candidate, allowZeroConditionPredicate))
            {
                list.Add(candidate);
            }
        }
        return list;
    }

    public static List<BotSlotState> BuildBotSlotSnapshots(
        Character bot,
        IReadOnlyList<Item> candidateItems,
        out Dictionary<ushort, ItemInventory> containerMap,
        bool includeHandSlots = false)
    {
        var slots = new List<BotSlotState>();
        containerMap = new Dictionary<ushort, ItemInventory>();

        var itemById = new Dictionary<ushort, Item>(candidateItems.Count);
        for (int i = 0; i < candidateItems.Count; i++)
        {
            var it = candidateItems[i];
            if (it != null) { itemById[it.ID] = it; }
        }

        var storageContainers = GetBotStorageContainers(bot);
        for (int cIdx = 0; cIdx < storageContainers.Count; cIdx++)
        {
            var info = storageContainers[cIdx];
            var inv = info.Container.Inventory;
            containerMap[info.ContainerItem.ID] = inv;

            for (int sIdx = 0; sIdx < info.AllowedSlotIndices.Count; sIdx++)
            {
                int slotIndex = info.AllowedSlotIndices[sIdx];
                var itemsInSlot = inv.GetItemsAt(slotIndex);
                Item? first = itemsInSlot.FirstOrDefault();

                slots.Add(new BotSlotState
                {
                    ContainerId = info.ContainerItem.ID,
                    SlotIndex = slotIndex,
                    Kind = BotSlotKind.StorageContainer,
                    ExistingPrefabId = first?.Prefab?.Identifier.Value,
                    ExistingCount = itemsInSlot.Count(),
                    MaxStackSize = first?.Prefab?.GetMaxStackSize(inv) ?? info.Container.MaxStackSize,
                    ExistingQuality = first?.Quality,
                    ExistingConditionRatio = first != null ? Math.Clamp(first.Condition / Math.Max(1f, first.MaxCondition), 0f, 1f) : null,
                    CanAcceptItem = id =>
                        itemById.TryGetValue(id, out var candidate) &&
                        info.Container.CanBeContained(candidate, slotIndex) &&
                        inv.CanBePutInSlot(candidate, slotIndex)
                });
            }
        }

        if (bot?.Inventory != null)
        {
            var charInv = bot.Inventory;
            for (int i = 0; i < charInv.Capacity; i++)
            {
                var slotType = charInv.SlotTypes[i];
                BotSlotKind kind;
                if (slotType == InvSlotType.Any)
                {
                    kind = BotSlotKind.AnyPocket;
                }
                else if (includeHandSlots && slotType == InvSlotType.RightHand)
                {
                    kind = BotSlotKind.RightHand;
                }
                else if (includeHandSlots && slotType == InvSlotType.LeftHand)
                {
                    kind = BotSlotKind.LeftHand;
                }
                else
                {
                    continue;
                }

                int slotIndex = i;
                var itemsInSlot = charInv.GetItemsAt(slotIndex);
                Item? first = itemsInSlot.FirstOrDefault();

                slots.Add(new BotSlotState
                {
                    ContainerId = 0,
                    SlotIndex = slotIndex,
                    Kind = kind,
                    ExistingPrefabId = first?.Prefab?.Identifier.Value,
                    ExistingCount = itemsInSlot.Count(),
                    MaxStackSize = first?.Prefab?.GetMaxStackSize(charInv) ?? 64,
                    ExistingQuality = first?.Quality,
                    ExistingConditionRatio = first != null ? Math.Clamp(first.Condition / Math.Max(1f, first.MaxCondition), 0f, 1f) : null,
                    CanAcceptItem = id =>
                        itemById.TryGetValue(id, out var candidate) &&
                        (kind is BotSlotKind.LeftHand or BotSlotKind.RightHand
                            ? CanPutInHandSlot(charInv, candidate, slotIndex, slotType)
                            : charInv.CanBePutInSlot(candidate, slotIndex))
                });
            }
        }

        return slots;
    }

    private static bool CanPutInHandSlot(CharacterInventory charInv, Item candidate, int slotIndex, InvSlotType slotType)
    {
        if (RequiresBothHands(candidate))
        {
            return charInv.GetItemInLimbSlot(InvSlotType.LeftHand) == null &&
                   charInv.GetItemInLimbSlot(InvSlotType.RightHand) == null &&
                   charInv.CanBePutInSlot(candidate, slotIndex);
        }

        return charInv.CanBePutInSlot(candidate, slotIndex) &&
               (candidate.AllowedSlots.Contains(slotType) ||
                candidate.AllowedSlots.Contains(InvSlotType.Any));
    }

    public static bool TryExecuteTransfer(
        Character bot,
        Item item,
        LootPlacementPlan plan,
        Dictionary<ushort, ItemInventory> containerMap,
        bool allowHandFallback = false)
    {
        if (bot?.Inventory == null || item == null || item.Removed) { return false; }

        if (plan.UsesBothHands)
        {
            if (bot.Inventory.GetItemInLimbSlot(InvSlotType.LeftHand) != null ||
                bot.Inventory.GetItemInLimbSlot(InvSlotType.RightHand) != null)
            {
                return false;
            }

            return bot.Inventory.TryPutItem(
                item,
                bot,
                new[] { CharacterInventory.HandSlots },
                createNetworkEvent: true);
        }

        if (plan.TargetContainerId == 0)
        {
            if (plan.TargetSlotKind is BotSlotKind.LeftHand or BotSlotKind.RightHand)
            {
                if (bot.Inventory.GetItemAt(plan.TargetSlotIndex) == null &&
                    bot.Inventory.TryPutItem(item, plan.TargetSlotIndex, allowSwapping: false, allowCombine: false, user: bot, createNetworkEvent: true))
                {
                    return true;
                }
            }
            else if (bot.Inventory.TryPutItem(item, plan.TargetSlotIndex, allowSwapping: false, allowCombine: true, user: bot, createNetworkEvent: true))
            {
                return true;
            }
        }
        else if (containerMap.TryGetValue(plan.TargetContainerId, out var targetInv))
        {
            if (targetInv.TryPutItem(item, plan.TargetSlotIndex, allowSwapping: false, allowCombine: true, user: bot, createNetworkEvent: true))
            {
                return true;
            }
        }

        // Fallback if slot shifted mid-frame: storage containers -> Any pockets -> optional empty hands.
        if (!IsUnstorableOrBulky(item))
        {
            foreach (var inv in containerMap.Values)
            {
                if (inv.TryPutItem(item, user: bot, createNetworkEvent: true))
                {
                    return true;
                }
            }

            if (item.AllowedSlots.Contains(InvSlotType.Any) &&
                bot.Inventory.TryPutItem(item, bot, CharacterInventory.AnySlot, createNetworkEvent: true))
            {
                return true;
            }
        }

        if (allowHandFallback)
        {
            if (RequiresBothHands(item))
            {
                if (bot.Inventory.GetItemInLimbSlot(InvSlotType.LeftHand) == null &&
                    bot.Inventory.GetItemInLimbSlot(InvSlotType.RightHand) == null)
                {
                    return bot.Inventory.TryPutItem(item, bot, new[] { CharacterInventory.HandSlots }, createNetworkEvent: true);
                }
            }
            else if (FitsInSingleHand(item))
            {
                int rightIdx = bot.Inventory.FindLimbSlot(InvSlotType.RightHand);
                if (rightIdx >= 0 &&
                    bot.Inventory.GetItemAt(rightIdx) == null &&
                    bot.Inventory.TryPutItem(item, rightIdx, allowSwapping: false, allowCombine: false, user: bot, createNetworkEvent: true))
                {
                    return true;
                }

                int leftIdx = bot.Inventory.FindLimbSlot(InvSlotType.LeftHand);
                if (leftIdx >= 0 &&
                    bot.Inventory.GetItemAt(leftIdx) == null &&
                    bot.Inventory.TryPutItem(item, leftIdx, allowSwapping: false, allowCombine: false, user: bot, createNetworkEvent: true))
                {
                    return true;
                }
            }
        }

        return false;
    }

    public static float GetTotalOxygenRatio(Character bot)
    {
        return bot?.Inventory == null ? 0f : SumOxygenInInventory(bot.Inventory, depth: 0);
    }

    private static float SumOxygenInInventory(Inventory? inv, int depth)
    {
        if (inv == null || depth > 4) { return 0f; }

        float total = 0f;
        int leftHandSlot = -1;
        Item? rightHandItem = null;
        if (depth == 0 && inv is CharacterInventory charInv)
        {
            leftHandSlot = charInv.FindLimbSlot(InvSlotType.LeftHand);
            rightHandItem = charInv.GetItemInLimbSlot(InvSlotType.RightHand);
        }

        for (int i = 0; i < inv.Capacity; i++)
        {
            var items = inv.GetItemsAt(i);
            if (items is IReadOnlyList<Item> slotItems)
            {
                for (int j = 0; j < slotItems.Count; j++)
                {
                    var item = slotItems[j];
                    if (item == null || item.Removed) { continue; }
                    if (i == leftHandSlot && item == rightHandItem) { continue; }

                    if (item.HasTag(Tags.OxygenSource) && item.Condition > 0f)
                    {
                        total += item.ConditionPercentage / 100f;
                    }

                    var ownInvs = item.OwnInventories;
                    if (ownInvs != null)
                    {
                        for (int k = 0; k < ownInvs.Length; k++)
                        {
                            total += SumOxygenInInventory(ownInvs[k], depth + 1);
                        }
                    }
                }
            }
            else
            {
                foreach (var item in items)
                {
                    if (item == null || item.Removed) { continue; }
                    if (i == leftHandSlot && item == rightHandItem) { continue; }

                    if (item.HasTag(Tags.OxygenSource) && item.Condition > 0f)
                    {
                        total += item.ConditionPercentage / 100f;
                    }

                    var ownInvs = item.OwnInventories;
                    if (ownInvs != null)
                    {
                        for (int k = 0; k < ownInvs.Length; k++)
                        {
                            total += SumOxygenInInventory(ownInvs[k], depth + 1);
                        }
                    }
                }
            }
        }

        return total;
    }

    public static bool IsLowOxygenOrHealth(Character bot, float minHealthPercent, float minOxygenRatio)
    {
        if (bot == null || bot.Removed || bot.IsDead) { return true; }
        if (bot.HealthPercentage < minHealthPercent)
        {
            return true;
        }

        if (bot.IsImmuneToPressure) { return false; }

        return GetTotalOxygenRatio(bot) < minOxygenRatio;
    }

    public static bool HasRemovableDivingSuit(Character bot) =>
        ShouldRemoveDivingSuit(bot, targetHull: null, out _);

    public static bool ShouldRemoveDivingSuit(Character bot, Hull? targetHull, out Item? divingSuit)
    {
        divingSuit = bot.Inventory?.FindEquippedItemByTag(Tags.HeavyDivingGear);
        if (divingSuit == null || !divingSuit.IsInteractable(bot))
        {
            return false;
        }

        if (divingSuit.HasTag(Tags.DivingGearWearableIndoors))
        {
            return false;
        }

        if (LoadoutCoordinator.IsWearingLoadoutDivingGear(bot))
        {
            return false;
        }

        if (targetHull != null &&
            bot.AIController is HumanAIController hai &&
            hai.NeedsDivingGear(targetHull, out _))
        {
            return false;
        }

        return true;
    }

    public static bool IsDrySafeHull(Hull? hull, Character bot)
    {
        if (hull == null || hull.IsAirlock || hull.IsWetRoom || hull.WaterPercentage >= 10f)
        {
            return false;
        }

        if (bot.AIController is HumanAIController hai && hai.NeedsDivingGear(hull, out _))
        {
            return false;
        }

        return !LoadoutHelpers.HullHasEnemy(hull, bot);
    }

    public static Hull? FindNearestDrySafeInteriorHull(Character bot, Submarine homeSub)
    {
        if (homeSub == null) { return null; }

        Hull? bestDry = null;
        float bestDryDistSq = float.MaxValue;
        Hull? fallbackSafe = null;
        float fallbackDistSq = float.MaxValue;

        foreach (Hull hull in Hull.HullList)
        {
            if (hull.Submarine != homeSub) { continue; }
            if (LoadoutHelpers.HullHasEnemy(hull, bot)) { continue; }

            float distSq = Vector2.DistanceSquared(bot.WorldPosition, hull.WorldPosition);

            if (IsDrySafeHull(hull, bot))
            {
                if (distSq < bestDryDistSq)
                {
                    bestDry = hull;
                    bestDryDistSq = distSq;
                }
            }
            else if (distSq < fallbackDistSq)
            {
                fallbackSafe = hull;
                fallbackDistSq = distSq;
            }
        }

        return bestDry ?? fallbackSafe;
    }

    public static bool IsSafeToStowSuitHull(Hull? hull, Character bot)
    {
        if (hull == null || hull.LethalPressure > 0f || hull.WaterPercentage >= 50f || hull.FireCount > 0)
        {
            return false;
        }

        if (bot.AIController is HumanAIController hai && hai.NeedsDivingGear(hull, out _))
        {
            return false;
        }

        return !LoadoutHelpers.HullHasEnemy(hull, bot);
    }

    public static Item? FindDivingSuitLocker(Character bot, Item divingSuit, HashSet<Submarine> allowedSubs)
    {
        Item? bestDedicated = null;
        float bestDedicatedDistSq = float.MaxValue;
        Item? bestAny = null;
        float bestAnyDistSq = float.MaxValue;

        var containers = Item.ContainerItems;
        for (int i = 0; i < containers.Count; i++)
        {
            var item = containers[i];
            if (item == null || item.Removed || item.Submarine == null || !allowedSubs.Contains(item.Submarine)) { continue; }
            if (!item.IsInteractable(bot) || !item.HasAccess(bot)) { continue; }
            if (!IsSafeToStowSuitHull(item.CurrentHull, bot)) { continue; }

            var container = item.GetComponent<ItemContainer>();
            if (container == null || container.Inventory == null) { continue; }
            if (!container.CanBeContained(divingSuit) || !container.Inventory.CanBePut(divingSuit)) { continue; }

            bool isDedicated = item.HasTag("diving".ToIdentifier()) ||
                               item.Prefab.Identifier.Value.Contains("divingsuitlocker", StringComparison.OrdinalIgnoreCase);
            float distSq = Vector2.DistanceSquared(bot.WorldPosition, item.WorldPosition);

            if (isDedicated)
            {
                if (distSq < bestDedicatedDistSq)
                {
                    bestDedicated = item;
                    bestDedicatedDistSq = distSq;
                }
            }
            else if (distSq < bestAnyDistSq)
            {
                bestAny = item;
                bestAnyDistSq = distSq;
            }
        }

        return bestDedicated ?? bestAny;
    }

    public static AIObjective CreateReturnObjective(
        Character character,
        Character? orderGiver,
        AIObjectiveManager objectiveManager,
        Submarine? preferredTarget)
    {
        var returnType = typeof(AIObjective).Assembly.GetType("Barotrauma.AIObjectiveReturn")
            ?? throw new InvalidOperationException("Barotrauma.AIObjectiveReturn type not found.");

        return (AIObjective)Activator.CreateInstance(
            returnType,
            character,
            orderGiver,
            objectiveManager,
            1.0f,
            preferredTarget,
            null)!;
    }
}
