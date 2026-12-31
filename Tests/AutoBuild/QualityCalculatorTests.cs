using ImprovedBots.Core.AutoBuild;

namespace ImprovedBots.Tests.AutoBuildTests;

public sealed class QualityCalculatorTests
{
    [Fact]
    public void NonQualityItem_AlwaysProducesQ0()
    {
        var dist = QualityCalculator.Calculate(new QualityCalcInput(
            SupportsQuality: false,
            MaxStackSize: 1,
            FixedRecipeQuality: null,
            StatQualityBonus: 2f,
            Skills: [new QualitySkillRequirement("mechanical", 20f, 100f)]));

        dist.SupportsQuality.Should().BeFalse();
        dist.MinQuality.Should().Be(0);
        dist.MaxQuality.Should().Be(0);
        dist.ProbQ0.Should().Be(1f);
        dist.ProbabilityStrictlyAbove(0).Should().Be(0f);
    }

    [Fact]
    public void SkillBelow50_ProducesPureBaseQuality()
    {
        var dist = QualityCalculator.Calculate(new QualityCalcInput(
            SupportsQuality: true,
            MaxStackSize: 1,
            FixedRecipeQuality: null,
            StatQualityBonus: 0f,
            Skills: [new QualitySkillRequirement("mechanical", 20f, 49f)]));

        dist.IsDeterministic.Should().BeTrue();
        dist.MinQuality.Should().Be(0);
        dist.MaxQuality.Should().Be(0);
        dist.ProbQ0.Should().Be(1f);
        dist.ProbabilityStrictlyAbove(0).Should().Be(0f);
    }

    [Fact]
    public void SkillBetween50And74_RollsPlusOneOnly()
    {
        // req=20 -> target1 = Lerp(20, 100, 0.2) = 36.
        // skill=68 -> (68 - 36) / (100 - 36) * 100 = 32 / 64 * 100 = 50%.
        var dist = QualityCalculator.Calculate(new QualityCalcInput(
            SupportsQuality: true,
            MaxStackSize: 1,
            FixedRecipeQuality: null,
            StatQualityBonus: 0f,
            Skills: [new QualitySkillRequirement("mechanical", 20f, 68f)]));

        dist.MinQuality.Should().Be(0);
        dist.MaxQuality.Should().Be(1);
        dist.ProbQ0.Should().BeApproximately(0.50f, 1e-4f);
        dist.ProbQ1.Should().BeApproximately(0.50f, 1e-4f);
        dist.ProbQ2.Should().Be(0f);
        dist.ProbabilityStrictlyAbove(0).Should().BeApproximately(50f, 0.01f);
    }

    [Fact]
    public void SkillAtOrAbove75_RollsPlusOneAndPlusTwo()
    {
        // req=20 -> target1 = 36; skill=100 -> p1 = 100% (1.0)
        // target2 = Lerp(20, 125, 0.4) = 62; skill=100 -> (100 - 62)/(100 - 62)*100 = 100%
        var maxDist = QualityCalculator.Calculate(new QualityCalcInput(
            SupportsQuality: true,
            MaxStackSize: 1,
            FixedRecipeQuality: null,
            StatQualityBonus: 0f,
            Skills: [new QualitySkillRequirement("mechanical", 20f, 100f)]));

        maxDist.IsDeterministic.Should().BeTrue();
        maxDist.MinQuality.Should().Be(2);
        maxDist.MaxQuality.Should().Be(2);
        maxDist.ProbQ2.Should().BeApproximately(1f, 1e-4f);

        // With +1 stat bonus (e.g. talent), reaches Q3 deterministically
        var masterworkDist = QualityCalculator.Calculate(new QualityCalcInput(
            SupportsQuality: true,
            MaxStackSize: 1,
            FixedRecipeQuality: null,
            StatQualityBonus: 1f,
            Skills: [new QualitySkillRequirement("mechanical", 20f, 100f)]));

        masterworkDist.MinQuality.Should().Be(3);
        masterworkDist.MaxQuality.Should().Be(3);
        masterworkDist.ProbQ3.Should().BeApproximately(1f, 1e-4f);
    }

    [Fact]
    public void MultiSkillRecipe_TakesMinimumAcrossSkillsAndBreaksWhenBelow75()
    {
        // Skill 1: 68 (< 75) -> p1=50%, then breaks before Skill 2!
        var breakEarly = QualityCalculator.Calculate(new QualityCalcInput(
            SupportsQuality: true,
            MaxStackSize: 1,
            FixedRecipeQuality: null,
            StatQualityBonus: 0f,
            Skills:
            [
                new QualitySkillRequirement("mechanical", 20f, 68f),
                new QualitySkillRequirement("electrical", 20f, 50f)
            ]));
        breakEarly.ProbQ1.Should().BeApproximately(0.50f, 1e-4f);

        // Skill 1: 100 (>= 75), Skill 2: 68 (< 75) -> min(p1) = 50%, p2 = 0%
        var minWins = QualityCalculator.Calculate(new QualityCalcInput(
            SupportsQuality: true,
            MaxStackSize: 1,
            FixedRecipeQuality: null,
            StatQualityBonus: 0f,
            Skills:
            [
                new QualitySkillRequirement("mechanical", 20f, 100f),
                new QualitySkillRequirement("electrical", 20f, 68f)
            ]));
        minWins.ProbQ0.Should().BeApproximately(0.50f, 1e-4f);
        minWins.ProbQ2.Should().BeApproximately(0.50f, 1e-4f);
    }

    [Fact]
    public void StackableItem_ProducesDeterministicQualityWithoutRandomRoll()
    {
        var dist = QualityCalculator.Calculate(new QualityCalcInput(
            SupportsQuality: true,
            MaxStackSize: 8,
            FixedRecipeQuality: null,
            StatQualityBonus: 0f,
            Skills: [new QualitySkillRequirement("medical", 20f, 80f)]));

        dist.IsDeterministic.Should().BeTrue();
        dist.MinQuality.Should().Be(2);
        dist.MaxQuality.Should().Be(2);
        dist.ProbQ2.Should().Be(1f);
    }

    [Fact]
    public void CompareBuilderBots_PrefersHigherExpectedQualityThenAmountThenSpeed()
    {
        var highQuality = new BuilderBotSnapshot(1, "Arthur",
            QualityCalculator.Calculate(new QualityCalcInput(SupportsQuality: true, 1, FixedRecipeQuality: null, 0f, [new QualitySkillRequirement("mechanical", 20f, 90f)])),
            1, 10f, IsBusy: true, 1, RecipeSkillScore: 90f);

        var lowQualityFree = new BuilderBotSnapshot(2, "Bea",
            QualityCalculator.Calculate(new QualityCalcInput(SupportsQuality: true, 1, FixedRecipeQuality: null, 0f, [new QualitySkillRequirement("mechanical", 20f, 40f)])),
            2, 5f, IsBusy: false, 2, RecipeSkillScore: 40f);

        QualityCalculator.CompareBuilderBots(highQuality, lowQualityFree).Should().BeLessThan(0);
    }

    [Fact]
    public void CompareBuilderBots_PrefersHigherRecipeSkill_WhenQualityTied()
    {
        // Stackable-style equal Q0 distributions: skill must decide before BotId / noisy times.
        var q0 = QualityCalculator.Calculate(new QualityCalcInput(
SupportsQuality: true, MaxStackSize: 8, FixedRecipeQuality: null, 0f, [new QualitySkillRequirement("electrical", 25f, 40f)]));

        var engineer = new BuilderBotSnapshot(10, "Engineer", q0, 1, 15f, IsBusy: false, 1, RecipeSkillScore: 80f);
        var gunner = new BuilderBotSnapshot(1, "Gunner", q0, 1, 5f, IsBusy: false, 2, RecipeSkillScore: 20f);

        QualityCalculator.CompareBuilderBots(engineer, gunner).Should().BeLessThan(0,
            "higher electrical skill must beat a faster low-skill gunner when quality ties");
    }
}