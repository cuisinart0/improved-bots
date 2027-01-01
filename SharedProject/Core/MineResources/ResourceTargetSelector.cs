using ImprovedBots.Core.Common;
using ImprovedBots.Core.Spatial;

namespace ImprovedBots.Core.MineResources;

public readonly record struct ResourceCandidateSnapshot(
    ushort ItemId,
    float WorldX,
    float WorldY,
    bool RequiresPlasmaCutter,
    bool IsPlant,
    bool IsInsideSubOrOutpost);

/// <summary>
/// Pure resource eligibility filtering and nearest-first target selection for Mine Resources.
/// </summary>
public static class ResourceTargetSelector
{
    public static bool IsEligible(
        in ResourceCandidateSnapshot candidate,
        WorldBounds subBounds,
        float maxRangeDisplayUnits,
        bool hasUsableCutter,
        bool includePlants,
        ushort botId,
        EntityReservationManager reservations,
        IReadOnlySet<ushort>? skippedIds,
        double now)
    {
        if (candidate.IsInsideSubOrOutpost)
        {
            return false;
        }

        if (candidate.IsPlant && !includePlants)
        {
            return false;
        }

        if (candidate.RequiresPlasmaCutter && !hasUsableCutter)
        {
            return false;
        }

        if (skippedIds != null && skippedIds.Contains(candidate.ItemId))
        {
            return false;
        }

        if (reservations.IsReservedByOther(candidate.ItemId, botId, now))
        {
            return false;
        }

        return MineResourcesConfig.IsWithinRange(candidate.WorldX, candidate.WorldY, subBounds, maxRangeDisplayUnits);
    }

    public static ResourceCandidateSnapshot? SelectNearest(
        IReadOnlyList<ResourceCandidateSnapshot> candidates,
        float botX,
        float botY,
        WorldBounds subBounds,
        float maxRangeDisplayUnits,
        bool hasUsableCutter,
        bool includePlants,
        ushort botId,
        EntityReservationManager reservations,
        IReadOnlySet<ushort>? skippedIds,
        double now)
    {
        return SpatialTargetSelection.SelectNearest(
            candidates,
            botX,
            botY,
            candidate => IsEligible(
                in candidate,
                subBounds,
                maxRangeDisplayUnits,
                hasUsableCutter,
                includePlants,
                botId,
                reservations,
                skippedIds,
                now),
            candidate => candidate.ItemId,
            candidate => candidate.WorldX,
            candidate => candidate.WorldY);
    }

    public static bool IsStillValidActiveTarget(
        in ResourceCandidateSnapshot candidate,
        WorldBounds subBounds,
        float maxRangeDisplayUnits,
        float hysteresisDisplayUnits,
        bool hasUsableCutter,
        bool includePlants,
        ushort botId,
        EntityReservationManager reservations,
        double now)
    {
        return IsEligible(
            in candidate,
            subBounds,
            maxRangeDisplayUnits + Math.Max(0f, hysteresisDisplayUnits),
            hasUsableCutter,
            includePlants,
            botId,
            reservations,
            skippedIds: null,
            now);
    }
}