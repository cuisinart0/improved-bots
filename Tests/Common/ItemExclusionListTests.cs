using ImprovedBots.Core.Common;
using FluentAssertions;
using Xunit;

namespace ImprovedBots.Tests.Common;

public sealed class ItemExclusionListTests
{
    private static readonly string[] RawIds = { "  MetalCrate ", "metalcrate", "", "ExplosiveCrate" };
    private static readonly string[] ExpectedIds = { "explosivecrate", "metalcrate" };

    [Fact]
    public void IsDefaultExcluded_MatchesSarissaCaseInsensitively()
    {
        ItemExclusionList.IsDefaultExcluded("sarissacrate", "Some Crate").Should().BeTrue();
        ItemExclusionList.IsDefaultExcluded("custom_box", "Sarissa Anti-Bio Modulator").Should().BeTrue();
        ItemExclusionList.IsDefaultExcluded("metalcrate", "Metal Crate").Should().BeFalse();
        ItemExclusionList.IsDefaultExcluded(null, null).Should().BeFalse();
    }

    [Fact]
    public void SerializeAndParse_RoundTripsSortedDeduplicatedIds()
    {
        string serialized = ItemExclusionList.Serialize(RawIds);
        serialized.Should().Be("explosivecrate,metalcrate");

        var parsed = ItemExclusionList.ParseSerialized(serialized, out bool isDefault);
        isDefault.Should().BeFalse();
        parsed.Should().BeEquivalentTo(ExpectedIds);
    }

    [Fact]
    public void ParseSerialized_DistinguishesDefaultSentinelFromEmptyExplicit()
    {
        var fromDefault = ItemExclusionList.ParseSerialized(ItemExclusionList.DefaultSentinel, out bool isDefault1);
        isDefault1.Should().BeTrue();
        fromDefault.Should().BeEmpty();

        var fromNull = ItemExclusionList.ParseSerialized(null, out bool isDefault2);
        isDefault2.Should().BeTrue();
        fromNull.Should().BeEmpty();

        var fromEmpty = ItemExclusionList.ParseSerialized(string.Empty, out bool isDefault3);
        isDefault3.Should().BeFalse();
        fromEmpty.Should().BeEmpty();
    }

    [Fact]
    public void IsExcluded_HonorsDefaultExplicitAndAllAllowedModes()
    {
        // Default sentinel excludes Sarissa items only.
        ItemExclusionList.IsExcluded("sarissacrate", "Sarissa Crate", isDefaultSentinel: true, explicitExclusions: null)
            .Should().BeTrue();
        ItemExclusionList.IsExcluded("metalcrate", "Metal Crate", isDefaultSentinel: true, explicitExclusions: null)
            .Should().BeFalse();

        // Explicit list excludes only listed IDs (even if Sarissa is not listed).
        var explicitList = ItemExclusionList.ParseSerialized("metalcrate", out bool isDefault);
        isDefault.Should().BeFalse();
        ItemExclusionList.IsExcluded("metalcrate", "Metal Crate", isDefault, explicitList).Should().BeTrue();
        ItemExclusionList.IsExcluded("sarissacrate", "Sarissa Crate", isDefault, explicitList).Should().BeFalse();

        // Empty explicit list allows everything.
        var allowAll = ItemExclusionList.ParseSerialized(string.Empty, out bool isDefaultAllowAll);
        isDefaultAllowAll.Should().BeFalse();
        ItemExclusionList.IsExcluded("sarissacrate", "Sarissa Crate", isDefaultAllowAll, allowAll).Should().BeFalse();
        ItemExclusionList.IsExcluded("metalcrate", "Metal Crate", isDefaultAllowAll, allowAll).Should().BeFalse();
    }
}
