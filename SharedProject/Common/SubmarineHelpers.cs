using System.Collections.Generic;
using Barotrauma;

namespace ImprovedBots.Common;

/// <summary>
/// Shared allowed-submarine resolution across features so every coordinator uses the same
/// MainSub / MainSubs / docked-player-sub filtering rules without allocating on hot paths.
/// </summary>
public static class SubmarineHelpers
{
    public static HashSet<Submarine> GetAllowedSubmarines(CharacterTeamType team = CharacterTeamType.Team1)
    {
        var result = new HashSet<Submarine>();
        FillAllowedSubmarines(result, team);
        return result;
    }

    public static void FillAllowedSubmarines(HashSet<Submarine> destination, CharacterTeamType team = CharacterTeamType.Team1)
    {
        destination.Clear();
        Submarine? root = FindRootSubmarine(team);
        if (root == null) { return; }

        AddConnectedPlayerSubs(root, team, destination);
    }

    public static HashSet<Submarine> GetAllowedSubmarines(Character? bot)
    {
        var result = new HashSet<Submarine>();
        FillAllowedSubmarines(bot, result);
        return result;
    }

    public static void FillAllowedSubmarines(Character? bot, HashSet<Submarine> destination)
    {
        destination.Clear();
        if (bot == null || bot.Removed) { return; }

        CharacterTeamType team = bot.TeamID;
        Submarine? root = FindRootSubmarine(team);

        if (root == null && bot.Submarine != null &&
            !bot.Submarine.Info.IsOutpost &&
            bot.Submarine.Info.IsPlayer &&
            bot.Submarine.TeamID == team)
        {
            root = bot.Submarine;
        }

        if (root == null) { return; }

        AddConnectedPlayerSubs(root, team, destination);
    }

    private static Submarine? FindRootSubmarine(CharacterTeamType team)
    {
        if (Submarine.MainSub != null &&
            !Submarine.MainSub.Info.IsOutpost &&
            Submarine.MainSub.TeamID == team)
        {
            return Submarine.MainSub;
        }

        if (Submarine.MainSubs != null)
        {
            var mainSubs = Submarine.MainSubs;
            for (int i = 0; i < mainSubs.Length; i++)
            {
                var s = mainSubs[i];
                if (s != null && !s.Info.IsOutpost && s.Info.IsPlayer && s.TeamID == team)
                {
                    return s;
                }
            }
        }

        return null;
    }

    private static void AddConnectedPlayerSubs(Submarine root, CharacterTeamType team, HashSet<Submarine> destination)
    {
        destination.Add(root);
        foreach (var connected in root.GetConnectedSubs())
        {
            if (connected != null &&
                !connected.Info.IsOutpost &&
                connected.Info.IsPlayer &&
                connected.TeamID == team)
            {
                destination.Add(connected);
            }
        }
    }
}
