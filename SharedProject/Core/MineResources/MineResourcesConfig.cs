using ImprovedBots.Core.Spatial;

namespace ImprovedBots.Core.MineResources;

/// <summary>
/// Execution phases of the Mine Resources objective state machine.
/// </summary>
public enum MineResourcesPhase
{
    GrabbingCutter,
    GrabbingScooter,
    SelectingResource,
    GoingToResource,
    HarvestingResource,
    ReturningToSub,
    MovingToDryHull,
    StowingDivingSuit,
    DroppingLoot,
    ReturningScooter,
    ReturningCutter,
    Completed,
    Aborted
}

/// <summary>
/// Pure configuration constants and range math for the Mine Resources feature.
/// </summary>
public static class MineResourcesConfig
{
    public const float DefaultRangeMeters = 100f;
    public const float MinRangeMeters = 10f;
    public const float MaxRangeMeters = 300f;
    public const float RangeStepMeters = 5f;
    public const float DisplayUnitsPerMeter = BoundsMath.DisplayUnitsPerMeter;
    public const float ActiveTargetHysteresisMeters = 15f;
    public const bool DefaultUseDivingScooter = true;
    public const bool DefaultIncludePlants = true;

    public static float ClampRangeMeters(float meters) =>
        BoundsMath.ClampRangeMeters(meters, MinRangeMeters, MaxRangeMeters, DefaultRangeMeters);

    public static float MetersToDisplayUnits(float meters) =>
        BoundsMath.MetersToDisplayUnits(meters, MinRangeMeters, MaxRangeMeters, DefaultRangeMeters);

    public static float DistanceSquaredToBounds(float x, float y, WorldBounds bounds) =>
        BoundsMath.DistanceSquaredToBounds(x, y, bounds);

    public static bool IsWithinRange(float x, float y, WorldBounds bounds, float rangeDisplayUnits) =>
        BoundsMath.IsWithinRange(x, y, bounds, rangeDisplayUnits);
}