using System;
using System.Collections.Generic;
using System.Linq;
using ImprovedBots.Common;
using ImprovedBots.Core.LootCorpses;
using ImprovedBots.Core.Looting;
using ImprovedBots.Core.Spatial;
using ImprovedBots.Loadout;
using ImprovedBots.Scheduling;
using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics;
using Microsoft.Xna.Framework;

namespace ImprovedBots.LootCorpses;

/// <summary>
/// Corpse- and scooter-specific Barotrauma adapters for Loot Corpses.
/// Shared sub/storage/slot/transfer/suit/dry-hull helpers live in <see cref="BotLootAndReturnHelpers"/>.
/// </summary>
public static class LootCorpsesHelpers
{
    public static Submarine? ResolveHomeSub(Character bot, out HashSet<Submarine> allowedSubs) =>
        BotLootAndReturnHelpers.ResolveHomeSub(bot, out allowedSubs);

    public static Submarine? ResolveHomeSub(Character bot, HashSet<Submarine> allowedSubsBuffer) =>
        BotLootAndReturnHelpers.ResolveHomeSub(bot, allowedSubsBuffer);

    public static WorldBounds GetSubWorldBounds(Submarine sub) =>
        BotLootAndReturnHelpers.GetSubWorldBounds(sub);

    public static bool IsUnstorableOrBulky(Item item) =>
        BotLootAndReturnHelpers.IsUnstorableOrBulky(item);

    public static List<BotLootAndReturnHelpers.StorageContainerInfo> GetBotStorageContainers(Character bot) =>
        BotLootAndReturnHelpers.GetBotStorageContainers(bot);

    public static List<LootCandidateItem> ToCandidateItems(IReadOnlyList<Item> items) =>
        BotLootAndReturnHelpers.ToCandidateItems(items);

    public static List<BotSlotState> BuildBotSlotSnapshots(
        Character bot,
        IReadOnlyList<Item> candidateItems,
        out Dictionary<ushort, ItemInventory> containerMap) =>
        BotLootAndReturnHelpers.BuildBotSlotSnapshots(bot, candidateItems, out containerMap, includeHandSlots: false);

    public static bool TryExecuteTransfer(
        Character bot,
        Item item,
        LootPlacementPlan plan,
        Dictionary<ushort, ItemInventory> containerMap) =>
        BotLootAndReturnHelpers.TryExecuteTransfer(bot, item, plan, containerMap, allowHandFallback: false);

    public static bool IsLowOxygenOrHealth(Character bot) =>
        BotLootAndReturnHelpers.IsLowOxygenOrHealth(
            bot,
            LootCorpsesConfig.MinHealthAbortPercent,
            LootCorpsesConfig.MinOxygenAbortRatio);

    public static bool HasRemovableDivingSuit(Character bot) =>
        BotLootAndReturnHelpers.HasRemovableDivingSuit(bot);

    public static bool ShouldRemoveDivingSuit(Character bot, Hull? targetHull, out Item? divingSuit) =>
        BotLootAndReturnHelpers.ShouldRemoveDivingSuit(bot, targetHull, out divingSuit);

    public static bool IsDrySafeHull(Hull? hull, Character bot) =>
        BotLootAndReturnHelpers.IsDrySafeHull(hull, bot);

    public static Hull? FindNearestDrySafeInteriorHull(Character bot, Submarine homeSub) =>
        BotLootAndReturnHelpers.FindNearestDrySafeInteriorHull(bot, homeSub);

    public static bool IsSafeToStowSuitHull(Hull? hull, Character bot) =>
        BotLootAndReturnHelpers.IsSafeToStowSuitHull(hull, bot);

    public static Item? FindDivingSuitLocker(Character bot, Item divingSuit, HashSet<Submarine> allowedSubs) =>
        BotLootAndReturnHelpers.FindDivingSuitLocker(bot, divingSuit, allowedSubs);

    public static bool IsEligibleCorpseCharacter(Character corpse, Character bot, HashSet<Submarine> allowedSubs)
    {
        if (corpse == null || corpse.Removed || !corpse.Enabled || !corpse.IsDead || corpse == bot)
        {
            return false;
        }

        if (corpse.TeamID == bot.TeamID || corpse.TeamID == CharacterTeamType.FriendlyNPC)
        {
            return false;
        }

        if (corpse.CurrentHull != null && corpse.Submarine != null)
        {
            if (corpse.Submarine.Info.IsOutpost ||
                corpse.Submarine.TeamID == CharacterTeamType.FriendlyNPC)
            {
                return false;
            }
        }

        return corpse.Inventory != null && corpse.IsInventoryAccessibleTo(bot);
    }

    public static float GetCorpseLootReach(Character corpse)
    {
        float colliderExtent = corpse?.AnimController?.Collider != null
            ? ConvertUnits.ToDisplayUnits(corpse.AnimController.Collider.GetMaxExtent())
            : 0f;
        return Math.Max(Character.MaxCharacterInteractionDistance, colliderExtent + 60f);
    }

    public static bool IsWithinCorpseLootReach(Character bot, Character corpse, float reach)
    {
        if (bot == null || corpse == null || bot.Removed || corpse.Removed) { return false; }

        bool sameSide = (bot.CurrentHull == null && corpse.CurrentHull == null) ||
                        (bot.CurrentHull != null && bot.CurrentHull == corpse.CurrentHull);
        if (!sameSide) { return false; }

        float reachSq = reach * reach;
        if ((Vector2.DistanceSquared(bot.WorldPosition, corpse.WorldPosition) <= reachSq ||
             Vector2.DistanceSquared(bot.WorldPosition, corpse.AnimController.MainLimb.WorldPosition) <= reachSq) &&
            bot.CanSeeTarget(corpse))
        {
            return true;
        }

        var limbs = corpse.AnimController?.Limbs;
        if (limbs == null) { return false; }

        float limbReachSq = Character.MaxCharacterInteractionDistance * Character.MaxCharacterInteractionDistance;
        for (int i = 0; i < limbs.Length; i++)
        {
            var limb = limbs[i];
            if (limb == null || limb.IsSevered || limb.Hidden) { continue; }
            if (Vector2.DistanceSquared(bot.WorldPosition, limb.WorldPosition) <= limbReachSq &&
                (bot.CanSeeTarget(limb) || bot.CanSeeTarget(corpse)))
            {
                return true;
            }
        }

        return false;
    }

    public static ISpatialEntity FindBestApproachEntity(Character bot, Character corpse)
    {
        var limbs = corpse?.AnimController?.Limbs;
        if (bot == null || corpse == null || bot.CurrentHull != null || limbs == null || limbs.Length == 0)
        {
            return corpse!;
        }

        Limb? bestOpenWaterVisible = null;
        float bestOpenWaterVisibleDistSq = float.MaxValue;
        Limb? bestOpenWater = null;
        float bestOpenWaterDistSq = float.MaxValue;
        Limb? bestVisible = null;
        float bestVisibleDistSq = float.MaxValue;
        Limb? bestAny = null;
        float bestAnyDistSq = float.MaxValue;

        for (int i = 0; i < limbs.Length; i++)
        {
            var limb = limbs[i];
            if (limb == null || limb.IsSevered || limb.Hidden) { continue; }

            float distSq = Vector2.DistanceSquared(bot.WorldPosition, limb.WorldPosition);
            bool inOpenWater = Hull.FindHull(limb.WorldPosition, useWorldCoordinates: true) == null;
            bool visible = bot.CanSeeTarget(limb);

            if (inOpenWater && visible && distSq < bestOpenWaterVisibleDistSq)
            {
                bestOpenWaterVisible = limb;
                bestOpenWaterVisibleDistSq = distSq;
            }
            else if (inOpenWater && distSq < bestOpenWaterDistSq)
            {
                bestOpenWater = limb;
                bestOpenWaterDistSq = distSq;
            }
            else if (visible && distSq < bestVisibleDistSq)
            {
                bestVisible = limb;
                bestVisibleDistSq = distSq;
            }
            else if (distSq < bestAnyDistSq)
            {
                bestAny = limb;
                bestAnyDistSq = distSq;
            }
        }

        return (ISpatialEntity?)(bestOpenWaterVisible ?? bestOpenWater ?? bestVisible ?? bestAny) ?? corpse;
    }

    public static bool HasAnyOutsideEligibleCorpse(
        Character bot,
        HashSet<Submarine> allowedSubs,
        WorldBounds subBounds,
        float rangeDisplay,
        double now)
    {
        var snapshots = GatherCorpseSnapshots(bot, allowedSubs, out var corpseById);
        for (int i = 0; i < snapshots.Count; i++)
        {
            var s = snapshots[i];
            if (!CorpseTargetSelector.IsEligible(in s, subBounds, rangeDisplay, bot.ID, LootCorpsesCoordinator.Reservations, skippedIds: null, now))
            {
                continue;
            }

            if (corpseById.TryGetValue(s.CharacterId, out var corpse) &&
                (corpse.CurrentHull == null || corpse.Submarine == null || !allowedSubs.Contains(corpse.Submarine)))
            {
                return true;
            }
        }

        return false;
    }

    public static List<Item> EnumerateLootableCorpseItems(Character corpse, Character bot)
    {
        var result = new List<Item>();
        if (corpse?.Inventory == null) { return result; }

        var seenIds = new HashSet<ushort>();
        var inv = corpse.Inventory;
        for (int i = 0; i < inv.Capacity; i++)
        {
            if (CharacterInventory.HealthInterfaceSlots.HasFlag(inv.SlotTypes[i]))
            {
                continue;
            }

            foreach (Item item in inv.GetItemsAt(i))
            {
                CollectLootableFromCorpseItem(item, bot, seenIds, result, depth: 0);
            }
        }

        return result;
    }

    private static void CollectLootableFromCorpseItem(
        Item item,
        Character bot,
        HashSet<ushort> seenIds,
        List<Item> result,
        int depth)
    {
        if (item == null || item.Removed || depth > 4 || !seenIds.Add(item.ID))
        {
            return;
        }

        if (item.GetComponent<Pickable>() == null ||
            !item.IsInteractable(bot) ||
            item.IsHidden ||
            item.IsStuckInHandSlot)
        {
            return;
        }

        bool isIdCard = LoadoutHelpers.IsIdCard(item.Prefab);
        bool isBulkyOrWearableOnly = IsUnstorableOrBulky(item);

        if (!isIdCard && !isBulkyOrWearableOnly)
        {
            if (item.ConditionPercentage > 0f)
            {
                result.Add(item);
            }
            return;
        }

        if (item.OwnInventory?.Container is { DrawInventory: true } container)
        {
            for (int i = 0; i < container.Inventory.Capacity; i++)
            {
                foreach (Item nested in container.Inventory.GetItemsAt(i))
                {
                    CollectLootableFromCorpseItem(nested, bot, seenIds, result, depth + 1);
                }
            }
        }
    }

    public static List<CorpseCandidateSnapshot> GatherCorpseSnapshots(
        Character bot,
        HashSet<Submarine> allowedSubs,
        out Dictionary<ushort, Character> corpseById)
    {
        var snapshots = new List<CorpseCandidateSnapshot>();
        corpseById = new Dictionary<ushort, Character>();

        var chars = Character.CharacterList;
        for (int i = 0; i < chars.Count; i++)
        {
            var corpse = chars[i];
            if (!IsEligibleCorpseCharacter(corpse, bot, allowedSubs))
            {
                continue;
            }

            var lootable = EnumerateLootableCorpseItems(corpse, bot);
            if (lootable.Count == 0)
            {
                continue;
            }

            corpseById[corpse.ID] = corpse;
            snapshots.Add(new CorpseCandidateSnapshot(
                corpse.ID,
                corpse.WorldPosition.X,
                corpse.WorldPosition.Y,
                HasLootableItems: true,
                IsFriendlyCrewOrOutpostNpc: false,
                IsInAllowedSubOrOutpost: false));
        }

        return snapshots;
    }

    public static bool BotHasScooter(Character? bot)
    {
        if (bot?.Inventory == null) { return false; }
        return bot.Inventory.FindItem(static i => i != null && !i.Removed && i.HasTag(Tags.Scooter), recursive: true) != null;
    }

    public static float GetScooterBestBatteryPercent(Item? scooter)
    {
        if (scooter?.OwnInventory == null) { return 0f; }

        float best = 0f;
        foreach (Item contained in scooter.OwnInventory.AllItems)
        {
            if (contained != null &&
                !contained.Removed &&
                contained.HasTag(Tags.MobileBattery) &&
                contained.Condition > 0f &&
                contained.ConditionPercentage > best)
            {
                best = contained.ConditionPercentage;
            }
        }
        return best;
    }

    public static bool ScooterProvidesCargoSlots(Item? scooter)
    {
        if (scooter == null || scooter.Removed) { return false; }
        var container = scooter.GetComponent<ItemContainer>();
        if (container == null || !container.DrawInventory || !container.AllowDragAndDrop || container.AutoInject)
        {
            return false;
        }

        int batterySubSlot = container.HasSubContainers
            ? (container.FindSuitableSubContainerIndex(Tags.MobileBattery) ?? -1)
            : -1;

        for (int i = 0; i < container.Capacity; i++)
        {
            if (i != batterySubSlot && !BotLootAndReturnHelpers.IsBatteryOnlySlot(container, i))
            {
                return true;
            }
        }
        return false;
    }

    public static Item? FindScooterToGrab(
        Character bot,
        Submarine? homeSub,
        HashSet<Submarine> allowedSubs,
        WorldBounds bounds,
        double now)
    {
        if (!LootCorpsesSettings.UseDivingScooter || BotHasScooter(bot))
        {
            return null;
        }

        if (homeSub == null || bot.CurrentHull == null || bot.Submarine == null || !allowedSubs.Contains(bot.Submarine))
        {
            return null;
        }

        if (!HasAnyOutsideEligibleCorpse(bot, allowedSubs, bounds, LootCorpsesSettings.RangeDisplayUnits, now))
        {
            return null;
        }

        LoadoutCoordinator.Reservations.PruneExpired(now);
        return FindBestAvailableScooter(bot, allowedSubs, now);
    }

    public static Item? FindBestAvailableScooter(Character bot, HashSet<Submarine> allowedSubs, double now)
    {
        if (bot == null || bot.Removed || allowedSubs.Count == 0) { return null; }

        ItemIndex.EnsureFresh(2.0);
        var indexed = ItemIndex.FindByTag(Tags.Scooter);
        if (indexed.Count == 0)
        {
            ItemIndex.Rebuild();
            indexed = ItemIndex.FindByTag(Tags.Scooter);
        }

        if (indexed.Count == 0) { return null; }

        var botSlots = BuildBotSlotSnapshots(bot, Array.Empty<Item>(), out _);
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

        for (int i = 0; i < indexed.Count; i++)
        {
            var entry = indexed[i];
            var item = entry.Item;
            if (!LoadoutHelpers.IsAllowedSource(item, bot, allowedSubs)) { continue; }
            if (LoadoutHelpers.IsHullHazardous(entry.Hull, bot) || LoadoutHelpers.HullHasEnemy(entry.Hull, bot)) { continue; }

            float batteryPercent = GetScooterBestBatteryPercent(item);
            bool reservedByOther = LoadoutCoordinator.Reservations.IsReservedByOther(item.ID, bot.ID, now);

            byId[item.ID] = item;
            snapshots.Add(new ScooterCandidateSnapshot(
                item.ID,
                entry.WorldPosition.X,
                entry.WorldPosition.Y,
                batteryPercent,
                entry.Quality,
                FitsInAnySlot: !IsUnstorableOrBulky(item),
                ProvidesCargoSlots: ScooterProvidesCargoSlots(item),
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
        if (bot == null || scooter == null || scooter.Removed) { return null; }

        ItemContainer? best = null;
        float bestDistSq = float.MaxValue;

        var containers = Item.ContainerItems;
        for (int i = 0; i < containers.Count; i++)
        {
            var item = containers[i];
            if (item == null || item.Removed || item.Submarine == null || !allowedSubs.Contains(item.Submarine)) { continue; }
            if (preferredHull != null && item.CurrentHull != preferredHull) { continue; }
            if (!item.IsInteractable(bot) || !item.HasAccess(bot) || item.HasTag(Tags.DontTakeItems)) { continue; }
            if (item.HasTag(Tags.DivingGear) || item.HasTag(Tags.HeavyDivingGear)) { continue; }
            if (LoadoutHelpers.HullHasEnemy(item.CurrentHull, bot)) { continue; }

            var container = item.GetComponent<ItemContainer>();
            if (container?.Inventory == null ||
                !container.CanBeContained(scooter) ||
                !container.Inventory.CanBePut(scooter))
            {
                continue;
            }

            float distSq = Vector2.DistanceSquared(bot.WorldPosition, item.WorldPosition);
            if (distSq < bestDistSq)
            {
                best = container;
                bestDistSq = distSq;
            }
        }

        return best;
    }

    /// <summary>
    /// Finds the exterior waypoint on <paramref name="sub"/> (CurrentHull == null) closest to
    /// <paramref name="towardsWorldPos"/>, preferring true open-water exterior nodes
    /// (not sitting on a door/gap threshold) that connect within 1-2 hops to an interior node
    /// so bots open the airlock door and walk completely outside the hull.
    /// </summary>
    public static WayPoint? FindNearestExteriorWaypoint(Submarine? sub, Vector2 towardsWorldPos)
    {
        if (sub == null || sub.Removed) { return null; }

        WayPoint? bestOpenConnected = null;
        float bestOpenConnectedDistSq = float.MaxValue;
        WayPoint? bestOpenAny = null;
        float bestOpenAnyDistSq = float.MaxValue;
        WayPoint? bestConnected = null;
        float bestConnectedDistSq = float.MaxValue;
        WayPoint? bestAny = null;
        float bestAnyDistSq = float.MaxValue;

        foreach (WayPoint wp in WayPoint.WayPointList)
        {
            if (wp == null || wp.Removed || wp.Submarine != sub || wp.CurrentHull != null)
            {
                continue;
            }
            if (wp.SpawnType != SpawnType.Path) { continue; }

            float distSq = Vector2.DistanceSquared(wp.WorldPosition, towardsWorldPos);
            bool isOpenExterior = wp.ConnectedGap == null && wp.ConnectedDoor == null;
            bool connectsToInterior = false;

            if (wp.linkedTo != null)
            {
                for (int i = 0; i < wp.linkedTo.Count; i++)
                {
                    if (wp.linkedTo[i] is not WayPoint neighbor) { continue; }
                    if (neighbor.CurrentHull != null)
                    {
                        connectsToInterior = true;
                        break;
                    }
                    // Check 2-hop connection through an exterior airlock door/gap waypoint.
                    if ((neighbor.ConnectedGap != null || neighbor.ConnectedDoor != null) && neighbor.linkedTo != null)
                    {
                        for (int j = 0; j < neighbor.linkedTo.Count; j++)
                        {
                            if (neighbor.linkedTo[j] is WayPoint hop2 && hop2.CurrentHull != null)
                            {
                                connectsToInterior = true;
                                break;
                            }
                        }
                        if (connectsToInterior) { break; }
                    }
                }
            }

            if (isOpenExterior && connectsToInterior && distSq < bestOpenConnectedDistSq)
            {
                bestOpenConnected = wp;
                bestOpenConnectedDistSq = distSq;
            }
            if (isOpenExterior && distSq < bestOpenAnyDistSq)
            {
                bestOpenAny = wp;
                bestOpenAnyDistSq = distSq;
            }
            if (connectsToInterior && distSq < bestConnectedDistSq)
            {
                bestConnected = wp;
                bestConnectedDistSq = distSq;
            }
            if (distSq < bestAnyDistSq)
            {
                bestAny = wp;
                bestAnyDistSq = distSq;
            }
        }

        return bestOpenConnected ?? bestOpenAny ?? bestConnected ?? bestAny;
    }

    /// <summary>
    /// Attempts to open a closed exterior airlock door attached to <paramref name="bot"/>'s current hull,
    /// supporting both integrated door buttons and separate wired airlock button controllers.
    /// Used as a recovery nudge if <see cref="IndoorsSteeringManager"/> finishes its path before opening the outer door.
    /// </summary>
    public static bool TryOpenNearbyExteriorDoor(Character bot, out string? detail)
    {
        detail = null;
        if (bot == null || bot.Removed || bot.CurrentHull == null || bot.BothHandsDisabled)
        {
            return false;
        }

        Hull hull = bot.CurrentHull;
        Door? bestDoor = null;
        float bestDoorDistSq = float.MaxValue;

        if (hull.ConnectedGaps != null)
        {
            for (int i = 0; i < hull.ConnectedGaps.Count; i++)
            {
                Gap gap = hull.ConnectedGaps[i];
                if (gap == null || gap.Removed || gap.IsRoomToRoom) { continue; }
                Door? door = gap.ConnectedDoor;
                if (door == null || door.Item == null || door.Item.Removed) { continue; }
                if (door.IsOpen || door.IsBroken || door.Stuck >= 90f) { continue; }
                if (!door.HasAccess(bot)) { continue; }

                float dSq = Vector2.DistanceSquared(bot.WorldPosition, door.Item.WorldPosition);
                if (dSq < 260f * 260f && dSq < bestDoorDistSq)
                {
                    bestDoor = door;
                    bestDoorDistSq = dSq;
                }
            }
        }

        if (bestDoor == null) { return false; }

        if (bestDoor.HasIntegratedButtons && bot.CanInteractWith(bestDoor.Item))
        {
            if (bestDoor.Item.TryInteract(bot, ignoreRequiredItems: false, forceSelectKey: true))
            {
                detail = $"integrated_door={bestDoor.Item.ID}";
                return true;
            }
        }

        // Wired/button-controlled airlock door: find the closest reachable button/controller in this hull.
        Controller? bestButton = null;
        float bestButtonScore = float.MaxValue;
        foreach (Item item in Item.ItemList)
        {
            if (item == null || item.Removed || item.CurrentHull != hull) { continue; }
            var ctrl = item.GetComponent<Controller>();
            if (ctrl == null) { continue; }
            if (!bot.CanInteractWith(item)) { continue; }

            float dSq = Vector2.DistanceSquared(bot.WorldPosition, item.WorldPosition);
            if (dSq > 260f * 260f) { continue; }

            bool directlyLinked = bestDoor.Item.linkedTo.Contains(item) || item.linkedTo.Contains(bestDoor.Item);
            bool wiredToDoor = false;
            if (!directlyLinked && item.Connections != null)
            {
                for (int c = 0; c < item.Connections.Count; c++)
                {
                    var conn = item.Connections[c];
                    if (conn?.Recipients == null) { continue; }
                    for (int r = 0; r < conn.Recipients.Count; r++)
                    {
                        Item? targetItem = conn.Recipients[r]?.Item;
                        if (targetItem == bestDoor.Item)
                        {
                            wiredToDoor = true;
                            break;
                        }
                    }
                    if (wiredToDoor) { break; }
                }
            }

            // Prefer buttons wired or linked to this exterior door, then buttons physically closest to the exterior door.
            float doorDistSq = Vector2.DistanceSquared(item.WorldPosition, bestDoor.Item.WorldPosition);
            if (!directlyLinked && !wiredToDoor && doorDistSq > 160f * 160f) { continue; }

            float score = (directlyLinked || wiredToDoor) ? dSq * 0.1f : doorDistSq + dSq * 0.25f;
            if (score < bestButtonScore)
            {
                bestButton = ctrl;
                bestButtonScore = score;
            }
        }

        if (bestButton != null && bestButton.Item.TryInteract(bot, ignoreRequiredItems: false, forceSelectKey: true))
        {
            detail = $"button={bestButton.Item.ID},door={bestDoor.Item.ID}";
            return true;
        }

        return false;
    }

    /// <summary>
    /// Finds the best accessible exterior entry point (open hull breach or open/accessible exterior airlock)
    /// on a foreign submarine/wreck so an outside bot can swim into it before pathing through its interior.
    /// </summary>
    public static ISpatialEntity? FindBestSubEntryTarget(Character bot, Submarine? targetSub, Vector2 targetWorldPos)
    {
        if (bot == null || targetSub == null || targetSub.Removed) { return null; }

        Gap? bestOpenGap = null;
        float bestOpenGapScore = float.MaxValue;
        Gap? bestDoorGap = null;
        float bestDoorGapScore = float.MaxValue;

        foreach (Gap gap in Gap.GapList)
        {
            if (gap == null || gap.Removed || gap.Submarine != targetSub || gap.IsRoomToRoom)
            {
                continue;
            }

            bool isOpenBreach = gap.ConnectedDoor == null && gap.Open > 0.35f;
            bool isUsableDoor = gap.ConnectedDoor != null &&
                                (gap.Open > 0.35f ||
                                 gap.ConnectedDoor.IsOpen ||
                                 gap.ConnectedDoor.IsBroken ||
                                 gap.ConnectedDoor.HasAccess(bot));

            if (!isOpenBreach && !isUsableDoor) { continue; }

            float score = Vector2.Distance(gap.WorldPosition, targetWorldPos) +
                          Vector2.Distance(gap.WorldPosition, bot.WorldPosition) * 0.35f;

            if (isOpenBreach && score < bestOpenGapScore)
            {
                bestOpenGap = gap;
                bestOpenGapScore = score;
            }
            else if (isUsableDoor && score < bestDoorGapScore)
            {
                bestDoorGap = gap;
                bestDoorGapScore = score;
            }
        }

        if (bestOpenGap != null) { return bestOpenGap; }
        if (bestDoorGap != null) { return bestDoorGap; }

        return FindNearestExteriorWaypoint(targetSub, targetWorldPos);
    }

    /// <summary>
    /// Pushes a <see cref="SubClearanceNavigator"/> waypoint outward from the sub bounds by
    /// <paramref name="overshoot"/> so arriving within <c>closeEnough</c> still places the bot
    /// strictly past the padded boundary and guarantees clean Stage 1 -&gt; Stage 2 -&gt; Stage 3 progression.
    /// </summary>
    public static Vector2 BuildOvershotClearanceTarget(ClearancePoint cp, WorldBounds subBounds, float overshoot = 120f)
    {
        float x = cp.X;
        float y = cp.Y;

        if (x <= subBounds.MinX)
        {
            x -= overshoot;
        }
        else if (x >= subBounds.MaxX)
        {
            x += overshoot;
        }

        if (y <= subBounds.MinY)
        {
            y -= overshoot;
        }
        else if (y >= subBounds.MaxY)
        {
            y += overshoot;
        }

        return new Vector2(x, y);
    }
}
