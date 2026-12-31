namespace ImprovedBots.Core.AutoRefillReactor;

/// <summary>
/// Pure configuration constants and defaults for the Auto-Refill Reactor feature.
/// </summary>
public static class AutoRefillReactorConfig
{
    public const bool DefaultEnabled = false;
    public const float ScanIntervalSeconds = 2.0f;
    public const double ReservationTtlSeconds = 45.0;
    public const float LowFuelThresholdPercent = 10f;
    public const float MinReplacementRodConditionPercent = 10f;
}
