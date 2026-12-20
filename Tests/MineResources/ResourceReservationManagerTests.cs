using FluentAssertions;
using ImprovedBots.Core.MineResources;
using Xunit;

namespace ImprovedBots.Tests.MineResources;

public sealed class ResourceReservationManagerTests
{
    [Fact]
    public void TryReserve_BlocksOtherBotsUntilExpiryOrRelease()
    {
        var manager = new ResourceReservationManager();

        manager.TryReserve(itemId: 42, botId: 1, now: 10.0, ttl: 30.0).Should().BeTrue();
        manager.TryReserve(itemId: 42, botId: 2, now: 20.0, ttl: 30.0).Should().BeFalse();
        manager.IsReservedByOther(itemId: 42, botId: 2, now: 20.0).Should().BeTrue();
        manager.IsReservedByOther(itemId: 42, botId: 1, now: 20.0).Should().BeFalse();

        manager.TryReserve(itemId: 42, botId: 2, now: 41.0, ttl: 30.0).Should().BeTrue();
        manager.IsReservedByOther(itemId: 42, botId: 1, now: 42.0).Should().BeTrue();
    }

    [Fact]
    public void ReleaseAllForBot_ReleasesOnlyOwnedReservations()
    {
        var manager = new ResourceReservationManager();

        manager.TryReserve(itemId: 1, botId: 10, now: 0.0).Should().BeTrue();
        manager.TryReserve(itemId: 2, botId: 10, now: 0.0).Should().BeTrue();
        manager.TryReserve(itemId: 3, botId: 20, now: 0.0).Should().BeTrue();

        manager.ReleaseAllForBot(10);

        manager.IsReservedByOther(1, botId: 99, now: 1.0).Should().BeFalse();
        manager.IsReservedByOther(2, botId: 99, now: 1.0).Should().BeFalse();
        manager.IsReservedByOther(3, botId: 99, now: 1.0).Should().BeTrue();
    }
}
