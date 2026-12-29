using ImprovedBots.Core.Loadout;
using FluentAssertions;
using Xunit;

namespace ImprovedBots.Tests.LoadoutTests;

public sealed class MissingItemBackoffTrackerTests
{
    [Fact]
    public void Backoff_AndOncePerRoundChatDedup_WorkAsDesigned()
    {
        var tracker = new MissingItemBackoffTracker();

        tracker.RecordMissing(botId: 1, "toolbelt", nowSeconds: 10.0, backoffSeconds: 30.0);
        tracker.IsInBackoff(1, "toolbelt", nowSeconds: 25.0).Should().BeTrue();
        tracker.IsInBackoff(1, "toolbelt", nowSeconds: 40.0).Should().BeFalse();

        // Chat dedup: first report returns the item; identical subsequent missing report is suppressed.
        var firstReport = tracker.FilterAndRecordChatReport(1, [("toolbelt", 1), ("revolverround", 4)]);
        firstReport.Should().Equal(("toolbelt", 1), ("revolverround", 4));

        var secondReport = tracker.FilterAndRecordChatReport(1, [("toolbelt", 1), ("revolverround", 4)]);
        secondReport.Should().BeEmpty();

        // If requirement increases or entry was satisfied and later missing again, report again.
        tracker.MarkSatisfied(1, "toolbelt");
        var afterChange = tracker.FilterAndRecordChatReport(1, [("toolbelt", 1), ("revolverround", 6)]);
        afterChange.Should().Equal(("toolbelt", 1), ("revolverround", 6));

        // ResetRound clears everything.
        tracker.ResetRound();
        tracker.IsInBackoff(1, "toolbelt", nowSeconds: 11.0).Should().BeFalse();
        tracker.FilterAndRecordChatReport(1, [("toolbelt", 1)]).Should().Equal(("toolbelt", 1));
    }

    [Fact]
    public void ClearBackoffForMatches_ClearsMatchingPrefabsOnly()
    {
        var tracker = new MissingItemBackoffTracker();
        tracker.RecordMissing(1, "smgmagazine", nowSeconds: 0.0, backoffSeconds: 30.0);
        tracker.RecordMissing(1, "smgmagazinedepletedfuel", nowSeconds: 0.0, backoffSeconds: 30.0);
        tracker.RecordMissing(1, "wrench", nowSeconds: 0.0, backoffSeconds: 30.0);

        tracker.ClearBackoffForMatches(["smgmagazine"]);

        tracker.IsInBackoff(1, "smgmagazine", nowSeconds: 5.0).Should().BeFalse();
        tracker.IsInBackoff(1, "smgmagazinedepletedfuel", nowSeconds: 5.0).Should().BeTrue();
        tracker.IsInBackoff(1, "wrench", nowSeconds: 5.0).Should().BeTrue();
    }

    [Fact]
    public void FailedItemBackoff_IgnoresSpecificItemUntilExpiryAndClears()
    {
        var tracker = new MissingItemBackoffTracker();
        tracker.RecordFailedItem(botId: 1, itemId: 100, nowSeconds: 10.0);

        tracker.IsItemIgnored(botId: 1, itemId: 100, nowSeconds: 11.0).Should().BeTrue();
        tracker.IsItemIgnored(botId: 1, itemId: 200, nowSeconds: 11.0).Should().BeFalse();
        tracker.IsItemIgnored(botId: 2, itemId: 100, nowSeconds: 11.0).Should().BeFalse();

        // Expires after DefaultBackoffSeconds.
        tracker.IsItemIgnored(botId: 1, itemId: 100, nowSeconds: 10.0 + MissingItemBackoffTracker.DefaultBackoffSeconds).Should().BeFalse();

        // Cleared by ClearBot.
        tracker.RecordFailedItem(botId: 1, itemId: 101, nowSeconds: 20.0);
        tracker.RecordFailedItem(botId: 2, itemId: 102, nowSeconds: 20.0);
        tracker.ClearBot(1);
        tracker.IsItemIgnored(botId: 1, itemId: 101, nowSeconds: 21.0).Should().BeFalse();
        tracker.IsItemIgnored(botId: 2, itemId: 102, nowSeconds: 21.0).Should().BeTrue();

        // Cleared by ClearAllBackoffs.
        tracker.ClearAllBackoffs();
        tracker.IsItemIgnored(botId: 2, itemId: 102, nowSeconds: 21.0).Should().BeFalse();

        // Cleared by ResetRound.
        tracker.RecordFailedItem(botId: 3, itemId: 103, nowSeconds: 30.0);
        tracker.ResetRound();
        tracker.IsItemIgnored(botId: 3, itemId: 103, nowSeconds: 31.0).Should().BeFalse();
    }
}
