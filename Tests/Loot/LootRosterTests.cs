using ImprovedBots.Core.Loot;

namespace ImprovedBots.Tests.Loot;

public sealed class LootRosterTests
{
    [Fact]
    public void AssignUnassignToggleClear_BehavesCorrectly()
    {
        var roster = new LootRoster();
        roster.Count.Should().Be(0);

        roster.Assign("1001").Should().BeTrue();
        roster.Assign("1001").Should().BeFalse();
        roster.Contains("1001").Should().BeTrue();
        roster.Count.Should().Be(1);

        roster.Toggle("1002").Should().BeTrue();
        roster.Contains("1002").Should().BeTrue();
        roster.Toggle("1002").Should().BeFalse();
        roster.Contains("1002").Should().BeFalse();

        roster.Unassign("1001").Should().BeTrue();
        roster.Unassign("1001").Should().BeFalse();
        roster.Count.Should().Be(0);

        roster.Assign("1003").Should().BeTrue();
        roster.GetSnapshot().Should().ContainSingle().Which.Should().Be("1003");
        roster.Clear();
        roster.Count.Should().Be(0);
    }
}