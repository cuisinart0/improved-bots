using ImprovedBots.Core.Common;

namespace ImprovedBots.Tests.Common;

public sealed class SyncPayloadLimitsTests
{
    [Fact]
    public void ExceedsXmlLimit_RejectsOversizedPayload()
    {
        SyncPayloadLimits.ExceedsXmlLimit(new string('x', SyncPayloadLimits.MaxXmlChars)).Should().BeFalse();
        SyncPayloadLimits.ExceedsXmlLimit(new string('x', SyncPayloadLimits.MaxXmlChars + 1)).Should().BeTrue();
        SyncPayloadLimits.ExceedsXmlLimit(xml: null).Should().BeFalse();
    }

    [Fact]
    public void RegistryCaps_AllowReplaceAndRejectGrowthPastLimit()
    {
        SyncPayloadLimits.CanAcceptLoadoutCount(SyncPayloadLimits.MaxLoadoutCount, replacingExisting: false).Should().BeFalse();
        SyncPayloadLimits.CanAcceptLoadoutCount(SyncPayloadLimits.MaxLoadoutCount, replacingExisting: true).Should().BeTrue();
        SyncPayloadLimits.IsLoadoutWithinLimits(SyncPayloadLimits.MaxLoadoutItemEntries).Should().BeTrue();
        SyncPayloadLimits.IsLoadoutWithinLimits(SyncPayloadLimits.MaxLoadoutItemEntries + 1).Should().BeFalse();
        SyncPayloadLimits.CanAcceptAutoBuildEntryCount(SyncPayloadLimits.MaxAutoBuildEntries).Should().BeTrue();
        SyncPayloadLimits.CanAcceptAutoBuildEntryCount(SyncPayloadLimits.MaxAutoBuildEntries + 1).Should().BeFalse();
        SyncPayloadLimits.CanAcceptAutoBuildPresetCount(SyncPayloadLimits.MaxAutoBuildPresets, replacingExisting: false).Should().BeFalse();
        SyncPayloadLimits.CanAcceptAutoBuildPresetCount(SyncPayloadLimits.MaxAutoBuildPresets, replacingExisting: true).Should().BeTrue();
    }
}