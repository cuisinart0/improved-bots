using System;
using System.Collections.Generic;

namespace ImprovedBots.Core.Loadout;

/// <summary>
/// Tracks per-bot retry backoff for missing loadout items and deduplicates missing-item chat reports per round.
/// </summary>
public sealed class MissingItemBackoffTracker
{
    public const double DefaultBackoffSeconds = 30.0;

    private readonly Dictionary<(ushort BotId, string PrefabId), double> _backoffUntil = new();
    private readonly Dictionary<(ushort BotId, string PrefabId), int> _reportedMissingCount = new();
    private readonly Dictionary<(ushort BotId, ushort ItemId), double> _failedItemUntil = new();

    public bool IsInBackoff(ushort botId, string prefabId, double nowSeconds)
    {
        var key = (botId, Loadout.NormalizePrefabId(prefabId));
        if (!_backoffUntil.TryGetValue(key, out double until)) { return false; }
        if (nowSeconds >= until)
        {
            _backoffUntil.Remove(key);
            return false;
        }
        return true;
    }

    public bool IsItemIgnored(ushort botId, ushort itemId, double nowSeconds)
    {
        var key = (botId, itemId);
        if (!_failedItemUntil.TryGetValue(key, out double until)) { return false; }
        if (nowSeconds >= until)
        {
            _failedItemUntil.Remove(key);
            return false;
        }
        return true;
    }

    public void RecordFailedItem(ushort botId, ushort itemId, double nowSeconds, double backoffSeconds = DefaultBackoffSeconds)
    {
        _failedItemUntil[(botId, itemId)] = nowSeconds + backoffSeconds;
    }

    public void RecordMissing(ushort botId, string prefabId, double nowSeconds, double backoffSeconds = DefaultBackoffSeconds)
    {
        var key = (botId, Loadout.NormalizePrefabId(prefabId));
        _backoffUntil[key] = nowSeconds + backoffSeconds;
    }

    public void ClearEntry(ushort botId, string prefabId)
    {
        var key = (botId, Loadout.NormalizePrefabId(prefabId));
        _backoffUntil.Remove(key);
        _reportedMissingCount.Remove(key);
    }

    /// <summary>
    /// Marks a loadout entry as satisfied for a bot, clearing backoff and allowing future chat reports
    /// if the item goes missing again later in the round.
    /// </summary>
    public void MarkSatisfied(ushort botId, string prefabId)
    {
        ClearEntry(botId, prefabId);
    }

    public void ClearBot(ushort botId)
    {
        var removeBackoff = new List<(ushort, string)>();
        foreach (var key in _backoffUntil.Keys)
        {
            if (key.BotId == botId) { removeBackoff.Add(key); }
        }
        foreach (var k in removeBackoff) { _backoffUntil.Remove(k); }

        var removeReport = new List<(ushort, string)>();
        foreach (var key in _reportedMissingCount.Keys)
        {
            if (key.BotId == botId) { removeReport.Add(key); }
        }
        foreach (var k in removeReport) { _reportedMissingCount.Remove(k); }

        var removeItems = new List<(ushort, ushort)>();
        foreach (var key in _failedItemUntil.Keys)
        {
            if (key.BotId == botId) { removeItems.Add(key); }
        }
        foreach (var k in removeItems) { _failedItemUntil.Remove(k); }
    }

    public void ClearAllBackoffs()
    {
        _backoffUntil.Clear();
        _failedItemUntil.Clear();
    }

    /// <summary>
    /// Clears backoff for entries whose prefab matches any newly appeared item.
    /// </summary>
    public void ClearBackoffForMatches(IEnumerable<string> newPrefabs)
    {
        if (_backoffUntil.Count == 0) { return; }

        var prefabSet = new HashSet<string>(newPrefabs, StringComparer.OrdinalIgnoreCase);
        if (prefabSet.Count == 0) { return; }

        var toClear = new List<(ushort, string)>();
        foreach (var key in _backoffUntil.Keys)
        {
            if (prefabSet.Contains(key.PrefabId))
            {
                toClear.Add(key);
            }
        }

        foreach (var key in toClear)
        {
            _backoffUntil.Remove(key);
        }
    }

    /// <summary>
    /// Filters missing entries to those not yet reported this round (or whose missing count increased),
    /// recording them so they are not repeated unless the situation changes.
    /// </summary>
    public List<(string PrefabId, int MissingCount)> FilterAndRecordChatReport(
        ushort botId,
        IReadOnlyList<(string PrefabId, int MissingCount)> missingEntries)
    {
        var reportable = new List<(string PrefabId, int MissingCount)>();
        for (int i = 0; i < missingEntries.Count; i++)
        {
            var (prefabId, count) = missingEntries[i];
            if (count <= 0) { continue; }

            var key = (botId, Loadout.NormalizePrefabId(prefabId));
            if (_reportedMissingCount.TryGetValue(key, out int prevCount) && count <= prevCount)
            {
                continue;
            }

            _reportedMissingCount[key] = count;
            reportable.Add((key.Item2, count));
        }
        return reportable;
    }

    public void ResetRound()
    {
        _backoffUntil.Clear();
        _reportedMissingCount.Clear();
        _failedItemUntil.Clear();
    }
}
