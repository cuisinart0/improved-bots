using ImprovedBots.Core.Spatial;

namespace ImprovedBots.Core.LootCorpses;

public enum LootCorpsesPhase
{
    GrabbingScooter,
    SelectingCorpse,
    GoingToCorpse,
    LootingCorpse,
    ReturningToSub,
    MovingToDryHull,
    StowingDivingSuit,
    DroppingLoot,
    ReturningScooter,
    Completed,
    Aborted
}

/// <summary>
/// Pure configuration constants and AABB distance helpers for the Loot Corpses feature.
/// </summary>
public static class LootCorpsesConfig
{
    public const float DefaultRangeMeters = 100f;
    public const float MinRangeMeters = 10f;
    public const float MaxRangeMeters = 300f;
    public const float RangeStepMeters = 5f;
    public const float DisplayUnitsPerMeter = BoundsMath.DisplayUnitsPerMeter;
    public const float ActiveTargetHysteresisMeters = 15f;
    public const float MinHealthAbortPercent = 40f;
    public const float MinOxygenAbortRatio = 0.25f;
    public const bool DefaultUseDivingScooter = true;
    public const float PreferredScooterBatteryPercent = 20f;

    public static float ClampRangeMeters(float meters) =>
        BoundsMath.ClampRangeMeters(meters, MinRangeMeters, MaxRangeMeters, DefaultRangeMeters);

    public static float MetersToDisplayUnits(float meters) =>
        BoundsMath.MetersToDisplayUnits(meters, MinRangeMeters, MaxRangeMeters, DefaultRangeMeters);

    public static float DistanceSquaredToBounds(float x, float y, WorldBounds bounds) =>
        BoundsMath.DistanceSquaredToBounds(x, y, bounds);

    public static bool IsWithinRange(float x, float y, WorldBounds bounds, float rangeDisplayUnits) =>
        BoundsMath.IsWithinRange(x, y, bounds, rangeDisplayUnits);
}
