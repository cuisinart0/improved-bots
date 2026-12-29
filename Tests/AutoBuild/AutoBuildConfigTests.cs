using FluentAssertions;
using ImprovedBots.Core.AutoBuild;
using Xunit;

namespace ImprovedBots.Tests.AutoBuildTests;

public sealed class AutoBuildConfigTests
{
    [Fact]
    public void MoveEntry_OutOfBoundsAndSameIndex_ReturnsFalseAndLeavesOrderUnchanged()
    {
        var config = new AutoBuildConfig();
        config.Entries.Add(new AutoBuildEntry("steel", minCount: 1));
        config.Entries.Add(new AutoBuildEntry("copper", minCount: 2));

        config.MoveEntry(-1, 0).Should().BeFalse();
        config.MoveEntry(0, -1).Should().BeFalse();
        config.MoveEntry(2, 0).Should().BeFalse();
        config.MoveEntry(0, 2).Should().BeFalse();
        config.MoveEntry(1, 1).Should().BeFalse();

        config.Entries.ConvertAll(e => e.PrefabId).Should().Equal(["steel", "copper"]);
    }

    [Fact]
    public void MoveEntry_ValidReorder_MovesItemAndReturnsTrue()
    {
        var config = new AutoBuildConfig();
        config.Entries.Add(new AutoBuildEntry("steel", minCount: 1));
        config.Entries.Add(new AutoBuildEntry("copper", minCount: 2));
        config.Entries.Add(new AutoBuildEntry("lead", minCount: 3));

        config.MoveEntry(0, 2).Should().BeTrue();
        config.Entries.ConvertAll(e => e.PrefabId).Should().Equal(["copper", "lead", "steel"]);

        config.MoveEntry(2, 0).Should().BeTrue();
        config.Entries.ConvertAll(e => e.PrefabId).Should().Equal(["steel", "copper", "lead"]);
    }

    [Fact]
    public void EntryNormalize_NotCraftable_ResetsRecipeHashMinCountAndReplaceLowerQuality()
    {
        var entry = new AutoBuildEntry
        {
            PrefabId = "  Wrench ",
            MinCount = 3,
            MaxCount = 2,
            RecipeHash = 999u,
            ReplaceLowerQuality = true
        };

        entry.Normalize(isCraftable: false, supportsQualityReplace: true);

        entry.PrefabId.Should().Be("wrench");
        entry.RecipeHash.Should().Be(0u);
        entry.MinCount.Should().Be(0);
        entry.ReplaceLowerQuality.Should().BeFalse();
        entry.MaxCount.Should().Be(2);
    }

    [Fact]
    public void EntryNormalize_CraftableNegativeMinCount_ClampsToZeroAndMaxCount()
    {
        var entry = new AutoBuildEntry("steel", minCount: -5, maxCount: -2);

        entry.Normalize(isCraftable: true, supportsQualityReplace: true);

        entry.MinCount.Should().Be(0);
        entry.MaxCount.Should().Be(0);
    }

    [Fact]
    public void EntryNormalize_SupportsQualityReplaceFalse_DisablesReplaceLowerQuality()
    {
        var entry = new AutoBuildEntry("bandage", minCount: 2, maxCount: 1)
        {
            ReplaceLowerQuality = true
        };

        entry.Normalize(isCraftable: true, supportsQualityReplace: false);

        entry.ReplaceLowerQuality.Should().BeFalse();
        entry.MaxCount.Should().Be(2);
    }

    [Fact]
    public void Preset_ToConfigAndFromConfig_RoundTripsAllFields()
    {
        var source = new AutoBuildConfig
        {
            Enabled = true,
            QualityThresholdPercent = 75
        };
        source.Entries.Add(new AutoBuildEntry("weldingtool", minCount: 2, maxCount: 5, recipeHash: 12345u, preferredBotCharacterId: 77)
        {
            IncludeEquipped = true,
            ReplaceLowerQuality = true,
            Suspended = true
        });
        source.Entries.Add(new AutoBuildEntry("fuelrod", minCount: 0, maxCount: 3));

        var preset = AutoBuildPreset.FromConfig("preset_1", "  My Preset  ", source);
        preset.Id.Should().Be("preset_1");
        preset.Name.Should().Be("My Preset");
        preset.QualityThresholdPercent.Should().Be(75);

        var roundTripped = preset.ToConfig(enabled: false);
        roundTripped.Enabled.Should().BeFalse();
        roundTripped.QualityThresholdPercent.Should().Be(75);
        roundTripped.Entries.Should().HaveCount(2);

        var first = roundTripped.Entries[0];
        first.PrefabId.Should().Be("weldingtool");
        first.MinCount.Should().Be(2);
        first.MaxCount.Should().Be(5);
        first.RecipeHash.Should().Be(12345u);
        first.PreferredBotCharacterId.Should().Be(77);
        first.IncludeEquipped.Should().BeTrue();
        first.ReplaceLowerQuality.Should().BeTrue();
        first.Suspended.Should().BeTrue();

        var second = roundTripped.Entries[1];
        second.PrefabId.Should().Be("fuelrod");
        second.MinCount.Should().Be(0);
        second.MaxCount.Should().Be(3);
    }
}
