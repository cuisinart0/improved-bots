using ImprovedBots.Core.Common;

namespace ImprovedBots.Core.LootCorpses;

/// <summary>
/// Thread-safe, TTL-backed reservation table for corpse characters so multiple looting bots split targets.
/// Backed by the shared <see cref="EntityReservationManager"/>.
/// </summary>
public sealed class CorpseReservationManager : EntityReservationManager
{
    public new bool TryReserve(ushort corpseId, ushort botId, double now, double ttl = DefaultTtlSeconds) =>
        base.TryReserve(corpseId, botId, now, ttl);

    public new void Renew(ushort corpseId, ushort botId, double now, double ttl = DefaultTtlSeconds) =>
        base.Renew(corpseId, botId, now, ttl);

    public new bool IsReservedByOther(ushort corpseId, ushort botId, double now) =>
        base.IsReservedByOther(corpseId, botId, now);

    public new void Release(ushort corpseId, ushort botId) =>
        base.Release(corpseId, botId);
}
