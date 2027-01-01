using System.Xml.Linq;
using ImprovedBots.Core.Common;
using ImprovedBots.Core.Loadout;
using Barotrauma;
using Microsoft.Xna.Framework;
using System.Globalization;

namespace ImprovedBots.Loadout;

/// <summary>
/// Manages global loadout presets stored in the mod data folder, seeding defaults on first run.
/// </summary>
public static class LoadoutRegistry
{
    private static readonly object SyncRoot = new();
    private static readonly List<Core.Loadout.Loadout> Loadouts = [];
    private static bool _initialized;

    public static event Action? Changed;

    public static string StorageFilePath
    {
        get
        {
            string baseDir = Path.GetDirectoryName(SaveUtil.DefaultSaveFolder) ?? "Data";
            return ImprovedBots.Core.Common.ModDataPaths.GetImprovedBotsFile(baseDir, "loadouts.xml");
        }
    }

    public static void Init()
    {
        lock (SyncRoot)
        {
            if (_initialized) { return; }
            _initialized = true;
            LoadFromDiskOrSeedLocked();
        }
    }

    /// <summary>
    /// Reloads presets from the local <c>loadouts.xml</c> file (e.g. after disconnecting from a multiplayer server).
    /// </summary>
    public static void ReloadFromDisk()
    {
        lock (SyncRoot)
        {
            _initialized = true;
            LoadFromDiskOrSeedLocked();
        }
        Changed?.Invoke();
    }

    public static void Dispose()
    {
        lock (SyncRoot)
        {
            _initialized = false;
            Loadouts.Clear();
            Changed = null;
        }
    }

    public static IReadOnlyList<Core.Loadout.Loadout> GetAll()
    {
        lock (SyncRoot)
        {
            EnsureInitializedLocked();
            return [.. Loadouts.Select(l => l.Clone())];
        }
    }

    public static Core.Loadout.Loadout? GetById(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) { return null; }
        lock (SyncRoot)
        {
            EnsureInitializedLocked();
            return Loadouts.Find(l => string.Equals(l.Id, id, StringComparison.OrdinalIgnoreCase))?.Clone();
        }
    }

    public static bool Upsert(Core.Loadout.Loadout loadout, bool save = true, bool enforceLimits = false)
    {
        ArgumentNullException.ThrowIfNull(loadout);
        if (string.IsNullOrWhiteSpace(loadout.Id))
        {
            loadout.Id = Guid.NewGuid().ToString("N")[..8];
        }

        lock (SyncRoot)
        {
            EnsureInitializedLocked();
            var clone = loadout.Clone();
            if (enforceLimits && !SyncPayloadLimits.IsLoadoutWithinLimits(clone.Items.Count))
            {
                return false;
            }

            int index = Loadouts.FindIndex(l => string.Equals(l.Id, clone.Id, StringComparison.OrdinalIgnoreCase));
            bool replacing = index >= 0;
            if (enforceLimits && !SyncPayloadLimits.CanAcceptLoadoutCount(Loadouts.Count, replacing))
            {
                return false;
            }

            Core.Loadout.Loadout? previous = replacing ? Loadouts[index] : null;
            if (replacing)
            {
                Loadouts[index] = clone;
            }
            else
            {
                Loadouts.Add(clone);
            }

            if (enforceLimits && SyncPayloadLimits.ExceedsXmlLimit(LoadoutXmlSerializer.ToXml(Loadouts).ToString(SaveOptions.DisableFormatting)))
            {
                if (replacing)
                {
                    Loadouts[index] = previous!;
                }
                else
                {
                    Loadouts.RemoveAt(Loadouts.Count - 1);
                }
                return false;
            }

            if (save)
            {
                SaveToDiskLocked();
            }
        }

        Changed?.Invoke();
        return true;
    }

    public static bool Delete(string id, bool save = true)
    {
        if (string.IsNullOrWhiteSpace(id)) { return false; }

        bool removed;
        lock (SyncRoot)
        {
            EnsureInitializedLocked();
            int removedCount = Loadouts.RemoveAll(l => string.Equals(l.Id, id, StringComparison.OrdinalIgnoreCase));
            removed = removedCount > 0;
            if (removed && save)
            {
                SaveToDiskLocked();
            }
        }

        if (removed)
        {
            LoadoutAssignments.OnLoadoutDeleted(id);
            Changed?.Invoke();
        }
        return removed;
    }

    public static void ResetToDefaults(bool save = true)
    {
        lock (SyncRoot)
        {
            _initialized = true;
            Loadouts.Clear();
            Loadouts.AddRange(DefaultLoadouts.CreateAll());
            if (save)
            {
                SaveToDiskLocked();
            }
        }

        Changed?.Invoke();
    }

    public static bool ReplaceAll(IEnumerable<Core.Loadout.Loadout> loadouts, bool save, bool enforceLimits = false)
    {
        lock (SyncRoot)
        {
            EnsureInitializedLocked();
            var next = new List<Core.Loadout.Loadout>();
            if (loadouts != null)
            {
                foreach (var l in loadouts)
                {
                    if (l != null && !string.IsNullOrWhiteSpace(l.Id))
                    {
                        next.Add(l.Clone());
                    }
                }
            }

            if (enforceLimits)
            {
                if (next.Count > SyncPayloadLimits.MaxLoadoutCount && next.Count > Loadouts.Count)
                {
                    return false;
                }

                foreach (var loadout in next)
                {
                    if (!SyncPayloadLimits.IsLoadoutWithinLimits(loadout.Items.Count))
                    {
                        var existing = Loadouts.Find(l => string.Equals(l.Id, loadout.Id, StringComparison.OrdinalIgnoreCase));
                        if (existing == null || loadout.Items.Count > existing.Items.Count)
                        {
                            return false;
                        }
                    }
                }

                if (SyncPayloadLimits.ExceedsXmlLimit(LoadoutXmlSerializer.ToXml(next).ToString(SaveOptions.DisableFormatting)) &&
                    next.Count >= Loadouts.Count)
                {
                    return false;
                }
            }

            _initialized = true;
            Loadouts.Clear();
            Loadouts.AddRange(next);

            if (save)
            {
                SaveToDiskLocked();
            }
        }

        Changed?.Invoke();
        return true;
    }

    public static string SerializeAllToXmlString()
    {
        lock (SyncRoot)
        {
            EnsureInitializedLocked();
            return LoadoutXmlSerializer.ToXml(Loadouts).ToString(SaveOptions.DisableFormatting);
        }
    }

    public static string CreateUniqueId(string baseName)
    {
        string slug = new([.. (baseName ?? "loadout")
            .Trim()
            .ToLowerInvariant()
            .Where(c => char.IsLetterOrDigit(c) || c == '_' || c == '-')]);

        if (string.IsNullOrEmpty(slug))
        {
            slug = "loadout";
        }

        lock (SyncRoot)
        {
            EnsureInitializedLocked();
            string candidate = slug;
            int suffix = 2;
            while (Loadouts.Exists(l => string.Equals(l.Id, candidate, StringComparison.OrdinalIgnoreCase)))
            {
                candidate = string.Create(CultureInfo.InvariantCulture, $"{slug}_{suffix++}");
            }
            return candidate;
        }
    }

    private static void EnsureInitializedLocked()
    {
        if (!_initialized)
        {
            _initialized = true;
            LoadFromDiskOrSeedLocked();
        }
    }

    private static void LoadFromDiskOrSeedLocked()
    {
        Loadouts.Clear();
        string path = StorageFilePath;

        if (File.Exists(path))
        {
            try
            {
                var doc = XDocument.Load(path);
                var parsed = LoadoutXmlSerializer.FromXml(doc.Root);
                if (parsed.Count > 0)
                {
                    Loadouts.AddRange(parsed);
                    // Drop the retired Away Team dedicated loadout if an older save still has it.
                    int removedLegacy = Loadouts.RemoveAll(static l =>
                        string.Equals(l.Id, "awayteam", StringComparison.OrdinalIgnoreCase));
                    if (removedLegacy > 0)
                    {
                        SaveToDiskLocked();
                    }
                    return;
                }
            }
            catch (Exception ex)
            {
                Plugin.DebugConsole.NewMessage($"[ImprovedBots] Failed to load loadouts from '{path}': {ex.Message}", Color.Orange);
            }
        }

        Loadouts.AddRange(DefaultLoadouts.CreateAll());
        SaveToDiskLocked();
    }

    private static void SaveToDiskLocked()
    {
        string path = StorageFilePath;
        try
        {
            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrWhiteSpace(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var doc = new XDocument(
                new XDeclaration("1.0", "utf-8", "yes"),
                LoadoutXmlSerializer.ToXml(Loadouts));
            doc.Save(path);
        }
        catch (Exception ex)
        {
            Plugin.DebugConsole.NewMessage($"[ImprovedBots] Failed to save loadouts to '{path}': {ex.Message}", Color.Red);
        }
    }
}