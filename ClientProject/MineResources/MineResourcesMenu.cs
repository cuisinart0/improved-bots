using ImprovedBots.Client.Commands;
using ImprovedBots.Commands;
using ImprovedBots.MineResources;
using Barotrauma;

namespace ImprovedBots.Client.MineResources;

/// <summary>
/// Registers the "Mine resources" command in the extended radial command menu.
/// </summary>
internal static class MineResourcesMenu
{
    public static readonly Identifier MineResourcesCommandId = "improvedbots.mineresources".ToIdentifier();

    public static void Register() => OutsideMissionCommandMenu.Register(new OutsideMissionCommandSpec
    {
        Id = MineResourcesCommandId,
        NameKey = "improvedbots.command.mineresources",
        DescriptionKey = "improvedbots.command.mineresources.description",
        ActiveDescriptionKey = "improvedbots.command.mineresources.active.description",
        FallbackName = "Gather resources",
        FallbackActiveDescription = "Currently gathering resources. Click to recall this bot back to the sub.",
        FallbackIdleDescription = static range => $"Order this bot to go outside and gather ores and plants within {range} m of the sub.",
        Icon = ExtendedCommandDefaults.MissionIcon,
        Order = 14,
        IsFeatureEnabled = static () => MineResourcesSettings.Enabled,
        IsBotActive = MineResourcesCoordinator.IsBotMining,
        GetRangeMeters = static () => MineResourcesSettings.RangeMeters,
        RequestToggle = MineResourcesNetworking.RequestToggle
    });

    public static void Unregister() => OutsideMissionCommandMenu.Unregister(MineResourcesCommandId);
}
