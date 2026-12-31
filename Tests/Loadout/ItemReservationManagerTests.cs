using ImprovedBots.Core.Loadout;

namespace ImprovedBots.Tests.LoadoutTests;

public sealed class ItemReservationManagerTests
{
    [Fact]
    public void TryReserve_FirstComeFirstServed_RespectsExpirationAndRelease()
    {
        var mgr = new ItemReservationManager();

        mgr.TryReserve(itemId: 10, botId: 1, nowSeconds: 0.0, ttlSeconds: 30.0).Should().BeTrue();
        mgr.IsReservedByOther(itemId: 10, botId: 2, nowSeconds: 5.0).Should().BeTrue();
        mgr.TryReserve(itemId: 10, botId: 2, nowSeconds: 5.0, ttlSeconds: 30.0).Should().BeFalse();

        // Same bot can renew.
        mgr.TryReserve(itemId: 10, botId: 1, nowSeconds: 10.0, ttlSeconds: 30.0).Should().BeTrue();

        // Explicit release lets bot 2 take it.
        mgr.Release(itemId: 10, botId: 1);
        mgr.IsReservedByOther(itemId: 10, botId: 2, nowSeconds: 11.0).Should().BeFalse();
        mgr.TryReserve(itemId: 10, botId: 2, nowSeconds: 11.0, ttlSeconds: 30.0).Should().BeTrue();

        // Expired reservation no longer blocks bot 1.
        mgr.IsReservedByOther(itemId: 10, botId: 1, nowSeconds: 45.0).Should().BeFalse();
        mgr.TryReserve(itemId: 10, botId: 1, nowSeconds: 45.0, ttlSeconds: 30.0).Should().BeTrue();
    }
}