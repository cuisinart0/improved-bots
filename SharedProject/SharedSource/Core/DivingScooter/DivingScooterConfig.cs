using System;

namespace ImprovedBots.Core.DivingScooter;

/// <summary>
/// Pure configuration constants and AABB clearance math for the independent Underwater Scooter safety feature.
/// </summary>
public static class DivingScooterConfig
{
    public const bool DefaultRestrictNearSub = true;
    public const float DefaultMinSubClearanceMeters = 10f;
    public const float MinSubClearanceSliderMeters = 1f;
    public const float MaxSubClearanceSliderMeters = 100f;
    public const float SubClearanceStepMeters = 1f;
    public const float MinSubClearanceMeters = DefaultMinSubClearanceMeters;
    public const float DisplayUnitsPerMeter = 100f;
    public const float MinSubClearanceDisplayUnits = DefaultMinSubClearanceMeters * DisplayUnitsPerMeter;

    public static float ClampClearanceMeters(float meters)
    {
        if (float.IsNaN(meters) || float.IsInfinity(meters))
        {
            return DefaultMinSubClearanceMeters;
        }

        return Math.Clamp(meters, MinSubClearanceSliderMeters, MaxSubClearanceSliderMeters);
    }

    public static float MetersToDisplayUnits(float meters) =>
        ClampClearanceMeters(meters) * DisplayUnitsPerMeter;

    public static float DistanceSquaredToBounds(
        float x,
        float y,
        float minX,
        float minY,
        float maxX,
        float maxY)
    {
        float clampedX = Math.Clamp(x, minX, maxX);
        float clampedY = Math.Clamp(y, minY, maxY);
        float dx = x - clampedX;
        float dy = y - clampedY;
        return dx * dx + dy * dy;
    }

    public static bool IsWithinSubClearance(
        float x,
        float y,
        float minX,
        float minY,
        float maxX,
        float maxY,
        float clearanceDisplayUnits = MinSubClearanceDisplayUnits)
    {
        if (clearanceDisplayUnits <= 0f) { return false; }
        return DistanceSquaredToBounds(x, y, minX, minY, maxX, maxY) <= clearanceDisplayUnits * clearanceDisplayUnits;
    }
}
