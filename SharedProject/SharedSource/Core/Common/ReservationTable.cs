using System;
using System.Collections.Generic;

namespace ImprovedBots.Core.Common;

/// <summary>
/// Thread-safe, TTL-backed generic reservation table with atomic batch claims,
/// lazy expiration, owner renewal, and zero-allocation scratch pruning/release.
/// </summary>
public sealed class ReservationTable<TKey, TOwner, TMeta>
    where TKey : notnull
    where TOwner : notnull
{
    private readonly record struct Entry(TOwner Owner, TMeta Metadata, double ExpiresAt);

    private readonly object _lock = new();
    private readonly Dictionary<TKey, Entry> _entries;
    private readonly List<TKey> _scratchKeys = new();
    private readonly IEqualityComparer<TOwner> _ownerComparer;

    public double DefaultTtlSeconds { get; }

    public int Count
    {
        get
        {
            lock (_lock)
            {
                return _entries.Count;
            }
        }
    }

    public ReservationTable(
        double defaultTtlSeconds = 60.0,
        IEqualityComparer<TKey>? keyComparer = null,
        IEqualityComparer<TOwner>? ownerComparer = null)
    {
        DefaultTtlSeconds = defaultTtlSeconds;
        _entries = keyComparer != null ? new Dictionary<TKey, Entry>(keyComparer) : new Dictionary<TKey, Entry>();
        _ownerComparer = ownerComparer ?? EqualityComparer<TOwner>.Default;
    }

    public bool TryReserve(TKey key, TOwner owner, TMeta metadata, double nowSeconds, double? ttlSeconds = null)
    {
        double ttl = ttlSeconds ?? DefaultTtlSeconds;
        lock (_lock)
        {
            if (_entries.TryGetValue(key, out var existing) &&
                existing.ExpiresAt > nowSeconds &&
                !_ownerComparer.Equals(existing.Owner, owner))
            {
                return false;
            }

            _entries[key] = new Entry(owner, metadata, nowSeconds + ttl);
            return true;
        }
    }

    public bool TryReserveAll(
        IReadOnlyList<TKey> keys,
        TOwner owner,
        TMeta metadata,
        double nowSeconds,
        double? ttlSeconds = null)
    {
        double ttl = ttlSeconds ?? DefaultTtlSeconds;
        lock (_lock)
        {
            for (int i = 0; i < keys.Count; i++)
            {
                if (_entries.TryGetValue(keys[i], out var existing) &&
                    existing.ExpiresAt > nowSeconds &&
                    !_ownerComparer.Equals(existing.Owner, owner))
                {
                    return false;
                }
            }

            double expiresAt = nowSeconds + ttl;
            for (int i = 0; i < keys.Count; i++)
            {
                _entries[keys[i]] = new Entry(owner, metadata, expiresAt);
            }
            return true;
        }
    }

    public bool Renew(TKey key, TOwner owner, double nowSeconds, double? ttlSeconds = null)
    {
        double ttl = ttlSeconds ?? DefaultTtlSeconds;
        lock (_lock)
        {
            if (_entries.TryGetValue(key, out var existing) &&
                _ownerComparer.Equals(existing.Owner, owner))
            {
                _entries[key] = new Entry(owner, existing.Metadata, nowSeconds + ttl);
                return true;
            }
            return false;
        }
    }

    public bool Renew(TKey key, TOwner owner, TMeta metadata, double nowSeconds, double? ttlSeconds = null)
    {
        double ttl = ttlSeconds ?? DefaultTtlSeconds;
        lock (_lock)
        {
            if (_entries.TryGetValue(key, out var existing) &&
                _ownerComparer.Equals(existing.Owner, owner))
            {
                _entries[key] = new Entry(owner, metadata, nowSeconds + ttl);
                return true;
            }
            return false;
        }
    }

    public void RenewAllForOwner(TOwner owner, TMeta metadata, double nowSeconds, double? ttlSeconds = null)
    {
        double ttl = ttlSeconds ?? DefaultTtlSeconds;
        double expiresAt = nowSeconds + ttl;
        lock (_lock)
        {
            if (_entries.Count == 0) { return; }
            _scratchKeys.Clear();
            foreach (var kvp in _entries)
            {
                if (_ownerComparer.Equals(kvp.Value.Owner, owner))
                {
                    _scratchKeys.Add(kvp.Key);
                }
            }

            for (int i = 0; i < _scratchKeys.Count; i++)
            {
                _entries[_scratchKeys[i]] = new Entry(owner, metadata, expiresAt);
            }
        }
    }

    public bool IsReserved(TKey key, double nowSeconds)
    {
        lock (_lock)
        {
            if (!_entries.TryGetValue(key, out var existing))
            {
                return false;
            }

            if (existing.ExpiresAt <= nowSeconds)
            {
                _entries.Remove(key);
                return false;
            }

            return true;
        }
    }

    public bool IsReservedByOther(TKey key, TOwner owner, double nowSeconds)
    {
        lock (_lock)
        {
            if (!_entries.TryGetValue(key, out var existing))
            {
                return false;
            }

            if (existing.ExpiresAt <= nowSeconds)
            {
                _entries.Remove(key);
                return false;
            }

            return !_ownerComparer.Equals(existing.Owner, owner);
        }
    }

    public bool TryGetReservation(TKey key, double nowSeconds, out TOwner owner, out TMeta metadata)
    {
        lock (_lock)
        {
            if (!_entries.TryGetValue(key, out var existing))
            {
                owner = default!;
                metadata = default!;
                return false;
            }

            if (existing.ExpiresAt <= nowSeconds)
            {
                _entries.Remove(key);
                owner = default!;
                metadata = default!;
                return false;
            }

            owner = existing.Owner;
            metadata = existing.Metadata;
            return true;
        }
    }

    public void Release(TKey key, TOwner owner)
    {
        lock (_lock)
        {
            if (_entries.TryGetValue(key, out var existing) &&
                _ownerComparer.Equals(existing.Owner, owner))
            {
                _entries.Remove(key);
            }
        }
    }

    public void ReleaseAllForOwner(TOwner owner)
    {
        lock (_lock)
        {
            if (_entries.Count == 0) { return; }
            _scratchKeys.Clear();
            foreach (var kvp in _entries)
            {
                if (_ownerComparer.Equals(kvp.Value.Owner, owner))
                {
                    _scratchKeys.Add(kvp.Key);
                }
            }

            for (int i = 0; i < _scratchKeys.Count; i++)
            {
                _entries.Remove(_scratchKeys[i]);
            }
        }
    }

    public void PruneExpired(double nowSeconds)
    {
        lock (_lock)
        {
            if (_entries.Count == 0) { return; }
            _scratchKeys.Clear();
            foreach (var kvp in _entries)
            {
                if (kvp.Value.ExpiresAt <= nowSeconds)
                {
                    _scratchKeys.Add(kvp.Key);
                }
            }

            for (int i = 0; i < _scratchKeys.Count; i++)
            {
                _entries.Remove(_scratchKeys[i]);
            }
        }
    }

    public void Clear()
    {
        lock (_lock)
        {
            _entries.Clear();
        }
    }
}

/// <summary>
/// Metadata-free specialization of <see cref="ReservationTable{TKey, TOwner, TMeta}"/>.
/// </summary>
public sealed class ReservationTable<TKey, TOwner>
    where TKey : notnull
    where TOwner : notnull
{
    private readonly ReservationTable<TKey, TOwner, byte> _inner;

    public double DefaultTtlSeconds => _inner.DefaultTtlSeconds;
    public int Count => _inner.Count;

    public ReservationTable(
        double defaultTtlSeconds = 60.0,
        IEqualityComparer<TKey>? keyComparer = null,
        IEqualityComparer<TOwner>? ownerComparer = null)
    {
        _inner = new ReservationTable<TKey, TOwner, byte>(defaultTtlSeconds, keyComparer, ownerComparer);
    }

    public bool TryReserve(TKey key, TOwner owner, double nowSeconds, double? ttlSeconds = null) =>
        _inner.TryReserve(key, owner, 0, nowSeconds, ttlSeconds);

    public bool TryReserveAll(IReadOnlyList<TKey> keys, TOwner owner, double nowSeconds, double? ttlSeconds = null) =>
        _inner.TryReserveAll(keys, owner, 0, nowSeconds, ttlSeconds);

    public bool Renew(TKey key, TOwner owner, double nowSeconds, double? ttlSeconds = null) =>
        _inner.Renew(key, owner, nowSeconds, ttlSeconds);

    public void RenewAllForOwner(TOwner owner, double nowSeconds, double? ttlSeconds = null) =>
        _inner.RenewAllForOwner(owner, 0, nowSeconds, ttlSeconds);

    public bool IsReserved(TKey key, double nowSeconds) =>
        _inner.IsReserved(key, nowSeconds);

    public bool IsReservedByOther(TKey key, TOwner owner, double nowSeconds) =>
        _inner.IsReservedByOther(key, owner, nowSeconds);

    public bool TryGetOwner(TKey key, double nowSeconds, out TOwner owner) =>
        _inner.TryGetReservation(key, nowSeconds, out owner, out _);

    public void Release(TKey key, TOwner owner) =>
        _inner.Release(key, owner);

    public void ReleaseAllForOwner(TOwner owner) =>
        _inner.ReleaseAllForOwner(owner);

    public void PruneExpired(double nowSeconds) =>
        _inner.PruneExpired(nowSeconds);

    public void Clear() =>
        _inner.Clear();
}
