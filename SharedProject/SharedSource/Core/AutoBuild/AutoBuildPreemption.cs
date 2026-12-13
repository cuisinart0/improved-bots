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
    IdleSafeTurret
}

/// <summary>
/// Decides when the best builder is genuinely busy and what priority a craft should run at.
/// Kept free of game types so the same rule drives both the planner gate and <c>GetPriority</c>.
/// </summary>
public struct AutoBuildPreemptionScan
{
    /// <summary>Auto-build base priority. Yields to anything strictly above this that is not preemptable.</summary>
    public const float BasePriority = 15f;

    private bool _hardBlocker;
    private float _idleTurretPriority;
    private float _loadoutBackgroundPriority;

    public readonly bool HardBlocker => _hardBlocker;
    /// <summary>Highest idle-safe turret priority seen, or -1 when none.</summary>
    public readonly float IdleTurretPriority => _idleTurretPriority;
    /// <summary>Highest background-loadout priority seen, or -1 when none.</summary>
    public readonly float LoadoutBackgroundPriority => _loadoutBackgroundPriority;

    public static AutoBuildPreemptionScan Create()
    {
        return new AutoBuildPreemptionScan
        {
            _idleTurretPriority = -1f,
            _loadoutBackgroundPriority = -1f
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
            default:
                if (priority > BasePriority)
                {
                    _hardBlocker = true;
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
    /// blocker exists. Otherwise sits one above background loadout and one above an idle safe turret.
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

        return Math.Min(priority, maxPriority);
    }
}
