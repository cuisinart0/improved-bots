namespace ImprovedBots.Core.Common;

/// <summary>
/// Shared multiplayer payload and registry size limits for Loadout and Auto-Build sync.
/// </summary>
public static class SyncPayloadLimits
{
    public const int MaxXmlChars = 128 * 1024;
    public const int MaxLoadoutCount = 64;
    public const int MaxLoadoutItemEntries = 128;
    public const int MaxAutoBuildEntries = 256;
    public const int MaxAutoBuildPresets = 64;

    public static bool ExceedsXmlLimit(string? xml) =>
        !string.IsNullOrEmpty(xml) && xml.Length > MaxXmlChars;

    public static bool IsLoadoutWithinLimits(int itemCount) =>
        itemCount <= MaxLoadoutItemEntries;

    public static bool CanAcceptLoadoutCount(int currentCount, bool replacingExisting) =>
        replacingExisting || currentCount < MaxLoadoutCount;

    public static bool CanAcceptAutoBuildEntryCount(int entryCount) =>
        entryCount <= MaxAutoBuildEntries;

    public static bool CanAcceptAutoBuildPresetCount(int currentCount, bool replacingExisting) =>
        replacingExisting || currentCount < MaxAutoBuildPresets;
}