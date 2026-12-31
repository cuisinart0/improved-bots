namespace ImprovedBots.Core.RepairSafety;

/// <summary>
/// Configuration bounds and defaults for bot repair self-preservation.
/// Pure core (no Barotrauma/Harmony/XNA references).
/// </summary>
public static class RepairSafetyConfig
{
    public const bool DefaultEnabled = true;

    /// <summary>
    /// Minimum post-failure vitality buffer expressed as a percentage of MaxVitality (0–50%).
    /// 0% means "refuse only if one failure would knock the bot unconscious (Vitality &lt;= 0)".
    /// Default 15% keeps a small safety margin above unconsciousness (protects against stun + bleeding/infection).
    /// </summary>
    public const float DefaultMinPostFailureHealthPercent = 15f;
    public const float MinPostFailureHealthPercentSlider = 0f;
    public const float MaxPostFailureHealthPercentSlider = 50f;
    public const float PostFailureHealthPercentStep = 5f;

    /// <summary>
    /// Barotrauma's Repairable.CheckCharacterSuccess rolls Rand.Range(0f, 0.5f) &lt; RepairDegreeOfSuccess.
    /// Any degree of success &gt;= 0.5f therefore has a 0% chance of failure.
    /// </summary>
    public const float GuaranteedSuccessDegree = 0.5f;

    /// <summary>
    /// Per-(bot, item) cooldown in seconds between repeated "too dangerous to repair" warnings.
    /// </summary>
    public const double WarningCooldownSeconds = 35.0;

    public static float ClampMinPostFailureHealthPercent(float percent)
    {
        if (float.IsNaN(percent) || float.IsInfinity(percent))
        {
            return DefaultMinPostFailureHealthPercent;
        }

        if (percent < MinPostFailureHealthPercentSlider)
        {
            return MinPostFailureHealthPercentSlider;
        }

        if (percent > MaxPostFailureHealthPercentSlider)
        {
            return MaxPostFailureHealthPercentSlider;
        }

        return percent;
    }
}