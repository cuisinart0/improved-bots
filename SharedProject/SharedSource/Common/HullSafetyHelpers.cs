using System.Collections.Generic;
using Barotrauma;

namespace ImprovedBots.Common;

/// <summary>
/// Shared allocation-free hull hazard and hostile-presence checks across features.
/// </summary>
public static class HullSafetyHelpers
{
    public static bool HasEnemiesAboard(HashSet<Submarine> allowedSubs, Character bot)
    {
        if (allowedSubs.Count == 0) { return false; }

        var chars = Character.CharacterList;
        for (int i = 0; i < chars.Count; i++)
        {
            var other = chars[i];
            if (other == null || other.Removed || other.IsDead || other.IsUnconscious || other.IsHandcuffed) { continue; }
            if (other.Submarine == null || !allowedSubs.Contains(other.Submarine)) { continue; }
            if (!Character.IsOnFriendlyTeam(bot, other))
            {
                return true;
            }
        }
        return false;
    }

    public static void CollectEnemyHulls(Character bot, HashSet<Hull> destination)
    {
        destination.Clear();
        if (bot == null) { return; }

        var chars = Character.CharacterList;
        for (int i = 0; i < chars.Count; i++)
        {
            var other = chars[i];
            if (other == null || other.Removed || other.IsDead || other.IsUnconscious || other.IsHandcuffed) { continue; }
            var hull = other.CurrentHull;
            if (hull == null) { continue; }
            if (!Character.IsOnFriendlyTeam(bot, other))
            {
                destination.Add(hull);
            }
        }
    }

    public static bool HullHasEnemy(Hull? hull, Character bot)
    {
        if (hull == null) { return false; }
        var chars = Character.CharacterList;
        for (int i = 0; i < chars.Count; i++)
        {
            var other = chars[i];
            if (other == null || other.Removed || other.IsDead || other.IsUnconscious || other.IsHandcuffed) { continue; }
            if (other.CurrentHull != hull) { continue; }
            if (!Character.IsOnFriendlyTeam(bot, other))
            {
                return true;
            }
        }
        return false;
    }

    public static bool IsHullHazardous(Hull? hull, Character bot)
    {
        if (hull == null) { return true; }
        if (hull.FireCount > 0) { return true; }

        if (hull.LethalPressure > 0f)
        {
            if (!HumanAIController.HasDivingSuit(bot, conditionPercentage: 1f, requireOxygenTank: true))
            {
                return true;
            }
        }

        if (bot.AIController is HumanAIController hai && hai.NeedsDivingGear(hull, out bool needsSuit))
        {
            bool hasGear = needsSuit
                ? HumanAIController.HasDivingSuit(bot, conditionPercentage: 1f, requireOxygenTank: true)
                : HumanAIController.HasDivingGear(bot, conditionPercentage: 1f, requireOxygenTank: true);
            if (!hasGear)
            {
                return true;
            }
        }
        else if (hull.WaterPercentage > 50f &&
                 !HumanAIController.HasDivingGear(bot, conditionPercentage: 1f, requireOxygenTank: true))
        {
            return true;
        }

        return false;
    }

    public static bool IsHullUnsafeForTeam(Hull? hull, CharacterTeamType team = CharacterTeamType.Team1)
    {
        if (hull == null) { return false; }
        if (hull.FireSources.Count > 0) { return true; }

        var characters = Character.CharacterList;
        for (int i = 0; i < characters.Count; i++)
        {
            var c = characters[i];
            if (c != null && !c.Removed && !c.IsDead && !c.IsUnconscious && c.CurrentHull == hull &&
                c.TeamID != team && !Character.IsOnFriendlyTeam(team, c.TeamID))
            {
                return true;
            }
        }
        return false;
    }
}
