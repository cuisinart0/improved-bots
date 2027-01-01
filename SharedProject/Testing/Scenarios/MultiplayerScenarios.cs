#if DEBUG
#if CLIENT
using ImprovedBots.AutoBuild;
using ImprovedBots.AwayTeam;
using ImprovedBots.Client.UI;
using ImprovedBots.Common;
using ImprovedBots.Loadout;
using ImprovedBots.Loot;
using ImprovedBots.LootCorpses;
using ImprovedBots.MineResources;
using ImprovedBots.Settings;
using Barotrauma;
using Barotrauma.Plugins;
#endif

namespace ImprovedBots.Testing.Scenarios;

/// <summary>
/// Multiplayer-client scenarios that verify client/server round trips against a local dedicated server.
/// </summary>
[System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.All)]
internal static class MultiplayerScenarios
{
    public static void Register()
    {
#if CLIENT
        GameTestRegistry.Register(new GameTest
        {
            Name = "mp.join_sync",
            Description = "A connected multiplayer client receives join snapshots for loadouts, Auto-Build, and crew, and can manage bots.",
            TimeoutSeconds = 15f,
            MultiplayerClientOnly = true,
            Run = JoinSync
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "mp.hud_editor_buttons_left_aligned",
            Description = "On a multiplayer client, Bot Loadouts and Auto-Build HUD icons sit next to the vanilla top-left toggle buttons.",
            TimeoutSeconds = 10f,
            MultiplayerClientOnly = true,
            Run = HudEditorButtonsLeftAligned
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "autobuild.mp_config_preset_roundtrip",
            Description = "On a multiplayer client, Auto-Build quality threshold, status snapshots, preset load, and preset delete round-trip through the dedicated server.",
            TimeoutSeconds = 30f,
            MultiplayerClientOnly = true,
            Run = AutoBuildConfigPresetRoundtrip
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "loadout.mp_editor_assignment_gearup_sync",
            Description = "On a multiplayer client, Loadout editor create/delete, assignment, and Gear up start/cancel round-trip through the dedicated server.",
            TimeoutSeconds = 30f,
            MultiplayerClientOnly = true,
            Run = LoadoutEditorAssignmentGearUpSync
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "loot.mp_looter_and_tag_sync",
            Description = "On a multiplayer client, looter assign/unassign and tagging an outside item round-trip through the dedicated server.",
            TimeoutSeconds = 30f,
            MultiplayerClientOnly = true,
            Run = LootLooterAndTagSync
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "loot.mp_active_mission_sync",
            Description = "On a multiplayer client, assigning a looter to tagged outside loot makes the client see the bot as actively looting.",
            TimeoutSeconds = 45f,
            MultiplayerClientOnly = true,
            Run = LootActiveMissionSync
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "mineresources.mp_command_sync",
            Description = "On a multiplayer client, a Gather resources order is accepted by the dedicated server and either starts or refuses in chat.",
            TimeoutSeconds = 20f,
            MultiplayerClientOnly = true,
            Run = MineResourcesCommandSync
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "lootcorpses.mp_command_sync",
            Description = "On a multiplayer client, a Loot corpses order is accepted by the dedicated server and either starts or refuses in chat.",
            TimeoutSeconds = 20f,
            MultiplayerClientOnly = true,
            Run = LootCorpsesCommandSync
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "settings.mp_loot_range_sync",
            Description = "On a multiplayer client, changing the server-authoritative Loot Range setting updates the dedicated server and remains applied on the client.",
            TimeoutSeconds = 20f,
            MultiplayerClientOnly = true,
            Run = LootRangeSettingSync
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "settings.mp_awayteam_hidden",
            Description = "On a multiplayer client, Away Team Mod Settings rows stay hidden because the feature is singleplayer-only.",
            TimeoutSeconds = 10f,
            MultiplayerClientOnly = true,
            Run = AwayTeamSettingsHidden
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "settings.mp_autobuild_grace_gated",
            Description = "On a multiplayer client, the Auto-Build grace slider is greyed out while the Auto-Build master toggle is off.",
            TimeoutSeconds = 20f,
            MultiplayerClientOnly = true,
            Run = AutoBuildGraceGated
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "loot.mp_hear_range_rejects_order",
            Description = "On a multiplayer client, assigning a looter is rejected while the issuer cannot be heard, then succeeds after hearing is restored.",
            TimeoutSeconds = 40f,
            MultiplayerClientOnly = true,
            Run = LootHearRangeRejectsOrder
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "mp.disconnect_clears_session",
            Description = "Disconnecting a multiplayer client clears ImprovedBots session caches, then reconnecting restores the join snapshot.",
            TimeoutSeconds = 90f,
            MultiplayerClientOnly = true,
            Run = DisconnectClearsSession
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "loot.mp_join_mid_mission_sync",
            Description = "A multiplayer client that reconnects during an active loot mission receives the active-looting join snapshot.",
            TimeoutSeconds = 90f,
            MultiplayerClientOnly = true,
            Run = LootJoinMidMissionSync
        });
#endif
    }

#if CLIENT
    private static IEnumerable<GameTestWait?> JoinSync(GameTestContext ctx)
    {
        ctx.RequireMultiplayerClientRound();
        ctx.Assert(BotPermissions.CanLocalClientManageBots(), "Multiplayer client cannot manage bots.");
        ctx.RequireBot();
        ctx.Assert(LoadoutRegistry.GetAll().Count > 0, "Loadout join sync did not populate any presets.");
        ctx.Assert(AutoBuildRegistry.GetConfig() != null, "Auto-Build join sync did not populate a config.");
        yield break;
    }

    private static IEnumerable<GameTestWait?> HudEditorButtonsLeftAligned(GameTestContext ctx)
    {
        ctx.RequireMultiplayerClientRound();
        yield return GameTestWait.Until(
            () => HudEditorButtons.TryGetVisibleButtonRects(out _, out _),
            5f,
            "HUD editor buttons visible");
        ScenarioHelpers.AssertHudEditorButtonsLeftAligned(ctx);
    }

    private static IEnumerable<GameTestWait?> AutoBuildConfigPresetRoundtrip(GameTestContext ctx)
    {
        ctx.RequireMultiplayerClientRound();
        ctx.Assert(BotPermissions.CanLocalClientManageBots(), "Multiplayer client cannot manage bots; Auto-Build edits would be ignored.");

        var original = AutoBuildRegistry.GetConfig().Clone();
        const string presetName = "MpConfigHarness";
        ctx.OnCleanup(() =>
        {
            ImprovedBots.Client.AutoBuild.AutoBuildEditor.Close();
            AutoBuildNetworking.RequestUpdateConfig(original);
            foreach (var preset in AutoBuildRegistry.GetPresets())
            {
                if (string.Equals(preset.Name, presetName, StringComparison.OrdinalIgnoreCase))
                {
                    AutoBuildNetworking.RequestDeletePreset(preset.Id);
                }
            }
        });

        ImprovedBots.Client.AutoBuild.AutoBuildEditor.Open();
        ctx.Assert(ImprovedBots.Client.AutoBuild.AutoBuildEditor.IsOpen, "Auto-Build editor did not open on the multiplayer client.");

        int targetThreshold = original.QualityThresholdPercent == 55 ? 60 : 55;
        ImprovedBots.Client.AutoBuild.AutoBuildEditor.SetQualityThresholdForTesting(targetThreshold);
        yield return GameTestWait.Until(
            () => AutoBuildRegistry.GetConfig().QualityThresholdPercent == targetThreshold,
            8f,
            "server sync after quality threshold edit");
        ctx.Assert(
            AutoBuildRegistry.GetConfig().QualityThresholdPercent == targetThreshold,
            "Quality threshold did not sync back from the server.");

        const string prefabId = "weldingtool";
        ImprovedBots.Client.AutoBuild.AutoBuildEditor.AddEntryForTesting(prefabId);
        yield return GameTestWait.Until(
            () => AutoBuildRegistry.GetConfig().Entries.Exists(e => string.Equals(e.PrefabId, prefabId, StringComparison.OrdinalIgnoreCase)),
            8f,
            "server sync after add item");
        yield return GameTestWait.Until(
            () => AutoBuildNetworking.GetLatestStatuses().Any(s => string.Equals(s.PrefabId, prefabId, StringComparison.OrdinalIgnoreCase)),
            10f,
            "Auto-Build status snapshot for added entry");
        ctx.Assert(
            AutoBuildNetworking.GetLatestStatuses().Any(s => string.Equals(s.PrefabId, prefabId, StringComparison.OrdinalIgnoreCase)),
            "Auto-Build status snapshot for the added entry did not sync from the server.");

        ImprovedBots.Client.AutoBuild.AutoBuildEditor.SavePresetForTesting(presetName);
        yield return GameTestWait.Until(
            () => AutoBuildRegistry.GetPresets().Any(p => string.Equals(p.Name, presetName, StringComparison.OrdinalIgnoreCase)),
            8f,
            "server sync after save preset");

        var saved = AutoBuildRegistry.GetPresets().FirstOrDefault(p => string.Equals(p.Name, presetName, StringComparison.OrdinalIgnoreCase));
        ctx.Assert(saved != null, "Saved Auto-Build preset did not sync back from the server.");

        var cleared = original.Clone();
        AutoBuildNetworking.RequestUpdateConfig(cleared);
        yield return GameTestWait.Until(
            () => AutoBuildRegistry.GetConfig().Entries.TrueForAll(e => !string.Equals(e.PrefabId, prefabId, StringComparison.OrdinalIgnoreCase)) &&
                  AutoBuildRegistry.GetConfig().QualityThresholdPercent == original.QualityThresholdPercent,
            8f,
            "server sync after restoring original Auto-Build config");

        ImprovedBots.Client.AutoBuild.AutoBuildEditor.LoadPresetForTesting(saved!.Id);
        yield return GameTestWait.Until(
            () => AutoBuildRegistry.GetConfig().Entries.Exists(e => string.Equals(e.PrefabId, prefabId, StringComparison.OrdinalIgnoreCase)) &&
                  AutoBuildRegistry.GetConfig().QualityThresholdPercent == targetThreshold,
            8f,
            "server sync after load preset");
        ctx.Assert(
            AutoBuildRegistry.GetConfig().Entries.Exists(e => string.Equals(e.PrefabId, prefabId, StringComparison.OrdinalIgnoreCase)),
            "Loading the Auto-Build preset did not restore the added entry from the server.");

        ImprovedBots.Client.AutoBuild.AutoBuildEditor.DeletePresetForTesting(saved.Id);
        yield return GameTestWait.Until(
            () => AutoBuildRegistry.GetPresets().All(p => !string.Equals(p.Name, presetName, StringComparison.OrdinalIgnoreCase)),
            8f,
            "server sync after delete preset");
        ctx.Assert(
            AutoBuildRegistry.GetPresets().All(p => !string.Equals(p.Name, presetName, StringComparison.OrdinalIgnoreCase)),
            "Deleted Auto-Build preset was still present after server sync.");
    }

    private static IEnumerable<GameTestWait?> LoadoutEditorAssignmentGearUpSync(GameTestContext ctx)
    {
        ctx.RequireMultiplayerClientRound();
        ctx.Assert(BotPermissions.CanLocalClientManageBots(), "Multiplayer client cannot manage bots; Loadout edits would be ignored.");

        var bot = ctx.RequireBot();
        ctx.Assert(bot.Info != null, "Crew bot is missing CharacterInfo.");
        int charKey = CrewHelpers.GetCharacterKey(bot.Info!);
        var originalAssigned = LoadoutAssignments.GetAssignedIds(bot.Info).ToList();
        const string loadoutName = "MpHarnessLoadout";
        string? createdId = null;

        ctx.OnCleanup(() =>
        {
            ImprovedBots.Client.Loadout.LoadoutEditor.Close();
            LoadoutNetworking.RequestCancelGearUp(bot);
            if (createdId != null)
            {
                LoadoutNetworking.RequestSetAssignment(bot.Info!, createdId, assign: false);
                LoadoutNetworking.RequestDelete(createdId);
            }
            foreach (string id in originalAssigned)
            {
                LoadoutNetworking.RequestSetAssignment(bot.Info!, id, assign: true);
            }
        });

        ImprovedBots.Client.Loadout.LoadoutEditor.Open();
        ctx.Assert(ImprovedBots.Client.Loadout.LoadoutEditor.IsOpen, "Loadout editor did not open on the multiplayer client.");

        string fetchPrefabId = RequireFetchableLoadoutItem(ctx, bot);
        createdId = ImprovedBots.Client.Loadout.LoadoutEditor.CreateLoadoutForTesting(loadoutName, fetchPrefabId);
        yield return GameTestWait.Until(
            () => LoadoutRegistry.GetAll().Any(l => string.Equals(l.Name, loadoutName, StringComparison.OrdinalIgnoreCase)),
            8f,
            "server sync after creating loadout");
        var created = LoadoutRegistry.GetAll().FirstOrDefault(l => string.Equals(l.Name, loadoutName, StringComparison.OrdinalIgnoreCase));
        ctx.Assert(created != null, "Created loadout did not sync back from the server.");
        createdId = created!.Id;
        ctx.Assert(
            created.Items.Exists(e => string.Equals(e.PrefabId, fetchPrefabId, StringComparison.OrdinalIgnoreCase)),
            "Created loadout did not keep the requested item after server sync.");

        LoadoutNetworking.RequestSetAssignment(bot.Info!, createdId, assign: true);
        yield return GameTestWait.Until(
            () => LoadoutAssignments.IsAssigned(bot.Info, createdId),
            8f,
            "server sync after assigning loadout");
        ctx.Assert(LoadoutAssignments.IsAssigned(bot.Info, createdId), "Loadout assignment did not sync back from the server.");

        LoadoutNetworking.RequestGearUp(bot);
        yield return GameTestWait.Until(
            () => LoadoutNetworking.IsClientBotGearingUp(bot.ID),
            8f,
            "server sync after Gear up");
        ctx.Assert(LoadoutNetworking.IsClientBotGearingUp(bot.ID), "Gear up active state did not sync back from the server.");

        LoadoutNetworking.RequestCancelGearUp(bot);
        yield return GameTestWait.Until(
            () => !LoadoutNetworking.IsClientBotGearingUp(bot.ID),
            8f,
            "server sync after cancel Gear up");
        ctx.Assert(!LoadoutNetworking.IsClientBotGearingUp(bot.ID), "Gear up cancel did not sync back from the server.");

        LoadoutNetworking.RequestSetAssignment(bot.Info!, createdId, assign: false);
        yield return GameTestWait.Until(
            () => !LoadoutAssignments.IsAssigned(bot.Info, createdId),
            8f,
            "server sync after unassigning loadout");

        ImprovedBots.Client.Loadout.LoadoutEditor.DeleteLoadoutForTesting(createdId);
        yield return GameTestWait.Until(
            () => LoadoutRegistry.GetById(createdId) == null,
            8f,
            "server sync after deleting loadout");
        ctx.Assert(LoadoutRegistry.GetById(createdId) == null, "Deleted loadout was still present after server sync.");
        createdId = null;
    }

    private static IEnumerable<GameTestWait?> LootLooterAndTagSync(GameTestContext ctx)
    {
        ctx.RequireMultiplayerClientRound();
        Character? bot = null;
        yield return GameTestWait.Until(
            () => (bot = FindHearableBot()) != null,
            10f,
            "hearable crew bot on multiplayer client");
        bot = RequireHearableBot(ctx);
        string? crewKey = LootCoordinator.GetCrewKey(bot);
        ctx.Assert(!string.IsNullOrEmpty(crewKey), "Crew bot is missing a loot roster key.");

        ushort taggedId = 0;
        ctx.OnCleanup(() =>
        {
            LootNetworking.RequestSetLooter(bot, Character.Controlled, assign: false);
            if (taggedId != 0)
            {
                var tagged = Entity.FindEntityByID(taggedId);
                if (tagged != null)
                {
                    LootNetworking.RequestSetTag(tagged, Character.Controlled, tag: false);
                }
                _ = MultiplayerTestSupport.PostServerAsync<ServerRemoveEntityResult>("/removeentity", new { id = taggedId });
            }
        });

        LootNetworking.RequestSetLooter(bot, Character.Controlled, assign: true);
        yield return GameTestWait.Until(
            () => LootCoordinator.IsLooter(bot),
            8f,
            "server sync after assigning looter");
        ctx.Assert(LootCoordinator.IsLooter(bot), "Looter assignment did not sync back from the server.");

        LootNetworking.RequestSetLooter(bot, Character.Controlled, assign: false);
        yield return GameTestWait.Until(
            () => !LootCoordinator.IsLooter(bot),
            8f,
            "server sync after unassigning looter");
        ctx.Assert(!LootCoordinator.IsLooter(bot), "Looter unassign did not sync back from the server.");

        const string prefabId = "weldingfueltank";
        var previousIds = MultiplayerTestSupport.SnapshotItemIds();
        var spawnTask = MultiplayerTestSupport.PostServerAsync<ServerSpawnOutsideResult>("/spawnoutside", new { prefab = prefabId });
        yield return GameTestWait.Until(() => spawnTask.IsCompleted, 8f, "server spawn outside item");
        ctx.Assert(!spawnTask.IsFaulted, spawnTask.Exception?.GetBaseException().Message ?? "Server failed to spawn an outside item.");
        ctx.Assert(spawnTask.Result.Queued, "Server did not queue the outside item spawn.");

        Item? spawned = null;
        yield return GameTestWait.Until(
            () => (spawned = MultiplayerTestSupport.FindNewOutsideItem(prefabId, previousIds)) != null,
            8f,
            "spawned outside item appears on client");
        ctx.Assert(spawned != null, "Spawned outside item never appeared on the multiplayer client.");
        taggedId = spawned!.ID;
        ctx.Assert(LootHelpers.CanTagForLooting(spawned, Character.Controlled), "Spawned outside item was not eligible for loot tagging.");

        LootNetworking.RequestSetTag(spawned, Character.Controlled, tag: true);
        yield return GameTestWait.Until(
            () => TaggedLootRegistry.IsTagged(taggedId),
            8f,
            "server sync after tagging item");
        ctx.Assert(TaggedLootRegistry.IsTagged(taggedId), "Tagged loot item did not sync back from the server.");

        LootNetworking.RequestSetTag(spawned, Character.Controlled, tag: false);
        yield return GameTestWait.Until(
            () => !TaggedLootRegistry.IsTagged(taggedId),
            8f,
            "server sync after untagging item");
        ctx.Assert(!TaggedLootRegistry.IsTagged(taggedId), "Untagged loot item was still tagged after server sync.");
    }

    private static IEnumerable<GameTestWait?> LootActiveMissionSync(GameTestContext ctx)
    {
        ctx.RequireMultiplayerClientRound();
        Character? bot = null;
        yield return GameTestWait.Until(
            () => (bot = FindHearableBot()) != null,
            10f,
            "hearable crew bot on multiplayer client");
        bot = RequireHearableBot(ctx);
        ushort taggedId = 0;
        ctx.OnCleanup(() =>
        {
            LootNetworking.RequestSetLooter(bot, Character.Controlled, assign: false);
            if (taggedId != 0)
            {
                var tagged = Entity.FindEntityByID(taggedId);
                if (tagged != null)
                {
                    LootNetworking.RequestSetTag(tagged, Character.Controlled, tag: false);
                }
                _ = MultiplayerTestSupport.PostServerAsync<ServerRemoveEntityResult>("/removeentity", new { id = taggedId });
            }
        });

        const string prefabId = "weldingfueltank";
        var previousIds = MultiplayerTestSupport.SnapshotItemIds();
        var spawnTask = MultiplayerTestSupport.PostServerAsync<ServerSpawnOutsideResult>("/spawnoutside", new { prefab = prefabId });
        yield return GameTestWait.Until(() => spawnTask.IsCompleted, 8f, "server spawn outside item");
        ctx.Assert(!spawnTask.IsFaulted, spawnTask.Exception?.GetBaseException().Message ?? "Server failed to spawn an outside item.");
        ctx.Assert(spawnTask.Result.Queued, "Server did not queue the outside item spawn.");

        Item? spawned = null;
        yield return GameTestWait.Until(
            () => (spawned = MultiplayerTestSupport.FindNewOutsideItem(prefabId, previousIds)) != null,
            8f,
            "spawned outside item appears on client");
        ctx.Assert(spawned != null, "Spawned outside item never appeared on the multiplayer client.");
        taggedId = spawned!.ID;
        ctx.Assert(LootHelpers.CanTagForLooting(spawned, Character.Controlled), "Spawned outside item was not eligible for loot tagging.");

        LootNetworking.RequestSetTag(spawned, Character.Controlled, tag: true);
        yield return GameTestWait.Until(
            () => TaggedLootRegistry.IsTagged(taggedId),
            8f,
            "server sync after tagging item");
        ctx.Assert(TaggedLootRegistry.IsTagged(taggedId), "Tagged loot item did not sync back from the server.");

        LootNetworking.RequestSetLooter(bot, Character.Controlled, assign: true);
        yield return GameTestWait.Until(
            () => LootCoordinator.IsLooter(bot),
            8f,
            "server sync after assigning looter");
        ctx.Assert(LootCoordinator.IsLooter(bot), "Looter assignment did not sync back from the server.");

        yield return GameTestWait.Until(
            () => LootCoordinator.IsBotActivelyLooting(bot),
            20f,
            "client sees active loot mission");
        ctx.Assert(
            LootCoordinator.IsBotActivelyLooting(bot),
            "Multiplayer client never saw the assigned looter as actively looting.");

        LootNetworking.RequestSetLooter(bot, Character.Controlled, assign: false);
        yield return GameTestWait.Until(
            () => !LootCoordinator.IsLooter(bot),
            8f,
            "server sync after unassigning active looter");
        LootNetworking.RequestSetTag(spawned, Character.Controlled, tag: false);
        yield return GameTestWait.Until(
            () => !TaggedLootRegistry.IsTagged(taggedId),
            8f,
            "server sync after untagging active loot");
    }

    private static IEnumerable<GameTestWait?> AwayTeamSettingsHidden(GameTestContext ctx)
    {
        ctx.RequireMultiplayerClientRound();
        var settings = Plugin.GetPluginService<ISettingsService>();
        ctx.Assert(settings != null, "ISettingsService is not available.");

        var header = settings!.RetrieveSetting<HeaderSetting>(AwayTeamSettings.HeaderSettingId);
        var enabled = settings.RetrieveSetting<BooleanSetting>(AwayTeamSettings.EnabledSettingId);
        var follow = settings.RetrieveSetting<FloatSetting>(AwayTeamSettings.FollowDistanceSettingId);
        ctx.Assert(header != null && enabled != null && follow != null, "Away Team settings are not registered.");
        ctx.Assert(!header!.ShowInUI, "Away Team header should be hidden in multiplayer.");
        ctx.Assert(!enabled!.ShowInUI, "Away Team master toggle should be hidden in multiplayer.");
        ctx.Assert(!follow!.ShowInUI, "Away Team follow distance should be hidden in multiplayer.");
        ctx.Assert(!AwayTeamVanillaPatches.IsApplied, "Away Team Harmony patches should not be installed in multiplayer.");
        yield break;
    }

    private static IEnumerable<GameTestWait?> AutoBuildGraceGated(GameTestContext ctx)
    {
        ctx.RequireMultiplayerClientRound();
        ctx.Assert(BotPermissions.CanLocalClientManageBots(), "Multiplayer client cannot manage bots; Auto-Build settings would be ignored.");

        var settings = Plugin.GetPluginService<ISettingsService>();
        ctx.Assert(settings != null, "ISettingsService is not available.");
        var enabled = settings!.RetrieveSetting<BooleanSetting>(AutoBuildSettings.EnabledSettingId);
        var grace = settings.RetrieveSetting<FloatSetting>(AutoBuildSettings.BestBotGraceSettingId);
        ctx.Assert(enabled != null && grace != null, "Auto-Build settings are not registered.");

        bool original = enabled!.Value;
        var client = GameMain.Client?.MyClient;
        ctx.OnCleanup(() =>
        {
            if (enabled.Value != original)
            {
                enabled.Set(newValue: original);
            }
        });

        ctx.Assert(
            grace!.IsAllowedToSet(grace, client),
            "Auto-Build grace should be editable while the master toggle is on.");

        enabled.Set(newValue: false);
        yield return GameTestWait.Until(
            () => !enabled.Value,
            8f,
            "Auto-Build master toggle off");
        ctx.Assert(!enabled.Value, "Auto-Build master toggle did not turn off.");
        ctx.Assert(
            !grace.IsAllowedToSet(grace, client),
            "Auto-Build grace stayed editable after the master toggle was turned off.");

        enabled.Set(newValue: true);
        yield return GameTestWait.Until(
            () => enabled.Value,
            8f,
            "Auto-Build master toggle restore");
        ctx.Assert(enabled.Value, "Auto-Build master toggle did not restore.");
        ctx.Assert(
            grace.IsAllowedToSet(grace, client),
            "Auto-Build grace should be editable again after restoring the master toggle.");
        if (!original)
        {
            enabled.Set(newValue: false);
        }
    }

    private static IEnumerable<GameTestWait?> MineResourcesCommandSync(GameTestContext ctx)
    {
        ctx.RequireMultiplayerClientRound();
        yield return GameTestWait.Until(
            () => FindHearableBot() != null,
            10f,
            "hearable crew bot on multiplayer client");
        var bot = RequireHearableBot(ctx);
        ctx.OnCleanup(() => MineResourcesNetworking.RequestToggle(bot, Character.Controlled, cancel: true));

        if (MineResourcesCoordinator.IsBotMining(bot))
        {
            MineResourcesNetworking.RequestToggle(bot, Character.Controlled, cancel: true);
            yield return GameTestWait.Until(
                () => !MineResourcesCoordinator.IsBotMining(bot),
                8f,
                "idle miner before Gather resources order");
        }

        string noResources = Localization.Get("improvedbots.mineresources.chat.noresources", "No resources to gather within [range] m of the sub.");
        string tooHurt = Localization.Get("improvedbots.mineresources.chat.toohurtstart", "I'm too hurt to go outside and gather resources!");
        string order = Localization.Get("improvedbots.mineresources.chat.order", "[bot], go gather nearby resources!");
        string starting = Localization.Get("improvedbots.mineresources.chat.starting", "Heading out to gather nearby resources.");
        MineResourcesNetworking.RequestToggle(bot, Character.Controlled, cancel: false);
        yield return GameTestWait.Until(
            () => MineResourcesCoordinator.IsBotMining(bot) ||
                  ChatContainsLocalized(noResources) ||
                  MultiplayerTestSupport.ChatContains(tooHurt) ||
                  ChatContainsOrder(order, bot) ||
                  ChatContainsSpeech(starting),
            10f,
            "server response to Gather resources order");

        if (MineResourcesCoordinator.IsBotMining(bot) || ChatContainsOrder(order, bot) || ChatContainsSpeech(starting))
        {
            MineResourcesNetworking.RequestToggle(bot, Character.Controlled, cancel: true);
            yield return GameTestWait.Until(
                () => !MineResourcesCoordinator.IsBotMining(bot),
                8f,
                "server sync after recalling miner");
        }
        else
        {
            ctx.Assert(
                ChatContainsLocalized(noResources) ||
                MultiplayerTestSupport.ChatContains(tooHurt) ||
                ChatContainsOrder(order, bot) ||
                ChatContainsSpeech(starting),
                "Gather resources order was neither started nor refused in chat.");
        }
    }

    private static IEnumerable<GameTestWait?> LootCorpsesCommandSync(GameTestContext ctx)
    {
        ctx.RequireMultiplayerClientRound();
        yield return GameTestWait.Until(
            () => FindHearableBot() != null,
            10f,
            "hearable crew bot on multiplayer client");
        var bot = RequireHearableBot(ctx);
        ctx.OnCleanup(() => LootCorpsesNetworking.RequestToggle(bot, Character.Controlled, cancel: true));

        if (LootCorpsesCoordinator.IsBotLooting(bot))
        {
            LootCorpsesNetworking.RequestToggle(bot, Character.Controlled, cancel: true);
            yield return GameTestWait.Until(
                () => !LootCorpsesCoordinator.IsBotLooting(bot),
                8f,
                "idle corpse looter before Loot corpses order");
        }

        string noCorpses = Localization.Get("improvedbots.lootcorpses.chat.nocorpses", "No corpses to loot within [range] m of the sub.");
        string tooHurt = Localization.Get("improvedbots.lootcorpses.chat.toohurtstart", "I'm too hurt to go outside and loot!");
        string order = Localization.Get("improvedbots.lootcorpses.chat.order", "[bot], go loot those corpses!");
        string starting = Localization.Get("improvedbots.lootcorpses.chat.starting", "Heading out to loot nearby corpses.");
        LootCorpsesNetworking.RequestToggle(bot, Character.Controlled, cancel: false);
        yield return GameTestWait.Until(
            () => LootCorpsesCoordinator.IsBotLooting(bot) ||
                  ChatContainsLocalized(noCorpses) ||
                  MultiplayerTestSupport.ChatContains(tooHurt) ||
                  ChatContainsOrder(order, bot) ||
                  ChatContainsSpeech(starting),
            10f,
            "server response to Loot corpses order");

        if (LootCorpsesCoordinator.IsBotLooting(bot) || ChatContainsOrder(order, bot) || ChatContainsSpeech(starting))
        {
            LootCorpsesNetworking.RequestToggle(bot, Character.Controlled, cancel: true);
            yield return GameTestWait.Until(
                () => !LootCorpsesCoordinator.IsBotLooting(bot),
                8f,
                "server sync after recalling corpse looter");
        }
        else
        {
            ctx.Assert(
                ChatContainsLocalized(noCorpses) ||
                MultiplayerTestSupport.ChatContains(tooHurt) ||
                ChatContainsOrder(order, bot) ||
                ChatContainsSpeech(starting),
                "Loot corpses order was neither started nor refused in chat.");
        }
    }

    /// <summary>Picks a sub item the bot does not already carry so Gear up stays active long enough to sync.</summary>
    private static string RequireFetchableLoadoutItem(GameTestContext ctx, Character bot)
    {
        string[] candidates = ["wrench", "screwdriver", "weldingtool", "flashlight", "crowbar"];
        foreach (string prefabId in candidates)
        {
            bool botHas = bot.Inventory != null && bot.Inventory.FindItemByIdentifier(prefabId.ToIdentifier()) != null;
            if (botHas) { continue; }

            bool onSub = Item.ItemList.Exists(item =>
                item != null &&
                !item.Removed &&
                item.Submarine == Submarine.MainSub &&
                string.Equals(item.Prefab.Identifier.Value, prefabId, StringComparison.OrdinalIgnoreCase) &&
                item.GetRootInventoryOwner() is not Character);
            if (onSub) { return prefabId; }
        }

        throw ctx.Fail("No fetchable loadout item was found aboard the sub for the Gear up round-trip.");
    }

    /// <summary>Matches a localized chat template, ignoring the substituted range value.</summary>
    private static bool ChatContainsLocalized(string template)
    {
        string fragment = template;
        int placeholder = fragment.IndexOf("[range]", StringComparison.Ordinal);
        if (placeholder >= 0)
        {
            fragment = fragment[..placeholder].Trim();
        }
        if (string.IsNullOrWhiteSpace(fragment))
        {
            fragment = template;
        }
        return MultiplayerTestSupport.ChatContains(fragment);
    }

    private static bool ChatContainsOrder(string template, Character bot)
    {
        string fragment = template.Replace("[bot]", bot.Name, StringComparison.Ordinal);
        if (MultiplayerTestSupport.ChatContains(fragment)) { return true; }

        int comma = template.IndexOf(',', StringComparison.Ordinal);
        return comma >= 0 && MultiplayerTestSupport.ChatContains(template[(comma + 1)..].Trim());
    }

    private static bool ChatContainsSpeech(string template)
    {
        if (MultiplayerTestSupport.ChatContains(template)) { return true; }

        // Distance garbles interior letters. Keep a distinctive tail so leftover lines from
        // other orders cannot satisfy this wait.
        string fragment = template.Trim();
        int lastSpace = fragment.LastIndexOf(' ');
        if (lastSpace > 0 && lastSpace < fragment.Length - 1)
        {
            fragment = fragment[lastSpace..].TrimEnd('.', '!');
        }

        return fragment.Length >= 5 && MultiplayerTestSupport.ChatContains(fragment);
    }

    private static IEnumerable<GameTestWait?> LootRangeSettingSync(GameTestContext ctx)
    {
        ctx.RequireMultiplayerClientRound();
        ctx.Assert(BotPermissions.CanLocalClientManageBots(), "Multiplayer client cannot manage bots; server-authoritative settings would be ignored.");

        var settings = Plugin.GetPluginService<ISettingsService>();
        ctx.Assert(settings != null, "ISettingsService is not available.");
        var setting = settings!.RetrieveSetting<FloatSetting>(LootSettings.RangeSettingId);
        ctx.Assert(setting != null, "Loot Range setting is not registered.");

        float original = setting!.Value;
        float target = original < 120f ? 125f : 115f;
        ctx.OnCleanup(() => setting.Set(original));

        setting.Set(target);
        yield return GameTestWait.Until(
            () => Math.Abs(LootSettings.RangeMeters - target) < 0.1f,
            8f,
            "client Loot Range value after edit");

        Task<ServerModState>? stateTask = null;
        yield return GameTestWait.Until(
            () =>
            {
                if (stateTask == null || stateTask.IsCompleted)
                {
                    if (stateTask is { IsCompletedSuccessfully: true } &&
                        Math.Abs(stateTask.Result.LootRange - target) < 0.1f)
                    {
                        return true;
                    }
                    stateTask = MultiplayerTestSupport.GetServerAsync<ServerModState>("/modstate");
                }
                return false;
            },
            8f,
            "server Loot Range after client edit");

        ctx.Assert(stateTask is { IsCompletedSuccessfully: true }, "Failed to read Loot Range from the dedicated server.");
        ctx.Assert(
            Math.Abs(stateTask!.Result.LootRange - target) < 0.1f,
            "Dedicated server did not apply the client's Loot Range edit.");

        setting.Set(original);
        yield return GameTestWait.Until(
            () => Math.Abs(LootSettings.RangeMeters - original) < 0.1f,
            8f,
            "client Loot Range restore");
    }

    private static IEnumerable<GameTestWait?> LootHearRangeRejectsOrder(GameTestContext ctx)
    {
        ctx.RequireMultiplayerClientRound();
        Character? bot = null;
        yield return GameTestWait.Until(
            () => (bot = Character.CharacterList.Find(c => !c.Removed && !c.IsDead && c.IsBot && c.TeamID == CharacterTeamType.Team1)) != null,
            10f,
            "alive crew bot on multiplayer client");
        bot = ctx.RequireBot();
        ctx.OnCleanup(() =>
        {
            LootNetworking.RequestSetLooter(bot, Character.Controlled, assign: false);
            _ = MultiplayerTestSupport.PostServerAsync<ServerHearRestoreResult>("/restorehear");
        });

        var isolateTask = MultiplayerTestSupport.PostServerAsync<ServerHearIsolationResult>("/isolatehear");
        yield return GameTestWait.Until(() => isolateTask.IsCompleted, 8f, "server isolate hearing");
        ctx.Assert(!isolateTask.IsFaulted, isolateTask.Exception?.GetBaseException().Message ?? "Server failed to isolate hearing.");
        ctx.Assert(isolateTask.Result.Isolated, "Server did not isolate hearing.");

        yield return GameTestWait.Until(
            () => Character.Controlled != null && bot != null && !bot.CanHearCharacter(Character.Controlled),
            8f,
            "client bot cannot hear issuer");
        ctx.Assert(
            Character.Controlled != null && !bot.CanHearCharacter(Character.Controlled),
            "Bot could still hear the issuer after radio and distance isolation.");

        LootNetworking.RequestSetLooter(bot, Character.Controlled, assign: true);
        yield return GameTestWait.Seconds(3f);
        ctx.Assert(!LootCoordinator.IsLooter(bot), "Looter assignment synced even though the issuer could not be heard.");

        var restoreTask = MultiplayerTestSupport.PostServerAsync<ServerHearRestoreResult>("/restorehear");
        yield return GameTestWait.Until(() => restoreTask.IsCompleted, 8f, "server restore hearing");
        ctx.Assert(!restoreTask.IsFaulted, restoreTask.Exception?.GetBaseException().Message ?? "Server failed to restore hearing.");

        yield return GameTestWait.Until(
            () => Character.Controlled != null && bot.CanHearCharacter(Character.Controlled),
            8f,
            "client bot can hear issuer again");

        LootNetworking.RequestSetLooter(bot, Character.Controlled, assign: true);
        yield return GameTestWait.Until(
            () => LootCoordinator.IsLooter(bot),
            8f,
            "server sync after hearable looter assignment");
        ctx.Assert(LootCoordinator.IsLooter(bot), "Looter assignment did not sync after hearing was restored.");

        LootNetworking.RequestSetLooter(bot, Character.Controlled, assign: false);
        yield return GameTestWait.Until(
            () => !LootCoordinator.IsLooter(bot),
            8f,
            "server sync after unassigning hear-range looter");
    }

    private static IEnumerable<GameTestWait?> DisconnectClearsSession(GameTestContext ctx)
    {
        ctx.RequireMultiplayerClientRound();
        Character? bot = null;
        yield return GameTestWait.Until(
            () => (bot = FindHearableBot()) != null,
            10f,
            "hearable crew bot on multiplayer client");
        bot = RequireHearableBot(ctx);
        string? crewKey = LootCoordinator.GetCrewKey(bot);
        ctx.Assert(!string.IsNullOrEmpty(crewKey), "Crew key missing for disconnect cleanup bot.");

        ctx.OnCleanup(() =>
        {
            if (GameMain.Client == null)
            {
                MultiplayerTestSupport.ConnectToLocalServer();
            }
        });

        LootNetworking.RequestSetLooter(bot, Character.Controlled, assign: true);
        yield return GameTestWait.Until(
            () => LootCoordinator.IsLooter(bot),
            8f,
            "server sync after assigning looter before disconnect");
        ctx.Assert(LoadoutRegistry.GetAll().Count > 0, "Loadouts were not present before disconnect.");

        MultiplayerTestSupport.DisconnectFromLocalServer();
        yield return GameTestWait.Until(
            () => GameMain.Client == null && GameMain.GameSession == null,
            20f,
            "client leaves the multiplayer session after disconnect");

        ctx.Assert(!LootNetworking.IsClientLooter(crewKey), "Looter roster cache survived disconnect.");
        ctx.Assert(!LootNetworking.IsClientBotActivelyLooting(bot.ID), "Active loot cache survived disconnect.");

        foreach (var wait in ReconnectToRunningRound())
        {
            yield return wait;
        }
        ctx.RequireMultiplayerClientRound();

        Character? rejoinedBot = null;
        yield return GameTestWait.Until(
            () => (rejoinedBot = Character.CharacterList.Find(c => !c.Removed && !c.IsDead && c.IsBot && c.TeamID == CharacterTeamType.Team1)) != null,
            10f,
            "alive crew bot after reconnect");
        ctx.Assert(LoadoutRegistry.GetAll().Count > 0, "Loadout join snapshot did not restore after reconnect.");
        yield return GameTestWait.Until(
            () => LootCoordinator.IsLooter(rejoinedBot),
            10f,
            "looter roster join snapshot after reconnect");
        ctx.Assert(LootCoordinator.IsLooter(rejoinedBot), "Looter roster did not resync after reconnecting.");

        foreach (var wait in EnsureIssuerCanBeHeard(ctx, rejoinedBot!))
        {
            yield return wait;
        }

        LootNetworking.RequestSetLooter(rejoinedBot!, Character.Controlled, assign: false);
        yield return GameTestWait.Until(
            () => !LootCoordinator.IsLooter(rejoinedBot),
            8f,
            "server sync after unassigning reconnect looter");
    }

    private static IEnumerable<GameTestWait?> LootJoinMidMissionSync(GameTestContext ctx)
    {
        ctx.RequireMultiplayerClientRound();
        Character? bot = null;
        yield return GameTestWait.Until(
            () => (bot = FindHearableBot()) != null,
            10f,
            "hearable crew bot on multiplayer client");
        bot = RequireHearableBot(ctx);
        ushort taggedId = 0;
        ctx.OnCleanup(() =>
        {
            if (GameMain.Client == null)
            {
                MultiplayerTestSupport.ConnectToLocalServer();
            }

            if (bot != null && !bot.Removed)
            {
                LootNetworking.RequestSetLooter(bot, Character.Controlled, assign: false);
            }

            if (taggedId != 0)
            {
                var tagged = Entity.FindEntityByID(taggedId);
                if (tagged != null)
                {
                    LootNetworking.RequestSetTag(tagged, Character.Controlled, tag: false);
                }
                _ = MultiplayerTestSupport.PostServerAsync<ServerRemoveEntityResult>("/removeentity", new { id = taggedId });
            }
        });

        const string prefabId = "weldingfueltank";
        var previousIds = MultiplayerTestSupport.SnapshotItemIds();
        var spawnTask = MultiplayerTestSupport.PostServerAsync<ServerSpawnOutsideResult>("/spawnoutside", new { prefab = prefabId });
        yield return GameTestWait.Until(() => spawnTask.IsCompleted, 8f, "server spawn outside item");
        ctx.Assert(!spawnTask.IsFaulted, spawnTask.Exception?.GetBaseException().Message ?? "Server failed to spawn an outside item.");
        ctx.Assert(spawnTask.Result.Queued, "Server did not queue the outside item spawn.");

        Item? spawned = null;
        yield return GameTestWait.Until(
            () => (spawned = MultiplayerTestSupport.FindNewOutsideItem(prefabId, previousIds)) != null,
            8f,
            "spawned outside item appears on client");
        ctx.Assert(spawned != null, "Spawned outside item never appeared on the multiplayer client.");
        taggedId = spawned!.ID;

        LootNetworking.RequestSetTag(spawned, Character.Controlled, tag: true);
        yield return GameTestWait.Until(() => TaggedLootRegistry.IsTagged(taggedId), 8f, "server sync after tagging item");
        LootNetworking.RequestSetLooter(bot, Character.Controlled, assign: true);
        yield return GameTestWait.Until(() => LootCoordinator.IsLooter(bot), 8f, "server sync after assigning looter");
        yield return GameTestWait.Until(
            () => LootCoordinator.IsBotActivelyLooting(bot),
            20f,
            "client sees active loot mission before reconnect");

        MultiplayerTestSupport.DisconnectFromLocalServer();
        yield return GameTestWait.Until(
            () => GameMain.Client == null && GameMain.GameSession == null,
            20f,
            "client leaves the multiplayer session mid loot mission");
        ctx.Assert(!LootCoordinator.IsBotActivelyLooting(bot), "Active loot cache survived disconnect.");

        foreach (var wait in ReconnectToRunningRound())
        {
            yield return wait;
        }
        ctx.RequireMultiplayerClientRound();

        Character? rejoinedBot = null;
        yield return GameTestWait.Until(
            () => (rejoinedBot = FindBotByIdOrCrew(bot.ID)) != null,
            10f,
            "original looter after reconnect");
        bot = rejoinedBot;
        ctx.Assert(bot != null, "Original looter was missing after reconnect.");
        yield return GameTestWait.Until(
            () => LootCoordinator.IsBotActivelyLooting(bot),
            15f,
            "active loot join snapshot after reconnect");
        ctx.Assert(LootCoordinator.IsBotActivelyLooting(bot), "Reconnected client never saw the in-progress loot mission.");
        ctx.Assert(TaggedLootRegistry.IsTagged(taggedId), "Tagged loot join snapshot did not restore after reconnect.");

        foreach (var wait in EnsureIssuerCanBeHeard(ctx, bot!))
        {
            yield return wait;
        }

        LootNetworking.RequestSetLooter(bot!, Character.Controlled, assign: false);
        yield return GameTestWait.Until(() => !LootCoordinator.IsLooter(bot), 8f, "server sync after unassigning reconnect looter");
        var taggedAfter = Entity.FindEntityByID(taggedId);
        if (taggedAfter != null)
        {
            LootNetworking.RequestSetTag(taggedAfter, Character.Controlled, tag: false);
            yield return GameTestWait.Until(() => !TaggedLootRegistry.IsTagged(taggedId), 8f, "server sync after untagging reconnect loot");
        }
    }

    private static IEnumerable<GameTestWait?> ReconnectToRunningRound()
    {
        MultiplayerTestSupport.ConnectToLocalServer();
        yield return GameTestWait.Until(
            () => MultiplayerTestSupport.IsInLobby || MultiplayerTestSupport.IsRoundReady,
            20f,
            "reconnect lobby");

        MultiplayerTestSupport.DismissBlockingDialogs();
        if (!MultiplayerTestSupport.IsRoundReady)
        {
            MultiplayerTestSupport.JoinOngoingRound();
        }

        yield return GameTestWait.Until(
            () => MultiplayerTestSupport.IsPlayerReady,
            40f,
            "controlled character after joining ongoing round");
    }

    private static IEnumerable<GameTestWait?> EnsureIssuerCanBeHeard(GameTestContext ctx, Character bot)
    {
        if (bot == null || bot.Removed || bot.IsDead)
        {
            throw ctx.Fail("Hear-range target bot is missing.");
        }

        if (Character.Controlled != null && bot.CanHearCharacter(Character.Controlled))
        {
            yield break;
        }

        var bringTask = MultiplayerTestSupport.BringPlayerToBotAsync(bot.ID);
        yield return GameTestWait.Until(() => bringTask.IsCompleted, 8f, "server bring issuer into hear range");
        ctx.Assert(!bringTask.IsFaulted, bringTask.Exception?.GetBaseException().Message ?? "Server failed to bring the issuer into hear range.");
        yield return GameTestWait.Until(
            () => Character.Controlled != null && bot.CanHearCharacter(Character.Controlled),
            8f,
            "reconnected issuer can be heard by the target bot");
    }

    private static Character? FindHearableBot()
    {
        Character? issuer = Character.Controlled;
        if (issuer == null || issuer.Removed || issuer.IsDead) { return null; }
        return Character.CharacterList.Find(c =>
            c != null &&
            !c.Removed &&
            !c.IsDead &&
            c.IsBot &&
            c.TeamID == CharacterTeamType.Team1 &&
            c.CanHearCharacter(issuer));
    }

    private static Character RequireHearableBot(GameTestContext ctx)
    {
        Character? issuer = Character.Controlled;
        ctx.Assert(issuer != null && !issuer.IsDead, "Multiplayer client has no living controlled character.");
        var bot = FindHearableBot();
        ctx.Assert(bot != null, "No hearable crew bot found for the multiplayer issuer.");
        return bot!;
    }

    private static Character? FindBotByIdOrCrew(ushort botId) =>
        Character.CharacterList.Find(c =>
            c != null &&
            !c.Removed &&
            !c.IsDead &&
            c.IsBot &&
            c.TeamID == CharacterTeamType.Team1 &&
            (botId == 0 || c.ID == botId))
        ?? Character.CharacterList.Find(c => !c.Removed && !c.IsDead && c.IsBot && c.TeamID == CharacterTeamType.Team1);
#endif
}
#endif