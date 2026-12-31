using System;

namespace ImprovedBots.Core.Scheduling;

/// <summary>
/// Spreads per-entity work across an interval so many entities on the same interval
/// don't all run on the same frame.
/// </summary>
/// <remarks>Lives in <c>Core</c>: must not reference Barotrauma or Harmony so it can be unit-tested.</remarks>
public static class Stagger
{
    private const double GoldenRatioConjugate = 0.6180339887498949;

    /// <summary>
    /// Deterministic phase offset in [0, interval) for a key (e.g. a character ID).
    /// Uses the golden-ratio sequence, which spreads consecutive keys evenly.
    /// </summary>
    public static float PhaseOffset(uint key, float interval)
    {
        if (!(interval > 0f) || !float.IsFinite(interval))
        {
            throw new ArgumentOutOfRangeException(nameof(interval), interval, "Interval must be a finite value greater than zero.");
        }

        double fraction = key * GoldenRatioConjugate % 1.0;
        float offset = (float)(fraction * interval);
        // Guard against float rounding producing exactly 'interval'.
        return offset >= interval ? 0f : offset;
    }
}
