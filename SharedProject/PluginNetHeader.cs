namespace ImprovedBots;

/// <summary>
/// Unified network message headers for all ImprovedBots features.
/// Barotrauma's <c>IGameNetwork.RegisterNetworkHeaders</c> allows a single header enum per plugin.
/// </summary>
public enum PluginNetHeader
{
    LoadoutSyncAll,
    LoadoutClientUpsert,
    LoadoutClientDelete,
    LoadoutClientResetDefaults,
    LoadoutClientToggleAssignment,
    LoadoutClientGearUp,
    LoadoutClientCancelGearUp,
    LoadoutSyncGearUpActive,

    AutoBuildSyncAll,
    AutoBuildSyncStatus,
    AutoBuildClientUpdateConfig,
    AutoBuildClientUpsertPreset,
    AutoBuildClientDeletePreset,
    AutoBuildClientLoadPreset,
    AutoBuildSyncActiveBots,
    AutoBuildClientCancelBotJob,

    LootCorpsesClientCommand,
    LootCorpsesSyncActive,

    LootClientTagItem,
    LootSyncTaggedItems,
    LootClientToggleLooter,
    LootSyncLooters,
    LootSyncActive,

    MineResourcesClientCommand,
    MineResourcesSyncActive
}