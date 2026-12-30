using System.Collections.Generic;
using ImprovedBots.Core.AutoBuild;
using FluentAssertions;
using Xunit;

namespace ImprovedBots.Tests.AutoBuildTests;

public sealed class AutoBuildXmlTests
{
    [Fact]
    public void ConfigRoundTrip_PreservesSettingsOrderAndClampsInvalidValues()
    {
        var config = new AutoBuildConfig
        {
            Enabled = false,
            QualityThresholdPercent = 140 // clamped to 100
        };

        config.Entries.Add(new AutoBuildEntry(
            "  WeldingTool ",
            minCount: 2,
            maxCount: 1,
            includeEquipped: true,
            replaceLowerQuality: true,
            preferredBotCharacterId: 4242,
            suspended: true));
        config.Entries.Add(new AutoBuildEntry("weldingtool", minCount: 99, maxCount: 99)); // duplicate ignored
        config.Entries.Add(new AutoBuildEntry("idcard", minCount: 1)); // forbidden rejected
        config.Entries.Add(new AutoBuildEntry("smgmagazine", minCount: 4, maxCount: null, includeEquipped: false, replaceLowerQuality: false));

        var xml = AutoBuildXmlSerializer.ConfigToXml(config);
        var restored = AutoBuildXmlSerializer.ConfigFromXml(xml);

        restored.Enabled.Should().BeFalse();
        restored.QualityThresholdPercent.Should().Be(100);
        restored.Entries.Should().HaveCount(2);

        restored.Entries[0].PrefabId.Should().Be("weldingtool");
        restored.Entries[0].MinCount.Should().Be(2);
        restored.Entries[0].MaxCount.Should().Be(2); // Max >= Min enforced
        restored.Entries[0].IncludeEquipped.Should().BeTrue();
        restored.Entries[0].ReplaceLowerQuality.Should().BeTrue();
        restored.Entries[0].PreferredBotCharacterId.Should().Be(4242);
        restored.Entries[0].Suspended.Should().BeTrue();

        restored.Entries[1].PrefabId.Should().Be("smgmagazine");
        restored.Entries[1].MinCount.Should().Be(4);
        restored.Entries[1].MaxCount.Should().BeNull();
        restored.Entries[1].PreferredBotCharacterId.Should().BeNull();
        restored.Entries[1].Suspended.Should().BeFalse();
    }

    [Fact]
    public void PresetsRoundTrip_PreservesMultipleNamedPresets()
    {
        var p1 = new AutoBuildPreset("ammo", "Ammo Stock", 60);
        p1.Entries.Add(new AutoBuildEntry("revolverround", 12, 24, includeEquipped: true, replaceLowerQuality: false));

        var p2 = new AutoBuildPreset("tools", "Masterwork Tools", 50);
        p2.Entries.Add(new AutoBuildEntry("wrench", 2, 3, includeEquipped: false, replaceLowerQuality: true, suspended: true));

        var xml = AutoBuildXmlSerializer.PresetsToXml(new List<AutoBuildPreset> { p1, p2 });
        var restored = AutoBuildXmlSerializer.PresetsFromXml(xml);

        restored.Should().HaveCount(2);
        restored[0].Id.Should().Be("ammo");
        restored[0].Name.Should().Be("Ammo Stock");
        restored[0].QualityThresholdPercent.Should().Be(60);
        restored[0].Entries.Should().ContainSingle().Which.MaxCount.Should().Be(24);
        restored[0].Entries[0].Suspended.Should().BeFalse();

        restored[1].Id.Should().Be("tools");
        restored[1].Entries[0].ReplaceLowerQuality.Should().BeTrue();
        restored[1].Entries[0].Suspended.Should().BeTrue();
    }

    private static readonly string[] RawExcludedIds = { "  CoilgunAmmoBoxPiercing ", "coilgunammoboxpiercing", "", "coilgunammoboxexplosive" };
    private static readonly string[] ExpectedExcludedIds = { "coilgunammoboxpiercing", "coilgunammoboxexplosive" };

    [Fact]
    public void ExcludedIngredients_RoundTripInConfigAndPresets_NormalizesAndDeduplicates()
    {
        var entry = new AutoBuildEntry(
            "coilgunammobox",
            minCount: 2,
            excludedIngredientIds: RawExcludedIds);

        var config = new AutoBuildConfig();
        config.Entries.Add(entry);

        var configXml = AutoBuildXmlSerializer.ConfigToXml(config);
        var restoredConfig = AutoBuildXmlSerializer.ConfigFromXml(configXml);

        restoredConfig.Entries.Should().ContainSingle();
        restoredConfig.Entries[0].ExcludedIngredientIds.Should().BeEquivalentTo(ExpectedExcludedIds);

        var preset = AutoBuildPreset.FromConfig("ammo", "Ammo", config);
        var presetsXml = AutoBuildXmlSerializer.PresetsToXml(new[] { preset });
        var restoredPresets = AutoBuildXmlSerializer.PresetsFromXml(presetsXml);

        restoredPresets.Should().ContainSingle();
        restoredPresets[0].Entries[0].ExcludedIngredientIds.Should().BeEquivalentTo(ExpectedExcludedIds);

        // Backwards compatibility: entries without <Exclude> load with empty exclusions.
        var legacy = new AutoBuildConfig();
        legacy.Entries.Add(new AutoBuildEntry("wrench", minCount: 1));
        var legacyXml = AutoBuildXmlSerializer.ConfigToXml(legacy);
        legacyXml.Element("Entry")!.Elements("Exclude").Should().BeEmpty();
        var restoredLegacy = AutoBuildXmlSerializer.ConfigFromXml(legacyXml);
        restoredLegacy.Entries[0].ExcludedIngredientIds.Should().BeEmpty();
    }
}
