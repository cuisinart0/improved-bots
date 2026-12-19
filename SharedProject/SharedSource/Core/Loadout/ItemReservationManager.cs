using System.Collections.Generic;

namespace ImprovedBots.Core.Loadout;

/// <summary>
/// First-come, first-served reservation table preventing multiple bots from targeting the same world item.
/// </summary>
public sealed class ItemReservationManager
{
    public const double DefaultTtlSeconds = 30.0;

    private readonly record struct Reservation(ushort BotId, double ExpiresAt);

    private readonly object _sync = new();
    private readonly Dictionary<ushort, Reservation> _byItem = new();
    private readonly List<ushort> _pruneBuffer = new();

    public bool TryReserve(ushort itemId, ushort botId, double nowSeconds, double ttlSeconds = DefaultTtlSeconds)
    {
        lock (_sync)
        {
            if (_byItem.TryGetValue(itemId, out var existing) &&
                existing.ExpiresAt > nowSeconds &&
                existing.BotId != botId)
            {
                return false;
            }

            _byItem[itemId] = new Reservation(botId, nowSeconds + ttlSeconds);
            return true;
        }
    }

    public bool IsReservedByOther(ushort itemId, ushort botId, double nowSeconds)
    {
        lock (_sync)
        {
            if (!_byItem.TryGetValue(itemId, out var existing))
            {
                return false;
            }

            if (existing.ExpiresAt <= nowSeconds)
            {
                _byItem.Remove(itemId);
                return false;
            }

            return existing.BotId != botId;
        }
    }

    public void Release(ushort itemId, ushort botId)
    {
        lock (_sync)
        {
            if (_byItem.TryGetValue(itemId, out var existing) && existing.BotId == botId)
            {
                _byItem.Remove(itemId);
            }
        }
    }

    public void ReleaseAllForBot(ushort botId)
    {
        lock (_sync)
        {
            if (_byItem.Count == 0) { return; }
            _pruneBuffer.Clear();
            foreach (var kvp in _byItem)
            {
                if (kvp.Value.BotId == botId)
                {
                    _pruneBuffer.Add(kvp.Key);
                }
            }
            for (int i = 0; i < _pruneBuffer.Count; i++)
            {
                _byItem.Remove(_pruneBuffer[i]);
            }
        }
    }

    public void PruneExpired(double nowSeconds)
    {
        lock (_sync)
        {
            PruneExpiredLocked(nowSeconds);
        }
    }

    public void Clear()
    {
        lock (_sync)
        {
            _byItem.Clear();
        }
    }

    private void PruneExpiredLocked(double nowSeconds)
    {
        if (_byItem.Count == 0) { return; }
        _pruneBuffer.Clear();
        foreach (var kvp in _byItem)
        {
            if (kvp.Value.ExpiresAt <= nowSeconds)
            {
                _pruneBuffer.Add(kvp.Key);
            }
        }
        for (int i = 0; i < _pruneBuffer.Count; i++)
        {
            _byItem.Remove(_pruneBuffer[i]);
        }
    }
}
