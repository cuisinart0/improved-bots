using ImprovedBots.Client.Commands;
using ImprovedBots.Commands;
using ImprovedBots.LootCorpses;
using Barotrauma;

namespace ImprovedBots.Client.LootCorpses;

/// <summary>
/// Registers the "Loot corpses" command in the extended radial command menu.
/// </summary>
internal static class LootCorpsesMenu
{
    public static readonly Identifier LootCorpsesCommandId = "improvedbots.lootcorpses".ToIdentifier();

    public static void Register() => OutsideMissionCommandMenu.Register(new OutsideMissionCommandSpec
    {
        Id = LootCorpsesCommandId,
        NameKey = "improvedbots.command.lootcorpses",
        DescriptionKey = "improvedbots.command.lootcorpses.description",
        ActiveDescriptionKey = "improvedbots.command.lootcorpses.active.description",
        FallbackName = "Loot corpses",
        FallbackActiveDescription = "Currently looting corpses. Click to recall this bot back to the sub.",
        FallbackIdleDescription = static range => $"Order this bot to go outside and loot corpses within {range} m of the sub.",
        Icon = ExtendedCommandDefaults.LootCorpsesIcon,
        Order = 13,
        IsFeatureEnabled = static () => LootCorpsesSettings.Enabled,
        IsBotActive = LootCorpsesCoordinator.IsBotLooting,
        GetRangeMeters = static () => LootCorpsesSettings.RangeMeters,
        RequestToggle = LootCorpsesNetworking.RequestToggle
    });

    public static void Unregister() => OutsideMissionCommandMenu.Unregister(LootCorpsesCommandId);
}
