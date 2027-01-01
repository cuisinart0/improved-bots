#if DEBUG
using System.Diagnostics;
using System.Globalization;

namespace ImprovedBots.Testing;

/// <summary>
/// A named in-game scenario test. <see cref="Run"/> is a coroutine executed on the main thread:
/// yield a <see cref="GameTestWait"/> to wait (or <see langword="null"/> for one frame) and use
/// <see cref="GameTestContext"/> for assertions, spawning, and cleanup.
/// </summary>
internal sealed class GameTest
{
    public required string Name { get; init; }
    public string Description { get; init; } = string.Empty;
    /// <summary>Hard limit for the whole scenario, in real seconds.</summary>
    public float TimeoutSeconds { get; init; } = 30f;
    /// <summary>
    /// Name of the submarine this scenario needs (<c>SubmarineInfo.Name</c>, e.g. "Dugong"). When set and a
    /// different sub (or no round) is active, the runner restarts a DevSandbox round with it before the
    /// scenario. Singleplayer client only; on the server the scenario fails if the sub doesn't match.
    /// Null runs on whatever sub is loaded.
    /// </summary>
    public string? RequiredSub { get; init; }
    /// <summary>
    /// When true, the scenario runs only on a connected multiplayer client. Singleplayer and dedicated-server
    /// runs skip these scenarios unless they are requested by exact name.
    /// </summary>
    public bool MultiplayerClientOnly { get; init; }
    public required Func<GameTestContext, IEnumerable<GameTestWait?>> Run { get; init; }
}

/// <summary>Thrown by <see cref="GameTestContext.Assert"/> to fail the current scenario.</summary>
internal sealed class GameTestFailureException(string message) : Exception(message);

internal enum GameTestWaitStatus { Pending, Done, TimedOut }

/// <summary>Something a scenario can yield to pause until a condition is met. Uses real time.</summary>
internal abstract class GameTestWait
{
    public virtual string Description => GetType().Name;
    public abstract GameTestWaitStatus Poll();

    public static GameTestWait Seconds(float seconds) => new SecondsWait(seconds);
    public static GameTestWait Frames(int frames) => new FramesWait(frames);
    public static GameTestWait Until(Func<bool> condition, float timeoutSeconds, string description) =>
        new UntilWait(condition, timeoutSeconds, description);

    private sealed class SecondsWait(float seconds) : GameTestWait
    {
        private readonly float _seconds = seconds;
        private Stopwatch? _sw;

        public override string Description => string.Create(CultureInfo.InvariantCulture, $"wait {_seconds:0.##}s");
        public override GameTestWaitStatus Poll()
        {
            _sw ??= Stopwatch.StartNew();
            return _sw.Elapsed.TotalSeconds >= _seconds ? GameTestWaitStatus.Done : GameTestWaitStatus.Pending;
        }
    }

    private sealed class FramesWait(int frames) : GameTestWait
    {
        private int _remaining = frames;

        public override string Description => "wait frames";
        public override GameTestWaitStatus Poll() =>
            --_remaining <= 0 ? GameTestWaitStatus.Done : GameTestWaitStatus.Pending;
    }

    private sealed class UntilWait(Func<bool> condition, float timeout, string description) : GameTestWait
    {
        private readonly Func<bool> _condition = condition;
        private readonly float _timeout = timeout;
        private readonly string _description = description;
        private Stopwatch? _sw;

        public override string Description => string.Create(CultureInfo.InvariantCulture, $"until {_description} (timeout {_timeout:0.##}s)");

        public override GameTestWaitStatus Poll()
        {
            _sw ??= Stopwatch.StartNew();
            if (_condition()) { return GameTestWaitStatus.Done; }
            return _sw.Elapsed.TotalSeconds >= _timeout ? GameTestWaitStatus.TimedOut : GameTestWaitStatus.Pending;
        }
    }
}

internal sealed record GameTestResult(string Name, bool Passed, string Message, double DurationSeconds, IReadOnlyList<string> Log);

internal sealed record GameTestReport(int Total, int Passed, int Failed, double DurationSeconds, IReadOnlyList<GameTestResult> Results);
#endif