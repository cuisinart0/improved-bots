using System.Xml.Linq;
using ImprovedBots.Core.AutoBuild;
using ImprovedBots.Core.Common;
using Barotrauma;
using Microsoft.Xna.Framework;
using System.Globalization;

namespace ImprovedBots.AutoBuild;

/// <summary>
/// Manages global named Auto-build presets in <c>ModData/ImprovedBots/autobuild_presets.xml</c>
/// and the campaign-saved active Auto-build configuration.
/// </summary>
public static class AutoBuildRegistry
{
    private static readonly object SyncRoot = new();
    private static readonly List<AutoBuildPreset> Presets = [];
    private static AutoBuildConfig _activeConfig = new();
    private static bool _initialized;

    public static event Action? ConfigChanged;
    public static event Action? PresetsChanged;

    public static string PresetsFilePath
    {
        get
        {
            string baseDir = Path.GetDirectoryName(SaveUtil.DefaultSaveFolder) ?? "Data";
            return ImprovedBots.Core.Common.ModDataPaths.GetImprovedBotsFile(baseDir, "autobuild_presets.xml");
        }
    }

    public static void Init()
    {
        lock (SyncRoot)
        {
            if (_initialized) { return; }
            _initialized = true;
            LoadPresetsFromDiskLocked();
            _activeConfig = new AutoBuildConfig();
        }

        Plugin.HookService.RegisterHook<PluginCampaignLoadDelegate>(OnCampaignLoad);
        Plugin.HookService.RegisterHook<PluginCampaignSaveDelegate>(OnCampaignSave);
    }

    public static void Dispose()
    {
        if (_initialized)
        {
            try
            {
                Plugin.HookService.DeregisterHook<PluginCampaignLoadDelegate>(OnCampaignLoad);
                Plugin.HookService.DeregisterHook<PluginCampaignSaveDelegate>(OnCampaignSave);
            }
            catch
            {
                // Ignore during shutdown.
            }
        }

        lock (SyncRoot)
        {
            _initialized = false;
            Presets.Clear();
            _activeConfig = new AutoBuildConfig();
        }

        ConfigChanged = null;
        PresetsChanged = null;
    }

    public static void ReloadPresetsFromDisk()
    {
        lock (SyncRoot)
        {
            _initialized = true;
            LoadPresetsFromDiskLocked();
        }
        PresetsChanged?.Invoke();
    }

    public static void ResetActiveConfig()
    {
        lock (SyncRoot)
        {
            _activeConfig = new AutoBuildConfig();
        }
        ConfigChanged?.Invoke();
    }

    public static bool HasEntries()
    {
        lock (SyncRoot)
        {
            EnsureInitializedLocked();
            return _activeConfig.Entries.Count > 0;
        }
    }

    public static AutoBuildConfig GetConfig()
    {
        lock (SyncRoot)
        {
            EnsureInitializedLocked();
            return _activeConfig.Clone();
        }
    }

    public static bool SetConfig(AutoBuildConfig config, bool enforceLimits = false)
    {
        ArgumentNullException.ThrowIfNull(config);
        lock (SyncRoot)
        {
            EnsureInitializedLocked();
            var clone = config.Clone();
            if (enforceLimits &&
                clone.Entries.Count > SyncPayloadLimits.MaxAutoBuildEntries &&
                clone.Entries.Count > _activeConfig.Entries.Count)
            {
                return false;
            }

            if (enforceLimits &&
                SyncPayloadLimits.ExceedsXmlLimit(AutoBuildXmlSerializer.ConfigToXml(clone).ToString(SaveOptions.DisableFormatting)) &&
                clone.Entries.Count >= _activeConfig.Entries.Count)
            {
                return false;
            }

            _activeConfig = clone;
        }
        ConfigChanged?.Invoke();
        return true;
    }

    public static IReadOnlyList<AutoBuildPreset> GetPresets()
    {
        lock (SyncRoot)
        {
            EnsureInitializedLocked();
            return [.. Presets.Select(p => p.Clone())];
        }
    }

    public static AutoBuildPreset? GetPresetById(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) { return null; }
        lock (SyncRoot)
        {
            EnsureInitializedLocked();
            return Presets.Find(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase))?.Clone();
        }
    }

    public static bool UpsertPreset(AutoBuildPreset preset, bool save = true, bool enforceLimits = false)
    {
        ArgumentNullException.ThrowIfNull(preset);
        if (string.IsNullOrWhiteSpace(preset.Id))
        {
            preset.Id = CreateUniquePresetId(preset.Name);
        }

        lock (SyncRoot)
        {
            EnsureInitializedLocked();
            var clone = preset.Clone();
            int index = Presets.FindIndex(p => string.Equals(p.Id, clone.Id, StringComparison.OrdinalIgnoreCase));
            bool replacing = index >= 0;
            if (enforceLimits)
            {
                if (!SyncPayloadLimits.CanAcceptAutoBuildPresetCount(Presets.Count, replacing))
                {
                    return false;
                }

                if (clone.Entries.Count > SyncPayloadLimits.MaxAutoBuildEntries &&
                    (!replacing || clone.Entries.Count > Presets[index].Entries.Count))
                {
                    return false;
                }
            }

            AutoBuildPreset? previous = replacing ? Presets[index] : null;
            if (replacing)
            {
                Presets[index] = clone;
            }
            else
            {
                Presets.Add(clone);
            }

            if (enforceLimits &&
                SyncPayloadLimits.ExceedsXmlLimit(AutoBuildXmlSerializer.PresetsToXml(Presets).ToString(SaveOptions.DisableFormatting)))
            {
                if (replacing)
                {
                    Presets[index] = previous!;
                }
                else
                {
                    Presets.RemoveAt(Presets.Count - 1);
                }
                return false;
            }

            if (save)
            {
                SavePresetsToDiskLocked();
            }
        }

        PresetsChanged?.Invoke();
        return true;
    }

    public static bool DeletePreset(string id, bool save = true)
    {
        if (string.IsNullOrWhiteSpace(id)) { return false; }

        bool removed;
        lock (SyncRoot)
        {
            EnsureInitializedLocked();
            removed = Presets.RemoveAll(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase)) > 0;
            if (removed && save)
            {
                SavePresetsToDiskLocked();
            }
        }

        if (removed)
        {
            PresetsChanged?.Invoke();
        }
        return removed;
    }

    public static bool ReplaceAllPresets(IEnumerable<AutoBuildPreset> presets, bool save, bool enforceLimits = false)
    {
        lock (SyncRoot)
        {
            EnsureInitializedLocked();
            var next = new List<AutoBuildPreset>();
            if (presets != null)
            {
                foreach (var p in presets)
                {
                    if (p != null && !string.IsNullOrWhiteSpace(p.Id))
                    {
                        next.Add(p.Clone());
                    }
                }
            }

            if (enforceLimits &&
                next.Count > SyncPayloadLimits.MaxAutoBuildPresets &&
                next.Count > Presets.Count)
            {
                return false;
            }

            if (enforceLimits &&
                SyncPayloadLimits.ExceedsXmlLimit(AutoBuildXmlSerializer.PresetsToXml(next).ToString(SaveOptions.DisableFormatting)) &&
                next.Count >= Presets.Count)
            {
                return false;
            }

            _initialized = true;
            Presets.Clear();
            Presets.AddRange(next);

            if (save)
            {
                SavePresetsToDiskLocked();
            }
        }

        PresetsChanged?.Invoke();
        return true;
    }

    public static bool LoadPresetIntoActive(string presetId)
    {
        AutoBuildConfig? loaded = null;
        lock (SyncRoot)
        {
            EnsureInitializedLocked();
            var preset = Presets.Find(p => string.Equals(p.Id, presetId, StringComparison.OrdinalIgnoreCase));
            if (preset == null) { return false; }

            loaded = preset.ToConfig(enabled: _activeConfig.Enabled);
            _activeConfig = loaded;
        }

        ConfigChanged?.Invoke();
        return true;
    }

    public static string CreateUniquePresetId(string baseName)
    {
        string slug = new([.. (baseName ?? "preset")
            .Trim()
            .ToLowerInvariant()
            .Where(c => char.IsLetterOrDigit(c) || c == '_' || c == '-')]);

        if (string.IsNullOrEmpty(slug))
        {
            slug = "preset";
        }

        lock (SyncRoot)
        {
            EnsureInitializedLocked();
            string candidate = slug;
            int suffix = 2;
            while (Presets.Exists(p => string.Equals(p.Id, candidate, StringComparison.OrdinalIgnoreCase)))
            {
                candidate = string.Create(CultureInfo.InvariantCulture, $"{slug}_{suffix++}");
            }
            return candidate;
        }
    }

    public static string SerializeConfigToXmlString()
    {
        lock (SyncRoot)
        {
            EnsureInitializedLocked();
            return AutoBuildXmlSerializer.ConfigToXml(_activeConfig).ToString(SaveOptions.DisableFormatting);
        }
    }

    public static string SerializePresetsToXmlString()
    {
        lock (SyncRoot)
        {
            EnsureInitializedLocked();
            return AutoBuildXmlSerializer.PresetsToXml(Presets).ToString(SaveOptions.DisableFormatting);
        }
    }

    private static void OnCampaignLoad(CampaignMode mode, Option<XElement> loadElement, CampaignSettings settings)
    {
#if CLIENT
        if (!GameMain.IsSingleplayer) { return; }
#endif
        XElement? root = loadElement.TryUnwrap(out var el) ? el : null;
        var configEl = root?.Element(AutoBuildXmlSerializer.ConfigElementName);
        var loaded = configEl != null
            ? AutoBuildXmlSerializer.ConfigFromXml(configEl)
            : new AutoBuildConfig();

        SetConfig(loaded);
#if SERVER
        AutoBuildNetworking.BroadcastSyncAll();
#endif
    }

    private static void OnCampaignSave(CampaignMode mode, XElement save)
    {
#if CLIENT
        if (!GameMain.IsSingleplayer) { return; }
#endif
        save.Elements(AutoBuildXmlSerializer.ConfigElementName).Remove();
        AutoBuildConfig snapshot = GetConfig();
        if (snapshot.Entries.Count > 0 || !snapshot.Enabled || snapshot.QualityThresholdPercent != AutoBuildConfig.DefaultQualityThresholdPercent)
        {
            save.Add(AutoBuildXmlSerializer.ConfigToXml(snapshot));
        }
    }

    private static void EnsureInitializedLocked()
    {
        if (!_initialized)
        {
            _initialized = true;
            LoadPresetsFromDiskLocked();
        }
    }

    private static void LoadPresetsFromDiskLocked()
    {
        Presets.Clear();
        string path = PresetsFilePath;
        if (!File.Exists(path)) { return; }

        try
        {
            var doc = XDocument.Load(path);
            Presets.AddRange(AutoBuildXmlSerializer.PresetsFromXml(doc.Root));
        }
        catch (Exception ex)
        {
            Plugin.DebugConsole.NewMessage($"[ImprovedBots] Failed to load auto-build presets from '{path}': {ex.Message}", Color.Orange);
        }
    }

    private static void SavePresetsToDiskLocked()
    {
        string path = PresetsFilePath;
        try
        {
            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrWhiteSpace(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var doc = new XDocument(
                new XDeclaration("1.0", "utf-8", "yes"),
                AutoBuildXmlSerializer.PresetsToXml(Presets));
            doc.Save(path);
        }
        catch (Exception ex)
        {
            Plugin.DebugConsole.NewMessage($"[ImprovedBots] Failed to save auto-build presets to '{path}': {ex.Message}", Color.Red);
        }
    }
}