using ImprovedBots.Core.AutoBuild;
using ImprovedBots.Loadout;
using Barotrauma;
using Barotrauma.Items.Components;

namespace ImprovedBots.AutoBuild;

/// <summary>
/// Classifies live AI objectives for <see cref="AutoBuildPreemptionScan"/> without allocating.
/// Shared by the busy check and <see cref="AutoBuildObjective.GetPriority"/> so they cannot drift.
/// </summary>
internal static class AutoBuildBotActivity
{
    public static AutoBuildPreemptionScan Scan(AIObjectiveManager? manager)
    {
        var scan = AutoBuildPreemptionScan.Create();
        if (manager == null) { return scan; }

        if (manager.ForcedOrder is AIObjective forced && forced is not AutoBuildObjective)
        {
            scan.Consider(Classify(forced, manager), forced.Priority);
        }

        var orders = manager.CurrentOrders;
        for (int i = 0; i < orders.Count; i++)
        {
            var ord = orders[i].Objective;
            if (ord == null || ord is AutoBuildObjective) { continue; }
            scan.Consider(Classify(ord, manager), ord.Priority);
        }

        var objs = manager.Objectives;
        for (int i = 0; i < objs.Count; i++)
        {
            var objective = objs[i];
            if (objective == null || objective is AutoBuildObjective) { continue; }
            scan.Consider(Classify(objective, manager), objective.Priority);
        }

        return scan;
    }

    public static AutoBuildCompetingObjectiveKind Classify(AIObjective objective, AIObjectiveManager manager)
    {
        if (objective is AIObjectiveIdle)
        {
            return AutoBuildCompetingObjectiveKind.Idle;
        }

        if (objective is LoadoutObjective loadout && !loadout.IsGearUp)
        {
            return AutoBuildCompetingObjectiveKind.LoadoutBackground;
        }

        if (objective is AIObjectiveOperateItem op && manager.CurrentOrder == op)
        {
            if (op.Component is Turret turret && AutoBuildHelpers.IsTurretIdleAndSafe(turret))
            {
                return AutoBuildCompetingObjectiveKind.IdleSafeTurret;
            }

            if (op.Component is ReactorBase reactor && AutoBuildHelpers.IsReactorOperatePreemptable(op, reactor))
            {
                return AutoBuildCompetingObjectiveKind.IdleSafeReactor;
            }
        }

        return AutoBuildCompetingObjectiveKind.Other;
    }
}
