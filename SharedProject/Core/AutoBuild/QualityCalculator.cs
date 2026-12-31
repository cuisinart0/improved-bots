using System;
using System.Collections.Generic;

namespace ImprovedBots.Core.AutoBuild;

public readonly record struct QualitySkillRequirement(
    string SkillId,
    float RequiredLevel,
    float CharacterSkillLevel);

public readonly record struct QualityCalcInput(
    bool SupportsQuality,
    int MaxStackSize,
    int? FixedRecipeQuality,
    float StatQualityBonus,
    IReadOnlyList<QualitySkillRequirement> Skills);

public readonly record struct QualityDistribution(
    bool SupportsQuality,
    bool IsDeterministic,
    int MinQuality,
    int MaxQuality,
    float ProbQ0,
    float ProbQ1,
    float ProbQ2,
    float ProbQ3)
{
    public static readonly QualityDistribution None = new(
        SupportsQuality: false,
        IsDeterministic: true,
        MinQuality: 0,
        MaxQuality: 0,
        ProbQ0: 1f,
        ProbQ1: 0f,
        ProbQ2: 0f,
        ProbQ3: 0f);

    public float ExpectedQuality => ProbQ1 + 2f * ProbQ2 + 3f * ProbQ3;

    public float ProbabilityStrictlyAbove(int currentQuality) => currentQuality switch
    {
        < 0 => 100f,
        0 => Math.Clamp((ProbQ1 + ProbQ2 + ProbQ3) * 100f, 0f, 100f),
        1 => Math.Clamp((ProbQ2 + ProbQ3) * 100f, 0f, 100f),
        2 => Math.Clamp(ProbQ3 * 100f, 0f, 100f),
        _ => 0f
    };
}

public readonly record struct BuilderBotSnapshot(
    ushort BotId,
    string BotName,
    QualityDistribution Distribution,
    int ExpectedOutputAmount,
    float EstimatedFabricationTime,
    bool IsBusy,
    int CapabilitySignature,
    /// <summary>
    /// Minimum character skill level across the recipe's required skills
    /// (mirrors fabrication degree-of-success). Used to break ties so a
    /// high-electrical engineer beats a gunner when quality/speed look equal.
    /// </summary>
    float RecipeSkillScore = 0f);

public readonly record struct DeconstructorBotSnapshot(
    ushort BotId,
    string BotName,
    float OutputBonusScore,
    float SpeedMultiplier,
    bool IsBusy,
    float Distance);

/// <summary>
/// Pure port of Barotrauma's <c>Fabricator.GetFabricatedItemQuality</c> math and bot capability comparators.
/// </summary>
public static class QualityCalculator
{
    public const int PlusOneQualityBonusThreshold = 50;
    public const int PlusTwoQualityBonusThreshold = 75;
    public const int PlusOneTarget = 100;
    public const int PlusTwoTarget = 125;
    public const float PlusOneLerp = 0.2f;
    public const float PlusTwoLerp = 0.4f;
    public const int MaxQualityTier = 3;

    public static float CalculateBonusRollPercentage(float skillLevel, float target) =>
        Math.Clamp((skillLevel - target) / (100f - target) * 100f, 0f, 100f);

    public static QualityDistribution Calculate(QualityCalcInput input)
    {
        if (!input.SupportsQuality)
        {
            return QualityDistribution.None;
        }

        if (input.FixedRecipeQuality.HasValue)
        {
            int fixedQ = Math.Clamp(input.FixedRecipeQuality.Value, 0, MaxQualityTier);
            return Deterministic(supportsQuality: true, fixedQ);
        }

        int baseQuality = (int)input.StatQualityBonus;
        float? plusOne = null;
        float? plusTwo = null;

        if (input.Skills != null)
        {
            for (int i = 0; i < input.Skills.Count; i++)
            {
                var skill = input.Skills[i];
                float skillLevel = skill.CharacterSkillLevel;

                if (skillLevel >= PlusOneQualityBonusThreshold)
                {
                    float target1 = Lerp(skill.RequiredLevel, PlusOneTarget, PlusOneLerp);
                    float bonusChance1 = CalculateBonusRollPercentage(skillLevel, target1);
                    plusOne = plusOne.HasValue ? Math.Min(plusOne.Value, bonusChance1) : bonusChance1;

                    if (skillLevel >= PlusTwoQualityBonusThreshold)
                    {
                        float target2 = Lerp(skill.RequiredLevel, PlusTwoTarget, PlusTwoLerp);
                        float bonusChance2 = CalculateBonusRollPercentage(skillLevel, target2);
                        plusTwo = plusTwo.HasValue ? Math.Min(plusTwo.Value, bonusChance2) : bonusChance2;
                    }
                    else
                    {
                        break;
                    }
                }
                else
                {
                    break;
                }
            }
        }

        float plusOnePercent = plusOne ?? 0f;
        float plusTwoPercent = plusTwo ?? 0f;
        bool hasRandomQuality = input.MaxStackSize <= 1;

        if (!hasRandomQuality)
        {
            int stackQ = baseQuality;
            if (plusOnePercent > 0f)
            {
                stackQ++;
                if (plusTwoPercent > 0f)
                {
                    stackQ++;
                }
            }
            return Deterministic(supportsQuality: true, Math.Clamp(stackQ, 0, MaxQualityTier));
        }

        float p1 = Math.Clamp(plusOnePercent / 100f, 0f, 1f);
        float p2 = Math.Clamp(plusTwoPercent / 100f, 0f, 1f);

        float[] probs = new float[MaxQualityTier + 1];
        probs[Math.Clamp(baseQuality, 0, MaxQualityTier)] += 1f - p1;
        probs[Math.Clamp(baseQuality + 1, 0, MaxQualityTier)] += p1 * (1f - p2);
        probs[Math.Clamp(baseQuality + 2, 0, MaxQualityTier)] += p1 * p2;

        int minQ = MaxQualityTier;
        int maxQ = 0;
        for (int q = 0; q <= MaxQualityTier; q++)
        {
            if (probs[q] > 1e-5f)
            {
                if (q < minQ) { minQ = q; }
                if (q > maxQ) { maxQ = q; }
            }
        }
        if (minQ > maxQ)
        {
            minQ = 0;
            maxQ = 0;
        }

        return new QualityDistribution(
            SupportsQuality: true,
            IsDeterministic: minQ == maxQ,
            MinQuality: minQ,
            MaxQuality: maxQ,
            ProbQ0: probs[0],
            ProbQ1: probs[1],
            ProbQ2: probs[2],
            ProbQ3: probs[3]);
    }

    public static int CompareBuilderBots(BuilderBotSnapshot a, BuilderBotSnapshot b)
    {
        float expDiff = b.Distribution.ExpectedQuality - a.Distribution.ExpectedQuality;
        if (Math.Abs(expDiff) > 1e-4f)
        {
            return expDiff > 0f ? 1 : -1;
        }

        int maxDiff = b.Distribution.MaxQuality.CompareTo(a.Distribution.MaxQuality);
        if (maxDiff != 0) { return maxDiff; }

        // Prefer higher recipe skill before amount/speed so "wrong job" bots
        // (e.g. a gunner) do not win on BotId or noisy time ties.
        float skillDiff = b.RecipeSkillScore - a.RecipeSkillScore;
        if (Math.Abs(skillDiff) > 1e-4f)
        {
            return skillDiff > 0f ? 1 : -1;
        }

        int amountDiff = b.ExpectedOutputAmount.CompareTo(a.ExpectedOutputAmount);
        if (amountDiff != 0) { return amountDiff; }

        int timeDiff = a.EstimatedFabricationTime.CompareTo(b.EstimatedFabricationTime);
        if (timeDiff != 0) { return timeDiff; }

        return a.BotId.CompareTo(b.BotId);
    }

    public static int CompareDeconstructorBots(DeconstructorBotSnapshot a, DeconstructorBotSnapshot b)
    {
        float bonusDiff = b.OutputBonusScore.CompareTo(a.OutputBonusScore);
        if (Math.Abs(bonusDiff) > 1e-4f)
        {
            return bonusDiff > 0f ? 1 : -1;
        }

        float speedDiff = b.SpeedMultiplier.CompareTo(a.SpeedMultiplier);
        if (Math.Abs(speedDiff) > 1e-4f)
        {
            return speedDiff > 0f ? 1 : -1;
        }

        int busyDiff = a.IsBusy.CompareTo(b.IsBusy);
        if (busyDiff != 0) { return busyDiff; }

        int distDiff = a.Distance.CompareTo(b.Distance);
        if (distDiff != 0) { return distDiff; }

        return a.BotId.CompareTo(b.BotId);
    }

    private static QualityDistribution Deterministic(bool supportsQuality, int quality)
    {
        int q = Math.Clamp(quality, 0, MaxQualityTier);
        return new QualityDistribution(
            SupportsQuality: supportsQuality,
            IsDeterministic: true,
            MinQuality: q,
            MaxQuality: q,
            ProbQ0: q == 0 ? 1f : 0f,
            ProbQ1: q == 1 ? 1f : 0f,
            ProbQ2: q == 2 ? 1f : 0f,
            ProbQ3: q == 3 ? 1f : 0f);
    }

    private static float Lerp(float a, float b, float t) => a + (b - a) * t;
}
