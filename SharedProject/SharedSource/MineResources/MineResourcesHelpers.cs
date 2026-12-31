using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using ImprovedBots.Common;
using ImprovedBots.Core.LootCorpses;
using ImprovedBots.Core.Looting;
using ImprovedBots.Core.MineResources;
using ImprovedBots.Loadout;
using ImprovedBots.LootCorpses;
using ImprovedBots.Scheduling;
using Barotrauma;
using Barotrauma.Items.Components;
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
    private static readonly List<InvSlotType> HandSlots = new() { InvSlotType.RightHand, InvSlotType.LeftHand };

    private static readonly Type? LevelResourceType =
        typeof(ItemComponent).Assembly.GetType("Barotrauma.Items.Components.LevelResource");

    private static readonly Func<ItemComponent, bool>? LevelResourceAttachedGetter =
        BuildPropertyGetter<bool>(LevelResourceType, "Attached");

    private static readonly Func<ItemComponent, float>? LevelResourceDeattachDurationGetter =
        BuildPropertyGetter<float>(LevelResourceType, "DeattachDuration");

    private static readonly Func<ItemComponent, float>? LevelResourceDeattachTimerGetter =
        BuildPropertyGetter<float>(LevelResourceType, "DeattachTimer");

    private static Func<ItemComponent, T>? BuildPropertyGetter<T>(Type? targetType, string propName)
    {
        if (targetType == null) { return null; }
        var prop = targetType.GetProperty(propName);
        if (prop == null) { return null; }

        var param = Expression.Parameter(typeof(ItemComponent), "c");
        var cast = Expression.Convert(param, targetType);
        var access = Expression.Property(cast, prop);
        return Expression.Lambda<Func<ItemComponent, T>>(access, param).Compile();
    }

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
        if (lr != null && LevelResourceAttachedGetter != null)
        {
            return LevelResourceAttachedGetter(lr);
        }

        return item?.GetComponent<Holdable>()?.Attached ?? false;
    }

    public static float GetDeattachTimer(Item? item)
    {
        var lr = GetLevelResourceComponent(item);
        return lr != null && LevelResourceDeattachTimerGetter != null
            ? LevelResourceDeattachTimerGetter(lr)
            : 0f;
    }

    private static float GetDeattachDuration(ItemComponent levelResource) =>
        LevelResourceDeattachDurationGetter != null
            ? LevelResourceDeattachDurationGetter(levelResource)
            : 1f;

    public static Pickable? GetHandPickablePlant(Item? item)
    {
        if (item == null || item.Removed) { return null; }

        var components = item.Components;
        for (int i = 0; i < components.Count; i++)
        {
            if (components[i] is Pickable pickable &&
                pickable.CanBePicked &&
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

        var lr = GetLevelResourceComponent(item);
        return lr != null && LevelResourceAttachedGetter != null && LevelResourceAttachedGetter(lr);
    }

    public static bool IsEligibleResourceItem(Item? item, Character bot, bool includePlants)
    {
        return TryBuildResourceSnapshot(item, bot, includePlants, out _);
    }

    private static bool TryBuildResourceSnapshot(
        Item? item,
        Character bot,
        bool includePlants,
        out ResourceCandidateSnapshot snapshot)
    {
        snapshot = default;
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
            if (pickable == null || (levelResource == null && !pickable.IsAttached))
            {
                return false;
            }

            snapshot = new ResourceCandidateSnapshot(
                item.ID,
                item.WorldPosition.X,
                item.WorldPosition.Y,
                RequiresPlasmaCutter: false,
                IsPlant: true,
                IsInsideSubOrOutpost: false);
            return true;
        }

        if (item.HasTag(OreTag) && levelResource != null && float.IsFinite(GetDeattachDuration(levelResource)))
        {
            snapshot = new ResourceCandidateSnapshot(
                item.ID,
                item.WorldPosition.X,
                item.WorldPosition.Y,
                RequiresPlasmaCutter: LevelResourceAttachedGetter != null && LevelResourceAttachedGetter(levelResource),
                IsPlant: false,
                IsInsideSubOrOutpost: false);
            return true;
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
        GatherResourceSnapshots(bot, includePlants, snapshots, itemById);
        return snapshots;
    }

    public static void GatherResourceSnapshots(
        Character bot,
        bool includePlants,
        List<ResourceCandidateSnapshot> snapshots,
        Dictionary<ushort, Item> itemById)
    {
        snapshots.Clear();
        itemById.Clear();

        var allItems = Item.ItemList;
        for (int i = 0; i < allItems.Count; i++)
        {
            var item = allItems[i];
            if (!TryBuildResourceSnapshot(item, bot, includePlants, out var snapshot))
            {
                continue;
            }

            itemById[item.ID] = item;
            snapshots.Add(snapshot);
        }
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

        var inv = cutter.OwnInventory;
        bool hasOxygen = false;
        for (int i = 0; i < inv.Capacity; i++)
        {
            var items = inv.GetItemsAt(i);
            if (items is IReadOnlyList<Item> slotItems)
            {
                for (int j = 0; j < slotItems.Count; j++)
                {
                    var contained = slotItems[j];
                    if (contained == null || contained.Removed) { continue; }
                    if (contained.HasTag(WeldingToolFuelTag) && contained.Condition > 0f)
                    {
                        return false;
                    }
                    if (contained.HasTag(Tags.OxygenSource) && contained.Condition > 0f)
                    {
                        hasOxygen = true;
                    }
                }
            }
            else
            {
                foreach (Item contained in items)
                {
                    if (contained == null || contained.Removed) { continue; }
                    if (contained.HasTag(WeldingToolFuelTag) && contained.Condition > 0f)
                    {
                        return false;
                    }
                    if (contained.HasTag(Tags.OxygenSource) && contained.Condition > 0f)
                    {
                        hasOxygen = true;
                    }
                }
            }
        }

        return hasOxygen;
    }

    public static Item? FindPlasmaCutterInInventory(Character? bot, bool requireFueled)
    {
        if (bot?.Inventory == null) { return null; }

        (Item? Fueled, Item? FallbackUnfueled) state = (null, null);
        BotInventoryHelpers.WalkInventory(bot.Inventory, ref state, static (Item item, Inventory _, ref (Item? Fueled, Item? FallbackUnfueled) s) =>
        {
            if (IsPlasmaCutterItem(item))
            {
                if (IsCutterFueled(item))
                {
                    s.Fueled = item;
                    return BotInventoryHelpers.InventoryWalkAction.Stop;
                }
                s.FallbackUnfueled ??= item;
            }
            return BotInventoryHelpers.InventoryWalkAction.Continue;
        });

        return state.Fueled ?? (requireFueled ? null : state.FallbackUnfueled);
    }

    public static bool HasUsablePlasmaCutter(Character? bot)
    {
        if (bot?.Inventory == null || bot.Removed) { return false; }

        Item? wornSuit = bot.Inventory.FindEquippedItemByTag(Tags.HeavyDivingGear);
        (Inventory? WornSuitInv, bool HasUnfueledCutter, bool HasSpareOxygen, bool FoundUsable) state =
            (wornSuit?.OwnInventory, false, false, false);

        BotInventoryHelpers.WalkInventory(bot.Inventory, ref state, static (Item item, Inventory parentInv, ref (Inventory? WornSuitInv, bool HasUnfueledCutter, bool HasSpareOxygen, bool FoundUsable) s) =>
        {
            if (IsPlasmaCutterItem(item))
            {
                if (IsCutterFueled(item))
                {
                    s.FoundUsable = true;
                    return BotInventoryHelpers.InventoryWalkAction.Stop;
                }
                s.HasUnfueledCutter = true;
                if (s.HasSpareOxygen)
                {
                    s.FoundUsable = true;
                    return BotInventoryHelpers.InventoryWalkAction.Stop;
                }
                // Do not treat oxygen tanks inside a plasma cutter as spare oxygen.
                return BotInventoryHelpers.InventoryWalkAction.SkipChildren;
            }

            if (!s.HasSpareOxygen &&
                item.HasTag(Tags.OxygenSource) &&
                item.Condition > 0f &&
                parentInv != s.WornSuitInv)
            {
                s.HasSpareOxygen = true;
                if (s.HasUnfueledCutter)
                {
                    s.FoundUsable = true;
                    return BotInventoryHelpers.InventoryWalkAction.Stop;
                }
            }

            return BotInventoryHelpers.InventoryWalkAction.Continue;
        });

        return state.FoundUsable;
    }

    /// <summary>
    /// Finds a spare non-empty oxygen tank in the bot's inventory (excluding the worn diving suit's active tank).
    /// </summary>
    public static Item? FindSpareOxygenTankInInventory(Character? bot)
    {
        if (bot?.Inventory == null) { return null; }

        Item? wornSuit = bot.Inventory.FindEquippedItemByTag(Tags.HeavyDivingGear);
        (Inventory? WornSuitInv, Item? Best, float BestCondition) state = (wornSuit?.OwnInventory, null, 0f);

        BotInventoryHelpers.WalkInventory(bot.Inventory, ref state, static (Item item, Inventory parentInv, ref (Inventory? WornSuitInv, Item? Best, float BestCondition) s) =>
        {
            if (IsPlasmaCutterItem(item))
            {
                return BotInventoryHelpers.InventoryWalkAction.SkipChildren;
            }

            if (item.HasTag(Tags.OxygenSource) && item.Condition > 0f && parentInv != s.WornSuitInv &&
                item.ConditionPercentage > s.BestCondition)
            {
                s.Best = item;
                s.BestCondition = item.ConditionPercentage;
            }

            return BotInventoryHelpers.InventoryWalkAction.Continue;
        });

        return state.Best;
    }

    public static bool TryRefuelCutterFromInventory(Character bot, Item cutter)
    {
        if (bot == null || !IsPlasmaCutterItem(cutter) || cutter.OwnInventory == null) { return false; }
        if (IsCutterFueled(cutter)) { return true; }

        Item? spareTank = FindSpareOxygenTankInInventory(bot);
        if (spareTank == null) { return false; }

        // Remove any empty or unsafe tank currently inside the cutter first.
        var cutterInv = cutter.OwnInventory;
        for (int i = 0; i < cutterInv.Capacity; i++)
        {
            while (cutterInv.GetItemAt(i) is Item tank)
            {
                if (tank.Removed) { break; }
                if (!bot.Inventory.TryPutItem(tank, bot, CharacterInventory.AnySlot, createNetworkEvent: true))
                {
                    tank.Drop(bot);
                }
                if (cutterInv.GetItemAt(i) == tank) { break; }
            }
        }

        return cutterInv.TryPutItem(spareTank, bot, createNetworkEvent: true) && IsCutterFueled(cutter);
    }

    /// <summary>
    /// Finds the best accessible non-empty oxygen tank on the submarine (including oxygen tank shelves,
    /// lockers, cabinets, and floors) to refuel an empty plasma cutter.
    /// </summary>
    public static Item? FindBestOxygenTankOnSub(Character bot, HashSet<Submarine> allowedSubs, double now)
    {
        if (bot == null || bot.Removed || allowedSubs.Count == 0) { return null; }

        ItemIndex.EnsureFresh(2.0);
        var indexed = ItemIndex.FindByTag(Tags.OxygenSource);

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
            if (!ItemSourceHelpers.IsAvailableIndexedSourceForBot(in entry, bot, allowedSubs, now)) { continue; }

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

        ItemIndex.EnsureFresh(2.0);
        var indexed = ItemIndex.FindByTag(CuttingEquipmentTag);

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
            if (!ItemSourceHelpers.IsAvailableIndexedSourceForBot(in entry, bot, allowedSubs, now)) { continue; }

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

    public static void TryStowPocketableHandItems(Character bot, Item? fallbackContainerItem = null) =>
        BotInventoryHelpers.TryStowHandItems(bot, fallbackContainerItem);

    public static bool TryEquipPlasmaCutter(Character bot, Item cutter)
    {
        if (bot?.Inventory == null || cutter == null || cutter.Removed) { return false; }

        if (bot.HasEquippedItem(cutter))
        {
            return true;
        }

        // Stow any pocketable or Bag-eligible held item first so equipping the cutter never drops it.
        TryStowPocketableHandItems(bot);

        if (BotLootAndReturnHelpers.HasUnstowableHeldItem(bot))
        {
            return false;
        }

        return bot.Inventory.TryPutItem(cutter, bot, HandSlots, createNetworkEvent: true);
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

        return bot.Inventory.TryPutItem(scooter, bot, HandSlots, createNetworkEvent: true);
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
