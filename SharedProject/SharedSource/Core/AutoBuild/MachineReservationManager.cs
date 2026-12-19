using System;
using System.Collections.Generic;

namespace ImprovedBots.Core.AutoBuild;

/// <summary>
/// Thread-safe, TTL-backed reservation table for machines (fabricators/deconstructors)
/// and item batches (ingredients, outputs, quality-replace targets).
/// </summary>
public sealed class MachineReservationManager
{
    public const double DefaultTtlSeconds = 30.0;

    private readonly record struct Reservation(Guid JobId, ushort? BotId, double ExpiresAt);

    private readonly object _sync = new();
    private readonly Dictionary<ushort, Reservation> _machines = new();
    private readonly Dictionary<ushort, Reservation> _items = new();
    private readonly List<ushort> _pruneBuffer = new();

    public bool TryReserveMachine(
        ushort machineId,
        Guid jobId,
        ushort? botId,
        double nowSeconds,
        double ttlSeconds = DefaultTtlSeconds)
    {
        lock (_sync)
        {
            if (_machines.TryGetValue(machineId, out var existing) &&
                existing.ExpiresAt > nowSeconds &&
                existing.JobId != jobId)
            {
                return false;
            }

            _machines[machineId] = new Reservation(jobId, botId, nowSeconds + ttlSeconds);
            return true;
        }
    }

    public bool TryReserveItem(
        ushort itemId,
        Guid jobId,
        ushort? botId,
        double nowSeconds,
        double ttlSeconds = DefaultTtlSeconds)
    {
        lock (_sync)
        {
            if (_items.TryGetValue(itemId, out var existing) &&
                existing.ExpiresAt > nowSeconds &&
                existing.JobId != jobId)
            {
                return false;
            }

            _items[itemId] = new Reservation(jobId, botId, nowSeconds + ttlSeconds);
            return true;
        }
    }

    public bool TryReserveItems(
        IReadOnlyList<ushort> itemIds,
        Guid jobId,
        ushort? botId,
        double nowSeconds,
        double ttlSeconds = DefaultTtlSeconds)
    {
        lock (_sync)
        {
            for (int i = 0; i < itemIds.Count; i++)
            {
                if (_items.TryGetValue(itemIds[i], out var existing) &&
                    existing.ExpiresAt > nowSeconds &&
                    existing.JobId != jobId)
                {
                    return false;
                }
            }

            double expiresAt = nowSeconds + ttlSeconds;
            for (int i = 0; i < itemIds.Count; i++)
            {
                _items[itemIds[i]] = new Reservation(jobId, botId, expiresAt);
            }
            return true;
        }
    }

    public void RefreshJob(Guid jobId, ushort? botId, double nowSeconds, double ttlSeconds = DefaultTtlSeconds)
    {
        lock (_sync)
        {
            double expiresAt = nowSeconds + ttlSeconds;

            _pruneBuffer.Clear();
            foreach (var kvp in _machines)
            {
                if (kvp.Value.JobId == jobId)
                {
                    _pruneBuffer.Add(kvp.Key);
                }
            }
            for (int i = 0; i < _pruneBuffer.Count; i++)
            {
                _machines[_pruneBuffer[i]] = new Reservation(jobId, botId, expiresAt);
            }

            _pruneBuffer.Clear();
            foreach (var kvp in _items)
            {
                if (kvp.Value.JobId == jobId)
                {
                    _pruneBuffer.Add(kvp.Key);
                }
            }
            for (int i = 0; i < _pruneBuffer.Count; i++)
            {
                _items[_pruneBuffer[i]] = new Reservation(jobId, botId, expiresAt);
            }
        }
    }

    public void ReleaseJob(Guid jobId)
    {
        lock (_sync)
        {
            RemoveByJob(_machines, jobId);
            RemoveByJob(_items, jobId);
        }
    }

    public void ReleaseItemsForJob(Guid jobId)
    {
        lock (_sync)
        {
            RemoveByJob(_items, jobId);
        }
    }

    public bool IsMachineReserved(ushort machineId, double nowSeconds)
    {
        lock (_sync)
        {
            if (!_machines.TryGetValue(machineId, out var existing)) { return false; }
            if (existing.ExpiresAt <= nowSeconds)
            {
                _machines.Remove(machineId);
                return false;
            }
            return true;
        }
    }

    public bool IsMachineReservedByOtherJob(ushort machineId, Guid jobId, double nowSeconds)
    {
        lock (_sync)
        {
            if (!_machines.TryGetValue(machineId, out var existing)) { return false; }
            if (existing.ExpiresAt <= nowSeconds)
            {
                _machines.Remove(machineId);
                return false;
            }
            return existing.JobId != jobId;
        }
    }

    public bool IsItemReservedByOther(ushort itemId, ushort requesterBotId, double nowSeconds)
    {
        lock (_sync)
        {
            if (!_items.TryGetValue(itemId, out var existing)) { return false; }
            if (existing.ExpiresAt <= nowSeconds)
            {
                _items.Remove(itemId);
                return false;
            }
            return !existing.BotId.HasValue || existing.BotId.Value != requesterBotId;
        }
    }

    public bool IsItemReservedByOtherJob(ushort itemId, Guid jobId, double nowSeconds)
    {
        lock (_sync)
        {
            if (!_items.TryGetValue(itemId, out var existing)) { return false; }
            if (existing.ExpiresAt <= nowSeconds)
            {
                _items.Remove(itemId);
                return false;
            }
            return existing.JobId != jobId;
        }
    }

    public bool IsItemReservedByAnyJob(ushort itemId, double nowSeconds)
    {
        lock (_sync)
        {
            if (!_items.TryGetValue(itemId, out var existing)) { return false; }
            if (existing.ExpiresAt <= nowSeconds)
            {
                _items.Remove(itemId);
                return false;
            }
            return true;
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
            _machines.Clear();
            _items.Clear();
        }
    }

    private void RemoveByJob(Dictionary<ushort, Reservation> map, Guid jobId)
    {
        if (map.Count == 0) { return; }
        _pruneBuffer.Clear();
        foreach (var kvp in map)
        {
            if (kvp.Value.JobId == jobId)
            {
                _pruneBuffer.Add(kvp.Key);
            }
        }
        for (int i = 0; i < _pruneBuffer.Count; i++)
        {
            map.Remove(_pruneBuffer[i]);
        }
    }

    private void PruneExpiredLocked(double nowSeconds)
    {
        PruneMapLocked(_machines, nowSeconds);
        PruneMapLocked(_items, nowSeconds);
    }

    private void PruneMapLocked(Dictionary<ushort, Reservation> map, double nowSeconds)
    {
        if (map.Count == 0) { return; }
        _pruneBuffer.Clear();
        foreach (var kvp in map)
        {
            if (kvp.Value.ExpiresAt <= nowSeconds)
            {
                _pruneBuffer.Add(kvp.Key);
            }
        }
        for (int i = 0; i < _pruneBuffer.Count; i++)
        {
            map.Remove(_pruneBuffer[i]);
        }
    }
}
