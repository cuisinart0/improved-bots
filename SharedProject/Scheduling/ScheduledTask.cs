using System;
using Barotrauma;

namespace ImprovedBots.Scheduling;

/// <summary>
/// Controls in which runtime context a scheduled task runs.
/// </summary>
[Flags]
public enum TaskScope
{
    /// <summary>Runs every update tick regardless of screen, pause, or network role.</summary>
    Always = 0,

    /// <summary>Runs only while a round is active (<c>GameMain.GameSession?.IsRunning == true</c>) and not paused.</summary>
    InRound = 1 << 0,

    /// <summary>Runs only on singleplayer or on the dedicated/host server.</summary>
    Authority = 1 << 1,

    /// <summary>Runs only in the client build.</summary>
    ClientOnly = 1 << 2
}

/// <summary>
/// Global fixed-interval scheduled task.
/// </summary>
public sealed class ScheduledTask
{
    /// <summary>Unique identifier for logging and <see cref="UpdateScheduler.Wake(string)"/>.</summary>
    public required string Id { get; init; }

    /// <summary>Seconds between executions. Mutable at runtime; values &lt;= 0 run every tick.</summary>
    public float Interval { get; set; }

    /// <summary>Execution scope flags.</summary>
    public TaskScope Scope { get; init; } = TaskScope.Always;

    /// <summary>Callback receiving elapsed game seconds since the task's previous run.</summary>
    public required Action<float> Run { get; init; }
}

/// <summary>
/// Per-character fixed-interval scheduled task with deterministic phase staggering across characters.
/// </summary>
public sealed class CharacterTask
{
    /// <summary>Unique identifier for logging and <see cref="UpdateScheduler.Wake(string, Character)"/>.</summary>
    public required string Id { get; init; }

    /// <summary>Seconds between executions per character. Mutable at runtime.</summary>
    public float Interval { get; set; } = 2f;

    /// <summary>Execution scope flags.</summary>
    public TaskScope Scope { get; init; } = TaskScope.InRound | TaskScope.Authority;

    /// <summary>Optional predicate evaluated each tick before ticking or running the character's timer.</summary>
    public Func<Character, bool>? Filter { get; init; }

    /// <summary>Callback receiving the character and elapsed seconds since that character's previous run.</summary>
    public required Action<Character, float> Run { get; init; }
}
