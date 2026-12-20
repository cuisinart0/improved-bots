using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ImprovedBots.Core.LootCorpses;
using ImprovedBots.Core.Looting;
using ImprovedBots.Core.MineResources;
using ImprovedBots.Loadout;
using ImprovedBots.LootCorpses;
using ImprovedBots.Scheduling;
using Barotrauma;
using Barotrauma.Items.Components;
using HarmonyLib;
using Microsoft.Xna.Framework;

namespace ImprovedBots.MineResources;

/// <summary>
/// Barotrauma adapters for discovering outside ores and harvestable plants,
/// locating/refueling plasma cutters, and checking harvest reach.
/// </summary>
public static class MineResourcesHelpers
{
    public static readonly Identifier OreTag = "ore".ToIdentifier();
    public static readonly Identifier PlantTag = "plant".ToIdentifier();
    public static readonly Identifier CuttingEquipmentTag = "cuttingequipment".ToIdentifier();
    public static readonly Identifier WeldingToolFuelTag = "weldingtoolfuel".ToIdentifier();

    private static readonly Type? LevelResourceType =
        typeof(ItemComponent).Assembly.GetType("Barotrauma.Items.Components.LevelResource");

    private static readonly PropertyInfo? LevelResourceAttachedProp =
        LevelResourceType != null ? AccessTools.Property(LevelResourceType, "Attached") : null;

    private static readonly PropertyInfo? LevelResourceDeattachDurationProp =
        LevelResourceType != null ? AccessTools.Property(LevelResourceType, "DeattachDuration") : null;

    private static readonly PropertyInfo? LevelResourceDeattachTimerProp =
        LevelResourceType != null ? AccessTools.Property(LevelResourceType, "DeattachTimer") : null;

    public static ItemComponent? GetLevelResourceComponent(Item? item)
    {
        if (item == null || item.Removed || LevelResourceType == null) { return null; }

        var components = item.Components;
        for (int i = 0; i < components.Count; i++)
        {
            var c = components[i];
            if (LevelResourceType.IsInstanceOfType(c))
            {
                return c;
            }
        }

        return null;
    }

    public static bool IsLevelResourceAttached(Item? item)
    {
        var lr = GetLevelResourceComponent(item);
        if (lr != null && LevelResourceAttachedProp != null)
        {
            return (bool)(LevelResourceAttachedProp.GetValue(lr) ?? false);
        }

        return item?.GetComponent<Holdable>()?.Attached ?? false;
    }

    public static float GetDeattachTimer(Item? item)
    {
        var lr = GetLevelResourceComponent(item);
        if (lr != null && LevelResourceDeattachTimerProp != null)
        {
            return (float)(LevelResourceDeattachTimerProp.GetValue(lr) ?? 0f);
        }

        return 0f;
    }

    private static float GetDeattachDuration(ItemComponent levelResource)
    {
        if (LevelResourceDeattachDurationProp != null)
        {
            return (float)(LevelResourceDeattachDurationProp.GetValue(levelResource) ?? 1f);
        }

        return 1f;
    }

    public static Pickable? GetHandPickablePlant(Item? item)
    {
        if (item == null || item.Removed) { return null; }

        foreach (var pickable in item.GetComponents<Pickable>())
        {
            if (pickable.CanBePicked &&
                float.IsFinite(pickable.PickingTime) &&
                pickable.PickingTime < float.MaxValue)
            {
                return pickable;
            }
        }

        return null;
    }

    public static bool RequiresPlasmaCutter(Item? item)
    {
        if (item == null || item.Removed || item.HasTag(PlantTag))
        {
            return false;
        }

        return GetLevelResourceComponent(item) != null && IsLevelResourceAttached(item);
    }

    public static bool IsEligibleResourceItem(Item? item, Character bot, bool includePlants)
    {
        if (item == null || item.Removed || item.Submarine != null || item.ParentInventory != null)
        {
            return false;
        }

        if (!item.IsInteractable(bot) || item.IsHidden || LootCorpsesHelpers.IsUnstorableOrBulky(item))
        {
            return false;
        }

        var levelResource = GetLevelResourceComponent(item);

        if (item.HasTag(PlantTag))
        {
            if (!includePlants) { return false; }
            var pickable = GetHandPickablePlant(item);
            return pickable != null && (levelResource != null || pickable.IsAttached);
        }

        if (item.HasTag(OreTag) && levelResource != null)
        {
            return float.IsFinite(GetDeattachDuration(levelResource));
        }

        return false;
    }

    public static List<ResourceCandidateSnapshot> GatherResourceSnapshots(
        Character bot,
        bool includePlants,
        out Dictionary<ushort, Item> itemById)
    {
        var snapshots = new List<ResourceCandidateSnapshot>();
        itemById = new Dictionary<ushort, Item>();

        var allItems = Item.ItemList;
        for (int i = 0; i < allItems.Count; i++)
        {
            var item = allItems[i];
            if (!IsEligibleResourceItem(item, bot, includePlants))
            {
                continue;
            }

            itemById[item.ID] = item;
            snapshots.Add(new ResourceCandidateSnapshot(
                item.ID,
                item.WorldPosition.X,
                item.WorldPosition.Y,
                RequiresPlasmaCutter: RequiresPlasmaCutter(item),
                IsPlant: item.HasTag(PlantTag),
                IsInsideSubOrOutpost: item.Submarine != null || item.CurrentHull != null));
        }

        return snapshots;
    }

    public static bool IsPlasmaCutterItem(Item? item)
    {
        if (item == null || item.Removed) { return false; }
        if (!item.HasTag(CuttingEquipmentTag)) { return false; }
        return item.GetComponent<RepairTool>() != null;
    }

    /// <summary>
    /// Returns true if the plasma cutter contains a non-empty oxygen tank (and not explosive welding fuel).
    /// </summary>
    public static bool IsCutterFueled(Item? cutter)
    {
        if (!IsPlasmaCutterItem(cutter) || cutter!.OwnInventory == null) { return false; }

        bool hasOxygen = false;
        foreach (Item contained in cutter.OwnInventory.AllItems)
        {
            if (contained == null || contained.Removed) { continue; }
            if (contained.HasTag(WeldingToolFuelTag) && contained.Condition > 0f)
            {
                // Never fire a plasma cutter loaded with welding fuel (it explodes).
                return false;
            }
            if (contained.HasTag(Tags.OxygenSource) && contained.Condition > 0f)
            {
                hasOxygen = true;
            }
        }

        return hasOxygen;
    }

    public static Item? FindPlasmaCutterInInventory(Character? bot, bool requireFueled)
    {
        if (bot?.Inventory == null) { return null; }

        Item? fallbackUnfueled = null;
        foreach (Item item in bot.Inventory.FindAllItems(IsPlasmaCutterItem, recursive: true))
        {
            if (IsCutterFueled(item))
            {
                return item;
            }
            fallbackUnfueled ??= item;
        }

        return requireFueled ? null : fallbackUnfueled;
    }

    public static bool HasUsablePlasmaCutter(Character? bot)
    {
        if (bot == null || bot.Removed) { return false; }
        if (FindPlasmaCutterInInventory(bot, requireFueled: true) != null)
        {
            return true;
        }

        Item? unfueled = FindPlasmaCutterInInventory(bot, requireFueled: false);
        return unfueled != null && FindSpareOxygenTankInInventory(bot) != null;
    }

    /// <summary>
    /// Finds a spare non-empty oxygen tank in the bot's inventory (excluding the worn diving suit's active tank).
    /// </summary>
    public static Item? FindSpareOxygenTankInInventory(Character? bot)
    {
        if (bot?.Inventory == null) { return null; }

        Item? wornSuit = bot.Inventory.FindEquippedItemByTag(Tags.HeavyDivingGear);
        Item? best = null;
        float bestCondition = 0f;

        foreach (Item item in bot.Inventory.FindAllItems(
                     static it => it != null && !it.Removed && it.HasTag(Tags.OxygenSource) && it.Condition > 0f,
                     recursive: true))
        {
            if (wornSuit?.OwnInventory != null && item.ParentInventory == wornSuit.OwnInventory)
            {
                continue;
            }
            if (item.ParentInventory?.Owner is Item ownerItem && IsPlasmaCutterItem(ownerItem))
            {
                continue;
            }

            if (item.ConditionPercentage > bestCondition)
            {
                best = item;
                bestCondition = item.ConditionPercentage;
            }
        }

        return best;
    }

    public static bool TryRefuelCutterFromInventory(Character bot, Item cutter)
    {
        if (bot == null || !IsPlasmaCutterItem(cutter) || cutter.OwnInventory == null) { return false; }
        if (IsCutterFueled(cutter)) { return true; }

        Item? spareTank = FindSpareOxygenTankInInventory(bot);
        if (spareTank == null) { return false; }

        // Remove any empty or unsafe tank currently inside the cutter first.
        var existing = cutter.OwnInventory.AllItems.ToList();
        for (int i = 0; i < existing.Count; i++)
        {
            var tank = existing[i];
            if (tank == null || tank.Removed) { continue; }
            if (!bot.Inventory.TryPutItem(tank, bot, CharacterInventory.AnySlot, createNetworkEvent: true))
            {
                tank.Drop(bot);
            }
        }

        return cutter.OwnInventory.TryPutItem(spareTank, bot, createNetworkEvent: true) && IsCutterFueled(cutter);
    }

    /// <summary>
    /// Finds the best accessible non-empty oxygen tank on the submarine (including oxygen tank shelves,
    /// lockers, cabinets, and floors) to refuel an empty plasma cutter.
    /// </summary>
    public static Item? FindBestOxygenTankOnSub(Character bot, HashSet<Submarine> allowedSubs, double now)
    {
        if (bot == null || bot.Removed || allowedSubs.Count == 0) { return null; }

        if (ItemIndex.Version == 0)
        {
            ItemIndex.Rebuild();
        }

        var indexed = ItemIndex.FindByTag(Tags.OxygenSource);
        if (indexed.Count == 0)
        {
            ItemIndex.Rebuild();
            indexed = ItemIndex.FindByTag(Tags.OxygenSource);
        }

        Item? bestFull = null;
        float bestFullDistSq = float.MaxValue;
        Item? bestPartial = null;
        float bestPartialScore = float.MaxValue;

        for (int i = 0; i < indexed.Count; i++)
        {
            var entry = indexed[i];
            var item = entry.Item;
            if (item == null || item.Removed || item.Condition < 10f) { continue; }
            if (item.HasTag(WeldingToolFuelTag)) { continue; }
            if (!LoadoutHelpers.IsAllowedSource(item, bot, allowedSubs)) { continue; }
            if (LoadoutHelpers.IsHullHazardous(entry.Hull, bot) || LoadoutHelpers.HullHasEnemy(entry.Hull, bot)) { continue; }
            if (LoadoutCoordinator.Reservations.IsReservedByOther(item.ID, bot.ID, now)) { continue; }

            float distSq = Vector2.DistanceSquared(bot.WorldPosition, entry.WorldPosition);
            if (item.ConditionPercentage >= 50f)
            {
                if (distSq < bestFullDistSq)
                {
                    bestFull = item;
                    bestFullDistSq = distSq;
                }
            }
            else
            {
                float score = distSq - item.ConditionPercentage * 200f;
                if (score < bestPartialScore)
                {
                    bestPartial = item;
                    bestPartialScore = score;
                }
            }
        }

        return bestFull ?? bestPartial;
    }

    public static Item? FindBestAvailableCutterOnSub(Character bot, HashSet<Submarine> allowedSubs, double now)
    {
        if (bot == null || bot.Removed || allowedSubs.Count == 0) { return null; }

        if (ItemIndex.Version == 0)
        {
            ItemIndex.Rebuild();
        }

        var indexed = ItemIndex.FindByTag(CuttingEquipmentTag);
        if (indexed.Count == 0)
        {
            ItemIndex.Rebuild();
            indexed = ItemIndex.FindByTag(CuttingEquipmentTag);
        }

        Item? bestFueled = null;
        float bestFueledDistSq = float.MaxValue;
        Item? bestUnfueled = null;
        float bestUnfueledDistSq = float.MaxValue;
        bool canRefuelUnfueled = FindSpareOxygenTankInInventory(bot) != null ||
                                 FindBestOxygenTankOnSub(bot, allowedSubs, now) != null;

        for (int i = 0; i < indexed.Count; i++)
        {
            var entry = indexed[i];
            var item = entry.Item;
            if (!IsPlasmaCutterItem(item)) { continue; }
            if (!LoadoutHelpers.IsAllowedSource(item, bot, allowedSubs)) { continue; }
            if (LoadoutHelpers.IsHullHazardous(entry.Hull, bot) || LoadoutHelpers.HullHasEnemy(entry.Hull, bot)) { continue; }
            if (LoadoutCoordinator.Reservations.IsReservedByOther(item.ID, bot.ID, now)) { continue; }

            float distSq = Vector2.DistanceSquared(bot.WorldPosition, entry.WorldPosition);
            if (IsCutterFueled(item))
            {
                if (distSq < bestFueledDistSq)
                {
                    bestFueled = item;
                    bestFueledDistSq = distSq;
                }
            }
            else if (canRefuelUnfueled && distSq < bestUnfueledDistSq)
            {
                bestUnfueled = item;
                bestUnfueledDistSq = distSq;
            }
        }

        return bestFueled ?? bestUnfueled;
    }

    public static Item? FindEquippedNonPocketableScooter(Character? bot)
    {
        var inv = bot?.Inventory;
        if (inv == null) { return null; }

        Item? right = inv.GetItemInLimbSlot(InvSlotType.RightHand);
        if (IsNonPocketableScooter(right)) { return right; }

        Item? left = inv.GetItemInLimbSlot(InvSlotType.LeftHand);
        if (IsNonPocketableScooter(left)) { return left; }

        return null;
    }

    public static bool IsNonPocketableScooter(Item? item) =>
        item != null &&
        !item.Removed &&
        item.HasTag(Tags.Scooter) &&
        !item.AllowedSlots.Contains(InvSlotType.Any);

    public static void TryStowPocketableHandItems(Character bot, Item? fallbackContainerItem = null)
    {
        if (bot == null || bot.Inventory == null) { return; }
        var inv = bot.Inventory;

        TryStowHandSlot(bot, inv, InvSlotType.RightHand, fallbackContainerItem);
        TryStowHandSlot(bot, inv, InvSlotType.LeftHand, fallbackContainerItem);
    }

    private static void TryStowHandSlot(Character bot, CharacterInventory inv, InvSlotType slotType, Item? fallbackContainerItem)
    {
        Item? held = inv.GetItemInLimbSlot(slotType);
        if (held == null || held.Removed || !held.AllowedSlots.Contains(InvSlotType.Any))
        {
            return;
        }

        if (bot.TryPutItemInAnySlot(held) || bot.TryPutItemInBag(held))
        {
            return;
        }

        if (fallbackContainerItem?.OwnInventory != null &&
            fallbackContainerItem != held &&
            !fallbackContainerItem.Removed)
        {
            fallbackContainerItem.OwnInventory.TryPutItem(held, bot, createNetworkEvent: true);
        }
    }

    public static bool TryEquipPlasmaCutter(Character bot, Item cutter)
    {
        if (bot?.Inventory == null || cutter == null || cutter.Removed) { return false; }

        if (bot.HasEquippedItem(cutter))
        {
            return true;
        }

        var handSlots = new List<InvSlotType> { InvSlotType.RightHand, InvSlotType.LeftHand };
        if (bot.Inventory.TryPutItem(cutter, bot, handSlots, createNetworkEvent: true))
        {
            return true;
        }

        // If hands are occupied by a pocketable item (e.g. underwater scooter), stow it first and retry.
        TryStowPocketableHandItems(bot);
        return bot.Inventory.TryPutItem(cutter, bot, handSlots, createNetworkEvent: true);
    }

    public static bool TryReequipParkedScooter(Character bot, Item scooter)
    {
        if (bot?.Inventory == null || scooter == null || scooter.Removed) { return false; }

        if (bot.HasEquippedItem(scooter))
        {
            return true;
        }

        // Free both hands before equipping a two-handed cargo scooter; if pockets are full,
        // the cargo scooter's own cargo slots can safely hold the plasma cutter.
        TryStowPocketableHandItems(bot, fallbackContainerItem: scooter);

        var handSlots = new List<InvSlotType> { InvSlotType.RightHand, InvSlotType.LeftHand };
        return bot.Inventory.TryPutItem(scooter, bot, handSlots, createNetworkEvent: true);
    }

    public static bool HasAnySpaceForItems(Character bot, IReadOnlyList<Item> candidates)
    {
        var slots = LootCorpsesHelpers.BuildBotSlotSnapshots(bot, candidates, out _);
        if (LootItemSelector.HasAnyEmptySlot(slots))
        {
            return true;
        }

        var candidateSnapshots = LootCorpsesHelpers.ToCandidateItems(candidates);
        return LootItemSelector.CanAnyItemFit(candidateSnapshots, slots);
    }

    public static bool TryPickUpLooseResource(Character bot, Item item)
    {
        if (bot?.Inventory == null || item == null || item.Removed || item.ParentInventory != null)
        {
            return false;
        }

        var rawList = new List<Item>(1) { item };
        var candidateItems = LootCorpsesHelpers.ToCandidateItems(rawList);
        var botSlots = LootCorpsesHelpers.BuildBotSlotSnapshots(bot, rawList, out var containerMap);
        var plan = LootItemSelector.PlanLooting(candidateItems, botSlots);

        if (plan.Placements.Count > 0 &&
            LootCorpsesHelpers.TryExecuteTransfer(bot, item, plan.Placements[0], containerMap))
        {
            return true;
        }

        return false;
    }

    public static Item? FindScooterToGrabForMining(
        Character bot,
        Submarine? homeSub,
        HashSet<Submarine> allowedSubs,
        double now)
    {
        if (!MineResourcesSettings.UseDivingScooter || LootCorpsesHelpers.BotHasScooter(bot))
        {
            return null;
        }

        if (homeSub == null || bot.CurrentHull == null || bot.Submarine == null || !allowedSubs.Contains(bot.Submarine))
        {
            return null;
        }

        LoadoutCoordinator.Reservations.PruneExpired(now);
        return LootCorpsesHelpers.FindBestAvailableScooter(bot, allowedSubs, now);
    }
}
