using ImprovedBots.AutoBuild;
using ImprovedBots.AwayTeam;
using ImprovedBots.Commands;
using ImprovedBots.Loadout;
using ImprovedBots.Loot;
using ImprovedBots.LootCorpses;
using ImprovedBots.MineResources;
using Barotrauma;
using Microsoft.Xna.Framework;

namespace ImprovedBots.Client.UI;

/// <summary>
/// Registers all ImprovedBots "bot is busy" mission-badge providers with
/// <see cref="CrewListMissionBadgeManager"/> (shared glowing <c>objectiveicon</c> badge + cancel).
/// </summary>
internal static class CrewListMissionBadges
{
    private static readonly Color BusyColor = Color.LightGreen;
    private static readonly Color ReturningColor = new(255, 200, 80, 255);
    private static readonly Color AwayTeamColor = new(130, 230, 150, 255);

    private static LocalizedString? _mineTooltip;
    private static LocalizedString? _lootCorpsesTooltip;
    private static LocalizedString? _returningTooltip;
    private static LocalizedString? _lootTooltip;
    private static LocalizedString? _gearUpTooltip;
    private static LocalizedString? _autoBuildTooltip;
    private static LocalizedString? _awayTeamTooltip;

    private static bool _applied;

    public static void Apply()
    {
        if (_applied) { return; }
        _applied = true;

        // Lower Order = higher priority. Active missions win over membership badge.
        CrewListMissionBadgeManager.RegisterProvider(new CrewListMissionBadgeProvider
        {
            Id = "improvedbots.mission.mine",
            Order = 10,
            IsBusy = static bot => MineResourcesSettings.Enabled && MineResourcesCoordinator.IsBotMining(bot),
            GetStateKey = static bot => MineResourcesCoordinator.IsBotReturning(bot) ? 1 : 0,
            Resolve = ResolveMine
        });

        CrewListMissionBadgeManager.RegisterProvider(new CrewListMissionBadgeProvider
        {
            Id = "improvedbots.mission.lootcorpses",
            Order = 20,
            IsBusy = static bot => LootCorpsesSettings.Enabled && LootCorpsesCoordinator.IsBotLooting(bot),
            GetStateKey = static bot => LootCorpsesCoordinator.IsBotReturning(bot) ? 1 : 0,
            Resolve = ResolveLootCorpses
        });

        CrewListMissionBadgeManager.RegisterProvider(new CrewListMissionBadgeProvider
        {
            Id = "improvedbots.mission.loot",
            Order = 30,
            IsBusy = static bot => LootSettings.Enabled && LootCoordinator.IsBotActivelyLooting(bot),
            Resolve = ResolveLoot
        });

        CrewListMissionBadgeManager.RegisterProvider(new CrewListMissionBadgeProvider
        {
            Id = "improvedbots.mission.gearup",
            Order = 40,
            IsBusy = static bot => LoadoutSettings.Enabled && LoadoutCoordinator.IsBotGearingUp(bot),
            Resolve = ResolveGearUp
        });

        CrewListMissionBadgeManager.RegisterProvider(new CrewListMissionBadgeProvider
        {
            Id = "improvedbots.mission.autobuild",
            Order = 50,
            IsBusy = static bot => AutoBuildSettings.Enabled && AutoBuildCoordinator.IsBotBuilding(bot),
            Resolve = ResolveAutoBuild
        });

        CrewListMissionBadgeManager.RegisterProvider(new CrewListMissionBadgeProvider
        {
            Id = "improvedbots.mission.awayteam",
            Order = 60,
            IsBusy = static bot => AwayTeamSettings.Enabled && GameMain.IsSingleplayer && AwayTeamCoordinator.IsMember(bot),
            Resolve = ResolveAwayTeam
        });
    }

    public static void Remove()
    {
        if (!_applied) { return; }
        _applied = false;

        CrewListMissionBadgeManager.UnregisterProvider("improvedbots.mission.mine");
        CrewListMissionBadgeManager.UnregisterProvider("improvedbots.mission.lootcorpses");
        CrewListMissionBadgeManager.UnregisterProvider("improvedbots.mission.loot");
        CrewListMissionBadgeManager.UnregisterProvider("improvedbots.mission.gearup");
        CrewListMissionBadgeManager.UnregisterProvider("improvedbots.mission.autobuild");
        CrewListMissionBadgeManager.UnregisterProvider("improvedbots.mission.awayteam");
    }

    private static CrewListMissionBadge? ResolveMine(Character bot)
    {
        if (!MineResourcesSettings.Enabled || !MineResourcesCoordinator.IsBotMining(bot)) { return null; }

        if (MineResourcesCoordinator.IsBotReturning(bot))
        {
            _returningTooltip ??= Localization.Get(
                "improvedbots.missionbadge.returning.tooltip",
                "Returning to the sub.");

            return new CrewListMissionBadge(
                Tag: "improvedbots.missionbadge.mine",
                Icon: ExtendedCommandDefaults.MissionIcon,
                Color: ReturningColor,
                ToolTip: _returningTooltip,
                OnCancel: null);
        }

        _mineTooltip ??= Localization.Get(
            "improvedbots.command.mineresources.active.description",
            "Currently gathering resources. Click to recall this bot back to the sub.");

        return new CrewListMissionBadge(
            Tag: "improvedbots.missionbadge.mine",
            Icon: ExtendedCommandDefaults.MissionIcon,
            Color: BusyColor,
            ToolTip: _mineTooltip,
            OnCancel: static c =>
            {
                if (c.Removed || c.IsDead || !MineResourcesCoordinator.IsBotMining(c)) { return; }
                MineResourcesNetworking.RequestToggle(c, Character.Controlled, cancel: true);
            });
    }

    private static CrewListMissionBadge? ResolveLootCorpses(Character bot)
    {
        if (!LootCorpsesSettings.Enabled || !LootCorpsesCoordinator.IsBotLooting(bot)) { return null; }

        if (LootCorpsesCoordinator.IsBotReturning(bot))
        {
            _returningTooltip ??= Localization.Get(
                "improvedbots.missionbadge.returning.tooltip",
                "Returning to the sub.");

            return new CrewListMissionBadge(
                Tag: "improvedbots.missionbadge.lootcorpses",
                Icon: ExtendedCommandDefaults.LootCorpsesIcon,
                Color: ReturningColor,
                ToolTip: _returningTooltip,
                OnCancel: null);
        }

        _lootCorpsesTooltip ??= Localization.Get(
            "improvedbots.command.lootcorpses.active.description",
            "Currently looting corpses. Click to recall this bot back to the sub.");

        return new CrewListMissionBadge(
            Tag: "improvedbots.missionbadge.lootcorpses",
            Icon: ExtendedCommandDefaults.LootCorpsesIcon,
            Color: BusyColor,
            ToolTip: _lootCorpsesTooltip,
            OnCancel: static c =>
            {
                if (c.Removed || c.IsDead || !LootCorpsesCoordinator.IsBotLooting(c)) { return; }
                LootCorpsesNetworking.RequestToggle(c, Character.Controlled, cancel: true);
            });
    }

    private static CrewListMissionBadge? ResolveLoot(Character bot)
    {
        if (!LootSettings.Enabled || !LootCoordinator.IsBotActivelyLooting(bot)) { return null; }

        _lootTooltip ??= Localization.Get(
            "improvedbots.missionbadge.loot.tooltip",
            "Currently looting. Click to unassign (will drop off any carried loot first).");

        return new CrewListMissionBadge(
            Tag: "improvedbots.missionbadge.loot",
            Icon: ExtendedCommandDefaults.MissionIcon,
            Color: BusyColor,
            ToolTip: _lootTooltip,
            OnCancel: static c =>
            {
                if (c.Removed || c.IsDead || !LootCoordinator.IsLooter(c)) { return; }
                LootNetworking.RequestSetLooter(c, Character.Controlled, assign: false);
            });
    }

    private static CrewListMissionBadge? ResolveGearUp(Character bot)
    {
        if (!LoadoutSettings.Enabled || !LoadoutCoordinator.IsBotGearingUp(bot)) { return null; }

        _gearUpTooltip ??= Localization.Get(
            "improvedbots.missionbadge.gearup.tooltip",
            "Currently gearing up. Click to cancel.");

        return new CrewListMissionBadge(
            Tag: "improvedbots.missionbadge.gearup",
            Icon: ExtendedCommandDefaults.GearUpIcon,
            Color: BusyColor,
            ToolTip: _gearUpTooltip,
            OnCancel: static c =>
            {
                if (c.Removed || c.IsDead || !LoadoutCoordinator.IsBotGearingUp(c)) { return; }
                LoadoutNetworking.RequestCancelGearUp(c);
            });
    }

    private static CrewListMissionBadge? ResolveAutoBuild(Character bot)
    {
        if (!AutoBuildSettings.Enabled || !AutoBuildCoordinator.IsBotBuilding(bot)) { return null; }

        _autoBuildTooltip ??= Localization.Get(
            "improvedbots.missionbadge.autobuild.tooltip",
            "Currently auto-building. Click to cancel.");

        return new CrewListMissionBadge(
            Tag: "improvedbots.missionbadge.autobuild",
            Icon: ExtendedCommandDefaults.AutoBuildIcon,
            Color: BusyColor,
            ToolTip: _autoBuildTooltip,
            OnCancel: static c =>
            {
                if (c.Removed || c.IsDead || !AutoBuildCoordinator.IsBotBuilding(c)) { return; }
                AutoBuildNetworking.RequestCancelBotJob(c);
            });
    }

    private static CrewListMissionBadge? ResolveAwayTeam(Character bot)
    {
        if (!AwayTeamSettings.Enabled || !GameMain.IsSingleplayer || !AwayTeamCoordinator.IsMember(bot)) { return null; }

        _awayTeamTooltip ??= Localization.Get(
            "improvedbots.awayteam.badge.tooltip",
            "Away team (click to leave)");

        return new CrewListMissionBadge(
            Tag: "improvedbots.missionbadge.awayteam",
            Icon: ExtendedCommandDefaults.AwayTeamIcon,
            Color: AwayTeamColor,
            ToolTip: _awayTeamTooltip,
            OnCancel: static c =>
            {
                if (c.Removed || c.IsDead || !AwayTeamCoordinator.IsMember(c)) { return; }
                AwayTeamCoordinator.RemoveMember(c, restoreOrders: true, speak: true);
            });
    }
}
