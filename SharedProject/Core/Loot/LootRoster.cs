using System;
using System.Collections.Generic;

namespace ImprovedBots.Core.Loot;

/// <summary>
/// Pure per-round roster of assigned looters keyed by rename-safe character identifier string.
/// </summary>
public sealed class LootRoster
{
    private readonly object _lock = new();
    private readonly HashSet<string> _members = new(StringComparer.Ordinal);

    public int Count
    {
        get
        {
            lock (_lock)
            {
                return _members.Count;
            }
        }
    }

    public bool Contains(string? identifier)
    {
        if (string.IsNullOrWhiteSpace(identifier)) { return false; }
        lock (_lock)
        {
            return _members.Contains(identifier);
        }
    }

    public bool Assign(string? identifier)
    {
        if (string.IsNullOrWhiteSpace(identifier)) { return false; }
        lock (_lock)
        {
            return _members.Add(identifier);
        }
    }

    public bool Unassign(string? identifier)
    {
        if (string.IsNullOrWhiteSpace(identifier)) { return false; }
        lock (_lock)
        {
            return _members.Remove(identifier);
        }
    }

    /// <summary>
    /// Toggles membership for <paramref name="identifier"/>. Returns true if now assigned, false if unassigned.
    /// </summary>
    public bool Toggle(string? identifier)
    {
        if (string.IsNullOrWhiteSpace(identifier)) { return false; }
        lock (_lock)
        {
            if (_members.Remove(identifier))
            {
                return false;
            }

            _members.Add(identifier);
            return true;
        }
    }

    public void Clear()
    {
        lock (_lock)
        {
            _members.Clear();
        }
    }

    public string[] GetSnapshot()
    {
        lock (_lock)
        {
            var result = new string[_members.Count];
            _members.CopyTo(result);
            return result;
        }
    }
}
