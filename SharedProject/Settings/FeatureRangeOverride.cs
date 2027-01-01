namespace ImprovedBots.Settings;

/// <summary>
/// Shared test override for feature range sliders.
/// </summary>
public sealed class FeatureRangeOverride
{
    private float? _meters;

    public float Resolve(float liveValue, Func<float, float> clamp) =>
        clamp(_meters ?? liveValue);

    public void SetForTesting(float? meters, Func<float, float> clamp)
    {
        _meters = meters.HasValue ? clamp(meters.Value) : null;
    }

    public void Clear() => _meters = null;
}