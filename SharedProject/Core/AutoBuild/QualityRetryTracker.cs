using System;
using System.Collections.Generic;

namespace ImprovedBots.Core.AutoBuild;

/// <summary>
/// Tracks consecutive failed quality-upgrade rolls per storage item and enforces a cooldown
/// so failed re-rolls do not drain all materials.
/// </summary>
public sealed class QualityRetryTracker
{
    public const int MaxConsecutiveFailures = 5;
    public const double CooldownSeconds = 120.0;

    private sealed class Entry
    {
        public int ConsecutiveFailures;
        public double CooldownUntil;
        public int BotCapabilitySignature;
    }

    private readonly object _sync = new();
    private readonly Dictionary<ushort, Entry> _byItem = new();

    public void RecordFailure(ushort targetItemId, int botCapabilitySignature, double nowSeconds)
    {
        lock (_sync)
        {
            if (!_byItem.TryGetValue(targetItemId, out var entry) ||
                entry.BotCapabilitySignature != botCapabilitySignature ||
                (entry.CooldownUntil > 0.0 && entry.CooldownUntil <= nowSeconds))
            {
                entry = new Entry
                {
                    ConsecutiveFailures = 1,
                    CooldownUntil = 0.0,
                    BotCapabilitySignature = botCapabilitySignature
                };
                _byItem[targetItemId] = entry;
            }
            else
            {
                entry.ConsecutiveFailures++;
            }

            if (entry.ConsecutiveFailures >= MaxConsecutiveFailures)
            {
                entry.CooldownUntil = nowSeconds + CooldownSeconds;
            }
        }
    }

    public void RecordSuccess(ushort targetItemId)
    {
        lock (_sync)
        {
            _byItem.Remove(targetItemId);
        }
    }

    public bool IsOnCooldown(
        ushort targetItemId,
        int botCapabilitySignature,
        double nowSeconds,
        out double remainingSeconds)
    {
        lock (_sync)
        {
            if (!_byItem.TryGetValue(targetItemId, out var entry))
            {
                remainingSeconds = 0.0;
                return false;
            }

            if (entry.BotCapabilitySignature != botCapabilitySignature)
            {
                _byItem.Remove(targetItemId);
                remainingSeconds = 0.0;
                return false;
            }

            if (entry.CooldownUntil > nowSeconds)
            {
                remainingSeconds = entry.CooldownUntil - nowSeconds;
                return true;
            }

            if (entry.CooldownUntil > 0.0 && entry.CooldownUntil <= nowSeconds)
            {
                _byItem.Remove(targetItemId);
            }

            remainingSeconds = 0.0;
            return false;
        }
    }

    public void ClearAll()
    {
        lock (_sync)
        {
            _byItem.Clear();
        }
    }
}
