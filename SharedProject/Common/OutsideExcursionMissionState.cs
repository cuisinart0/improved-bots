using Barotrauma;

namespace ImprovedBots.Common;

/// <summary>
/// Shared active-mission, tracked-item, and returning-state bookkeeping for toggleable outside excursions.
/// </summary>
public sealed class OutsideExcursionMissionState<TObjective>
    where TObjective : class
{
    private readonly object _lock = new();
    private readonly Dictionary<ushort, TObjective> _activeMissions = [];
    private readonly HashSet<ushort> _activeBotIds = [];
    private readonly HashSet<ushort> _trackedItemIds = [];

    public object SyncRoot => _lock;

    public int ActiveBotCount
    {
        get
        {
            lock (_lock)
            {
                return _activeBotIds.Count;
            }
        }
    }

    public int TrackedItemCount
    {
        get
        {
            lock (_lock)
            {
                return _trackedItemIds.Count;
            }
        }
    }

    public bool IsBotActive(ushort botId)
    {
        lock (_lock)
        {
            return _activeBotIds.Contains(botId);
        }
    }

    public bool TryGetObjective(ushort botId, out TObjective? objective)
    {
        lock (_lock)
        {
            return _activeMissions.TryGetValue(botId, out objective);
        }
    }

    public bool IsTrackedItem(ushort itemId)
    {
        lock (_lock)
        {
            return _trackedItemIds.Contains(itemId);
        }
    }

    public bool RegisterTrackedItem(ushort itemId)
    {
        lock (_lock)
        {
            return _trackedItemIds.Add(itemId);
        }
    }

    public bool UnregisterTrackedItem(ushort itemId)
    {
        lock (_lock)
        {
            return _trackedItemIds.Remove(itemId);
        }
    }

    public void AddMission(ushort botId, TObjective objective)
    {
        lock (_lock)
        {
            _activeMissions[botId] = objective;
            _activeBotIds.Add(botId);
        }
    }

    public bool RemoveMission(ushort botId, IEnumerable<ushort>? missionItemIds)
    {
        lock (_lock)
        {
            bool removed = _activeMissions.Remove(botId);
            _activeBotIds.Remove(botId);
            if (missionItemIds != null)
            {
                foreach (ushort id in missionItemIds)
                {
                    _trackedItemIds.Remove(id);
                }
            }
            return removed;
        }
    }

    public IReadOnlyCollection<ushort> GetActiveBotIdsSnapshot()
    {
        lock (_lock)
        {
            return [.. _activeBotIds];
        }
    }

    public IReadOnlyCollection<(ushort BotId, bool IsReturning, bool IsOutside)> GetActiveBotStatesSnapshot(
        Func<TObjective, bool> isReturning,
        Func<TObjective, bool> isOutside)
    {
        lock (_lock)
        {
            if (_activeMissions.Count == 0)
            {
                return [];
            }

            var result = new (ushort BotId, bool IsReturning, bool IsOutside)[_activeMissions.Count];
            int idx = 0;
            foreach (var kvp in _activeMissions)
            {
                result[idx++] = (kvp.Key, isReturning(kvp.Value), isOutside(kvp.Value));
            }
            return result;
        }
    }

    public IReadOnlyCollection<ushort> GetTrackedItemIdsSnapshot()
    {
        lock (_lock)
        {
            return [.. _trackedItemIds];
        }
    }

    public Character? FindBotByCharacterKey(int charKey, Func<TObjective, Character?> getCharacter)
    {
        lock (_lock)
        {
            foreach (var obj in _activeMissions.Values)
            {
                Character? character = getCharacter(obj);
                if (character?.Info != null &&
                    CrewHelpers.GetCharacterKey(character.Info) == charKey)
                {
                    return character;
                }
            }
        }

        return null;
    }

    public void Clear()
    {
        lock (_lock)
        {
            _activeMissions.Clear();
            _activeBotIds.Clear();
            _trackedItemIds.Clear();
        }
    }
}