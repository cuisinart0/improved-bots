using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using ImprovedBots.Core.Common;
using Xunit;

namespace ImprovedBots.Tests.Common;

public sealed class ReservationTableTests
{
    [Fact]
    public void TryReserve_EnforcesExclusivityRenewalAndExactExpiryBoundary()
    {
        var table = new ReservationTable<ushort, ushort, string>(defaultTtlSeconds: 10.0);

        table.TryReserve(1, owner: 100, "first", nowSeconds: 50.0).Should().BeTrue();
        table.TryReserve(1, owner: 200, "second", nowSeconds: 55.0).Should().BeFalse();
        table.IsReserved(1, 55.0).Should().BeTrue();
        table.IsReservedByOther(1, 100, 55.0).Should().BeFalse();
        table.IsReservedByOther(1, 200, 55.0).Should().BeTrue();
        table.TryGetReservation(1, 55.0, out ushort owner, out string meta).Should().BeTrue();
        owner.Should().Be(100);
        meta.Should().Be("first");

        // Same owner re-entry overwrites metadata and extends TTL
        table.TryReserve(1, owner: 100, "updated", nowSeconds: 58.0).Should().BeTrue();
        table.Renew(1, owner: 200, nowSeconds: 59.0).Should().BeFalse();
        table.Renew(1, owner: 100, "renewed", nowSeconds: 60.0, ttlSeconds: 5.0).Should().BeTrue();

        // Exact expiry boundary (ExpiresAt == 65.0) is expired
        table.IsReserved(1, 64.999).Should().BeTrue();
        table.IsReserved(1, 65.0).Should().BeFalse();
        table.TryReserve(1, owner: 200, "taken", nowSeconds: 65.0).Should().BeTrue();
    }

    [Fact]
    public void TryReserveAll_IsAtomicAndRollsBackOnPartialConflict()
    {
        var table = new ReservationTable<ushort, ushort>(defaultTtlSeconds: 20.0);

        table.TryReserve(20, owner: 1, nowSeconds: 0.0).Should().BeTrue();

        // Conflicts on 20 -> must NOT claim 10 or 30
        table.TryReserveAll(new ushort[] { 10, 20, 30 }, owner: 2, nowSeconds: 5.0).Should().BeFalse();
        table.IsReserved(10, 5.0).Should().BeFalse();
        table.IsReserved(30, 5.0).Should().BeFalse();
        table.TryGetOwner(20, 5.0, out ushort owner20).Should().BeTrue();
        owner20.Should().Be(1);

        // Owner 1 can claim batch including its own existing key
        table.TryReserveAll(new ushort[] { 10, 20, 30 }, owner: 1, nowSeconds: 5.0).Should().BeTrue();
        table.Count.Should().Be(3);
    }

    [Fact]
    public void ReleaseRenewAllPruneAndClear_WorkAsExpected()
    {
        var table = new ReservationTable<ushort, ushort, int>(defaultTtlSeconds: 10.0);

        table.TryReserve(1, 10, metadata: 1, nowSeconds: 0.0, ttlSeconds: 5.0);
        table.TryReserve(2, 10, metadata: 2, nowSeconds: 0.0, ttlSeconds: 10.0);
        table.TryReserve(3, 20, metadata: 3, nowSeconds: 0.0, ttlSeconds: 10.0);

        // Non-owner release is a no-op
        table.Release(1, owner: 99);
        table.IsReserved(1, 1.0).Should().BeTrue();

        // RenewAllForOwner updates all entries and metadata for owner 10
        table.RenewAllForOwner(owner: 10, metadata: 42, nowSeconds: 4.0, ttlSeconds: 20.0);
        table.TryGetReservation(1, 15.0, out _, out int meta1).Should().BeTrue();
        meta1.Should().Be(42);
        table.TryGetReservation(2, 15.0, out _, out int meta2).Should().BeTrue();
        meta2.Should().Be(42);

        // PruneExpired removes owner 20's entry (expires at 10.0)
        table.PruneExpired(12.0);
        table.Count.Should().Be(2);

        // ReleaseAllForOwner clears owner 10
        table.ReleaseAllForOwner(10);
        table.Count.Should().Be(0);

        table.TryReserve(9, 10, 9, 20.0);
        table.Clear();
        table.Count.Should().Be(0);
    }

    [Fact]
    public void TryReserve_UnderParallelContention_AllowsExactlyOneWinnerPerKey()
    {
        var table = new ReservationTable<ushort, int>(defaultTtlSeconds: 60.0);
        const int contenderCount = 64;
        int winners = 0;

        Parallel.For(0, contenderCount, i =>
        {
            if (table.TryReserve(key: 777, owner: i + 1, nowSeconds: 100.0))
            {
                Interlocked.Increment(ref winners);
            }
        });

        winners.Should().Be(1);
        table.IsReserved(777, 100.0).Should().BeTrue();
    }
}
