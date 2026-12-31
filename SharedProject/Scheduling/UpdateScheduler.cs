using System;
using System.Collections.Generic;
using ImprovedBots.Core.Scheduling;
using Barotrauma;
using Microsoft.Xna.Framework;

namespace ImprovedBots.Scheduling;

/// <summary>
/// Shared interval-based update scheduler driven by a single <see cref="PluginOnPostUpdateDelegate"/> hook.
/// Features register global or per-character tasks instead of hooking Barotrauma's update loop individually.
/// </summary>
public static class UpdateScheduler
{
    private const double ErrorLogThrottleSeconds = 10.0;

    private static readonly object SyncRoot = new();
    private static readonly List<GlobalEntry> GlobalTasks = new();
    private static readonly List<CharacterEntry> CharacterTasks = new();
    private static readonly Dictionary<string, double> LastErrorLogTime = new(StringComparer.Ordinal);
    private static readonly List<ushort> PruneBuffer = new();

    private static GlobalEntry[] _globalsSnapshot = Array.Empty<GlobalEntry>();
    private static CharacterEntry[] _charactersSnapshot = Array.Empty<CharacterEntry>();
    private static bool _initialized;
    private static double _totalElapsedSeconds;

    private sealed class GlobalEntry : IDisposable
    {
        public readonly ScheduledTask Task;
        public IntervalTimer? Timer;
        public float ElapsedSinceRun;
        private bool _disposed;

        public GlobalEntry(ScheduledTask task)
        {
            Task = task;
            if (task.Interval > 0f && float.IsFinite(task.Interval))
            {
                Timer = new IntervalTimer(task.Interval, initialDelay: 0f);
            }
        }

        public void SyncInterval()
        {
            float interval = Task.Interval;
            if (interval > 0f && float.IsFinite(interval))
            {
                if (Timer == null)
                {
                    Timer = new IntervalTimer(interval, initialDelay: 0f);
                }
                else if (Math.Abs(Timer.Interval - interval) > 1e-5f)
                {
                    Timer.Interval = interval;
                }
            }
            else
            {
                Timer = null;
            }
        }

        public void Dispose()
        {
            if (_disposed) { return; }
            _disposed = true;
            lock (SyncRoot)
            {
                GlobalTasks.Remove(this);
                _globalsSnapshot = GlobalTasks.Count > 0 ? GlobalTasks.ToArray() : Array.Empty<GlobalEntry>();
            }
        }
    }

    private sealed class PerCharacterState
    {
        public readonly IntervalTimer Timer;
        public float ElapsedSinceRun;
        public int LastSeenSweep;

        public PerCharacterState(float interval, float initialDelay, int sweep)
        {
            Timer = new IntervalTimer(interval, initialDelay);
            LastSeenSweep = sweep;
        }
    }

    private sealed class CharacterEntry : IDisposable
    {
        public readonly CharacterTask Task;
        public readonly Dictionary<ushort, PerCharacterState> States = new();
        public int SweepCounter;
        public float CachedInterval;
        private bool _disposed;

        public CharacterEntry(CharacterTask task)
        {
            Task = task;
            CachedInterval = NormalizeInterval(task.Interval);
        }

        public static float NormalizeInterval(float interval) =>
            interval > 0f && float.IsFinite(interval) ? interval : 0.016f;

        public void Dispose()
        {
            if (_disposed) { return; }
            _disposed = true;
            lock (SyncRoot)
            {
                CharacterTasks.Remove(this);
                States.Clear();
                _charactersSnapshot = CharacterTasks.Count > 0 ? CharacterTasks.ToArray() : Array.Empty<CharacterEntry>();
            }
        }
    }

    /// <summary>Hooks Barotrauma's post-update delegate once for both Client and Server.</summary>
    public static void Init()
    {
        lock (SyncRoot)
        {
            if (_initialized) { return; }
            _initialized = true;
            _totalElapsedSeconds = 0.0;
        }

        Plugin.HookService.RegisterHook<PluginOnPostUpdateDelegate>(OnUpdate);
    }

    /// <summary>Deregisters the update hook and clears all registered tasks and error state.</summary>
    public static void Dispose()
    {
        bool wasInitialized;
        lock (SyncRoot)
        {
            wasInitialized = _initialized;
            _initialized = false;
            GlobalTasks.Clear();
            _globalsSnapshot = Array.Empty<GlobalEntry>();
            foreach (var entry in CharacterTasks)
            {
                entry.States.Clear();
            }
            CharacterTasks.Clear();
            _charactersSnapshot = Array.Empty<CharacterEntry>();
            LastErrorLogTime.Clear();
        }

        if (wasInitialized)
        {
            try
            {
                Plugin.HookService.DeregisterHook<PluginOnPostUpdateDelegate>(OnUpdate);
            }
            catch
            {
                // Ignore if already deregistered during plugin shutdown.
            }
        }
    }

    /// <summary>Registers a global scheduled task and returns a handle that unregisters it when disposed.</summary>
    public static IDisposable Register(ScheduledTask task)
    {
        ArgumentNullException.ThrowIfNull(task);
        if (string.IsNullOrWhiteSpace(task.Id))
        {
            throw new ArgumentException("Task Id cannot be null or whitespace.", nameof(task));
        }

        var entry = new GlobalEntry(task);
        lock (SyncRoot)
        {
            GlobalTasks.RemoveAll(e => string.Equals(e.Task.Id, task.Id, StringComparison.Ordinal));
            GlobalTasks.Add(entry);
            _globalsSnapshot = GlobalTasks.ToArray();
        }
        return entry;
    }

    /// <summary>Registers a per-character staggered task and returns a handle that unregisters it when disposed.</summary>
    public static IDisposable RegisterPerCharacter(CharacterTask task)
    {
        ArgumentNullException.ThrowIfNull(task);
        if (string.IsNullOrWhiteSpace(task.Id))
        {
            throw new ArgumentException("Task Id cannot be null or whitespace.", nameof(task));
        }

        var entry = new CharacterEntry(task);
        lock (SyncRoot)
        {
            CharacterTasks.RemoveAll(e => string.Equals(e.Task.Id, task.Id, StringComparison.Ordinal));
            CharacterTasks.Add(entry);
            _charactersSnapshot = CharacterTasks.ToArray();
        }
        return entry;
    }

    /// <summary>Wakes all timers matching <paramref name="id"/> so they execute on the next eligible update tick.</summary>
    public static void Wake(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) { return; }

        lock (SyncRoot)
        {
            foreach (var entry in GlobalTasks)
            {
                if (string.Equals(entry.Task.Id, id, StringComparison.Ordinal))
                {
                    entry.Timer?.Wake();
                }
            }

            foreach (var entry in CharacterTasks)
            {
                if (string.Equals(entry.Task.Id, id, StringComparison.Ordinal))
                {
                    foreach (var state in entry.States.Values)
                    {
                        state.Timer.Wake();
                    }
                }
            }
        }
    }

    /// <summary>Wakes a per-character task for a specific <paramref name="character"/> on the next eligible tick.</summary>
    public static void Wake(string id, Character? character)
    {
        if (string.IsNullOrWhiteSpace(id) || character == null || character.Removed) { return; }

        lock (SyncRoot)
        {
            foreach (var entry in CharacterTasks)
            {
                if (!string.Equals(entry.Task.Id, id, StringComparison.Ordinal)) { continue; }
                if (entry.States.TryGetValue(character.ID, out var state))
                {
                    state.Timer.Wake();
                }
                else
                {
                    float interval = CharacterEntry.NormalizeInterval(entry.Task.Interval);
                    var created = new PerCharacterState(interval, initialDelay: 0f, entry.SweepCounter);
                    created.Timer.Wake();
                    entry.States[character.ID] = created;
                }
            }
        }
    }

    /// <summary>
    /// Temporarily overrides the <c>Interval</c> of all registered tasks matching <paramref name="id"/>
    /// and returns a handle that restores their previous intervals when disposed.
    /// </summary>
    public static IDisposable OverrideInterval(string id, float interval)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            throw new ArgumentException("Task Id cannot be null or whitespace.", nameof(id));
        }

        var prevGlobal = new List<(GlobalEntry Entry, float Interval)>();
        var prevCharacter = new List<(CharacterEntry Entry, float Interval)>();

        lock (SyncRoot)
        {
            foreach (var entry in GlobalTasks)
            {
                if (!string.Equals(entry.Task.Id, id, StringComparison.Ordinal)) { continue; }
                prevGlobal.Add((entry, entry.Task.Interval));
                entry.Task.Interval = interval;
                entry.SyncInterval();
            }

            foreach (var entry in CharacterTasks)
            {
                if (!string.Equals(entry.Task.Id, id, StringComparison.Ordinal)) { continue; }
                prevCharacter.Add((entry, entry.Task.Interval));
                entry.Task.Interval = interval;
                float normalized = CharacterEntry.NormalizeInterval(interval);
                entry.CachedInterval = normalized;
                foreach (var state in entry.States.Values)
                {
                    state.Timer.Interval = normalized;
                }
            }
        }

        return new IntervalOverrideHandle(prevGlobal, prevCharacter);
    }

    private sealed class IntervalOverrideHandle : IDisposable
    {
        private readonly List<(GlobalEntry Entry, float Interval)> _global;
        private readonly List<(CharacterEntry Entry, float Interval)> _character;
        private bool _disposed;

        public IntervalOverrideHandle(
            List<(GlobalEntry Entry, float Interval)> global,
            List<(CharacterEntry Entry, float Interval)> character)
        {
            _global = global;
            _character = character;
        }

        public void Dispose()
        {
            if (_disposed) { return; }
            _disposed = true;

            lock (SyncRoot)
            {
                for (int i = 0; i < _global.Count; i++)
                {
                    var (entry, prev) = _global[i];
                    entry.Task.Interval = prev;
                    entry.SyncInterval();
                }

                for (int i = 0; i < _character.Count; i++)
                {
                    var (entry, prev) = _character[i];
                    entry.Task.Interval = prev;
                    float normalized = CharacterEntry.NormalizeInterval(prev);
                    entry.CachedInterval = normalized;
                    foreach (var state in entry.States.Values)
                    {
                        state.Timer.Interval = normalized;
                    }
                }
            }
        }
    }

    private static void OnUpdate(float deltaTime)
    {
        if (!float.IsFinite(deltaTime) || deltaTime < 0f)
        {
            deltaTime = 0f;
        }

        GlobalEntry[] globalsSnapshot;
        CharacterEntry[] charactersSnapshot;

        lock (SyncRoot)
        {
            if (!_initialized) { return; }
            _totalElapsedSeconds += deltaTime;
            globalsSnapshot = _globalsSnapshot;
            charactersSnapshot = _charactersSnapshot;
        }

        foreach (var entry in globalsSnapshot)
        {
            RunGlobalEntry(entry, deltaTime);
        }

        foreach (var entry in charactersSnapshot)
        {
            RunCharacterEntry(entry, deltaTime);
        }
    }

    private static void RunGlobalEntry(GlobalEntry entry, float deltaTime)
    {
        if (!IsScopeActive(entry.Task.Scope)) { return; }

        entry.SyncInterval();
        entry.ElapsedSinceRun += deltaTime;

        bool shouldRun = entry.Timer == null || entry.Timer.Tick(deltaTime);
        if (!shouldRun) { return; }

        float elapsed = entry.ElapsedSinceRun;
        entry.ElapsedSinceRun = 0f;

        try
        {
            entry.Task.Run(elapsed);
        }
        catch (Exception ex)
        {
            LogTaskError(entry.Task.Id, ex);
        }
    }

    private static void RunCharacterEntry(CharacterEntry entry, float deltaTime)
    {
        if (!IsScopeActive(entry.Task.Scope)) { return; }

        float interval = CharacterEntry.NormalizeInterval(entry.Task.Interval);
        if (Math.Abs(entry.CachedInterval - interval) > 1e-5f)
        {
            entry.CachedInterval = interval;
            foreach (var state in entry.States.Values)
            {
                state.Timer.Interval = interval;
            }
        }

        entry.SweepCounter++;
        int sweep = entry.SweepCounter;
        var characters = Character.CharacterList;

        for (int i = 0; i < characters.Count; i++)
        {
            var character = characters[i];
            if (character == null || character.Removed) { continue; }
            if (entry.Task.Filter != null && !entry.Task.Filter(character))
            {
                entry.States.Remove(character.ID);
                continue;
            }

            if (!entry.States.TryGetValue(character.ID, out var state))
            {
                float phaseDelay = Stagger.PhaseOffset(character.ID, interval);
                state = new PerCharacterState(interval, phaseDelay, sweep);
                entry.States[character.ID] = state;
            }
            else
            {
                state.LastSeenSweep = sweep;
            }

            state.ElapsedSinceRun += deltaTime;
            if (!state.Timer.Tick(deltaTime)) { continue; }

            float elapsed = state.ElapsedSinceRun;
            state.ElapsedSinceRun = 0f;

            try
            {
                entry.Task.Run(character, elapsed);
            }
            catch (Exception ex)
            {
                LogTaskError($"{entry.Task.Id}[{character.ID}]", ex);
            }
        }

        // Periodically prune stale character IDs no longer in CharacterList.
        if (sweep % 60 == 0 && entry.States.Count > 0)
        {
            PruneBuffer.Clear();
            foreach (var kvp in entry.States)
            {
                if (kvp.Value.LastSeenSweep != sweep)
                {
                    PruneBuffer.Add(kvp.Key);
                }
            }
            for (int i = 0; i < PruneBuffer.Count; i++)
            {
                entry.States.Remove(PruneBuffer[i]);
            }
        }
    }

    internal static bool IsInRoundAuthority(bool allowPaused = false) =>
        IsScopeActive(TaskScope.Authority) &&
        GameMain.GameSession?.IsRunning == true &&
        (allowPaused || !IsGamePaused());

    internal static bool IsScopeActive(TaskScope scope)
    {
        if (scope == TaskScope.Always) { return true; }

        if ((scope & TaskScope.ClientOnly) != TaskScope.Always)
        {
#if SERVER
            return false;
#endif
        }

        if ((scope & TaskScope.Authority) != TaskScope.Always)
        {
#if CLIENT
            if (!GameMain.IsSingleplayer) { return false; }
#endif
        }

        if ((scope & TaskScope.InRound) != TaskScope.Always)
        {
            if (GameMain.GameSession?.IsRunning != true) { return false; }
            if (IsGamePaused()) { return false; }
        }

        return true;
    }

    private static bool IsGamePaused()
    {
#if CLIENT
        if (GameMain.Instance?.Paused == true) { return true; }
#endif
        return GameMain.GameSession?.GameMode?.Paused == true;
    }

    private static void LogTaskError(string taskKey, Exception ex)
    {
        double now = _totalElapsedSeconds;
        if (LastErrorLogTime.TryGetValue(taskKey, out double last) && (now - last) < ErrorLogThrottleSeconds)
        {
            return;
        }
        LastErrorLogTime[taskKey] = now;
        Plugin.DebugConsole.NewMessage($"[ImprovedBots] Scheduled task '{taskKey}' failed: {ex.Message}", Color.Red);
    }
}
