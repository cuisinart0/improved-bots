namespace ImprovedBots.Core.RepairSafety;

/// <summary>
/// Pure-core math for deciding whether a repair attempt could incapacitate or kill a bot on failure.
/// Automatically adapts to any campaign difficulty (RepairFailMultiplier), modded item, and armor resistance
/// because callers supply the live estimated failure vitality loss computed from the item's OnFailure effects.
/// </summary>
public static class RepairRiskEvaluator
{
    /// <summary>
    /// Computes the effective affliction strength applied to a limb after limb/wearable DamageModifiers
    /// and character/talent resistances.
    /// </summary>
    public static float ComputeEffectiveStrength(
        float baseStrength,
        float limbDamageMultiplier,
        float characterResistance)
    {
        if (baseStrength <= 0f || float.IsNaN(baseStrength) || float.IsInfinity(baseStrength))
        {
            return 0f;
        }

        float dmgMult = float.IsNaN(limbDamageMultiplier) || limbDamageMultiplier < 0f ? 0f : limbDamageMultiplier;
        float res = float.IsNaN(characterResistance) ? 0f : Math.Clamp(characterResistance, 0f, 1f);
        return baseStrength * dmgMult * (1f - res);
    }

    /// <summary>
    /// Evaluates whether a repair should be blocked for self-preservation.
    /// Returns true if the repair has a non-zero chance to fail and a single failure would drop
    /// the bot's vitality at or below the configured post-failure safety floor (default: 15% of MaxVitality).
    /// </summary>
    public static bool ShouldBlockRiskyRepair(
        float currentVitality,
        float maxVitality,
        float repairDegreeOfSuccess,
        float estimatedFailVitalityLoss,
        float minPostFailureHealthPercent,
        out float projectedVitality,
        out float safetyFloor)
    {
        float safeMaxVitality = maxVitality > 0f && !float.IsNaN(maxVitality) ? maxVitality : 100f;
        float clampedPercent = RepairSafetyConfig.ClampMinPostFailureHealthPercent(minPostFailureHealthPercent);
        safetyFloor = safeMaxVitality * (clampedPercent / 100f);
        projectedVitality = currentVitality;

        // If skill meets or exceeds the requirement (DegreeOfSuccess >= 0.5), Barotrauma's roll
        // Rand.Range(0f, 0.5f) < degreeOfSuccess is guaranteed to succeed (0% fail chance).
        if (repairDegreeOfSuccess >= RepairSafetyConfig.GuaranteedSuccessDegree)
        {
            return false;
        }

        // If failure deals no vitality damage (e.g., unpowered device or stun-only), allow it.
        if (estimatedFailVitalityLoss <= 0f || float.IsNaN(estimatedFailVitalityLoss) || float.IsInfinity(estimatedFailVitalityLoss))
        {
            return false;
        }

        projectedVitality = currentVitality - estimatedFailVitalityLoss;
        return projectedVitality <= safetyFloor;
    }
}
