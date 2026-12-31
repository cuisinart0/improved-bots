using System;
using ImprovedBots.Core.LootCorpses;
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
    public const float DisplayUnitsPerMeter = LootCorpsesConfig.DisplayUnitsPerMeter;
    public const float ActiveTargetHysteresisMeters = 15f;
    public const bool DefaultUseDivingScooter = true;
    public const bool DefaultIncludePlants = true;

    public static float ClampRangeMeters(float meters)
    {
        if (float.IsNaN(meters) || float.IsInfinity(meters))
        {
            return DefaultRangeMeters;
        }

        return Math.Clamp(meters, MinRangeMeters, MaxRangeMeters);
    }

    public static float MetersToDisplayUnits(float meters) =>
        ClampRangeMeters(meters) * DisplayUnitsPerMeter;

    public static bool IsWithinRange(float x, float y, WorldBounds bounds, float rangeDisplayUnits) =>
        LootCorpsesConfig.IsWithinRange(x, y, bounds, rangeDisplayUnits);
}
