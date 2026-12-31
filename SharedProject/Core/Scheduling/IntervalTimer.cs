using System;

namespace ImprovedBots.Core.Scheduling;

/// <summary>
/// Game-independent interval timer. Feed it frame delta times; <see cref="Tick"/> returns true
/// when the interval has elapsed. Missed intervals are not replayed (no catch-up bursts).
/// </summary>
/// <remarks>Lives in <c>Core</c>: must not reference Barotrauma or Harmony so it can be unit-tested.</remarks>
public sealed class IntervalTimer
{
    private float _interval;
    private float _accumulated;
    private bool _wakeRequested;

    /// <param name="interval">Seconds between runs. Must be greater than zero.</param>
    /// <param name="initialDelay">Seconds before the first run, clamped to [0, interval]. 0 runs on the first tick.</param>
    public IntervalTimer(float interval, float initialDelay = 0f)
    {
        Interval = interval;
        float delay = Math.Clamp(float.IsFinite(initialDelay) ? initialDelay : 0f, 0f, interval);
        _accumulated = interval - delay;
    }

    /// <summary>Seconds between runs. Must be greater than zero.</summary>
    public float Interval
    {
        get => _interval;
        set
        {
            if (!(value > 0f) || !float.IsFinite(value))
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "Interval must be a finite value greater than zero.");
            }
            _interval = value;
        }
    }

    /// <summary>Seconds accumulated towards the next run.</summary>
    public float Accumulated => _accumulated;

    /// <summary>Makes the next <see cref="Tick"/> return true regardless of elapsed time.</summary>
    public void Wake() => _wakeRequested = true;

    /// <summary>Restarts the interval from zero and clears any pending wake.</summary>
    public void Reset()
    {
        _accumulated = 0f;
        _wakeRequested = false;
    }

    /// <summary>Advances the timer. Returns true if the task should run this tick.</summary>
    public bool Tick(float deltaTime)
    {
        if (float.IsFinite(deltaTime) && deltaTime > 0f)
        {
            _accumulated += deltaTime;
        }

        if (_wakeRequested)
        {
            _wakeRequested = false;
            _accumulated = 0f;
            return true;
        }

        if (_accumulated < _interval)
        {
            return false;
        }

        _accumulated -= _interval;
        if (_accumulated >= _interval)
        {
            // Drop backlog after long frames/hitches instead of firing repeatedly.
            _accumulated %= _interval;
        }
        return true;
    }
}
