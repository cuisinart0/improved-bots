namespace ImprovedBots.Core.Common;

/// <summary>
/// Shared ModData/ImprovedBots file path helper for preset registries.
/// </summary>
public static class ModDataPaths
{
    public static string GetImprovedBotsFile(string baseDir, string fileName) =>
        Path.Combine(baseDir, "ModData", "ImprovedBots", fileName);
}