namespace ImprovedBots.Core.AutoDeconstruct;

/// <summary>
/// Pure configuration constants and defaults for the Auto Deconstruct feature.
/// </summary>
public static class AutoDeconstructConfig
{
    public const bool DefaultDeconstructEmptyAmmoBoxes = false;
    public const bool DefaultDeconstructDeliveryCrates = false;

    public const float ScanIntervalSeconds = 2.0f;
}
