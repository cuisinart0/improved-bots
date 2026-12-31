using System;

namespace ImprovedBots.Core.AutoBuild;

/// <summary>
/// How an objective competes with an Auto-build craft.
/// </summary>
public enum AutoBuildCompetingObjectiveKind
{
    /// <summary>Repairs, orders, gear-up, combat, emergencies, and any other non-preemptable work.</summary>
    Other,
    /// <summary>Vanilla idle. Never blocks a craft.</summary>
    Idle,
    /// <summary>Loadout maintenance (not the Gear up order). Interrupted while a craft is assigned.</summary>
    LoadoutBackground,
    /// <summary>Player turret order that is idle and unthreatened.</summary>
    IdleSafeTurret,
    /// <summary>
    /// Operate Reactor (Power up) while the reactor is already powered and the bot has no
    /// active fuel/repair sub-objective — automatic or manual panel control.
    /// </summary>
    IdleSafeReactor
}

/// <summary>
/// Decides when the best builder is genuinely busy and what priority a craft should run at.
/// Kept free of game types so the same rule drives both the planner gate and <c>GetPriority</c>.
/// </summary>
public struct AutoBuildPreemptionScan
{
    /// <summary>Auto-build base priority. Yields to anything strictly above this that is not preemptable.</summary>
    public const float BasePriority = 15f;

    private float _maxOtherPriority;
    private float _idleTurretPriority;
    private float _loadoutBackgroundPriority;
    private float _idleReactorPriority;

    private readonly float PreemptableOrderPriority => Math.Max(_idleTurretPriority, _idleReactorPriority);

    public readonly bool HardBlocker =>
        PreemptableOrderPriority >= 0f
            ? _maxOtherPriority > PreemptableOrderPriority
            : _maxOtherPriority > BasePriority;
    /// <summary>Highest idle-safe turret priority seen, or -1 when none.</summary>
    public readonly float IdleTurretPriority => _idleTurretPriority;
    /// <summary>Highest background-loadout priority seen, or -1 when none.</summary>
    public readonly float LoadoutBackgroundPriority => _loadoutBackgroundPriority;
    /// <summary>Highest idle-safe reactor-operate priority seen, or -1 when none.</summary>
    public readonly float IdleReactorPriority => _idleReactorPriority;

    public static AutoBuildPreemptionScan Create()
    {
        return new AutoBuildPreemptionScan
        {
            _maxOtherPriority = 0f,
            _idleTurretPriority = -1f,
            _loadoutBackgroundPriority = -1f,
            _idleReactorPriority = -1f
        };
    }

    public void Consider(AutoBuildCompetingObjectiveKind kind, float priority)
    {
        switch (kind)
        {
            case AutoBuildCompetingObjectiveKind.Idle:
                return;
            case AutoBuildCompetingObjectiveKind.LoadoutBackground:
                if (priority > _loadoutBackgroundPriority)
                {
                    _loadoutBackgroundPriority = priority;
                }
                return;
            case AutoBuildCompetingObjectiveKind.IdleSafeTurret:
                if (priority > _idleTurretPriority)
                {
                    _idleTurretPriority = priority;
                }
                return;
            case AutoBuildCompetingObjectiveKind.IdleSafeReactor:
                if (priority > _idleReactorPriority)
                {
                    _idleReactorPriority = priority;
                }
                return;
            default:
                if (priority > _maxOtherPriority)
                {
                    _maxOtherPriority = priority;
                }
                return;
        }
    }

    /// <summary>
    /// True when a new craft must wait. An already-assigned Auto-build job counts as busy so a
    /// second craft is not stacked on the same bot. Preemptable work does not.
    /// </summary>
    public readonly bool IsGenuinelyBusy(bool hasActiveAutoBuildJob) =>
        hasActiveAutoBuildJob || HardBlocker;

    /// <summary>
    /// Priority an active craft should report. Stays at <see cref="BasePriority"/> when a hard
    /// blocker exists. Otherwise sits one above background loadout, an idle safe turret, and an
    /// idle Operate Reactor (automatic control) order.
    /// </summary>
    public readonly float ResolveRunPriority(float maxPriority)
    {
        if (HardBlocker)
        {
            return Math.Min(BasePriority, maxPriority);
        }

        float priority = BasePriority;
        if (IdleTurretPriority >= 0f)
        {
            priority = Math.Max(priority, IdleTurretPriority + 1f);
        }
        if (LoadoutBackgroundPriority >= 0f)
        {
            priority = Math.Max(priority, LoadoutBackgroundPriority + 1f);
        }
        if (IdleReactorPriority >= 0f)
        {
            priority = Math.Max(priority, IdleReactorPriority + 1f);
        }

        return Math.Min(priority, maxPriority);
    }
}
