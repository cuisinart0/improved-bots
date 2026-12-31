using System;
using System.Collections.Generic;
using ImprovedBots.Core.Common;
using ImprovedBots.Core.Spatial;

namespace ImprovedBots.Core.Loot;

public readonly record struct LootTargetSnapshot(
    ushort TargetId,
    float WorldX,
    float WorldY,
    bool IsOnAllowedSub,
    bool HasLootableItems,
    bool CanFitInBotInventory,
    bool IsSharedContainerFallback = false);

/// <summary>
/// Pure tagged-loot eligibility filtering and nearest-first target selection.
/// </summary>
public static class LootTargetSelector
{
    public static bool IsEligible(
        in LootTargetSnapshot candidate,
        WorldBounds subBounds,
        float maxRangeDisplayUnits,
        ushort botId,
        EntityReservationManager reservations,
        IReadOnlySet<ushort>? skippedIds,
        double now,
        bool allowSharedContainerFallback = false)
    {
        if (candidate.IsOnAllowedSub ||
            !candidate.HasLootableItems ||
            !candidate.CanFitInBotInventory)
        {
            return false;
        }

        if (skippedIds != null && skippedIds.Contains(candidate.TargetId))
        {
            return false;
        }

        if (reservations.IsReservedByOther(candidate.TargetId, botId, now))
        {
            if (!allowSharedContainerFallback || !candidate.IsSharedContainerFallback)
            {
                return false;
            }
        }

        return BoundsMath.IsWithinRange(candidate.WorldX, candidate.WorldY, subBounds, maxRangeDisplayUnits);
    }

    public static LootTargetSnapshot? SelectNearest(
        IReadOnlyList<LootTargetSnapshot> candidates,
        float botX,
        float botY,
        WorldBounds subBounds,
        float maxRangeDisplayUnits,
        ushort botId,
        EntityReservationManager reservations,
        IReadOnlySet<ushort>? skippedIds,
        double now)
    {
        var unreserved = SelectNearestInternal(
            candidates, botX, botY, subBounds, maxRangeDisplayUnits, botId, reservations, skippedIds, now,
            allowSharedContainerFallback: false);
        if (unreserved.HasValue)
        {
            return unreserved;
        }

        // If all targets are reserved by other looters, allow sharing a multi-item container
        // so multiple looters can help empty one large cabinet/shelf/ammo rack together.
        return SelectNearestInternal(
            candidates, botX, botY, subBounds, maxRangeDisplayUnits, botId, reservations, skippedIds, now,
            allowSharedContainerFallback: true);
    }

    private static LootTargetSnapshot? SelectNearestInternal(
        IReadOnlyList<LootTargetSnapshot> candidates,
        float botX,
        float botY,
        WorldBounds subBounds,
        float maxRangeDisplayUnits,
        ushort botId,
        EntityReservationManager reservations,
        IReadOnlySet<ushort>? skippedIds,
        double now,
        bool allowSharedContainerFallback)
    {
        LootTargetSnapshot? best = null;
        float bestDistSq = float.MaxValue;

        for (int i = 0; i < candidates.Count; i++)
        {
            var candidate = candidates[i];
            if (!IsEligible(in candidate, subBounds, maxRangeDisplayUnits, botId, reservations, skippedIds, now, allowSharedContainerFallback))
            {
                continue;
            }

            float dx = candidate.WorldX - botX;
            float dy = candidate.WorldY - botY;
            float distSq = dx * dx + dy * dy;

            if (best == null ||
                distSq < bestDistSq ||
                (Math.Abs(distSq - bestDistSq) <= 0.001f && candidate.TargetId < best.Value.TargetId))
            {
                best = candidate;
                bestDistSq = distSq;
            }
        }

        return best;
    }

    public static bool IsStillValidActiveTarget(
        in LootTargetSnapshot candidate,
        WorldBounds subBounds,
        float maxRangeDisplayUnits,
        float hysteresisDisplayUnits,
        ushort botId,
        EntityReservationManager reservations,
        double now)
    {
        return IsEligible(
            in candidate,
            subBounds,
            maxRangeDisplayUnits + Math.Max(0f, hysteresisDisplayUnits),
            botId,
            reservations,
            skippedIds: null,
            now,
            allowSharedContainerFallback: candidate.IsSharedContainerFallback);
    }
}
