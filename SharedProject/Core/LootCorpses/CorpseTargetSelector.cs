using System;
using System.Collections.Generic;
using ImprovedBots.Core.Spatial;

namespace ImprovedBots.Core.LootCorpses;

public readonly record struct CorpseCandidateSnapshot(
    ushort CharacterId,
    float WorldX,
    float WorldY,
    bool HasLootableItems,
    bool IsFriendlyCrewOrOutpostNpc,
    bool IsInAllowedSubOrOutpost);

/// <summary>
/// Pure corpse eligibility filtering and nearest-first target selection.
/// </summary>
public static class CorpseTargetSelector
{
    public static bool IsEligible(
        in CorpseCandidateSnapshot candidate,
        WorldBounds subBounds,
        float maxRangeDisplayUnits,
        ushort botId,
        CorpseReservationManager reservations,
        IReadOnlySet<ushort>? skippedIds,
        double now)
    {
        if (!candidate.HasLootableItems ||
            candidate.IsFriendlyCrewOrOutpostNpc ||
            candidate.IsInAllowedSubOrOutpost)
        {
            return false;
        }

        if (skippedIds != null && skippedIds.Contains(candidate.CharacterId))
        {
            return false;
        }

        if (reservations.IsReservedByOther(candidate.CharacterId, botId, now))
        {
            return false;
        }

        return LootCorpsesConfig.IsWithinRange(candidate.WorldX, candidate.WorldY, subBounds, maxRangeDisplayUnits);
    }

    public static CorpseCandidateSnapshot? SelectNearest(
        IReadOnlyList<CorpseCandidateSnapshot> candidates,
        float botX,
        float botY,
        WorldBounds subBounds,
        float maxRangeDisplayUnits,
        ushort botId,
        CorpseReservationManager reservations,
        IReadOnlySet<ushort>? skippedIds,
        double now)
    {
        CorpseCandidateSnapshot? best = null;
        float bestDistSq = float.MaxValue;

        for (int i = 0; i < candidates.Count; i++)
        {
            var candidate = candidates[i];
            if (!IsEligible(in candidate, subBounds, maxRangeDisplayUnits, botId, reservations, skippedIds, now))
            {
                continue;
            }

            float dx = candidate.WorldX - botX;
            float dy = candidate.WorldY - botY;
            float distSq = dx * dx + dy * dy;

            if (best == null ||
                distSq < bestDistSq ||
                (Math.Abs(distSq - bestDistSq) <= 0.001f && candidate.CharacterId < best.Value.CharacterId))
            {
                best = candidate;
                bestDistSq = distSq;
            }
        }

        return best;
    }

    public static bool IsStillValidActiveTarget(
        in CorpseCandidateSnapshot candidate,
        WorldBounds subBounds,
        float maxRangeDisplayUnits,
        float hysteresisDisplayUnits,
        ushort botId,
        CorpseReservationManager reservations,
        double now)
    {
        return IsEligible(
            in candidate,
            subBounds,
            maxRangeDisplayUnits + Math.Max(0f, hysteresisDisplayUnits),
            botId,
            reservations,
            skippedIds: null,
            now);
    }
}
