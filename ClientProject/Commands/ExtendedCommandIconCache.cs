using Barotrauma;
using ImprovedBots.Commands;

namespace ImprovedBots.Client.Commands;

/// <summary>
/// Loads and caches <see cref="Sprite"/> instances for <see cref="ExtendedCommandIcon"/> descriptors.
/// Cached sprites keep the default (top-left) origin so radial <c>CreateNodeIcon</c> layout stays correct;
/// callers that need a centered draw (e.g. inventory side-icons) pass an explicit origin to <c>Sprite.Draw</c>.
/// </summary>
internal static class ExtendedCommandIconCache
{
    private static readonly Dictionary<ExtendedCommandIcon, Sprite?> Cache = new();
    private static string? _modRootDir;

    public static Sprite? GetSprite(ExtendedCommandIcon icon)
    {
        if (string.IsNullOrWhiteSpace(icon.RelativePath)) { return null; }

        if (Cache.TryGetValue(icon, out var cached))
        {
            return cached;
        }

        var path = icon.IsVanillaPath ? icon.RelativePath : ResolveModPath(icon.RelativePath);
        if (string.IsNullOrWhiteSpace(path))
        {
            Cache[icon] = null;
            return null;
        }

        try
        {
            var sprite = new Sprite(path, icon.SourceRect);
            Cache[icon] = sprite;
            return sprite;
        }
        catch (Exception ex)
        {
            Plugin.DebugConsole.NewMessage($"[ImprovedBots] Failed to load command icon '{path}': {ex.Message}", Microsoft.Xna.Framework.Color.Orange);
            Cache[icon] = null;
            return null;
        }
    }

    public static void Clear()
    {
        foreach (var sprite in Cache.Values)
        {
            if (sprite == null) { continue; }
            try
            {
                sprite.Remove();
            }
            catch
            {
                // Ignore cleanup errors during plugin unload.
            }
        }
        Cache.Clear();
        _modRootDir = null;
    }

    private static string ResolveModPath(string relativePath)
    {
        var root = GetModRootDir();
        return string.IsNullOrWhiteSpace(root)
            ? relativePath
            : Path.Combine(root, relativePath);
    }

    private static string GetModRootDir()
    {
        if (!string.IsNullOrEmpty(_modRootDir)) { return _modRootDir; }

        // 1. Exact match by our UI icon asset inside any enabled mod package (works for any fork/debug mod name and MemoryStream hot-reload).
        var pkg = ContentPackageManager.EnabledPackages.Regular
            .FirstOrDefault(p =>
                !string.IsNullOrWhiteSpace(p.Dir) &&
                File.Exists(Path.Combine(p.Dir, "Content", "UI", "ExtendedCommandIcons.png")));

        // 2. Fallback: match by mod package name.
        pkg ??= ContentPackageManager.EnabledPackages.Regular
            .FirstOrDefault(p =>
                !string.IsNullOrWhiteSpace(p.Dir) &&
                (string.Equals(p.Name, "ImprovedBots", StringComparison.OrdinalIgnoreCase) ||
                 p.Name.Contains("ImprovedBots", StringComparison.OrdinalIgnoreCase)));

        if (pkg != null && !string.IsNullOrWhiteSpace(pkg.Dir))
        {
            _modRootDir = pkg.Dir;
            return _modRootDir;
        }

        var assemblyDir = Path.GetDirectoryName(typeof(Plugin).Assembly.Location);
        if (!string.IsNullOrWhiteSpace(assemblyDir))
        {
            // Assemblies deploy to <ModDir>/<Platform>/<Target>/ImprovedBotsClient.dll
            _modRootDir = Path.GetFullPath(Path.Combine(assemblyDir, "..", ".."));
            return _modRootDir;
        }

        return string.Empty;
    }
}
