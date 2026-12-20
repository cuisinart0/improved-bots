using System.Collections.Generic;

namespace ImprovedBots.Core.MineResources;

/// <summary>
/// Thread-safe, TTL-backed reservation table for world resource items so multiple mining bots split targets.
/// </summary>
public sealed class ResourceReservationManager
{
    public const double DefaultTtlSeconds = 60.0;

    private readonly record struct Reservation(ushort BotId, double ExpiresAt);

    private readonly object _lock = new();
    private readonly Dictionary<ushort, Reservation> _reservations = new();
    private readonly List<ushort> _pruneBuffer = new();

    public bool TryReserve(ushort itemId, ushort botId, double now, double ttl = DefaultTtlSeconds)
    {
        lock (_lock)
        {
            if (_reservations.TryGetValue(itemId, out var existing) &&
                existing.ExpiresAt > now &&
                existing.BotId != botId)
            {
                return false;
            }

            _reservations[itemId] = new Reservation(botId, now + ttl);
            return true;
        }
    }

    public void Renew(ushort itemId, ushort botId, double now, double ttl = DefaultTtlSeconds)
    {
        lock (_lock)
        {
            if (_reservations.TryGetValue(itemId, out var existing) && existing.BotId == botId)
            {
                _reservations[itemId] = new Reservation(botId, now + ttl);
            }
        }
    }

    public bool IsReservedByOther(ushort itemId, ushort botId, double now)
    {
        lock (_lock)
        {
            if (!_reservations.TryGetValue(itemId, out var existing))
            {
                return false;
            }

            if (existing.ExpiresAt <= now)
            {
                _reservations.Remove(itemId);
                return false;
            }

            return existing.BotId != botId;
        }
    }

    public void Release(ushort itemId, ushort botId)
    {
        lock (_lock)
        {
            if (_reservations.TryGetValue(itemId, out var existing) && existing.BotId == botId)
            {
                _reservations.Remove(itemId);
            }
        }
    }

    public void ReleaseAllForBot(ushort botId)
    {
        lock (_lock)
        {
            if (_reservations.Count == 0) { return; }

            _pruneBuffer.Clear();
            foreach (var (itemId, reservation) in _reservations)
            {
                if (reservation.BotId == botId)
                {
                    _pruneBuffer.Add(itemId);
                }
            }

            for (int i = 0; i < _pruneBuffer.Count; i++)
            {
                _reservations.Remove(_pruneBuffer[i]);
            }
        }
    }

    public void PruneExpired(double now)
    {
        lock (_lock)
        {
            if (_reservations.Count == 0) { return; }

            _pruneBuffer.Clear();
            foreach (var (itemId, reservation) in _reservations)
            {
                if (reservation.ExpiresAt <= now)
                {
                    _pruneBuffer.Add(itemId);
                }
            }

            for (int i = 0; i < _pruneBuffer.Count; i++)
            {
                _reservations.Remove(_pruneBuffer[i]);
            }
        }
    }

    public void Clear()
    {
        lock (_lock)
        {
            _reservations.Clear();
        }
    }
}
