using FluentAssertions;
using ImprovedBots.Core.Sonar;
using Xunit;

namespace ImprovedBots.Tests.Sonar;

public sealed class OreMineralFormatterTests
{
    [Fact]
    public void FormatOreLabel_SingleMineralAmountOne_OmitsMultiplier()
    {
        var outputs = new[]
        {
            new OreMineralOutput("iron", "Iron", 1)
        };

        OreMineralFormatter.FormatOreLabel("Hematite", outputs)
            .Should().Be("Hematite\n(Iron)");
    }

    [Fact]
    public void FormatOreLabel_RepeatedEntries_AggregatesAndPreservesFirstSeenOrder()
    {
        var outputs = new[]
        {
            new OreMineralOutput("titanium", "Titanium", 1),
            new OreMineralOutput("titanium", "Titanium", 1),
            new OreMineralOutput("titanium", "Titanium", 1),
            new OreMineralOutput("iron", "Iron", 1)
        };

        OreMineralFormatter.FormatOreLabel("Titanite", outputs)
            .Should().Be("Titanite\n(Titanium x3, Iron)");
    }

    [Fact]
    public void FormatOreLabel_ExplicitAmountGreaterThanOne_IncludesMultiplier()
    {
        var outputs = new[]
        {
            new OreMineralOutput("silicon", "Silicon", 2)
        };

        OreMineralFormatter.FormatOreLabel("Quartz", outputs)
            .Should().Be("Quartz\n(Silicon x2)");
    }

    [Fact]
    public void FormatOreLabel_MultipleDistinctMinerals_PreservesFirstSeenOrder()
    {
        var outputs = new[]
        {
            new OreMineralOutput("lithium", "Lithium", 1),
            new OreMineralOutput("aluminium", "Aluminium", 1),
            new OreMineralOutput("sodium", "Sodium", 1)
        };

        OreMineralFormatter.FormatOreLabel("Amblygonite", outputs)
            .Should().Be("Amblygonite\n(Lithium, Aluminium, Sodium)");
    }

    [Fact]
    public void FormatOreLabel_CaseInsensitiveKeys_MergesRepeatedAndExplicitAmounts()
    {
        var outputs = new[]
        {
            new OreMineralOutput("Silicon", "Silicon", 1),
            new OreMineralOutput("silicon", "SILICON", 2)
        };

        OreMineralFormatter.FormatOreLabel("Quartz", outputs)
            .Should().Be("Quartz\n(Silicon x3)");
    }

    [Fact]
    public void FormatOreLabel_EmptyNullOrNonPositiveOutputs_LeavesOreNameUnchanged()
    {
        OreMineralFormatter.FormatOreLabel("Unknown Ore", null).Should().Be("Unknown Ore");
        OreMineralFormatter.FormatOreLabel("Unknown Ore", []).Should().Be("Unknown Ore");
        OreMineralFormatter.FormatOreLabel("Unknown Ore",
            [
                new OreMineralOutput("iron", "Iron", 0),
                new OreMineralOutput("copper", "Copper", -2),
                new OreMineralOutput(" ", "Zinc", 1),
                new OreMineralOutput("tin", "", 1)
            ]).Should().Be("Unknown Ore");
    }
}
