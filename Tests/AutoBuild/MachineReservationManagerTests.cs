using ImprovedBots.Core.AutoBuild;

namespace ImprovedBots.Tests.AutoBuildTests;

public sealed class MachineReservationManagerTests
{
    [Fact]
    public void PreventsConcurrentMachineConflicts_AndExpiresOnTtl()
    {
        var mgr = new MachineReservationManager();
        var job1 = Guid.NewGuid();
        var job2 = Guid.NewGuid();

        mgr.TryReserveMachine(10, job1, botId: 1, nowSeconds: 100.0, ttlSeconds: 30.0).Should().BeTrue();
        mgr.TryReserveMachine(10, job2, botId: 2, nowSeconds: 110.0, ttlSeconds: 30.0).Should().BeFalse();
        mgr.IsMachineReserved(10, 110.0).Should().BeTrue();

        // Refresh extends TTL
        mgr.RefreshJob(job1, botId: 1, nowSeconds: 120.0, ttlSeconds: 30.0);
        mgr.TryReserveMachine(10, job2, botId: 2, nowSeconds: 140.0, ttlSeconds: 30.0).Should().BeFalse();

        // Expired at 150.0
        mgr.TryReserveMachine(10, job2, botId: 2, nowSeconds: 150.0, ttlSeconds: 30.0).Should().BeTrue();
    }

    [Fact]
    public void TryReserveItems_IsAtomic_AndCrossChecksByBot()
    {
        var mgr = new MachineReservationManager();
        var job1 = Guid.NewGuid();
        var job2 = Guid.NewGuid();

        mgr.TryReserveItem(50, job1, botId: 1, nowSeconds: 10.0).Should().BeTrue();

        // job2 wants [51, 50] -> fails atomically and must not hold 51
        mgr.TryReserveItems([51, 50], job2, botId: 2, nowSeconds: 10.0).Should().BeFalse();
        mgr.IsItemReservedByAnyJob(51, 10.0).Should().BeFalse();

        // Bot 2 sees 50 as reserved by other; Bot 1 does not
        mgr.IsItemReservedByOther(50, requesterBotId: 2, nowSeconds: 10.0).Should().BeTrue();
        mgr.IsItemReservedByOther(50, requesterBotId: 1, nowSeconds: 10.0).Should().BeFalse();

        mgr.ReleaseJob(job1);
        mgr.IsItemReservedByAnyJob(50, 10.0).Should().BeFalse();
    }
}