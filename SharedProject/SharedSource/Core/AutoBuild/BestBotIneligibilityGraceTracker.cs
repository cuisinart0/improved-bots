using System;
using System.Collections.Generic;

namespace ImprovedBots.Core.AutoBuild;

/// <summary>
/// Remembers when the preferred (absolute-best) builder became temporarily ineligible
/// so Auto-build can wait a grace period before falling back to a weaker bot.
/// </summary>
public sealed class BestBotIneligibilityGraceTracker
{
    private sealed class Entry
    {
        public ushort BotId;
        public double SinceSeconds;
    }

    private readonly object _sync = new();
    private readonly Dictionary<string, Entry> _byPrefab = new(StringComparer.OrdinalIgnoreCase);

    public void Update(string prefabId, ushort? absoluteBestBotId, bool absoluteBestEligible, double nowSeconds)
    {
        if (string.IsNullOrWhiteSpace(prefabId)) { return; }

        lock (_sync)
        {
            if (!absoluteBestBotId.HasValue || absoluteBestEligible)
            {
                _byPrefab.Remove(prefabId);
                return;
            }

            if (!_byPrefab.TryGetValue(prefabId, out var entry) || entry.BotId != absoluteBestBotId.Value)
            {
                _byPrefab[prefabId] = new Entry
                {
                    BotId = absoluteBestBotId.Value,
                    SinceSeconds = nowSeconds
                };
            }
        }
    }

    public bool ShouldWait(
        string prefabId,
        ushort absoluteBestBotId,
        double nowSeconds,
        float graceSeconds,
        out double remainingSeconds)
    {
        remainingSeconds = 0.0;
        if (graceSeconds <= 0f || string.IsNullOrWhiteSpace(prefabId)) { return false; }

        lock (_sync)
        {
            if (!_byPrefab.TryGetValue(prefabId, out var entry) || entry.BotId != absoluteBestBotId)
            {
                return false;
            }

            double elapsed = nowSeconds - entry.SinceSeconds;
            if (elapsed >= graceSeconds)
            {
                return false;
            }

            remainingSeconds = graceSeconds - elapsed;
            return true;
        }
    }

    public void Clear(string? prefabId = null)
    {
        lock (_sync)
        {
            if (string.IsNullOrWhiteSpace(prefabId))
            {
                _byPrefab.Clear();
            }
            else
            {
                _byPrefab.Remove(prefabId);
            }
        }
    }
}
