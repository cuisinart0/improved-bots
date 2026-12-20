using System;
using System.Collections.Generic;
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;

namespace ImprovedBots.Common;

/// <summary>
/// Shared airlock exit/entry and return helpers for outside missions
/// (Loot, Loot Corpses, Mine Resources) that hand off exterior swimming to
/// <c>OpenWaterNavigator</c>.
/// </summary>
public static class OutsideNavigationHelpers
{
    private const double DoorNudgeCooldownSeconds = 0.75;

    private readonly record struct ExteriorWaypointEntry(WayPoint Wp, bool IsOpenExterior, bool ConnectsToInterior);

    private static readonly Dictionary<ushort, double> LastDoorNudgeTime = new();
    private static readonly Dictionary<Hull, List<Controller>> HullControllersCache = new();
    private static readonly Dictionary<Submarine, List<ExteriorWaypointEntry>> ExteriorWaypointsCache = new();
    private static readonly Dictionary<Submarine, List<Gap>> ExteriorGapsCache = new();
    private static int _cachedExteriorWaypointsCount = -1;
    private static int _cachedExteriorGapsCount = -1;

    public static void ClearStaticState()
    {
        LastDoorNudgeTime.Clear();
        HullControllersCache.Clear();
        ExteriorWaypointsCache.Clear();
        ExteriorGapsCache.Clear();
        _cachedExteriorWaypointsCount = -1;
        _cachedExteriorGapsCount = -1;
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

        List<ExteriorWaypointEntry> entries = GetOrBuildExteriorWaypoints(sub);
        WayPoint? bestOpenConnected = null;
        float bestOpenConnectedDistSq = float.MaxValue;
        WayPoint? bestOpenAny = null;
        float bestOpenAnyDistSq = float.MaxValue;
        WayPoint? bestConnected = null;
        float bestConnectedDistSq = float.MaxValue;
        WayPoint? bestAny = null;
        float bestAnyDistSq = float.MaxValue;

        for (int i = 0; i < entries.Count; i++)
        {
            ExteriorWaypointEntry entry = entries[i];
            WayPoint wp = entry.Wp;
            if (wp.Removed) { continue; }

            float distSq = Vector2.DistanceSquared(wp.WorldPosition, towardsWorldPos);
            if (entry.IsOpenExterior && entry.ConnectsToInterior && distSq < bestOpenConnectedDistSq)
            {
                bestOpenConnected = wp;
                bestOpenConnectedDistSq = distSq;
            }
            if (entry.IsOpenExterior && distSq < bestOpenAnyDistSq)
            {
                bestOpenAny = wp;
                bestOpenAnyDistSq = distSq;
            }
            if (entry.ConnectsToInterior && distSq < bestConnectedDistSq)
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

    private static List<ExteriorWaypointEntry> GetOrBuildExteriorWaypoints(Submarine sub)
    {
        int totalWaypoints = WayPoint.WayPointList.Count;
        if (_cachedExteriorWaypointsCount != totalWaypoints)
        {
            ExteriorWaypointsCache.Clear();
            _cachedExteriorWaypointsCount = totalWaypoints;
        }

        if (ExteriorWaypointsCache.TryGetValue(sub, out var cached))
        {
            return cached;
        }

        var list = new List<ExteriorWaypointEntry>();
        var allWaypoints = WayPoint.WayPointList;
        for (int w = 0; w < allWaypoints.Count; w++)
        {
            WayPoint wp = allWaypoints[w];
            if (wp == null || wp.Removed || wp.Submarine != sub || wp.CurrentHull != null)
            {
                continue;
            }
            if (wp.SpawnType != SpawnType.Path) { continue; }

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

            list.Add(new ExteriorWaypointEntry(wp, isOpenExterior, connectsToInterior));
        }

        ExteriorWaypointsCache[sub] = list;
        return list;
    }

    /// <summary>
    /// Attempts to open a closed exterior airlock door attached to <paramref name="bot"/>'s current hull,
    /// supporting both integrated door buttons and separate wired airlock button controllers.
    /// Used as a recovery nudge if <see cref="IndoorsSteeringManager"/> finishes its path before opening the outer door.
    /// </summary>
    public static bool TryOpenNearbyExteriorDoor(Character bot)
    {
        if (bot == null || bot.Removed || bot.CurrentHull == null || bot.BothHandsDisabled)
        {
            return false;
        }

        double now = Timing.TotalTimeUnpaused;
        if (LastDoorNudgeTime.TryGetValue(bot.ID, out double lastTime) && now - lastTime < DoorNudgeCooldownSeconds)
        {
            return false;
        }
        LastDoorNudgeTime[bot.ID] = now;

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
                return true;
            }
        }

        // Wired/button-controlled airlock door: check direct links & connections first, then cached hull controllers.
        Controller? bestButton = null;
        float bestButtonScore = float.MaxValue;

        if (bestDoor.Item.linkedTo != null)
        {
            for (int i = 0; i < bestDoor.Item.linkedTo.Count; i++)
            {
                if (bestDoor.Item.linkedTo[i] is not Item linkedItem || linkedItem.Removed || linkedItem.CurrentHull != hull) { continue; }
                var ctrl = linkedItem.GetComponent<Controller>();
                if (ctrl == null || !bot.CanInteractWith(linkedItem)) { continue; }

                float dSq = Vector2.DistanceSquared(bot.WorldPosition, linkedItem.WorldPosition);
                if (dSq > 260f * 260f) { continue; }
                float score = dSq * 0.1f;
                if (score < bestButtonScore)
                {
                    bestButton = ctrl;
                    bestButtonScore = score;
                }
            }
        }

        if (bestButton == null && bestDoor.Item.Connections != null)
        {
            for (int c = 0; c < bestDoor.Item.Connections.Count; c++)
            {
                var conn = bestDoor.Item.Connections[c];
                if (conn?.Recipients == null) { continue; }
                for (int r = 0; r < conn.Recipients.Count; r++)
                {
                    Item? senderItem = conn.Recipients[r]?.Item;
                    if (senderItem == null || senderItem.Removed || senderItem.CurrentHull != hull) { continue; }
                    var ctrl = senderItem.GetComponent<Controller>();
                    if (ctrl == null || !bot.CanInteractWith(senderItem)) { continue; }

                    float dSq = Vector2.DistanceSquared(bot.WorldPosition, senderItem.WorldPosition);
                    if (dSq > 260f * 260f) { continue; }
                    float score = dSq * 0.1f;
                    if (score < bestButtonScore)
                    {
                        bestButton = ctrl;
                        bestButtonScore = score;
                    }
                }
            }
        }

        if (bestButton == null)
        {
            List<Controller> hullControllers = GetControllersInHull(hull);
            for (int i = 0; i < hullControllers.Count; i++)
            {
                Controller ctrl = hullControllers[i];
                Item item = ctrl.Item;
                if (item == null || item.Removed || item.CurrentHull != hull) { continue; }
                if (!bot.CanInteractWith(item)) { continue; }

                float dSq = Vector2.DistanceSquared(bot.WorldPosition, item.WorldPosition);
                if (dSq > 260f * 260f) { continue; }

                bool directlyLinked = bestDoor.Item.linkedTo != null && (bestDoor.Item.linkedTo.Contains(item) || item.linkedTo.Contains(bestDoor.Item));
                bool wiredToDoor = false;
                if (!directlyLinked && item.Connections != null)
                {
                    for (int c = 0; c < item.Connections.Count; c++)
                    {
                        var conn = item.Connections[c];
                        if (conn?.Recipients == null) { continue; }
                        for (int r = 0; r < conn.Recipients.Count; r++)
                        {
                            if (conn.Recipients[r]?.Item == bestDoor.Item)
                            {
                                wiredToDoor = true;
                                break;
                            }
                        }
                        if (wiredToDoor) { break; }
                    }
                }

                float doorDistSq = Vector2.DistanceSquared(item.WorldPosition, bestDoor.Item.WorldPosition);
                if (!directlyLinked && !wiredToDoor && doorDistSq > 160f * 160f) { continue; }

                float score = (directlyLinked || wiredToDoor) ? dSq * 0.1f : doorDistSq + dSq * 0.25f;
                if (score < bestButtonScore)
                {
                    bestButton = ctrl;
                    bestButtonScore = score;
                }
            }
        }

        if (bestButton != null && bestButton.Item.TryInteract(bot, ignoreRequiredItems: false, forceSelectKey: true))
        {
            return true;
        }

        return false;
    }

    private static List<Controller> GetControllersInHull(Hull hull)
    {
        if (HullControllersCache.TryGetValue(hull, out var cached))
        {
            return cached;
        }

        var list = new List<Controller>();
        var items = Item.ItemList;
        for (int i = 0; i < items.Count; i++)
        {
            Item item = items[i];
            if (item == null || item.Removed || item.CurrentHull != hull) { continue; }
            var ctrl = item.GetComponent<Controller>();
            if (ctrl != null)
            {
                list.Add(ctrl);
            }
        }
        HullControllersCache[hull] = list;
        return list;
    }

    /// <summary>
    /// Finds the best accessible exterior entry point (open hull breach or open/accessible exterior airlock)
    /// on a foreign submarine/wreck so an outside bot can swim into it before pathing through its interior.
    /// </summary>
    public static ISpatialEntity? FindBestSubEntryTarget(
        Character bot,
        Submarine? targetSub,
        Vector2 targetWorldPos,
        HashSet<ushort>? excludedGapIds = null)
    {
        if (bot == null || targetSub == null || targetSub.Removed) { return null; }

        List<Gap> subGaps = GetOrBuildExteriorGaps(targetSub);
        Gap? bestOpenGap = null;
        float bestOpenGapScore = float.MaxValue;
        Gap? bestDoorGap = null;
        float bestDoorGapScore = float.MaxValue;

        for (int i = 0; i < subGaps.Count; i++)
        {
            Gap gap = subGaps[i];
            if (gap.Removed) { continue; }
            if (excludedGapIds != null && excludedGapIds.Contains(gap.ID))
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

        return excludedGapIds != null && excludedGapIds.Count > 0
            ? null
            : FindNearestExteriorWaypoint(targetSub, targetWorldPos);
    }

    private static List<Gap> GetOrBuildExteriorGaps(Submarine targetSub)
    {
        int totalGaps = Gap.GapList.Count;
        if (_cachedExteriorGapsCount != totalGaps)
        {
            ExteriorGapsCache.Clear();
            _cachedExteriorGapsCount = totalGaps;
        }

        if (ExteriorGapsCache.TryGetValue(targetSub, out var cached))
        {
            return cached;
        }

        var list = new List<Gap>();
        var allGaps = Gap.GapList;
        for (int i = 0; i < allGaps.Count; i++)
        {
            Gap gap = allGaps[i];
            if (gap == null || gap.Removed || gap.Submarine != targetSub || gap.IsRoomToRoom)
            {
                continue;
            }
            list.Add(gap);
        }

        ExteriorGapsCache[targetSub] = list;
        return list;
    }

    /// <summary>
    /// Computes an exterior approach position slightly outside an entry <see cref="Gap"/>
    /// (away from its interior hull) so tightened hull-ignore radii cleanly reach the outside threshold.
    /// </summary>
    public static Vector2 GetExteriorEntryApproachPos(ISpatialEntity entryTarget, Submarine? targetSub)
    {
        if (entryTarget is Gap gap && gap.linkedTo != null)
        {
            Hull? interiorHull = null;
            for (int i = 0; i < gap.linkedTo.Count; i++)
            {
                if (gap.linkedTo[i] is Hull h && !h.Removed)
                {
                    interiorHull = h;
                    break;
                }
            }

            if (interiorHull != null)
            {
                Vector2 outward = gap.WorldPosition - interiorHull.WorldPosition;
                if (outward.LengthSquared() > 1f)
                {
                    outward.Normalize();
                    return gap.WorldPosition + outward * 60f;
                }
            }
        }

        return entryTarget.WorldPosition;
    }

    /// <summary>
    /// Builds the return sub-objective: either a direct GoTo into a dry/any hull when
    /// <paramref name="forceDirectAirlockReturn"/> is set (vanilla Return completed still outside),
    /// or the shared <see cref="BotLootAndReturnHelpers.CreateReturnObjective"/>.
    /// </summary>
    public static AIObjective CreateAirlockOrReturnObjective(
        Character character,
        Character? issuer,
        AIObjectiveManager objectiveManager,
        Submarine? preferredTarget,
        bool forceDirectAirlockReturn)
    {
        if (forceDirectAirlockReturn && preferredTarget != null)
        {
            Hull? dryHull = null;
            Hull? anyHull = null;
            var allHulls = Hull.HullList;
            for (int i = 0; i < allHulls.Count; i++)
            {
                Hull h = allHulls[i];
                if (h == null || h.Submarine != preferredTarget) { continue; }
                anyHull ??= h;
                if (BotLootAndReturnHelpers.IsDrySafeHull(h, character))
                {
                    dryHull = h;
                    break;
                }
            }

            Hull? targetHull = dryHull ?? anyHull;
            if (targetHull != null)
            {
                return new AIObjectiveGoTo(targetHull, character, objectiveManager)
                {
                    AllowGoingOutside = true,
                    SpeakIfFails = false,
                    requiredCondition = () => character.CurrentHull != null
                };
            }
        }

        return BotLootAndReturnHelpers.CreateReturnObjective(character, issuer, objectiveManager, preferredTarget);
    }
}
