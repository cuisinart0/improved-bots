#if DEBUG
using System.Diagnostics;
using System.Text;
using ImprovedBots.AutoBuild;
using ImprovedBots.Loadout;
using ImprovedBots.Scheduling;
using Barotrauma;
using Microsoft.Xna.Framework;
using System.Globalization;

namespace ImprovedBots.Testing;

/// <summary>
/// Runs <see cref="GameTest"/> coroutines one at a time. <see cref="Update"/> must be called
/// every frame on the main thread (DebugBridge does this from its GameMain.Update postfix).
/// </summary>
internal static class GameTestRunner
{
    private const float TestScanIntervalSeconds = 0.5f;

    private static readonly Queue<GameTest> Pending = new();
    private static readonly List<GameTestResult> Results = [];
    private static readonly List<IDisposable> ActiveIntervalOverrides = [];
    private static TaskCompletionSource<GameTestReport>? _completion;
    private static Stopwatch? _runStopwatch;

    private static GameTest? _current;
    private static GameTestContext? _context;
    private static IEnumerator<GameTestWait?>? _enumerator;
    private static GameTestWait? _wait;
    private static Stopwatch? _testStopwatch;
    private static int _totalCount;
    private static int _currentIndex;
    private static StreamWriter? _logWriter;

    public static bool IsRunning => _completion != null;
    public static GameTestReport? LastReport { get; private set; }

    /// <summary>Main thread only. The active run's completion task, or null when idle.</summary>
    public static Task<GameTestReport>? CurrentRun => _completion?.Task;

    /// <summary>Main thread only. Live progress of the active run, or null when idle.</summary>
    public static object? GetProgress() => _completion == null ? null : new
    {
        total = _totalCount,
        index = _currentIndex,
        current = _current?.Name,
        elapsedSeconds = _runStopwatch?.Elapsed.TotalSeconds ?? 0,
        completed = Results.Select(r => new { name = r.Name, passed = r.Passed, message = r.Message }).ToList()
    };

    public static string LogFilePath
    {
        get
        {
            string baseDir = Path.GetDirectoryName(SaveUtil.DefaultSaveFolder) ?? "Data";
#if CLIENT
            const string fileName = "test_run.log";
#else
            const string fileName = "test_run_server.log";
#endif
            return Path.Combine(baseDir, "ModData", "ImprovedBots", fileName);
        }
    }

    /// <summary>Main thread only. Queues tests and returns a task completing with the report.</summary>
    public static Task<GameTestReport> Start(IReadOnlyList<GameTest> tests)
    {
        if (_completion != null)
        {
            throw new InvalidOperationException("A test run is already in progress.");
        }

        Results.Clear();
        Pending.Clear();
        // Group scenarios by required sub (stable) so the round restarts as few times as possible.
        // Scenarios without a requirement run first, on whatever sub is already loaded.
        var firstIndex = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < tests.Count; i++)
        {
            var sub = tests[i].RequiredSub;
            if (sub != null) { firstIndex.TryAdd(sub, i); }
        }
        foreach (var test in tests.OrderBy(t => t.RequiredSub == null ? -1 : firstIndex[t.RequiredSub]))
        {
            Pending.Enqueue(test);
        }
        _totalCount = tests.Count;
        _currentIndex = 0;
        _runStopwatch = Stopwatch.StartNew();
        _completion = new TaskCompletionSource<GameTestReport>(TaskCreationOptions.RunContinuationsAsynchronously);

        ActiveIntervalOverrides.Clear();
        ActiveIntervalOverrides.Add(UpdateScheduler.OverrideInterval(AutoBuildCoordinator.ScanTaskId, TestScanIntervalSeconds));
        ActiveIntervalOverrides.Add(UpdateScheduler.OverrideInterval(LoadoutCoordinator.IndexTaskId, TestScanIntervalSeconds));
        ActiveIntervalOverrides.Add(UpdateScheduler.OverrideInterval(LoadoutCoordinator.ScanTaskId, TestScanIntervalSeconds));

        OpenLogFile();
        Log(string.Create(CultureInfo.InvariantCulture, $"Starting suite ({_totalCount} scenario(s)) -> {LogFilePath}"), Color.Cyan);
        return _completion.Task;
    }

    /// <summary>Main thread only. Advances the current scenario by one frame.</summary>
    public static void Update()
    {
        if (_completion == null) { return; }

        if (_current == null)
        {
            if (!Pending.TryDequeue(out var next))
            {
                Complete();
                return;
            }
            BeginTest(next);
            if (_current == null) { return; }
        }

        try
        {
            if (_wait != null)
            {
                switch (_wait.Poll())
                {
                    case GameTestWaitStatus.Pending:
                        CheckTimeout();
                        return;
                    case GameTestWaitStatus.TimedOut:
                        throw new GameTestFailureException($"Timed out waiting {_wait.Description}.");
                }
                _wait = null;
            }

            CheckTimeout();

            if (_enumerator!.MoveNext())
            {
                _wait = _enumerator.Current ?? GameTestWait.Frames(1);
            }
            else
            {
                EndTest(passed: true, "Passed");
            }
        }
        catch (GameTestFailureException failure)
        {
            EndTest(passed: false, failure.Message);
        }
        catch (Exception ex)
        {
            EndTest(passed: false, $"{ex.GetType().Name}: {ex.Message}");
        }
    }

    /// <summary>Main thread only. Fails the current test, runs cleanups, and completes the run.</summary>
    public static void Abort(string reason)
    {
        if (_completion == null) { return; }
        Log($"Aborting suite: {reason}", Color.Orange);
        if (_current != null) { EndTest(passed: false, $"Aborted: {reason}"); }
        while (Pending.TryDequeue(out var skipped))
        {
            _currentIndex++;
            Results.Add(new GameTestResult(skipped.Name, Passed: false, $"Skipped: {reason}", 0, []));
            Log(string.Create(CultureInfo.InvariantCulture, $"[{_currentIndex}/{_totalCount}] SKIP {skipped.Name}: {reason}"), Color.Yellow);
        }
        Complete();
    }

    private static void BeginTest(GameTest test)
    {
        bool restarted = false;
        _currentIndex++;
        _current = test;
        Log(string.Create(CultureInfo.InvariantCulture, $"[{_currentIndex}/{_totalCount}] Running {test.Name}..."), Color.White);
        _context = new GameTestContext(msg => Log($"  [{test.Name}] {msg}", Color.LightGray));
        _testStopwatch = Stopwatch.StartNew();
        _wait = null;

        string? subError = test.RequiredSub == null ? null : EnsureRequiredSub(test, out restarted);
        // Round loading must not eat into the scenario's own timeout.
        if (restarted) { _testStopwatch = Stopwatch.StartNew(); }
        if (subError != null)
        {
            _enumerator = Enumerable.Empty<GameTestWait?>().GetEnumerator();
            EndTest(passed: false, subError);
            return;
        }

        if (test.MultiplayerClientOnly)
        {
#if CLIENT
            if (GameMain.Client == null || GameMain.IsSingleplayer)
            {
                _enumerator = Enumerable.Empty<GameTestWait?>().GetEnumerator();
                EndTest(passed: false, "Scenario must run on a connected multiplayer client.");
                return;
            }
#else
            _enumerator = Enumerable.Empty<GameTestWait?>().GetEnumerator();
            EndTest(passed: false, "Scenario must run on a connected multiplayer client, not the dedicated server.");
            return;
#endif
        }

        if (GameMain.GameSession?.IsRunning == true && !test.MultiplayerClientOnly)
        {
            Log($"  [{test.Name}] Sandbox: {SandboxStabilizer.Stabilize()}", Color.LightGray);
        }

        try
        {
            _enumerator = test.Run(_context).GetEnumerator();
            if (restarted) { _wait = GameTestWait.Frames(5); }
        }
        catch (Exception ex)
        {
            _enumerator = Enumerable.Empty<GameTestWait?>().GetEnumerator();
            EndTest(passed: false, $"Failed to start: {ex.Message}");
        }
    }

    /// <summary>
    /// Makes sure the loaded sub matches <see cref="GameTest.RequiredSub"/>, restarting a DevSandbox round
    /// when needed (singleplayer client only). Returns an error message, or null on success.
    /// </summary>
    private static string? EnsureRequiredSub(GameTest test, out bool restarted)
    {
        restarted = false;
        string required = test.RequiredSub!;
        var session = GameMain.GameSession;
        bool matches = session?.IsRunning == true &&
            string.Equals(session.SubmarineInfo?.Name, required, StringComparison.OrdinalIgnoreCase);
        if (matches) { return null; }

#if CLIENT
        if (GameMain.Client != null)
        {
            return $"Scenario requires sub '{required}' but cannot restart the round from a multiplayer client.";
        }

        try
        {
            if (!SubmarineInfo.SavedSubmarines.Any(s => s.Name == required))
            {
                return $"Scenario requires sub '{required}', which is not installed.";
            }

            Log($"  [{test.Name}] Restarting round with sub '{required}' (was '{session?.SubmarineInfo?.Name ?? "none"}').", Color.Cyan);
            if (GameMain.GameSession != null || Character.CharacterList.Count > 0)
            {
                // Same teardown as the vanilla 'mainmenu' console command.
                DebugBridge.TryExecuteConsoleCommand("mainmenu");
            }
            string loaded = DebugBridge.QuickStartRound(required, fixedSeed: true, difficulty: 50f);
            restarted = true;
            if (GameMain.GameSession?.IsRunning != true || !string.Equals(loaded, required, StringComparison.OrdinalIgnoreCase))
            {
                return $"Failed to restart the round with sub '{required}' (loaded '{loaded}').";
            }
            return null;
        }
        catch (Exception ex)
        {
            return $"Failed to restart the round with sub '{required}': {ex.GetType().Name}: {ex.Message}";
        }
#else
        return $"Scenario requires sub '{required}' but the server has '{session?.SubmarineInfo?.Name ?? "no round"}'; the server cannot restart rounds.";
#endif
    }

    private static void CheckTimeout()
    {
        if (_current != null && _testStopwatch!.Elapsed.TotalSeconds > _current.TimeoutSeconds)
        {
            throw new GameTestFailureException(string.Create(CultureInfo.InvariantCulture, $"Scenario exceeded its {_current.TimeoutSeconds:0.##}s timeout."));
        }
    }

    private static void EndTest(bool passed, string message)
    {
        if (_current == null) { return; }

        double duration = _testStopwatch?.Elapsed.TotalSeconds ?? 0;
        var extra = new List<string>();
        try { _enumerator?.Dispose(); }
        catch (Exception ex) { extra.Add($"Dispose failed: {ex.Message}"); }
        extra.AddRange(_context?.RunCleanups() ?? []);
        foreach (var err in extra)
        {
            Log($"  [{_current.Name}] {err}", Color.Orange);
        }

        var log = new List<string>(_context?.Log ?? []);
        log.AddRange(extra);

        Results.Add(new GameTestResult(_current.Name, passed, message, duration, log));
        if (passed)
        {
            Log(string.Create(CultureInfo.InvariantCulture, $"[{_currentIndex}/{_totalCount}] PASS {_current.Name} ({duration:0.00}s)"), Color.Lime);
        }
        else
        {
            Log(string.Create(CultureInfo.InvariantCulture, $"[{_currentIndex}/{_totalCount}] FAIL {_current.Name} ({duration:0.00}s): {message}"), Color.Red);
        }

        _current = null;
        _context = null;
        _enumerator = null;
        _wait = null;
        _testStopwatch = null;
    }

    private static void Complete()
    {
        for (int i = ActiveIntervalOverrides.Count - 1; i >= 0; i--)
        {
            ActiveIntervalOverrides[i].Dispose();
        }
        ActiveIntervalOverrides.Clear();

        var results = Results.ToList();
        var report = new GameTestReport(
            Total: results.Count,
            Passed: results.Count(r => r.Passed),
            Failed: results.Count(r => !r.Passed),
            DurationSeconds: _runStopwatch?.Elapsed.TotalSeconds ?? 0,
            Results: results);

        Log(string.Create(CultureInfo.InvariantCulture, $"Finished: {report.Passed}/{report.Total} passed, {report.Failed} failed ({report.DurationSeconds:0.00}s)."),
            report.Failed == 0 ? Color.Lime : Color.OrangeRed);
        CloseLogFile();

        LastReport = report;
        var completion = _completion;
        _completion = null;
        _runStopwatch = null;
        _totalCount = 0;
        _currentIndex = 0;
        completion?.TrySetResult(report);
    }

    private static void OpenLogFile()
    {
        CloseLogFile();
        try
        {
            string? dir = Path.GetDirectoryName(LogFilePath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var fs = new FileStream(LogFilePath, FileMode.Create, FileAccess.Write, FileShare.Read);
            _logWriter = new StreamWriter(fs, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)) { AutoFlush = true };
        }
        catch (Exception ex)
        {
            _logWriter = null;
            Plugin.DebugConsole.NewMessage($"[ImprovedBots][Test] Failed to open log file '{LogFilePath}': {ex.Message}", Color.Orange);
        }
    }

    private static void CloseLogFile()
    {
        try
        {
            _logWriter?.Dispose();
        }
        catch
        {
            // Ignore IO errors when closing the test log.
        }
        finally
        {
            _logWriter = null;
        }
    }

    private static void Log(string message, Color color)
    {
        Plugin.DebugConsole.NewMessage($"[ImprovedBots][Test] {message}", color);
        if (_logWriter == null) { return; }

        try
        {
            _logWriter.WriteLine(string.Create(CultureInfo.InvariantCulture, $"[{DateTime.Now:HH:mm:ss.fff}] {message}"));
        }
        catch
        {
            // Ignore IO errors so logging never disrupts a test run.
        }
    }
}
#endif