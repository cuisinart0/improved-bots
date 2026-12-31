using ImprovedBots.Core.Common;

namespace ImprovedBots.Core.MineResources;

/// <summary>
/// Thread-safe, TTL-backed reservation table for world resource items so multiple mining bots split targets.
/// Backed by the shared <see cref="EntityReservationManager"/>.
/// </summary>
public sealed class ResourceReservationManager : EntityReservationManager
{
    public ResourceReservationManager() : base(DefaultTtlSeconds)
    {
    }

    public new bool TryReserve(ushort itemId, ushort botId, double now, double ttl = DefaultTtlSeconds) =>
        base.TryReserve(itemId, botId, now, ttl);

    public new void Renew(ushort itemId, ushort botId, double now, double ttl = DefaultTtlSeconds) =>
        base.Renew(itemId, botId, now, ttl);

    public new bool IsReservedByOther(ushort itemId, ushort botId, double now) =>
        base.IsReservedByOther(itemId, botId, now);

    public new void Release(ushort itemId, ushort botId) =>
        base.Release(itemId, botId);
}
