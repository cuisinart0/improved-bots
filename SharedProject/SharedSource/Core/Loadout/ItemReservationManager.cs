using ImprovedBots.Core.Common;

namespace ImprovedBots.Core.Loadout;

/// <summary>
/// First-come, first-served reservation table preventing multiple bots from targeting the same world item.
/// Backed by the shared <see cref="EntityReservationManager"/>.
/// </summary>
public sealed class ItemReservationManager : EntityReservationManager
{
    public new const double DefaultTtlSeconds = 30.0;

    public ItemReservationManager() : base(DefaultTtlSeconds)
    {
    }

    public new bool TryReserve(ushort itemId, ushort botId, double nowSeconds, double ttlSeconds = DefaultTtlSeconds) =>
        base.TryReserve(itemId, botId, nowSeconds, ttlSeconds);

    public new bool IsReservedByOther(ushort itemId, ushort botId, double nowSeconds) =>
        base.IsReservedByOther(itemId, botId, nowSeconds);

    public new void Release(ushort itemId, ushort botId) =>
        base.Release(itemId, botId);

    public new void ReleaseAllForBot(ushort botId) =>
        base.ReleaseAllForBot(botId);

    public new void PruneExpired(double nowSeconds) =>
        base.PruneExpired(nowSeconds);
}
