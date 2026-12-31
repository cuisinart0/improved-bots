using ImprovedBots.Core.LootCorpses;

namespace ImprovedBots.Tests.LootCorpses;

public sealed class CorpseReservationManagerTests
{
    [Fact]
    public void Reservations_EnforceExclusivityRenewalReleaseAndTtl()
    {
        var mgr = new CorpseReservationManager();

        mgr.TryReserve(corpseId: 10, botId: 1, now: 100.0, ttl: 10.0).Should().BeTrue();
        mgr.IsReservedByOther(corpseId: 10, botId: 2, now: 105.0).Should().BeTrue();
        mgr.TryReserve(corpseId: 10, botId: 2, now: 105.0, ttl: 10.0).Should().BeFalse();

        // Same bot can renew
        mgr.Renew(corpseId: 10, botId: 1, now: 108.0, ttl: 10.0);
        mgr.IsReservedByOther(corpseId: 10, botId: 2, now: 112.0).Should().BeTrue();

        // Expires after TTL
        mgr.IsReservedByOther(corpseId: 10, botId: 2, now: 118.5).Should().BeFalse();
        mgr.TryReserve(corpseId: 10, botId: 2, now: 118.5, ttl: 10.0).Should().BeTrue();

        mgr.ReleaseAllForBot(2);
        mgr.IsReservedByOther(corpseId: 10, botId: 1, now: 119.0).Should().BeFalse();
    }
}