using System;

namespace ImprovedBots.Core.AutoBuild;

/// <summary>
/// Defaults and clamps for Auto-build runtime Mod Settings (not campaign-saved config).
/// </summary>
public static class AutoBuildRuntimeDefaults
{
    public const float DefaultBestBotIneligibilityGraceSeconds = 60f;
    public const float MinBestBotIneligibilityGraceSeconds = 0f;
    public const float MaxBestBotIneligibilityGraceSeconds = 300f;
    public const float BestBotIneligibilityGraceStepSeconds = 5f;

    public static float ClampGraceSeconds(float seconds) =>
        Math.Clamp(seconds, MinBestBotIneligibilityGraceSeconds, MaxBestBotIneligibilityGraceSeconds);
}
