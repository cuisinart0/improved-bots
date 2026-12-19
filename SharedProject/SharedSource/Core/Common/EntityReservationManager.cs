using System.Collections.Generic;

namespace ImprovedBots.Core.Common;

/// <summary>
/// Thread-safe, TTL-backed reservation table keying entity IDs to bot IDs so multiple bots split targets cleanly.
/// </summary>
public class EntityReservationManager
{
    public const double DefaultTtlSeconds = 60.0;

    private readonly record struct Reservation(ushort BotId, double ExpiresAt);

    private readonly object _lock = new();
    private readonly Dictionary<ushort, Reservation> _reservations = new();
    private readonly List<ushort> _pruneBuffer = new();

    public bool TryReserve(ushort entityId, ushort botId, double now, double ttl = DefaultTtlSeconds)
    {
        lock (_lock)
        {
            if (_reservations.TryGetValue(entityId, out var existing) &&
                existing.ExpiresAt > now &&
                existing.BotId != botId)
            {
                return false;
            }

            _reservations[entityId] = new Reservation(botId, now + ttl);
            return true;
        }
    }

    public void Renew(ushort entityId, ushort botId, double now, double ttl = DefaultTtlSeconds)
    {
        lock (_lock)
        {
            if (_reservations.TryGetValue(entityId, out var existing) && existing.BotId == botId)
            {
                _reservations[entityId] = new Reservation(botId, now + ttl);
            }
        }
    }

    public bool IsReservedByOther(ushort entityId, ushort botId, double now)
    {
        lock (_lock)
        {
            if (!_reservations.TryGetValue(entityId, out var existing))
            {
                return false;
            }

            if (existing.ExpiresAt <= now)
            {
                _reservations.Remove(entityId);
                return false;
            }

            return existing.BotId != botId;
        }
    }

    public ushort? GetReserver(ushort entityId, double now)
    {
        lock (_lock)
        {
            if (!_reservations.TryGetValue(entityId, out var existing))
            {
                return null;
            }

            if (existing.ExpiresAt <= now)
            {
                _reservations.Remove(entityId);
                return null;
            }

            return existing.BotId;
        }
    }

    public void Release(ushort entityId, ushort botId)
    {
        lock (_lock)
        {
            if (_reservations.TryGetValue(entityId, out var existing) && existing.BotId == botId)
            {
                _reservations.Remove(entityId);
            }
        }
    }

    public void ReleaseAllForBot(ushort botId)
    {
        lock (_lock)
        {
            if (_reservations.Count == 0) { return; }
            _pruneBuffer.Clear();
            foreach (var (entityId, reservation) in _reservations)
            {
                if (reservation.BotId == botId)
                {
                    _pruneBuffer.Add(entityId);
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
            foreach (var (entityId, reservation) in _reservations)
            {
                if (reservation.ExpiresAt <= now)
                {
                    _pruneBuffer.Add(entityId);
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
