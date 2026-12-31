#if DEBUG
#if CLIENT
using ImprovedBots.Commands;
#endif
using ImprovedBots.Common;
using ImprovedBots.Core.Loadout;
using ImprovedBots.Loadout;
using ImprovedBots.Loot;
using ImprovedBots.Scheduling;
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Globalization;

namespace ImprovedBots.Testing.Scenarios;

/// <summary>
/// Live in-game integration tests for <see cref="UpdateScheduler"/> and the Loadout feature.
/// </summary>
internal static class LoadoutScenarios
{
    private const string SandboxSub = "Dugong";

    public static void Register()
    {
        GameTestRegistry.Register(new GameTest
        {
            Name = "scheduler.interval",
            Description = "UpdateScheduler interval task fires multiple times and Wake runs promptly.",
            TimeoutSeconds = 10f,
            RequiredSub = SandboxSub,
            Run = SchedulerIntervalAndWake
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "loadout.defaults.seeded",
            Description = "Default five loadouts are seeded in LoadoutRegistry.",
            TimeoutSeconds = 5f,
            Run = DefaultsSeeded
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "loadout.presets.persist_and_reset",
            Description = "Editing loadouts persists across disk reload and ResetToDefaults restores all 5.",
            TimeoutSeconds = 10f,
            Run = PresetsPersistAndReset
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "loadout.startinggear.satisfied",
            Description = "Vanilla starting gear assigned to a matching bot satisfies its loadout.",
            TimeoutSeconds = 15f,
            RequiredSub = SandboxSub,
            Run = StartingGearSatisfied
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "loadout.collect.and.unassign",
            Description = "Bot collects missing loadout item and keeps it after unassignment.",
            TimeoutSeconds = 30f,
            RequiredSub = SandboxSub,
            Run = CollectAndKeepOnUnassign
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "loadout.multi.conflict_and_backpack_order",
            Description = "Multiple loadouts: first-assigned slot wins, highest count wins, backpack equips before headgear.",
            TimeoutSeconds = 30f,
            RequiredSub = SandboxSub,
            Run = MultiConflictAndBackpackOrder
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "loadout.partial.fill_and_wake",
            Description = "Partial fill takes available items, enters backoff, and completes when rest appear.",
            TimeoutSeconds = 35f,
            RequiredSub = SandboxSub,
            Run = PartialFillAndWake
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "loadout.quality.upgrade",
            Description = "Bot picks higher-quality item over closer lower-quality item.",
            TimeoutSeconds = 30f,
            RequiredSub = SandboxSub,
            Run = QualityPreference
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "loadout.upgrade.swap_and_return",
            Description = "Bot swaps carried low-quality item for a higher-quality one and returns old item to container.",
            TimeoutSeconds = 35f,
            RequiredSub = SandboxSub,
            Run = UpgradeSwapAndReturn
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "loadout.depleted.swap_and_return",
            Description = "Bot swaps a <20% oxygen tank for a full one and returns the depleted tank to the source.",
            TimeoutSeconds = 35f,
            RequiredSub = SandboxSub,
            Run = DepletedSwapAndReturn
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "loadout.access.armory_respected",
            Description = "Unprivileged crew (not Captain/Security) cannot source items from secure armory cabinets; Security Officer can.",
            TimeoutSeconds = 15f,
            RequiredSub = SandboxSub,
            Run = AccessArmoryRespected
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "loadout.reservation.no_tug_of_war",
            Description = "Two bots wanting one unique item do not target the same item simultaneously.",
            TimeoutSeconds = 15f,
            RequiredSub = SandboxSub,
            Run = ReservationNoTugOfWar
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "loadout.vanilla.divingsuit_kept",
            Description = "Diving suit worn for a loadout is kept on indoors and not removed by vanilla AI.",
            TimeoutSeconds = 15f,
            RequiredSub = SandboxSub,
            Run = VanillaDivingSuitKept
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "loadout.inventory_full.drops_junk_keeps_order_tool",
            Description = "When inventory is full, non-loadout pocket junk is dropped while held/order tools are kept.",
            TimeoutSeconds = 30f,
            RequiredSub = SandboxSub,
            Run = InventoryFullDropsJunkKeepsOrderTool
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "loadout.guards.hazards_enemies_and_outside",
            Description = "Guards skip burning/flooded hulls, outside-sub, and enemies aboard (unless Gear up).",
            TimeoutSeconds = 20f,
            RequiredSub = SandboxSub,
            Run = GuardsHazardsEnemiesAndOutside
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "loadout.gearup.priority_and_tooltip",
            Description = "Gear up runs at LowestOrderPriority and its radial tooltip lists missing items and sources.",
            TimeoutSeconds = 15f,
            RequiredSub = SandboxSub,
            Run = GearUpPriorityAndTooltip
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "loadout.lifecycle.death_fire_rename",
            Description = "Rename preserves assignment; death releases reservations; firing clears assignment.",
            TimeoutSeconds = 20f,
            RequiredSub = SandboxSub,
            Run = LifecycleDeathFireRename
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "loadout.localization.runtime_keys",
            Description = "All core loadout localization keys resolve to non-empty strings via TextManager.",
            TimeoutSeconds = 5f,
            Run = LocalizationRuntimeKeys
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "loadout.lit_cabinet_source",
            Description = "Bot can source loadout items from Descendant cabinets with decorative lights; batteries inside flashlights stay excluded.",
            TimeoutSeconds = 30f,
            RequiredSub = SandboxSub,
            Run = LitCabinetSource
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "loadout.twohanded.acquire_and_upgrade",
            Description = "Bot acquires a two-handed weapon (assaultrifle) into Bag or hands and upgrades it without dropping.",
            TimeoutSeconds = 35f,
            RequiredSub = SandboxSub,
            Run = TwoHandedAcquireAndUpgrade
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "loadout.twohanded.conflicts_excluded",
            Description = "Conflicting two-handed weapons (with Backpack or >1 two-handed weapon) are flagged and excluded from bot loadout.",
            TimeoutSeconds = 35f,
            RequiredSub = SandboxSub,
            Run = TwoHandedConflictsExcluded
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "loadout.twohanded.armory_occupied_bag_and_gearup_backoff",
            Description = "Bot vacates non-loadout Bag item for 2H weapon during Gear up and backs off cleanly when blocked.",
            TimeoutSeconds = 35f,
            RequiredSub = SandboxSub,
            Run = TwoHandedOccupiedBagAndGearUpBackoff
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "loadout.twohanded.survives_idle_and_takeitem",
            Description = "Held 2H loadout weapon is stowed into empty Bag by idle AI and survives TakeItem without dropping.",
            TimeoutSeconds = 30f,
            RequiredSub = SandboxSub,
            Run = TwoHandedSurvivesIdleAndTakeItem
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "loadout.upgrade.unreachable_backoff_terminates_gearup",
            Description = "Unreachable upgrade target triggers backoff without clearing it, terminating Gear up cleanly.",
            TimeoutSeconds = 35f,
            RequiredSub = SandboxSub,
            Run = UnreachableUpgradeBackoffTerminatesGearUp
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "loadout.depleted_vs_quality_no_oscillation",
            Description = "Bot holding a full Q0 oxygen tank does not upgrade to a low-charge Q2 tank or oscillate.",
            TimeoutSeconds = 25f,
            RequiredSub = SandboxSub,
            Run = DepletedVsQualityNoOscillation
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "loadout.upgrade.preserves_contained_items",
            Description = "Upgrading a weapon or replacing a wearable container preserves contained items.",
            TimeoutSeconds = 35f,
            RequiredSub = SandboxSub,
            Run = UpgradePreservesContainedItems
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "loadout.sources.toolbox_allowed_devices_blocked",
            Description = "Items inside a toolbox are allowed loadout sources; batteries/explosives inside scooters, headsets, beacons, and railgun shells are excluded.",
            TimeoutSeconds = 20f,
            RequiredSub = SandboxSub,
            Run = SourcesToolboxAllowedDevicesBlocked
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "loadout.reservation.busy_bot_does_not_starve_gearup",
            Description = "A busy bot on a higher-priority order does not phantom-reserve a unique item and starve Gear up.",
            TimeoutSeconds = 25f,
            RequiredSub = SandboxSub,
            Run = BusyBotDoesNotStarveGearUp
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "loadout.lifecycle.player_takeover_clears_gearup",
            Description = "Player takeover clears active Gear up state and releases item reservations.",
            TimeoutSeconds = 15f,
            RequiredSub = SandboxSub,
            Run = PlayerTakeoverClearsGearUp
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "loadout.upgrade.unreachable_falls_back_to_reachable_candidate",
            Description = "When a higher-quality item is unreachable, bot falls back to a reachable lower-quality item instead of backing off the whole prefab.",
            TimeoutSeconds = 35f,
            RequiredSub = SandboxSub,
            Run = UnreachableFallsBackToReachableCandidate
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "loadout.twohanded.hands_protect_order_tool_and_no_partial_drop",
            Description = "Two-handed equip never drops active-order tools from hands and never partially drops the other hand when blocked.",
            TimeoutSeconds = 35f,
            RequiredSub = SandboxSub,
            Run = TwoHandedHandsProtectOrderToolAndNoPartialDrop
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "loadout.gearup.fresh_index_and_source_transition_wake",
            Description = "TriggerGearUp refreshes a stale ItemIndex, and moving an already-indexed item from a character into a cabinet clears backoff and wakes scan.",
            TimeoutSeconds = 30f,
            RequiredSub = SandboxSub,
            Run = FreshIndexAndSourceTransitionWake
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "loadout.outer_armor_and_plugin_divinggear",
            Description = "Non-diving Outer armor does not keep divingmask on, and plugin AIObjective subclasses respect loadout diving suit.",
            TimeoutSeconds = 25f,
            RequiredSub = SandboxSub,
            Run = OuterArmorAndPluginDivingGear
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "loadout.networking.delete_guard_and_editor_sync",
            Description = "Cannot delete the last remaining loadout, identical sync XML preserves editor edits, and Gear up cancel/client sync round-trip cleanly.",
            TimeoutSeconds = 20f,
            RequiredSub = SandboxSub,
            Run = DeleteGuardAndEditorSync
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "loadout.conflicts_and_multiorder_protection",
            Description = "Non-weapon 2H conflicts and guitar exclusion work properly, and secondary orders in CurrentOrders protect their tools from being dropped.",
            TimeoutSeconds = 30f,
            RequiredSub = SandboxSub,
            Run = ConflictsAndMultiOrderProtection
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "loadout.cache.nested_container_invalidates_desired",
            Description = "Putting or removing an item in a bot's nested toolbelt/backpack inventory immediately invalidates DesiredCache.",
            TimeoutSeconds = 20f,
            RequiredSub = SandboxSub,
            Run = NestedContainerInvalidatesDesired
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "loadout.assignments.assign_front_invalidates_cache",
            Description = "LoadoutAssignments.AssignFront invalidates ResolvedCache so the new front loadout wins slot precedence immediately.",
            TimeoutSeconds = 15f,
            RequiredSub = SandboxSub,
            Run = AssignFrontInvalidatesCache
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "loadout.editor.picker_preserves_existing_count",
            Description = "Re-picking an existing general item in LoadoutEditor preserves its existing count instead of resetting it to 1.",
            TimeoutSeconds = 10f,
            Run = EditorPickerPreservesExistingCount
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "loadout.gearup.tooltip_owned_wearable_not_listed_as_pickup",
            Description = "A wearable carried in pocket is not reported as missing or listed for pickup in the Gear up tooltip.",
            TimeoutSeconds = 15f,
            RequiredSub = SandboxSub,
            Run = TooltipOwnedWearableNotListedAsPickup
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "loadout.lifecycle.reassign_after_empty_clears_abandon",
            Description = "Reassigning a non-empty loadout on the same tick clears Abandon on the reused LoadoutObjective.",
            TimeoutSeconds = 20f,
            RequiredSub = SandboxSub,
            Run = ReassignAfterEmptyClearsAbandon
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "loadout.wearable.multislot_exosuit_equips_all_slots",
            Description = "Multi-slot wearable (clownexosuit, OuterClothes+RightHand) clears occupied hand slot and equips into all required slots.",
            TimeoutSeconds = 25f,
            RequiredSub = SandboxSub,
            Run = MultislotExosuitEquipsAllSlots
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "loadout.gearup.dedicated_badge_icon",
            Description = "Gear up crew-list mission badge uses the dedicated GearUpIcon rather than the shared MissionIcon.",
            TimeoutSeconds = 20f,
            RequiredSub = SandboxSub,
            Run = GearUpDedicatedBadgeIcon
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "loadout.twohanded.takeitem_stows_without_loadout",
            Description = "Vanilla TakeItem stows a held Bag-eligible two-handed weapon into an empty Bag even when no loadout is assigned.",
            TimeoutSeconds = 20f,
            RequiredSub = SandboxSub,
            Run = TwoHandedTakeItemStowsWithoutLoadout
        });
    }

    private static IEnumerable<GameTestWait?> SchedulerIntervalAndWake(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        int count = 0;
        const string taskId = "test.scheduler.interval";

        using var handle = UpdateScheduler.Register(new ScheduledTask
        {
            Id = taskId,
            Interval = 0.25f,
            Scope = TaskScope.InRound | TaskScope.Authority,
            Run = _ => count++
        });
        ctx.OnCleanup(() => handle.Dispose());

        yield return GameTestWait.Seconds(0.8f);
        ctx.Assert(count >= 2, string.Create(CultureInfo.InvariantCulture, $"Expected interval task to fire at least 2 times in 0.8s, got {count}."));

        int beforeWake = count;
        UpdateScheduler.Wake(taskId);
        // GameTestRunner advances on GameMain.Update postfix; UpdateScheduler runs on fixed-step
        // PluginOnPostUpdateDelegate. Wall-clock Until covers frames that skip a fixed step.
        yield return GameTestWait.Until(
            () => count > beforeWake,
            1.0f,
            "UpdateScheduler.Wake fires the task");
    }

    private static IEnumerable<GameTestWait?> DefaultsSeeded(GameTestContext ctx)
    {
        var all = LoadoutRegistry.GetAll();
        string[] expectedIds = ["captain", "engineer", "mechanic", "medicaldoctor", "securityofficer"];
        foreach (var id in expectedIds)
        {
            ctx.Assert(all.Any(l => l.Id == id), $"Default loadout '{id}' is missing from LoadoutRegistry.");
        }
        yield break;
    }

    private static IEnumerable<GameTestWait?> PresetsPersistAndReset(GameTestContext ctx)
    {
        string path = LoadoutRegistry.StorageFilePath;
        bool hadFile = File.Exists(path);
        string? backup = hadFile ? File.ReadAllText(path) : null;

        ctx.OnCleanup(() =>
        {
            if (hadFile && backup != null)
            {
                File.WriteAllText(path, backup);
                LoadoutRegistry.ReloadFromDisk();
            }
            else if (!hadFile)
            {
                if (File.Exists(path)) { File.Delete(path); }
                LoadoutRegistry.ResetToDefaults(save: false);
            }
        });

        const string customId = "test_persist_custom";
        var custom = new Core.Loadout.Loadout(customId, "Persist Test");
        custom.AddOrUpdateItem("wrench", 2);
        LoadoutRegistry.Upsert(custom, save: true);

        LoadoutRegistry.ReloadFromDisk();
        var reloaded = LoadoutRegistry.GetById(customId);
        ctx.Assert(reloaded != null && reloaded.Items.Exists(i => i.PrefabId == "wrench" && i.Count == 2),
            "Custom loadout did not persist across ReloadFromDisk.");

        LoadoutRegistry.ResetToDefaults(save: true);
        ctx.Assert(LoadoutRegistry.GetById(customId) == null, "Custom loadout remained after ResetToDefaults.");
        ctx.Assert(LoadoutRegistry.GetAll().Count == 5, "ResetToDefaults did not restore 5 default loadouts.");
        yield break;
    }

    private static IEnumerable<GameTestWait?> StartingGearSatisfied(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        var bot = ctx.RequireBot();
        string jobId = bot.Info?.Job?.Prefab?.Identifier.Value ?? "mechanic";

        const string testPresetId = "test_starting_gear_satisfied";
        var preset = new Core.Loadout.Loadout(testPresetId, "Test Starting Gear Satisfied");
        var wornItemIds = new HashSet<ushort>();

        static bool IsEligibleStartingItem(Item? item) =>
            item != null &&
            !item.Removed &&
            item.Prefab != null &&
            !LoadoutHelpers.IsIdCard(item.Prefab) &&
            item.GetComponents<Pickable>().Any(p => p.CanBePicked && !p.IsAttached);

        for (int i = 0; i < bot.Inventory.Capacity; i++)
        {
            var slotType = bot.Inventory.SlotTypes[i];
            var mapped = LoadoutHelpers.FromInvSlotType(slotType);
            if (!mapped.HasValue) { continue; }
            var worn = bot.Inventory.GetItemAt(i);
            if (!IsEligibleStartingItem(worn)) { continue; }
            if (preset.Slots.ContainsKey(mapped.Value)) { continue; }
            preset.SetSlot(mapped.Value, worn!.Prefab.Identifier.Value);
            wornItemIds.Add(worn.ID);
        }

        var generalCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in bot.Inventory.FindAllItems(recursive: true))
        {
            if (wornItemIds.Contains(item.ID)) { continue; }
            if (!IsEligibleStartingItem(item)) { continue; }
            string prefabId = item.Prefab.Identifier.Value;
            generalCounts.TryGetValue(prefabId, out int count);
            generalCounts[prefabId] = count + 1;
        }
        foreach (var kvp in generalCounts)
        {
            preset.AddOrUpdateItem(kvp.Key, kvp.Value);
        }

        int expectedItemCount = preset.Slots.Count + preset.Items.Sum(i => i.Count);
        ctx.Assert(expectedItemCount > 0,
            $"Expected bot '{bot.Name}' ({jobId}) to carry at least one non-ID-card starting item so test is non-trivial.");

        int charId = LoadoutAssignments.GetCharacterKey(bot.Info!);
        ctx.OnCleanup(() =>
        {
            LoadoutAssignments.SetAssigned(charId, testPresetId, assign: false);
            LoadoutRegistry.Delete(testPresetId, save: false);
        });

        LoadoutRegistry.Upsert(preset, save: false);
        LoadoutAssignments.SetAssigned(charId, testPresetId, assign: true);
        LoadoutCoordinator.EvaluateBot(bot, isGearUp: false);

        var owned = LoadoutHelpers.BuildInventorySnapshots(bot);
        var plan = LoadoutPlanner.Plan(
            LoadoutAssignments.ResolveFor(bot),
            owned,
            static _ => []);

        ctx.Info(string.Create(CultureInfo.InvariantCulture, $"Bot '{bot.Name}' ({jobId}) starting gear preset ({preset.Slots.Count} slots, {preset.Items.Count} general entries, {expectedItemCount} total): {plan.MissingEntries.Count} missing, {plan.DesiredOwnedItemIds.Count} desired."));
        ctx.Assert(plan.MissingEntries.Count == 0,
            $"Expected 0 missing items when matching bot '{bot.Name}' ({jobId}) starting gear, got {plan.MissingEntries.Count}: {string.Join(", ", plan.MissingEntries.Select(m => string.Create(CultureInfo.InvariantCulture, $"{m.PrefabId} x{m.MissingCount}")))}.");
        ctx.Assert(plan.DesiredOwnedItemIds.Count >= expectedItemCount,
            string.Create(CultureInfo.InvariantCulture, $"Expected at least {expectedItemCount} desired owned item IDs, got {plan.DesiredOwnedItemIds.Count}."));
        yield break;
    }

    private static IEnumerable<GameTestWait?> CollectAndKeepOnUnassign(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        var bot = ctx.RequireBot();

        const string testId = "test_collect_keep";
        var preset = new Core.Loadout.Loadout(testId, "Test Collect Keep");
        preset.SetSlot(LoadoutSlot.Headgear, "clownmask");

        int charId = LoadoutAssignments.GetCharacterKey(bot.Info!);
        ctx.OnCleanup(() =>
        {
            LoadoutAssignments.SetAssigned(charId, testId, assign: false);
            LoadoutRegistry.Delete(testId, save: false);
        });

        LoadoutRegistry.Upsert(preset, save: false);
        var spawn = ctx.SpawnItem("clownmask", bot.WorldPosition);
        yield return GameTestWait.Until(() => spawn.IsSpawned, 5f, "clownmask spawned");

        LoadoutAssignments.SetAssigned(charId, testId, assign: true);
        LoadoutCoordinator.TriggerGearUp(bot);

        yield return GameTestWait.Until(
            () => bot.Inventory.GetItemInLimbSlot(InvSlotType.Head)?.Prefab.Identifier == "clownmask",
            15f,
            "bot collected and equipped clownmask");

        LoadoutAssignments.SetAssigned(charId, testId, assign: false);
        yield return GameTestWait.Seconds(1.0f);

        ctx.Assert(
            bot.Inventory.FindItemByIdentifier("clownmask".ToIdentifier(), recursive: true) != null,
            "Bot dropped or lost clownmask after loadout was unassigned.");
    }

    private static IEnumerable<GameTestWait?> MultiConflictAndBackpackOrder(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        var baseBot = ctx.RequireBot();
        Character? tempBot = null;
        var getBot = QueueTempCrewBot(ctx, "TestMultiBot", baseBot.WorldPosition);
        yield return GameTestWait.Until(() => (tempBot = getBot()) != null, 5f, "temp bot spawned");
        ctx.Assert(tempBot != null, "Temp bot failed to spawn.");

        const string idA = "test_multi_a";
        const string idB = "test_multi_b";
        var a = new Core.Loadout.Loadout(idA, "Multi A");
        a.SetSlot(LoadoutSlot.Headgear, "clownmask");
        a.SetSlot(LoadoutSlot.Backpack, "toolbelt");
        a.AddOrUpdateItem("revolverround", 2);

        var b = new Core.Loadout.Loadout(idB, "Multi B");
        b.SetSlot(LoadoutSlot.Headgear, "baseballcap");
        b.AddOrUpdateItem("revolverround", 4);

        int charId = LoadoutAssignments.GetCharacterKey(tempBot!.Info!);
        ctx.OnCleanup(() =>
        {
            LoadoutAssignments.SetAssigned(charId, idA, assign: false);
            LoadoutAssignments.SetAssigned(charId, idB, assign: false);
            LoadoutRegistry.Delete(idA, save: false);
            LoadoutRegistry.Delete(idB, save: false);
        });

        LoadoutRegistry.Upsert(a, save: false);
        LoadoutRegistry.Upsert(b, save: false);
        LoadoutAssignments.SetAssigned(charId, idA, assign: true);
        LoadoutAssignments.SetAssigned(charId, idB, assign: true);

        var effective = LoadoutAssignments.ResolveFor(tempBot);
        ctx.Assert(effective.Slots[LoadoutSlot.Headgear] == "clownmask", "Earliest-assigned Headgear did not win.");
        ctx.Assert(effective.Items.First(i => i.PrefabId == "revolverround").Count == 4, "Highest item count did not win.");

        var cap = ctx.SpawnItem("baseballcap", tempBot.WorldPosition);
        var mask = ctx.SpawnItem("clownmask", tempBot.WorldPosition);
        var belt = ctx.SpawnItem("toolbelt", tempBot.WorldPosition);
        yield return GameTestWait.Until(() => cap.IsSpawned && mask.IsSpawned && belt.IsSpawned, 5f, "items spawned");

        ItemIndex.Rebuild();
        LoadoutCoordinator.TriggerGearUp(tempBot);

        yield return GameTestWait.Until(
            () => tempBot.Inventory.GetItemInLimbSlot(InvSlotType.Bag) == belt.Value &&
                  tempBot.Inventory.GetItemInLimbSlot(InvSlotType.Head) == mask.Value,
            15f,
            "temp bot equipped toolbelt and winning clownmask");
    }

    private static IEnumerable<GameTestWait?> PartialFillAndWake(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        var baseBot = ctx.RequireBot();
        var hornPrefab = ctx.RequireItemPrefab("bikehorn");
        var cabinet = FindAccessibleContainer(baseBot, hornPrefab, minEmptySlots: 2, "suppliescabinet", "steelcabinet", "mediumsteelcabinet");
        ctx.Assert(cabinet != null, "No accessible cabinet with space for 2 bikehorns found on submarine.");

        Character? tempBot = null;
        var getBot = QueueTempCrewBot(ctx, "TestPartialBot", cabinet!.Item.WorldPosition);
        yield return GameTestWait.Until(() => (tempBot = getBot()) != null, 5f, "temp bot spawned");
        ctx.Assert(tempBot != null, "Temp bot failed to spawn.");

        const string testId = "test_partial_fill";
        var preset = new Core.Loadout.Loadout(testId, "Partial Fill");
        preset.AddOrUpdateItem("bikehorn", 4);

        int charId = LoadoutAssignments.GetCharacterKey(tempBot!.Info!);
        ctx.OnCleanup(() =>
        {
            LoadoutAssignments.SetAssigned(charId, testId, assign: false);
            LoadoutRegistry.Delete(testId, save: false);
        });

        var horn1 = ctx.SpawnItem("bikehorn", cabinet.Inventory);
        var horn2 = ctx.SpawnItem("bikehorn", cabinet.Inventory);
        yield return GameTestWait.Until(() => horn1.IsSpawned && horn2.IsSpawned, 5f, "first 2 horns spawned");
        ctx.Assert(horn1.Value!.Container == cabinet.Item && horn2.Value!.Container == cabinet.Item, "First 2 horns did not spawn inside cabinet.");

        LoadoutRegistry.Upsert(preset, save: false);
        LoadoutAssignments.SetAssigned(charId, testId, assign: true);
        ItemIndex.Rebuild();
        LoadoutCoordinator.TriggerGearUp(tempBot);

        yield return GameTestWait.Until(
            () => tempBot.Inventory.FindAllItems(i => i.Prefab.Identifier == "bikehorn", recursive: true).Count == 2 &&
                  LoadoutCoordinator.Backoff.IsInBackoff(tempBot.ID, "bikehorn", Timing.TotalTimeUnpaused),
            15f,
            "bot collected 2 of 4 bikehorns and entered backoff");

        var horn3 = ctx.SpawnItem("bikehorn", cabinet.Inventory);
        var horn4 = ctx.SpawnItem("bikehorn", cabinet.Inventory);
        yield return GameTestWait.Until(() => horn3.IsSpawned && horn4.IsSpawned, 5f, "remaining 2 horns spawned");
        ctx.Assert(horn3.Value!.Container == cabinet.Item && horn4.Value!.Container == cabinet.Item, "Remaining 2 horns did not spawn inside cabinet.");

        // Wait for ItemIndex 2s rebuild + wake (no manual GearUp) to pick up the rest.
        yield return GameTestWait.Until(
            () => tempBot.Inventory.FindAllItems(i => i.Prefab.Identifier == "bikehorn", recursive: true).Count == 4,
            15f,
            "bot picked up remaining 2 bikehorns after ItemIndex wake");
    }

    private static IEnumerable<GameTestWait?> QualityPreference(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        var bot = ctx.RequireBot();

        const string testId = "test_quality_pref";
        var preset = new Core.Loadout.Loadout(testId, "Test Quality Pref");
        preset.AddOrUpdateItem("divingknife", 1);

        int charId = LoadoutAssignments.GetCharacterKey(bot.Info!);
        ctx.OnCleanup(() =>
        {
            LoadoutAssignments.SetAssigned(charId, testId, assign: false);
            LoadoutRegistry.Delete(testId, save: false);
        });

        LoadoutRegistry.Upsert(preset, save: false);

        var lowQ = ctx.SpawnItem("divingknife", bot.WorldPosition, quality: 0);
        var highQ = ctx.SpawnItem("divingknife", bot.WorldPosition + new Vector2(80f, 0f), quality: 3);
        yield return GameTestWait.Until(() => lowQ.IsSpawned && highQ.IsSpawned, 5f, "both knives spawned");

        ItemIndex.Rebuild();
        LoadoutAssignments.SetAssigned(charId, testId, assign: true);
        LoadoutCoordinator.TriggerGearUp(bot);

        yield return GameTestWait.Until(
            () => bot.Inventory.Contains(highQ.Value!),
            15f,
            "bot picked quality 3 knife over quality 0 knife");
    }

    private static IEnumerable<GameTestWait?> UpgradeSwapAndReturn(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        var baseBot = ctx.RequireBot();
        var knifePrefab = ctx.RequireItemPrefab("divingknife");
        var cabinet = FindAccessibleContainer(baseBot, knifePrefab, "steelcabinet", "suppliescabinet", "mediumsteelcabinet");
        ctx.Assert(cabinet != null, "No accessible cabinet with space for divingknife found on submarine.");

        Character? tempBot = null;
        var getBot = QueueTempCrewBot(ctx, "TestUpgradeBot", cabinet!.Item.WorldPosition);
        yield return GameTestWait.Until(() => (tempBot = getBot()) != null, 5f, "temp bot spawned");
        ctx.Assert(tempBot != null, "Temp bot failed to spawn.");

        const string testId = "test_upgrade_swap";
        var preset = new Core.Loadout.Loadout(testId, "Upgrade Swap");
        preset.AddOrUpdateItem("divingknife", 1);

        int charId = LoadoutAssignments.GetCharacterKey(tempBot!.Info!);
        ctx.OnCleanup(() =>
        {
            LoadoutAssignments.SetAssigned(charId, testId, assign: false);
            LoadoutRegistry.Delete(testId, save: false);
        });

        var oldKnife = ctx.SpawnItem("divingknife", tempBot.Inventory, quality: 0);
        var newKnife = ctx.SpawnItem("divingknife", cabinet.Inventory, quality: 3);
        yield return GameTestWait.Until(() => oldKnife.IsSpawned && newKnife.IsSpawned, 5f, "knives spawned");
        ctx.Assert(newKnife.Value!.Container == cabinet.Item, "Quality-3 knife did not spawn inside the cabinet.");

        LoadoutRegistry.Upsert(preset, save: false);
        LoadoutAssignments.SetAssigned(charId, testId, assign: true);
        ItemIndex.Rebuild();
        LoadoutCoordinator.TriggerGearUp(tempBot);

        yield return GameTestWait.Until(
            () => tempBot.Inventory.Contains(newKnife.Value!) && cabinet.Inventory.Contains(oldKnife.Value!),
            20f,
            "bot swapped to quality-3 knife and returned quality-0 knife to cabinet");
    }

    private static IEnumerable<GameTestWait?> DepletedSwapAndReturn(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        var baseBot = ctx.RequireBot();
        var tankPrefab = ctx.RequireItemPrefab("oxygentank");
        var shelf = FindAccessibleContainer(baseBot, tankPrefab, "oxygentankshelf2", "oxygentankshelf", "steelcabinet", "suppliescabinet");
        if (shelf == null)
        {
            var tempCab = ctx.SpawnItem("steelcabinet", baseBot.WorldPosition);
            yield return GameTestWait.Until(() => tempCab.IsSpawned, 5f, "temp steelcabinet spawned");
            shelf = tempCab.Value!.GetComponent<ItemContainer>();
            ctx.Assert(shelf != null, "Spawned steelcabinet missing ItemContainer.");
        }

        Character? tempBot = null;
        var getBot = QueueTempCrewBot(ctx, "TestDepletedBot", shelf!.Item.WorldPosition);
        yield return GameTestWait.Until(() => (tempBot = getBot()) != null, 5f, "temp bot spawned");
        ctx.Assert(tempBot != null, "Temp bot failed to spawn.");

        foreach (var existingTank in tempBot!.Inventory.FindAllItems(i => i.Prefab.Identifier == "oxygentank", recursive: true).ToList())
        {
            existingTank.Drop(tempBot);
        }

        const string testId = "test_depleted_swap";
        var preset = new Core.Loadout.Loadout(testId, "Depleted Swap");
        preset.AddOrUpdateItem("oxygentank", 1);

        int charId = LoadoutAssignments.GetCharacterKey(tempBot.Info!);
        ctx.OnCleanup(() =>
        {
            LoadoutAssignments.SetAssigned(charId, testId, assign: false);
            LoadoutRegistry.Delete(testId, save: false);
        });

        var emptyTank = ctx.SpawnItem("oxygentank", tempBot.Inventory, condition: 10f);
        var fullTank = ctx.SpawnItem("oxygentank", shelf.Inventory, quality: 3, condition: null);
        yield return GameTestWait.Until(() => emptyTank.IsSpawned && fullTank.IsSpawned, 5f, "oxygen tanks spawned");
        emptyTank.Value!.Condition = emptyTank.Value.MaxCondition * 0.1f;
        fullTank.Value!.Condition = fullTank.Value.MaxCondition;
        ctx.Assert(fullTank.Value.Container == shelf.Item, "Full oxygen tank did not spawn inside the shelf/cabinet.");
        ctx.Assert(tempBot.Inventory.FindAllItems(recursive: true).Contains(emptyTank.Value), "Depleted oxygen tank did not spawn inside tempBot inventory.");

        LoadoutRegistry.Upsert(preset, save: false);
        LoadoutAssignments.SetAssigned(charId, testId, assign: true);
        ItemIndex.Rebuild();
        LoadoutCoordinator.TriggerGearUp(tempBot);

        yield return GameTestWait.Until(
            () => tempBot.Inventory.Contains(fullTank.Value) && shelf.Inventory.Contains(emptyTank.Value),
            20f,
            "bot swapped 10% tank for 100% tank and returned depleted tank");
    }

    private static IEnumerable<GameTestWait?> AccessArmoryRespected(GameTestContext ctx)
    {
        ctx.RequireRunningRound();

        // Captain is the default Controlled character in DevSandbox and has armory clearance —
        // never use them (or Character.Controlled) as the "should be denied" subject.
        static bool IsCrewBot(Character c) =>
            !c.Removed && !c.IsDead && c.IsBot && !c.IsPlayer &&
            !ReferenceEquals(c, Character.Controlled) &&
            c.TeamID == CharacterTeamType.Team1;

        static bool IsArmoryPrivilegedJob(Identifier jobId) =>
            jobId == "securityofficer" || jobId == "captain";

        var secBot = Character.CharacterList.Find(c =>
            IsCrewBot(c) && c.Info?.Job?.Prefab.Identifier == "securityofficer");
        var nonSecBot = Character.CharacterList.Find(c =>
            IsCrewBot(c) &&
            c.Info?.Job?.Prefab.Identifier is { } jobId &&
            !IsArmoryPrivilegedJob(jobId));
        var armory = Item.ItemList.Select(i => i.GetComponent<ItemContainer>())
            .FirstOrDefault(c => c != null && !c.Item.Removed && c.Item.Submarine == Submarine.MainSub &&
                                 c.Item.Prefab.Identifier == "securesteelcabinet" &&
                                 c.RequiredItems.ContainsKey(RelatedItem.RelationType.Picked));

        if (secBot == null || nonSecBot == null || armory == null)
        {
            ctx.Info("Skipping strict armory check: submarine/crew lacks securesteelcabinet or security/unprivileged pair.");
            yield break;
        }

        Item? target = armory.Inventory.AllItems.FirstOrDefault(i =>
            i != null && !i.Removed && i.Container == armory.Item && !LoadoutHelpers.IsIdCard(i.Prefab) &&
            i.GetComponents<Pickable>().Any(p => p.CanBePicked && !p.IsAttached));

        if (target == null)
        {
            var maskPrefab = ctx.RequireItemPrefab("clownmask");
            if (!armory.Inventory.CanProbablyBePut(maskPrefab))
            {
                ctx.Info("Skipping strict armory check: securesteelcabinet is full and has no pickable items.");
                yield break;
            }
            var mask = ctx.SpawnItem("clownmask", armory.Inventory);
            yield return GameTestWait.Until(() => mask.IsSpawned, 5f, "armory mask spawned");
            ctx.Assert(mask.Value!.Container == armory.Item, "Armory test item did not spawn inside securesteelcabinet.");
            target = mask.Value;
        }

        var secSubs = SubmarineHelpers.GetAllowedSubmarines(secBot);
        var nonSecSubs = SubmarineHelpers.GetAllowedSubmarines(nonSecBot);

        ctx.Assert(!LoadoutHelpers.IsAllowedSource(target, nonSecBot, nonSecSubs),
            $"Unprivileged bot '{nonSecBot.Name}' ({nonSecBot.Info?.Job?.Prefab.Identifier}) was allowed to take from securesteelcabinet.");
        ctx.Assert(LoadoutHelpers.IsAllowedSource(target, secBot, secSubs),
            $"Security Officer '{secBot.Name}' was blocked from taking from securesteelcabinet.");
    }

    private static IEnumerable<GameTestWait?> ReservationNoTugOfWar(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        var baseBot = ctx.RequireBot();
        Character? botA = null;
        Character? botB = null;
        var getA = QueueTempCrewBot(ctx, "TestReserveA", baseBot.WorldPosition);
        var getB = QueueTempCrewBot(ctx, "TestReserveB", baseBot.WorldPosition);
        yield return GameTestWait.Until(() => (botA = getA()) != null && (botB = getB()) != null, 5f, "two temp bots spawned");
        ctx.Assert(botA != null && botB != null, "Failed to spawn two temp bots.");

        const string testId = "test_reserve_unique";
        var preset = new Core.Loadout.Loadout(testId, "Test Reserve");
        preset.SetSlot(LoadoutSlot.Headgear, "clownmask");

        ctx.OnCleanup(() =>
        {
            LoadoutAssignments.SetAssigned(LoadoutAssignments.GetCharacterKey(botA!.Info!), testId, assign: false);
            LoadoutAssignments.SetAssigned(LoadoutAssignments.GetCharacterKey(botB!.Info!), testId, assign: false);
            LoadoutRegistry.Delete(testId, save: false);
        });

        LoadoutRegistry.Upsert(preset, save: false);
        var mask = ctx.SpawnItem("clownmask", botA!.WorldPosition);
        yield return GameTestWait.Until(() => mask.IsSpawned, 5f, "mask spawned");

        ItemIndex.Rebuild();
        LoadoutAssignments.SetAssigned(LoadoutAssignments.GetCharacterKey(botA.Info!), testId, assign: true);
        LoadoutAssignments.SetAssigned(LoadoutAssignments.GetCharacterKey(botB!.Info!), testId, assign: true);

        LoadoutCoordinator.EvaluateBot(botA, isGearUp: false);
        LoadoutCoordinator.EvaluateBot(botB, isGearUp: false);

        ctx.Assert(
            LoadoutCoordinator.Reservations.IsReservedByOther(mask.Value!.ID, botB.ID, Timing.TotalTimeUnpaused),
            "First bot did not reserve unique item against second bot.");
    }

    private static IEnumerable<GameTestWait?> VanillaDivingSuitKept(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        var bot = ctx.RequireBot();

        const string testId = "test_divingsuit_kept";
        var preset = new Core.Loadout.Loadout(testId, "Test Diving Suit");
        preset.SetSlot(LoadoutSlot.Outer, "divingsuit");

        int charId = LoadoutAssignments.GetCharacterKey(bot.Info!);
        ctx.OnCleanup(() =>
        {
            LoadoutAssignments.SetAssigned(charId, testId, assign: false);
            LoadoutRegistry.Delete(testId, save: false);
        });

        LoadoutRegistry.Upsert(preset, save: false);
        var suit = ctx.SpawnItem("divingsuit", bot.Inventory);
        yield return GameTestWait.Until(() => suit.IsSpawned, 5f, "divingsuit spawned");

        var tank = ctx.SpawnItem("oxygentank", suit.Value!.OwnInventory);
        yield return GameTestWait.Until(() => tank.IsSpawned, 5f, "oxygentank spawned");

        int outerIdx = bot.Inventory.FindLimbSlot(InvSlotType.OuterClothes);
        bot.Inventory.TryPutItem(suit.Value!, outerIdx, allowSwapping: true, allowCombine: false, user: bot);
        LoadoutAssignments.SetAssigned(charId, testId, assign: true);

        ctx.Assert(bot.Inventory.GetItemInLimbSlot(InvSlotType.OuterClothes) == suit.Value, "Failed to equip diving suit for test.");
        yield return GameTestWait.Seconds(3.0f);

        var stillWorn = bot.Inventory.GetItemInLimbSlot(InvSlotType.OuterClothes);
        ctx.Assert(stillWorn == suit.Value, "Vanilla AI unequipped the loadout-desired diving suit indoors.");
    }

    private static IEnumerable<GameTestWait?> InventoryFullDropsJunkKeepsOrderTool(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        var baseBot = ctx.RequireBot();
        var cabinet = FindAccessibleContainer(baseBot, ctx.RequireItemPrefab("divingknife"), "suppliescabinet", "steelcabinet", "mediumsteelcabinet");
        ctx.Assert(cabinet != null, "No accessible cabinet with space for divingknife found on submarine.");

        Character? tempBot = null;
        var getBot = QueueTempCrewBot(ctx, "TestFullInvBot", cabinet!.Item.WorldPosition);
        yield return GameTestWait.Until(() => (tempBot = getBot()) != null, 5f, "temp bot spawned");
        ctx.Assert(tempBot != null, "Temp bot failed to spawn.");

        var fixLeaksPrefab = OrderPrefab.Prefabs["fixleaks".ToIdentifier()];
        var hai = tempBot!.AIController as HumanAIController;
        ctx.Assert(hai != null, "Temp bot has no HumanAIController.");
        hai!.ObjectiveManager.SetOrder(new Order(fixLeaksPrefab, (Entity?)null, (ItemComponent?)null, tempBot), speak: false);
        hai.ObjectiveManager.SortObjectives();

        var orderTool = ctx.SpawnItem("weldingtool", tempBot.Inventory);
        yield return GameTestWait.Until(() => orderTool.IsSpawned, 5f, "weldingtool spawned");

        // Fill all Any pocket slots with non-stackable wrenches.
        var junkHandles = new List<SpawnHandle<Item>>();
        for (int i = 0; i < tempBot.Inventory.Capacity; i++)
        {
            if (tempBot.Inventory.SlotTypes[i] == InvSlotType.Any && !tempBot.Inventory.GetItemsAt(i).Any())
            {
                junkHandles.Add(ctx.SpawnItem("wrench", tempBot.Inventory));
            }
        }
        yield return GameTestWait.Until(() => junkHandles.TrueForAll(h => h.IsSpawned), 5f, "pockets filled with wrenches");
        for (int i = 0; i < tempBot.Inventory.Capacity; i++)
        {
            ctx.Assert(tempBot.Inventory.SlotTypes[i] != InvSlotType.Any || tempBot.Inventory.GetItemsAt(i).Any(),
                string.Create(CultureInfo.InvariantCulture, $"Pocket slot {i} remained empty before full-inventory test."));
        }

        var targetKnife = ctx.SpawnItem("divingknife", cabinet.Inventory, quality: 3);
        yield return GameTestWait.Until(() => targetKnife.IsSpawned, 5f, "target knife spawned");
        ctx.Assert(targetKnife.Value!.Container == cabinet.Item, "Target knife did not spawn inside cabinet.");

        const string testId = "test_full_inv";
        var preset = new Core.Loadout.Loadout(testId, "Full Inv");
        preset.AddOrUpdateItem("divingknife", 1);

        int charId = LoadoutAssignments.GetCharacterKey(tempBot.Info!);
        ctx.OnCleanup(() =>
        {
            LoadoutAssignments.SetAssigned(charId, testId, assign: false);
            LoadoutRegistry.Delete(testId, save: false);
        });

        LoadoutRegistry.Upsert(preset, save: false);
        LoadoutAssignments.SetAssigned(charId, testId, assign: true);
        ItemIndex.Rebuild();
        LoadoutCoordinator.TriggerGearUp(tempBot);

        yield return GameTestWait.Until(
            () => tempBot.Inventory.Contains(targetKnife.Value!),
            15f,
            "bot dropped junk and picked up divingknife");

        ctx.Assert(tempBot.Inventory.Contains(orderTool.Value!), "Bot dropped its fixleaks order weldingtool instead of pocket junk.");
        ctx.Assert(junkHandles.Exists(h => h.Value != null && !tempBot.Inventory.Contains(h.Value)),
            "Expected at least one wrench to be dropped on the floor.");
    }

    private static IEnumerable<GameTestWait?> GuardsHazardsEnemiesAndOutside(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        var bot = ctx.RequireBot();
        var hull = bot.CurrentHull;
        ctx.Assert(hull != null, "Bot has no CurrentHull.");

        // Outside-sub hull check
        ctx.Assert(HullSafetyHelpers.IsHullHazardous(hull: null, bot), "Null hull (outside sub) should be hazardous.");

        // Fire hazard check
        var fire = new FireSource(hull!.WorldPosition, hull);
        ctx.OnCleanup(() =>
        {
            fire.Remove();
            hull.FireSources.Remove(fire);
        });
        ctx.Assert(HullSafetyHelpers.IsHullHazardous(hull, bot), "Burning hull was not flagged hazardous.");
        fire.Remove();
        hull.FireSources.Remove(fire);

        // Flood hazard check (only when bot has no diving gear)
        if (!HumanAIController.HasDivingGear(bot, conditionPercentage: 1f, requireOxygenTank: true))
        {
            float prevWater = hull.WaterVolume;
            ctx.OnCleanup(() => hull.WaterVolume = prevWater);
            hull.WaterVolume = hull.Volume * 0.85f;
            ctx.Assert(HullSafetyHelpers.IsHullHazardous(hull, bot), "Flooded hull was not flagged hazardous.");
            hull.WaterVolume = prevWater;
        }

        // Enemies aboard guard: background skipped, Gear up allowed
        Hull? enemyHull = Hull.HullList.Find(h => h != null && h.Submarine == Submarine.MainSub && h != hull) ?? hull;
        Character? crawler = null;
        Entity.Spawner!.AddCharacterToSpawnQueue("crawler".ToIdentifier(), enemyHull.WorldPosition, c => crawler = c);
        ctx.OnCleanup(() =>
        {
            if (crawler != null && !crawler.Removed)
            {
                crawler.Remove();
            }
        });
        yield return GameTestWait.Until(() => crawler != null && crawler.CurrentHull != null, 5f, "crawler spawned in hull");

        ctx.Assert(LoadoutHelpers.ShouldSkipBot(bot, isGearUp: false, out _),
            "Background scan did not skip while enemy crawler was aboard.");
        ctx.Assert(!LoadoutHelpers.ShouldSkipBot(bot, isGearUp: true, out _),
            "Gear up was unexpectedly blocked by enemies-aboard guard.");
        ctx.Assert(HullSafetyHelpers.HullHasEnemy(crawler!.CurrentHull, bot),
            "HullHasEnemy did not detect crawler in its hull.");
    }

    private static IEnumerable<GameTestWait?> GearUpPriorityAndTooltip(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        var baseBot = ctx.RequireBot();
        Character? tempBot = null;
        var getBot = QueueTempCrewBot(ctx, "TestGearUpBot", baseBot.WorldPosition);
        yield return GameTestWait.Until(() => (tempBot = getBot()) != null, 5f, "temp bot spawned");
        ctx.Assert(tempBot != null, "Temp bot failed to spawn.");

        const string testId = "test_gearup_tooltip";
        var preset = new Core.Loadout.Loadout(testId, "Tooltip Squad");
        preset.SetSlot(LoadoutSlot.Headgear, "clownmask");

        int charId = LoadoutAssignments.GetCharacterKey(tempBot!.Info!);
        ctx.OnCleanup(() =>
        {
            LoadoutAssignments.SetAssigned(charId, testId, assign: false);
            LoadoutRegistry.Delete(testId, save: false);
        });

        var mask = ctx.SpawnItem("clownmask", tempBot.WorldPosition);
        yield return GameTestWait.Until(() => mask.IsSpawned, 5f, "clownmask spawned");

        LoadoutRegistry.Upsert(preset, save: false);
        LoadoutAssignments.SetAssigned(charId, testId, assign: true);
        ItemIndex.Rebuild();

#if CLIENT
        if (ExtendedCommandRegistry.TryGetCommand("improvedbots.loadouts.gearup".ToIdentifier(), out var cmd) && cmd != null)
        {
            string? desc = cmd.GetDescription(tempBot, issuer: null);
            ctx.Assert(!string.IsNullOrWhiteSpace(desc) &&
                       desc.Contains("Tooltip Squad", StringComparison.OrdinalIgnoreCase),
                $"Gear up tooltip did not mention source loadout 'Tooltip Squad': {desc}");
        }
#endif

        LoadoutCoordinator.TriggerGearUp(tempBot);
        var hai = tempBot.AIController as HumanAIController;
        var obj = hai?.ObjectiveManager.Objectives.OfType<LoadoutObjective>().FirstOrDefault();
        ctx.Assert(obj != null && obj.IsGearUp, "GearUp objective was not created/activated.");
        ctx.Assert(Math.Abs(obj!.Priority - AIObjectiveManager.LowestOrderPriority) < 0.1f || obj.Priority >= 60f,
            string.Create(CultureInfo.InvariantCulture, $"Expected GearUp priority ~{AIObjectiveManager.LowestOrderPriority}, got {obj.Priority}."));

        yield return GameTestWait.Until(
            () => tempBot.Inventory.GetItemInLimbSlot(InvSlotType.Head) == mask.Value,
            10f,
            "bot equipped clownmask via GearUp");
    }

    private static IEnumerable<GameTestWait?> LifecycleDeathFireRename(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        var crewManager = GameMain.GameSession?.CrewManager;
        ctx.Assert(crewManager != null, "CrewManager not available.");

        var baseBot = ctx.RequireBot();
        Character? tempBot = null;
        var getBot = QueueTempCrewBot(ctx, "LifecycleOriginal", baseBot.WorldPosition);
        yield return GameTestWait.Until(() => (tempBot = getBot()) != null, 5f, "temp bot spawned");
        ctx.Assert(tempBot?.Info != null, "Temp bot failed to spawn.");

        const string testId = "test_lifecycle";
        var preset = new Core.Loadout.Loadout(testId, "Lifecycle");
        preset.SetSlot(LoadoutSlot.Headgear, "clownmask");
        int charKey = LoadoutAssignments.GetCharacterKey(tempBot!.Info!);

        ctx.OnCleanup(() =>
        {
            LoadoutAssignments.SetAssigned(charKey, testId, assign: false);
            LoadoutRegistry.Delete(testId, save: false);
        });

        LoadoutRegistry.Upsert(preset, save: false);
        LoadoutAssignments.SetAssigned(charKey, testId, assign: true);

        // 1. Rename keeps assignment.
        crewManager!.RenameCharacter(tempBot.Info!, "LifecycleRenamed");
        ctx.Assert(LoadoutAssignments.IsAssigned(tempBot.Info, testId),
            "Loadout assignment was lost after RenameCharacter.");

        // 2. Mid-round death immediately releases reservations.
        var mask = ctx.SpawnItem("clownmask", tempBot.WorldPosition);
        yield return GameTestWait.Until(() => mask.IsSpawned, 5f, "clownmask spawned");
        LoadoutCoordinator.Reservations.TryReserve(mask.Value!.ID, tempBot.ID, Timing.TotalTimeUnpaused);
        tempBot.Kill(CauseOfDeathType.Unknown, causeOfDeathAffliction: null);
        ctx.Assert(!LoadoutCoordinator.Reservations.IsReservedByOther(mask.Value.ID, 0, Timing.TotalTimeUnpaused),
            "Reservation was not released immediately on Character.Kill.");

        // 3. Firing (RemoveCharacterInfo) clears assignment immediately.
        crewManager.RemoveCharacterInfo(tempBot.Info!);
        ctx.Assert(!LoadoutAssignments.Has(tempBot), "Assignment remained after RemoveCharacterInfo.");
    }

    private static IEnumerable<GameTestWait?> LocalizationRuntimeKeys(GameTestContext ctx)
    {
        string[] keys =
        [
            "improvedbots.command.loadouts",
            "improvedbots.command.gearup",
            "improvedbots.loadout.editor.title",
            "improvedbots.loadout.editor.col.item",
            "improvedbots.loadout.editor.col.status",
            "improvedbots.loadout.editor.conflict.backpack",
            "improvedbots.loadout.editor.conflict.backpack.tooltip",
            "improvedbots.loadout.editor.conflict.twohanded",
            "improvedbots.loadout.editor.conflict.twohanded.tooltip",
            "improvedbots.loadout.chat.missing",
            "improvedbots.loadout.chat.upgrade",
            "improvedbots.loadout.chat.gearup",
            "improvedbots.loadout.tooltip.loadouts",
            "improvedbots.loadout.tooltip.willpickup"
        ];

        foreach (string key in keys)
        {
            string val = TextManager.Get(key).Value;
            ctx.Assert(!string.IsNullOrWhiteSpace(val), $"Localization key '{key}' resolved empty at runtime.");
        }
        yield break;
    }

    /// <summary>
    /// Regression for Home &amp; Harbor Descendant lockers: decorative <see cref="LightComponent"/>
    /// must not block loadout sourcing, while batteries in handheld flashlights stay excluded.
    /// Skips when the DLC prefab is not installed.
    /// </summary>
    private static IEnumerable<GameTestWait?> LitCabinetSource(GameTestContext ctx)
    {
        ctx.RequireRunningRound();

        const string litCabinetId = "descendantbasicstorage";
        if (!ItemPrefab.Prefabs.TryGet(litCabinetId.ToIdentifier(), out _))
        {
            ctx.Info($"Skipping: '{litCabinetId}' prefab not installed (Home & Harbor Expansion required).");
            yield break;
        }

        var baseBot = ctx.RequireBot();
        Character? tempBot = null;
        var getBot = QueueTempCrewBot(ctx, "LitCabLoadoutBot", baseBot.WorldPosition);
        yield return GameTestWait.Until(
            () => (tempBot = getBot()) != null && tempBot.Submarine != null && tempBot.CurrentHull != null,
            8f,
            "temp bot spawned aboard");

        var cabinetSpawn = ctx.SpawnItem(litCabinetId, tempBot!.WorldPosition);
        yield return GameTestWait.Until(() => cabinetSpawn.IsSpawned, 5f, "lit Descendant cabinet spawned");
        Item cabinet = cabinetSpawn.Value!;
        ctx.Assert(cabinet.GetComponent<LightComponent>() != null, "descendantbasicstorage should have a decorative LightComponent.");
        ctx.Assert(cabinet.GetComponent<Holdable>() == null, "descendantbasicstorage should be a fixture (no Holdable).");
        var cabinetInv = cabinet.GetComponent<ItemContainer>()?.Inventory;
        ctx.Assert(cabinetInv != null, "descendantbasicstorage missing ItemContainer.");

        var horn = ctx.SpawnItem("bikehorn", cabinetInv!);
        yield return GameTestWait.Until(() => horn.IsSpawned, 5f, "bikehorn spawned in lit cabinet");
        ctx.Assert(horn.Value!.Container == cabinet, "Bikehorn did not end up inside the lit cabinet.");

        var flashlight = ctx.SpawnItem("flashlight", tempBot.WorldPosition);
        yield return GameTestWait.Until(() => flashlight.IsSpawned, 5f, "flashlight spawned");
        var flashInv = flashlight.Value!.GetComponent<ItemContainer>()?.Inventory;
        ctx.Assert(flashInv != null, "flashlight missing battery ItemContainer.");
        var battery = ctx.SpawnItem("batterycell", flashInv!);
        yield return GameTestWait.Until(() => battery.IsSpawned, 5f, "battery spawned in flashlight");

        var allowedSubs = SubmarineHelpers.GetAllowedSubmarines(tempBot);
        ctx.Assert(LoadoutHelpers.IsAllowedSource(horn.Value!, tempBot, allowedSubs),
            "Bikehorn inside a lit Descendant cabinet should be an allowed loadout source.");
        ctx.Assert(!LoadoutHelpers.IsAllowedSource(battery.Value!, tempBot, allowedSubs),
            "Battery inside a handheld flashlight must not be an allowed loadout source.");

        const string testId = "test_lit_cabinet_source";
        var preset = new Core.Loadout.Loadout(testId, "Lit Cabinet Source");
        preset.AddOrUpdateItem("bikehorn", 1);
        int charId = LoadoutAssignments.GetCharacterKey(tempBot.Info!);
        ctx.OnCleanup(() =>
        {
            LoadoutAssignments.SetAssigned(charId, testId, assign: false);
            LoadoutRegistry.Delete(testId, save: false);
        });

        LoadoutRegistry.Upsert(preset, save: false);
        LoadoutAssignments.SetAssigned(charId, testId, assign: true);
        ItemIndex.Rebuild();
        LoadoutCoordinator.TriggerGearUp(tempBot);

        yield return GameTestWait.Until(
            () => tempBot.Inventory.FindAllItems(i => i.Prefab.Identifier == "bikehorn", recursive: true).Count >= 1,
            18f,
            "bot collected bikehorn from lit Descendant cabinet");
    }

    private static IEnumerable<GameTestWait?> TwoHandedAcquireAndUpgrade(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        ctx.Assert(LoadoutHelpers.IsTwoHandedWeapon("assaultrifle"), "assaultrifle should be detected as a two-handed weapon.");
        ctx.Assert(!LoadoutHelpers.IsTwoHandedWeapon("revolver"), "revolver should not be detected as a two-handed weapon.");
        ctx.Assert(!LoadoutHelpers.IsTwoHandedWeapon("toolbelt"), "toolbelt should not be detected as a two-handed weapon.");

        var baseBot = ctx.RequireBot();
        var riflePrefab = ctx.RequireItemPrefab("assaultrifle");
        var cabinet = FindAccessibleContainer(
            baseBot,
            riflePrefab,
            minEmptySlots: 2,
            "steelcabinet", "suppliescabinet", "mediumsteelcabinet", "mediumwindowedsteelcabinet", "securesteelcabinet");
        if (cabinet == null)
        {
            var cabinetSpawn = ctx.SpawnItem("steelcabinet", baseBot.WorldPosition);
            yield return GameTestWait.Until(() => cabinetSpawn.IsSpawned, 5f, "temp steelcabinet spawned");
            cabinet = cabinetSpawn.Value!.GetComponent<ItemContainer>();
        }
        ctx.Assert(cabinet != null, "No accessible container with space for assaultrifle.");

        Character? tempBot = null;
        var getBot = QueueTempCrewBot(ctx, "TwoHandedRifleBot", cabinet!.Item.WorldPosition);
        yield return GameTestWait.Until(
            () => (tempBot = getBot()) != null && tempBot.Submarine != null && tempBot.CurrentHull != null,
            8f,
            "temp bot spawned aboard");

        var existingBag = tempBot!.Inventory.GetItemInLimbSlot(InvSlotType.Bag);
        existingBag?.Drop(tempBot, createNetworkEvent: true);

        const string testId = "test_twohanded_rifle";
        var preset = new Core.Loadout.Loadout(testId, "Two-Handed Rifle");
        preset.AddOrUpdateItem("assaultrifle", 1);

        int charId = LoadoutAssignments.GetCharacterKey(tempBot.Info!);
        ctx.OnCleanup(() =>
        {
            LoadoutAssignments.SetAssigned(charId, testId, assign: false);
            LoadoutRegistry.Delete(testId, save: false);
        });

        var q0Rifle = ctx.SpawnItem("assaultrifle", cabinet.Inventory, quality: 0);
        yield return GameTestWait.Until(() => q0Rifle.IsSpawned, 5f, "quality-0 assaultrifle spawned");

        LoadoutRegistry.Upsert(preset, save: false);
        LoadoutAssignments.SetAssigned(charId, testId, assign: true);
        ItemIndex.Rebuild();
        LoadoutCoordinator.TriggerGearUp(tempBot);

        yield return GameTestWait.Until(
            () => tempBot.Inventory.Contains(q0Rifle.Value!),
            18f,
            "bot acquired quality-0 assaultrifle");

        var q3Rifle = ctx.SpawnItem("assaultrifle", cabinet.Inventory, quality: 3);
        yield return GameTestWait.Until(() => q3Rifle.IsSpawned, 5f, "quality-3 assaultrifle spawned");

        ItemIndex.Rebuild();
        LoadoutCoordinator.TriggerGearUp(tempBot);

        yield return GameTestWait.Until(
            () => tempBot.Inventory.Contains(q3Rifle.Value!) && !tempBot.Inventory.Contains(q0Rifle.Value!),
            18f,
            "bot upgraded to quality-3 assaultrifle without dropping");
    }

    private static IEnumerable<GameTestWait?> TwoHandedConflictsExcluded(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        var baseBot = ctx.RequireBot();
        var riflePrefab = ctx.RequireItemPrefab("assaultrifle");
        var cabinet = FindAccessibleContainer(
            baseBot,
            riflePrefab,
            minEmptySlots: 3,
            "steelcabinet", "suppliescabinet", "mediumsteelcabinet", "mediumwindowedsteelcabinet", "securesteelcabinet");
        if (cabinet == null)
        {
            var cabinetSpawn = ctx.SpawnItem("steelcabinet", baseBot.WorldPosition);
            yield return GameTestWait.Until(() => cabinetSpawn.IsSpawned, 5f, "temp steelcabinet spawned");
            cabinet = cabinetSpawn.Value!.GetComponent<ItemContainer>();
        }
        ctx.Assert(cabinet != null, "No accessible container with space for conflict test items.");

        Character? tempBot = null;
        var getBot = QueueTempCrewBot(ctx, "ConflictTestBot", cabinet!.Item.WorldPosition);
        yield return GameTestWait.Until(
            () => (tempBot = getBot()) != null && tempBot.Submarine != null && tempBot.CurrentHull != null,
            8f,
            "temp bot spawned aboard");

        const string backpackTestId = "test_2h_backpack_conflict";
        const string multiTestId = "test_2h_multi_conflict";
        int charId = LoadoutAssignments.GetCharacterKey(tempBot!.Info!);
        ctx.OnCleanup(() =>
        {
            LoadoutAssignments.SetAssigned(charId, backpackTestId, assign: false);
            LoadoutAssignments.SetAssigned(charId, multiTestId, assign: false);
            LoadoutRegistry.Delete(backpackTestId, save: false);
            LoadoutRegistry.Delete(multiTestId, save: false);
        });

        var toolbelt = ctx.SpawnItem("toolbelt", cabinet.Inventory);
        var rifle = ctx.SpawnItem("assaultrifle", cabinet.Inventory);
        yield return GameTestWait.Until(() => toolbelt.IsSpawned && rifle.IsSpawned, 5f, "toolbelt and assaultrifle spawned");

        // Part A: Backpack slot + 2H weapon -> 2H weapon marked conflicting and excluded.
        var presetA = new Core.Loadout.Loadout(backpackTestId, "Backpack Conflict");
        presetA.SetSlot(LoadoutSlot.Backpack, "toolbelt");
        presetA.AddOrUpdateItem("assaultrifle", 1);

        var conflictsA = LoadoutResolver.GetItemConflicts(presetA.Slots, presetA.Items, LoadoutHelpers.IsTwoHandedWeapon);
        ctx.Assert(conflictsA.Length == 1 && conflictsA[0] == LoadoutItemConflict.BackpackSlot,
            "Expected BackpackSlot conflict for assaultrifle when Backpack slot is set.");

        LoadoutRegistry.Upsert(presetA, save: false);
        LoadoutAssignments.SetAssigned(charId, backpackTestId, assign: true);

        var resolvedA = LoadoutAssignments.ResolveFor(tempBot);
        ctx.Assert(resolvedA.Slots.TryGetValue(LoadoutSlot.Backpack, out var bp) && bp == "toolbelt",
            "Expected toolbelt in Backpack slot.");
        ctx.Assert(resolvedA.Items.All(i => i.PrefabId != "assaultrifle"),
            "Expected conflicting assaultrifle to be excluded from effective loadout.");

        ItemIndex.Rebuild();
        LoadoutCoordinator.TriggerGearUp(tempBot);

        yield return GameTestWait.Until(
            () => tempBot.Inventory.GetItemInLimbSlot(InvSlotType.Bag) == toolbelt.Value!,
            18f,
            "bot equipped toolbelt");
        yield return GameTestWait.Seconds(1.5f);
        ctx.Assert(!tempBot.Inventory.Contains(rifle.Value!),
            "Bot must not pick up assaultrifle when Backpack slot conflicts.");

        // Part B: No Backpack + multiple 2H weapons -> 1st kept with qty 1, 2nd excluded.
        LoadoutAssignments.SetAssigned(charId, backpackTestId, assign: false);
        if (!cabinet.Inventory.TryPutItem(toolbelt.Value!, tempBot, createNetworkEvent: true))
        {
            toolbelt.Value!.Drop(tempBot, createNetworkEvent: true);
        }

        var shotgun = ctx.SpawnItem("autoshotgun", cabinet.Inventory);
        yield return GameTestWait.Until(() => shotgun.IsSpawned, 5f, "autoshotgun spawned");

        var presetB = new Core.Loadout.Loadout(multiTestId, "Multi 2H Conflict");
        presetB.AddOrUpdateItem("assaultrifle", 2);
        presetB.AddOrUpdateItem("autoshotgun", 1);

        var conflictsB = LoadoutResolver.GetItemConflicts(presetB.Slots, presetB.Items, LoadoutHelpers.IsTwoHandedWeapon);
        ctx.Assert(conflictsB.Length == 2 &&
                   conflictsB[0] == LoadoutItemConflict.MultipleTwoHandedWeapons &&
                   conflictsB[1] == LoadoutItemConflict.MultipleTwoHandedWeapons,
            "Expected MultipleTwoHandedWeapons conflicts on qty>1 and 2nd 2H weapon.");

        LoadoutRegistry.Upsert(presetB, save: false);
        LoadoutAssignments.SetAssigned(charId, multiTestId, assign: true);

        var resolvedB = LoadoutAssignments.ResolveFor(tempBot);
        ctx.Assert(resolvedB.Items.Count == 1 &&
                   resolvedB.Items[0].PrefabId == "assaultrifle" &&
                   resolvedB.Items[0].Count == 1,
            "Expected only first 2H weapon with count 1 in effective loadout.");

        ItemIndex.Rebuild();
        LoadoutCoordinator.TriggerGearUp(tempBot);

        yield return GameTestWait.Until(
            () => tempBot.Inventory.Contains(rifle.Value!),
            18f,
            "bot acquired first 2H weapon (assaultrifle)");
        yield return GameTestWait.Seconds(1.5f);
        ctx.Assert(!tempBot.Inventory.Contains(shotgun.Value!),
            "Bot must not pick up conflicting second 2H weapon (autoshotgun).");
    }

    private static IEnumerable<GameTestWait?> TwoHandedOccupiedBagAndGearUpBackoff(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        var baseBot = ctx.RequireBot();
        var riflePrefab = ctx.RequireItemPrefab("assaultrifle");
        var cabinet = FindAccessibleContainer(
            baseBot,
            riflePrefab,
            minEmptySlots: 2,
            "steelcabinet", "suppliescabinet", "mediumsteelcabinet", "mediumwindowedsteelcabinet", "securesteelcabinet");
        if (cabinet == null)
        {
            var cabinetSpawn = ctx.SpawnItem("steelcabinet", baseBot.WorldPosition);
            yield return GameTestWait.Until(() => cabinetSpawn.IsSpawned, 5f, "temp steelcabinet spawned");
            cabinet = cabinetSpawn.Value!.GetComponent<ItemContainer>();
        }
        ctx.Assert(cabinet != null, "No accessible container with space for assaultrifle.");

        // Part A: Non-loadout item in Bag (smg) is vacated so assaultrifle equips into Bag during Gear up.
        Character? bagBot = null;
        var getBagBot = QueueTempCrewBot(ctx, "OccupiedBagRifleBot", cabinet!.Item.WorldPosition);
        yield return GameTestWait.Until(
            () => (bagBot = getBagBot()) != null && bagBot.Submarine != null && bagBot.CurrentHull != null,
            8f,
            "bagBot spawned aboard");

        var existingBag = bagBot!.Inventory.GetItemInLimbSlot(InvSlotType.Bag);
        existingBag?.Drop(bagBot, createNetworkEvent: true);

        var oldShotgun = ctx.SpawnItem("autoshotgun", bagBot.Inventory);
        var rifleA = ctx.SpawnItem("assaultrifle", cabinet.Inventory);
        yield return GameTestWait.Until(() => oldShotgun.IsSpawned && rifleA.IsSpawned, 5f, "autoshotgun and assaultrifle spawned");

        ctx.Assert(
            bagBot.Inventory.GetItemInLimbSlot(InvSlotType.Bag) == oldShotgun.Value ||
            bagBot.Inventory.TryPutItem(oldShotgun.Value!, bagBot, [InvSlotType.Bag], createNetworkEvent: true),
            "Failed to equip non-loadout autoshotgun in Bag slot.");
        ctx.Assert(bagBot.Inventory.GetItemInLimbSlot(InvSlotType.Bag) == oldShotgun.Value,
            "Non-loadout autoshotgun was not in Bag slot.");

        const string partAId = "test_2h_occupied_bag";
        var presetA = new Core.Loadout.Loadout(partAId, "Occupied Bag 2H");
        presetA.AddOrUpdateItem("assaultrifle", 1);

        int bagCharId = LoadoutAssignments.GetCharacterKey(bagBot.Info!);
        ctx.OnCleanup(() =>
        {
            LoadoutAssignments.SetAssigned(bagCharId, partAId, assign: false);
            LoadoutRegistry.Delete(partAId, save: false);
        });

        LoadoutRegistry.Upsert(presetA, save: false);
        LoadoutAssignments.SetAssigned(bagCharId, partAId, assign: true);
        ItemIndex.Rebuild();
        LoadoutCoordinator.TriggerGearUp(bagBot);

        yield return GameTestWait.Until(
            () => bagBot.Inventory.GetItemInLimbSlot(InvSlotType.Bag) == rifleA.Value &&
                  !LoadoutCoordinator.IsBotGearingUp(bagBot),
            18f,
            "bot vacated non-loadout autoshotgun from Bag, equipped assaultrifle, and finished Gear up");

        // Part B: When Bag holds a loadout-desired item inside a toolbelt and hands/pockets are full of loadout items,
        // Gear up backs off and terminates cleanly instead of stalling forever.
        Character? blockedBot = null;
        var getBlockedBot = QueueTempCrewBot(ctx, "BlockedGearUpBot", cabinet.Item.WorldPosition);
        yield return GameTestWait.Until(
            () => (blockedBot = getBlockedBot()) != null && blockedBot.Submarine != null && blockedBot.CurrentHull != null,
            8f,
            "blockedBot spawned aboard");

        var blockedExistingBag = blockedBot!.Inventory.GetItemInLimbSlot(InvSlotType.Bag);
        blockedExistingBag?.Drop(blockedBot, createNetworkEvent: true);

        var belt = ctx.SpawnItem("toolbelt", blockedBot.Inventory);
        yield return GameTestWait.Until(() => belt.IsSpawned, 5f, "belt spawned");

        ctx.Assert(
            blockedBot.Inventory.GetItemInLimbSlot(InvSlotType.Bag) == belt.Value ||
            blockedBot.Inventory.TryPutItem(belt.Value!, blockedBot, [InvSlotType.Bag], createNetworkEvent: true),
            "Failed to equip toolbelt on blockedBot.");

        for (int i = 0; i < blockedBot.Inventory.Capacity; i++)
        {
            if (blockedBot.Inventory.SlotTypes[i] != InvSlotType.Any) { continue; }
            foreach (var existing in blockedBot.Inventory.GetItemsAt(i).ToList())
            {
                existing?.Drop(blockedBot, createNetworkEvent: true);
            }
        }

        var beltWrenches = new List<SpawnHandle<Item>>();
        for (int i = 0; i < belt.Value!.OwnInventory.Capacity; i++)
        {
            beltWrenches.Add(ctx.SpawnItem("wrench", blockedBot.WorldPosition));
        }
        var pocketWrenches = new List<SpawnHandle<Item>>();
        for (int i = 0; i < blockedBot.Inventory.Capacity; i++)
        {
            if (blockedBot.Inventory.SlotTypes[i] == InvSlotType.Any && !blockedBot.Inventory.GetItemsAt(i).Any())
            {
                pocketWrenches.Add(ctx.SpawnItem("wrench", blockedBot.WorldPosition));
            }
        }
        yield return GameTestWait.Until(
            () => beltWrenches.TrueForAll(h => h.IsSpawned) && pocketWrenches.TrueForAll(h => h.IsSpawned),
            5f,
            "wrenches spawned");

        foreach (var w in beltWrenches)
        {
            ctx.Assert(belt.Value.OwnInventory.TryPutItem(w.Value!, blockedBot, createNetworkEvent: true),
                "Failed to put wrench into toolbelt.");
        }
        foreach (var w in pocketWrenches)
        {
            ctx.Assert(blockedBot.Inventory.TryPutItem(w.Value!, blockedBot, [InvSlotType.Any], createNetworkEvent: true),
                "Failed to put wrench into Any pocket slot.");
        }

        blockedBot.Inventory.GetItemInLimbSlot(InvSlotType.LeftHand)?.Drop(blockedBot, createNetworkEvent: true);
        blockedBot.Inventory.GetItemInLimbSlot(InvSlotType.RightHand)?.Drop(blockedBot, createNetworkEvent: true);

        var leftKnife = ctx.SpawnItem("divingknife", blockedBot.WorldPosition);
        var rightKnife = ctx.SpawnItem("divingknife", blockedBot.WorldPosition);
        var rifleB = ctx.SpawnItem("assaultrifle", cabinet.Inventory);
        yield return GameTestWait.Until(
            () => leftKnife.IsSpawned && rightKnife.IsSpawned && rifleB.IsSpawned,
            5f,
            "knives and blocked rifle spawned");

        ctx.Assert(
            blockedBot.Inventory.GetItemInLimbSlot(InvSlotType.LeftHand) == leftKnife.Value ||
            blockedBot.Inventory.TryPutItem(leftKnife.Value!, blockedBot, [InvSlotType.LeftHand], createNetworkEvent: true),
            "Failed to equip leftKnife.");
        ctx.Assert(
            blockedBot.Inventory.GetItemInLimbSlot(InvSlotType.RightHand) == rightKnife.Value ||
            blockedBot.Inventory.TryPutItem(rightKnife.Value!, blockedBot, [InvSlotType.RightHand], createNetworkEvent: true),
            "Failed to equip rightKnife.");

        int actualWrenchCount = blockedBot.Inventory.FindAllItems(i => i.Prefab.Identifier == "wrench", recursive: true).Count;
        ctx.Assert(belt.Value.OwnInventory.IsFull(takeStacksIntoAccount: false),
            "Expected toolbelt to be full.");
        ctx.Assert(
            blockedBot.Inventory.GetItemInLimbSlot(InvSlotType.LeftHand) == leftKnife.Value &&
            blockedBot.Inventory.GetItemInLimbSlot(InvSlotType.RightHand) == rightKnife.Value,
            "Expected both hands to hold divingknives before Gear up.");

        const string partBId = "test_2h_gearup_backoff";
        var presetB = new Core.Loadout.Loadout(partBId, "Blocked 2H Backoff");
        presetB.AddOrUpdateItem("divingknife", 2);
        presetB.AddOrUpdateItem("wrench", actualWrenchCount);
        presetB.AddOrUpdateItem("assaultrifle", 1);

        int blockedCharId = LoadoutAssignments.GetCharacterKey(blockedBot.Info!);
        ctx.OnCleanup(() =>
        {
            LoadoutAssignments.SetAssigned(blockedCharId, partBId, assign: false);
            LoadoutRegistry.Delete(partBId, save: false);
        });

        LoadoutRegistry.Upsert(presetB, save: false);
        LoadoutAssignments.SetAssigned(blockedCharId, partBId, assign: true);
        ItemIndex.Rebuild();
        LoadoutCoordinator.TriggerGearUp(blockedBot);

        yield return GameTestWait.Until(
            () => !LoadoutCoordinator.IsBotGearingUp(blockedBot) &&
                  LoadoutCoordinator.Backoff.IsInBackoff(blockedBot.ID, "assaultrifle", Timing.TotalTimeUnpaused),
            15f,
            "blocked Gear up backed off and terminated cleanly");
        ctx.Assert(!blockedBot.Inventory.Contains(rifleB.Value!),
            "Blocked bot should not have acquired assaultrifle.");
    }

    private static IEnumerable<GameTestWait?> TwoHandedSurvivesIdleAndTakeItem(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        var baseBot = ctx.RequireBot();

        Character? tempBot = null;
        var getBot = QueueTempCrewBot(ctx, "TwoHandedSurviveBot", baseBot.WorldPosition);
        yield return GameTestWait.Until(
            () => (tempBot = getBot()) != null && tempBot.Submarine != null && tempBot.CurrentHull != null,
            8f,
            "temp bot spawned aboard");
        ctx.Assert(tempBot != null, "Temp bot failed to spawn.");

        tempBot!.Inventory.GetItemInLimbSlot(InvSlotType.Bag)?.Drop(tempBot, createNetworkEvent: true);
        tempBot.Inventory.GetItemInLimbSlot(InvSlotType.LeftHand)?.Drop(tempBot, createNetworkEvent: true);
        tempBot.Inventory.GetItemInLimbSlot(InvSlotType.RightHand)?.Drop(tempBot, createNetworkEvent: true);

        var rifle = ctx.SpawnItem("assaultrifle", tempBot.WorldPosition);
        yield return GameTestWait.Until(() => rifle.IsSpawned, 5f, "assaultrifle spawned");

        ctx.Assert(
            tempBot.Inventory.TryPutItem(rifle.Value!, tempBot, [InvSlotType.LeftHand | InvSlotType.RightHand], createNetworkEvent: true),
            "Failed to equip assaultrifle into bot hands.");

        const string testId = "test_2h_survive";
        var preset = new Core.Loadout.Loadout(testId, "Two-Handed Survive");
        preset.AddOrUpdateItem("assaultrifle", 1);

        int charId = LoadoutAssignments.GetCharacterKey(tempBot.Info!);
        ctx.OnCleanup(() =>
        {
            LoadoutAssignments.SetAssigned(charId, testId, assign: false);
            LoadoutRegistry.Delete(testId, save: false);
        });

        LoadoutRegistry.Upsert(preset, save: false);
        LoadoutAssignments.SetAssigned(charId, testId, assign: true);

        // Part A: Idle AI should stow the held 2H loadout weapon into the empty Bag slot rather than keeping it stuck in hands.
        yield return GameTestWait.Until(
            () => tempBot.Inventory.GetItemInLimbSlot(InvSlotType.Bag) == rifle.Value,
            8f,
            "idle AI stowed assaultrifle into empty Bag slot");

        // Part B: Taking an item that needs hands while holding the 2H weapon must stow the rifle into Bag instead of dropping it.
        ctx.Assert(
            tempBot.Inventory.TryPutItem(rifle.Value!, tempBot, [InvSlotType.LeftHand | InvSlotType.RightHand], createNetworkEvent: true),
            "Failed to re-equip assaultrifle into hands for Part B.");

        var wrench = ctx.SpawnItem("wrench", tempBot.WorldPosition);
        yield return GameTestWait.Until(() => wrench.IsSpawned, 5f, "wrench spawned");

        ((HumanAIController)tempBot.AIController).TakeItem(wrench.Value!, tempBot.Inventory, equip: true, dropOtherIfCannotMove: true);

        ctx.Assert(tempBot.Inventory.Contains(rifle.Value!), "TakeItem dropped assaultrifle from bot inventory.");
        ctx.Assert(tempBot.Inventory.GetItemInLimbSlot(InvSlotType.Bag) == rifle.Value,
            "TakeItem did not stow assaultrifle into empty Bag slot.");
    }

    private static IEnumerable<GameTestWait?> UnreachableUpgradeBackoffTerminatesGearUp(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        var baseBot = ctx.RequireBot();
        var botHull = baseBot.CurrentHull;
        ctx.Assert(botHull != null, "Base bot is not in a hull.");

        var lockedHull = Hull.HullList.Find(h =>
            h != botHull &&
            h.Submarine == Submarine.MainSub &&
            h.ConnectedGaps.TrueForAll(g => !g.IsRoomToRoom || g.ConnectedDoor != null) &&
            Door.DoorList.Any(d => d.Item.Submarine == Submarine.MainSub && d.LinkedGap != null && d.LinkedGap.linkedTo.Contains(h)));
        ctx.Assert(lockedHull != null, "No sealable hull with doors found on Submarine.MainSub.");

        var doorsToLock = Door.DoorList
            .Where(d => d.Item.Submarine == Submarine.MainSub && d.LinkedGap != null && d.LinkedGap.linkedTo.Contains(lockedHull!))
            .ToList();
        ctx.Assert(doorsToLock.Count > 0, "Expected at least one door touching lockedHull.");

        var savedDoors = doorsToLock.Select(d => (Door: d, d.IsOpen, d.Stuck)).ToList();
        ctx.OnCleanup(() =>
        {
            foreach (var saved in savedDoors)
            {
                if (!saved.Door.Item.Removed)
                {
                    saved.Door.Stuck = saved.Stuck;
                    saved.Door.IsOpen = saved.IsOpen;
                }
            }
        });

        foreach (var door in doorsToLock)
        {
            door.IsOpen = false;
            door.Stuck = 100f;
        }

        Character? tempBot = null;
        var getBot = QueueTempCrewBot(ctx, "UnreachableUpgradeBot", botHull!.WorldPosition);
        yield return GameTestWait.Until(
            () => (tempBot = getBot()) != null && tempBot.Submarine != null && tempBot.CurrentHull != null,
            8f,
            "temp bot spawned aboard");
        ctx.Assert(tempBot != null, "Temp bot failed to spawn.");

        tempBot!.Inventory.GetItemInLimbSlot(InvSlotType.Bag)?.Drop(tempBot, createNetworkEvent: true);

        var q0Rifle = ctx.SpawnItem("assaultrifle", tempBot.Inventory, quality: 0);
        var q3Rifle = ctx.SpawnItem("assaultrifle", lockedHull!.WorldPosition, quality: 3);
        yield return GameTestWait.Until(() => q0Rifle.IsSpawned && q3Rifle.IsSpawned, 5f, "q0 and q3 rifles spawned");

        if (tempBot.Inventory.GetItemInLimbSlot(InvSlotType.Bag) != q0Rifle.Value)
        {
            ctx.Assert(
                tempBot.Inventory.TryPutItem(q0Rifle.Value!, tempBot, [InvSlotType.Bag], createNetworkEvent: true),
                "Failed to place q0 assaultrifle in Bag slot.");
        }

        const string testId = "test_unreachable_upgrade";
        var preset = new Core.Loadout.Loadout(testId, "Unreachable Upgrade");
        preset.AddOrUpdateItem("assaultrifle", 1);

        int charId = LoadoutAssignments.GetCharacterKey(tempBot.Info!);
        ctx.OnCleanup(() =>
        {
            LoadoutAssignments.SetAssigned(charId, testId, assign: false);
            LoadoutRegistry.Delete(testId, save: false);
        });

        LoadoutRegistry.Upsert(preset, save: false);
        LoadoutAssignments.SetAssigned(charId, testId, assign: true);
        ItemIndex.Rebuild();
        LoadoutCoordinator.TriggerGearUp(tempBot);

        yield return GameTestWait.Until(
            () => !LoadoutCoordinator.IsBotGearingUp(tempBot) &&
                  LoadoutCoordinator.Backoff.IsInBackoff(tempBot.ID, "assaultrifle", Timing.TotalTimeUnpaused),
            15f,
            "Gear up backed off and terminated on unreachable upgrade");
    }

    private static IEnumerable<GameTestWait?> UnreachableFallsBackToReachableCandidate(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        var baseBot = ctx.RequireBot();
        var botHull = baseBot.CurrentHull;
        ctx.Assert(botHull != null, "Base bot is not in a hull.");

        var lockedHull = Hull.HullList.Find(h =>
            h != botHull &&
            h.Submarine == Submarine.MainSub &&
            h.ConnectedGaps.TrueForAll(g => !g.IsRoomToRoom || g.ConnectedDoor != null) &&
            Door.DoorList.Any(d => d.Item.Submarine == Submarine.MainSub && d.LinkedGap != null && d.LinkedGap.linkedTo.Contains(h)));
        ctx.Assert(lockedHull != null, "No sealable hull with doors found on Submarine.MainSub.");

        var doorsToLock = Door.DoorList
            .Where(d => d.Item.Submarine == Submarine.MainSub && d.LinkedGap != null && d.LinkedGap.linkedTo.Contains(lockedHull!))
            .ToList();
        ctx.Assert(doorsToLock.Count > 0, "Expected at least one door touching lockedHull.");

        var savedDoors = doorsToLock.Select(d => (Door: d, d.IsOpen, d.Stuck)).ToList();
        ctx.OnCleanup(() =>
        {
            foreach (var saved in savedDoors)
            {
                if (!saved.Door.Item.Removed)
                {
                    saved.Door.Stuck = saved.Stuck;
                    saved.Door.IsOpen = saved.IsOpen;
                }
            }
        });

        foreach (var door in doorsToLock)
        {
            door.IsOpen = false;
            door.Stuck = 100f;
        }

        Character? tempBot = null;
        var getBot = QueueTempCrewBot(ctx, "FallbackRifleBot", botHull!.WorldPosition);
        yield return GameTestWait.Until(
            () => (tempBot = getBot()) != null && tempBot.Submarine != null && tempBot.CurrentHull != null,
            8f,
            "temp bot spawned aboard");
        ctx.Assert(tempBot != null, "Temp bot failed to spawn.");

        tempBot!.Inventory.GetItemInLimbSlot(InvSlotType.Bag)?.Drop(tempBot, createNetworkEvent: true);

        var riflePrefab = ctx.RequireItemPrefab("assaultrifle");
        var cabinet = FindAccessibleContainer(baseBot, riflePrefab, "steelcabinet", "suppliescabinet", "mediumsteelcabinet");
        ctx.Assert(cabinet != null, "No accessible cabinet with space for assaultrifle found on submarine.");

        var q3Rifle = ctx.SpawnItem("assaultrifle", lockedHull!.WorldPosition, quality: 3);
        var q1Rifle = ctx.SpawnItem("assaultrifle", cabinet!.Inventory, quality: 1);
        yield return GameTestWait.Until(() => q3Rifle.IsSpawned && q1Rifle.IsSpawned, 5f, "q3 and q1 rifles spawned");
        ctx.Assert(q1Rifle.Value!.Container == cabinet.Item, "Expected q1 assaultrifle to spawn inside cabinet.");

        const string testId = "test_fallback_candidate";
        var preset = new Core.Loadout.Loadout(testId, "Fallback Candidate");
        preset.AddOrUpdateItem("assaultrifle", 1);

        int charId = LoadoutAssignments.GetCharacterKey(tempBot.Info!);
        ctx.OnCleanup(() =>
        {
            LoadoutAssignments.SetAssigned(charId, testId, assign: false);
            LoadoutRegistry.Delete(testId, save: false);
        });

        LoadoutRegistry.Upsert(preset, save: false);
        LoadoutAssignments.SetAssigned(charId, testId, assign: true);
        ItemIndex.Rebuild();
        LoadoutCoordinator.TriggerGearUp(tempBot);

        yield return GameTestWait.Until(
            () => tempBot.Inventory.Contains(q1Rifle.Value!) && !LoadoutCoordinator.IsBotGearingUp(tempBot),
            18f,
            "bot falls back to reachable q1 assaultrifle and finishes Gear up");
    }

    private static IEnumerable<GameTestWait?> TwoHandedHandsProtectOrderToolAndNoPartialDrop(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        var baseBot = ctx.RequireBot();
        var riflePrefab = ctx.RequireItemPrefab("assaultrifle");
        var cabinet = FindAccessibleContainer(baseBot, riflePrefab, "steelcabinet", "suppliescabinet", "mediumsteelcabinet");
        ctx.Assert(cabinet != null, "No accessible cabinet with space for assaultrifle found on submarine.");

        Character? tempBot = null;
        var getBot = QueueTempCrewBot(ctx, "HandProtectBot", cabinet!.Item.WorldPosition);
        yield return GameTestWait.Until(
            () => (tempBot = getBot()) != null && tempBot.Submarine != null && tempBot.CurrentHull != null,
            8f,
            "temp bot spawned aboard");
        ctx.Assert(tempBot != null, "Temp bot failed to spawn.");
        var inv = tempBot!.Inventory;
        var hai = (HumanAIController)tempBot.AIController;

        // Clear existing bag, pockets, and hands.
        inv.GetItemInLimbSlot(InvSlotType.Bag)?.Drop(tempBot, createNetworkEvent: true);
        for (int i = 0; i < inv.Capacity; i++)
        {
            if (inv.SlotTypes[i] is InvSlotType.Any or InvSlotType.LeftHand or InvSlotType.RightHand)
            {
                foreach (var existing in inv.GetItemsAt(i).ToList())
                {
                    existing.Drop(tempBot, createNetworkEvent: true);
                }
            }
        }

        // Equip a toolbelt and fill it + all Any pocket slots with wrenches.
        var belt = ctx.SpawnItem("toolbelt", tempBot.WorldPosition);
        yield return GameTestWait.Until(() => belt.IsSpawned, 5f, "toolbelt spawned");
        ctx.Assert(
            inv.GetItemInLimbSlot(InvSlotType.Bag) == belt.Value ||
            inv.TryPutItem(belt.Value!, tempBot, [InvSlotType.Bag], createNetworkEvent: true),
            "Failed to equip toolbelt in Bag.");

        int anySlotCount = 0;
        for (int i = 0; i < inv.Capacity; i++)
        {
            if (inv.SlotTypes[i] == InvSlotType.Any) { anySlotCount++; }
        }
        int totalWrenchesToSpawn = belt.Value!.OwnInventory.Capacity + anySlotCount;
        var wrenchSpawns = new List<SpawnHandle<Item>>(totalWrenchesToSpawn);
        for (int i = 0; i < totalWrenchesToSpawn; i++)
        {
            wrenchSpawns.Add(ctx.SpawnItem("wrench", tempBot.WorldPosition));
        }

        var rifle = ctx.SpawnItem("assaultrifle", cabinet.Inventory);
        var weldingtool = ctx.SpawnItem("weldingtool", tempBot.WorldPosition);
        var screwdriver = ctx.SpawnItem("screwdriver", tempBot.WorldPosition);
        yield return GameTestWait.Until(
            () => wrenchSpawns.TrueForAll(w => w.IsSpawned) && rifle.IsSpawned && weldingtool.IsSpawned && screwdriver.IsSpawned,
            8f,
            "wrenches, rifle, weldingtool, and screwdriver spawned");

        foreach (var w in wrenchSpawns)
        {
            if (!belt.Value.OwnInventory.IsFull(takeStacksIntoAccount: false))
            {
                belt.Value.OwnInventory.TryPutItem(w.Value!, tempBot, createNetworkEvent: true);
            }
            else
            {
                inv.TryPutItem(w.Value!, tempBot, [InvSlotType.Any], createNetworkEvent: true);
            }
        }
        ctx.Assert(belt.Value.OwnInventory.IsFull(takeStacksIntoAccount: false), "Expected toolbelt to be full of wrenches.");

        // Part A: active-order weldingtool in RightHand + junk screwdriver in LeftHand.
        var fixLeaksPrefab = OrderPrefab.Prefabs["fixleaks".ToIdentifier()];
        hai.ObjectiveManager.SetOrder(new Order(fixLeaksPrefab, (Entity?)null, (ItemComponent?)null, tempBot), speak: false);
        hai.ObjectiveManager.SortObjectives();

        ctx.Assert(
            inv.GetItemInLimbSlot(InvSlotType.RightHand) == weldingtool.Value ||
            inv.TryPutItem(weldingtool.Value!, tempBot, [InvSlotType.RightHand], createNetworkEvent: true),
            "Failed to equip weldingtool in RightHand.");
        ctx.Assert(
            inv.GetItemInLimbSlot(InvSlotType.LeftHand) == screwdriver.Value ||
            inv.TryPutItem(screwdriver.Value!, tempBot, [InvSlotType.LeftHand], createNetworkEvent: true),
            "Failed to equip screwdriver in LeftHand.");

        int actualWrenches = inv.FindAllItems(i => i.Prefab.Identifier == "wrench", recursive: true).Count;
        const string testId = "test_hand_protect";
        var preset = new Core.Loadout.Loadout(testId, "Hand Protect");
        preset.AddOrUpdateItem("wrench", actualWrenches);
        preset.AddOrUpdateItem("assaultrifle", 1);

        int charId = LoadoutAssignments.GetCharacterKey(tempBot.Info!);
        ctx.OnCleanup(() =>
        {
            LoadoutAssignments.SetAssigned(charId, testId, assign: false);
            LoadoutRegistry.Delete(testId, save: false);
        });

        LoadoutRegistry.Upsert(preset, save: false);
        LoadoutAssignments.SetAssigned(charId, testId, assign: true);
        ItemIndex.Rebuild();
        LoadoutCoordinator.TriggerGearUp(tempBot);

        yield return GameTestWait.Until(
            () => !LoadoutCoordinator.IsBotGearingUp(tempBot),
            15f,
            "Part A Gear up finished");

        ctx.Assert(inv.Contains(weldingtool.Value!), "Active-order weldingtool in hand must not be dropped for a loadout item.");
        ctx.Assert(inv.Contains(screwdriver.Value!), "Other hand must not be partially dropped when a 2H equip is blocked.");
        ctx.Assert(!inv.Contains(rifle.Value!),
            $"Rifle should not have been equipped while hands were blocked. " +
            string.Create(CultureInfo.InvariantCulture, $"rifleParent={rifle.Value!.ParentInventory?.Owner?.ToString()} rifleIdx={inv.FindIndex(rifle.Value!)} ") +
            string.Create(CultureInfo.InvariantCulture, $"weldIdx={inv.FindIndex(weldingtool.Value!)} screwIdx={inv.FindIndex(screwdriver.Value!)} ") +
            $"bag={inv.GetItemInLimbSlot(InvSlotType.Bag)?.Prefab.Identifier} " +
            string.Create(CultureInfo.InvariantCulture, $"anyUsed={Enumerable.Range(0, inv.Capacity).Count(i => inv.SlotTypes[i] == InvSlotType.Any && inv.GetItemsAt(i).Any())}/{anySlotCount}"));

        // Part B: clear order, loadout divingknife in LeftHand + junk screwdriver in RightHand.
        if (OrderPrefab.Prefabs.TryGet("dismissed".ToIdentifier(), out var dismissedPrefab))
        {
            hai.ObjectiveManager.SetOrder(
                new Order(dismissedPrefab, Identifier.Empty, targetEntity: null, targetItem: null, orderGiver: tempBot),
                speak: false);
        }
        else
        {
            tempBot.Info?.ClearCurrentOrders();
        }
        weldingtool.Value!.Drop(tempBot, createNetworkEvent: true);

        var knife = ctx.SpawnItem("divingknife", tempBot.WorldPosition);
        yield return GameTestWait.Until(() => knife.IsSpawned, 5f, "divingknife spawned");

        ctx.Assert(
            inv.GetItemInLimbSlot(InvSlotType.RightHand) == screwdriver.Value ||
            inv.TryPutItem(screwdriver.Value!, tempBot, [InvSlotType.RightHand], createNetworkEvent: true),
            "Failed to equip screwdriver in RightHand for Part B.");
        ctx.Assert(
            inv.GetItemInLimbSlot(InvSlotType.LeftHand) == knife.Value ||
            inv.TryPutItem(knife.Value!, tempBot, [InvSlotType.LeftHand], createNetworkEvent: true),
            "Failed to equip divingknife in LeftHand for Part B.");

        preset.AddOrUpdateItem("divingknife", 1);
        LoadoutRegistry.Upsert(preset, save: false);
        LoadoutCoordinator.TriggerGearUp(tempBot);

        yield return GameTestWait.Until(
            () => !LoadoutCoordinator.IsBotGearingUp(tempBot),
            15f,
            "Part B Gear up finished");

        ctx.Assert(inv.Contains(screwdriver.Value!), "RightHand junk must not be dropped when LeftHand loadout item blocks 2H equip.");
        ctx.Assert(inv.Contains(knife.Value!), "LeftHand loadout divingknife must not be dropped.");
        ctx.Assert(!inv.Contains(rifle.Value!), "Rifle should not have been equipped while LeftHand held a loadout item.");
    }

    private static IEnumerable<GameTestWait?> FreshIndexAndSourceTransitionWake(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        var baseBot = ctx.RequireBot();
        var cabinet = FindAccessibleContainer(baseBot, ctx.RequireItemPrefab("clownmask"), minEmptySlots: 2, "steelcabinet", "suppliescabinet", "mediumsteelcabinet");
        ctx.Assert(cabinet != null, "No accessible cabinet with 2 empty slots found on submarine.");

        Character? tempBot = null;
        var getBot = QueueTempCrewBot(ctx, "FreshIndexBot", cabinet!.Item.WorldPosition);
        yield return GameTestWait.Until(
            () => (tempBot = getBot()) != null && tempBot.Submarine != null && tempBot.CurrentHull != null,
            8f,
            "temp bot spawned aboard");
        ctx.Assert(tempBot != null, "Temp bot failed to spawn.");
        int charId = LoadoutAssignments.GetCharacterKey(tempBot!.Info!);

        // Part A: immediate TriggerGearUp without manual ItemIndex.Rebuild()
        ItemIndex.Rebuild();
        var mask = ctx.SpawnItem("clownmask", cabinet.Inventory);
        yield return GameTestWait.Until(() => mask.IsSpawned, 5f, "clownmask spawned in cabinet");

        const string testIdA = "test_fresh_index_a";
        var presetA = new Core.Loadout.Loadout(testIdA, "Fresh Index A");
        presetA.SetSlot(LoadoutSlot.Headgear, "clownmask");
        ctx.OnCleanup(() =>
        {
            LoadoutAssignments.SetAssigned(charId, testIdA, assign: false);
            LoadoutRegistry.Delete(testIdA, save: false);
        });

        LoadoutRegistry.Upsert(presetA, save: false);
        LoadoutAssignments.SetAssigned(charId, testIdA, assign: true);
        LoadoutCoordinator.TriggerGearUp(tempBot);
        ctx.Assert(
            !LoadoutCoordinator.Backoff.IsInBackoff(tempBot.ID, "clownmask", Timing.TotalTimeUnpaused),
            "clownmask must not enter backoff immediately after TriggerGearUp (stale ItemIndex).");

        yield return GameTestWait.Until(
            () => tempBot.Inventory.GetItemInLimbSlot(InvSlotType.Head) == mask.Value,
            8f,
            "TriggerGearUp equips newly spawned clownmask without prior manual ItemIndex.Rebuild()");
        ctx.Assert(
            !LoadoutCoordinator.Backoff.IsInBackoff(tempBot.ID, "clownmask", Timing.TotalTimeUnpaused),
            "clownmask must not be in backoff after TriggerGearUp.");

        // Part B: moving already-indexed item from character into cabinet clears backoff and wakes scan
        var horn = ctx.SpawnItem("bikehorn", baseBot.Inventory);
        yield return GameTestWait.Until(() => horn.IsSpawned, 5f, "bikehorn spawned in baseBot inventory");
        ItemIndex.Rebuild();
        ItemIndex.ConsumePendingNewPrefabs([]);

        const string testIdB = "test_fresh_index_b";
        var presetB = new Core.Loadout.Loadout(testIdB, "Fresh Index B");
        presetB.AddOrUpdateItem("bikehorn", 1);
        ctx.OnCleanup(() =>
        {
            LoadoutAssignments.SetAssigned(charId, testIdB, assign: false);
            LoadoutRegistry.Delete(testIdB, save: false);
        });

        LoadoutRegistry.Upsert(presetB, save: false);
        LoadoutAssignments.SetAssigned(charId, testIdB, assign: true);
        LoadoutCoordinator.EvaluateBot(tempBot, isGearUp: false);

        ctx.Assert(
            LoadoutCoordinator.Backoff.IsInBackoff(tempBot.ID, "bikehorn", Timing.TotalTimeUnpaused),
            "Expected tempBot to enter backoff for bikehorn while only held by another character.");

        ctx.Assert(
            cabinet.Inventory.TryPutItem(horn.Value!, baseBot, createNetworkEvent: true),
            "Failed to move bikehorn from baseBot to cabinet.");

        yield return GameTestWait.Until(
            () => tempBot.Inventory.Contains(horn.Value!),
            8f,
            "moving already-indexed bikehorn into cabinet clears backoff and wakes bot scan");
    }

    private static IEnumerable<GameTestWait?> DepletedVsQualityNoOscillation(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        var baseBot = ctx.RequireBot();
        var tankPrefab = ctx.RequireItemPrefab("oxygentank");
        var cabinet = FindAccessibleContainer(baseBot, tankPrefab, "steelcabinet", "suppliescabinet", "mediumsteelcabinet");
        ctx.Assert(cabinet != null, "No accessible cabinet with space for oxygentank found on submarine.");

        Character? tempBot = null;
        var getBot = QueueTempCrewBot(ctx, "NoOscillationBot", cabinet!.Item.WorldPosition);
        yield return GameTestWait.Until(
            () => (tempBot = getBot()) != null && tempBot.Submarine != null && tempBot.CurrentHull != null,
            8f,
            "temp bot spawned aboard");
        ctx.Assert(tempBot != null, "Temp bot failed to spawn.");

        var fullTank = ctx.SpawnItem("oxygentank", tempBot!.Inventory, quality: 0, condition: 100f);
        var lowQ2Tank = ctx.SpawnItem("oxygentank", cabinet.Inventory, quality: 2, condition: 5f);
        yield return GameTestWait.Until(() => fullTank.IsSpawned && lowQ2Tank.IsSpawned, 5f, "oxygen tanks spawned");

        const string testId = "test_no_oscillation";
        var preset = new Core.Loadout.Loadout(testId, "No Oscillation");
        preset.AddOrUpdateItem("oxygentank", 1);

        int charId = LoadoutAssignments.GetCharacterKey(tempBot.Info!);
        ctx.OnCleanup(() =>
        {
            LoadoutAssignments.SetAssigned(charId, testId, assign: false);
            LoadoutRegistry.Delete(testId, save: false);
        });

        LoadoutRegistry.Upsert(preset, save: false);
        LoadoutAssignments.SetAssigned(charId, testId, assign: true);
        ItemIndex.Rebuild();
        LoadoutCoordinator.TriggerGearUp(tempBot);

        for (int i = 0; i < 25; i++)
        {
            yield return GameTestWait.Seconds(0.1f);
            ctx.Assert(
                tempBot.Inventory.Contains(fullTank.Value!) && !tempBot.Inventory.Contains(lowQ2Tank.Value!),
                string.Create(CultureInfo.InvariantCulture, $"Bot swapped full Q0 oxygentank for 5% Q2 oxygentank on tick {i}."));
        }
    }

    private static IEnumerable<GameTestWait?> UpgradePreservesContainedItems(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        var baseBot = ctx.RequireBot();
        var riflePrefab = ctx.RequireItemPrefab("assaultrifle");

        var preferredCabinetIds = new[]
        {
            "steelcabinet",
            "suppliescabinet",
            "mediumsteelcabinet",
            "mediumwindowedsteelcabinet",
            "securesteelcabinet"
        };

        ItemContainer? cabinet = null;
        foreach (string id in preferredCabinetIds)
        {
            cabinet = Item.ItemList
                .Select(i => i.GetComponent<ItemContainer>())
                .FirstOrDefault(c => c != null &&
                                     !c.Item.Removed &&
                                     c.Item.Submarine == Submarine.MainSub &&
                                     c.Item.Prefab.Identifier == id.ToIdentifier() &&
                                     c.Item.HasAccess(baseBot) &&
                                     !c.Inventory.IsFull(takeStacksIntoAccount: false) &&
                                     c.Inventory.CanProbablyBePut(riflePrefab));
            if (cabinet != null) { break; }
        }

        if (cabinet == null)
        {
            var tempCab = ctx.SpawnItem("steelcabinet", baseBot.WorldPosition);
            yield return GameTestWait.Until(() => tempCab.IsSpawned, 5f, "temp steelcabinet spawned");
            cabinet = tempCab.Value!.GetComponent<ItemContainer>();
            ctx.Assert(cabinet != null, "Spawned steelcabinet missing ItemContainer.");
        }

        // Part A: weapon upgrade preserves loaded magazine
        Character? tempBot = null;
        var getBotA = QueueTempCrewBot(ctx, "UpgradeContainBot", cabinet!.Item.WorldPosition);
        yield return GameTestWait.Until(
            () => (tempBot = getBotA()) != null && tempBot.Submarine != null && tempBot.CurrentHull != null,
            8f,
            "UpgradeContainBot spawned aboard");
        ctx.Assert(tempBot != null, "UpgradeContainBot failed to spawn.");

        tempBot!.Inventory.GetItemInLimbSlot(InvSlotType.Bag)?.Drop(tempBot, createNetworkEvent: true);

        var q0Rifle = ctx.SpawnItem("assaultrifle", tempBot.WorldPosition, quality: 0);
        var mag = ctx.SpawnItem("assaultriflemagazine", tempBot.WorldPosition);
        var q3Rifle = ctx.SpawnItem("assaultrifle", cabinet.Inventory, quality: 3);
        yield return GameTestWait.Until(
            () => q0Rifle.IsSpawned && mag.IsSpawned && q3Rifle.IsSpawned,
            5f,
            "Part A items spawned");

        ctx.Assert(
            q0Rifle.Value!.OwnInventory != null &&
            q0Rifle.Value.OwnInventory.TryPutItem(mag.Value!, tempBot, createNetworkEvent: true),
            "Failed to load assaultriflemagazine into Q0 assaultrifle.");
        ctx.Assert(
            tempBot.Inventory.GetItemInLimbSlot(InvSlotType.Bag) == q0Rifle.Value ||
            tempBot.Inventory.TryPutItem(q0Rifle.Value, tempBot, [InvSlotType.Bag], createNetworkEvent: true),
            "Failed to equip Q0 assaultrifle in Bag slot.");

        const string presetAId = "test_upgrade_preserve_a";
        var presetA = new Core.Loadout.Loadout(presetAId, "Upgrade Preserve A");
        presetA.AddOrUpdateItem("assaultrifle", 1);

        int charAId = LoadoutAssignments.GetCharacterKey(tempBot.Info!);
        ctx.OnCleanup(() =>
        {
            LoadoutAssignments.SetAssigned(charAId, presetAId, assign: false);
            LoadoutRegistry.Delete(presetAId, save: false);
        });

        LoadoutRegistry.Upsert(presetA, save: false);
        LoadoutAssignments.SetAssigned(charAId, presetAId, assign: true);
        ItemIndex.Rebuild();
        LoadoutCoordinator.TriggerGearUp(tempBot);

        yield return GameTestWait.Until(
            () => tempBot.Inventory.Contains(q3Rifle.Value!) && !tempBot.Inventory.Contains(q0Rifle.Value!),
            18f,
            "UpgradeContainBot upgraded Q0 assaultrifle to Q3");

        ctx.Assert(
            tempBot.Inventory.FindAllItems(recursive: true).Contains(mag.Value!),
            "Bot lost loaded assaultriflemagazine inside old Q0 assaultrifle during upgrade.");

        // Part B: wearable container swap preserves contents
        Character? beltBot = null;
        var getBotB = QueueTempCrewBot(ctx, "BeltSwapBot", cabinet.Item.WorldPosition);
        yield return GameTestWait.Until(
            () => (beltBot = getBotB()) != null && beltBot.Submarine != null && beltBot.CurrentHull != null,
            8f,
            "BeltSwapBot spawned aboard");
        ctx.Assert(beltBot != null, "BeltSwapBot failed to spawn.");

        beltBot!.Inventory.GetItemInLimbSlot(InvSlotType.Bag)?.Drop(beltBot, createNetworkEvent: true);

        var toolbelt = ctx.SpawnItem("toolbelt", beltBot.WorldPosition);
        var wrench = ctx.SpawnItem("wrench", beltBot.WorldPosition);
        var backpack = ctx.SpawnItem("backpack", cabinet.Inventory);
        yield return GameTestWait.Until(
            () => toolbelt.IsSpawned && wrench.IsSpawned && backpack.IsSpawned,
            5f,
            "Part B items spawned");

        ctx.Assert(
            beltBot.Inventory.GetItemInLimbSlot(InvSlotType.Bag) == toolbelt.Value ||
            beltBot.Inventory.TryPutItem(toolbelt.Value!, beltBot, [InvSlotType.Bag], createNetworkEvent: true),
            "Failed to equip toolbelt in Bag slot.");
        ctx.Assert(
            toolbelt.Value!.OwnInventory != null &&
            toolbelt.Value.OwnInventory.TryPutItem(wrench.Value!, beltBot, createNetworkEvent: true),
            "Failed to put wrench into toolbelt.");

        const string presetBId = "test_upgrade_preserve_b";
        var presetB = new Core.Loadout.Loadout(presetBId, "Upgrade Preserve B");
        presetB.Slots[LoadoutSlot.Backpack] = "backpack";
        presetB.AddOrUpdateItem("wrench", 1);

        int charBId = LoadoutAssignments.GetCharacterKey(beltBot.Info!);
        ctx.OnCleanup(() =>
        {
            LoadoutAssignments.SetAssigned(charBId, presetBId, assign: false);
            LoadoutRegistry.Delete(presetBId, save: false);
        });

        LoadoutRegistry.Upsert(presetB, save: false);
        LoadoutAssignments.SetAssigned(charBId, presetBId, assign: true);
        ItemIndex.Rebuild();
        LoadoutCoordinator.TriggerGearUp(beltBot);

        yield return GameTestWait.Until(
            () => beltBot.Inventory.GetItemInLimbSlot(InvSlotType.Bag) == backpack.Value,
            18f,
            "BeltSwapBot swapped toolbelt for backpack");

        ctx.Assert(
            beltBot.Inventory.FindAllItems(recursive: true).Contains(wrench.Value!),
            "Bot lost wrench inside old toolbelt when swapping to backpack.");
    }

    private static IEnumerable<GameTestWait?> SourcesToolboxAllowedDevicesBlocked(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        var bot = ctx.RequireBot();
        var allowedSubs = SubmarineHelpers.GetAllowedSubmarines(bot);

        var toolbox = ctx.SpawnItem("toolbox", bot.WorldPosition);
        var scooter = ctx.SpawnItem("underwaterscooter", bot.WorldPosition);
        var headset = ctx.SpawnItem("headset", bot.WorldPosition);
        var beacon = ctx.SpawnItem("sonarbeacon", bot.WorldPosition);
        var shell = ctx.SpawnItem("railgunshell", bot.WorldPosition);
        yield return GameTestWait.Until(
            () => toolbox.IsSpawned && scooter.IsSpawned && headset.IsSpawned && beacon.IsSpawned && shell.IsSpawned,
            5f,
            "container items spawned");

        var wrench = ctx.SpawnItem("wrench", bot.WorldPosition);
        var scooterBat = ctx.SpawnItem("batterycell", bot.WorldPosition);
        var headsetBat = ctx.SpawnItem("batterycell", bot.WorldPosition);
        var beaconBat = ctx.SpawnItem("batterycell", bot.WorldPosition);
        var shellExplosive = ctx.SpawnItem("uex", bot.WorldPosition);
        yield return GameTestWait.Until(
            () => wrench.IsSpawned && scooterBat.IsSpawned && headsetBat.IsSpawned && beaconBat.IsSpawned && shellExplosive.IsSpawned,
            5f,
            "contained items spawned");

        Item ResolveOrPut(Item container, Item candidate)
        {
            var inv = container.OwnInventory;
            ctx.Assert(inv != null, $"Container {container.Prefab.Identifier} missing OwnInventory.");
            if (inv!.TryPutItem(candidate, bot, createNetworkEvent: true)) { return candidate; }
            var existing = inv.AllItems.FirstOrDefault(i => i != null && !i.Removed && i.Prefab.Identifier == candidate.Prefab.Identifier);
            ctx.Assert(existing != null, $"Failed to put {candidate.Prefab.Identifier} into {container.Prefab.Identifier}.");
            return existing!;
        }

        var wrenchItem = ResolveOrPut(toolbox.Value!, wrench.Value!);
        var scooterBatItem = ResolveOrPut(scooter.Value!, scooterBat.Value!);
        Item? headsetBatItem = headset.Value!.OwnInventory != null ? ResolveOrPut(headset.Value!, headsetBat.Value!) : null;
        var beaconBatItem = ResolveOrPut(beacon.Value!, beaconBat.Value!);
        var shellExplosiveItem = ResolveOrPut(shell.Value!, shellExplosive.Value!);

        ctx.Assert(LoadoutHelpers.IsAllowedSource(wrenchItem, bot, allowedSubs),
            "Items inside a toolbox must be allowed loadout sources.");
        ctx.Assert(!LoadoutHelpers.IsAllowedSource(scooterBatItem, bot, allowedSubs),
            "Battery inside underwaterscooter must be excluded.");
        if (headsetBatItem != null)
        {
            ctx.Assert(!LoadoutHelpers.IsAllowedSource(headsetBatItem, bot, allowedSubs),
                "Battery inside headset must be excluded.");
        }
        ctx.Assert(!LoadoutHelpers.IsAllowedSource(beaconBatItem, bot, allowedSubs),
            "Battery inside sonarbeacon must be excluded.");
        ctx.Assert(!LoadoutHelpers.IsAllowedSource(shellExplosiveItem, bot, allowedSubs),
            "Explosive inside railgunshell must be excluded.");
    }

    private static IEnumerable<GameTestWait?> BusyBotDoesNotStarveGearUp(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        var baseBot = ctx.RequireBot();

        Character? busyBot = null;
        Character? gearUpBot = null;
        var getBusy = QueueTempCrewBot(ctx, "BusyOrderBot", baseBot.WorldPosition);
        var getGearUp = QueueTempCrewBot(ctx, "GearUpStarveBot", baseBot.WorldPosition);
        var mask = ctx.SpawnItem("clownmask", baseBot.WorldPosition);
        yield return GameTestWait.Until(
            () => (busyBot = getBusy()) != null && busyBot.Submarine != null && busyBot.CurrentHull != null &&
                  (gearUpBot = getGearUp()) != null && gearUpBot.Submarine != null && gearUpBot.CurrentHull != null &&
                  mask.IsSpawned,
            8f,
            "busyBot, gearUpBot, and clownmask spawned");

        var busyHai = (HumanAIController)busyBot!.AIController;
        var waitPrefab = OrderPrefab.Prefabs["wait".ToIdentifier()];
        busyBot.SetOrder(
            new Order(waitPrefab, Identifier.Empty, target: null, orderGiver: null)
                .WithManualPriority(CharacterInfo.HighestManualOrderPriority),
            isNewOrder: true,
            speak: false);
        busyHai.ObjectiveManager.SortObjectives();

        yield return GameTestWait.Until(
            () => busyHai.ObjectiveManager.CurrentObjective != null &&
                  busyHai.ObjectiveManager.CurrentObjective.Priority > LoadoutObjective.BackgroundPriority,
            3f,
            "busyBot executing wait order above BackgroundPriority");

        const string presetId = "test_busy_reserve";
        var preset = new Core.Loadout.Loadout(presetId, "Busy Reserve");
        preset.Slots[LoadoutSlot.Headgear] = "clownmask";

        int busyKey = LoadoutAssignments.GetCharacterKey(busyBot.Info!);
        int gearUpKey = LoadoutAssignments.GetCharacterKey(gearUpBot!.Info!);
        ctx.OnCleanup(() =>
        {
            LoadoutAssignments.SetAssigned(busyKey, presetId, assign: false);
            LoadoutAssignments.SetAssigned(gearUpKey, presetId, assign: false);
            LoadoutRegistry.Delete(presetId, save: false);
        });

        LoadoutRegistry.Upsert(preset, save: false);
        LoadoutAssignments.SetAssigned(busyKey, presetId, assign: true);
        LoadoutAssignments.SetAssigned(gearUpKey, presetId, assign: true);
        ItemIndex.Rebuild();

        LoadoutCoordinator.EvaluateBot(busyBot, isGearUp: false);
        ctx.Assert(
            !LoadoutCoordinator.Reservations.IsReservedByOther(mask.Value!.ID, gearUpBot.ID, Timing.TotalTimeUnpaused),
            "Busy bot on higher-priority order must not phantom-reserve item.");

        LoadoutCoordinator.TriggerGearUp(gearUpBot);
        yield return GameTestWait.Until(
            () => gearUpBot.Inventory.GetItemInLimbSlot(InvSlotType.Head) == mask.Value,
            15f,
            "gearUpBot equipped clownmask");
    }

    private static IEnumerable<GameTestWait?> PlayerTakeoverClearsGearUp(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        var baseBot = ctx.RequireBot();

        bool IsDrySafeOtherHull(Hull h) =>
            h != baseBot.CurrentHull &&
            h.Submarine == Submarine.MainSub &&
            !h.IsWetRoom &&
            !HullSafetyHelpers.IsHullHazardous(h, baseBot) &&
            !HullSafetyHelpers.HullHasEnemy(h, baseBot) &&
            h.WaterPercentage < 10f &&
            h.FireCount == 0;

        var otherHull = Hull.HullList.Find(h =>
            IsDrySafeOtherHull(h) &&
            Vector2.Distance(h.WorldPosition, baseBot.WorldPosition) > 300f)
            ?? Hull.HullList.Find(IsDrySafeOtherHull);
        Vector2 maskPos = otherHull != null ? otherHull.WorldPosition : baseBot.WorldPosition + new Vector2(400f, 0f);

        var tempCab = ctx.SpawnItem("steelcabinet", maskPos);
        yield return GameTestWait.Until(() => tempCab.IsSpawned, 5f, "temp steelcabinet spawned");
        var cabinet = tempCab.Value!.GetComponent<ItemContainer>();
        ctx.Assert(cabinet != null, "Spawned steelcabinet missing ItemContainer.");

        Character? tempBot = null;
        var getBot = QueueTempCrewBot(ctx, "TakeoverBot", baseBot.WorldPosition);
        var mask = ctx.SpawnItem("clownmask", cabinet!.Inventory);
        yield return GameTestWait.Until(
            () => (tempBot = getBot()) != null && tempBot.Submarine != null && tempBot.CurrentHull != null &&
                  mask.IsSpawned,
            8f,
            "TakeoverBot and clownmask spawned");
        ctx.Assert(mask.Value!.Container == cabinet.Item, "clownmask did not spawn inside temp steelcabinet.");

        const string presetId = "test_takeover_gearup";
        var preset = new Core.Loadout.Loadout(presetId, "Takeover GearUp");
        preset.Slots[LoadoutSlot.Headgear] = "clownmask";

        int charKey = LoadoutAssignments.GetCharacterKey(tempBot!.Info!);
        ctx.OnCleanup(() =>
        {
            LoadoutAssignments.SetAssigned(charKey, presetId, assign: false);
            LoadoutRegistry.Delete(presetId, save: false);
        });

        LoadoutRegistry.Upsert(preset, save: false);
        LoadoutAssignments.SetAssigned(charKey, presetId, assign: true);
        ItemIndex.Rebuild();
        LoadoutCoordinator.TriggerGearUp(tempBot);

        ctx.Assert(LoadoutCoordinator.IsBotGearingUp(tempBot), "Expected TakeoverBot to be gearing up.");

#if CLIENT
        var prevControlled = Character.Controlled;
        ctx.OnCleanup(() => Character.Controlled = prevControlled);
        Character.Controlled = tempBot;
#endif

        yield return GameTestWait.Until(
            () => !LoadoutCoordinator.IsBotGearingUp(tempBot) &&
                  !LoadoutCoordinator.Reservations.IsReservedByOther(mask.Value!.ID, 0, Timing.TotalTimeUnpaused),
            3f,
            "player takeover cleared Gear up and released reservation");
    }

    private static IEnumerable<GameTestWait?> OuterArmorAndPluginDivingGear(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        var baseBot = ctx.RequireBot();
        var dryHull = baseBot.CurrentHull;
        ctx.Assert(dryHull != null && dryHull.WaterPercentage < 5f, "Expected base bot in a dry hull.");

        Character? tempBot = null;
        var getBot = QueueTempCrewBot(ctx, "ArmorMaskBot", baseBot.WorldPosition);
        yield return GameTestWait.Until(
            () => (tempBot = getBot()) != null && tempBot.Submarine != null && tempBot.CurrentHull != null,
            8f,
            "ArmorMaskBot spawned");

        int charKey = LoadoutAssignments.GetCharacterKey(tempBot!.Info!);

        // Part A: non-diving Outer armor must not keep emergency divingmask on.
        var armor = ctx.SpawnItem("bodyarmor", tempBot.WorldPosition);
        var mask = ctx.SpawnItem("divingmask", tempBot.WorldPosition);
        yield return GameTestWait.Until(
            () => armor.IsSpawned && mask.IsSpawned,
            5f,
            "bodyarmor and divingmask spawned");

        ctx.Assert(
            tempBot.Inventory.GetItemInLimbSlot(InvSlotType.OuterClothes) == armor.Value! ||
            tempBot.Inventory.TryPutItem(armor.Value!, tempBot, [InvSlotType.OuterClothes], createNetworkEvent: true),
            "Failed to equip bodyarmor.");
        ctx.Assert(
            tempBot.Inventory.GetItemInLimbSlot(InvSlotType.Head) == mask.Value! ||
            tempBot.Inventory.TryPutItem(mask.Value!, tempBot, [InvSlotType.Head], createNetworkEvent: true),
            "Failed to equip divingmask.");

        const string armorPresetId = "test_outer_armor_mask";
        var armorPreset = new Core.Loadout.Loadout(armorPresetId, "Test Outer Armor Mask");
        armorPreset.Slots[LoadoutSlot.Outer] = "bodyarmor";

        ctx.OnCleanup(() =>
        {
            LoadoutAssignments.SetAssigned(charKey, armorPresetId, assign: false);
            LoadoutRegistry.Delete(armorPresetId, save: false);
        });

        LoadoutRegistry.Upsert(armorPreset, save: false);
        LoadoutAssignments.SetAssigned(charKey, armorPresetId, assign: true);

        ctx.Assert(
            !LoadoutCoordinator.IsWearingLoadoutDivingGear(tempBot),
            "Non-diving Outer armor (bodyarmor) must not make IsWearingLoadoutDivingGear return true.");

        yield return GameTestWait.Until(
            () => tempBot.Inventory.GetItemInLimbSlot(InvSlotType.Head) != mask.Value,
            8f,
            "vanilla AI removed divingmask indoors while wearing non-diving bodyarmor");

        // Part B: plugin AIObjective subclasses respect loadout diving suit.
        LoadoutAssignments.SetAssigned(charKey, armorPresetId, assign: false);

        var suit = ctx.SpawnItem("divingsuit", tempBot.WorldPosition);
        yield return GameTestWait.Until(
            () => suit.IsSpawned,
            5f,
            "divingsuit spawned");

        ctx.Assert(
            tempBot.Inventory.GetItemInLimbSlot(InvSlotType.OuterClothes) == suit.Value! ||
            tempBot.Inventory.TryPutItem(suit.Value!, tempBot, [InvSlotType.OuterClothes], createNetworkEvent: true),
            "Failed to equip divingsuit.");

        const string suitPresetId = "test_plugin_sub_divingsuit";
        var suitPreset = new Core.Loadout.Loadout(suitPresetId, "Test Plugin Sub DivingSuit");
        suitPreset.Slots[LoadoutSlot.Outer] = "divingsuit";

        ctx.OnCleanup(() =>
        {
            LoadoutAssignments.SetAssigned(charKey, suitPresetId, assign: false);
            LoadoutRegistry.Delete(suitPresetId, save: false);
        });

        LoadoutRegistry.Upsert(suitPreset, save: false);
        LoadoutAssignments.SetAssigned(charKey, suitPresetId, assign: true);

        var lootObj = new LootObjective(tempBot, issuer: null, Submarine.MainSub, ((HumanAIController)tempBot.AIController).ObjectiveManager);
        ctx.Assert(
            lootObj.KeepDivingGearOn,
            "Plugin AIObjective subclass LootObjective must keep loadout diving suit on.");
    }

    private static IEnumerable<GameTestWait?> DeleteGuardAndEditorSync(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        string path = LoadoutRegistry.StorageFilePath;
        bool hadFile = File.Exists(path);
        string? fileBackup = hadFile ? File.ReadAllText(path) : null;
        var presetsBackup = LoadoutRegistry.GetAll().Select(l => l.Clone()).ToList();

        ctx.OnCleanup(() =>
        {
            if (hadFile && fileBackup != null)
            {
                File.WriteAllText(path, fileBackup);
            }
            else if (!hadFile && File.Exists(path))
            {
                File.Delete(path);
            }
            LoadoutRegistry.ReplaceAll(presetsBackup, save: false);
        });

        // Part A: cannot delete last remaining loadout via LoadoutNetworking.RequestDelete.
        LoadoutRegistry.ReplaceAll([new Core.Loadout.Loadout("only_one", "Only One")], save: false);
        LoadoutNetworking.RequestDelete("only_one");

        ctx.Assert(
            LoadoutRegistry.GetAll().Count == 1 && LoadoutRegistry.GetById("only_one") != null,
            "LoadoutNetworking.RequestDelete must not allow deleting the last remaining loadout.");

        // Part B: identical loadouts XML on sync does not fire LoadoutRegistry.Changed.
        LoadoutRegistry.ReplaceAll(presetsBackup, save: false);
        int changedCount = 0;
        LoadoutRegistry.Changed += OnChanged;
        ctx.OnCleanup(() => LoadoutRegistry.Changed -= OnChanged);

        void OnChanged() => changedCount++;

        bool applied = LoadoutNetworking.ApplyLoadoutsXmlIfChanged(LoadoutRegistry.SerializeAllToXmlString(), save: false);
        ctx.Assert(!applied, "ApplyLoadoutsXmlIfChanged must return false when XML is identical.");
        ctx.Assert(changedCount == 0, string.Create(CultureInfo.InvariantCulture, $"ApplyLoadoutsXmlIfChanged fired LoadoutRegistry.Changed {changedCount} times on identical XML."));

        // Part C: RequestCancelGearUp cancels an active Gear Up order, and client Gear Up sync round-trips cleanly.
        var baseBot = ctx.RequireBot();
        var otherHull = Hull.HullList.Find(h =>
            h != baseBot.CurrentHull &&
            h.Submarine == Submarine.MainSub &&
            Vector2.Distance(h.WorldPosition, baseBot.WorldPosition) > 300f) ?? baseBot.CurrentHull;
        Vector2 maskPos = otherHull != null ? otherHull.WorldPosition : baseBot.WorldPosition + new Vector2(400f, 0f);

        Character? tempBot = null;
        var getBot = QueueTempCrewBot(ctx, "GearUpCancelBot", baseBot.WorldPosition);
        var mask = ctx.SpawnItem("clownmask", maskPos);
        yield return GameTestWait.Until(
            () => (tempBot = getBot()) != null && tempBot.Submarine != null && tempBot.CurrentHull != null && mask.IsSpawned,
            8f,
            "GearUpCancelBot and clownmask spawned");

        const string presetId = "test_gearup_cancel_sync";
        var preset = new Core.Loadout.Loadout(presetId, "Test GearUp Cancel");
        preset.Slots[LoadoutSlot.Headgear] = "clownmask";

        int charKey = LoadoutAssignments.GetCharacterKey(tempBot!.Info!);
        ctx.OnCleanup(() =>
        {
            LoadoutAssignments.SetAssigned(charKey, presetId, assign: false);
            LoadoutRegistry.Delete(presetId, save: false);
            LoadoutNetworking.ResetClientSession();
        });

        LoadoutRegistry.Upsert(preset, save: false);
        LoadoutAssignments.SetAssigned(charKey, presetId, assign: true);
        ItemIndex.Rebuild();
        LoadoutCoordinator.TriggerGearUp(tempBot);
        ctx.Assert(LoadoutCoordinator.IsBotGearingUp(tempBot), "Expected GearUpCancelBot to be gearing up.");

        LoadoutNetworking.RequestCancelGearUp(tempBot);
        ctx.Assert(!LoadoutCoordinator.IsBotGearingUp(tempBot), "RequestCancelGearUp must cancel an active Gear Up order.");

        LoadoutNetworking.ApplyClientSyncedGearUpBots([tempBot.ID]);
        ctx.Assert(LoadoutNetworking.IsClientBotGearingUp(tempBot.ID), "ApplyClientSyncedGearUpBots should mark the bot as gearing up.");
        LoadoutNetworking.ResetClientSession();
        ctx.Assert(!LoadoutNetworking.IsClientBotGearingUp(tempBot.ID), "ResetClientSession should clear client-synced Gear Up bots.");
    }

    private static IEnumerable<GameTestWait?> ConflictsAndMultiOrderProtection(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        var baseBot = ctx.RequireBot();

        // Part A: non-weapon 2H conflicts & guitar not falsely flagged as two-handed weapon / Backpack conflict.
        ctx.Assert(
            !LoadoutHelpers.IsTwoHandedWeapon("guitar"),
            "Musical instrument guitar should not be classified as a two-handed weapon.");

        Character? tempBot = null;
        var getBot = QueueTempCrewBot(ctx, "MultiOrderBot", baseBot.WorldPosition);
        yield return GameTestWait.Until(
            () => (tempBot = getBot()) != null && tempBot.Submarine != null && tempBot.CurrentHull != null,
            8f,
            "MultiOrderBot spawned");

        int charKey = LoadoutAssignments.GetCharacterKey(tempBot!.Info!);

        const string guitarPresetId = "test_guitar_backpack";
        var guitarPreset = new Core.Loadout.Loadout(guitarPresetId, "Test Guitar Backpack");
        guitarPreset.Slots[LoadoutSlot.Backpack] = "toolbelt";
        guitarPreset.AddOrUpdateItem("guitar", 1);

        const string extPresetId = "test_extinguisher_x2";
        var extPreset = new Core.Loadout.Loadout(extPresetId, "Test Extinguisher x2");
        extPreset.AddOrUpdateItem("extinguisher", 2);

        const string toolbeltPresetId = "test_toolbelt_dup";
        var toolbeltPreset = new Core.Loadout.Loadout(toolbeltPresetId, "Test Toolbelt Dup");
        toolbeltPreset.Slots[LoadoutSlot.Backpack] = "toolbelt";
        toolbeltPreset.AddOrUpdateItem("toolbelt", 1);

        const string knifePresetId = "test_multiorder_knife";
        var knifePreset = new Core.Loadout.Loadout(knifePresetId, "Test MultiOrder Knife");
        knifePreset.AddOrUpdateItem("divingknife", 1);

        ctx.OnCleanup(() =>
        {
            LoadoutAssignments.SetAssigned(charKey, guitarPresetId, assign: false);
            LoadoutAssignments.SetAssigned(charKey, extPresetId, assign: false);
            LoadoutAssignments.SetAssigned(charKey, toolbeltPresetId, assign: false);
            LoadoutAssignments.SetAssigned(charKey, knifePresetId, assign: false);
            LoadoutRegistry.Delete(guitarPresetId, save: false);
            LoadoutRegistry.Delete(extPresetId, save: false);
            LoadoutRegistry.Delete(toolbeltPresetId, save: false);
            LoadoutRegistry.Delete(knifePresetId, save: false);
        });

        LoadoutRegistry.Upsert(guitarPreset, save: false);
        LoadoutAssignments.SetAssigned(charKey, guitarPresetId, assign: true);
        var resolvedGuitar = LoadoutAssignments.ResolveFor(tempBot);
        ctx.Assert(
            resolvedGuitar.Items.Any(i => string.Equals(i.PrefabId, "guitar", StringComparison.OrdinalIgnoreCase) && i.Count == 1),
            "Guitar in General Items should NOT be excluded when Backpack is assigned.");
        LoadoutAssignments.SetAssigned(charKey, guitarPresetId, assign: false);

        LoadoutRegistry.Upsert(extPreset, save: false);
        LoadoutAssignments.SetAssigned(charKey, extPresetId, assign: true);
        var resolvedExt = LoadoutAssignments.ResolveFor(tempBot);
        var extEntry = resolvedExt.Items.FirstOrDefault(i => string.Equals(i.PrefabId, "extinguisher", StringComparison.OrdinalIgnoreCase));
        ctx.Assert(
            extEntry != null && extEntry.Count == 1,
            string.Create(CultureInfo.InvariantCulture, $"Two extinguishers with no Backpack should be capped to count 1 (got {extEntry?.Count ?? 0})."));
        LoadoutAssignments.SetAssigned(charKey, extPresetId, assign: false);

        LoadoutRegistry.Upsert(toolbeltPreset, save: false);
        LoadoutAssignments.SetAssigned(charKey, toolbeltPresetId, assign: true);
        var resolvedTb = LoadoutAssignments.ResolveFor(tempBot);
        ctx.Assert(
            !resolvedTb.Items.Any(i => string.Equals(i.PrefabId, "toolbelt", StringComparison.OrdinalIgnoreCase)),
            "Duplicate non-pocketable toolbelt in General Items should be excluded when Backpack is toolbelt.");
        LoadoutAssignments.SetAssigned(charKey, toolbeltPresetId, assign: false);

        // Part B: multi-order drop protection across CurrentOrders.
        var orderWait = OrderPrefab.Prefabs["wait".ToIdentifier()];
        var orderFixLeaks = OrderPrefab.Prefabs["fixleaks".ToIdentifier()];
        tempBot.SetOrder(new Order(orderWait, Identifier.Empty, target: null, orderGiver: null), isNewOrder: true, speak: false);
        tempBot.SetOrder(new Order(orderFixLeaks, Identifier.Empty, target: null, orderGiver: null), isNewOrder: false, speak: false);

        var hai = (HumanAIController)tempBot.AIController;
        hai.ObjectiveManager.SortObjectives();

        // Clear any existing pocket items so we can fill deterministically.
        for (int i = 0; i < tempBot.Inventory.Capacity; i++)
        {
            if (tempBot.Inventory.SlotTypes[i] == InvSlotType.Any)
            {
                var existing = tempBot.Inventory.GetItemAt(i);
                existing?.Drop(tempBot);
            }
        }

        var weldingTool = ctx.SpawnItem("weldingtool", tempBot.WorldPosition);
        var knife = ctx.SpawnItem("divingknife", tempBot.WorldPosition);
        var wrenches = new List<SpawnHandle<Item>>();
        for (int i = 0; i < tempBot.Inventory.Capacity; i++)
        {
            if (tempBot.Inventory.SlotTypes[i] == InvSlotType.Any)
            {
                wrenches.Add(ctx.SpawnItem("wrench", tempBot.WorldPosition));
            }
        }

        yield return GameTestWait.Until(
            () => weldingTool.IsSpawned && knife.IsSpawned && wrenches.TrueForAll(w => w.IsSpawned),
            8f,
            "weldingtool, divingknife, and filler wrenches spawned");

        // Place weldingtool in an Any pocket (not in hand) and fill remaining Any pockets with wrenches.
        bool placedWelder = false;
        int wrenchIdx = 0;
        for (int i = 0; i < tempBot.Inventory.Capacity; i++)
        {
            if (tempBot.Inventory.SlotTypes[i] != InvSlotType.Any) { continue; }
            if (!placedWelder)
            {
                tempBot.Inventory.TryPutItem(weldingTool.Value!, i, allowSwapping: false, allowCombine: false, user: tempBot, createNetworkEvent: true);
                placedWelder = tempBot.Inventory.GetItemAt(i) == weldingTool.Value;
            }
            else if (wrenchIdx < wrenches.Count)
            {
                tempBot.Inventory.TryPutItem(wrenches[wrenchIdx++].Value!, i, allowSwapping: false, allowCombine: false, user: tempBot, createNetworkEvent: true);
            }
        }
        ctx.Assert(placedWelder, "Expected weldingtool to be placed in an Any pocket slot.");
        ctx.Assert(
            tempBot.Inventory.AllItems.Contains(weldingTool.Value!) &&
            tempBot.Inventory.GetItemInLimbSlot(InvSlotType.LeftHand) != weldingTool.Value &&
            tempBot.Inventory.GetItemInLimbSlot(InvSlotType.RightHand) != weldingTool.Value,
            "Expected weldingtool to be in pocket (not in hand).");

        ctx.Assert(
            LoadoutHelpers.IsItemProtectedByActiveOrder(tempBot, weldingTool.Value!),
            "weldingtool must be protected when fixleaks is a secondary order in CurrentOrders.");

        LoadoutRegistry.Upsert(knifePreset, save: false);
        LoadoutAssignments.SetAssigned(charKey, knifePresetId, assign: true);
        ItemIndex.Rebuild();
        LoadoutCoordinator.TriggerGearUp(tempBot);

        yield return GameTestWait.Until(
            () => tempBot.Inventory.AllItems.Contains(knife.Value!) &&
                  tempBot.Inventory.AllItems.Contains(weldingTool.Value!),
            10f,
            "bot picked up divingknife by dropping a wrench while keeping weldingtool");
    }

    private static IEnumerable<GameTestWait?> NestedContainerInvalidatesDesired(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        var baseBot = ctx.RequireBot();

        const string presetId = "test_nested_cache";
        var botGetter = QueueTempCrewBot(ctx, "NestedCacheBot", baseBot.WorldPosition);
        yield return GameTestWait.Until(() => botGetter() != null, 5f, "NestedCacheBot spawned");
        var tempBot = botGetter()!;
        int charKey = LoadoutAssignments.GetCharacterKey(tempBot.Info!);

        ctx.OnCleanup(() =>
        {
            LoadoutAssignments.SetAssigned(charKey, presetId, assign: false);
            LoadoutRegistry.Delete(presetId, save: false);
            ItemIndex.Rebuild();
        });

        // Drop any existing bag and clear all Any pocket items.
        var existingBag = tempBot.Inventory.GetItemInLimbSlot(InvSlotType.Bag);
        existingBag?.Drop(tempBot, createNetworkEvent: true);
        foreach (var item in tempBot.Inventory.AllItems.ToList())
        {
            int slot = tempBot.Inventory.FindIndex(item);
            if (slot >= 0 && tempBot.Inventory.SlotTypes[slot] == InvSlotType.Any)
            {
                item.Drop(tempBot, createNetworkEvent: true);
            }
        }

        var toolbelt = ctx.SpawnItem("toolbelt", tempBot.WorldPosition);
        var wrench1 = ctx.SpawnItem("wrench", tempBot.WorldPosition);
        var wrench2 = ctx.SpawnItem("wrench", tempBot.WorldPosition);
        yield return GameTestWait.Until(
            () => toolbelt.Value != null && wrench1.Value != null && wrench2.Value != null,
            5f,
            "toolbelt, wrench1, and wrench2 spawned");

        int bagSlot = tempBot.Inventory.FindLimbSlot(InvSlotType.Bag);
        ctx.Assert(bagSlot >= 0, "Expected Bag slot on bot inventory.");
        tempBot.Inventory.TryPutItem(toolbelt.Value!, bagSlot, allowSwapping: false, allowCombine: false, user: tempBot, createNetworkEvent: true);
        ctx.Assert(tempBot.Inventory.GetItemInLimbSlot(InvSlotType.Bag) == toolbelt.Value, "Expected toolbelt equipped in Bag slot.");

        var bagInv = toolbelt.Value!.OwnInventory;
        ctx.Assert(bagInv != null, "Expected toolbelt to have OwnInventory.");
        bagInv!.TryPutItem(wrench1.Value!, tempBot, createNetworkEvent: true);
        ctx.Assert(bagInv.AllItems.Contains(wrench1.Value!), "Expected wrench1 inside toolbelt.");

        var preset = new Core.Loadout.Loadout(presetId, "Test Nested Cache");
        preset.AddOrUpdateItem("wrench", 1);
        LoadoutRegistry.Upsert(preset, save: false);
        LoadoutAssignments.SetAssigned(charKey, presetId, assign: true);

        // Warm DesiredCache.
        ctx.Assert(LoadoutCoordinator.IsItemProtectedByLoadout(tempBot, wrench1.Value!), "wrench1 should initially be protected.");
        ctx.Assert(!LoadoutCoordinator.IsItemProtectedByLoadout(tempBot, wrench2.Value!), "wrench2 should not be protected while on floor.");

        // Directly remove wrench1 from nested toolbelt inventory and put wrench2 in without touching CharacterInventory.
        bagInv.RemoveItem(wrench1.Value!);
        bagInv.TryPutItem(wrench2.Value!, user: null, createNetworkEvent: true);
        ctx.Assert(!bagInv.AllItems.Contains(wrench1.Value!), "Expected wrench1 removed from toolbelt.");
        ctx.Assert(bagInv.AllItems.Contains(wrench2.Value!), "Expected wrench2 placed inside toolbelt.");

        // Immediately (without waiting for the 2s scan) assert cache was invalidated.
        ctx.Assert(
            LoadoutCoordinator.IsItemProtectedByLoadout(tempBot, wrench2.Value!),
            "Nested ItemInventory put/remove must invalidate DesiredCache immediately (wrench2 should be protected).");
        ctx.Assert(
            !LoadoutCoordinator.IsItemProtectedByLoadout(tempBot, wrench1.Value!),
            "Nested ItemInventory put/remove must invalidate DesiredCache immediately (wrench1 should no longer be protected).");
    }

    private static IEnumerable<GameTestWait?> AssignFrontInvalidatesCache(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        var baseBot = ctx.RequireBot();

        const string idA = "test_front_a";
        const string idB = "test_front_b";
        var botGetter = QueueTempCrewBot(ctx, "AssignFrontBot", baseBot.WorldPosition);
        yield return GameTestWait.Until(() => botGetter() != null, 5f, "AssignFrontBot spawned");
        var tempBot = botGetter()!;
        int charKey = LoadoutAssignments.GetCharacterKey(tempBot.Info!);

        ctx.OnCleanup(() =>
        {
            LoadoutAssignments.SetAssigned(charKey, idA, assign: false);
            LoadoutAssignments.SetAssigned(charKey, idB, assign: false);
            LoadoutRegistry.Delete(idA, save: false);
            LoadoutRegistry.Delete(idB, save: false);
        });

        var presetA = new Core.Loadout.Loadout(idA, "Test Front A");
        presetA.SetSlot(LoadoutSlot.Headgear, "baseballcap");
        var presetB = new Core.Loadout.Loadout(idB, "Test Front B");
        presetB.SetSlot(LoadoutSlot.Headgear, "clownmask");
        LoadoutRegistry.Upsert(presetA, save: false);
        LoadoutRegistry.Upsert(presetB, save: false);

        LoadoutAssignments.Assign(tempBot.Info!, idA);

        var first = LoadoutAssignments.ResolveFor(tempBot);
        ctx.Assert(
            first.Slots.TryGetValue(LoadoutSlot.Headgear, out var firstHeadgear) && firstHeadgear == "baseballcap",
            $"Expected initial Headgear 'baseballcap', got '{firstHeadgear}'.");

        LoadoutAssignments.AssignFront(tempBot.Info!, idB);

        var updated = LoadoutAssignments.ResolveFor(tempBot);
        ctx.Assert(
            updated.Slots.TryGetValue(LoadoutSlot.Headgear, out var updatedHeadgear) && updatedHeadgear == "clownmask",
            $"AssignFront must invalidate ResolvedCache so the new front loadout wins slot precedence immediately (got '{updatedHeadgear}').");
    }

    private static IEnumerable<GameTestWait?> EditorPickerPreservesExistingCount(GameTestContext ctx)
    {
#if CLIENT
        var copy = new Core.Loadout.Loadout("test_picker_count", "Test Picker Count");
        copy.AddOrUpdateItem("bandage", 6);

        ImprovedBots.Client.Loadout.LoadoutEditor.PickGeneralItemForEdit(copy, "bandage");
        var bandageEntry = copy.Items.Find(e => e.PrefabId == "bandage");
        ctx.Assert(
            bandageEntry != null && bandageEntry.Count == 6,
            string.Create(CultureInfo.InvariantCulture, $"Re-picking 'bandage' in LoadoutEditor must preserve count 6, got {bandageEntry?.Count}."));

        ImprovedBots.Client.Loadout.LoadoutEditor.PickGeneralItemForEdit(copy, "wrench");
        var wrenchEntry = copy.Items.Find(e => e.PrefabId == "wrench");
        ctx.Assert(
            wrenchEntry != null && wrenchEntry.Count == 1,
            string.Create(CultureInfo.InvariantCulture, $"Picking a new item 'wrench' in LoadoutEditor should add it with count 1, got {wrenchEntry?.Count}."));
#else
        ctx.Assert(condition: true, "Client-only UI helper test skipped on server.");
#endif
        yield break;
    }

    private static IEnumerable<GameTestWait?> TooltipOwnedWearableNotListedAsPickup(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        var baseBot = ctx.RequireBot();

        const string presetId = "test_tooltip_owned";
        var botGetter = QueueTempCrewBot(ctx, "TooltipOwnedBot", baseBot.WorldPosition);
        yield return GameTestWait.Until(() => botGetter() != null, 5f, "TooltipOwnedBot spawned");
        var tempBot = botGetter()!;
        int charKey = LoadoutAssignments.GetCharacterKey(tempBot.Info!);

        ctx.OnCleanup(() =>
        {
            LoadoutAssignments.SetAssigned(charKey, presetId, assign: false);
            LoadoutRegistry.Delete(presetId, save: false);
        });

        var mask = ctx.SpawnItem("clownmask", tempBot.WorldPosition);
        yield return GameTestWait.Until(() => mask.IsSpawned, 5f, "clownmask spawned");

        // Place clownmask in an Any pocket (NOT worn in Head slot).
        bool putInPocket = tempBot.Inventory.TryPutItem(mask.Value!, tempBot, [InvSlotType.Any], createNetworkEvent: true);
        ctx.Assert(putInPocket, "Expected clownmask placed into Any pocket.");
        ctx.Assert(tempBot.Inventory.GetItemInLimbSlot(InvSlotType.Head) != mask.Value,
            "Expected clownmask to be in pocket, not worn in Head slot.");

        var preset = new Core.Loadout.Loadout(presetId, "Tooltip Owned");
        preset.SetSlot(LoadoutSlot.Headgear, "clownmask");
        LoadoutRegistry.Upsert(preset, save: false);
        LoadoutAssignments.SetAssigned(charKey, presetId, assign: true);

        var attributed = LoadoutResolver.ResolveWithSources(
            [preset],
            LoadoutHelpers.IsNonPocketableTwoHanded,
            LoadoutHelpers.CanUseBagSlot);
        var owned = LoadoutHelpers.BuildInventorySnapshots(tempBot);
        var missing = LoadoutPlanner.GetMissingItemsWithSources(attributed, owned);
        ctx.Assert(missing.Count == 0,
            $"Carried unequipped wearable must not be listed as missing (got {missing.Count}: {string.Join(", ", missing.Select(m => m.PrefabId))}).");

#if CLIENT
        if (ExtendedCommandRegistry.TryGetCommand("improvedbots.loadouts.gearup".ToIdentifier(), out var cmd) && cmd != null)
        {
            string? desc = cmd.GetDescription(tempBot, issuer: null);
            ctx.Assert(desc == null || !desc.Contains("Will pick up", StringComparison.OrdinalIgnoreCase),
                $"Gear up tooltip must not list carried wearable under 'Will pick up': {desc}");
        }
#endif
    }

    private static IEnumerable<GameTestWait?> ReassignAfterEmptyClearsAbandon(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        var baseBot = ctx.RequireBot();
        var maskPrefab = ctx.RequireItemPrefab("clownmask");
        var cabinet = FindAccessibleContainer(baseBot, maskPrefab, "suppliescabinet", "steelcabinet", "mediumsteelcabinet");
        ctx.Assert(cabinet != null, "No accessible cabinet with space for clownmask found on submarine.");

        Character? tempBot = null;
        var getBot = QueueTempCrewBot(ctx, "AbandonReuseBot", cabinet!.Item.WorldPosition);
        yield return GameTestWait.Until(() => (tempBot = getBot()) != null, 5f, "AbandonReuseBot spawned");
        ctx.Assert(tempBot != null, "AbandonReuseBot failed to spawn.");

        var hai = tempBot!.AIController as HumanAIController;
        ctx.Assert(hai != null, "Expected HumanAIController on AbandonReuseBot.");

        const string emptyId = "test_empty_reuse";
        const string nonEmptyId = "test_nonempty_reuse";
        var emptyPreset = new Core.Loadout.Loadout(emptyId, "Empty Reuse");
        var nonEmptyPreset = new Core.Loadout.Loadout(nonEmptyId, "NonEmpty Reuse");
        nonEmptyPreset.SetSlot(LoadoutSlot.Headgear, "clownmask");

        int charKey = LoadoutAssignments.GetCharacterKey(tempBot.Info!);
        ctx.OnCleanup(() =>
        {
            LoadoutAssignments.SetAssigned(charKey, emptyId, assign: false);
            LoadoutAssignments.SetAssigned(charKey, nonEmptyId, assign: false);
            LoadoutRegistry.Delete(emptyId, save: false);
            LoadoutRegistry.Delete(nonEmptyId, save: false);
            ItemIndex.Rebuild();
        });

        LoadoutRegistry.Upsert(emptyPreset, save: false);
        LoadoutRegistry.Upsert(nonEmptyPreset, save: false);

        var mask = ctx.SpawnItem("clownmask", cabinet.Inventory);
        yield return GameTestWait.Until(() => mask.IsSpawned, 5f, "clownmask spawned in cabinet");
        ctx.Assert(mask.Value!.Container == cabinet.Item, "clownmask did not spawn inside cabinet.");

        LoadoutAssignments.SetAssigned(charKey, nonEmptyId, assign: true);
        ItemIndex.Rebuild();
        LoadoutCoordinator.EvaluateBot(tempBot, isGearUp: false);

        var obj = hai!.ObjectiveManager.Objectives.OfType<LoadoutObjective>().FirstOrDefault();
        ctx.Assert(obj != null, "Expected LoadoutObjective to be created on first EvaluateBot.");

        // Same tick: switch to empty loadout so LoadoutObjective.Abandon becomes true.
        LoadoutAssignments.SetAssigned(charKey, nonEmptyId, assign: false);
        LoadoutAssignments.SetAssigned(charKey, emptyId, assign: true);
        LoadoutCoordinator.EvaluateBot(tempBot, isGearUp: false);
        ctx.Assert(obj!.Abandon, "Expected LoadoutObjective.Abandon to be true after evaluating empty loadout.");

        // Same tick (before ObjectiveManager prunes abandoned objectives): reassign non-empty and TriggerGearUp.
        LoadoutAssignments.SetAssigned(charKey, emptyId, assign: false);
        LoadoutAssignments.SetAssigned(charKey, nonEmptyId, assign: true);
        LoadoutCoordinator.TriggerGearUp(tempBot);

        ctx.Assert(
            LoadoutCoordinator.IsBotGearingUp(tempBot),
            "Reassigning a non-empty loadout on the same tick must clear Abandon on the reused LoadoutObjective so Gear up stays active.");

        yield return GameTestWait.Until(
            () => tempBot.Inventory.GetItemInLimbSlot(InvSlotType.Head) == mask.Value,
            10f,
            "AbandonReuseBot equipped clownmask after reassigning non-empty loadout");
    }

    private static IEnumerable<GameTestWait?> MultislotExosuitEquipsAllSlots(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        var baseBot = ctx.RequireBot();

        Character? tempBot = null;
        var getBot = QueueTempCrewBot(ctx, "ExosuitBot", baseBot.WorldPosition);
        yield return GameTestWait.Until(() => (tempBot = getBot()) != null, 5f, "ExosuitBot spawned");
        ctx.Assert(tempBot != null, "ExosuitBot failed to spawn.");

        const string presetId = "test_multislot_exosuit";
        int charKey = LoadoutAssignments.GetCharacterKey(tempBot!.Info!);
        ctx.OnCleanup(() =>
        {
            LoadoutAssignments.SetAssigned(charKey, presetId, assign: false);
            LoadoutRegistry.Delete(presetId, save: false);
            ItemIndex.Rebuild();
        });

        // Drop any existing Bag and clear all Any pocket items and hands.
        tempBot.Inventory.GetItemInLimbSlot(InvSlotType.Bag)?.Drop(tempBot, createNetworkEvent: true);
        tempBot.Inventory.GetItemInLimbSlot(InvSlotType.RightHand)?.Drop(tempBot, createNetworkEvent: true);
        tempBot.Inventory.GetItemInLimbSlot(InvSlotType.LeftHand)?.Drop(tempBot, createNetworkEvent: true);
        for (int i = 0; i < tempBot.Inventory.Capacity; i++)
        {
            if (tempBot.Inventory.SlotTypes[i] == InvSlotType.Any)
            {
                tempBot.Inventory.GetItemAt(i)?.Drop(tempBot, createNetworkEvent: true);
            }
        }

        // Count Any pocket slots and spawn filler wrenches, a non-loadout screwdriver, and clownexosuit.
        var wrenches = new List<SpawnHandle<Item>>();
        for (int i = 0; i < tempBot.Inventory.Capacity; i++)
        {
            if (tempBot.Inventory.SlotTypes[i] == InvSlotType.Any)
            {
                wrenches.Add(ctx.SpawnItem("wrench", tempBot.WorldPosition));
            }
        }
        var screwdriver = ctx.SpawnItem("screwdriver", tempBot.WorldPosition);
        var exosuit = ctx.SpawnItem("clownexosuit", tempBot.WorldPosition);

        yield return GameTestWait.Until(
            () => screwdriver.IsSpawned && exosuit.IsSpawned && wrenches.TrueForAll(w => w.IsSpawned),
            8f,
            "wrenches, screwdriver, and clownexosuit spawned");

        int wrenchCount = 0;
        for (int i = 0; i < tempBot.Inventory.Capacity; i++)
        {
            if (tempBot.Inventory.SlotTypes[i] != InvSlotType.Any) { continue; }
            if (wrenchCount < wrenches.Count)
            {
                if (tempBot.Inventory.TryPutItem(wrenches[wrenchCount].Value!, i, allowSwapping: false, allowCombine: false, user: tempBot, createNetworkEvent: true))
                {
                    wrenchCount++;
                }
            }
        }
        ctx.Assert(wrenchCount > 0, "Expected at least one wrench placed in Any pocket slots.");

        int rightHandSlot = tempBot.Inventory.FindLimbSlot(InvSlotType.RightHand);
        ctx.Assert(rightHandSlot >= 0, "Expected RightHand slot on ExosuitBot.");
        tempBot.Inventory.TryPutItem(screwdriver.Value!, rightHandSlot, allowSwapping: false, allowCombine: false, user: tempBot, createNetworkEvent: true);
        ctx.Assert(
            tempBot.Inventory.GetItemInLimbSlot(InvSlotType.RightHand) == screwdriver.Value,
            "Expected screwdriver equipped in RightHand.");

        var preset = new Core.Loadout.Loadout(presetId, "Multislot Exosuit");
        preset.SetSlot(LoadoutSlot.Outer, "clownexosuit");
        preset.AddOrUpdateItem("wrench", wrenchCount);
        LoadoutRegistry.Upsert(preset, save: false);
        LoadoutAssignments.SetAssigned(charKey, presetId, assign: true);

        ItemIndex.Rebuild();
        LoadoutCoordinator.TriggerGearUp(tempBot);

        yield return GameTestWait.Until(
            () => tempBot.Inventory.GetItemInLimbSlot(InvSlotType.OuterClothes) == exosuit.Value,
            10f,
            "bot equipped clownexosuit into OuterClothes");

        ctx.Assert(
            tempBot.Inventory.GetItemInLimbSlot(InvSlotType.RightHand) == exosuit.Value,
            "Multi-slot clownexosuit must occupy RightHand immediately when equipped into OuterClothes (must not partially equip).");

        ctx.Assert(
            !LoadoutCoordinator.IsBotGearingUp(tempBot),
            "Expected Gear up to finish after equipping clownexosuit into all required slots.");
    }

    private static IEnumerable<GameTestWait?> GearUpDedicatedBadgeIcon(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        var baseBot = ctx.RequireBot();
        var startHull = baseBot.CurrentHull;
        ctx.Assert(startHull != null, "Base bot is not in a hull.");

        bool IsDrySafeOtherHull(Hull h) =>
            h != startHull &&
            h.Submarine == Submarine.MainSub &&
            !h.IsWetRoom &&
            !HullSafetyHelpers.IsHullHazardous(h, baseBot) &&
            !HullSafetyHelpers.HullHasEnemy(h, baseBot) &&
            h.WaterPercentage < 10f &&
            h.FireCount == 0;

        var otherHull = Hull.HullList.Find(h =>
            IsDrySafeOtherHull(h) &&
            Vector2.Distance(h.WorldPosition, baseBot.WorldPosition) > 300f)
            ?? Hull.HullList.Find(IsDrySafeOtherHull);
        ctx.Assert(otherHull != null, "Expected another dry non-hazardous hull on Submarine.MainSub.");

        var tempCab = ctx.SpawnItem("steelcabinet", otherHull!.WorldPosition);
        yield return GameTestWait.Until(() => tempCab.IsSpawned, 5f, "temp steelcabinet spawned");
        var cabinet = tempCab.Value!.GetComponent<ItemContainer>();
        ctx.Assert(cabinet != null, "Spawned steelcabinet missing ItemContainer.");

        Character? tempBot = null;
        var getBot = QueueTempCrewBot(ctx, "GearUpBadgeBot", startHull!.WorldPosition);
        yield return GameTestWait.Until(() => (tempBot = getBot()) != null, 5f, "GearUpBadgeBot spawned");
        ctx.Assert(tempBot != null, "GearUpBadgeBot failed to spawn.");

        var mask = ctx.SpawnItem("clownmask", cabinet!.Inventory);
        yield return GameTestWait.Until(() => mask.IsSpawned, 5f, "clownmask spawned in temp steelcabinet");
        ctx.Assert(mask.Value!.Container == cabinet.Item, "clownmask did not spawn inside temp steelcabinet.");

        const string presetId = "test_gearup_badge";
        int charKey = LoadoutAssignments.GetCharacterKey(tempBot!.Info!);
        ctx.OnCleanup(() =>
        {
            LoadoutAssignments.SetAssigned(charKey, presetId, assign: false);
            LoadoutRegistry.Delete(presetId, save: false);
        });

        var preset = new Core.Loadout.Loadout(presetId, "GearUp Badge Test");
        preset.SetSlot(LoadoutSlot.Headgear, "clownmask");
        LoadoutRegistry.Upsert(preset, save: false);
        LoadoutAssignments.SetAssigned(charKey, presetId, assign: true);

        ItemIndex.Rebuild();
        LoadoutCoordinator.TriggerGearUp(tempBot);

        ctx.Assert(
            LoadoutCoordinator.IsBotGearingUp(tempBot),
            "Expected GearUpBadgeBot to be actively gearing up.");

#if CLIENT
        var badge = ImprovedBots.Client.UI.CrewListMissionBadgeManager.TryResolveForBot(tempBot);
        ctx.Assert(badge.HasValue, "Expected a crew-list mission badge while bot is gearing up.");
        ctx.Assert(
            badge!.Value.Tag == "improvedbots.missionbadge.gearup",
            $"Expected gearup badge tag, got '{badge.Value.Tag}'.");
        ctx.Assert(
            badge.Value.Icon == ExtendedCommandDefaults.GearUpIcon,
            "Gear up mission badge must use the dedicated GearUpIcon rather than the shared MissionIcon.");
        ctx.Assert(
            badge.Value.Icon != ExtendedCommandDefaults.MissionIcon,
            "Gear up mission badge must not use the shared MissionIcon.");
#endif
    }

    private static Func<Character?> QueueTempCrewBot(
        GameTestContext ctx,
        string name,
        Vector2 worldPos) =>
        ctx.SpawnCrewBot(name, worldPos);

    private static int CountFreeSlots(Inventory inv)
    {
        int free = 0;
        for (int i = 0; i < inv.Capacity; i++)
        {
            if (!inv.GetItemsAt(i).Any()) { free++; }
        }
        return free;
    }

    private static ItemContainer? FindAccessibleContainer(Character bot, ItemPrefab? itemToFit = null, params string[] preferredIds) =>
        FindAccessibleContainer(bot, itemToFit, minEmptySlots: 1, preferredIds);

    private static ItemContainer? FindAccessibleContainer(Character bot, ItemPrefab? itemToFit, int minEmptySlots, params string[] preferredIds)
    {
        foreach (string id in preferredIds)
        {
            var match = Item.ItemList
                .Select(i => i.GetComponent<ItemContainer>())
                .FirstOrDefault(c => c != null &&
                                     !c.Item.Removed &&
                                     c.Item.Submarine == Submarine.MainSub &&
                                     c.Item.Prefab.Identifier == id.ToIdentifier() &&
                                     c.Item.HasAccess(bot) &&
                                     c.Item.CurrentHull != null &&
                                     !HullSafetyHelpers.IsHullHazardous(c.Item.CurrentHull, bot) &&
                                     CountFreeSlots(c.Inventory) >= minEmptySlots &&
                                     (itemToFit == null || c.Inventory.CanProbablyBePut(itemToFit)));
            if (match != null) { return match; }
        }
        return null;
    }

    private static IEnumerable<GameTestWait?> TwoHandedTakeItemStowsWithoutLoadout(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        var baseBot = ctx.RequireBot();

        var getBot = QueueTempCrewBot(ctx, "TwoHandNoLoadoutBot", baseBot.WorldPosition);
        yield return GameTestWait.Until(() => getBot() != null, 10f, "spawn temp crew bot");
        var tempBot = getBot()!;
        yield return GameTestWait.Frames(2);

        // Ensure no loadout is assigned and Bag slot is empty.
        LoadoutAssignments.RemoveCharacter(LoadoutAssignments.GetCharacterKey(tempBot.Info!));
        if (tempBot.Inventory.GetItemInLimbSlot(InvSlotType.Bag) is { } existingBag)
        {
            existingBag.Drop(tempBot);
        }

        var rifle = ctx.SpawnItem("assaultrifle", tempBot.WorldPosition);
        var wrench = ctx.SpawnItem("wrench", tempBot.WorldPosition);
        yield return GameTestWait.Until(() => rifle.IsSpawned && wrench.IsSpawned, 10f, "spawn rifle and wrench");

        bool equippedRifle = tempBot.Inventory.TryPutItem(rifle.Value!, tempBot, [InvSlotType.LeftHand, InvSlotType.RightHand], createNetworkEvent: true);
        ctx.Assert(equippedRifle, "Failed to equip assaultrifle in both hands.");
        ctx.Assert(tempBot.Inventory.GetItemInLimbSlot(InvSlotType.Bag) == null, "Bag slot must be empty before TakeItem.");
        ctx.Assert(!LoadoutAssignments.Has(tempBot), "Bot must not have a loadout assigned.");

        ((HumanAIController)tempBot.AIController).TakeItem(wrench.Value!, tempBot.Inventory, equip: true, dropOtherIfCannotMove: true);
        yield return GameTestWait.Frames(2);

        ctx.Assert(tempBot.Inventory.Contains(rifle.Value!), "Bot dropped equipped two-handed weapon during TakeItem without a loadout.");
        ctx.Assert(tempBot.Inventory.GetItemInLimbSlot(InvSlotType.Bag) == rifle.Value, "Expected assaultrifle to be stowed in the empty Bag slot.");
    }
}
#endif