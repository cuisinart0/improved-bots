using System;

namespace ImprovedBots.Core.Spatial;

/// <summary>
/// Axis-aligned bounding box in Barotrauma world display coordinates (Y-up).
/// </summary>
public readonly record struct WorldBounds(float MinX, float MinY, float MaxX, float MaxY);

/// <summary>
/// Pure display-unit conversion and AABB distance math shared across exterior AI features.
/// </summary>
public static class BoundsMath
{
    public const float DisplayUnitsPerMeter = 100f;

    public static float ClampRangeMeters(float meters, float minMeters, float maxMeters, float defaultMeters)
    {
        if (float.IsNaN(meters) || float.IsInfinity(meters))
        {
            return defaultMeters;
        }

        return Math.Clamp(meters, minMeters, maxMeters);
    }

    public static float MetersToDisplayUnits(float meters, float minMeters, float maxMeters, float defaultMeters) =>
        ClampRangeMeters(meters, minMeters, maxMeters, defaultMeters) * DisplayUnitsPerMeter;

    public static float DistanceSquaredToBounds(float x, float y, WorldBounds bounds)
    {
        float clampedX = Math.Clamp(x, bounds.MinX, bounds.MaxX);
        float clampedY = Math.Clamp(y, bounds.MinY, bounds.MaxY);
        float dx = x - clampedX;
        float dy = y - clampedY;
        return dx * dx + dy * dy;
    }

    public static bool IsWithinRange(float x, float y, WorldBounds bounds, float rangeDisplayUnits)
    {
        if (rangeDisplayUnits <= 0f) { return false; }
        return DistanceSquaredToBounds(x, y, bounds) <= rangeDisplayUnits * rangeDisplayUnits;
    }
}
