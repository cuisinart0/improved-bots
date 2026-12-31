using System;
using System.Collections.Generic;
using ImprovedBots.Common;
using ImprovedBots.Common.Items;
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
/// locating onboard plasma cutters/oxygen tanks/scooters, and checking harvest reach.
/// </summary>
public static class MineResourcesHelpers
{
    public static bool IsEligibleResourceItem(Item? item, Character bot, bool includePlants)
    {
        return MineableResource.TryFrom(item, out var resource) &&
               resource.TryBuildSnapshot(bot, includePlants, out _);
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
            if (!MineableResource.TryFrom(item, out var resource) ||
                !resource.TryBuildSnapshot(bot, includePlants, out var snapshot))
            {
                continue;
            }

            itemById[item.ID] = item;
            snapshots.Add(snapshot);
        }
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
            if (!OxygenTank.TryFrom(entry.Item, out var tank) || tank.Item.Condition < 10f) { continue; }
            if (!ItemSourceHelpers.IsAvailableIndexedSourceForBot(in entry, bot, allowedSubs, now)) { continue; }

            float distSq = Vector2.DistanceSquared(bot.WorldPosition, entry.WorldPosition);
            if (tank.ConditionPercent >= 50f)
            {
                if (distSq < bestFullDistSq)
                {
                    bestFull = tank.Item;
                    bestFullDistSq = distSq;
                }
            }
            else
            {
                float score = distSq - tank.ConditionPercent * 200f;
                if (score < bestPartialScore)
                {
                    bestPartial = tank.Item;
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
        var indexed = ItemIndex.FindByTag(PlasmaCutter.CuttingEquipmentTag);

        Item? bestFueled = null;
        float bestFueledDistSq = float.MaxValue;
        Item? bestUnfueled = null;
        float bestUnfueledDistSq = float.MaxValue;
        bool canRefuelUnfueled = OxygenTank.TryFindBestSpareInInventory(bot, out _) ||
                                 FindBestOxygenTankOnSub(bot, allowedSubs, now) != null;

        for (int i = 0; i < indexed.Count; i++)
        {
            var entry = indexed[i];
            if (!PlasmaCutter.TryFrom(entry.Item, out var cutter)) { continue; }
            if (!ItemSourceHelpers.IsAvailableIndexedSourceForBot(in entry, bot, allowedSubs, now)) { continue; }

            float distSq = Vector2.DistanceSquared(bot.WorldPosition, entry.WorldPosition);
            if (cutter.IsFueled)
            {
                if (distSq < bestFueledDistSq)
                {
                    bestFueled = cutter.Item;
                    bestFueledDistSq = distSq;
                }
            }
            else if (canRefuelUnfueled && distSq < bestUnfueledDistSq)
            {
                bestUnfueled = cutter.Item;
                bestUnfueledDistSq = distSq;
            }
        }

        return bestFueled ?? bestUnfueled;
    }

    public static void TryStowPocketableHandItems(Character bot, Item? fallbackContainerItem = null) =>
        BotInventoryHelpers.TryStowHandItems(bot, fallbackContainerItem);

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
        if (!MineResourcesSettings.UseDivingScooter || DivingScooter.BotHasAny(bot))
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
