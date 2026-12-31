using ImprovedBots.Core.Common;

namespace ImprovedBots.Tests.Common;

public sealed class EntityReservationManagerTests
{
    [Fact]
    public void TryReserve_AllowsSingleBotBlocksOthersAndExpires()
    {
        var manager = new EntityReservationManager();

        manager.TryReserve(10, botId: 1, now: 100.0, ttl: 10.0).Should().BeTrue();
        manager.TryReserve(10, botId: 2, now: 105.0, ttl: 10.0).Should().BeFalse();
        manager.IsReservedByOther(10, botId: 2, now: 105.0).Should().BeTrue();
        manager.IsReservedByOther(10, botId: 1, now: 105.0).Should().BeFalse();
        manager.GetReserver(10, now: 105.0).Should().Be(1);

        // Renew extends TTL
        manager.Renew(10, botId: 1, now: 108.0, ttl: 10.0);
        manager.IsReservedByOther(10, botId: 2, now: 112.0).Should().BeTrue();

        // Expires after 118.0
        manager.IsReservedByOther(10, botId: 2, now: 119.0).Should().BeFalse();
        manager.GetReserver(10, now: 119.0).Should().BeNull();
        manager.TryReserve(10, botId: 2, now: 119.0, ttl: 10.0).Should().BeTrue();
    }

    [Fact]
    public void ReleaseAllForBot_ReleasesOnlyOwnedEntries()
    {
        var manager = new EntityReservationManager();
        manager.TryReserve(1, botId: 10, now: 0.0);
        manager.TryReserve(2, botId: 10, now: 0.0);
        manager.TryReserve(3, botId: 20, now: 0.0);

        manager.ReleaseAllForBot(10);

        manager.GetReserver(1, now: 1.0).Should().BeNull();
        manager.GetReserver(2, now: 1.0).Should().BeNull();
        manager.GetReserver(3, now: 1.0).Should().Be(20);
    }
}