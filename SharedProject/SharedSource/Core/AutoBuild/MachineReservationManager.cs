using System;
using System.Collections.Generic;
using ImprovedBots.Core.Common;

namespace ImprovedBots.Core.AutoBuild;

/// <summary>
/// Thread-safe, TTL-backed reservation table for machines (fabricators/deconstructors)
/// and item batches (ingredients, outputs, quality-replace targets).
/// Backed by <see cref="ReservationTable{TKey, TOwner, TMeta}"/>.
/// </summary>
public sealed class MachineReservationManager
{
    public const double DefaultTtlSeconds = 30.0;

    private readonly ReservationTable<ushort, Guid, ushort?> _machines = new(DefaultTtlSeconds);
    private readonly ReservationTable<ushort, Guid, ushort?> _items = new(DefaultTtlSeconds);

    public bool TryReserveMachine(
        ushort machineId,
        Guid jobId,
        ushort? botId,
        double nowSeconds,
        double ttlSeconds = DefaultTtlSeconds) =>
        _machines.TryReserve(machineId, jobId, botId, nowSeconds, ttlSeconds);

    public bool TryReserveItem(
        ushort itemId,
        Guid jobId,
        ushort? botId,
        double nowSeconds,
        double ttlSeconds = DefaultTtlSeconds) =>
        _items.TryReserve(itemId, jobId, botId, nowSeconds, ttlSeconds);

    public bool TryReserveItems(
        IReadOnlyList<ushort> itemIds,
        Guid jobId,
        ushort? botId,
        double nowSeconds,
        double ttlSeconds = DefaultTtlSeconds) =>
        _items.TryReserveAll(itemIds, jobId, botId, nowSeconds, ttlSeconds);

    public void RefreshJob(Guid jobId, ushort? botId, double nowSeconds, double ttlSeconds = DefaultTtlSeconds)
    {
        _machines.RenewAllForOwner(jobId, botId, nowSeconds, ttlSeconds);
        _items.RenewAllForOwner(jobId, botId, nowSeconds, ttlSeconds);
    }

    public void ReleaseJob(Guid jobId)
    {
        _machines.ReleaseAllForOwner(jobId);
        _items.ReleaseAllForOwner(jobId);
    }

    public void ReleaseItemsForJob(Guid jobId) =>
        _items.ReleaseAllForOwner(jobId);

    public bool IsMachineReserved(ushort machineId, double nowSeconds) =>
        _machines.IsReserved(machineId, nowSeconds);

    public bool IsMachineReservedByOtherJob(ushort machineId, Guid jobId, double nowSeconds) =>
        _machines.IsReservedByOther(machineId, jobId, nowSeconds);

    public bool IsItemReservedByOther(ushort itemId, ushort requesterBotId, double nowSeconds)
    {
        if (!_items.TryGetReservation(itemId, nowSeconds, out _, out ushort? botId))
        {
            return false;
        }
        return !botId.HasValue || botId.Value != requesterBotId;
    }

    public bool IsItemReservedByOtherJob(ushort itemId, Guid jobId, double nowSeconds) =>
        _items.IsReservedByOther(itemId, jobId, nowSeconds);

    public bool IsItemReservedByAnyJob(ushort itemId, double nowSeconds) =>
        _items.IsReserved(itemId, nowSeconds);

    public void PruneExpired(double nowSeconds)
    {
        _machines.PruneExpired(nowSeconds);
        _items.PruneExpired(nowSeconds);
    }

    public void Clear()
    {
        _machines.Clear();
        _items.Clear();
    }
}
