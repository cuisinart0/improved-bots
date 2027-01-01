namespace ImprovedBots.Core.Spatial;

/// <summary>
/// Shared nearest-candidate loop with distance-squared ranking and lower-id tie break.
/// </summary>
public static class SpatialTargetSelection
{
    public static T? SelectNearest<T>(
        IReadOnlyList<T> candidates,
        float botX,
        float botY,
        Func<T, bool> isEligible,
        Func<T, ushort> getId,
        Func<T, float> getX,
        Func<T, float> getY)
        where T : struct
    {
        T? best = null;
        float bestDistSq = float.MaxValue;

        for (int i = 0; i < candidates.Count; i++)
        {
            T candidate = candidates[i];
            if (!isEligible(candidate))
            {
                continue;
            }

            float dx = getX(candidate) - botX;
            float dy = getY(candidate) - botY;
            float distSq = dx * dx + dy * dy;
            ushort id = getId(candidate);

            if (best == null ||
                distSq < bestDistSq ||
                (Math.Abs(distSq - bestDistSq) <= 0.001f && id < getId(best.Value)))
            {
                best = candidate;
                bestDistSq = distSq;
            }
        }

        return best;
    }
}