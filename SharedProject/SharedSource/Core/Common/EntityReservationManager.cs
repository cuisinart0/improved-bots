using System.Collections.Generic;

namespace ImprovedBots.Core.Common;

/// <summary>
/// Thread-safe, TTL-backed reservation table keying entity IDs to bot IDs so multiple bots split targets cleanly.
/// Backed by <see cref="ReservationTable{TKey, TOwner}"/>.
/// </summary>
public class EntityReservationManager
{
    public const double DefaultTtlSeconds = 60.0;

    private readonly ReservationTable<ushort, ushort> _table;

    public EntityReservationManager(double defaultTtlSeconds = DefaultTtlSeconds)
    {
        _table = new ReservationTable<ushort, ushort>(defaultTtlSeconds);
    }

    public bool TryReserve(ushort entityId, ushort botId, double now, double ttl = DefaultTtlSeconds) =>
        _table.TryReserve(entityId, botId, now, ttl);

    public bool TryReserveAll(IReadOnlyList<ushort> entityIds, ushort botId, double now, double ttl = DefaultTtlSeconds) =>
        _table.TryReserveAll(entityIds, botId, now, ttl);

    public void Renew(ushort entityId, ushort botId, double now, double ttl = DefaultTtlSeconds) =>
        _table.Renew(entityId, botId, now, ttl);

    public bool IsReserved(ushort entityId, double now) =>
        _table.IsReserved(entityId, now);

    public bool IsReservedByOther(ushort entityId, ushort botId, double now) =>
        _table.IsReservedByOther(entityId, botId, now);

    public ushort? GetReserver(ushort entityId, double now) =>
        _table.TryGetOwner(entityId, now, out ushort owner) ? owner : null;

    public void Release(ushort entityId, ushort botId) =>
        _table.Release(entityId, botId);

    public void ReleaseAllForBot(ushort botId) =>
        _table.ReleaseAllForOwner(botId);

    public void PruneExpired(double now) =>
        _table.PruneExpired(now);

    public void Clear() =>
        _table.Clear();
}
