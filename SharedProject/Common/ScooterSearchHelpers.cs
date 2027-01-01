using ImprovedBots.Common.Items;
using ImprovedBots.Core.LootCorpses;
using ImprovedBots.Loadout;
using ImprovedBots.Scheduling;
using Barotrauma;
using Barotrauma.Items.Components;

namespace ImprovedBots.Common;

/// <summary>
/// Shared onboard scooter search and fallback return-container lookup used by outside missions.
/// </summary>
public static class ScooterSearchHelpers
{
    public static Item? FindBestAvailableScooter(Character bot, HashSet<Submarine> allowedSubs, double now)
    {
        if (!bot.IsPresent() || allowedSubs.Count == 0) { return null; }

        ItemIndex.EnsureFresh(2.0);
        var indexed = ItemIndex.FindByTag(Tags.Scooter);
        if (indexed.Count == 0)
        {
            ItemIndex.Rebuild();
            indexed = ItemIndex.FindByTag(Tags.Scooter);
        }

        if (indexed.Count == 0) { return null; }

        var botSlots = BotLootAndReturnHelpers.BuildBotSlotSnapshots(bot, [], out _, includeHandSlots: false);
        int emptyLootSlots = 0;
        for (int i = 0; i < botSlots.Count; i++)
        {
            if (botSlots[i].ExistingCount == 0)
            {
                emptyLootSlots++;
            }
        }

        var snapshots = new List<ScooterCandidateSnapshot>(indexed.Count);
        var byId = new Dictionary<ushort, Item>(indexed.Count);
        bool blockBulkyScooter = BotLootAndReturnHelpers.HasUnstowableHeldItem(bot);

        for (int i = 0; i < indexed.Count; i++)
        {
            var entry = indexed[i];
            if (!DivingScooter.TryFrom(entry.Item, out var candidate)) { continue; }
            var item = candidate.Item;
            if (blockBulkyScooter && BotInventoryHelpers.IsUnstorableOrBulky(item)) { continue; }
            if (!ItemSourceHelpers.IsAvailableIndexedSourceForBot(in entry, bot, allowedSubs, now, checkReservation: false)) { continue; }

            float batteryPercent = candidate.BestBatteryPercent;
            bool reservedByOther = LoadoutCoordinator.Reservations.IsReservedByOther(item.ID, bot.ID, now);

            byId[item.ID] = item;
            snapshots.Add(new ScooterCandidateSnapshot(
                item.ID,
                entry.WorldPosition.X,
                entry.WorldPosition.Y,
                batteryPercent,
                entry.Quality,
                FitsInAnySlot: !BotInventoryHelpers.IsUnstorableOrBulky(item),
                ProvidesCargoSlots: candidate.HasCargoSlots,
                IsReservedByOther: reservedByOther));
        }

        var chosen = ScooterSelector.SelectBest(snapshots, bot.WorldPosition.X, bot.WorldPosition.Y, emptyLootSlots);
        return chosen.HasValue && byId.TryGetValue(chosen.Value.ItemId, out var scooter) ? scooter : null;
    }

    public static ItemContainer? FindFallbackScooterContainer(
        Character bot,
        Item scooter,
        Hull? preferredHull,
        HashSet<Submarine> allowedSubs)
    {
        if (!bot.IsPresent() || !scooter.IsPresent()) { return null; }

        ItemContainer? best = null;
        float bestDistSq = float.MaxValue;

        var containers = Item.ContainerItems;
        for (int i = 0; i < containers.Count; i++)
        {
            var item = containers[i];
            if (!item.IsOnAllowedSub(allowedSubs)) { continue; }
            if (preferredHull != null && item.CurrentHull != preferredHull) { continue; }
            if (!item.IsInteractable(bot) || !item.HasAccess(bot) || item.HasTag(Tags.DontTakeItems)) { continue; }
            if (item.HasTag(Tags.DivingGear) || item.HasTag(Tags.HeavyDivingGear)) { continue; }
            if (HullSafetyHelpers.HullHasEnemy(item.CurrentHull, bot)) { continue; }

            if (!item.TryGetComponent(out ItemContainer container) ||
                container.Inventory == null ||
                !container.CanBeContained(scooter) ||
                !container.Inventory.CanBePut(scooter))
            {
                continue;
            }

            float distSq = bot.DistanceSquaredTo(item);
            if (distSq < bestDistSq)
            {
                best = container;
                bestDistSq = distSq;
            }
        }

        return best;
    }
}