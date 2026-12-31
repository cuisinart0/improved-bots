using Barotrauma;

namespace ImprovedBots;

/// <summary>
/// Thin wrapper around Barotrauma's <see cref="TextManager"/> for ImprovedBots localization keys.
/// </summary>
internal static class Localization
{
    /// <summary>
    /// Retrieves a localized string for <paramref name="key"/> from loaded TextPacks,
    /// falling back to <paramref name="fallback"/> (or the key itself) if empty.
    /// </summary>
    public static string Get(string key, string? fallback = null)
    {
        var value = TextManager.Get(key).Value;
        return string.IsNullOrEmpty(value) ? (fallback ?? key) : value;
    }

    /// <summary>
    /// Retrieves a localized <see cref="LocalizedString"/> with optional format variables.
    /// </summary>
    public static LocalizedString GetFormatted(string key, params (string Tag, string Value)[] variables)
    {
        return variables.Length > 0
            ? TextManager.GetWithVariables(key, variables)
            : TextManager.Get(key);
    }
}
