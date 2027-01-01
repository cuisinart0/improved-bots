#if DEBUG
using ImprovedBots.AutoBuild;
using ImprovedBots.AutoDeconstruct;
using ImprovedBots.Common;
using ImprovedBots.Core.AutoBuild;
using ImprovedBots.Loadout;
using ImprovedBots.Loot;
using ImprovedBots.Scheduling;
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Globalization;

namespace ImprovedBots.Testing.Scenarios;

/// <summary>
/// Live in-game integration tests for Auto-build.
/// </summary>
internal static class AutoBuildScenarios
{
    /// <summary>Auto-build needs a fabricator, deconstructor and linked cabinets; the Humpback has them.</summary>
    private const string FabricatorSub = "Humpback";

    public static void Register()
    {
#if CLIENT
        GameTestRegistry.Register(new GameTest
        {
            Name = "autobuild.mp_editor_client_edit_sync",
            Description = "On a multiplayer client, Auto-Build editor pause, add-item, and save-preset edits round-trip through the dedicated server.",
            TimeoutSeconds = 25f,
            MultiplayerClientOnly = true,
            Run = MpEditorClientEditSync
        });
#endif

        GameTestRegistry.Register(new GameTest
        {
            Name = "autobuild.basic_build_and_store",
            Description = "Builds missing Welding Tools up to Min using best-skill bot and moves output to storage.",
            TimeoutSeconds = 90f,
            RequiredSub = FabricatorSub,
            Run = BasicBuildAndStore
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "autobuild.linked_container",
            Description = "Uses ingredients already inside a cabinet linked to the fabricator directly without hauling.",
            TimeoutSeconds = 35f,
            RequiredSub = FabricatorSub,
            Run = LinkedContainerDirectUse
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "autobuild.include_equipped",
            Description = "Counts living crew equipped items toward Min when IncludeEquipped is enabled; rebuilds on death.",
            TimeoutSeconds = 60f,
            RequiredSub = FabricatorSub,
            Run = IncludeEquippedAndRebuildOnDeath
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "autobuild.live_cancel",
            Description = "Immediately cancels active fabrication when target item becomes available in storage.",
            TimeoutSeconds = 35f,
            RequiredSub = FabricatorSub,
            Run = LiveCancelWhenSatisfied
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "autobuild.max_deconstruct",
            Description = "Deconstructs lowest-quality excess storage items when count exceeds Max using normal deconstructor.",
            TimeoutSeconds = 40f,
            RequiredSub = FabricatorSub,
            Run = MaxDeconstructLowestQuality
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "autobuild.recycle_spent_fuelrod",
            Description = "Recycles spent (0% condition) fuel rods via Max deconstruction even when Q+ is enabled; usable rods above Max are also deconstructed.",
            TimeoutSeconds = 55f,
            RequiredSub = FabricatorSub,
            Run = RecycleSpentFuelRod
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "autobuild.prefer_fabricator_recycle",
            Description = "When Min needs fuel rods and both recycle (spent rod + uranium) and from-scratch (uranium + steel + lead) ingredients are available, Auto-build prefers the recycle fabricator recipe.",
            TimeoutSeconds = 55f,
            RequiredSub = FabricatorSub,
            Run = PreferFabricatorRecycle
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "autobuild.prefer_ammobox_recycle",
            Description = "When Min needs coilgun ammo boxes and both recycle (0% empty box + steel) and from-scratch (steel + aluminium) ingredients are available, Auto-build prefers the recycle fabricator recipe.",
            TimeoutSeconds = 55f,
            RequiredSub = FabricatorSub,
            Run = PreferAmmoBoxRecycle
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "autobuild.excluded_ingredients",
            Description = "Excluded multi-choice ingredients are not protected from Auto-Deconstruct, are dropped from fabricator InputContainer instead of consumed, and report MissingMaterials when only excluded items remain.",
            TimeoutSeconds = 75f,
            RequiredSub = FabricatorSub,
            Run = ExcludedIngredients
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "autobuild.railgun_canister_full_loader",
            Description = "Crafting a railgun canister shell when railgunloadersmall is full stores it in storage (never the turret loader) and does not get stuck.",
            TimeoutSeconds = 120f,
            RequiredSub = FabricatorSub,
            Run = RailgunCanisterFullLoader
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "autobuild.prefer_smgmagazine_recycle",
            Description = "When Min needs SMG magazines and both recycle (0% empty magazine inside an unowned SMG) and from-scratch (steel) ingredients are available, Auto-build prefers the recycle fabricator recipe.",
            TimeoutSeconds = 80f,
            RequiredSub = FabricatorSub,
            Run = PreferSmgMagazineRecycle
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "autobuild.pinned_recipe_variant",
            Description = "When an entry pins a specific RecipeHash (from-scratch fuelrod), Auto-build strictly uses that variant even when recycle inputs are also available.",
            TimeoutSeconds = 55f,
            RequiredSub = FabricatorSub,
            Run = PinnedRecipeVariant
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "autobuild.best_bot_not_gunner",
            Description = "Fuel rods are fabricated by the high-electrical engineer, not a low-electrical gunner on an idle turret; waits when the engineer is busy.",
            TimeoutSeconds = 70f,
            RequiredSub = FabricatorSub,
            Run = BestBotNotGunner
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "autobuild.preferred_bot_pin",
            Description = "Per-item Bot pin forces a weaker gunner to craft fuel rods even when a stronger engineer is free; Auto still prefers the engineer when unpinned.",
            TimeoutSeconds = 70f,
            RequiredSub = FabricatorSub,
            Run = PreferredBotPin
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "autobuild.best_bot_ineligibility_grace",
            Description = "When the best engineer is temporarily off-sub, Auto-build waits the grace period instead of assigning a weaker gunner.",
            TimeoutSeconds = 35f,
            RequiredSub = FabricatorSub,
            Run = BestBotIneligibilityGrace
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "autobuild.preempt_loadout_background",
            Description = "Best engineer on background loadout still crafts fuel rods; a weaker gunner does not. Gear up blocks a follow-up craft without falling back.",
            TimeoutSeconds = 90f,
            RequiredSub = FabricatorSub,
            Run = PreemptLoadoutBackground
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "autobuild.preempt_reactor_operate",
            Description = "Best engineer manually operating a powered reactor leaves with AutoTemp on, crafts fuel rods, then resumes manual control; a weaker gunner does not craft.",
            TimeoutSeconds = 120f,
            RequiredSub = FabricatorSub,
            Run = PreemptReactorOperate
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "autobuild.quality_replace_and_cap",
            Description = "QualityReplace upgrades low-quality storage item and stops after 5 failed rolls (retry cap).",
            TimeoutSeconds = 70f,
            RequiredSub = FabricatorSub,
            Run = QualityReplaceAndRetryCap
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "autobuild.full_fabricator_clear",
            Description = "Clears unneeded junk from full fabricator containers unless a player has it selected.",
            TimeoutSeconds = 55f,
            RequiredSub = FabricatorSub,
            Run = FullFabricatorSpaceAndPlayerSelection
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "autobuild.idle_turret_and_threat_return",
            Description = "Preempts idle turret order when safe and returns immediately when a threat enters range.",
            TimeoutSeconds = 35f,
            RequiredSub = FabricatorSub,
            Run = IdleTurretPreemptionAndThreatReturn
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "autobuild.death_mid_craft_recovery",
            Description = "Killing builder bot after StartFabricating leaves fabricator running; another bot collects output.",
            TimeoutSeconds = 60f,
            RequiredSub = FabricatorSub,
            Run = DeathMidCraftRecovery
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "autobuild.loadout_cross_reservation",
            Description = "Loadout and Auto-build do not fight over reserved items.",
            TimeoutSeconds = 20f,
            RequiredSub = FabricatorSub,
            Run = LoadoutCrossReservation
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "autobuild.presets_and_config_roundtrip",
            Description = "Auto-build config XML and global presets persist and reload cleanly.",
            TimeoutSeconds = 10f,
            Run = PresetsAndConfigRoundtrip
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "autobuild.lit_cabinet_storage_detection",
            Description = "Items inside Descendant cabinets with decorative LightComponents count as storage; batteries inside flashlights do not.",
            TimeoutSeconds = 20f,
            RequiredSub = FabricatorSub,
            Run = LitCabinetStorageDetection
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "autobuild.machine_busy_and_checker_fallback",
            Description = "Busy machines report FabricatorBusy/DeconstructorBusy, and an unreachable first bot does not block other bots from fabricating.",
            TimeoutSeconds = 55f,
            RequiredSub = FabricatorSub,
            Run = MachineBusyAndCheckerFallback
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "autobuild.fabricator_full_input_and_output_clear",
            Description = "Bot dumps blocking junk from both full fabricator InputContainer and full OutputContainer on the floor, then crafts.",
            TimeoutSeconds = 55f,
            RequiredSub = FabricatorSub,
            Run = FabricatorFullInputAndOutputClear
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "autobuild.deconstruct_excess_live_tracking",
            Description = "Active DeconstructExcess job reports Deconstructing (not Stocked) and cancels when Max is cleared or entry is suspended.",
            TimeoutSeconds = 40f,
            RequiredSub = FabricatorSub,
            Run = DeconstructExcessLiveTracking
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "autobuild.linked_deconstructor_io",
            Description = "Fabricator linked to a Deconstructor treats OutputContainer (not InputContainer) as a linked ingredient source.",
            TimeoutSeconds = 40f,
            RequiredSub = FabricatorSub,
            Run = LinkedDeconstructorIO
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "autobuild.two_handed_weapon_bag_sling",
            Description = "Bot holding a Loadout-protected 2H weapon with full pockets slings it to empty Bag slot when picking up/storing a 2H craft.",
            TimeoutSeconds = 45f,
            RequiredSub = FabricatorSub,
            Run = TwoHandedWeaponBagSling
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "autobuild.full_pockets_multi_ingredient_delivery",
            Description = "Bot with full Any pockets delivers 3+ distinct single-slot ingredients across multiple trips without dropping/juggling job items.",
            TimeoutSeconds = 45f,
            RequiredSub = FabricatorSub,
            Run = FullPocketsMultiIngredientDelivery
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "autobuild.multi_fabricator_locked_input",
            Description = "With Fab #1 active and its InputContainer locked (containing an unreserved steel), Auto-build dispatches to free Fab #2 using cabinet steel and completes while Fab #1 is still active.",
            TimeoutSeconds = 50f,
            RequiredSub = FabricatorSub,
            Run = MultiFabricatorLockedInput
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "autobuild.mid_fabrication_interruption_handoff",
            Description = "Interrupting the builder bot mid-fabrication with a standing player order detaches the busy bot so a free collector bot stores the output and releases the fabricator reservation.",
            TimeoutSeconds = 70f,
            RequiredSub = FabricatorSub,
            Run = MidFabricationInterruptionHandoff
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "autobuild.multi_recipe_entry_isolation",
            Description = "An unpinned entry and a suspended pinned sibling entry for the same prefab keep distinct RecipeHash status snapshots and the suspended sibling does not cancel the unpinned build job.",
            TimeoutSeconds = 55f,
            RequiredSub = FabricatorSub,
            Run = MultiRecipeEntryIsolation
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "autobuild.wait_for_fabricator_power_loss_yield",
            Description = "Bot waiting >100px from fabricator (within CanInteractWith) tracks power loss and yields after ~10s, then restores power and finishes collecting output.",
            TimeoutSeconds = 60f,
            RequiredSub = FabricatorSub,
            Run = WaitForFabricatorPowerLossYield
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "autobuild.quality_replace_multi_output_failure",
            Description = "Multi-output QualityReplace failure clears all produced items from Fabricator.OutputContainer instead of abandoning items #2..N.",
            TimeoutSeconds = 55f,
            RequiredSub = FabricatorSub,
            Run = QualityReplaceMultiOutputFailure
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "autobuild.disallowed_device_containers",
            Description = "Propulsion (underwaterscooter), Projectile (railgunshell), and depthchargeammosource (depthchargeloader) are excluded as storage/ingredient containers.",
            TimeoutSeconds = 25f,
            RequiredSub = FabricatorSub,
            Run = DisallowedDeviceContainers
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "autobuild.store_output_skips_hazardous_container",
            Description = "When the first preferred container for a crafted item is in a flooded hull, Auto-build ignores it and stores the output in a safe dry container instead of dropping it on the floor.",
            TimeoutSeconds = 70f,
            RequiredSub = FabricatorSub,
            Run = StoreOutputSkipsHazardousContainer
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "autobuild.ingredient_across_hull_boundary",
            Description = "Bot standing in an adjacent hull across an open doorway can grab an ingredient directly when CanInteractWith is true without looping AIObjectiveGoTo.",
            TimeoutSeconds = 35f,
            RequiredSub = FabricatorSub,
            Run = IngredientAcrossHullBoundary
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "autobuild.recycle_ammo_box_with_autodeconstruct_enabled",
            Description = "With Auto-Deconstruct empty ammo boxes enabled, a 0% coilgunammobox needed for an active Auto-Build recycle entry is not marked in Item.DeconstructItems and gets recycled.",
            TimeoutSeconds = 55f,
            RequiredSub = FabricatorSub,
            Run = RecycleAmmoBoxWithAutoDeconstructEnabled
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "autobuild.mp_active_bot_sync_and_fired_exclusion",
            Description = "Auto-Build excludes fired bots after RemoveCharacterInfo and tracks/resets client-synced active builder bot IDs and CSV round-tripping.",
            TimeoutSeconds = 25f,
            Run = MpActiveBotSyncAndFiredExclusion
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "autobuild.no_collector_or_autotemp_during_enemies",
            Description = "While enemies are aboard, ValidateActiveJobs does not assign a collector bot and AssignObjective does not flip reactor AutoTemp when AutoBuildObjective does not win SortObjectives.",
            TimeoutSeconds = 35f,
            RequiredSub = FabricatorSub,
            Run = NoCollectorOrAutoTempDuringEnemies
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "autobuild.looting_best_builder_waits_grace",
            Description = "When the unpinned absolute-best builder is actively looting, Auto-Build keeps them in rankingBots and waits instead of immediately falling back to a weaker bot.",
            TimeoutSeconds = 40f,
            RequiredSub = FabricatorSub,
            Run = LootingBestBuilderWaitsGrace
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "autobuild.capability_signature_saved_quality_stat",
            Description = "Changing a bot's saved IncreaseFabricationQuality stat for the target item identifier or tag changes AutoBuildHelpers.ComputeBotCapabilitySignature.",
            TimeoutSeconds = 25f,
            RequiredSub = FabricatorSub,
            Run = CapabilitySignatureSavedQualityStat
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "autobuild.medical_fabricator_routing",
            Description = "Medical-only recipes report NoFabricator when medicalfabricator is unavailable, and route concurrently to medicalfabricator alongside regular fabricator crafts when available.",
            TimeoutSeconds = 40f,
            RequiredSub = FabricatorSub,
            Run = MedicalFabricatorRouting
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "autobuild.suspend_mid_build_pre_and_post_fab",
            Description = "Suspending an entry before fabrication starts cancels the pre-fab job and reports Suspended; suspending after fabrication starts lets the in-flight craft finish and store its output.",
            TimeoutSeconds = 55f,
            RequiredSub = FabricatorSub,
            Run = SuspendMidBuildPreAndPostFab
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "autobuild.use_condition_partial_ingredient",
            Description = "Crafting a recipe with a UseCondition ingredient leaves the partially consumed ingredient intact and reuses it on a subsequent craft when enough condition remains.",
            TimeoutSeconds = 60f,
            RequiredSub = FabricatorSub,
            Run = UseConditionPartialIngredient
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "autobuild.player_takeover_mid_job",
            Description = "Taking player control of a bot mid-job cancels its pre-fabrication Auto-Build job cleanly.",
            TimeoutSeconds = 35f,
            RequiredSub = FabricatorSub,
            Run = PlayerTakeoverMidJob
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "autobuild.status_snapshot_roundtrip_and_equality",
            Description = "AutoBuildNetworking status snapshot XML round-trip and AreStatusesEqual detect changes across RecipeHash, QualityDistribution, StatusArg, BestBuilderName, and StorageCount.",
            TimeoutSeconds = 15f,
            Run = StatusSnapshotRoundtripAndEquality
        });
    }

    private static void PreserveConfig(GameTestContext ctx)
    {
        var original = AutoBuildRegistry.GetConfig();
        ctx.OnCleanup(() =>
        {
            AutoBuildRegistry.SetConfig(original);
            AutoBuildCoordinator.RetryTracker.ClearAll();
            AutoBuildCoordinator.BestBotGraceTracker.Clear();
            AutoBuildSettings.SetBestBotIneligibilityGraceSecondsForTesting(seconds: null);
            AutoBuildCoordinator.OnScan();
        });
    }

    private static void TrackCreatedItemsForCleanup(GameTestContext ctx, string prefabId)
    {
        var id = prefabId.ToIdentifier();
        var preexistingIds = new HashSet<ushort>();
        foreach (var item in Item.ItemList)
        {
            if (item != null && !item.Removed && item.Prefab.Identifier == id)
            {
                preexistingIds.Add(item.ID);
            }
        }

        ctx.OnCleanup(() =>
        {
            foreach (var item in Item.ItemList)
            {
                if (item != null && !item.Removed &&
                    item.Prefab.Identifier == id &&
                    !preexistingIds.Contains(item.ID))
                {
                    Entity.Spawner?.AddItemToRemoveQueue(item);
                }
            }
        });
    }

    /// <summary>
    /// Regression for Home &amp; Harbor Descendant lockers (e.g. DAV Knuckleduster): decorative
    /// <see cref="LightComponent"/> must not hide cabinet contents from stock counts, while
    /// batteries inside handheld flashlights must stay excluded.
    /// Skips when the DLC prefab is not installed.
    /// </summary>
    private static IEnumerable<GameTestWait?> LitCabinetStorageDetection(GameTestContext ctx)
    {
        ctx.RequireRunningRound();

        const string litCabinetId = "descendantbasicstorage";
        if (!ItemPrefab.Prefabs.TryGet(litCabinetId.ToIdentifier(), out _))
        {
            ctx.Info($"Skipping: '{litCabinetId}' prefab not installed (Home & Harbor Expansion required).");
            yield break;
        }

        Character? bot = null;
        var getBot = QueueTempCrewBot(ctx, "LitCabCounter", Submarine.MainSub!.WorldPosition, "mechanical", 50f);
        yield return GameTestWait.Until(() => (bot = getBot()) != null && bot.Submarine != null && bot.CurrentHull != null, 8f, "bot spawned aboard");

        var cabinetSpawn = ctx.SpawnItem(litCabinetId, bot!.WorldPosition);
        yield return GameTestWait.Until(() => cabinetSpawn.IsSpawned, 5f, "lit Descendant cabinet spawned");
        Item cabinet = cabinetSpawn.Value!;
        ctx.Assert(cabinet.GetComponent<LightComponent>() != null, "descendantbasicstorage should have a decorative LightComponent.");
        ctx.Assert(cabinet.GetComponent<Holdable>() == null, "descendantbasicstorage should be a fixture (no Holdable).");
        var cabinetInv = cabinet.GetComponent<ItemContainer>()?.Inventory;
        ctx.Assert(cabinetInv != null, "descendantbasicstorage missing ItemContainer.");

        var wrenchInCabinet = ctx.SpawnItem("wrench", cabinetInv!);
        yield return GameTestWait.Until(() => wrenchInCabinet.IsSpawned, 5f, "wrench spawned in lit cabinet");
        ctx.Assert(wrenchInCabinet.Value!.Container == cabinet, "Wrench did not end up inside the lit cabinet.");

        var flashlight = ctx.SpawnItem("flashlight", bot.WorldPosition);
        yield return GameTestWait.Until(() => flashlight.IsSpawned, 5f, "flashlight spawned");
        var flashInv = flashlight.Value!.GetComponent<ItemContainer>()?.Inventory;
        ctx.Assert(flashInv != null, "flashlight missing battery ItemContainer.");
        var batteryInFlashlight = ctx.SpawnItem("batterycell", flashInv!);
        yield return GameTestWait.Until(() => batteryInFlashlight.IsSpawned, 5f, "battery spawned in flashlight");
        ctx.Assert(batteryInFlashlight.Value!.Container == flashlight.Value, "Battery did not end up inside the flashlight.");

        ItemIndex.Rebuild();
        var allowedSubs = SubmarineHelpers.GetAllowedSubmarines();

        ctx.Assert(AutoBuildHelpers.IsAllowedStorageItem(wrenchInCabinet.Value!, allowedSubs),
            "Wrench inside a lit Descendant cabinet should count as Auto-build storage.");
        ctx.Assert(CountStorage("wrench".ToIdentifier()) >= 1,
            "CountStorage should include the wrench in the lit Descendant cabinet.");
        ctx.Assert(!AutoBuildHelpers.IsAllowedStorageItem(batteryInFlashlight.Value!, allowedSubs),
            "Battery inside a handheld flashlight must not count as Auto-build storage.");
    }

    private static IEnumerable<GameTestWait?> BasicBuildAndStore(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        PreserveConfig(ctx);
        TrackCreatedItemsForCleanup(ctx, "weldingtool");

        var fab = FindFabricator(ctx, "weldingtool");
        Character? bot = null;
        var getBot = QueueTempCrewBot(ctx, "AutoBuilder", fab.Item.WorldPosition, "mechanical", 100f);
        yield return GameTestWait.Until(() => (bot = getBot()) != null, 5f, "builder bot spawned");

        var steelPrefab = ctx.RequireItemPrefab("steel");
        var container = FindAccessibleContainer(ctx, bot!, steelPrefab, fab.Item.WorldPosition, minEmptySlots: 4);

        var spawnedIngs = SpawnIngredientsForRecipe(ctx, fab, "weldingtool", container!);
        yield return GameTestWait.Until(() => spawnedIngs.TrueForAll(h => h.IsSpawned), 5f, "ingredients spawned");

        int existingCount = CountStorage("weldingtool".ToIdentifier());
        var cfg = new AutoBuildConfig { Enabled = true };
        cfg.Entries.Add(new AutoBuildEntry("weldingtool", minCount: existingCount + 1));
        AutoBuildRegistry.SetConfig(cfg);
        ItemIndex.Rebuild();
        UpdateScheduler.Wake(AutoBuildCoordinator.ScanTaskId);

        yield return GameTestWait.Until(
            () => CountStorage("weldingtool".ToIdentifier()) >= existingCount + 1,
            75f,
            "weldingtool fabricated and stored");
    }

    private static IEnumerable<GameTestWait?> LinkedContainerDirectUse(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        PreserveConfig(ctx);
        TrackCreatedItemsForCleanup(ctx, "weldingtool");

        var fab = FindFabricator(ctx, "weldingtool");
        Character? bot = null;
        var getBot = QueueTempCrewBot(ctx, "LinkedBuilder", fab.Item.WorldPosition, "mechanical", 100f);
        yield return GameTestWait.Until(() => (bot = getBot()) != null, 5f, "builder bot spawned");

        var steelPrefab = ctx.RequireItemPrefab("steel");
        ItemContainer? linked = fab.Item.linkedTo
            .OfType<Item>()
            .Select(i => i.GetComponent<ItemContainer>())
            .FirstOrDefault(c => c != null && !c.Item.Removed && c.Item.HasAccess(bot) &&
                                 CountFreeSlots(c.Inventory) >= 4 && c.Inventory.CanProbablyBePut(steelPrefab));

        linked ??= fab.InputContainer;

        var spawnedIngs = SpawnIngredientsForRecipe(ctx, fab, "weldingtool", linked);
        yield return GameTestWait.Until(() => spawnedIngs.TrueForAll(h => h.IsSpawned), 5f, "linked ingredients spawned");

        int before = CountStorage("weldingtool".ToIdentifier());
        var cfg = new AutoBuildConfig { Enabled = true };
        cfg.Entries.Add(new AutoBuildEntry("weldingtool", minCount: before + 1));
        AutoBuildRegistry.SetConfig(cfg);
        ItemIndex.Rebuild();
        UpdateScheduler.Wake(AutoBuildCoordinator.ScanTaskId);

        yield return GameTestWait.Until(
            () => CountStorage("weldingtool".ToIdentifier()) >= before + 1,
            28f,
            "weldingtool crafted from linked/input container");
    }

    private static IEnumerable<GameTestWait?> IncludeEquippedAndRebuildOnDeath(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        PreserveConfig(ctx);
        TrackCreatedItemsForCleanup(ctx, "weldingtool");

        var fab = FindFabricator(ctx, "weldingtool");
        Character? carrier = null;
        var getCarrier = QueueTempCrewBot(ctx, "CarrierBot", fab.Item.WorldPosition, "mechanical", 20f);
        Character? builder = null;
        var getBuilder = QueueTempCrewBot(ctx, "MasterBuilder", fab.Item.WorldPosition, "mechanical", 100f);
        yield return GameTestWait.Until(() => (carrier = getCarrier()) != null && (builder = getBuilder()) != null, 5f, "bots spawned");

        var steelPrefab = ctx.RequireItemPrefab("steel");
        var container = FindAccessibleContainer(ctx, builder!, steelPrefab, fab.Item.WorldPosition, minEmptySlots: 4);

        var carriedTool = ctx.SpawnItem("weldingtool", carrier!.Inventory);
        var spawnedIngs = SpawnIngredientsForRecipe(ctx, fab, "weldingtool", container!);
        yield return GameTestWait.Until(() => carriedTool.IsSpawned && spawnedIngs.TrueForAll(h => h.IsSpawned), 5f, "items spawned");

        int storageCount = CountStorage("weldingtool".ToIdentifier());
        int equippedCount = AutoBuildHelpers.CountEquippedByLivingCrew("weldingtool".ToIdentifier(), CharacterTeamType.Team1);

        var cfg = new AutoBuildConfig { Enabled = true };
        cfg.Entries.Add(new AutoBuildEntry("weldingtool", minCount: storageCount + equippedCount, includeEquipped: true));
        AutoBuildRegistry.SetConfig(cfg);
        ItemIndex.Rebuild();
        UpdateScheduler.Wake(AutoBuildCoordinator.ScanTaskId);

        yield return GameTestWait.Seconds(2.5f);
        ctx.Assert(!fab.IsActive, "Fabricator should stay idle while equipped item satisfies Min.");

        carrier!.Kill(CauseOfDeathType.Unknown, causeOfDeathAffliction: null);
        ItemIndex.Rebuild();
        UpdateScheduler.Wake(AutoBuildCoordinator.ScanTaskId);

        yield return GameTestWait.Until(
            () => CountStorage("weldingtool".ToIdentifier()) >= storageCount + 1,
            45f,
            "replacement weldingtool built after carrier died");
    }

    private static IEnumerable<GameTestWait?> LiveCancelWhenSatisfied(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        PreserveConfig(ctx);
        TrackCreatedItemsForCleanup(ctx, "weldingtool");

        var fab = FindFabricator(ctx, "weldingtool");
        Character? bot = null;
        var getBot = QueueTempCrewBot(ctx, "CancelBuilder", fab.Item.WorldPosition, "mechanical", 100f);
        yield return GameTestWait.Until(() => (bot = getBot()) != null, 5f, "bot spawned");

        var steelPrefab = ctx.RequireItemPrefab("steel");
        var container = FindAccessibleContainer(ctx, bot!, steelPrefab, fab.Item.WorldPosition, minEmptySlots: 5);

        var spawnedIngs = SpawnIngredientsForRecipe(ctx, fab, "weldingtool", container!);
        yield return GameTestWait.Until(() => spawnedIngs.TrueForAll(h => h.IsSpawned), 5f, "ingredients spawned");

        int before = CountStorage("weldingtool".ToIdentifier());
        var cfg = new AutoBuildConfig { Enabled = true };
        cfg.Entries.Add(new AutoBuildEntry("weldingtool", minCount: before + 1));
        AutoBuildRegistry.SetConfig(cfg);
        ItemIndex.Rebuild();
        UpdateScheduler.Wake(AutoBuildCoordinator.ScanTaskId);

        yield return GameTestWait.Until(() => fab.IsActive, 22f, "fabricator became active");

        var toolPrefab = ctx.RequireItemPrefab("weldingtool");
        var toolContainer = FindAccessibleContainer(ctx, bot!, toolPrefab, fab.Item.WorldPosition, minEmptySlots: 1);
        var extra = SpawnInContainer(ctx, "weldingtool", toolContainer);
        yield return GameTestWait.Until(() => extra.IsSpawned, 3f, "external weldingtool spawned");
        ItemIndex.Rebuild();
        UpdateScheduler.Wake(AutoBuildCoordinator.ScanTaskId);

        yield return GameTestWait.Until(() => !fab.IsActive, 8f, "fabricator cancelled live");
    }

    private static IEnumerable<GameTestWait?> MaxDeconstructLowestQuality(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        PreserveConfig(ctx);

        var decon = FindNormalDeconstructor(ctx);
        Character? bot = null;
        var getBot = QueueTempCrewBot(ctx, "DeconBot", decon.Item.WorldPosition, "mechanical", 60f);
        yield return GameTestWait.Until(() => (bot = getBot()) != null, 5f, "bot spawned");

        var wrenchPrefab = ctx.RequireItemPrefab("wrench");
        var container = FindAccessibleContainer(ctx, bot!, wrenchPrefab, decon.Item.WorldPosition, minEmptySlots: 2);

        int baseCount = CountStorage("wrench".ToIdentifier());
        var q0 = SpawnInContainer(ctx, "wrench", container, quality: 0, condition: 50f);
        var q2 = SpawnInContainer(ctx, "wrench", container, quality: 2);
        yield return GameTestWait.Until(() => q0.IsSpawned && q2.IsSpawned, 5f, "wrenches spawned");

        var cfg = new AutoBuildConfig { Enabled = true };
        cfg.Entries.Add(new AutoBuildEntry("wrench", minCount: 0, maxCount: baseCount + 1));
        AutoBuildRegistry.SetConfig(cfg);
        ItemIndex.Rebuild();
        UpdateScheduler.Wake(AutoBuildCoordinator.ScanTaskId);

        yield return GameTestWait.Until(
            () => q0.Value!.Removed || decon.InputContainer.Inventory.Contains(q0.Value),
            28f,
            "lowest-quality wrench moved to deconstructor");

        ctx.Assert(!q2.Value!.Removed && !decon.InputContainer.Inventory.Contains(q2.Value),
            "Higher-quality wrench should be kept when only 1 excess item needs deconstruction.");
    }

    /// <summary>
    /// Reproduces the report that Auto-build ignores spent fuel rods: with Max = 0 and Q+ on,
    /// a 0% fuelrod in storage should be moved to a normal deconstructor (usable rods above Max too).
    /// </summary>
    private static IEnumerable<GameTestWait?> RecycleSpentFuelRod(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        PreserveConfig(ctx);
        TrackCreatedItemsForCleanup(ctx, "fuelrod");

        var fuelPrefab = ctx.RequireItemPrefab("fuelrod");
        ctx.Assert(
            AutoBuildHelpers.CanNormalDeconstruct(fuelPrefab),
            "fuelrod must be deconstructable via a normal deconstructor for this scenario.");

        var decon = FindNormalDeconstructor(ctx);
        Character? bot = null;
        var getBot = QueueTempCrewBot(ctx, "FuelRecycler", decon.Item.WorldPosition, "electrical", 60f);
        yield return GameTestWait.Until(() => (bot = getBot()) != null, 5f, "bot spawned");

        var container = FindAccessibleContainer(ctx, bot!, fuelPrefab, decon.Item.WorldPosition, minEmptySlots: 2);
        int baseUsable = CountStorage("fuelrod".ToIdentifier());
        var spent = SpawnInContainer(ctx, "fuelrod", container);
        var usable = SpawnInContainer(ctx, "fuelrod", container);
        yield return GameTestWait.Until(() => spent.IsSpawned && usable.IsSpawned, 5f, "fuel rods spawned");

        spent.Value!.Condition = 0f;
        // Near-empty usable rod so Max excess prefers it over full pre-existing rods on the sub.
        usable.Value!.Condition = Math.Max(1f, usable.Value.MaxCondition * 0.01f);
        ctx.Assert(spent.Value.ConditionPercentage <= 0f, "Spent fuelrod must be at 0% condition.");
        ctx.Assert(usable.Value.ConditionPercentage > 0f, "Usable fuelrod must be above 0% condition.");
        ctx.Assert(
            AutoBuildHelpers.CanSafelyDeconstructItem(spent.Value),
            "Spent fuelrod must be considered safely deconstructable (internal nucleargunbolt is not recoverable loot).");

        // Max keeps pre-existing usable stock; our near-empty usable is excess. Q+ on (reporter config)
        // must not block spent recycle or Max culling.
        var cfg = new AutoBuildConfig { Enabled = true, QualityThresholdPercent = 50 };
        cfg.Entries.Add(new AutoBuildEntry(
            "fuelrod",
            minCount: 0,
            maxCount: baseUsable,
            includeEquipped: false,
            replaceLowerQuality: true));
        AutoBuildRegistry.SetConfig(cfg);
        ItemIndex.Rebuild();
        UpdateScheduler.Wake(AutoBuildCoordinator.ScanTaskId);

        yield return GameTestWait.Until(
            () => IsRecycledOrQueued(spent.Value, decon),
            30f,
            "spent (0%) fuelrod recycled into deconstructor");

        yield return GameTestWait.Until(
            () => IsRecycledOrQueued(usable.Value, decon),
            35f,
            "usable fuelrod above Max recycled into deconstructor");
    }

    private static bool IsRecycledOrQueued(Item item, Deconstructor decon) =>
        item.Removed ||
        Item.DeconstructItems.Contains(item) ||
        (decon.InputContainer?.Inventory.Contains(item) ?? false);

    /// <summary>
    /// Prefers the vanilla recycle fabricator recipe (spent rod + uranium) over from-scratch
    /// even when uranium + steel + lead are also available.
    /// </summary>
    private static IEnumerable<GameTestWait?> PreferFabricatorRecycle(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        PreserveConfig(ctx);
        TrackCreatedItemsForCleanup(ctx, "fuelrod");
        TrackCreatedItemsForCleanup(ctx, "uranium");
        TrackCreatedItemsForCleanup(ctx, "steel");
        TrackCreatedItemsForCleanup(ctx, "lead");

        var fab = FindFabricator(ctx, "fuelrod");
        var fuelPrefab = ctx.RequireItemPrefab("fuelrod");
        AutoBuildHelpers.CollectRecipesForFabricator(fuelPrefab, fab, checker: null, out var unlocked, out _);
        var recycle = unlocked.Find(AutoBuildHelpers.IsRecycleRecipe);
        var fromScratch = unlocked.Find(r => !AutoBuildHelpers.IsRecycleRecipe(r));
        ctx.Assert(recycle != null, "fuelrod must expose a recycle fabricator recipe.");
        ctx.Assert(fromScratch != null, "fuelrod must expose a from-scratch fabricator recipe.");
        ctx.Assert(
            recycle!.RecipeHash != fromScratch!.RecipeHash,
            "Recycle and from-scratch fuelrod recipes must be distinct.");

        Character? bot = null;
        var getBot = QueueTempCrewBot(ctx, "RodRecycler", fab.Item.WorldPosition, "electrical", 60f);
        yield return GameTestWait.Until(() => (bot = getBot()) != null, 5f, "bot spawned");

        // Both recipes must be satisfiable: recycle (spent rod + uranium) and from-scratch (uranium + steel + lead).
        var container = FindAccessibleContainer(ctx, bot!, fuelPrefab, fab.Item.WorldPosition, minEmptySlots: 5);
        var spent = SpawnInContainer(ctx, "fuelrod", container);
        var uranium = SpawnInContainer(ctx, "uranium", container);
        var steel = SpawnInContainer(ctx, "steel", container);
        var lead = SpawnInContainer(ctx, "lead", container);
        yield return GameTestWait.Until(
            () => spent.IsSpawned && uranium.IsSpawned && steel.IsSpawned && lead.IsSpawned,
            5f,
            "recycle + from-scratch ingredients spawned");
        spent.Value!.Condition = 0f;
        ctx.Assert(spent.Value.ConditionPercentage <= 0f, "Spent fuelrod must be at 0% condition.");

        int before = CountStorage("fuelrod".ToIdentifier());
        var cfg = new AutoBuildConfig { Enabled = true };
        cfg.Entries.Add(new AutoBuildEntry("fuelrod", minCount: before + 1));
        AutoBuildRegistry.SetConfig(cfg);
        ItemIndex.Rebuild();
        UpdateScheduler.Wake(AutoBuildCoordinator.ScanTaskId);

        yield return GameTestWait.Until(
            () =>
            {
                var job = AutoBuildCoordinator.GetJobForBot(bot!.ID);
                return job != null &&
                       string.Equals(job.PrefabId, "fuelrod", StringComparison.OrdinalIgnoreCase) &&
                       job.RecipeHash == recycle!.RecipeHash;
            },
            20f,
            "Auto-build job selected the fuelrod recycle recipe despite from-scratch ingredients");

        var assigned = AutoBuildCoordinator.GetJobForBot(bot!.ID);
        ctx.Assert(
            assigned != null && assigned.RecipeHash != fromScratch.RecipeHash,
            "Assigned job must not use the from-scratch fuelrod recipe when recycle is available.");
        ctx.Assert(
            assigned!.ReservedIngredientIds.Contains(spent.Value.ID),
            "Recycle job must reserve the spent fuelrod.");
        ctx.Assert(
            !assigned.ReservedIngredientIds.Contains(steel.Value!.ID) &&
            !assigned.ReservedIngredientIds.Contains(lead.Value!.ID),
            "Recycle job must not consume steel/lead from-scratch ingredients.");

        yield return GameTestWait.Until(() => fab.IsActive, 30f, "fabricator started recycle craft");

        var activeRecipe = FabricatorAccess.GetFabricatedItem(fab);
        ctx.Assert(
            activeRecipe != null && activeRecipe.RecipeHash == recycle.RecipeHash,
            "Fabricator must be running the recycle recipe even though from-scratch materials were available.");

        yield return GameTestWait.Until(
            () => CountStorage("fuelrod".ToIdentifier()) >= before + 1 ||
                  (fab.OutputContainer?.Inventory.AllItems.Any(i =>
                      i != null && i.Prefab.Identifier == "fuelrod".ToIdentifier()) ?? false),
            35f,
            "recycle craft produced a usable fuelrod");
    }

    /// <summary>
    /// Verifies that an unpinned <c>coilgunammobox</c> entry prefers the recycle recipe using
    /// a 0% empty ammo box (including from a turret ammo loader) over crafting from scratch.
    /// </summary>
    private static IEnumerable<GameTestWait?> PreferAmmoBoxRecycle(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        PreserveConfig(ctx);
        AutoDeconstructSettings.SetDeconstructEmptyAmmoBoxesForTesting(enabled: false);
        ctx.OnCleanup(() => AutoDeconstructSettings.SetDeconstructEmptyAmmoBoxesForTesting(enabled: null));

        TrackCreatedItemsForCleanup(ctx, "coilgunammobox");
        TrackCreatedItemsForCleanup(ctx, "lead");
        TrackCreatedItemsForCleanup(ctx, "aluminium");

        var fab = FindFabricator(ctx, "coilgunammobox");
        var ammoPrefab = ctx.RequireItemPrefab("coilgunammobox");
        AutoBuildHelpers.CollectRecipesForFabricator(ammoPrefab, fab, checker: null, out var unlocked, out _);
        var recycle = unlocked.Find(AutoBuildHelpers.IsRecycleRecipe);
        var fromScratch = unlocked.Find(r => !AutoBuildHelpers.IsRecycleRecipe(r));
        ctx.Assert(recycle != null, "coilgunammobox must expose a recycle fabricator recipe.");
        ctx.Assert(fromScratch != null, "coilgunammobox must expose a from-scratch fabricator recipe.");
        ctx.Assert(
            recycle!.RecipeHash != fromScratch!.RecipeHash,
            "Recycle and from-scratch coilgunammobox recipes must be distinct.");

        Character? bot = null;
        var getBot = QueueTempCrewBot(ctx, "AmmoRecycler", fab.Item.WorldPosition, "weapons", 100f);
        yield return GameTestWait.Until(() => (bot = getBot()) != null, 5f, "bot spawned");

        var leadPrefab = ctx.RequireItemPrefab("lead");
        var container = FindAccessibleContainer(ctx, bot!, leadPrefab, fab.Item.WorldPosition, minEmptySlots: 4);
        var loaderContainer = Item.ItemList
            .Where(it =>
                !it.Removed &&
                it.Submarine == Submarine.MainSub &&
                it.HasTag("turretammosource".ToIdentifier()) &&
                it.HasAccess(bot!))
            .Select(it => it.GetComponent<ItemContainer>())
            .Where(c => c?.Inventory != null &&
                        c.Inventory.CanProbablyBePut(ammoPrefab) &&
                        !string.Equals(c.Item.CurrentHull?.RoomName, "roomname.armory", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(c => !c!.Item.Prefab.Identifier.Value.Contains("shelf", StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(c => CountFreeSlots(c!.Inventory) >= 1)
            .ThenBy(c => Vector2.DistanceSquared(c!.Item.WorldPosition, fab.Item.WorldPosition))
            .FirstOrDefault();

        var ammoContainer = loaderContainer ?? container;
        if (CountFreeSlots(ammoContainer.Inventory) == 0)
        {
            var existingAmmo = ammoContainer.Inventory.AllItems.FirstOrDefault(i => i != null && !i.Removed);
            if (existingAmmo != null)
            {
                existingAmmo.Drop(dropper: null, createNetworkEvent: false);
                Entity.Spawner?.AddItemToRemoveQueue(existingAmmo);
                yield return GameTestWait.Frames(2);
            }
        }
        var spentBox = SpawnInContainer(ctx, "coilgunammobox", ammoContainer);
        var lead1 = SpawnInContainer(ctx, "lead", container);
        var lead2 = SpawnInContainer(ctx, "lead", container);
        var aluminium = SpawnInContainer(ctx, "aluminium", container);
        yield return GameTestWait.Until(
            () => spentBox.IsSpawned && lead1.IsSpawned && lead2.IsSpawned && aluminium.IsSpawned,
            5f,
            "ammo box recycle + from-scratch ingredients spawned");
        spentBox.Value!.Condition = 0f;
        Item.DeconstructItems.Remove(spentBox.Value);
        ctx.Assert(spentBox.Value.ConditionPercentage <= 0f, "Spent coilgunammobox must be at 0% condition.");

        int before = CountStorage("coilgunammobox".ToIdentifier());
        var cfg = new AutoBuildConfig { Enabled = true };
        cfg.Entries.Add(new AutoBuildEntry("coilgunammobox", minCount: before + 1));
        AutoBuildRegistry.SetConfig(cfg);
        ItemIndex.Rebuild();
        UpdateScheduler.Wake(AutoBuildCoordinator.ScanTaskId);

        yield return GameTestWait.Until(
            () =>
            {
                var job = AutoBuildCoordinator.GetJobForBot(bot!.ID);
                return job != null &&
                       string.Equals(job.PrefabId, "coilgunammobox", StringComparison.OrdinalIgnoreCase) &&
                       job.RecipeHash == recycle!.RecipeHash;
            },
            20f,
            "Auto-build job selected the coilgunammobox recycle recipe despite from-scratch ingredients");

        var assigned = AutoBuildCoordinator.GetJobForBot(bot!.ID);
        ctx.Assert(
            assigned != null && assigned.RecipeHash != fromScratch.RecipeHash,
            "Assigned job must not use the from-scratch coilgunammobox recipe when recycle is available.");
        ctx.Assert(
            assigned!.ReservedIngredientIds.Contains(spentBox.Value.ID),
            "Recycle job must reserve the spent 0% coilgunammobox.");
        ctx.Assert(
            !assigned.ReservedIngredientIds.Contains(aluminium.Value!.ID),
            "Recycle job must not consume aluminium from-scratch ingredient.");

        yield return GameTestWait.Until(() => fab.IsActive, 30f, "fabricator started ammo box recycle craft");

        var activeRecipe = FabricatorAccess.GetFabricatedItem(fab);
        ctx.Assert(
            activeRecipe != null && activeRecipe.RecipeHash == recycle.RecipeHash,
            $"Fabricator must be running the ammo box recycle recipe. [active={activeRecipe?.TargetItem?.Identifier.Value ?? "null"}/{activeRecipe?.RecipeHash}, expectedRecycle={recycle.RecipeHash}, fromScratch={fromScratch.RecipeHash}]");

        yield return GameTestWait.Until(
            () => CountStorage("coilgunammobox".ToIdentifier()) >= before + 1 ||
                  (fab.OutputContainer?.Inventory.AllItems.Any(i =>
                      i != null && i.Prefab.Identifier == "coilgunammobox".ToIdentifier()) ?? false),
            35f,
            "ammo box recycle craft produced a usable coilgunammobox");
    }

    private static IEnumerable<GameTestWait?> ExcludedIngredients(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        PreserveConfig(ctx);
        AutoDeconstructSettings.SetDeconstructEmptyAmmoBoxesForTesting(enabled: false);
        ctx.OnCleanup(() => AutoDeconstructSettings.SetDeconstructEmptyAmmoBoxesForTesting(enabled: null));

        TrackCreatedItemsForCleanup(ctx, "coilgunammobox");
        TrackCreatedItemsForCleanup(ctx, "coilgunammoboxpiercing");
        TrackCreatedItemsForCleanup(ctx, "lead");

        var fab = FindFabricator(ctx, "coilgunammobox");
        var ammoPrefab = ctx.RequireItemPrefab("coilgunammobox");
        var piercingPrefab = ctx.RequireItemPrefab("coilgunammoboxpiercing");
        AutoBuildHelpers.CollectRecipesForFabricator(ammoPrefab, fab, checker: null, out var unlocked, out _);
        var recycle = unlocked.Find(AutoBuildHelpers.IsRecycleRecipe);
        ctx.Assert(recycle != null, "coilgunammobox must expose a recycle fabricator recipe.");

        bool hasMultiChoiceWithPiercing = recycle!.RequiredItems.Any(req =>
            req.ItemPrefabs.Skip(1).Any() &&
            req.ItemPrefabs.Any(p => p.Identifier == ammoPrefab.Identifier) &&
            req.ItemPrefabs.Any(p => p.Identifier == piercingPrefab.Identifier));
        ctx.Assert(
            hasMultiChoiceWithPiercing,
            "coilgunammobox recycle recipe must have a multi-choice slot containing both coilgunammobox and coilgunammoboxpiercing.");

        Character? bot = null;
        var getBot = QueueTempCrewBot(ctx, "ExcludeTester", fab.Item.WorldPosition, "weapons", 100f);
        yield return GameTestWait.Until(() => (bot = getBot()) != null, 5f, "bot spawned");

        var leadPrefab = ctx.RequireItemPrefab("lead");
        var container = FindAccessibleContainer(ctx, bot!, leadPrefab, fab.Item.WorldPosition, minEmptySlots: 4);
        var loaderContainer = Item.ItemList
            .Where(it =>
                !it.Removed &&
                it.Submarine == Submarine.MainSub &&
                it.HasTag("turretammosource".ToIdentifier()) &&
                it.HasAccess(bot!))
            .Select(it => it.GetComponent<ItemContainer>())
            .Where(c => c?.Inventory != null &&
                        c.Inventory.CanProbablyBePut(ammoPrefab) &&
                        !string.Equals(c.Item.CurrentHull?.RoomName, "roomname.armory", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(c => !c!.Item.Prefab.Identifier.Value.Contains("shelf", StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(c => CountFreeSlots(c!.Inventory) >= 1)
            .ThenBy(c => Vector2.DistanceSquared(c!.Item.WorldPosition, fab.Item.WorldPosition))
            .FirstOrDefault();

        var ammoContainer = loaderContainer ?? container;
        if (CountFreeSlots(ammoContainer.Inventory) == 0)
        {
            var existingAmmo = ammoContainer.Inventory.AllItems.FirstOrDefault(i => i != null && !i.Removed);
            if (existingAmmo != null)
            {
                existingAmmo.Drop(dropper: null, createNetworkEvent: false);
                Entity.Spawner?.AddItemToRemoveQueue(existingAmmo);
                yield return GameTestWait.Frames(2);
            }
        }

        // Clear fabricator InputContainer before Phase A so the excluded piercing box is the only thing inside.
        foreach (var existing in fab.InputContainer.Inventory.AllItems.ToList())
        {
            if (existing != null && !existing.Removed)
            {
                existing.Drop(dropper: null, createNetworkEvent: false);
            }
        }

        // Worst-case setup: place the excluded 0% piercing box directly inside fab.InputContainer
        // (highest sort priority in Barotrauma's Fabricator.SortIngredients).
        var excludedBox = SpawnInContainer(ctx, "coilgunammoboxpiercing", fab.InputContainer);
        var allowedBox = SpawnInContainer(ctx, "coilgunammobox", ammoContainer);
        var phaseAIngredients = new List<SpawnHandle<Item>>();
        foreach (var req in recycle.RequiredItems)
        {
            if (req.MaxCondition < 1f - 1e-4f) { continue; }
            var reqPrefab = req.ItemPrefabs.FirstOrDefault();
            if (reqPrefab == null) { continue; }
            for (int i = 0; i < req.Amount; i++)
            {
                phaseAIngredients.Add(SpawnInContainer(ctx, reqPrefab.Identifier.Value, container));
            }
        }
        yield return GameTestWait.Until(
            () => excludedBox.IsSpawned && allowedBox.IsSpawned && phaseAIngredients.TrueForAll(h => h.IsSpawned),
            5f,
            "excluded piercing box, allowed coilgunammobox, and recycle ingredients spawned");

        excludedBox.Value!.Condition = 0f;
        allowedBox.Value!.Condition = 0f;
        Item.DeconstructItems.Remove(excludedBox.Value);
        Item.DeconstructItems.Remove(allowedBox.Value);

        int before = CountStorage("coilgunammobox".ToIdentifier());
        string[] excludedPiercing = ["coilgunammoboxpiercing"];
        var cfg = new AutoBuildConfig { Enabled = true };
        cfg.Entries.Add(new AutoBuildEntry(
            "coilgunammobox",
            minCount: before + 1,
            preferredBotCharacterId: CrewHelpers.GetCharacterKey(bot!.Info!),
            recipeHash: recycle.RecipeHash,
            excludedIngredientIds: excludedPiercing));
        AutoBuildRegistry.SetConfig(cfg);

        ItemIndex.Rebuild();

        // Verify Auto-Deconstruct protection predicate skips the excluded spent piercing box
        // while continuing to protect the allowed spent coilgunammobox.
        var allowedSubs = SubmarineHelpers.GetAllowedSubmarines();
        var protectedPredicate = AutoBuildCoordinator.CreateSpentRecycleProtector(allowedSubs);
        ctx.Assert(protectedPredicate != null, "CreateSpentRecycleProtector should return a predicate for active recycle shortfall.");
        ctx.Assert(
            protectedPredicate!(allowedBox.Value),
            "Allowed spent coilgunammobox must remain protected from Auto-Deconstruct.");
        ctx.Assert(
            !protectedPredicate(excludedBox.Value),
            "Excluded spent coilgunammoboxpiercing must NOT be protected from Auto-Deconstruct.");

        UpdateScheduler.Wake(AutoBuildCoordinator.ScanTaskId);

        // Wait for Phase A craft to complete.
        bool phaseADone = false;
        double phaseADeadline = Timing.TotalTime + 25.0;
        while (Timing.TotalTime < phaseADeadline)
        {
            if (CountStorage("coilgunammobox".ToIdentifier()) >= before + 1 &&
                AutoBuildCoordinator.GetJobForBot(bot!.ID) == null)
            {
                phaseADone = true;
                break;
            }
            yield return null;
        }

        if (!phaseADone)
        {
            var job = AutoBuildCoordinator.GetJobForBot(bot!.ID);
            var st = AutoBuildNetworking.GetLatestStatuses()
                .FirstOrDefault(s => string.Equals(s.EntryKey, cfg.Entries[0].EntryKey, StringComparison.OrdinalIgnoreCase));
            var hai = bot!.AIController as HumanAIController;
            string curObj = hai?.ObjectiveManager?.CurrentObjective?.ToString() ?? "null";
            string fabIn = string.Join(", ", fab.InputContainer.Inventory.AllItems.Where(i => i != null).Select(i => string.Create(CultureInfo.InvariantCulture, $"{i.Prefab.Identifier}({i.ConditionPercentage:0}%)")));
            string fabOut = string.Join(", ", fab.OutputContainer.Inventory.AllItems.Where(i => i != null).Select(i => string.Create(CultureInfo.InvariantCulture, $"{i.Prefab.Identifier}({i.ConditionPercentage:0}%)")));
            int nowCount = CountStorage("coilgunammobox".ToIdentifier());
            ctx.Info(string.Create(CultureInfo.InvariantCulture, $"DIAG Phase A: before={before}, now={nowCount}, status={st?.Status}, statusArg={st?.StatusArg}, jobPhase={job?.Phase}, jobKind={job?.Kind}, fabActive={fab.IsActive}, curObj={curObj}, allowedRemoved={allowedBox.Value.Removed}, allowedParent={allowedBox.Value.ParentInventory?.Owner?.ToString() ?? "null"}, excludedRemoved={excludedBox.Value.Removed}, excludedParent={excludedBox.Value.ParentInventory?.Owner?.ToString() ?? "null"}, fabIn=[{fabIn}], fabOut=[{fabOut}]"));
        }

        ctx.Assert(phaseADone, "Phase A: recycle craft completed using allowed coilgunammobox.");

        ctx.Assert(
            allowedBox.Value.Removed,
            "Phase A: Allowed 0% coilgunammobox should have been consumed by recycling.");
        ctx.Assert(
            !excludedBox.Value.Removed,
            "Phase A: Excluded 0% coilgunammoboxpiercing (placed in InputContainer) must NOT have been consumed.");

        // Phase B: Raise Min by 1 with only the excluded 0% piercing box + non-spent recycle ingredients available.
        var phaseBIngredients = new List<SpawnHandle<Item>>();
        foreach (var req in recycle.RequiredItems)
        {
            if (req.MaxCondition < 1f - 1e-4f) { continue; }
            var reqPrefab = req.ItemPrefabs.FirstOrDefault();
            if (reqPrefab == null) { continue; }
            for (int i = 0; i < req.Amount; i++)
            {
                phaseBIngredients.Add(SpawnInContainer(ctx, reqPrefab.Identifier.Value, container));
            }
        }
        yield return GameTestWait.Until(() => phaseBIngredients.TrueForAll(h => h.IsSpawned), 5f, "Phase B recycle ingredients spawned");

        var cfgPhaseB = new AutoBuildConfig { Enabled = true };
        cfgPhaseB.Entries.Add(new AutoBuildEntry(
            "coilgunammobox",
            minCount: CountStorage("coilgunammobox".ToIdentifier()) + 1,
            preferredBotCharacterId: CrewHelpers.GetCharacterKey(bot!.Info!),
            recipeHash: recycle.RecipeHash,
            excludedIngredientIds: excludedPiercing));
        AutoBuildRegistry.SetConfig(cfgPhaseB);
        ItemIndex.Rebuild();
        UpdateScheduler.Wake(AutoBuildCoordinator.ScanTaskId);

        string entryKey = cfgPhaseB.Entries[0].EntryKey;
        yield return GameTestWait.Until(
            () =>
            {
                var st = AutoBuildNetworking.GetLatestStatuses()
                    .FirstOrDefault(s => string.Equals(s.EntryKey, entryKey, StringComparison.OrdinalIgnoreCase));
                return st != null && st.Status == AutoBuildStatusCode.MissingMaterials;
            },
            15f,
            "Phase B: status reports MissingMaterials when only excluded recycle input remains");

        ctx.Assert(
            !excludedBox.Value.Removed,
            "Phase B: Excluded 0% coilgunammoboxpiercing must still remain untouched.");
    }

    /// <summary>
    /// Reproduces the report where a bot crafts <c>railguncanistershell</c> with a full
    /// <c>railgunloadersmall</c> aboard and tries to put the crafted canister into the loader
    /// (or gets stuck in front of it).
    /// </summary>
    private static IEnumerable<GameTestWait?> RailgunCanisterFullLoader(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        PreserveConfig(ctx);

        AutoDeconstructSettings.SetDeconstructEmptyAmmoBoxesForTesting(enabled: false);
        ctx.OnCleanup(() => AutoDeconstructSettings.SetDeconstructEmptyAmmoBoxesForTesting(enabled: null));

        TrackCreatedItemsForCleanup(ctx, "railguncanistershell");
        TrackCreatedItemsForCleanup(ctx, "railgunshell");

        var fab = FindFabricator(ctx, "railguncanistershell");
        var canisterPrefab = ctx.RequireItemPrefab("railguncanistershell");
        AutoBuildHelpers.CollectRecipesForFabricator(canisterPrefab, fab, checker: null, out var unlocked, out _);
        var fromScratch = unlocked.Find(r => !AutoBuildHelpers.IsRecycleRecipe(r));
        var recycle = unlocked.Find(AutoBuildHelpers.IsRecycleRecipe);
        ctx.Assert(fromScratch != null, "railguncanistershell must expose a from-scratch fabricator recipe.");

        foreach (var req in fromScratch!.RequiredItems)
        {
            var p = req.ItemPrefabs.FirstOrDefault();
            if (p != null) { TrackCreatedItemsForCleanup(ctx, p.Identifier.Value); }
        }
        if (recycle != null)
        {
            foreach (var req in recycle.RequiredItems)
            {
                var p = req.ItemPrefabs.FirstOrDefault();
                if (p != null) { TrackCreatedItemsForCleanup(ctx, p.Identifier.Value); }
            }
        }

        Character? bot = null;
        var getBot = QueueTempCrewBot(ctx, "CanisterBuilder", fab.Item.WorldPosition, "weapons", 100f);
        yield return GameTestWait.Until(
            () => (bot = getBot()) != null && bot.Submarine != null && bot.CurrentHull != null,
            8f,
            "bot spawned aboard");

        var loaderContainer = Item.ItemList
            .Where(it =>
                !it.Removed &&
                it.Submarine == Submarine.MainSub &&
                it.HasTag("turretammosource".ToIdentifier()) &&
                it.HasTag("railgunammoloader".ToIdentifier()) &&
                it.HasAccess(bot!))
            .Select(it => it.GetComponent<ItemContainer>())
            .FirstOrDefault(c => c?.Inventory != null);
        ctx.Assert(loaderContainer != null, "Humpback must have an accessible railgun loader.");

        // Phase A: Loader has 1 empty slot and all railgunshellracks are full.
        // Auto-build must NOT store the crafted railguncanistershell in turretammosource (railgunloadersmall).
        int emptyLoaderSlots = CountFreeSlots(loaderContainer!.Inventory);
        if (emptyLoaderSlots == 0)
        {
            var removedShell = loaderContainer.Inventory.AllItems.FirstOrDefault(i => i != null && !i.Removed);
            if (removedShell != null)
            {
                removedShell.Drop(dropper: null, createNetworkEvent: false);
                Entity.Spawner?.AddItemToRemoveQueue(removedShell);
            }
            yield return GameTestWait.Frames(2);
            emptyLoaderSlots = CountFreeSlots(loaderContainer.Inventory);
        }

        int toFill = Math.Max(0, emptyLoaderSlots - 1);
        var loaderFillers = new List<SpawnHandle<Item>>(toFill);
        for (int i = 0; i < toFill; i++)
        {
            loaderFillers.Add(SpawnInContainer(ctx, "railgunshell", loaderContainer));
        }

        // Leave 1 free slot in the first railgunshellrack (fill others) while loader also has 1 free slot,
        // so StoreSingleItem must choose the rack over the closer/same-priority turretammosource loader
        // and vanilla idle cleanup won't move a floor-dropped canister into the loader.
        var rackFillers = new List<SpawnHandle<Item>>();
        bool leftOneRackSlot = false;
        foreach (var item in Item.ItemList)
        {
            if (item == null || item.Removed || item.Submarine != Submarine.MainSub) { continue; }
            if (!item.HasTag("railgunammocontainer".ToIdentifier())) { continue; }
            var rackCont = item.GetComponent<ItemContainer>();
            if (rackCont?.Inventory == null) { continue; }
            int rackFree = CountFreeSlots(rackCont.Inventory);
            int rackToFill = !leftOneRackSlot && rackFree > 0 ? rackFree - 1 : rackFree;
            if (!leftOneRackSlot && rackFree > 0) { leftOneRackSlot = true; }
            for (int s = 0; s < rackToFill; s++)
            {
                rackFillers.Add(SpawnInContainer(ctx, "railgunshell", rackCont));
            }
        }

        if (loaderFillers.Count > 0 || rackFillers.Count > 0)
        {
            yield return GameTestWait.Until(
                () => loaderFillers.TrueForAll(h => h.IsSpawned) && rackFillers.TrueForAll(h => h.IsSpawned),
                5f,
                "loader (1 slot free) and racks (full) prepared");
        }

        // Spawn from-scratch ingredients in an accessible container near the fabricator.
        var ingContainer = FindAccessibleContainer(ctx, bot!, itemToFit: null, fab.Item.WorldPosition, minEmptySlots: 4);
        var spawnedIngs = new List<SpawnHandle<Item>>();
        foreach (var req in fromScratch.RequiredItems)
        {
            var ingPrefab = req.ItemPrefabs.FirstOrDefault();
            if (ingPrefab == null) { continue; }
            for (int i = 0; i < req.Amount; i++)
            {
                spawnedIngs.Add(SpawnInContainer(ctx, ingPrefab.Identifier.Value, ingContainer));
            }
        }
        yield return GameTestWait.Until(() => spawnedIngs.TrueForAll(h => h.IsSpawned), 5f, "from-scratch ingredients spawned");

        int before = CountStorage("railguncanistershell".ToIdentifier());
        var existingLoaderCanisters = loaderContainer.Inventory.AllItems
            .Where(i => i != null && !i.Removed && i.Prefab.Identifier == canisterPrefab.Identifier)
            .Select(i => i.ID)
            .ToHashSet();

        // Suppress other crew bots during Phase A so vanilla AIObjectiveLoadItems cannot move
        // the newly crafted canister from valid rack storage into loaderContainer before our poll observes it.
        var suppressedBots = new List<(AIController Ai, bool PrevEnabled)>();
        foreach (var other in Character.CharacterList)
        {
            if (other == null || other.Removed || other.IsDead || !other.IsBot || other.TeamID != CharacterTeamType.Team1 || other == bot) { continue; }
            if (other.AIController is AIController otherAi)
            {
                suppressedBots.Add((otherAi, otherAi.Enabled));
                otherAi.Enabled = false;
            }
        }
        ctx.OnCleanup(() =>
        {
            foreach (var (ai, prev) in suppressedBots)
            {
                if (ai.Character != null && !ai.Character.Removed)
                {
                    ai.Enabled = prev;
                }
            }
        });

        var cfg = new AutoBuildConfig { Enabled = true };
        cfg.Entries.Add(new AutoBuildEntry("railguncanistershell", minCount: before + 1)
        {
            PreferredBotCharacterId = CrewHelpers.GetCharacterKey(bot!.Info!)
        });
        AutoBuildRegistry.SetConfig(cfg);
        ItemIndex.Rebuild();
        UpdateScheduler.Wake(AutoBuildCoordinator.ScanTaskId);

        // Poll every frame so we catch completion immediately before the builder's own vanilla
        // AIObjectiveLoadItems can move the newly stored canister from the rack into loaderContainer.
        bool finished = false;
        double phaseADeadline = Timing.TotalTime + 40.0;
        while (Timing.TotalTime < phaseADeadline)
        {
            var job = AutoBuildCoordinator.GetJobForBot(bot!.ID);
            if (CountStorage("railguncanistershell".ToIdentifier()) >= before + 1 && job == null)
            {
                finished = true;
                break;
            }
            yield return null;
        }

        if (!finished)
        {
            var activeJob = AutoBuildCoordinator.GetJobForBot(bot!.ID);
            var hai = bot.AIController as HumanAIController;
            string curObj = hai?.ObjectiveManager?.CurrentObjective?.ToString() ?? "null";
            string heldItems = string.Join(", ", bot.Inventory?.AllItems?.Where(i => i != null).Select(i => string.Create(CultureInfo.InvariantCulture, $"{i.Prefab.Identifier}({i.ConditionPercentage:0}%)")) ?? []);
            string loaderItems = string.Join(", ", loaderContainer.Inventory.AllItems.Where(i => i != null).Select(i => string.Create(CultureInfo.InvariantCulture, $"{i.Prefab.Identifier}({i.ConditionPercentage:0}%)")));
            float distToLoader = Vector2.Distance(bot.WorldPosition, loaderContainer.Item.WorldPosition);
            ctx.Info(string.Create(CultureInfo.InvariantCulture, $"DIAG Phase A: botPos={bot.WorldPosition}, loaderPos={loaderContainer.Item.WorldPosition}, dist={distToLoader:0.0}, curObj={curObj}, jobPhase={activeJob?.Phase}, jobKind={activeJob?.Kind}, held=[{heldItems}], loader=[{loaderItems}]"));
        }

        ctx.Assert(finished, "Phase A: Bot should store crafted railguncanistershell in valid storage (not turretammosource) and complete.");

        var newInLoader = loaderContainer.Inventory.AllItems
            .Where(i => i != null && !i.Removed && i.Prefab.Identifier == canisterPrefab.Identifier && !existingLoaderCanisters.Contains(i.ID))
            .ToList();
        ctx.Assert(newInLoader.Count == 0, "Phase A: Crafted railguncanistershell must NOT be placed into turretammosource (railgunloadersmall).");

        // Phase B: Full loader (6/6) containing a 0% empty railguncanistershell while bot holds items in both hands.
        if (recycle != null)
        {
            if (CountFreeSlots(loaderContainer.Inventory) == 0)
            {
                var shellToRemove = loaderContainer.Inventory.AllItems.FirstOrDefault(i => i != null && !i.Removed);
                if (shellToRemove != null)
                {
                    shellToRemove.Drop(dropper: null, createNetworkEvent: false);
                    Entity.Spawner?.AddItemToRemoveQueue(shellToRemove);
                }
                yield return GameTestWait.Frames(2);
            }
            ctx.Assert(CountFreeSlots(loaderContainer.Inventory) > 0, "Phase B: railgun loader must have 1 free slot for the 0% canister.");

            var emptyCanister = SpawnInContainer(ctx, "railguncanistershell", loaderContainer);
            var heldRight = ctx.SpawnItem("wrench", bot!.Inventory!);
            var heldLeft = ctx.SpawnItem("screwdriver", bot.Inventory!);
            TrackCreatedItemsForCleanup(ctx, "wrench");
            TrackCreatedItemsForCleanup(ctx, "screwdriver");

            var recycleIngs = new List<SpawnHandle<Item>>();
            foreach (var req in recycle.RequiredItems)
            {
                if (req.MaxCondition < 1f) { continue; }
                var ingPrefab = req.ItemPrefabs.FirstOrDefault();
                if (ingPrefab == null) { continue; }
                for (int i = 0; i < req.Amount; i++)
                {
                    recycleIngs.Add(SpawnInContainer(ctx, ingPrefab.Identifier.Value, ingContainer));
                }
            }

            yield return GameTestWait.Until(
                () => emptyCanister.IsSpawned && heldRight.IsSpawned && heldLeft.IsSpawned && recycleIngs.TrueForAll(h => h.IsSpawned),
                5f,
                "Phase B items spawned");

            bot.Inventory!.TryPutItem(heldRight.Value!, bot, [InvSlotType.RightHand], createNetworkEvent: true);
            bot.Inventory!.TryPutItem(heldLeft.Value!, bot, [InvSlotType.LeftHand], createNetworkEvent: true);

            emptyCanister.Value!.Condition = 0f;
            Item.DeconstructItems.Remove(emptyCanister.Value);
            ctx.Assert(
                emptyCanister.Value.Container == loaderContainer.Item,
                string.Create(CultureInfo.InvariantCulture, $"Phase B: 0% railguncanistershell must be inside the railgun loader (actual container={emptyCanister.Value.Container?.ToString() ?? "null"}, freeSlots={CountFreeSlots(loaderContainer.Inventory)}, loaderItems=[{string.Join(", ", loaderContainer.Inventory.AllItems.Where(i => i != null).Select(i => $"{i.ID}:{i.Prefab.Identifier}"))}])."));
            ctx.Assert(loaderContainer.Inventory.IsFull(), "Phase B: railgun loader must be full.");

            int beforeB = CountStorage("railguncanistershell".ToIdentifier());
            var cfgB = new AutoBuildConfig { Enabled = true };
            cfgB.Entries.Add(new AutoBuildEntry("railguncanistershell", minCount: beforeB + 1)
            {
                PreferredBotCharacterId = CrewHelpers.GetCharacterKey(bot.Info!)
            });
            AutoBuildRegistry.SetConfig(cfgB);
            ItemIndex.Rebuild();
            UpdateScheduler.Wake(AutoBuildCoordinator.ScanTaskId);

            bool finishedB = false;
            float elapsedB = 0f;
            int jobTransitions = 0;
            Guid? lastJobId = null;
            while (elapsedB < 40f)
            {
                var job = AutoBuildCoordinator.GetJobForBot(bot.ID);
                if (job?.Id != lastJobId)
                {
                    jobTransitions++;
                    lastJobId = job?.Id;
                }
                if (CountStorage("railguncanistershell".ToIdentifier()) >= beforeB + 1 && job == null)
                {
                    finishedB = true;
                    break;
                }
                yield return GameTestWait.Seconds(0.25f);
                elapsedB += 0.25f;
            }

            if (!finishedB)
            {
                var activeJob = AutoBuildCoordinator.GetJobForBot(bot.ID);
                var hai = bot.AIController as HumanAIController;
                string curObj = hai?.ObjectiveManager?.CurrentObjective?.ToString() ?? "null";
                string heldItems = string.Join(", ", bot.Inventory?.AllItems?.Where(i => i != null).Select(i => string.Create(CultureInfo.InvariantCulture, $"{i.Prefab.Identifier}({i.ConditionPercentage:0}%)")) ?? []);
                string rightHand = bot.Inventory?.GetItemInLimbSlot(InvSlotType.RightHand)?.Prefab.Identifier.Value ?? "none";
                string leftHand = bot.Inventory?.GetItemInLimbSlot(InvSlotType.LeftHand)?.Prefab.Identifier.Value ?? "none";
                string subObjs = string.Join(',', hai?.ObjectiveManager?.CurrentObjective?.SubObjectives.Select(s => s.ToString()) ?? []);
                string reserved = string.Join("; ", (activeJob?.ReservedIngredientIds ?? []).Select(id =>
                {
                    return Entity.FindEntityByID(id) is not Item it
                        ? $"{id}:null"
                        : string.Create(CultureInfo.InvariantCulture, $"{id}:{it.Prefab.Identifier}({it.ConditionPercentage:0}%)@{it.ParentInventory?.Owner?.ToString() ?? "floor"}/hull={it.CurrentHull?.ID}");
                }));
                string ecSlots = string.Join(',', emptyCanister.Value!.AllowedSlots);
                var goTo = hai?.ObjectiveManager?.CurrentObjective?.SubObjectives.OfType<AIObjectiveGoTo>().FirstOrDefault();
                string goToTarget = goTo?.Target?.ToString() ?? "null";
                string goToTargetPos = goTo?.Target?.WorldPosition.ToString() ?? "null";
                string goToCloseEnough = goTo != null ? string.Create(CultureInfo.InvariantCulture, $"{goTo.CloseEnough:0.0}") : "n/a";
                string goToIsCloseEnough = goTo?.IsCloseEnough.ToString() ?? "n/a";
                string goToCanInteract = (goTo?.Target as Item) is Item gti ? bot.CanInteractWith(gti, out _, checkLinked: false).ToString() : "n/a";
                string loaderItems = string.Join(", ", loaderContainer.Inventory.AllItems.Where(i => i != null).Select(i => string.Create(CultureInfo.InvariantCulture, $"{i.ID}:{i.Prefab.Identifier}({i.ConditionPercentage:0}%)")));
                float distToLoader = Vector2.Distance(bot.WorldPosition, loaderContainer.Item.WorldPosition);
                ctx.Info(string.Create(CultureInfo.InvariantCulture, $"DIAG Phase B: botPos={bot.WorldPosition}, botHull={bot.CurrentHull?.ID}, botClimbing={bot.IsClimbing}, loaderPos={loaderContainer.Item.WorldPosition}, loaderHull={loaderContainer.Item.CurrentHull?.ID}, dist={distToLoader:0.0}, canInteract={bot.CanInteractWith(loaderContainer.Item)}, curObj={curObj}, subObjs=[{subObjs}], goTo=(target={goToTarget}, pos={goToTargetPos}, closeEnough={goToCloseEnough}, isCloseEnough={goToIsCloseEnough}, canInteract={goToCanInteract}), jobTransitions={jobTransitions}, jobPhase={activeJob?.Phase}, jobKind={activeJob?.Kind}, rightHand={rightHand}, leftHand={leftHand}, held=[{heldItems}], reserved=[{reserved}], emptyCanister=(id={emptyCanister.Value.ID}, pos={emptyCanister.Value.WorldPosition}, removed={emptyCanister.Value.Removed}, cond={emptyCanister.Value.ConditionPercentage:0}%, parent={emptyCanister.Value.ParentInventory?.Owner}, slots=[{ecSlots}]), loaderItems=[{loaderItems}]"));
            }

            ctx.Assert(finishedB, "Phase B: Bot holding items in both hands should acquire 0% railguncanistershell from full loader, recycle it, and store it.");
        }

        // Phase C: Both the railgun loader and all railgunshellracks are 100% full.
        // Crafting a railguncanistershell must drop it on the floor (never in the loader), count it as stocked, and finish cleanly.
        var phaseCFillers = new List<SpawnHandle<Item>>();
        int loaderFreeC = CountFreeSlots(loaderContainer.Inventory);
        for (int i = 0; i < loaderFreeC; i++)
        {
            phaseCFillers.Add(SpawnInContainer(ctx, "railgunshell", loaderContainer));
        }
        foreach (var item in Item.ItemList)
        {
            if (item == null || item.Removed || item.Submarine != Submarine.MainSub) { continue; }
            if (!item.HasTag("railgunammocontainer".ToIdentifier())) { continue; }
            var rackCont = item.GetComponent<ItemContainer>();
            if (rackCont?.Inventory == null) { continue; }
            int rackFree = CountFreeSlots(rackCont.Inventory);
            for (int s = 0; s < rackFree; s++)
            {
                phaseCFillers.Add(SpawnInContainer(ctx, "railgunshell", rackCont));
            }
        }

        var phaseCIngs = new List<SpawnHandle<Item>>();
        foreach (var req in fromScratch.RequiredItems)
        {
            var ingPrefab = req.ItemPrefabs.FirstOrDefault();
            if (ingPrefab == null) { continue; }
            for (int i = 0; i < req.Amount; i++)
            {
                phaseCIngs.Add(SpawnInContainer(ctx, ingPrefab.Identifier.Value, ingContainer));
            }
        }

        if (phaseCFillers.Count > 0 || phaseCIngs.Count > 0)
        {
            yield return GameTestWait.Until(
                () => phaseCFillers.TrueForAll(h => h.IsSpawned) && phaseCIngs.TrueForAll(h => h.IsSpawned),
                5f,
                "Phase C full loader/racks and ingredients spawned");
        }

        ctx.Assert(loaderContainer.Inventory.IsFull(), "Phase C: railgun loader must be full.");
        foreach (var item in Item.ItemList)
        {
            if (item == null || item.Removed || item.Submarine != Submarine.MainSub) { continue; }
            if (!item.HasTag("railgunammocontainer".ToIdentifier())) { continue; }
            var rackCont = item.GetComponent<ItemContainer>();
            if (rackCont?.Inventory != null)
            {
                ctx.Assert(rackCont.Inventory.IsFull(), $"Phase C: railgun shell rack {item.ID} must be full.");
            }
        }

        var prePhaseCIds = Item.ItemList
            .Where(i => i != null && !i.Removed && i.Prefab.Identifier == canisterPrefab.Identifier)
            .Select(i => i.ID)
            .ToHashSet();
        int beforeC = CountStorage("railguncanistershell".ToIdentifier());

        var cfgC = new AutoBuildConfig { Enabled = true };
        cfgC.Entries.Add(new AutoBuildEntry("railguncanistershell", minCount: beforeC + 1)
        {
            PreferredBotCharacterId = CrewHelpers.GetCharacterKey(bot!.Info!)
        });
        AutoBuildRegistry.SetConfig(cfgC);
        ItemIndex.Rebuild();
        UpdateScheduler.Wake(AutoBuildCoordinator.ScanTaskId);

        bool finishedC = false;
        float elapsedC = 0f;
        while (elapsedC < 40f)
        {
            var job = AutoBuildCoordinator.GetJobForBot(bot!.ID);
            if (CountStorage("railguncanistershell".ToIdentifier()) >= beforeC + 1 && job == null)
            {
                finishedC = true;
                break;
            }
            yield return GameTestWait.Seconds(0.25f);
            elapsedC += 0.25f;
        }

        if (!finishedC)
        {
            var activeJob = AutoBuildCoordinator.GetJobForBot(bot!.ID);
            var hai = bot.AIController as HumanAIController;
            string curObj = hai?.ObjectiveManager?.CurrentObjective?.ToString() ?? "null";
            ctx.Info(string.Create(CultureInfo.InvariantCulture, $"DIAG Phase C: botPos={bot.WorldPosition}, curObj={curObj}, jobPhase={activeJob?.Phase}, storageCount={CountStorage("railguncanistershell".ToIdentifier())}, beforeC={beforeC}"));
        }

        ctx.Assert(finishedC, "Phase C: When both loader and all racks are full, crafted railguncanistershell should drop on floor, count as stocked, and finish.");

        var newPhaseCFloor = Item.ItemList
            .Find(i =>
                i != null && !i.Removed &&
                i.Prefab.Identifier == canisterPrefab.Identifier &&
                !prePhaseCIds.Contains(i.ID) &&
                i.ConditionPercentage > 0f &&
                i.Submarine == Submarine.MainSub &&
                i.Container == null &&
                i.ParentInventory == null);
        ctx.Assert(
            newPhaseCFloor != null,
            $"Phase C: Newly crafted railguncanistershell must be on the floor (Container == null, ParentInventory == null). [found={string.Join("; ", Item.ItemList.Where(i => i != null && !i.Removed && i.Prefab.Identifier == canisterPrefab.Identifier && !prePhaseCIds.Contains(i.ID)).Select(i => string.Create(CultureInfo.InvariantCulture, $"{i.ID}({i.ConditionPercentage:0}%)@cont={i.Container?.Name ?? "null"}/parent={i.ParentInventory?.Owner?.ToString() ?? "null"}")))}]");

        var newInLoaderC = loaderContainer.Inventory.AllItems
            .Where(i => i != null && !i.Removed && i.Prefab.Identifier == canisterPrefab.Identifier && !prePhaseCIds.Contains(i.ID))
            .ToList();
        ctx.Assert(newInLoaderC.Count == 0, "Phase C: Newly crafted railguncanistershell must NOT be placed into railgunloadersmall.");
    }

    /// <summary>
    /// Verifies that an unpinned <c>smgmagazine</c> entry prefers the recycle recipe and can
    /// retrieve a 0% empty magazine from an unowned SMG in storage over crafting from scratch.
    /// </summary>
    private static IEnumerable<GameTestWait?> PreferSmgMagazineRecycle(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        PreserveConfig(ctx);

        TrackCreatedItemsForCleanup(ctx, "smgmagazine");
        TrackCreatedItemsForCleanup(ctx, "smg");
        TrackCreatedItemsForCleanup(ctx, "magnesium");
        TrackCreatedItemsForCleanup(ctx, "lead");
        TrackCreatedItemsForCleanup(ctx, "copper");
        TrackCreatedItemsForCleanup(ctx, "steel");

        var fab = FindFabricator(ctx, "smgmagazine");
        var magPrefab = ctx.RequireItemPrefab("smgmagazine");
        GameMain.GameSession!.UnlockRecipe(CharacterTeamType.Team1, "smgmagazine".ToIdentifier(), showNotifications: false);
        AutoBuildHelpers.CollectRecipesForFabricator(magPrefab, fab, checker: null, out var unlocked, out _);
        var recycle = unlocked.Find(AutoBuildHelpers.IsRecycleRecipe);
        var fromScratch = unlocked.Find(r => !AutoBuildHelpers.IsRecycleRecipe(r));
        ctx.Assert(recycle != null, "smgmagazine must expose a recycle fabricator recipe.");
        ctx.Assert(fromScratch != null, "smgmagazine must expose a from-scratch fabricator recipe.");
        ctx.Assert(
            recycle!.RecipeHash != fromScratch!.RecipeHash,
            "Recycle and from-scratch smgmagazine recipes must be distinct.");

        Character? bot = null;
        var getBot = QueueTempCrewBot(ctx, "MagRecycler", fab.Item.WorldPosition, "weapons", 100f);
        yield return GameTestWait.Until(() => (bot = getBot()) != null, 5f, "bot spawned");

        var steelPrefab = ctx.RequireItemPrefab("steel");
        var container = FindAccessibleContainer(ctx, bot!, steelPrefab, fab.Item.WorldPosition, minEmptySlots: 6);
        var smg = SpawnInContainer(ctx, "smg", container);
        yield return GameTestWait.Until(() => smg.IsSpawned, 5f, "unowned smg spawned");

        var smgInv = smg.Value!.OwnInventory;
        if (smgInv != null)
        {
            foreach (var existing in smgInv.AllItems.Where(it => it != null && !it.Removed).ToList())
            {
                Entity.Spawner?.AddEntityToRemoveQueue(existing);
            }
            Entity.Spawner?.Update();
        }

        var spentMag = smgInv != null
            ? ctx.SpawnItem("smgmagazine", smgInv)
            : SpawnInContainer(ctx, "smgmagazine", container);
        var magnesium = SpawnInContainer(ctx, "magnesium", container);
        var lead = SpawnInContainer(ctx, "lead", container);
        var copper = SpawnInContainer(ctx, "copper", container);
        var steel = SpawnInContainer(ctx, "steel", container);
        yield return GameTestWait.Until(
            () => spentMag.IsSpawned && magnesium.IsSpawned && lead.IsSpawned && copper.IsSpawned && steel.IsSpawned,
            5f,
            "smgmagazine recycle + from-scratch ingredients spawned");
        spentMag.Value!.Condition = 0f;
        Item.DeconstructItems.Remove(spentMag.Value);
        ctx.Assert(spentMag.Value.ConditionPercentage <= 0f, "Spent smgmagazine must be at 0% condition.");

        int before = CountStorage("smgmagazine".ToIdentifier());
        var cfg = new AutoBuildConfig { Enabled = true };
        cfg.Entries.Add(new AutoBuildEntry("smgmagazine", minCount: before + 1));
        AutoBuildRegistry.SetConfig(cfg);
        ItemIndex.Rebuild();
        UpdateScheduler.Wake(AutoBuildCoordinator.ScanTaskId);

        yield return GameTestWait.Until(
            () =>
            {
                var job = AutoBuildCoordinator.GetJobForBot(bot!.ID);
                return job != null &&
                       string.Equals(job.PrefabId, "smgmagazine", StringComparison.OrdinalIgnoreCase) &&
                       job.RecipeHash == recycle!.RecipeHash;
            },
            20f,
            "Auto-build job selected the smgmagazine recycle recipe despite from-scratch ingredients");

        var assigned = AutoBuildCoordinator.GetJobForBot(bot!.ID);
        ctx.Assert(
            assigned != null && assigned.RecipeHash != fromScratch.RecipeHash,
            "Assigned job must not use the from-scratch smgmagazine recipe when recycle is available.");
        ctx.Assert(
            assigned!.ReservedIngredientIds.Contains(spentMag.Value.ID),
            "Recycle job must reserve the spent 0% smgmagazine.");
        ctx.Assert(
            assigned.ReservedIngredientIds.Count == 4,
            $"Recycle job must reserve 4 ingredients (propulsion, core, jacket, spent mag), got {assigned.ReservedIngredientIds.Count}.");

        yield return GameTestWait.Until(() => fab.IsActive, 30f, "fabricator started smgmagazine recycle craft");

        var activeRecipe = FabricatorAccess.GetFabricatedItem(fab);
        ctx.Assert(
            activeRecipe != null && activeRecipe.RecipeHash == recycle.RecipeHash,
            "Fabricator must be running the smgmagazine recycle recipe.");

        yield return GameTestWait.Until(
            () => CountStorage("smgmagazine".ToIdentifier()) >= before + 1 ||
                  (fab.OutputContainer?.Inventory.AllItems.Any(i =>
                      i != null && i.Prefab.Identifier == "smgmagazine".ToIdentifier() && i.ConditionPercentage > 0f) ?? false),
            55f,
            "smgmagazine recycle craft produced a usable smgmagazine");
    }

    /// <summary>
    /// Verifies that pinning a specific <see cref="AutoBuildEntry.RecipeHash"/> strictly selects
    /// that recipe variant (from-scratch fuelrod) even when recycle inputs are also available.
    /// </summary>
    private static IEnumerable<GameTestWait?> PinnedRecipeVariant(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        PreserveConfig(ctx);
        TrackCreatedItemsForCleanup(ctx, "fuelrod");
        TrackCreatedItemsForCleanup(ctx, "uranium");
        TrackCreatedItemsForCleanup(ctx, "steel");
        TrackCreatedItemsForCleanup(ctx, "lead");

        var fab = FindFabricator(ctx, "fuelrod");
        var fuelPrefab = ctx.RequireItemPrefab("fuelrod");
        AutoBuildHelpers.CollectRecipesForFabricator(fuelPrefab, fab, checker: null, out var unlocked, out _);
        var recycle = unlocked.Find(AutoBuildHelpers.IsRecycleRecipe);
        var fromScratch = unlocked.Find(r => !AutoBuildHelpers.IsRecycleRecipe(r));
        ctx.Assert(recycle != null, "fuelrod must expose a recycle fabricator recipe.");
        ctx.Assert(fromScratch != null, "fuelrod must expose a from-scratch fabricator recipe.");
        ctx.Assert(
            recycle!.RecipeHash != fromScratch!.RecipeHash,
            "Recycle and from-scratch fuelrod recipes must be distinct.");

        Character? bot = null;
        var getBot = QueueTempCrewBot(ctx, "RodCrafter", fab.Item.WorldPosition, "electrical", 60f);
        yield return GameTestWait.Until(() => (bot = getBot()) != null, 5f, "bot spawned");

        // Both recipes must be satisfiable: recycle (spent rod + uranium) and from-scratch (uranium + steel + lead).
        var container = FindAccessibleContainer(ctx, bot!, fuelPrefab, fab.Item.WorldPosition, minEmptySlots: 5);
        var spent = SpawnInContainer(ctx, "fuelrod", container);
        var uranium = SpawnInContainer(ctx, "uranium", container);
        var steel = SpawnInContainer(ctx, "steel", container);
        var lead = SpawnInContainer(ctx, "lead", container);
        yield return GameTestWait.Until(
            () => spent.IsSpawned && uranium.IsSpawned && steel.IsSpawned && lead.IsSpawned,
            5f,
            "recycle + from-scratch ingredients spawned");
        spent.Value!.Condition = 0f;
        ctx.Assert(spent.Value.ConditionPercentage <= 0f, "Spent fuelrod must be at 0% condition.");

        int before = CountStorage("fuelrod".ToIdentifier());
        var cfg = new AutoBuildConfig { Enabled = true };
        cfg.Entries.Add(new AutoBuildEntry("fuelrod", minCount: before + 1, recipeHash: fromScratch.RecipeHash));
        AutoBuildRegistry.SetConfig(cfg);
        ItemIndex.Rebuild();
        UpdateScheduler.Wake(AutoBuildCoordinator.ScanTaskId);

        yield return GameTestWait.Until(
            () =>
            {
                var job = AutoBuildCoordinator.GetJobForBot(bot!.ID);
                return job != null &&
                       string.Equals(job.PrefabId, "fuelrod", StringComparison.OrdinalIgnoreCase) &&
                       job.RecipeHash == fromScratch.RecipeHash;
            },
            20f,
            "Auto-build job selected the pinned from-scratch fuelrod recipe despite recycle inputs");

        var assigned = AutoBuildCoordinator.GetJobForBot(bot!.ID);
        ctx.Assert(
            assigned != null && assigned.RecipeHash != recycle.RecipeHash,
            "Assigned job must not override pinned RecipeHash with the recycle recipe.");
        ctx.Assert(
            !assigned!.ReservedIngredientIds.Contains(spent.Value.ID),
            "Pinned from-scratch job must not reserve the spent fuelrod.");

        yield return GameTestWait.Until(() => fab.IsActive, 30f, "fabricator started pinned from-scratch craft");

        var activeRecipe = FabricatorAccess.GetFabricatedItem(fab);
        ctx.Assert(
            activeRecipe != null && activeRecipe.RecipeHash == fromScratch.RecipeHash,
            "Fabricator must be running the pinned from-scratch recipe.");

        yield return GameTestWait.Until(
            () => CountStorage("fuelrod".ToIdentifier()) >= before + 1 ||
                  (fab.OutputContainer?.Inventory.AllItems.Any(i =>
                      i != null && i.Prefab.Identifier == "fuelrod".ToIdentifier()) ?? false),
            35f,
            "pinned from-scratch craft produced a usable fuelrod");
    }

    /// <summary>
    /// Reproduces wrong-bot fabrication: a free low-electrical gunner on an idle turret must not
    /// craft fuel rods while a higher-electrical engineer is available (or while that engineer is busy).
    /// </summary>
    private static IEnumerable<GameTestWait?> BestBotNotGunner(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        PreserveConfig(ctx);
        TrackCreatedItemsForCleanup(ctx, "fuelrod");

        var fab = FindFabricator(ctx, "fuelrod");
        Character? engineer = null;
        var getEngineer = QueueTempCrewBot(ctx, "FuelEngineer", fab.Item.WorldPosition, "electrical", 100f);
        Character? gunner = null;
        var getGunner = QueueTempCrewBot(ctx, "FuelGunner", fab.Item.WorldPosition, "weapons", 100f);
        yield return GameTestWait.Until(
            () => (engineer = getEngineer()) != null && (gunner = getGunner()) != null,
            8f,
            "engineer and gunner spawned");

        var eng = engineer!;
        var gun = gunner!;
        gun.Info?.SetSkillLevel("electrical".ToIdentifier(), 15f);

        var turretItem = Item.ItemList.Find(i =>
            !i.Removed && i.Submarine == Submarine.MainSub && i.GetComponent<Turret>() != null);
        ctx.Assert(turretItem != null, "No onboard turret found for gunner idle order.");
        var turretComp = turretItem!.GetComponent<Turret>()!;
        var orderPrefab = OrderPrefab.Prefabs["operateweapons".ToIdentifier()];
        gun.SetOrder(new Order(orderPrefab, turretItem, turretComp).WithManualPriority(1), isNewOrder: true, speak: false);

        var steelPrefab = ctx.RequireItemPrefab("steel");
        var container = FindAccessibleContainer(ctx, eng, steelPrefab, fab.Item.WorldPosition, minEmptySlots: 6);
        var spawnedIngs = SpawnIngredientsForRecipe(ctx, fab, "fuelrod", container);
        yield return GameTestWait.Until(() => spawnedIngs.TrueForAll(h => h.IsSpawned), 5f, "fuelrod ingredients spawned");

        int before = CountStorage("fuelrod".ToIdentifier());
        var cfg = new AutoBuildConfig { Enabled = true };
        cfg.Entries.Add(new AutoBuildEntry("fuelrod", minCount: before + 1));
        AutoBuildRegistry.SetConfig(cfg);
        ItemIndex.Rebuild();
        UpdateScheduler.Wake(AutoBuildCoordinator.ThreatTaskId);
        UpdateScheduler.Wake(AutoBuildCoordinator.ScanTaskId);

        yield return GameTestWait.Until(
            () => (eng.AIController as HumanAIController)?.ObjectiveManager.CurrentObjective is AutoBuildObjective,
            25f,
            "high-electrical engineer took AutoBuildObjective for fuelrod");

        ctx.Assert(
            (gun.AIController as HumanAIController)?.ObjectiveManager.CurrentObjective is not AutoBuildObjective,
            "Low-electrical gunner must not take AutoBuildObjective while a better engineer is free.");

        yield return GameTestWait.Until(() => fab.IsActive, 25f, "fabricator started by engineer");

        var fabUser = FabricatorAccess.GetUser(fab);
        var engineerJob = AutoBuildCoordinator.GetJobForBot(eng.ID);
        ctx.Assert(
            (engineerJob != null &&
             string.Equals(engineerJob.PrefabId, "fuelrod", StringComparison.OrdinalIgnoreCase)) ||
            fabUser == eng,
            "Fuelrod fabrication must be assigned to / started by the engineer, not the gunner.");
        ctx.Assert(fabUser != gun, "Gunner must not be the fabricator user for fuelrod.");
        ctx.Assert(
            AutoBuildCoordinator.GetJobForBot(gun.ID) == null,
            "Gunner must not hold an AutoBuild job while the engineer is crafting.");

        // Engineer becomes busy with a higher-priority order: gunner must still not steal the next craft.
        if (engineerJob != null)
        {
            AutoBuildCoordinator.CancelJob(engineerJob.Id, cancelFabricatorIfActive: true);
        }
        else
        {
            FabricatorAccess.CancelFabricating(fab, eng);
        }

        var repairOrder = OrderPrefab.Prefabs["fixleaks".ToIdentifier()];
        ctx.Assert(repairOrder != null, "fixleaks order prefab missing.");
        eng.SetOrder(
            new Order(repairOrder!, Identifier.Empty, target: null, orderGiver: null)
                .WithManualPriority(CharacterInfo.HighestManualOrderPriority),
            isNewOrder: true,
            speak: false);

        int after = CountStorage("fuelrod".ToIdentifier());
        var cfgWait = new AutoBuildConfig { Enabled = true };
        cfgWait.Entries.Add(new AutoBuildEntry("fuelrod", minCount: after + 1));
        AutoBuildRegistry.SetConfig(cfgWait);
        var moreIngs = SpawnIngredientsForRecipe(ctx, fab, "fuelrod", container);
        yield return GameTestWait.Until(() => moreIngs.TrueForAll(h => h.IsSpawned), 5f, "second batch ingredients spawned");
        ItemIndex.Rebuild();
        UpdateScheduler.Wake(AutoBuildCoordinator.ScanTaskId);

        yield return GameTestWait.Seconds(4f);
        ctx.Assert(
            (gun.AIController as HumanAIController)?.ObjectiveManager.CurrentObjective is not AutoBuildObjective,
            "Gunner must not fabricate while the better engineer is busy (should wait).");
        ctx.Assert(
            AutoBuildCoordinator.GetJobForBot(gun.ID) == null,
            "Gunner must not receive an AutoBuild job while waiting for the busy engineer.");
        ctx.Assert(
            FabricatorAccess.GetUser(fab) != gun,
            "Fabricator must not be started by the gunner while waiting for the busy engineer.");
    }

    /// <summary>
    /// Per-item preferred bot overrides best-builder ranking for Build/Q+.
    /// Pinning a weak gunner must assign that gunner even when a stronger engineer is free;
    /// clearing the pin restores Auto (engineer) selection.
    /// </summary>
    private static IEnumerable<GameTestWait?> PreferredBotPin(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        PreserveConfig(ctx);
        TrackCreatedItemsForCleanup(ctx, "fuelrod");

        var fab = FindFabricator(ctx, "fuelrod");
        Character? engineer = null;
        var getEngineer = QueueTempCrewBot(ctx, "PinEngineer", fab.Item.WorldPosition, "electrical", 100f);
        Character? gunner = null;
        var getGunner = QueueTempCrewBot(ctx, "PinGunner", fab.Item.WorldPosition, "weapons", 100f);
        yield return GameTestWait.Until(
            () => (engineer = getEngineer()) != null && (gunner = getGunner()) != null,
            8f,
            "engineer and gunner spawned");

        var eng = engineer!;
        var gun = gunner!;
        gun.Info?.SetSkillLevel("electrical".ToIdentifier(), 15f);
        ctx.Assert(gun.Info != null, "Gunner has no CharacterInfo for preferred-bot pin.");
        int gunKey = CrewHelpers.GetCharacterKey(gun.Info!);

        var steelPrefab = ctx.RequireItemPrefab("steel");
        var container = FindAccessibleContainer(ctx, eng, steelPrefab, fab.Item.WorldPosition, minEmptySlots: 8);
        var spawnedIngs = SpawnIngredientsForRecipe(ctx, fab, "fuelrod", container);
        yield return GameTestWait.Until(() => spawnedIngs.TrueForAll(h => h.IsSpawned), 5f, "fuelrod ingredients spawned");

        int before = CountStorage("fuelrod".ToIdentifier());
        var pinnedCfg = new AutoBuildConfig { Enabled = true };
        pinnedCfg.Entries.Add(new AutoBuildEntry(
            "fuelrod",
            minCount: before + 1,
            preferredBotCharacterId: gunKey));
        AutoBuildRegistry.SetConfig(pinnedCfg);
        ItemIndex.Rebuild();
        UpdateScheduler.Wake(AutoBuildCoordinator.ThreatTaskId);
        UpdateScheduler.Wake(AutoBuildCoordinator.ScanTaskId);

        yield return GameTestWait.Until(
            () => (gun.AIController as HumanAIController)?.ObjectiveManager.CurrentObjective is AutoBuildObjective,
            25f,
            "pinned gunner took AutoBuildObjective for fuelrod");

        ctx.Assert(
            (eng.AIController as HumanAIController)?.ObjectiveManager.CurrentObjective is not AutoBuildObjective,
            "Stronger engineer must not take AutoBuildObjective when the gunner is pinned for this item.");

        yield return GameTestWait.Until(() => fab.IsActive, 25f, "fabricator started by pinned gunner");

        var fabUser = FabricatorAccess.GetUser(fab);
        var gunnerJob = AutoBuildCoordinator.GetJobForBot(gun.ID);
        ctx.Assert(
            (gunnerJob != null &&
             string.Equals(gunnerJob.PrefabId, "fuelrod", StringComparison.OrdinalIgnoreCase)) ||
            fabUser == gun,
            "Fuelrod fabrication must be assigned to / started by the pinned gunner.");
        ctx.Assert(fabUser != eng, "Engineer must not be the fabricator user while the gunner is pinned.");
        ctx.Assert(
            AutoBuildCoordinator.GetJobForBot(eng.ID) == null,
            "Engineer must not hold an AutoBuild job while the gunner is pinned.");

        if (gunnerJob != null)
        {
            AutoBuildCoordinator.CancelJob(gunnerJob.Id, cancelFabricatorIfActive: true);
        }
        else
        {
            FabricatorAccess.CancelFabricating(fab, gun);
        }

        // Clear the pin: Auto should prefer the stronger engineer again.
        int afterPin = CountStorage("fuelrod".ToIdentifier());
        var autoCfg = new AutoBuildConfig { Enabled = true };
        autoCfg.Entries.Add(new AutoBuildEntry("fuelrod", minCount: afterPin + 1));
        AutoBuildRegistry.SetConfig(autoCfg);
        var moreIngs = SpawnIngredientsForRecipe(ctx, fab, "fuelrod", container);
        yield return GameTestWait.Until(() => moreIngs.TrueForAll(h => h.IsSpawned), 5f, "second batch ingredients spawned");
        ItemIndex.Rebuild();
        UpdateScheduler.Wake(AutoBuildCoordinator.ScanTaskId);

        yield return GameTestWait.Until(
            () => (eng.AIController as HumanAIController)?.ObjectiveManager.CurrentObjective is AutoBuildObjective,
            25f,
            "after clearing pin, engineer took AutoBuildObjective");

        ctx.Assert(
            (gun.AIController as HumanAIController)?.ObjectiveManager.CurrentObjective is not AutoBuildObjective,
            "Gunner must not keep AutoBuildObjective after the pin is cleared to Auto.");
        ctx.Assert(
            AutoBuildCoordinator.GetJobForBot(gun.ID) == null,
            "Gunner must not hold an AutoBuild job after the pin is cleared to Auto.");
    }

    private static IEnumerable<GameTestWait?> BestBotIneligibilityGrace(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        PreserveConfig(ctx);
        TrackCreatedItemsForCleanup(ctx, "fuelrod");
        AutoBuildSettings.SetBestBotIneligibilityGraceSecondsForTesting(60f);

        var fab = FindFabricator(ctx, "fuelrod");
        Character? engineer = null;
        var getEngineer = QueueTempCrewBot(ctx, "GraceEngineer", fab.Item.WorldPosition, "electrical", 100f);
        Character? gunner = null;
        var getGunner = QueueTempCrewBot(ctx, "GraceGunner", fab.Item.WorldPosition, "weapons", 100f);
        yield return GameTestWait.Until(
            () => (engineer = getEngineer()) != null && (gunner = getGunner()) != null,
            8f,
            "engineer and gunner spawned");

        var eng = engineer!;
        var gun = gunner!;
        gun.Info?.SetSkillLevel("electrical".ToIdentifier(), 15f);

        var steelPrefab = ctx.RequireItemPrefab("steel");
        var container = FindAccessibleContainer(ctx, eng, steelPrefab, fab.Item.WorldPosition, minEmptySlots: 6);
        var spawnedIngs = SpawnIngredientsForRecipe(ctx, fab, "fuelrod", container);
        yield return GameTestWait.Until(() => spawnedIngs.TrueForAll(h => h.IsSpawned), 5f, "ingredients spawned");

        // Force the absolute-best engineer off the allowed sub so only the gunner remains eligible.
        eng.Submarine = null;

        int before = CountStorage("fuelrod".ToIdentifier());
        var cfg = new AutoBuildConfig { Enabled = true };
        cfg.Entries.Add(new AutoBuildEntry("fuelrod", minCount: before + 1));
        AutoBuildRegistry.SetConfig(cfg);
        ItemIndex.Rebuild();
        UpdateScheduler.Wake(AutoBuildCoordinator.ScanTaskId);

        yield return GameTestWait.Seconds(3f);
        ctx.Assert(
            AutoBuildCoordinator.GetJobForBot(gun.ID) == null,
            "Gunner must not receive a Build job while the better engineer is within the ineligibility grace.");
        ctx.Assert(
            (gun.AIController as HumanAIController)?.ObjectiveManager.CurrentObjective is not AutoBuildObjective,
            "Gunner must not take AutoBuildObjective during best-bot grace wait.");
        ctx.Assert(!fab.IsActive || FabricatorAccess.GetUser(fab) != gun,
            "Fabricator must not be started by the gunner during best-bot grace wait.");
    }

    /// <summary>
    /// Background loadout (priority 20) used to look like "not busy" while permanently blocking
    /// the best builder. The engineer must craft anyway; gear up must still wait with no gunner fallback.
    /// </summary>
    private static IEnumerable<GameTestWait?> PreemptLoadoutBackground(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        PreserveConfig(ctx);
        TrackCreatedItemsForCleanup(ctx, "fuelrod");
        TrackCreatedItemsForCleanup(ctx, "clownmask");

        AutoBuildRegistry.SetConfig(new AutoBuildConfig { Enabled = false });
        AutoBuildCoordinator.OnScan();

        var fab = FindFabricator(ctx, "fuelrod");
        Character? engineer = null;
        var getEngineer = QueueTempCrewBot(ctx, "LoadoutEngineer", fab.Item.WorldPosition, "electrical", 100f);
        Character? gunner = null;
        var getGunner = QueueTempCrewBot(ctx, "LoadoutGunner", fab.Item.WorldPosition, "weapons", 100f);
        yield return GameTestWait.Until(
            () => (engineer = getEngineer()) != null && (gunner = getGunner()) != null,
            8f,
            "engineer and gunner spawned");

        var eng = engineer!;
        var gun = gunner!;
        gun.Info?.SetSkillLevel("electrical".ToIdentifier(), 15f);
        ctx.Assert(eng.Info != null, "Engineer has no CharacterInfo for loadout assignment.");

        var maskPrefab = ctx.RequireItemPrefab("clownmask");
        var steelPrefab = ctx.RequireItemPrefab("steel");
        var ingredientCabinets = FindAccessibleContainers(ctx, eng, steelPrefab, minEmptySlots: 6);
        var maskCabinets = FindAccessibleContainers(ctx, eng, maskPrefab, minEmptySlots: 1);
        var nearest = ingredientCabinets
            .OrderBy(c => Vector2.DistanceSquared(c.Item.WorldPosition, fab.Item.WorldPosition))
            .First();
        var farthest = maskCabinets
            .OrderByDescending(c => Vector2.DistanceSquared(c.Item.WorldPosition, eng.WorldPosition))
            .FirstOrDefault(c => c != nearest) ?? maskCabinets[0];

        var mask = ctx.SpawnItem("clownmask", farthest.Inventory);
        var spawnedIngs = SpawnIngredientsForRecipe(ctx, fab, "fuelrod", nearest);
        yield return GameTestWait.Until(
            () => mask.IsSpawned && spawnedIngs.TrueForAll(h => h.IsSpawned),
            5f,
            "loadout target and fuelrod ingredients spawned");

        const string testId = "__gametest_autobuild_loadout_preempt";
        int charId = CrewHelpers.GetCharacterKey(eng.Info!);
        ctx.OnCleanup(() =>
        {
            LoadoutAssignments.SetAssigned(charId, testId, assign: false);
            LoadoutRegistry.Delete(testId, save: false);
        });

        var preset = new Core.Loadout.Loadout(testId, "AutoBuild Preempt");
        preset.SetSlot(Core.Loadout.LoadoutSlot.Headgear, "clownmask");
        LoadoutRegistry.Upsert(preset, save: false);
        LoadoutAssignments.SetAssigned(charId, testId, assign: true);
        ItemIndex.Rebuild();

        yield return GameTestWait.Until(() =>
        {
            LoadoutCoordinator.EvaluateBot(eng, isGearUp: false);
            if (eng.AIController is not HumanAIController hai) { return false; }
            hai.ObjectiveManager.SortObjectives();
            return hai.ObjectiveManager.CurrentObjective is LoadoutObjective loadout &&
                   loadout.Priority >= LoadoutObjective.BackgroundPriority - 0.1f;
        }, 8f, "engineer is on background loadout before Auto-build");

        int before = CountStorage("fuelrod".ToIdentifier());
        var cfg = new AutoBuildConfig { Enabled = true };
        cfg.Entries.Add(new AutoBuildEntry("fuelrod", minCount: before + 1));
        AutoBuildRegistry.SetConfig(cfg);
        ItemIndex.Rebuild();
        AutoBuildCoordinator.OnScan();

        ctx.Assert(
            eng.AIController is HumanAIController engHai &&
            engHai.ObjectiveManager.CurrentObjective is AutoBuildObjective,
            "Engineer on background loadout must take AutoBuildObjective.");
        var stillLoadout = (eng.AIController as HumanAIController)!.ObjectiveManager.GetObjective<LoadoutObjective>();
        ctx.Assert(stillLoadout != null, "Loadout objective disappeared when Auto-build started.");
        ctx.Assert(
            stillLoadout!.CalculatePriority() >= LoadoutObjective.BackgroundPriority - 0.1f,
            "Loadout background must still be pending while Auto-build runs.");
        ctx.Assert(
            AutoBuildCoordinator.GetJobForBot(gun.ID) == null &&
            (gun.AIController as HumanAIController)?.ObjectiveManager.CurrentObjective is not AutoBuildObjective,
            "Gunner must not craft while the better engineer is free enough to preempt loadout.");

        yield return GameTestWait.Until(() => fab.IsActive && FabricatorAccess.GetUser(fab) == eng, 40f,
            "fabricator started by the loadout-preempting engineer");

        LoadoutCoordinator.EvaluateBot(eng, isGearUp: false);
        var gearObj = (eng.AIController as HumanAIController)!.ObjectiveManager.GetObjective<LoadoutObjective>();
        ctx.Assert(gearObj != null, "Loadout objective missing before the gear-up wait check.");
        gearObj!.IsGearUp = true;
        ctx.Assert(
            gearObj.CalculatePriority() >= AIObjectiveManager.LowestOrderPriority - 0.1f,
            "Gear up must outrank Auto-build.");

        var engineerJob = AutoBuildCoordinator.GetJobForBot(eng.ID);
        if (engineerJob != null)
        {
            AutoBuildCoordinator.CancelJob(engineerJob.Id, cancelFabricatorIfActive: true);
        }
        else
        {
            FabricatorAccess.CancelFabricating(fab, eng);
        }

        (eng.AIController as HumanAIController)!.ObjectiveManager.SortObjectives();
        ctx.Assert(!fab.IsActive, "Fabricator should be idle before the gear-up rescan.");
        ctx.Assert(
            (eng.AIController as HumanAIController)!.ObjectiveManager.CurrentObjective is LoadoutObjective,
            "Gear up must become the current objective.");
        AutoBuildCoordinator.OnScan();
        ctx.Assert(AutoBuildCoordinator.GetJobForBot(eng.ID) == null,
            "Engineer on gear up must not be given another Auto-build job.");
        ctx.Assert(AutoBuildCoordinator.GetJobForBot(gun.ID) == null,
            "Gunner must not receive the craft while the better engineer is on gear up.");
        ctx.Assert(
            (gun.AIController as HumanAIController)?.ObjectiveManager.CurrentObjective is not AutoBuildObjective,
            "Gunner must not take AutoBuildObjective while waiting for a gearing-up engineer.");
    }

    private static IEnumerable<GameTestWait?> QualityReplaceAndRetryCap(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        PreserveConfig(ctx);
        TrackCreatedItemsForCleanup(ctx, "weldingtool");
        TrackCreatedItemsForCleanup(ctx, "steel");
        TrackCreatedItemsForCleanup(ctx, "plastic");

        var fab = FindFabricator(ctx, "weldingtool");
        var decon = FindNormalDeconstructor(ctx);
        Character? bot = null;
        var getBot = QueueTempCrewBot(ctx, "MasterCrafter", fab.Item.WorldPosition, "mechanical", 100f);
        yield return GameTestWait.Until(() => (bot = getBot()) != null, 5f, "master crafter spawned");

        var toolPrefab = ctx.RequireItemPrefab("weldingtool");
        var container = FindAccessibleContainer(ctx, bot!, toolPrefab, fab.Item.WorldPosition, minEmptySlots: 5);

        var q0Tool = SpawnInContainer(ctx, "weldingtool", container, quality: 0, condition: 50f);
        var spawnedIngs = SpawnIngredientsForRecipe(ctx, fab, "weldingtool", container!);
        yield return GameTestWait.Until(() => q0Tool.IsSpawned && spawnedIngs.TrueForAll(h => h.IsSpawned), 5f, "items spawned");

        int existingCount = CountStorage("weldingtool".ToIdentifier());
        var cfg = new AutoBuildConfig { Enabled = true, QualityThresholdPercent = 50 };
        cfg.Entries.Add(new AutoBuildEntry("weldingtool", minCount: existingCount, maxCount: null, includeEquipped: false, replaceLowerQuality: true));
        AutoBuildRegistry.SetConfig(cfg);
        ItemIndex.Rebuild();
        UpdateScheduler.Wake(AutoBuildCoordinator.ScanTaskId);

        yield return GameTestWait.Until(
            () => q0Tool.Value!.Removed || (decon.IsActive && decon.InputContainer.Inventory.Contains(q0Tool.Value)),
            55f,
            "Q0 tool upgraded and sent to deconstructor");

        var allowedSubs = SubmarineHelpers.GetAllowedSubmarines();
        ctx.Assert(
            Item.ItemList.Exists(i => !i.Removed &&
                                   i.Prefab.Identifier == "weldingtool" &&
                                   i.Quality > 0 &&
                                   AutoBuildHelpers.IsAllowedStorageItem(i, allowedSubs)),
            "Expected at least one upgraded (Quality > 0) weldingtool in storage.");

        for (int i = 0; i < 5; i++)
        {
            AutoBuildCoordinator.RetryTracker.RecordFailure(9999, 123, Timing.TotalTimeUnpaused);
        }
        ctx.Assert(
            AutoBuildCoordinator.RetryTracker.IsOnCooldown(9999, 123, Timing.TotalTimeUnpaused, out _),
            "RetryTracker did not enter cooldown after 5 failures.");
    }

    private static IEnumerable<GameTestWait?> FullFabricatorSpaceAndPlayerSelection(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        PreserveConfig(ctx);
        TrackCreatedItemsForCleanup(ctx, "weldingtool");

        var fab = FindFabricator(ctx, "weldingtool");
        Character? bot = null;
        var getBot = QueueTempCrewBot(ctx, "SpaceBuilder", fab.Item.WorldPosition, "mechanical", 100f);
        yield return GameTestWait.Until(() => (bot = getBot()) != null, 5f, "bot spawned");

        var steelPrefab = ctx.RequireItemPrefab("steel");
        var container = FindAccessibleContainer(ctx, bot!, steelPrefab, fab.Item.WorldPosition, minEmptySlots: 4);

        var junkRefs = new List<SpawnHandle<Item>>();
        int cap = fab.InputContainer.Capacity;
        for (int i = 0; i < cap; i++)
        {
            junkRefs.Add(SpawnInContainer(ctx, "wrench", fab.InputContainer));
        }
        var spawnedIngs = SpawnIngredientsForRecipe(ctx, fab, "weldingtool", container!);
        yield return GameTestWait.Until(() => junkRefs.TrueForAll(j => j.IsSpawned) && spawnedIngs.TrueForAll(h => h.IsSpawned), 5f, "junk and ingredients spawned");

        int before = CountStorage("weldingtool".ToIdentifier());
        var cfg = new AutoBuildConfig { Enabled = true };
        cfg.Entries.Add(new AutoBuildEntry("weldingtool", minCount: before + 1));
        AutoBuildRegistry.SetConfig(cfg);
        ItemIndex.Rebuild();
        UpdateScheduler.Wake(AutoBuildCoordinator.ScanTaskId);

        yield return GameTestWait.Until(
            () => CountStorage("weldingtool".ToIdentifier()) >= before + 1,
            45f,
            "bot cleared junk from fabricator and crafted weldingtool");
    }

    private static IEnumerable<GameTestWait?> MachineBusyAndCheckerFallback(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        PreserveConfig(ctx);
        TrackCreatedItemsForCleanup(ctx, "weldingtool");

        var fab = FindFabricator(ctx, "weldingtool");
        var decons = AutoBuildHelpers.FindOnboardNormalDeconstructors(SubmarineHelpers.GetAllowedSubmarines());
        ctx.Assert(decons.Count > 0, "No onboard normal deconstructor found.");
        var decon = decons[0];

        Character? bot1 = null;
        Character? bot2 = null;
        var getBot1 = QueueTempCrewBot(ctx, "UnreachableCheckerBot", fab.Item.WorldPosition, "mechanical", 100f);
        var getBot2 = QueueTempCrewBot(ctx, "FallbackBuilderBot", fab.Item.WorldPosition, "mechanical", 90f);
        yield return GameTestWait.Until(() => (bot1 = getBot1()) != null && (bot2 = getBot2()) != null, 5f, "bots spawned");

        var steelPrefab = ctx.RequireItemPrefab("steel");
        var container = FindAccessibleContainer(ctx, bot2!, steelPrefab, fab.Item.WorldPosition, minEmptySlots: 6);
        var spawnedIngs = SpawnIngredientsForRecipe(ctx, fab, "weldingtool", container!);
        var extraWrench = SpawnInContainer(ctx, "wrench", container);
        yield return GameTestWait.Until(() => spawnedIngs.TrueForAll(h => h.IsSpawned) && extraWrench.IsSpawned, 5f, "items spawned");

        // Part A: Reserved machines must report FabricatorBusy / DeconstructorBusy, never NoFabricator / NoDeconstructor.
        var fakeFabJobId = Guid.NewGuid();
        var fakeDeconJobId = Guid.NewGuid();
        ctx.OnCleanup(() =>
        {
            AutoBuildCoordinator.Reservations.ReleaseJob(fakeFabJobId);
            AutoBuildCoordinator.Reservations.ReleaseJob(fakeDeconJobId);
        });
        ctx.Assert(AutoBuildCoordinator.Reservations.TryReserveMachine(fab.Item.ID, fakeFabJobId, botId: null, Timing.TotalTimeUnpaused),
            "Failed to reserve fabricator for busy test.");
        ctx.Assert(AutoBuildCoordinator.Reservations.TryReserveMachine(decon.Item.ID, fakeDeconJobId, botId: null, Timing.TotalTimeUnpaused),
            "Failed to reserve deconstructor for busy test.");

        int beforeTools = CountStorage("weldingtool".ToIdentifier());
        int wrenchCount = CountStorage("wrench".ToIdentifier());
        var cfg = new AutoBuildConfig { Enabled = true };
        cfg.Entries.Add(new AutoBuildEntry("weldingtool", minCount: beforeTools + 1));
        cfg.Entries.Add(new AutoBuildEntry("wrench", minCount: 0, maxCount: Math.Max(0, wrenchCount - 1)));
        AutoBuildRegistry.SetConfig(cfg);
        ItemIndex.Rebuild();
        UpdateScheduler.Wake(AutoBuildCoordinator.ScanTaskId);

        yield return GameTestWait.Until(() =>
        {
            var statuses = AutoBuildNetworking.GetLatestStatuses();
            var toolStatus = statuses.FirstOrDefault(s => s.PrefabId == "weldingtool");
            var wrenchStatus = statuses.FirstOrDefault(s => s.PrefabId == "wrench");
            return toolStatus?.Status == AutoBuildStatusCode.FabricatorBusy &&
                   wrenchStatus?.Status == AutoBuildStatusCode.DeconstructorBusy;
        }, 10f, "busy fabricator and deconstructor report FabricatorBusy and DeconstructorBusy");

        // Part B: Release machines, mark every other eligible bot except bot2 unreachable for fab,
        // and verify bot2 still crafts weldingtool instead of reporting NoFabricator.
        AutoBuildCoordinator.Reservations.ReleaseJob(fakeFabJobId);
        AutoBuildCoordinator.Reservations.ReleaseJob(fakeDeconJobId);

        foreach (var c in Character.CharacterList)
        {
            if (c != null && !c.Removed && c.IsBot && c != bot2)
            {
                AutoBuildCoordinator.MarkEntityUnreachableForBot(c.ID, fab.Item.ID, Timing.TotalTimeUnpaused);
            }
        }

        cfg.Entries.RemoveAt(1);
        AutoBuildRegistry.SetConfig(cfg);
        UpdateScheduler.Wake(AutoBuildCoordinator.ScanTaskId);

        yield return GameTestWait.Until(
            () => CountStorage("weldingtool".ToIdentifier()) >= beforeTools + 1,
            45f,
            "fallback eligible bot crafted weldingtool despite other bots having fabricator unreachable");
    }

    private static IEnumerable<GameTestWait?> FabricatorFullInputAndOutputClear(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        PreserveConfig(ctx);
        TrackCreatedItemsForCleanup(ctx, "sonarbeacon");

        var fab = FindFabricator(ctx, "sonarbeacon");
        Character? bot = null;
        var getBot = QueueTempCrewBot(ctx, "FullInOutBuilder", fab.Item.WorldPosition, "electrical", 100f);
        yield return GameTestWait.Until(() => (bot = getBot()) != null, 5f, "bot spawned");

        var tempCab = ctx.SpawnItem("steelcabinet", fab.Item.WorldPosition);
        yield return GameTestWait.Until(() => tempCab.IsSpawned, 5f, "temp steelcabinet spawned");
        var container = tempCab.Value!.GetComponent<ItemContainer>();
        ctx.Assert(container != null, "Temp steelcabinet missing ItemContainer.");

        string[] distinctInputJunk = ["crowbar", "divingknife", "flashlight", "handcuffs", "stunbaton", "divingmask", "wrench", "screwdriver"];
        var inputJunkRefs = new List<SpawnHandle<Item>>();
        int inputSlots = CountFreeSlots(fab.InputContainer.Inventory);
        for (int i = 0; i < inputSlots; i++)
        {
            inputJunkRefs.Add(SpawnInContainer(ctx, distinctInputJunk[i % distinctInputJunk.Length], fab.InputContainer));
        }

        var outputJunkRefs = new List<SpawnHandle<Item>>();
        int outputSlots = CountFreeSlots(fab.OutputContainer.Inventory);
        for (int i = 0; i < outputSlots; i++)
        {
            outputJunkRefs.Add(SpawnInContainer(ctx, "divingmask", fab.OutputContainer));
        }

        var spawnedIngs = SpawnIngredientsForRecipe(ctx, fab, "sonarbeacon", container!);
        yield return GameTestWait.Until(
            () => inputJunkRefs.TrueForAll(j => j.IsSpawned) &&
                  outputJunkRefs.TrueForAll(j => j.IsSpawned) &&
                  spawnedIngs.TrueForAll(h => h.IsSpawned),
            5f,
            "input/output junk and ingredients spawned");

        ctx.Assert(fab.InputContainer.Inventory.IsFull(takeStacksIntoAccount: false), "Fabricator InputContainer should be full.");
        ctx.Assert(fab.OutputContainer.Inventory.IsFull(takeStacksIntoAccount: false), "Fabricator OutputContainer should be full.");

        var inputItemsBefore = fab.InputContainer.Inventory.AllItemsMod.Where(i => i != null && !i.Removed).ToList();
        var outputItemsBefore = fab.OutputContainer.Inventory.AllItemsMod.Where(i => i != null && !i.Removed).ToList();
        ctx.Assert(inputItemsBefore.Count > 0, "Expected non-empty InputContainer.");
        ctx.Assert(outputItemsBefore.Count > 0, "Expected non-empty OutputContainer.");

        // Reserve any existing items in linked cabinets so Auto-build must haul ingredients from the
        // unlinked temp cabinet into fab.InputContainer (exercising InputContainer clearing).
        var linkedReserveJobId = Guid.NewGuid();
        ctx.OnCleanup(() => AutoBuildCoordinator.Reservations.ReleaseJob(linkedReserveJobId));
        foreach (var linkedEntity in fab.Item.linkedTo)
        {
            if (linkedEntity is Item linkedItem)
            {
                var linkedInv = linkedItem.GetComponent<ItemContainer>()?.Inventory;
                if (linkedInv != null)
                {
                    foreach (var existing in linkedInv.AllItemsMod)
                    {
                        if (existing != null && !existing.Removed)
                        {
                            AutoBuildCoordinator.Reservations.TryReserveItem(
                                existing.ID, linkedReserveJobId, botId: null, Timing.TotalTimeUnpaused);
                        }
                    }
                }
            }
        }

        int before = CountStorage("sonarbeacon".ToIdentifier());
        var cfg = new AutoBuildConfig { Enabled = true };
        cfg.Entries.Add(new AutoBuildEntry("sonarbeacon", minCount: before + 1));
        AutoBuildRegistry.SetConfig(cfg);
        ItemIndex.Rebuild();
        UpdateScheduler.Wake(AutoBuildCoordinator.ScanTaskId);

        yield return GameTestWait.Until(
            () => CountStorage("sonarbeacon".ToIdentifier()) >= before + 1,
            45f,
            "bot dumped blocking input & output items and crafted sonarbeacon");

        ctx.Assert(spawnedIngs.Exists(h => h.Value != null && h.Value.Removed),
            "Expected spawned ingredients to be consumed by fabrication.");

        ctx.Assert(inputItemsBefore.Exists(i => i.Removed || i.Container != fab.InputContainer.Item),
            "Expected at least one blocking input item to be removed from fabricator InputContainer.");
        ctx.Assert(outputItemsBefore.Exists(i => i.Removed || i.Container != fab.OutputContainer.Item),
            "Expected at least one blocking output item to be removed from fabricator OutputContainer.");
    }

    /// <summary>
    /// Manual Operate Reactor (Power up, AutoTemp off) on an already-powered reactor must not
    /// pin the best builder on Waiting — Auto-build preempts like an idle safe turret.
    /// </summary>
    private static IEnumerable<GameTestWait?> PreemptReactorOperate(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        PreserveConfig(ctx);
        TrackCreatedItemsForCleanup(ctx, "fuelrod");

        var fab = FindFabricator(ctx, "fuelrod");
        var reactorItem = Item.ItemList.Find(i =>
            !i.Removed && i.Submarine == Submarine.MainSub && i.GetComponent<Reactor>() != null);
        ctx.Assert(reactorItem != null, "No onboard reactor found.");
        var reactor = reactorItem!.GetComponent<Reactor>()!;
        reactor.PowerOn = true;
        reactor.AutoTemp = false;

        Character? engineer = null;
        var getEngineer = QueueTempCrewBot(ctx, "ReactorEngineer", fab.Item.WorldPosition, "electrical", 100f);
        Character? gunner = null;
        var getGunner = QueueTempCrewBot(ctx, "ReactorGunner", fab.Item.WorldPosition, "weapons", 100f);
        yield return GameTestWait.Until(
            () => (engineer = getEngineer()) != null && (gunner = getGunner()) != null,
            8f,
            "engineer and gunner spawned");

        var eng = engineer!;
        var gun = gunner!;
        // High electrical so vanilla keeps AutoTemp off (manual control) while on the order.
        eng.Info?.SetSkillLevel("electrical".ToIdentifier(), 80f);
        gun.Info?.SetSkillLevel("electrical".ToIdentifier(), 15f);

        var orderPrefab = OrderPrefab.Prefabs["operatereactor".ToIdentifier()];
        ctx.Assert(orderPrefab != null, "operatereactor order prefab missing.");
        eng.SetOrder(
            new Order(orderPrefab!, "powerup".ToIdentifier(), reactorItem, reactor)
                .WithManualPriority(1),
            isNewOrder: true,
            speak: false);

        yield return GameTestWait.Until(
            () =>
            {
                reactor.PowerOn = true;
                return eng.AIController is HumanAIController hai &&
                    hai.ObjectiveManager.CurrentObjective is AIObjectiveOperateItem op &&
                    op.Component is ReactorBase &&
                    hai.ObjectiveManager.CurrentOrder == op &&
                    eng.SelectedItem == reactorItem;
            },
            20f,
            "engineer is at the reactor on Operate Reactor (Power up)");

        // Skilled bots turn AutoTemp off while CrewAIOperate runs — require manual mode.
        yield return GameTestWait.Until(() => !reactor.AutoTemp, 8f, "engineer switched reactor to manual (AutoTemp off)");

        var steelPrefab = ctx.RequireItemPrefab("steel");
        var container = FindAccessibleContainer(ctx, eng, steelPrefab, fab.Item.WorldPosition, minEmptySlots: 6);
        var spawnedIngs = SpawnIngredientsForRecipe(ctx, fab, "fuelrod", container);
        yield return GameTestWait.Until(() => spawnedIngs.TrueForAll(h => h.IsSpawned), 5f, "fuelrod ingredients spawned");

        int before = CountStorage("fuelrod".ToIdentifier());
        var cfg = new AutoBuildConfig { Enabled = true };
        cfg.Entries.Add(new AutoBuildEntry("fuelrod", minCount: before + 1));
        AutoBuildRegistry.SetConfig(cfg);
        ItemIndex.Rebuild();
        AutoBuildCoordinator.OnScan();

        ctx.Assert(
            AutoBuildHelpers.IsReactorOperatePreemptable(
                (eng.AIController as HumanAIController)!.ObjectiveManager.CurrentOrder as AIObjectiveOperateItem,
                reactor),
            "Manual Operate Reactor on a powered reactor with no fuel sub-objective must be preemptable.");
        ctx.Assert(
            (eng.AIController as HumanAIController)?.ObjectiveManager.CurrentObjective is AutoBuildObjective,
            "Engineer manually operating a powered reactor must take AutoBuildObjective.");
        ctx.Assert(
            reactor.AutoTemp,
            "Leaving the reactor for Auto-build must flip AutoTemp on (vanilla leave + explicit handoff).");
        ctx.Assert(
            AutoBuildCoordinator.GetJobForBot(gun.ID) == null &&
            (gun.AIController as HumanAIController)?.ObjectiveManager.CurrentObjective is not AutoBuildObjective,
            "Gunner must not craft while the better engineer is free enough to leave the reactor.");

        yield return GameTestWait.Until(() => fab.IsActive && FabricatorAccess.GetUser(fab) == eng, 40f,
            "fabricator started by the reactor-preempting engineer");

        // After the craft, the Operate Reactor order remains — vanilla CrewAIOperate restores manual
        // for skilled bots once they are operating the panel again.
        yield return GameTestWait.Until(
            () => eng.AIController is HumanAIController hai &&
                  hai.ObjectiveManager.CurrentOrder is AIObjectiveOperateItem op &&
                  op.Component is ReactorBase &&
                  hai.ObjectiveManager.CurrentObjective == op,
            60f,
            "engineer resumed Operate Reactor after Auto-build");

        yield return GameTestWait.Until(
            () => eng.SelectedItem == reactorItem && !reactor.AutoTemp,
            30f,
            "skilled engineer restored manual reactor control (AutoTemp off)");
    }

    private static IEnumerable<GameTestWait?> IdleTurretPreemptionAndThreatReturn(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        PreserveConfig(ctx);

        var fab = FindFabricator(ctx, "weldingtool");
        var turretItem = Item.ItemList.Find(i =>
            !i.Removed && i.Submarine == Submarine.MainSub && i.GetComponent<Turret>() != null);
        ctx.Assert(turretItem != null, "No onboard turret found.");

        Character? bot = null;
        var getBot = QueueTempCrewBot(ctx, "GunnerBuilder", fab.Item.WorldPosition, "mechanical", 100f);
        yield return GameTestWait.Until(() => (bot = getBot()) != null, 5f, "bot spawned");

        var steelPrefab = ctx.RequireItemPrefab("steel");
        var container = FindAccessibleContainer(ctx, bot!, steelPrefab, fab.Item.WorldPosition, minEmptySlots: 4);

        var spawnedIngs = SpawnIngredientsForRecipe(ctx, fab, "weldingtool", container!);
        yield return GameTestWait.Until(() => spawnedIngs.TrueForAll(h => h.IsSpawned), 5f, "ingredients spawned");

        var turretComp = turretItem!.GetComponent<Turret>()!;
        var orderPrefab = OrderPrefab.Prefabs["operateweapons".ToIdentifier()];
        var order = new Order(orderPrefab, turretItem, turretComp).WithManualPriority(1);
        bot!.SetOrder(order, isNewOrder: true, speak: false);

        int before = CountStorage("weldingtool".ToIdentifier());
        var cfg = new AutoBuildConfig { Enabled = true };
        cfg.Entries.Add(new AutoBuildEntry("weldingtool", minCount: before + 1));
        AutoBuildRegistry.SetConfig(cfg);
        ItemIndex.Rebuild();
        UpdateScheduler.Wake(AutoBuildCoordinator.ThreatTaskId);
        UpdateScheduler.Wake(AutoBuildCoordinator.ScanTaskId);

        yield return GameTestWait.Until(
            () => (bot.AIController as HumanAIController)?.ObjectiveManager.CurrentObjective is AutoBuildObjective,
            18f,
            "bot preempted idle turret order for AutoBuildObjective");

        Vector2 enemyPos = turretItem.WorldPosition + new Vector2(0f, -600f);
        Character? crawler = null;
        Entity.Spawner!.AddCharacterToSpawnQueue("crawler".ToIdentifier(), enemyPos, c =>
        {
            if (c != null && !c.Removed) { crawler = c; }
        });
        ctx.OnCleanup(() =>
        {
            if (crawler != null && !crawler.Removed) { Entity.Spawner?.AddEntityToRemoveQueue(crawler); }
        });

        yield return GameTestWait.Until(() => crawler != null, 5f, "crawler spawned");
        UpdateScheduler.Wake(AutoBuildCoordinator.ThreatTaskId);

        yield return GameTestWait.Until(
            () => (bot.AIController as HumanAIController)?.ObjectiveManager.CurrentObjective is AIObjectiveOperateItem,
            5f,
            "bot returned to turret order when threat approached");
    }

    private static IEnumerable<GameTestWait?> DeathMidCraftRecovery(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        PreserveConfig(ctx);
        TrackCreatedItemsForCleanup(ctx, "weldingtool");

        var fab = FindFabricator(ctx, "weldingtool");
        Character? bot1 = null;
        var getBot1 = QueueTempCrewBot(ctx, "DoomedBuilder", fab.Item.WorldPosition, "mechanical", 100f);
        Character? bot2 = null;
        var getBot2 = QueueTempCrewBot(ctx, "CollectorBot", fab.Item.WorldPosition, "mechanical", 30f);
        yield return GameTestWait.Until(() => (bot1 = getBot1()) != null && (bot2 = getBot2()) != null, 5f, "bots spawned");

        var steelPrefab = ctx.RequireItemPrefab("steel");
        var container = FindAccessibleContainer(ctx, bot1!, steelPrefab, fab.Item.WorldPosition, minEmptySlots: 4);

        var spawnedIngs = SpawnIngredientsForRecipe(ctx, fab, "weldingtool", container!);
        yield return GameTestWait.Until(() => spawnedIngs.TrueForAll(h => h.IsSpawned), 5f, "ingredients spawned");

        int before = CountStorage("weldingtool".ToIdentifier());
        var cfg = new AutoBuildConfig { Enabled = true };
        cfg.Entries.Add(new AutoBuildEntry("weldingtool", minCount: before + 1));
        AutoBuildRegistry.SetConfig(cfg);
        ItemIndex.Rebuild();
        UpdateScheduler.Wake(AutoBuildCoordinator.ScanTaskId);

        yield return GameTestWait.Until(() => fab.IsActive, 25f, "fabricator started by bot1");

        bot1!.Kill(CauseOfDeathType.Unknown, causeOfDeathAffliction: null);
        ctx.Assert(fab.IsActive, "Fabricator should remain active after builder bot died mid-craft.");

        yield return GameTestWait.Until(
            () => CountStorage("weldingtool".ToIdentifier()) >= before + 1,
            35f,
            "surviving bot collected and stored finished item");
    }

    private static IEnumerable<GameTestWait?> LoadoutCrossReservation(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        PreserveConfig(ctx);

        var bot = ctx.RequireBot();
        var item = ctx.SpawnItem("wrench", bot.WorldPosition);
        yield return GameTestWait.Until(() => item.IsSpawned, 5f, "wrench spawned");

        var jobId = Guid.NewGuid();
        ctx.OnCleanup(() => AutoBuildCoordinator.Reservations.ReleaseJob(jobId));

        ctx.Assert(
            AutoBuildCoordinator.Reservations.TryReserveItem(item.Value!.ID, jobId, botId: 9999, Timing.TotalTimeUnpaused),
            "AutoBuild reservation failed.");

        ctx.Assert(
            AutoBuildCoordinator.IsItemReservedByOther(item.Value.ID, bot.ID, Timing.TotalTimeUnpaused),
            "Loadout cross-check did not see AutoBuild reservation.");
    }

    private static IEnumerable<GameTestWait?> PresetsAndConfigRoundtrip(GameTestContext ctx)
    {
        PreserveConfig(ctx);
        const string testPresetId = "__gametest_autobuild_preset";
        ctx.OnCleanup(() => AutoBuildRegistry.DeletePreset(testPresetId, save: false));

        var preset = new AutoBuildPreset(testPresetId, "GameTest Preset", 65);
        preset.Entries.Add(new AutoBuildEntry("weldingtool", 2, 4, includeEquipped: true, replaceLowerQuality: true));
        AutoBuildRegistry.UpsertPreset(preset, save: false);

        ctx.Assert(AutoBuildRegistry.LoadPresetIntoActive(testPresetId), "Failed to load preset into active config.");
        var loaded = AutoBuildRegistry.GetConfig();
        ctx.Assert(loaded.QualityThresholdPercent == 65 && loaded.Entries.Count == 1, "Loaded config mismatch.");
        yield break;
    }

    private static Fabricator FindFabricator(GameTestContext ctx, string targetPrefabId)
    {
        var prefab = ctx.RequireItemPrefab(targetPrefabId);
        var fab = Item.ItemList
            .Where(i => !i.Removed && i.Submarine == Submarine.MainSub && i.Condition > 0f)
            .Select(i => i.GetComponent<Fabricator>())
            .FirstOrDefault(f => f != null &&
                                 f.InputContainer != null &&
                                 f.OutputContainer != null &&
                                 AutoBuildHelpers.FindRecipeForFabricator(prefab, f, checker: null, out _) != null);
        ctx.Assert(fab != null, $"No onboard Fabricator supporting '{targetPrefabId}' found on MainSub.");
        return fab!;
    }

    private static Deconstructor FindNormalDeconstructor(GameTestContext ctx)
    {
        var decon = Item.ItemList
            .Where(i => !i.Removed && i.Submarine == Submarine.MainSub && i.Condition > 0f)
            .Select(i => i.GetComponent<Deconstructor>())
            .FirstOrDefault(d => d != null && !d.DeconstructItemsSimultaneously && d.InputContainer != null);
        ctx.Assert(decon != null, "No onboard normal Deconstructor found on MainSub.");
        return decon!;
    }

    /// <summary>
    /// Returns the actual number of empty slots in an inventory.
    /// Barotrauma's <c>Inventory.EmptySlotCount</c> is inverted and counts occupied slots (<c>!i.Empty()</c>).
    /// </summary>
    private static int CountFreeSlots(Inventory inv) => GameTestContext.CountFreeSlots(inv);

    private static List<ItemContainer> FindAccessibleContainers(
        GameTestContext ctx,
        Character bot,
        ItemPrefab? itemToFit,
        int minEmptySlots)
    {
        var matches = Item.ItemList
            .Where(i => !i.Removed &&
                        i.Submarine == Submarine.MainSub &&
                        i.GetComponent<Fabricator>() == null &&
                        i.GetComponent<Deconstructor>() == null &&
                        !i.HasTag(Tags.DontTakeItems) &&
                        !i.HasTag(Tags.DontTakeItemsUnlessEmergency) &&
                        !i.HasTag("turretammosource".ToIdentifier()) &&
                        !i.IsClaimedByBallastFlora &&
                        i.ParentInventory == null &&
                        i.GetComponent<Holdable>() == null &&
                        !AutoBuildHelpers.IsDisallowedStorageContainer(i) &&
                        !i.Prefab.Identifier.Value.Contains("circuitbox", StringComparison.OrdinalIgnoreCase) &&
                        !i.Prefab.Identifier.Value.Contains("toxincabinet", StringComparison.OrdinalIgnoreCase) &&
                        !i.Prefab.Identifier.Value.Contains("medcabinet", StringComparison.OrdinalIgnoreCase) &&
                        i.HasAccess(bot))
            .Select(i => i.GetComponent<ItemContainer>())
            .Where(c => c != null &&
                        !c.Inventory.Locked &&
                        CountFreeSlots(c.Inventory) >= minEmptySlots &&
                        (itemToFit == null
                            ? !c.Item.HasTag("railgunammocontainer".ToIdentifier())
                            : c.Inventory.CanProbablyBePut(itemToFit)))
            .Cast<ItemContainer>()
            .ToList();
        ctx.Assert(matches.Count > 0, string.Create(CultureInfo.InvariantCulture, $"No accessible storage container with {minEmptySlots} slots found."));
        return matches;
    }

    private static ItemContainer FindAccessibleContainer(
        GameTestContext ctx,
        Character bot,
        ItemPrefab? itemToFit,
        Vector2 nearPos,
        int minEmptySlots)
    {
        var match = Item.ItemList
            .Where(i => !i.Removed &&
                        i.Submarine == Submarine.MainSub &&
                        i.GetComponent<Fabricator>() == null &&
                        i.GetComponent<Deconstructor>() == null &&
                        !i.HasTag(Tags.DontTakeItems) &&
                        !i.HasTag(Tags.DontTakeItemsUnlessEmergency) &&
                        !i.HasTag("turretammosource".ToIdentifier()) &&
                        !i.IsClaimedByBallastFlora &&
                        i.ParentInventory == null &&
                        i.GetComponent<Holdable>() == null &&
                        !AutoBuildHelpers.IsDisallowedStorageContainer(i) &&
                        !i.Prefab.Identifier.Value.Contains("circuitbox", StringComparison.OrdinalIgnoreCase) &&
                        !i.Prefab.Identifier.Value.Contains("toxincabinet", StringComparison.OrdinalIgnoreCase) &&
                        !i.Prefab.Identifier.Value.Contains("medcabinet", StringComparison.OrdinalIgnoreCase) &&
                        i.HasAccess(bot))
            .Select(i => i.GetComponent<ItemContainer>())
            .Where(c => c != null &&
                        !c.Inventory.Locked &&
                        CountFreeSlots(c.Inventory) >= minEmptySlots &&
                        (itemToFit == null
                            ? !c.Item.HasTag("railgunammocontainer".ToIdentifier())
                            : c.Inventory.CanProbablyBePut(itemToFit)))
            .OrderBy(c => Vector2.DistanceSquared(c!.Item.WorldPosition, nearPos))
            .FirstOrDefault();

        ctx.Assert(match != null, string.Create(CultureInfo.InvariantCulture, $"No accessible storage container with {minEmptySlots} slots found."));
        return match!;
    }

    private static List<SpawnHandle<Item>> SpawnIngredientsForRecipe(
        GameTestContext ctx,
        Fabricator fab,
        string targetPrefabId,
        ItemContainer container)
    {
        var prefab = ctx.RequireItemPrefab(targetPrefabId);
        var recipe = AutoBuildHelpers.FindRecipeForFabricator(prefab, fab, checker: null, out _);
        ctx.Assert(recipe != null, $"No valid recipe for '{targetPrefabId}' on {fab.Item.Name}.");

        var handles = new List<SpawnHandle<Item>>();
        foreach (var req in recipe!.RequiredItems)
        {
            var ingPrefab = req.ItemPrefabs.FirstOrDefault();
            if (ingPrefab == null) { continue; }
            for (int i = 0; i < req.Amount; i++)
            {
                handles.Add(SpawnInContainer(ctx, ingPrefab.Identifier.Value, container));
            }
        }
        return handles;
    }

    private static SpawnHandle<Item> SpawnInContainer(
        GameTestContext ctx,
        string prefabId,
        ItemContainer container,
        int quality = 0,
        float? condition = null)
    {
        return ctx.SpawnItem(prefabId, container.Inventory, quality: quality, condition: condition);
    }

    private static int CountStorage(Identifier prefabId)
    {
        var allowedSubs = SubmarineHelpers.GetAllowedSubmarines();
        int count = 0;
        foreach (var item in Item.ItemList)
        {
            if (item != null && item.Prefab.Identifier == prefabId &&
                AutoBuildHelpers.IsAllowedStorageItem(item, allowedSubs))
            {
                count++;
            }
        }
        return count;
    }

    private static Func<Character?> QueueTempCrewBot(
        GameTestContext ctx,
        string name,
        Vector2 worldPos,
        string skillId,
        float skillLevel) =>
        ctx.SpawnCrewBot(name, worldPos, (_, info) => info.SetSkillLevel(skillId.ToIdentifier(), skillLevel));

    private static IEnumerable<GameTestWait?> DeconstructExcessLiveTracking(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        PreserveConfig(ctx);

        var decon = FindNormalDeconstructor(ctx);
        Character? bot = null;
        var getBot = QueueTempCrewBot(ctx, "DeconTrackBot", decon.Item.WorldPosition, "mechanical", 60f);
        yield return GameTestWait.Until(() => (bot = getBot()) != null, 5f, "bot spawned");

        var wrenchPrefab = ctx.RequireItemPrefab("wrench");
        var container = FindAccessibleContainer(ctx, bot!, wrenchPrefab, decon.Item.WorldPosition, minEmptySlots: 2);

        int baseCount = CountStorage("wrench".ToIdentifier());
        var w1 = SpawnInContainer(ctx, "wrench", container, quality: 0, condition: 50f);
        var w2 = SpawnInContainer(ctx, "wrench", container, quality: 2);
        yield return GameTestWait.Until(() => w1.IsSpawned && w2.IsSpawned, 5f, "wrenches spawned");

        var cfg = new AutoBuildConfig { Enabled = true };
        cfg.Entries.Add(new AutoBuildEntry("wrench", minCount: 0, maxCount: baseCount + 1));
        AutoBuildRegistry.SetConfig(cfg);
        ItemIndex.Rebuild();
        UpdateScheduler.Wake(AutoBuildCoordinator.ScanTaskId);

        AutoBuildJob? activeJob = null;
        yield return GameTestWait.Until(() =>
        {
            var j = AutoBuildCoordinator.GetJobForBot(bot!.ID);
            if (j != null && j.Kind == AutoBuildActionKind.DeconstructExcess && j.PrefabId == "wrench")
            {
                activeJob = j;
                return true;
            }
            return false;
        }, 12f, "DeconstructExcess job dispatched");

        // Trigger a fresh scan while the DeconstructExcess job is active.
        AutoBuildCoordinator.OnScan();
        var activeStatus = AutoBuildNetworking.GetLatestStatuses().FirstOrDefault(s => s.PrefabId == "wrench");
        ctx.Assert(
            activeStatus?.Status == AutoBuildStatusCode.Deconstructing,
            $"Expected status Deconstructing while DeconstructExcess job is active, got {activeStatus?.Status}.");

        // Clearing MaxCount must cancel the active DeconstructExcess job immediately on scan.
        var clearedCfg = new AutoBuildConfig { Enabled = true };
        clearedCfg.Entries.Add(new AutoBuildEntry("wrench", minCount: 0, maxCount: null));
        AutoBuildRegistry.SetConfig(clearedCfg);
        AutoBuildCoordinator.OnScan();

        ctx.Assert(
            AutoBuildCoordinator.GetJobForBot(bot!.ID) == null,
            "Active DeconstructExcess job should be cancelled when MaxCount is cleared.");
        ctx.Assert(
            AutoBuildCoordinator.GetJob(activeJob!.Id) == null,
            "DeconstructExcess job should be removed from ActiveJobs when MaxCount is cleared.");

        // Re-enable MaxCount to verify Suspended cancellation as well.
        var reCfg = new AutoBuildConfig { Enabled = true };
        reCfg.Entries.Add(new AutoBuildEntry("wrench", minCount: 0, maxCount: baseCount + 1));
        AutoBuildRegistry.SetConfig(reCfg);
        ItemIndex.Rebuild();
        AutoBuildCoordinator.OnScan();

        yield return GameTestWait.Until(() =>
        {
            var j = AutoBuildCoordinator.GetJobForBot(bot!.ID);
            return j != null && j.Kind == AutoBuildActionKind.DeconstructExcess && j.PrefabId == "wrench";
        }, 12f, "DeconstructExcess job re-dispatched");

        var suspendedCfg = new AutoBuildConfig { Enabled = true };
        suspendedCfg.Entries.Add(new AutoBuildEntry("wrench", minCount: 0, maxCount: baseCount + 1, suspended: true));
        AutoBuildRegistry.SetConfig(suspendedCfg);
        AutoBuildCoordinator.OnScan();

        ctx.Assert(
            AutoBuildCoordinator.GetJobForBot(bot!.ID) == null,
            "Active DeconstructExcess job should be cancelled when entry is suspended.");
    }

    private static IEnumerable<GameTestWait?> LinkedDeconstructorIO(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        PreserveConfig(ctx);
        TrackCreatedItemsForCleanup(ctx, "wrench");

        var fab = FindFabricator(ctx, "wrench");
        var decon = FindNormalDeconstructor(ctx);

        bool wasLinked = fab.Item.linkedTo.Contains(decon.Item);
        if (!wasLinked)
        {
            fab.Item.linkedTo.Add(decon.Item);
            ctx.OnCleanup(() => fab.Item.linkedTo.Remove(decon.Item));
        }

        // First verify with items placed in Deconstructor.InputContainer.
        var inputSteel = SpawnInContainer(ctx, "steel", decon.InputContainer);
        yield return GameTestWait.Until(() => inputSteel.IsSpawned, 5f, "input steel spawned");

        var linkedInvs = AutoBuildHelpers.BuildFabricatorInputAndLinkedInventories(fab);
        ctx.Assert(
            !linkedInvs.Contains(decon.InputContainer.Inventory),
            "BuildFabricatorInputAndLinkedInventories must NOT include a linked Deconstructor's InputContainer.");
        ctx.Assert(
            linkedInvs.Contains(decon.OutputContainer.Inventory),
            "BuildFabricatorInputAndLinkedInventories must include a linked Deconstructor's OutputContainer.");
        ctx.Assert(
            !AutoBuildHelpers.IsInFabricatorInputOrLinked(inputSteel.Value!, fab),
            "Item in linked Deconstructor.InputContainer must NOT be reported as in fabricator input or linked.");

        // Next verify an item in Deconstructor.OutputContainer IS treated as linked and crafted directly without hauling.
        var outputSteel = SpawnInContainer(ctx, "steel", decon.OutputContainer);
        yield return GameTestWait.Until(() => outputSteel.IsSpawned, 5f, "output steel spawned");

        ctx.Assert(
            AutoBuildHelpers.IsInFabricatorInputOrLinked(outputSteel.Value!, fab),
            "Item in linked Deconstructor.OutputContainer MUST be reported as in fabricator input or linked.");

        Character? bot = null;
        var getBot = QueueTempCrewBot(ctx, "LinkedDeconBuilder", fab.Item.WorldPosition, "mechanical", 100f);
        yield return GameTestWait.Until(() => (bot = getBot()) != null, 5f, "builder bot spawned");

        var outputIngs = SpawnIngredientsForRecipe(ctx, fab, "wrench", decon.OutputContainer);
        yield return GameTestWait.Until(() => outputIngs.TrueForAll(h => h.IsSpawned), 5f, "output recipe ingredients spawned");

        int before = CountStorage("wrench".ToIdentifier());
        var cfg = new AutoBuildConfig { Enabled = true };
        cfg.Entries.Add(new AutoBuildEntry("wrench", minCount: before + 1));
        AutoBuildRegistry.SetConfig(cfg);
        ItemIndex.Rebuild();
        UpdateScheduler.Wake(AutoBuildCoordinator.ScanTaskId);

        yield return GameTestWait.Until(
            () => CountStorage("wrench".ToIdentifier()) >= before + 1,
            25f,
            "wrench crafted using linked Deconstructor.OutputContainer ingredients");
    }

    private static IEnumerable<GameTestWait?> TwoHandedWeaponBagSling(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        PreserveConfig(ctx);
        TrackCreatedItemsForCleanup(ctx, "coilgunammobox");

        var fab = FindFabricator(ctx, "coilgunammobox");
        Character? bot = null;
        var getBot = QueueTempCrewBot(ctx, "SlingBot", fab.Item.WorldPosition, "mechanical", 100f);
        yield return GameTestWait.Until(() => (bot = getBot()) != null, 5f, "builder bot spawned");

        // Ensure Bag slot is empty.
        var existingBag = bot!.Inventory.GetItemInLimbSlot(InvSlotType.Bag);
        if (existingBag != null)
        {
            existingBag.Drop(dropper: null);
            ctx.OnCleanup(() =>
            {
                if (!existingBag.Removed) { Entity.Spawner?.AddEntityToRemoveQueue(existingBag); }
            });
        }

        // Fill all Any slots with Loadout-protected wrenches.
        var fillerHandles = new List<SpawnHandle<Item>>();
        for (int i = 0; i < bot.Inventory.Capacity; i++)
        {
            if (bot.Inventory.SlotTypes[i] == InvSlotType.Any && !bot.Inventory.GetItemsAt(i).Any())
            {
                fillerHandles.Add(ctx.SpawnItem("wrench", bot.Inventory));
            }
        }
        yield return GameTestWait.Until(() => fillerHandles.TrueForAll(h => h.IsSpawned), 5f, "pocket fillers spawned");

        // Spawn a bag-eligible 2H weapon (assaultrifle) at WorldPosition and equip it into hands.
        var rifleHandle = ctx.SpawnItem("assaultrifle", bot.WorldPosition);
        yield return GameTestWait.Until(() => rifleHandle.IsSpawned, 5f, "assaultrifle spawned");
        var rifle = rifleHandle.Value!;
        ctx.Assert(
            LoadoutHelpers.GetPrefabAllowedSlots(rifle.Prefab).HasFlag(InvSlotType.Bag),
            "assaultrifle must be Bag-eligible.");
        bool equipped = bot.Inventory.TryPutItem(
            rifle,
            bot,
            [InvSlotType.LeftHand | InvSlotType.RightHand],
            createNetworkEvent: true);
        ctx.Assert(equipped && bot.Inventory.GetItemInLimbSlot(InvSlotType.RightHand) == rifle,
            "assaultrifle must be equipped in bot hands before test starts.");

        // Protect the assaultrifle (and pocket wrenches) via a temporary loadout so Auto-Build must sling rather than drop.
        const string testId = "__gametest_autobuild_bag_sling";
        int charId = CrewHelpers.GetCharacterKey(bot.Info!);
        ctx.OnCleanup(() =>
        {
            LoadoutAssignments.SetAssigned(charId, testId, assign: false);
            LoadoutRegistry.Delete(testId, save: false);
        });
        var preset = new Core.Loadout.Loadout(testId, "Bag Sling Test");
        preset.AddOrUpdateItem("assaultrifle", 1);
        preset.AddOrUpdateItem("wrench", Math.Max(1, fillerHandles.Count));
        LoadoutRegistry.Upsert(preset, save: false);
        LoadoutAssignments.SetAssigned(charId, testId, assign: true);
        ctx.Assert(LoadoutCoordinator.IsItemProtectedByLoadout(bot, rifle),
            "assaultrifle must be Loadout-protected for this scenario.");

        // Spawn coilgunammobox from-scratch ingredients inside an accessible container (not the fabricator).
        var leadPrefab = ctx.RequireItemPrefab("lead");
        var container = FindAccessibleContainer(ctx, bot, leadPrefab, fab.Item.WorldPosition, minEmptySlots: 4);
        var ammoPrefab = ctx.RequireItemPrefab("coilgunammobox");
        AutoBuildHelpers.CollectRecipesForFabricator(ammoPrefab, fab, checker: null, out var ammoUnlocked, out _);
        var recipe = ammoUnlocked.Find(r => !AutoBuildHelpers.IsRecycleRecipe(r)) ?? ammoUnlocked[0];
        var ingHandles = new List<SpawnHandle<Item>>();
        foreach (var req in recipe.RequiredItems)
        {
            for (int n = 0; n < req.Amount; n++)
            {
                ingHandles.Add(SpawnInContainer(ctx, req.ItemPrefabs.First().Identifier.Value, container));
            }
        }
        yield return GameTestWait.Until(() => ingHandles.TrueForAll(h => h.IsSpawned), 5f, "coilgunammobox ingredients spawned");

        int before = CountStorage("coilgunammobox".ToIdentifier());
        var cfg = new AutoBuildConfig { Enabled = true };
        // Pin to SlingBot so DevSandbox's existing crew security officer doesn't take the weapons craft.
        cfg.Entries.Add(new AutoBuildEntry("coilgunammobox", minCount: before + 1, recipeHash: recipe.RecipeHash, preferredBotCharacterId: charId));
        AutoBuildRegistry.SetConfig(cfg);
        ItemIndex.Rebuild();
        UpdateScheduler.Wake(AutoBuildCoordinator.ScanTaskId);

        bool rifleDropped = false;
        bool rifleSlungToBag = false;
        float deadline = (float)Timing.TotalTime + 35f;
        while (Timing.TotalTime < deadline)
        {
            if (rifle.ParentInventory != bot.Inventory)
            {
                rifleDropped = true;
                break;
            }
            if (bot.Inventory.GetItemInLimbSlot(InvSlotType.Bag) == rifle)
            {
                rifleSlungToBag = true;
            }
            if (CountStorage("coilgunammobox".ToIdentifier()) >= before + 1)
            {
                break;
            }
            yield return GameTestWait.Frames(2);
        }

        ctx.Assert(!rifleDropped, "Loadout-protected 2H weapon must never be dropped on the floor.");
        ctx.Assert(
            CountStorage("coilgunammobox".ToIdentifier()) >= before + 1,
            $"Bot holding Loadout-protected assaultrifle with empty Bag slot should sling it and craft+store coilgunammobox (slungToBag={rifleSlungToBag}).");
        ctx.Assert(rifleSlungToBag || bot.Inventory.GetItemInLimbSlot(InvSlotType.Bag) == rifle,
            "assaultrifle should have been slung to the empty Bag slot while handling the 2H coilgunammobox.");
    }

    private static IEnumerable<GameTestWait?> FullPocketsMultiIngredientDelivery(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        PreserveConfig(ctx);

        // Find any onboard fabricator recipe with >= 3 distinct ingredient prefabs.
        var allowedSubs = SubmarineHelpers.GetAllowedSubmarines();
        Fabricator? fab = null;
        FabricationRecipe? recipe = null;
        foreach (var item in Item.ItemList)
        {
            if (item == null || item.Removed || item.Condition <= 0f || item.Submarine == null || !allowedSubs.Contains(item.Submarine)) { continue; }
            var f = item.GetComponent<Fabricator>();
            if (f == null || f.IsActive) { continue; }
            var match = FabricatorAccess.GetRecipes(f).Values.FirstOrDefault(r =>
                r.TargetItem != null &&
                !r.RequiresRecipe &&
                r.RequiredMoney <= 0 &&
                !r.HideForNonTraitors &&
                !AutoBuildHelpers.IsRecycleRecipe(r) &&
                r.RequiredItems.Length >= 3 &&
                r.RequiredItems.All(ri => ri.ItemPrefabs.Any()) &&
                r.RequiredItems.Select(ri => ri.ItemPrefabs.First().Identifier).Distinct().Skip(2).Any());
            if (match != null)
            {
                fab = f;
                recipe = match;
                break;
            }
        }
        ctx.Assert(fab != null && recipe != null, "Sub must have a fabricator recipe with >= 3 distinct ingredients.");

        string targetPrefabId = recipe!.TargetItem.Identifier.Value;
        TrackCreatedItemsForCleanup(ctx, targetPrefabId);

        Character? bot = null;
        var getBot = QueueTempCrewBot(ctx, "FullPocketBot", fab!.Item.WorldPosition, "mechanical", 100f);
        yield return GameTestWait.Until(() => (bot = getBot()) != null, 5f, "builder bot spawned");

        // Ensure Bag slot is empty.
        var existingBag = bot!.Inventory.GetItemInLimbSlot(InvSlotType.Bag);
        if (existingBag != null)
        {
            existingBag.Drop(dropper: null);
            ctx.OnCleanup(() =>
            {
                if (!existingBag.Removed) { Entity.Spawner?.AddEntityToRemoveQueue(existingBag); }
            });
        }

        // Fill all Any slots with Loadout-protected wrenches so bot can ONLY carry ingredients in hands.
        var fillerHandles = new List<SpawnHandle<Item>>();
        for (int i = 0; i < bot.Inventory.Capacity; i++)
        {
            if (bot.Inventory.SlotTypes[i] == InvSlotType.Any && !bot.Inventory.GetItemsAt(i).Any())
            {
                fillerHandles.Add(ctx.SpawnItem("wrench", bot.Inventory));
            }
        }
        yield return GameTestWait.Until(() => fillerHandles.TrueForAll(h => h.IsSpawned), 5f, "pocket fillers spawned");

        const string testId = "__gametest_autobuild_full_pockets";
        int charId = CrewHelpers.GetCharacterKey(bot.Info!);
        ctx.OnCleanup(() =>
        {
            LoadoutAssignments.SetAssigned(charId, testId, assign: false);
            LoadoutRegistry.Delete(testId, save: false);
        });
        var preset = new Core.Loadout.Loadout(testId, "Full Pockets Test");
        preset.AddOrUpdateItem("wrench", Math.Max(1, fillerHandles.Count));
        LoadoutRegistry.Upsert(preset, save: false);
        LoadoutAssignments.SetAssigned(charId, testId, assign: true);

        // Place all 3+ distinct ingredients inside ONE accessible container (not fabricator).
        int totalIngs = recipe.RequiredItems.Sum(ri => ri.Amount);
        var firstIngPrefab = recipe.RequiredItems.First().ItemPrefabs.First();
        var container = FindAccessibleContainer(ctx, bot, firstIngPrefab, fab.Item.WorldPosition, minEmptySlots: totalIngs);
        var ingHandles = new List<SpawnHandle<Item>>();
        foreach (var req in recipe.RequiredItems)
        {
            for (int n = 0; n < req.Amount; n++)
            {
                ingHandles.Add(SpawnInContainer(ctx, req.ItemPrefabs.First().Identifier.Value, container));
            }
        }
        yield return GameTestWait.Until(() => ingHandles.TrueForAll(h => h.IsSpawned), 5f, "multi-trip ingredients spawned");

        var ingItems = ingHandles.Select(h => h.Value!).ToList();

        int before = CountStorage(targetPrefabId.ToIdentifier());
        var cfg = new AutoBuildConfig { Enabled = true };
        cfg.Entries.Add(new AutoBuildEntry(targetPrefabId, minCount: before + 1, recipeHash: recipe.RecipeHash, preferredBotCharacterId: charId));
        AutoBuildRegistry.SetConfig(cfg);
        ItemIndex.Rebuild();
        UpdateScheduler.Wake(AutoBuildCoordinator.ScanTaskId);

        Item? droppedIng = null;
        bool botRanJob = false;
        float deadline = (float)Timing.TotalTime + 35f;
        while (Timing.TotalTime < deadline)
        {
            if (AutoBuildCoordinator.GetJobForBot(bot.ID)?.PrefabId == targetPrefabId)
            {
                botRanJob = true;
            }
            droppedIng = ingItems.Find(it => it != null && !it.Removed && it.ParentInventory == null);
            if (droppedIng != null)
            {
                break;
            }
            if (CountStorage(targetPrefabId.ToIdentifier()) >= before + 1)
            {
                break;
            }
            yield return GameTestWait.Frames(2);
        }

        ctx.Assert(droppedIng == null,
            $"Carried job ingredient '{droppedIng?.Prefab.Identifier.Value}' must NOT be dropped onto the floor to juggle another ingredient.");
        ctx.Assert(botRanJob,
            $"Expected pinned FullPocketBot to be assigned the '{targetPrefabId}' craft job.");
        ctx.Assert(
            CountStorage(targetPrefabId.ToIdentifier()) >= before + 1,
            $"Bot with full Any pockets should deliver all {ingItems.Count} ingredients for '{targetPrefabId}' across multiple trips and complete crafting.");
    }

    private static IEnumerable<GameTestWait?> MultiFabricatorLockedInput(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        PreserveConfig(ctx);

        var allowedSubs = SubmarineHelpers.GetAllowedSubmarines();
        var initialFabs = AutoBuildHelpers.FindOnboardFabricators(allowedSubs);
        var fab1 = initialFabs.Find(f => f.Item.Prefab.Identifier == "fabricator".ToIdentifier());
        ctx.Assert(fab1 != null, "Sub must have a built-in regular 'fabricator'.");

        // Pick a fast recipe that requires steel (e.g., wrench) for Fab #2 to craft,
        // and for Fab #1 to stay busy crafting slowly.
        var fab1Recipes = FabricatorAccess.GetRecipes(fab1!);
        FabricationRecipe? steelRecipe = fab1Recipes.Values.FirstOrDefault(r =>
            r.TargetItem != null &&
            r.TargetItem.Identifier == "wrench".ToIdentifier() &&
            r.RequiredItems.Any(ri => ri.ItemPrefabs.Any(p => p.Identifier == "steel".ToIdentifier())));
        steelRecipe ??= fab1Recipes.Values.FirstOrDefault(r =>
            r.TargetItem != null &&
            r.Amount == 1 &&
            !AutoBuildEntry.IsForbiddenPrefabId(r.TargetItem.Identifier.Value) &&
            r.RequiredItems.Length <= 2 &&
            r.RequiredItems.Any(ri => ri.ItemPrefabs.Any(p => p.Identifier == "steel".ToIdentifier())));
        ctx.Assert(steelRecipe != null, "Fab #1 must have a recipe requiring steel.");

        string targetPrefabId = steelRecipe!.TargetItem.Identifier.Value;
        TrackCreatedItemsForCleanup(ctx, targetPrefabId);

        // Slow down Fab #1 so it stays active throughout the test.
        float originalFab1Speed = fab1!.FabricationSpeed;
        fab1.FabricationSpeed = 0.01f;
        ctx.OnCleanup(() =>
        {
            if (fab1.Item != null && !fab1.Item.Removed)
            {
                FabricatorAccess.CancelFabricating(fab1);
                fab1.FabricationSpeed = originalFab1Speed;
                if (fab1.InputContainer?.Inventory != null)
                {
                    fab1.InputContainer.Inventory.Locked = false;
                }
            }
        });

        // Spawn Fab #2 in the same hull as Fab #1, offset slightly so both are reachable.
        var fab2Pos = fab1.Item.WorldPosition + new Vector2(120f, 0f);
        var fab2Handle = ctx.SpawnItem("fabricator", fab2Pos);
        Character? bot = null;
        var getBot = QueueTempCrewBot(ctx, "MultiFabBot", fab1.Item.WorldPosition, "mechanical", 100f);
        yield return GameTestWait.Until(() => fab2Handle.IsSpawned && (bot = getBot()) != null, 5f, "fab2 and bot spawned");

        var fab2Item = fab2Handle.Value!;
        var fab2 = fab2Item.GetComponent<Fabricator>();
        ctx.Assert(fab2 != null && fab2.InputContainer != null && fab2.OutputContainer != null,
            "Spawned Fab #2 must have Fabricator component with Input/Output containers.");
        fab2!.MinVoltage = 0f;
        fab2.PowerConsumption = 0f;
        fab2.FabricationSpeed = 50f;
        fab2.IsActive = false;
        ctx.Assert(FabricatorAccess.GetRecipes(fab2).ContainsKey(steelRecipe.RecipeHash),
            $"Spawned Fab #2 must support recipe hash {steelRecipe.RecipeHash} for '{targetPrefabId}'.");

        // Verify Fab #1 precedes Fab #2 in FindOnboardFabricators (matching real multi-fab subs).
        ItemIndex.Rebuild();
        var fabs = AutoBuildHelpers.FindOnboardFabricators(allowedSubs);
        int idx1 = fabs.IndexOf(fab1);
        int idx2 = fabs.IndexOf(fab2);
        ctx.Assert(idx1 >= 0 && idx2 >= 0 && idx1 < idx2,
            string.Create(CultureInfo.InvariantCulture, $"Expected Fab #1 (idx {idx1}) to appear before Fab #2 (idx {idx2}) in onboard fabricators list."));

        // Put ingredients for Fab #1's slow craft + an extra unreserved steel inside Fab #1's InputContainer.
        var fab1Inv = fab1.InputContainer.Inventory;
        var fab1IngHandles = new List<SpawnHandle<Item>>();
        foreach (var req in steelRecipe.RequiredItems)
        {
            for (int n = 0; n < req.Amount; n++)
            {
                fab1IngHandles.Add(SpawnInContainer(ctx, req.ItemPrefabs.First().Identifier.Value, fab1.InputContainer));
            }
        }
        var extraLockedSteelHandle = SpawnInContainer(ctx, "steel", fab1.InputContainer);
        yield return GameTestWait.Until(
            () => fab1IngHandles.TrueForAll(h => h.IsSpawned) && extraLockedSteelHandle.IsSpawned,
            5f, "fab1 ingredients and extra locked steel spawned");

        var extraLockedSteel = extraLockedSteelHandle.Value!;

        // Put valid ingredients for the target recipe inside an accessible cabinet.
        var steelPrefab = ctx.RequireItemPrefab("steel");
        int neededCount = steelRecipe.RequiredItems.Sum(ri => ri.Amount);
        var cabinet = FindAccessibleContainer(ctx, bot!, steelPrefab, fab2.Item.WorldPosition, minEmptySlots: neededCount);
        var cabIngHandles = new List<SpawnHandle<Item>>();
        foreach (var req in steelRecipe.RequiredItems)
        {
            for (int n = 0; n < req.Amount; n++)
            {
                cabIngHandles.Add(SpawnInContainer(ctx, req.ItemPrefabs.First().Identifier.Value, cabinet));
            }
        }
        yield return GameTestWait.Until(() => cabIngHandles.TrueForAll(h => h.IsSpawned), 5f, "cabinet ingredients spawned");

        // Start Fab #1 slowly so it is active and its InputContainer is locked.
        FabricatorAccess.StartFabricating(fab1, steelRecipe, bot!);
        yield return GameTestWait.Until(
            () => fab1.IsActive && fab1Inv.Locked,
            5f, "fab1 active and input container locked");

        int charId = CrewHelpers.GetCharacterKey(bot!.Info!);
        int before = CountStorage(targetPrefabId.ToIdentifier());
        var cfg = new AutoBuildConfig { Enabled = true };
        cfg.Entries.Add(new AutoBuildEntry(targetPrefabId, minCount: before + 1, recipeHash: steelRecipe.RecipeHash, preferredBotCharacterId: charId));
        AutoBuildRegistry.SetConfig(cfg);
        ItemIndex.Rebuild();
        UpdateScheduler.Wake(AutoBuildCoordinator.ScanTaskId);

        bool sawLockedSteelReserved = false;
        bool sawFab1Dispatched = false;
        bool sawFab2Dispatched = false;
        bool completedWhileFab1Active = false;

        float deadline = (float)Timing.TotalTime + 30f;
        while (Timing.TotalTime < deadline)
        {
            var job = AutoBuildCoordinator.GetJobForBot(bot.ID);
            if (job != null && job.PrefabId == targetPrefabId)
            {
                if (job.MachineItemId == fab1.Item.ID) { sawFab1Dispatched = true; }
                if (job.MachineItemId == fab2.Item.ID) { sawFab2Dispatched = true; }
                if (job.ReservedIngredientIds.Contains(extraLockedSteel.ID))
                {
                    sawLockedSteelReserved = true;
                }
            }

            if (CountStorage(targetPrefabId.ToIdentifier()) >= before + 1)
            {
                completedWhileFab1Active = fab1.IsActive;
                break;
            }
            yield return GameTestWait.Frames(2);
        }

        var lastStatus = AutoBuildNetworking.GetLatestStatuses().FirstOrDefault(s => s.PrefabId == targetPrefabId);
        var lastJob = AutoBuildCoordinator.GetJobForBot(bot.ID);
        string diag = $"status={lastStatus?.Status}, arg='{lastStatus?.StatusArg}', job={lastJob?.Phase}/{lastJob?.MachineItemId}, fab1Id={fab1.Item.ID} active={fab1.IsActive} locked={fab1Inv.Locked} hull={fab1.Item.CurrentHull?.RoomName}, fab2Id={fab2.Item.ID} active={fab2.IsActive} power={fab2.HasPower} locked={fab2.InputContainer?.Inventory?.Locked} hull={fab2.Item.CurrentHull?.RoomName}, botHull={bot.CurrentHull?.RoomName}, botObj={(bot.AIController as HumanAIController)?.ObjectiveManager?.CurrentObjective?.Identifier}";

        ctx.Assert(!sawLockedSteelReserved,
            $"Auto-build must NOT select/reserve unreserved steel (#{extraLockedSteel.ID}) inside busy/locked Fab #1's InputContainer. [{diag}]");
        ctx.Assert(!sawFab1Dispatched,
            $"Auto-build must NOT dispatch a job to busy Fab #1 when Fab #2 is free. [{diag}]");
        ctx.Assert(sawFab2Dispatched || completedWhileFab1Active,
            $"Expected Auto-build to dispatch to free Fab #2 while Fab #1 is active (sawFab2={sawFab2Dispatched}, fab1Active={fab1.IsActive}). [{diag}]");
        ctx.Assert(completedWhileFab1Active,
            string.Create(CultureInfo.InvariantCulture, $"Expected '{targetPrefabId}' craft to complete on Fab #2 while Fab #1 is still active (before={before}, after={CountStorage(targetPrefabId.ToIdentifier())}, fab1Active={fab1.IsActive}). [{diag}]"));
    }

    private static IEnumerable<GameTestWait?> MidFabricationInterruptionHandoff(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        PreserveConfig(ctx);
        TrackCreatedItemsForCleanup(ctx, "weldingtool");

        var fab = FindFabricator(ctx, "weldingtool");
        float originalSpeed = fab.FabricationSpeed;
        fab.FabricationSpeed = 1f;
        ctx.OnCleanup(() =>
        {
            if (fab.Item != null && !fab.Item.Removed)
            {
                FabricatorAccess.CancelFabricating(fab);
                fab.FabricationSpeed = originalSpeed;
            }
        });

        Character? bot1 = null;
        Character? bot2 = null;
        var getBot1 = QueueTempCrewBot(ctx, "InterruptedBuilder", fab.Item.WorldPosition, "mechanical", 100f);
        var getBot2 = QueueTempCrewBot(ctx, "CollectorFallback", fab.Item.WorldPosition + new Vector2(60f, 0f), "mechanical", 50f);
        yield return GameTestWait.Until(() => (bot1 = getBot1()) != null && (bot2 = getBot2()) != null, 5f, "builder and collector bots spawned");

        var steelPrefab = ctx.RequireItemPrefab("steel");
        var container = FindAccessibleContainer(ctx, bot1!, steelPrefab, fab.Item.WorldPosition, minEmptySlots: 4);
        var ingHandles = SpawnIngredientsForRecipe(ctx, fab, "weldingtool", container!);
        yield return GameTestWait.Until(() => ingHandles.TrueForAll(h => h.IsSpawned), 5f, "weldingtool ingredients spawned");

        int bot1CharId = CrewHelpers.GetCharacterKey(bot1!.Info!);
        int before = CountStorage("weldingtool".ToIdentifier());
        var cfg = new AutoBuildConfig { Enabled = true };
        cfg.Entries.Add(new AutoBuildEntry("weldingtool", minCount: before + 1, preferredBotCharacterId: bot1CharId));
        AutoBuildRegistry.SetConfig(cfg);
        ItemIndex.Rebuild();
        UpdateScheduler.Wake(AutoBuildCoordinator.ScanTaskId);

        // Wait until Bot 1 has started fabrication and is waiting at the fabricator.
        Guid jobId = Guid.Empty;
        yield return GameTestWait.Until(() =>
        {
            var job = AutoBuildCoordinator.GetJobForBot(bot1.ID);
            if (job != null && job.FabricationStarted && fab.IsActive)
            {
                jobId = job.Id;
                return true;
            }
            return false;
        }, 20f, "bot1 starts weldingtool fabrication");

        // Interrupt Bot 1 with a persistent standing player order ('wait').
        var waitOrderPrefab = OrderPrefab.Prefabs["wait".ToIdentifier()];
        ctx.Assert(waitOrderPrefab != null, "Expected vanilla 'wait' order prefab to exist.");
        var waitOrder = new Order(waitOrderPrefab, target: null, orderGiver: null)
            .WithManualPriority(1);
        bot1.SetOrder(waitOrder, isNewOrder: true, speak: false);
        ctx.OnCleanup(() =>
        {
            if (bot1 != null && !bot1.Removed)
            {
                bot1.SetOrder(order: null, isNewOrder: false, speak: false);
            }
        });

        // Speed fabrication back up so it finishes promptly while Bot 1 stays busy with 'wait'.
        fab.FabricationSpeed = 50f;

        bool sawOtherBotAssigned = false;
        ushort? collectorBotId = null;
        bool stored = false;
        bool fabReleased = false;
        float deadline = (float)Timing.TotalTime + 35f;
        while (Timing.TotalTime < deadline)
        {
            var liveJob = AutoBuildCoordinator.GetJob(jobId);
            if (liveJob != null && liveJob.AssignedBotId.HasValue && liveJob.AssignedBotId.Value != bot1.ID)
            {
                sawOtherBotAssigned = true;
                collectorBotId = liveJob.AssignedBotId.Value;
            }

            stored = CountStorage("weldingtool".ToIdentifier()) >= before + 1;
            fabReleased = !AutoBuildCoordinator.Reservations.IsMachineReserved(fab.Item.ID, Timing.TotalTimeUnpaused);
            if (stored && fabReleased)
            {
                break;
            }
            yield return GameTestWait.Frames(2);
        }

        bool outputEmpty = fab.OutputContainer.Inventory.AllItems.All(it => it == null || it.Removed || it.Prefab.Identifier != "weldingtool".ToIdentifier());
        var finalJob = AutoBuildCoordinator.GetJob(jobId);
        string diag = string.Create(CultureInfo.InvariantCulture, $"jobPhase={finalJob?.Phase}, assignedBotId={finalJob?.AssignedBotId}, bot1Id={bot1.ID}, bot2Id={bot2!.ID}, collectorBotId={collectorBotId}, sawOtherBot={sawOtherBotAssigned}, stored={stored} ({CountStorage("weldingtool".ToIdentifier())}/{before + 1}), outputEmpty={outputEmpty}, fabReserved={!fabReleased}");

        ctx.Assert(sawOtherBotAssigned, $"Expected a free crew bot (not busy Bot 1) to take over collecting output after Bot 1 was interrupted mid-fabrication. [{diag}]");
        ctx.Assert(stored, $"Expected crafted weldingtool to be stored in storage while Bot 1 stayed on 'wait'. [{diag}]");
        ctx.Assert(outputEmpty, $"Expected fabricator OutputContainer to be emptied. [{diag}]");
        ctx.Assert(fabReleased, $"Expected fabricator reservation to be released after handoff completion. [{diag}]");
    }

    private static IEnumerable<GameTestWait?> MultiRecipeEntryIsolation(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        PreserveConfig(ctx);
        TrackCreatedItemsForCleanup(ctx, "fuelrod");

        var fab = FindFabricator(ctx, "fuelrod");
        var fuelRodPrefab = ctx.RequireItemPrefab("fuelrod");
        AutoBuildHelpers.CollectRecipesForFabricator(fuelRodPrefab, fab, checker: null, out var unlocked, out _, 0);
        var fromScratchRecipe = AutoBuildHelpers.SelectPreferredRecipe(
            [.. unlocked.Where(r => !AutoBuildHelpers.IsRecycleRecipe(r))],
            canSatisfyIngredients: null)
            ?? unlocked.FirstOrDefault();
        ctx.Assert(fromScratchRecipe != null && fromScratchRecipe.RecipeHash != 0,
            "Expected Humpback fabricator to have at least one unlocked fuelrod recipe with non-zero RecipeHash.");
        uint concreteHash = fromScratchRecipe!.RecipeHash;

        Character? bot = null;
        var getBot = QueueTempCrewBot(ctx, "MultiRecipeBot", fab.Item.WorldPosition, "electrical", 100f);
        yield return GameTestWait.Until(() => (bot = getBot()) != null, 5f, "builder bot spawned");

        var firstIngPrefab = fromScratchRecipe.RequiredItems.First().ItemPrefabs.First();
        int totalIngs = fromScratchRecipe.RequiredItems.Sum(ri => ri.Amount);
        var container = FindAccessibleContainer(ctx, bot!, firstIngPrefab, fab.Item.WorldPosition, minEmptySlots: totalIngs);
        var ingHandles = new List<SpawnHandle<Item>>();
        foreach (var req in fromScratchRecipe.RequiredItems)
        {
            for (int n = 0; n < req.Amount; n++)
            {
                ingHandles.Add(SpawnInContainer(ctx, req.ItemPrefabs.First().Identifier.Value, container));
            }
        }
        yield return GameTestWait.Until(() => ingHandles.TrueForAll(h => h.IsSpawned), 5f, "fuelrod ingredients spawned");

        int charId = CrewHelpers.GetCharacterKey(bot!.Info!);
        int before = CountStorage("fuelrod".ToIdentifier());
        var cfg = new AutoBuildConfig { Enabled = true };
        cfg.Entries.Add(new AutoBuildEntry("fuelrod", minCount: before + 1, recipeHash: 0, preferredBotCharacterId: charId));
        cfg.Entries.Add(new AutoBuildEntry("fuelrod", minCount: 0, recipeHash: concreteHash) { Suspended = true });
        AutoBuildRegistry.SetConfig(cfg);
        ItemIndex.Rebuild();
        UpdateScheduler.Wake(AutoBuildCoordinator.ScanTaskId);

        bool sawDistinctSnapshots = false;
        bool completed = false;
        float deadline = (float)Timing.TotalTime + 30f;
        while (Timing.TotalTime < deadline)
        {
            var snapshots = AutoBuildNetworking.GetLatestStatuses();
            var unpinnedSnap = snapshots.FirstOrDefault(s => s.PrefabId == "fuelrod" && s.RecipeHash == 0);
            var pinnedSnap = snapshots.FirstOrDefault(s => s.PrefabId == "fuelrod" && s.RecipeHash == concreteHash);
            if (unpinnedSnap != null && pinnedSnap != null &&
                unpinnedSnap.Status != AutoBuildStatusCode.Suspended &&
                pinnedSnap.Status == AutoBuildStatusCode.Suspended)
            {
                sawDistinctSnapshots = true;
            }

            if (CountStorage("fuelrod".ToIdentifier()) >= before + 1)
            {
                completed = true;
                break;
            }
            yield return GameTestWait.Frames(2);
        }

        var finalSnaps = AutoBuildNetworking.GetLatestStatuses()
            .Where(s => s.PrefabId == "fuelrod")
            .Select(s => $"{s.EntryKey}:{s.Status}")
            .ToArray();
        ctx.Assert(sawDistinctSnapshots,
            $"Expected distinct status snapshots for unpinned 'fuelrod' (RecipeHash=0, non-Suspended) and pinned 'fuelrod#{concreteHash}' (Suspended). Final=[{string.Join(", ", finalSnaps)}]");
        ctx.Assert(completed,
            string.Create(CultureInfo.InvariantCulture, $"Expected unpinned 'fuelrod' craft to complete without being cancelled by suspended sibling 'fuelrod#{concreteHash}' (before={before}, after={CountStorage("fuelrod".ToIdentifier())}). Final=[{string.Join(", ", finalSnaps)}]"));
    }

    private static IEnumerable<GameTestWait?> WaitForFabricatorPowerLossYield(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        PreserveConfig(ctx);
        TrackCreatedItemsForCleanup(ctx, "weldingtool");

        var fab = FindFabricator(ctx, "weldingtool");
        float originalSpeed = fab.FabricationSpeed;
        float originalMinVoltage = fab.MinVoltage;
        fab.FabricationSpeed = 0.5f;
        ctx.OnCleanup(() =>
        {
            if (fab.Item != null && !fab.Item.Removed)
            {
                fab.MinVoltage = originalMinVoltage;
                fab.FabricationSpeed = originalSpeed;
                FabricatorAccess.CancelFabricating(fab);
            }
        });

        Character? bot = null;
        var getBot = QueueTempCrewBot(ctx, "PowerLossBot", fab.Item.WorldPosition, "mechanical", 100f);
        yield return GameTestWait.Until(() => (bot = getBot()) != null, 5f, "builder bot spawned");

        var steelPrefab = ctx.RequireItemPrefab("steel");
        var container = FindAccessibleContainer(ctx, bot!, steelPrefab, fab.Item.WorldPosition, minEmptySlots: 4);
        var ingHandles = SpawnIngredientsForRecipe(ctx, fab, "weldingtool", container!);
        yield return GameTestWait.Until(() => ingHandles.TrueForAll(h => h.IsSpawned), 5f, "weldingtool ingredients spawned");

        int botCharId = CrewHelpers.GetCharacterKey(bot!.Info!);
        int before = CountStorage("weldingtool".ToIdentifier());
        var cfg = new AutoBuildConfig { Enabled = true };
        cfg.Entries.Add(new AutoBuildEntry("weldingtool", minCount: before + 1, preferredBotCharacterId: botCharId));
        AutoBuildRegistry.SetConfig(cfg);
        ItemIndex.Rebuild();
        UpdateScheduler.Wake(AutoBuildCoordinator.ScanTaskId);

        Guid jobId = Guid.Empty;
        yield return GameTestWait.Until(() =>
        {
            var job = AutoBuildCoordinator.GetJobForBot(bot.ID);
            if (job != null && job.Phase == AutoBuildJobPhase.WaitingForFabricator && job.FabricationStarted && fab.IsActive)
            {
                jobId = job.Id;
                return true;
            }
            return false;
        }, 20f, "bot enters WaitingForFabricator");

        // Place bot > DefaultReach (100px) from the fabricator center while still within CanInteractWith reach.
        Vector2 farPos = fab.Item.WorldPosition + new Vector2(130f, 0f);
        bot.TeleportTo(farPos);
        if (!bot.CanInteractWith(fab.Item, checkLinked: false))
        {
            farPos = fab.Item.WorldPosition + new Vector2(-130f, 0f);
            bot.TeleportTo(farPos);
        }
        yield return GameTestWait.Frames(2);

        float distBeforeCut = Vector2.Distance(bot.WorldPosition, fab.Item.WorldPosition);
        bool canInteractBeforeCut = bot.CanInteractWith(fab.Item, checkLinked: false);
        ctx.Assert(distBeforeCut > AIObjectiveGetItem.DefaultReach,
            string.Create(CultureInfo.InvariantCulture, $"Expected test setup to place bot > DefaultReach ({AIObjectiveGetItem.DefaultReach}px) from fabricator, got {distBeforeCut:F1}px."));
        ctx.Assert(canInteractBeforeCut,
            string.Create(CultureInfo.InvariantCulture, $"Expected bot at {distBeforeCut:F1}px from fabricator to satisfy CanInteractWith."));

        // Cut power to the fabricator so FabricatorAccess.IsPaused(fab) becomes true.
        fab.MinVoltage = 100f;
        yield return GameTestWait.Until(() => FabricatorAccess.IsPaused(fab), 5f, "fabricator pauses on power loss");

        // Wait up to 15s for the bot to yield after PowerLossYieldSeconds (10s).
        bool yielded = false;
        float yieldDeadline = (float)Timing.TotalTimeUnpaused + 15f;
        while (Timing.TotalTimeUnpaused < yieldDeadline)
        {
            if (AutoBuildCoordinator.GetJobForBot(bot.ID) == null)
            {
                yielded = true;
                break;
            }
            yield return GameTestWait.Frames(2);
        }

        var jobAtYield = AutoBuildCoordinator.GetJob(jobId);
        float distAtYield = Vector2.Distance(bot.WorldPosition, fab.Item.WorldPosition);
        ctx.Assert(yielded,
            string.Create(CultureInfo.InvariantCulture, $"Expected bot waiting at {distAtYield:F1}px (paused={FabricatorAccess.IsPaused(fab)}, powerLostSince={jobAtYield?.PowerLostSince:F1}) to yield after power loss > {AutoBuildObjective.PowerLossYieldSeconds}s."));
        ctx.Assert(jobAtYield != null && !jobAtYield.AssignedBotId.HasValue,
            $"Expected job {jobId} to remain active and unassigned after power-loss yield (phase={jobAtYield?.Phase}, assignedBot={jobAtYield?.AssignedBotId}).");

        // Restore power and shorten remaining craft time (FabricationSpeed is only read at StartFabricating);
        // verify the craft finishes and output is collected & stored.
        fab.MinVoltage = originalMinVoltage;
        var timeUntilReadyField = HarmonyLib.AccessTools.Field("Barotrauma.Items.Components.Fabricator:timeUntilReady");
        ctx.Assert(timeUntilReadyField != null, "Expected Fabricator.timeUntilReady field to exist.");
        if (timeUntilReadyField!.GetValue(fab) is float remaining && remaining > 0.5f)
        {
            timeUntilReadyField.SetValue(fab, 0.5f);
        }
        bool storedAfterRestore = false;
        float restoreDeadline = (float)Timing.TotalTimeUnpaused + 25f;
        while (Timing.TotalTimeUnpaused < restoreDeadline)
        {
            if (CountStorage("weldingtool".ToIdentifier()) >= before + 1)
            {
                storedAfterRestore = true;
                break;
            }
            yield return GameTestWait.Frames(2);
        }

        if (!storedAfterRestore)
        {
            var postJob = AutoBuildCoordinator.GetJob(jobId);
            int outCount = fab.OutputContainer?.Inventory?.AllItems?.Count(it => it != null && !it.Removed && it.Prefab.Identifier == "weldingtool".ToIdentifier()) ?? 0;
            ctx.Info(string.Create(CultureInfo.InvariantCulture, $"DIAG restore: storage={CountStorage("weldingtool".ToIdentifier())}/{before + 1}, fabActive={fab.IsActive}, fabHasPower={fab.HasPower}, fabPaused={FabricatorAccess.IsPaused(fab)}, jobPhase={postJob?.Phase}, assignedBot={postJob?.AssignedBotId}, produced={postJob?.ProducedItemIds.Count}, fabOutCount={outCount}, botObj={(bot.AIController as HumanAIController)?.ObjectiveManager?.CurrentObjective?.ToString() ?? "null"}"));
        }
        ctx.Assert(storedAfterRestore, "weldingtool collected and stored after power restored");
    }

    private static IEnumerable<GameTestWait?> QualityReplaceMultiOutputFailure(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        PreserveConfig(ctx);
        TrackCreatedItemsForCleanup(ctx, "weldingtool");
        TrackCreatedItemsForCleanup(ctx, "steel");
        TrackCreatedItemsForCleanup(ctx, "plastic");

        var fab = FindFabricator(ctx, "weldingtool");
        var decon = FindNormalDeconstructor(ctx);
        float originalSpeed = fab.FabricationSpeed;
        fab.FabricationSpeed = 0.2f;
        ctx.OnCleanup(() =>
        {
            if (fab.Item != null && !fab.Item.Removed)
            {
                fab.FabricationSpeed = originalSpeed;
                FabricatorAccess.CancelFabricating(fab);
            }
        });

        Character? bot = null;
        var getBot = QueueTempCrewBot(ctx, "MultiOutCrafter", fab.Item.WorldPosition, "mechanical", 100f);
        yield return GameTestWait.Until(() => (bot = getBot()) != null, 5f, "master crafter spawned");

        var toolPrefab = ctx.RequireItemPrefab("weldingtool");
        var container = FindAccessibleContainer(ctx, bot!, toolPrefab, fab.Item.WorldPosition, minEmptySlots: 5);

        var q0Tool = SpawnInContainer(ctx, "weldingtool", container, quality: 0, condition: 50f);
        var spawnedIngs = SpawnIngredientsForRecipe(ctx, fab, "weldingtool", container!);
        yield return GameTestWait.Until(() => q0Tool.IsSpawned && spawnedIngs.TrueForAll(h => h.IsSpawned), 5f, "items spawned");

        int existingCount = CountStorage("weldingtool".ToIdentifier());
        var cfg = new AutoBuildConfig { Enabled = true, QualityThresholdPercent = 50 };
        cfg.Entries.Add(new AutoBuildEntry("weldingtool", minCount: existingCount, maxCount: null, includeEquipped: false, replaceLowerQuality: true));
        AutoBuildRegistry.SetConfig(cfg);
        ItemIndex.Rebuild();
        UpdateScheduler.Wake(AutoBuildCoordinator.ScanTaskId);

        // Wait until the real QualityReplace job has started fabricating.
        Guid jobId = Guid.Empty;
        yield return GameTestWait.Until(() =>
        {
            var j = AutoBuildCoordinator.GetJobForBot(bot!.ID);
            if (j != null &&
                j.Kind == AutoBuildActionKind.QualityReplace &&
                j.Phase == AutoBuildJobPhase.WaitingForFabricator &&
                j.FabricationStarted &&
                fab.IsActive)
            {
                jobId = j.Id;
                return true;
            }
            return false;
        }, 25f, "QualityReplace job starts fabricating");

        // Simulate a multi-output batch of 2 failed Q0 rolls: out1 in Fabricator.OutputContainer
        // (Humpback's fabricator output has capacity 1) and out2 in the nearby cabinet.
        var out1 = SpawnInContainer(ctx, "weldingtool", fab.OutputContainer, quality: 0, condition: 100f);
        var out2 = SpawnInContainer(ctx, "weldingtool", container, quality: 0, condition: 100f);
        yield return GameTestWait.Until(() => out1.IsSpawned && out2.IsSpawned, 5f, "failed batch outputs spawned");

        var o1Pre = out1.Value!;
        var o2Pre = out2.Value!;
        ctx.Assert(o1Pre.ParentInventory == fab.OutputContainer.Inventory && o2Pre.ParentInventory == container!.Inventory,
            $"Expected out1 in fab.OutputContainer and out2 in cabinet, got out1={o1Pre.ParentInventory?.Owner?.ToString() ?? "floor"}, out2={o2Pre.ParentInventory?.Owner?.ToString() ?? "floor"}.");

        var job = AutoBuildCoordinator.GetJob(jobId);
        ctx.Assert(job != null, "Expected QualityReplace job to still be active.");
        FabricatorAccess.CancelFabricating(fab);
        job!.ProducedItemIds.Clear();
        job.ProducedItemIds.Add(out1.Value!.ID);
        job.ProducedItemIds.Add(out2.Value!.ID);
        job.Phase = AutoBuildJobPhase.CollectingOutput;

        // Wait for the job to finish handling the failed multi-output batch.
        yield return GameTestWait.Until(
            () => AutoBuildCoordinator.GetJob(jobId) == null,
            25f,
            "QualityReplace multi-output failure job completes");

        // Neither failed output may remain abandoned inside Fabricator.OutputContainer,
        // and both must have been handled as failed outputs (removed, in deconstructor, or dropped on the floor — NOT stored in a cabinet).
        var abandonedInFab = fab.OutputContainer.Inventory.AllItems
            .Where(it => it != null && !it.Removed && it.Prefab.Identifier == "weldingtool".ToIdentifier())
            .ToList();
        var o1 = out1.Value!;
        var o2 = out2.Value!;
        string diag = $"out1(id={o1.ID}, removed={o1.Removed}, container={o1.ParentInventory?.Owner?.ToString() ?? "floor"}), out2(id={o2.ID}, removed={o2.Removed}, container={o2.ParentInventory?.Owner?.ToString() ?? "floor"}), deconActive={decon.IsActive}";
        ctx.Assert(abandonedInFab.Count == 0,
            $"Expected Fabricator.OutputContainer to be empty after failed multi-output QualityReplace, but found {abandonedInFab.Count} weldingtool(s). [{diag}]");
        bool out2HandledAsFailure = o2.Removed || o2.ParentInventory == null || o2.ParentInventory.Owner == decon.Item;
        ctx.Assert(out2HandledAsFailure,
            $"Expected second failed output (out2) to be removed, in deconstructor, or dropped on the floor (not abandoned or stored). [{diag}]");
    }

    private static IEnumerable<GameTestWait?> DisallowedDeviceContainers(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        var fab = FindFabricator(ctx, "weldingtool");
        var hull = fab.Item.CurrentHull;
        ctx.Assert(hull != null, "Expected fabricator to be inside a hull.");

        Character? bot = null;
        var getBot = QueueTempCrewBot(ctx, "FilterCheckBot", fab.Item.WorldPosition, "mechanical", 50f);
        yield return GameTestWait.Until(() => (bot = getBot()) != null, 5f, "check bot spawned");

        var sub = Submarine.MainSub;
        var spawnWorldPos = fab.Item.WorldPosition;

        var scooterHandle = ctx.SpawnItem("underwaterscooter", spawnWorldPos);
        var shellHandle = ctx.SpawnItem("railgunshell", spawnWorldPos);

        var existingDcLoader = Item.ItemList.Find(it =>
            !it.Removed &&
            it.Submarine == sub &&
            it.HasTag("depthchargeammosource".ToIdentifier()) &&
            it.GetComponent<ItemContainer>() != null);
        SpawnHandle<Item>? spawnedDcLoaderHandle = null;
        if (existingDcLoader == null)
        {
            spawnedDcLoaderHandle = ctx.SpawnItem("depthchargeloader", spawnWorldPos);
        }

        yield return GameTestWait.Until(
            () => scooterHandle.IsSpawned && shellHandle.IsSpawned && (existingDcLoader != null || spawnedDcLoaderHandle!.IsSpawned),
            5f,
            "device containers spawned");

        var scooter = scooterHandle.Value!;
        var shell = shellHandle.Value!;
        var dcLoader = existingDcLoader ?? spawnedDcLoaderHandle!.Value!;

        var scooterCont = scooter.GetComponent<ItemContainer>();
        var shellCont = shell.GetComponent<ItemContainer>();
        var dcLoaderCont = dcLoader.GetComponent<ItemContainer>();
        ctx.Assert(scooterCont != null && shellCont != null && dcLoaderCont != null,
            "Expected underwaterscooter, railgunshell, and depthchargeloader to have ItemContainers.");

        var batteryHandle = SpawnInContainer(ctx, "batterycell", scooterCont!);
        var c4Handle = SpawnInContainer(ctx, "c4block", shellCont!);
        var dcShellHandle = SpawnInContainer(ctx, "depthchargeshell", dcLoaderCont!);
        yield return GameTestWait.Until(
            () => batteryHandle.IsSpawned && c4Handle.IsSpawned && dcShellHandle.IsSpawned,
            5f,
            "items spawned inside device containers");

        var battery = batteryHandle.Value!;
        var c4 = c4Handle.Value!;
        var dcShell = dcShellHandle.Value!;
        var allowedSubs = SubmarineHelpers.GetAllowedSubmarines();

        var failures = new List<string>();
        if (!AutoBuildHelpers.IsDisallowedStorageContainer(scooter)) { failures.Add("IsDisallowedStorageContainer(underwaterscooter)=false"); }
        if (!AutoBuildHelpers.IsDisallowedStorageContainer(shell)) { failures.Add("IsDisallowedStorageContainer(railgunshell)=false"); }
        if (!AutoBuildHelpers.IsDisallowedStorageContainer(dcLoader)) { failures.Add("IsDisallowedStorageContainer(depthchargeloader)=false"); }

        if (AutoBuildHelpers.IsAllowedStorageItem(battery, allowedSubs)) { failures.Add("IsAllowedStorageItem(batterycell in underwaterscooter)=true"); }
        if (AutoBuildHelpers.IsAllowedStorageItem(c4, allowedSubs)) { failures.Add("IsAllowedStorageItem(c4block in railgunshell)=true"); }
        if (AutoBuildHelpers.IsAllowedStorageItem(dcShell, allowedSubs)) { failures.Add("IsAllowedStorageItem(depthchargeshell in depthchargeloader)=true"); }

        if (AutoBuildHelpers.IsAllowedIngredientItem(battery, bot!, targetFabricator: null, allowedSubs, allowZeroCondition: false)) { failures.Add("IsAllowedIngredientItem(batterycell in underwaterscooter)=true"); }
        if (AutoBuildHelpers.IsAllowedIngredientItem(c4, bot!, targetFabricator: null, allowedSubs, allowZeroCondition: false)) { failures.Add("IsAllowedIngredientItem(c4block in railgunshell)=true"); }
        if (AutoBuildHelpers.IsAllowedIngredientItem(dcShell, bot!, targetFabricator: null, allowedSubs, allowZeroCondition: false)) { failures.Add("IsAllowedIngredientItem(depthchargeshell in depthchargeloader)=true"); }

        ctx.Assert(failures.Count == 0, $"Disallowed device container checks failed: {string.Join("; ", failures)}");
    }

    private static IEnumerable<GameTestWait?> StoreOutputSkipsHazardousContainer(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        PreserveConfig(ctx);

        var fab = FindFabricator(ctx, "weldingtool");
        var fabHull = fab.Item.CurrentHull;
        ctx.Assert(fabHull != null, "Expected fabricator to be inside a hull.");

        var fabOutCont = fab.Item.GetComponent<Fabricator>()?.OutputContainer;
        ctx.Assert(fabOutCont != null, "Expected fabricator OutputContainer.");

        Character? bot = null;
        var getBot = QueueTempCrewBot(ctx, "HazardStoreBot", fab.Item.WorldPosition, "mechanical", 100f);
        yield return GameTestWait.Until(() => (bot = getBot()) != null, 5f, "builder bot spawned");

        // Wait until the bot is settled inside the fabricator hull
        yield return GameTestWait.Until(() => bot!.Submarine == Submarine.MainSub && bot.CurrentHull != null, 5f, "bot settled in sub");

        // Pick a craftable item whose first FindSuitableContainer result is in a DIFFERENT hull from the fabricator.
        string[] candidatePrefabs = ["weldingtool", "oxygentank", "wrench", "screwdriver", "batterycell", "bandages"];
        string? chosenPrefabId = null;
        Item? preferredContainer = null;
        Hull? floodedHull = null;

        foreach (string candidateId in candidatePrefabs)
        {
            var candPrefab = ctx.RequireItemPrefab(candidateId);
            var candFab = Item.ItemList
                .Where(it => !it.Removed && it.Submarine == Submarine.MainSub && it.Condition > 0f)
                .Select(it => it.GetComponent<Fabricator>())
                .FirstOrDefault(f => f != null &&
                                     f.InputContainer != null &&
                                     f.OutputContainer != null &&
                                     AutoBuildHelpers.FindRecipeForFabricator(candPrefab, f, checker: null, out _) != null);
            if (candFab == null || candFab.Item.CurrentHull == null) { continue; }

            var probeHandle = SpawnInContainer(ctx, candidateId, candFab.OutputContainer);
            yield return GameTestWait.Until(() => probeHandle.IsSpawned, 5f, $"probe {candidateId} spawned");
            var probe = probeHandle.Value!;

            var ignored = new List<Item>();
            int idx = 0;
            Item? target = null;
            int guard = 0;
            while (!HumanAIController.FindSuitableContainer(bot!, probe, ignored, ref idx, out target) && guard++ < 500)
            { }

            if (target != null &&
                !AutoBuildHelpers.IsDisallowedStorageContainer(target) &&
                target.CurrentHull != null &&
                target.CurrentHull != candFab.Item.CurrentHull &&
                target.Submarine == Submarine.MainSub)
            {
                chosenPrefabId = candidateId;
                preferredContainer = target;
                floodedHull = target.CurrentHull;
                fab = candFab;
                fabHull = candFab.Item.CurrentHull;
            }

            // Despawn probe so it doesn't count toward stock or fill the output slot
            if (!probe.Removed)
            {
                Entity.Spawner?.AddEntityToRemoveQueue(probe);
            }
            yield return GameTestWait.Until(() => probe.Removed, 5f, $"probe {candidateId} removed");

            if (chosenPrefabId != null) { break; }
        }

        ctx.Assert(chosenPrefabId != null && preferredContainer != null && floodedHull != null,
            "Could not find a craftable prefab whose first preferred container is in a different hull from its fabricator.");

        TrackCreatedItemsForCleanup(ctx, chosenPrefabId!);

        // Flood the preferred container's hull (and pause pumps in it so it stays flooded), restoring in cleanup.
        float origWaterVolume = floodedHull!.WaterVolume;
        var hullPumps = Item.ItemList
            .Where(it => !it.Removed && it.CurrentHull == floodedHull)
            .Select(it => it.GetComponent<Pump>())
            .Where(p => p != null)
            .Select(p => (Pump: p!, WasActive: p!.IsActive, OrigTarget: p.TargetLevel))
            .ToList();

        ctx.OnCleanup(() =>
        {
            floodedHull.WaterVolume = origWaterVolume;
            foreach (var (pump, wasActive, origTarget) in hullPumps)
            {
                if (!pump.Item.Removed)
                {
                    pump.TargetLevel = origTarget;
                    pump.IsActive = wasActive;
                }
            }
        });

        foreach (var (pump, _, _) in hullPumps)
        {
            pump.TargetLevel = 100f;
            pump.IsActive = false;
        }
        floodedHull.WaterVolume = floodedHull.Volume;

        yield return GameTestWait.Until(
            () => HullSafetyHelpers.IsHullHazardous(floodedHull, bot!),
            5f,
            "preferred container hull flagged hazardous");

        // Ensure there is a safe dry fallback container in a non-hazardous hull (fabricator's hull).
        var safeContainer = Item.ItemList
            .Where(it => !it.Removed && it.Submarine == Submarine.MainSub && it.CurrentHull == fabHull && !AutoBuildHelpers.IsDisallowedStorageContainer(it))
            .Select(it => it.GetComponent<ItemContainer>())
            .FirstOrDefault(c => c != null && !c.Inventory.IsFull(takeStacksIntoAccount: false));
        ctx.Assert(safeContainer != null, "Expected at least one safe dry container with free slots in the fabricator hull.");

        var prefabId = chosenPrefabId!.ToIdentifier();
        var existingIds = Item.ItemList
            .Where(it => !it.Removed && it.Prefab.Identifier == prefabId)
            .Select(it => it.ID)
            .ToHashSet();

        // Spawn recipe ingredients into the fabricator's input container (or nearby container)
        var ingHandle = SpawnIngredientsForRecipe(ctx, fab, chosenPrefabId!, safeContainer!);
        yield return GameTestWait.Until(() => ingHandle.TrueForAll(h => h.IsSpawned), 5f, "ingredients spawned");

        int existingCount = CountStorage(prefabId);
        var cfg = new AutoBuildConfig { Enabled = true };
        cfg.Entries.Add(new AutoBuildEntry(chosenPrefabId!, minCount: existingCount + 1));
        AutoBuildRegistry.SetConfig(cfg);
        ItemIndex.Rebuild();
        UpdateScheduler.Wake(AutoBuildCoordinator.ScanTaskId);

        Item? crafted = null;
        float deadline = (float)Timing.TotalTimeUnpaused + 55f;
        while ((float)Timing.TotalTimeUnpaused < deadline)
        {
            // Keep the test hull flooded during fabrication/storage
            floodedHull.WaterVolume = floodedHull.Volume;

            var candidate = Item.ItemList.Find(it =>
                !it.Removed &&
                it.Prefab.Identifier == prefabId &&
                !existingIds.Contains(it.ID));
            if (candidate != null)
            {
                // Wait until the job finishes storing/dropping it (not held by bot, not inside fabricator output)
                bool inFabOutput = candidate.ParentInventory?.Owner == fab.Item;
                bool heldByBot = candidate.GetRootInventoryOwner() == bot;
                if (!inFabOutput && !heldByBot)
                {
                    crafted = candidate;
                    break;
                }
            }
            yield return null;
        }

        ctx.Assert(crafted != null,
            $"Timed out waiting for crafted {chosenPrefabId} to leave the fabricator and bot.");

        var ownerEntity = crafted!.ParentInventory?.Owner;
        var ownerItem = ownerEntity as Item;
        string diag = $"prefab={chosenPrefabId}, preferredContainer={preferredContainer!.Name} (hull={floodedHull.RoomName}), craftedContainer={ownerItem?.Name ?? ownerEntity?.ToString() ?? "FLOOR"}, craftedHull={ownerItem?.CurrentHull?.RoomName ?? crafted.CurrentHull?.RoomName ?? "null"}";

        ctx.Assert(crafted.ParentInventory != null,
            $"Expected crafted {chosenPrefabId} to be stored in a safe dry container, NOT dropped on the floor. [{diag}]");
        ctx.Assert(ownerItem != null && ownerItem != preferredContainer && ownerItem.CurrentHull != floodedHull && !HullSafetyHelpers.IsHullHazardous(ownerItem.CurrentHull, bot!),
            $"Expected crafted {chosenPrefabId} to be stored inside a safe dry container (not the flooded preferred container). [{diag}]");
    }

    private static IEnumerable<GameTestWait?> IngredientAcrossHullBoundary(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        PreserveConfig(ctx);
        TrackCreatedItemsForCleanup(ctx, "weldingtool");

        var fab = FindFabricator(ctx, "weldingtool");
        var fabHull = fab.Item.CurrentHull;
        ctx.Assert(fabHull != null, "Expected fabricator to be inside a hull.");

        // Find a door separating two adjacent hulls (left/right boundary) with distinct RoomNames, preferring one touching fabHull.
        var doors = Item.ItemList
            .Where(it => !it.Removed && it.Submarine == Submarine.MainSub)
            .Select(it => it.GetComponent<Door>())
            .Where(d => d != null &&
                        !d.IsHorizontal &&
                        d.LinkedGap != null &&
                        d.LinkedGap.linkedTo.Count >= 2 &&
                        d.LinkedGap.linkedTo[0] is Hull h0 &&
                        d.LinkedGap.linkedTo[1] is Hull h1 &&
                        h0 != h1 &&
                        h0.RoomName != h1.RoomName)
            .OrderByDescending(d => d!.LinkedGap!.linkedTo.Contains(fabHull!))
            .ToList();

        Door? door = null;
        Hull? hullA = null;
        Hull? hullB = null;
        Vector2 cabWorldPos = Vector2.Zero;
        Vector2 botWorldPos = Vector2.Zero;

        foreach (var d in doors)
        {
            var h0 = (Hull)d!.LinkedGap!.linkedTo[0];
            var h1 = (Hull)d.LinkedGap.linkedTo[1];
            float seamX = d.Item.WorldPosition.X;
            float y = d.Item.WorldPosition.Y - 12f;

            foreach (float sign in new[] { 1f, -1f })
            {
                var posA = new Vector2(seamX - sign * 32f, y);
                var posB = new Vector2(seamX + sign * 32f, y);
                var fA = Hull.FindHull(posA, useWorldCoordinates: true);
                var fB = Hull.FindHull(posB, useWorldCoordinates: true);
                if (fA != null && fB != null && fA != fB && fA.RoomName != fB.RoomName)
                {
                    door = d;
                    hullA = fA;
                    hullB = fB;
                    botWorldPos = posA;
                    cabWorldPos = posB;
                    break;
                }
            }
            if (door != null) { break; }
        }
        ctx.Assert(door != null && hullA != null && hullB != null,
            $"Expected at least one door with distinct left/right hulls on MainSub. [candidateDoors={doors.Count}]");

        bool origOpen = door!.IsOpen;
        float origOpenState = door.OpenState;
        float origStuck = door.Stuck;
        door.IsOpen = true;
        door.OpenState = 1f;
        door.Stuck = 100f;
        ctx.OnCleanup(() =>
        {
            if (!door.Item.Removed)
            {
                door.Stuck = origStuck;
                door.IsOpen = origOpen;
                door.OpenState = origOpenState;
            }
        });

        // Give the opened door a few frames to update gap state / collider.
        yield return GameTestWait.Frames(5);

        // Spawn a cabinet right inside hullB next to the open doorway.
        var cabHandle = ctx.SpawnItem("steelcabinet", cabWorldPos);
        yield return GameTestWait.Until(() => cabHandle.IsSpawned, 5f, "boundary cabinet spawned");
        var cabinet = cabHandle.Value!;
        var cabCont = cabinet.GetComponent<ItemContainer>();
        ctx.Assert(cabCont != null, "Expected spawned steelcabinet to have an ItemContainer.");

        // Spawn a pinned bot in hullA right across the open doorway.
        Character? bot = null;
        var getBot = QueueTempCrewBot(ctx, "BoundaryBot", botWorldPos, "mechanical", 100f);
        yield return GameTestWait.Until(() => (bot = getBot()) != null, 5f, "boundary bot spawned");
        yield return GameTestWait.Until(() => bot!.Submarine == Submarine.MainSub && bot.CurrentHull != null, 5f, "bot settled");

        // Ensure the door is still open and bot is positioned cleanly inside hullA (away from the seam) right before the check.
        if (!door.IsOpen || door.OpenState < 1f)
        {
            door.IsOpen = true;
            door.OpenState = 1f;
        }
        bot!.TeleportTo(botWorldPos);
        yield return GameTestWait.Until(() => bot.CanInteract, 5f, "boundary bot can interact");
        yield return GameTestWait.Frames(1);
        float dist = Vector2.Distance(bot.WorldPosition, cabinet.WorldPosition);
        ctx.Assert(cabinet.CurrentHull != null && bot.CurrentHull != cabinet.CurrentHull,
            string.Create(CultureInfo.InvariantCulture, $"Expected bot ({bot.CurrentHull?.RoomName}) and cabinet ({cabinet.CurrentHull?.RoomName}) to be in different hulls. [dist={dist:F1}]"));
        var visHit = Submarine.CheckVisibility(bot.SimPosition, cabinet.SimPosition, ignoreLevel: true);
        ctx.Assert(bot.CanInteractWith(cabinet, out float distToItem, checkLinked: false),
            string.Create(CultureInfo.InvariantCulture, $"Expected bot.CanInteractWith(cabinet, checkLinked: false) to be true across open doorway. [dist={dist:F1}, distToItem={distToItem:F1}, interactDist={cabinet.InteractDistance:F1}, botCanInteract={bot.CanInteract}, cabInteractable={cabinet.IsInteractable(bot)}, doorOpen={door.IsOpen}, openState={door.OpenState:F2}, isHoriz={door.IsHorizontal}, doorBodyEnabled={door.Item.body?.Enabled}, visHit={visHit?.UserData}, botHull={bot.CurrentHull?.RoomName}, cabHull={cabinet.CurrentHull?.RoomName}]"));

        // Put the exact ingredients for weldingtool inside the boundary cabinet.
        var spawnedIngs = SpawnIngredientsForRecipe(ctx, fab, "weldingtool", cabCont!);
        yield return GameTestWait.Until(() => spawnedIngs.TrueForAll(h => h.IsSpawned), 5f, "ingredients spawned in boundary cabinet");
        var ingItems = spawnedIngs.Select(h => h.Value!).ToList();

        int existingCount = CountStorage("weldingtool".ToIdentifier());
        var cfg = new AutoBuildConfig { Enabled = true };
        cfg.Entries.Add(new AutoBuildEntry("weldingtool", minCount: existingCount + 1)
        {
            PreferredBotCharacterId = CrewHelpers.GetCharacterKey(bot.Info)
        });
        AutoBuildRegistry.SetConfig(cfg);
        ItemIndex.Rebuild();
        UpdateScheduler.Wake(AutoBuildCoordinator.ScanTaskId);

        // Before the fix, the bot spins in an infinite AIObjectiveGoTo loop at the doorway and never grabs the ingredient.
        yield return GameTestWait.Until(
            () => ingItems.Exists(it => it.Removed || it.GetRootInventoryOwner() == bot || it.GetRootInventoryOwner() == fab.Item),
            12f,
            "bot grabbed ingredient across hull boundary");
    }

    private static IEnumerable<GameTestWait?> RecycleAmmoBoxWithAutoDeconstructEnabled(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        PreserveConfig(ctx);
        TrackCreatedItemsForCleanup(ctx, "coilgunammobox");
        TrackCreatedItemsForCleanup(ctx, "lead");

        AutoDeconstructSettings.SetDeconstructEmptyAmmoBoxesForTesting(enabled: true);
        ctx.OnCleanup(() => AutoDeconstructSettings.SetDeconstructEmptyAmmoBoxesForTesting(enabled: null));

        var fab = FindFabricator(ctx, "coilgunammobox");
        var ammoPrefab = ctx.RequireItemPrefab("coilgunammobox");
        AutoBuildHelpers.CollectRecipesForFabricator(ammoPrefab, fab, checker: null, out var unlocked, out _);
        var recycleRecipe = unlocked.Find(AutoBuildHelpers.IsRecycleRecipe);
        ctx.Assert(recycleRecipe != null, "coilgunammobox must expose a recycle fabricator recipe.");

        Character? bot = null;
        var getBot = QueueTempCrewBot(ctx, "AmmoRecycleADBot", fab.Item.WorldPosition, "weapons", 100f);
        yield return GameTestWait.Until(
            () => (bot = getBot()) != null && bot.Submarine == Submarine.MainSub && bot.CurrentHull != null,
            8f,
            "bot spawned aboard");

        var container = FindAccessibleContainer(ctx, bot!, itemToFit: null, fab.Item.WorldPosition, minEmptySlots: 4);
        var spawnedHandles = new List<SpawnHandle<Item>>();
        var emptyHandle = SpawnInContainer(ctx, "coilgunammobox", container, condition: 0f);
        spawnedHandles.Add(emptyHandle);
        foreach (var req in recycleRecipe!.RequiredItems)
        {
            if (req.ItemPrefabs.Any(p => p.Identifier == ammoPrefab.Identifier)) { continue; }
            var p = req.ItemPrefabs.FirstOrDefault();
            if (p == null) { continue; }
            for (int i = 0; i < req.Amount; i++)
            {
                spawnedHandles.Add(SpawnInContainer(ctx, p.Identifier.Value, container));
            }
        }
        yield return GameTestWait.Until(() => spawnedHandles.TrueForAll(h => h.IsSpawned), 5f, "spent box and recycle ingredients spawned");

        var emptyBox = emptyHandle.Value!;
        emptyBox.Condition = 0f;

        int before = CountStorage("coilgunammobox".ToIdentifier());
        var cfg = new AutoBuildConfig { Enabled = true };
        cfg.Entries.Add(new AutoBuildEntry("coilgunammobox", minCount: before + 1));
        AutoBuildRegistry.SetConfig(cfg);
        ItemIndex.Rebuild();
        UpdateScheduler.Wake("AutoDeconstructCoordinator");
        UpdateScheduler.Wake(AutoBuildCoordinator.ScanTaskId);

        // Let AutoDeconstruct scan at least once before checking that the spent box stays unprotected? No, stays protected!
        yield return GameTestWait.Seconds(3f);

        ctx.Assert(!Item.DeconstructItems.Contains(emptyBox),
            "Expected 0% coilgunammobox needed for an active Auto-Build recycle entry NOT to be marked in Item.DeconstructItems.");

        yield return GameTestWait.Until(
            () => CountStorage("coilgunammobox".ToIdentifier()) >= before + 1,
            35f,
            "coilgunammobox recycled by Auto-Build while Auto-Deconstruct is enabled");
    }

    private static IEnumerable<GameTestWait?> MpActiveBotSyncAndFiredExclusion(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        var baseBot = ctx.RequireBot();
        var crewManager = GameMain.GameSession?.CrewManager;
        ctx.Assert(crewManager != null, "Expected active CrewManager.");

        Character? tempBot = null;
        var getBot = QueueTempCrewBot(ctx, "MpParityBot", baseBot.WorldPosition, "mechanical", 50f);
        yield return GameTestWait.Until(
            () => (tempBot = getBot()) != null && tempBot.Submarine != null && tempBot.CurrentHull != null,
            8f,
            "temp crew bot spawned");
        ctx.Assert(tempBot != null && tempBot.Info != null, "temp crew bot should have CharacterInfo.");

        ctx.OnCleanup(() => AutoBuildNetworking.ResetClientSession());

        // 1. Active crew bot is eligible; firing (RemoveCharacterInfo) excludes it on both Client and Server.
        ctx.Assert(AutoBuildHelpers.IsCrewBotCandidate(tempBot), "Spawned crew bot should be an Auto-Build candidate.");
        crewManager!.RemoveCharacterInfo(tempBot!.Info!);
        ctx.Assert(!AutoBuildHelpers.IsCrewBotCandidate(tempBot),
            "Bot removed via CrewManager.RemoveCharacterInfo must be excluded by IsCrewBotCandidate.");

        // 2. Client-synced active Auto-Build bot IDs set/clear cleanly and CSV round-trips.
        ctx.Assert(!AutoBuildNetworking.IsClientBotBuilding(tempBot.ID),
            "Fresh client session should not mark tempBot as building.");
        AutoBuildNetworking.ApplyClientSyncedActiveBots([tempBot.ID, 42, 42, 0]);
        ctx.Assert(AutoBuildNetworking.IsClientBotBuilding(tempBot.ID) && AutoBuildNetworking.IsClientBotBuilding(42),
            "ApplyClientSyncedActiveBots should mark synced bot IDs as building.");
        ctx.Assert(!AutoBuildNetworking.IsClientBotBuilding(0),
            "Zero bot ID must never be tracked as building.");

        string csv = AutoBuildNetworking.FormatBotIdsCsv([tempBot.ID, 42, 42, 0]);
        var parsed = AutoBuildNetworking.ParseBotIdsCsv(csv);
        ctx.Assert(parsed.Count == 2 && parsed.Contains(tempBot.ID) && parsed.Contains(42),
            $"Expected CSV round-trip to preserve [{tempBot.ID}, 42], got '{csv}' -> [{string.Join(',', parsed)}].");

        AutoBuildNetworking.ResetClientSession();
        ctx.Assert(!AutoBuildNetworking.IsClientBotBuilding(tempBot.ID),
            "ResetClientSession must clear client-synced active Auto-Build bot IDs.");
    }

    private static IEnumerable<GameTestWait?> NoCollectorOrAutoTempDuringEnemies(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        PreserveConfig(ctx);

        var fab = FindFabricator(ctx, "steel");
        var reactorItem = Item.ItemList.Find(i =>
            !i.Removed && i.Submarine == Submarine.MainSub && i.GetComponent<Reactor>() != null);
        ctx.Assert(reactorItem != null, "Expected an onboard Reactor.");
        var reactor = reactorItem!.GetComponent<Reactor>()!;
        bool prevAutoTemp = reactor.AutoTemp;
        bool prevPowerOn = reactor.PowerOn;
        ctx.OnCleanup(() =>
        {
            reactor.AutoTemp = prevAutoTemp;
            reactor.PowerOn = prevPowerOn;
        });

        reactor.PowerOn = true;
        reactor.AutoTemp = false;

        Character? bot = null;
        var getBot = QueueTempCrewBot(ctx, "EnemyGuardBot", reactorItem.WorldPosition, "electrical", 90f);
        yield return GameTestWait.Until(
            () => (bot = getBot()) != null && bot.Submarine == Submarine.MainSub && bot.CurrentHull != null,
            8f,
            "temp crew bot spawned");
        var hai = (HumanAIController)bot!.AIController;
        bot.SelectedItem = reactorItem;

        // Spawn an enemy crawler inside an onboard hull so AnyEnemiesAboard becomes true.
        Character? crawler = null;
        var enemyHull = fab.Item.CurrentHull ?? bot.CurrentHull!;
        Entity.Spawner!.AddCharacterToSpawnQueue("crawler".ToIdentifier(), enemyHull.WorldPosition, c =>
        {
            if (c != null && !c.Removed) { crawler = c; }
        });
        ctx.OnCleanup(() =>
        {
            if (crawler != null && !crawler.Removed) { Entity.Spawner?.AddEntityToRemoveQueue(crawler); }
            AutoBuildHelpers.RefreshTurretThreats(SubmarineHelpers.GetAllowedSubmarines());
        });
        yield return GameTestWait.Until(() => crawler != null && crawler.Submarine == Submarine.MainSub, 5f, "crawler spawned aboard");

        // Refresh threat cache so AnyEnemiesAboard is true.
        AutoBuildHelpers.RefreshTurretThreats(SubmarineHelpers.GetAllowedSubmarines());
        ctx.Assert(AutoBuildHelpers.AnyEnemiesAboard, "Expected AnyEnemiesAboard to be true with crawler inside sub.");

        // Spawn a finished output item inside the fabricator output container so the job stays in CollectingOutput.
        var outputItemHandle = SpawnInContainer(ctx, "steel", fab.OutputContainer);
        yield return GameTestWait.Until(() => outputItemHandle.IsSpawned, 5f, "produced output spawned");

        var cfg = new AutoBuildConfig { Enabled = true };
        cfg.Entries.Add(new AutoBuildEntry("steel", minCount: 99));
        AutoBuildRegistry.SetConfig(cfg);

        var job = new AutoBuildJob
        {
            Kind = AutoBuildActionKind.Build,
            PrefabId = "steel",
            MachineItemId = fab.Item.ID,
            Phase = AutoBuildJobPhase.CollectingOutput,
            FabricationStarted = true,
            AssignedBotId = null
        };
        job.ProducedItemIds.Add(outputItemHandle.Value!.ID);
        AutoBuildCoordinator.AddJobForTesting(job);
        ctx.OnCleanup(() => AutoBuildCoordinator.CancelJob(job.Id, cancelFabricatorIfActive: false));

        // 1. ValidateActiveJobs (via OnScan) must NOT assign a collector bot while enemies are aboard.
        AutoBuildCoordinator.OnScan();
        ctx.Assert(
            !job.AssignedBotId.HasValue,
            $"ValidateActiveJobs assigned collector bot {job.AssignedBotId} while enemies are aboard.");

        // 2. AssignObjective while enemies prevent AutoBuildObjective from winning SortObjectives must NOT flip reactor.AutoTemp.
        reactor.AutoTemp = false;
        bot.SelectedItem = reactorItem;
        job.AssignedBotId = bot.ID;
        AutoBuildCoordinator.AssignObjectiveForTesting(hai, job);
        ctx.Assert(
            !reactor.AutoTemp,
            "AssignObjective flipped reactor.AutoTemp to true even though AutoBuildObjective did not win SortObjectives.");
    }

    private static IEnumerable<GameTestWait?> LootingBestBuilderWaitsGrace(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        PreserveConfig(ctx);
        TrackCreatedItemsForCleanup(ctx, "fuelrod");
        AutoBuildSettings.SetBestBotIneligibilityGraceSecondsForTesting(60f);

        var fab = FindFabricator(ctx, "fuelrod");
        Character? engineer = null;
        var getEngineer = QueueTempCrewBot(ctx, "LootingBestEng", fab.Item.WorldPosition, "electrical", 100f);
        Character? gunner = null;
        var getGunner = QueueTempCrewBot(ctx, "LootingWeakGun", fab.Item.WorldPosition, "weapons", 100f);
        yield return GameTestWait.Until(
            () => (engineer = getEngineer()) != null && (gunner = getGunner()) != null,
            8f,
            "engineer and gunner spawned");

        var eng = engineer!;
        var gun = gunner!;
        gun.Info?.SetSkillLevel("electrical".ToIdentifier(), 80f);

        var steelPrefab = ctx.RequireItemPrefab("steel");
        var container = FindAccessibleContainer(ctx, eng, steelPrefab, fab.Item.WorldPosition, minEmptySlots: 6);
        var spawnedIngs = SpawnIngredientsForRecipe(ctx, fab, "fuelrod", container);
        yield return GameTestWait.Until(() => spawnedIngs.TrueForAll(h => h.IsSpawned), 5f, "ingredients spawned");

        // Spawn a tagged loot item outside the sub so the best engineer enters active looting.
        var sub = Submarine.MainSub!;
        var outsidePos = new Vector2(sub.WorldPosition.X, sub.WorldPosition.Y + sub.Borders.Height / 2f + 160f);
        for (int i = 0; i < 10 && Hull.FindHull(outsidePos) != null; i++)
        {
            outsidePos.Y += 100f;
        }
        var outsideItem = new Item(steelPrefab, outsidePos, submarine: null);
        ctx.OnCleanup(() =>
        {
            LootCoordinator.SetLooter(eng, issuer: null, assign: false, speak: false);
            if (!outsideItem.Removed)
            {
                LootCoordinator.SetItemTagged(outsideItem, issuer: null, tag: false);
                Entity.Spawner?.AddEntityToRemoveQueue(outsideItem);
            }
        });
        yield return GameTestWait.Frames(3);

        ctx.Assert(LootCoordinator.SetItemTagged(outsideItem, issuer: null, tag: true), "Expected outside loot item to be taggable.");
        LootCoordinator.SetLooter(eng, issuer: null, assign: true, speak: false);
        yield return GameTestWait.Until(
            () => LootCoordinator.IsBotActivelyLooting(eng),
            10f,
            "best engineer entered active looting");

        int before = CountStorage("fuelrod".ToIdentifier());
        var cfg = new AutoBuildConfig { Enabled = true };
        cfg.Entries.Add(new AutoBuildEntry("fuelrod", minCount: before + 1));
        AutoBuildRegistry.SetConfig(cfg);
        ItemIndex.Rebuild();
        AutoBuildCoordinator.OnScan();

        yield return GameTestWait.Seconds(1f);

        ctx.Assert(
            LootCoordinator.IsBotActivelyLooting(eng),
            "Expected best engineer to remain actively looting during test window.");
        var fuelStatus = AutoBuildNetworking.GetLatestStatuses()
            .FirstOrDefault(s => string.Equals(s.PrefabId, "fuelrod", StringComparison.OrdinalIgnoreCase));
        ctx.Assert(
            fuelStatus != null && string.Equals(fuelStatus.BestBuilderName, eng.Info?.DisplayName ?? eng.Name, StringComparison.Ordinal),
            $"Expected BestBuilderName to remain '{eng.Info?.DisplayName ?? eng.Name}' while actively looting, got '{fuelStatus?.BestBuilderName ?? "<null>"}' (status={fuelStatus?.Status}).");
        ctx.Assert(
            AutoBuildCoordinator.GetJobForBot(eng.ID) == null,
            "Auto-Build must not pull the best engineer off active looting.");
        ctx.Assert(
            AutoBuildCoordinator.GetJobForBot(gun.ID) == null,
            "Gunner must not receive a Build job while the better engineer is actively looting (must wait/honor best-bot ranking).");
        ctx.Assert(
            (gun.AIController as HumanAIController)?.ObjectiveManager.CurrentObjective is not AutoBuildObjective,
            "Gunner must not take AutoBuildObjective while the better engineer is actively looting.");
        ctx.Assert(
            !fab.IsActive || FabricatorAccess.GetUser(fab) != gun,
            "Fabricator must not be started by the gunner while the better engineer is actively looting.");
    }

    private static IEnumerable<GameTestWait?> CapabilitySignatureSavedQualityStat(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        PreserveConfig(ctx);

        var fab = FindFabricator(ctx, "weldingtool");
        var prefab = ctx.RequireItemPrefab("weldingtool");
        var recipe = AutoBuildHelpers.FindRecipeForFabricator(prefab, fab, checker: null, out _);
        ctx.Assert(recipe != null, "Expected valid weldingtool recipe on onboard fabricator.");

        Character? bot = null;
        var getBot = QueueTempCrewBot(ctx, "SigStatBot", fab.Item.WorldPosition, "mechanical", 60f);
        yield return GameTestWait.Until(() => (bot = getBot()) != null && bot.Info != null, 5f, "bot spawned");

        var targetId = recipe!.TargetItem.Identifier;
        int sigBase = AutoBuildHelpers.ComputeBotCapabilitySignature(bot!, recipe);

        bot!.Info!.ChangeSavedStatValue(StatTypes.IncreaseFabricationQuality, 1f, targetId, removeOnDeath: false, setValue: true);
        int sigAfterIdBuff = AutoBuildHelpers.ComputeBotCapabilitySignature(bot, recipe);
        ctx.Assert(
            sigAfterIdBuff != sigBase,
            string.Create(CultureInfo.InvariantCulture, $"Expected ComputeBotCapabilitySignature to change when saved IncreaseFabricationQuality stat changes for item identifier '{targetId}'. [base={sigBase}, after={sigAfterIdBuff}]"));

        bot.Info.ChangeSavedStatValue(StatTypes.IncreaseFabricationQuality, 0f, targetId, removeOnDeath: false, setValue: true);
        var tag = recipe.TargetItem.Tags.FirstOrDefault();
        if (!tag.IsEmpty && tag != targetId)
        {
            bot.Info.ChangeSavedStatValue(StatTypes.IncreaseFabricationQuality, 1f, tag, removeOnDeath: false, setValue: true);
            int sigAfterTagBuff = AutoBuildHelpers.ComputeBotCapabilitySignature(bot, recipe);
            ctx.Assert(
                sigAfterTagBuff != sigBase,
                string.Create(CultureInfo.InvariantCulture, $"Expected ComputeBotCapabilitySignature to change when saved IncreaseFabricationQuality stat changes for item tag '{tag}'. [base={sigBase}, after={sigAfterTagBuff}]"));
        }
    }

    private static IEnumerable<GameTestWait?> MedicalFabricatorRouting(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        PreserveConfig(ctx);

        var fab = FindFabricator(ctx, "wrench");
        var medFab = Item.ItemList
            .Where(i => !i.Removed && i.Submarine == Submarine.MainSub && i.Prefab.Identifier == "medicalfabricator".ToIdentifier())
            .Select(i => i.GetComponent<Fabricator>())
            .FirstOrDefault(f => f != null);

        if (medFab == null)
        {
            var spawnedMed = ctx.SpawnItem("medicalfabricator", fab.Item.WorldPosition + new Vector2(120f, 0f));
            yield return GameTestWait.Until(() => spawnedMed.IsSpawned, 5f, "medicalfabricator spawned");
            medFab = spawnedMed.Value!.GetComponent<Fabricator>();
            ctx.Assert(medFab != null, "Spawned medicalfabricator missing Fabricator component.");
            medFab!.PowerConsumption = 0f;
            medFab.MinVoltage = 0f;
        }

        // Find a medical-only recipe (SuitableFabricatorIdentifiers contains medicalfabricator and not fabricator).
        FabricationRecipe? medRecipe = null;
        foreach (var r in FabricatorAccess.GetRecipes(medFab!).Values)
        {
            if (r?.TargetItem == null || r.RequiresRecipe || r.RequiredMoney > 0 || r.HideForNonTraitors) { continue; }
            if (!r.RequiredItems.All(ri => ri.ItemPrefabs.Any())) { continue; }
            var suit = r.SuitableFabricatorIdentifiers;
            bool allowsMed = suit.Any(id => string.Equals(id.Value, "medicalfabricator", StringComparison.OrdinalIgnoreCase));
            bool allowsStd = suit.Any(id => string.Equals(id.Value, "fabricator", StringComparison.OrdinalIgnoreCase));
            if (allowsMed && !allowsStd)
            {
                medRecipe = r;
                break;
            }
        }
        ctx.Assert(medRecipe != null, "Expected medicalfabricator to have at least one medical-only recipe.");

        string medPrefabId = medRecipe!.TargetItem.Identifier.Value;
        TrackCreatedItemsForCleanup(ctx, medPrefabId);
        TrackCreatedItemsForCleanup(ctx, "wrench");

        Character? medBot = null;
        Character? mechBot = null;
        var getMed = QueueTempCrewBot(ctx, "MedFabBot", medFab!.Item.WorldPosition, "medical", 100f);
        var getMech = QueueTempCrewBot(ctx, "StdFabBot", fab.Item.WorldPosition, "mechanical", 100f);
        yield return GameTestWait.Until(() => (medBot = getMed()) != null && (mechBot = getMech()) != null, 5f, "bots spawned");

        // Part 1: Disable medicalfabricator and verify NoFabricator status.
        float origMedCond = medFab.Item.Condition;
        medFab.Item.Condition = 0f;
        ctx.OnCleanup(() =>
        {
            if (!medFab.Item.Removed) { medFab.Item.Condition = origMedCond; }
        });

        int medBefore = CountStorage(medPrefabId.ToIdentifier());
        var noFabCfg = new AutoBuildConfig { Enabled = true };
        noFabCfg.Entries.Add(new AutoBuildEntry(medPrefabId, minCount: medBefore + 1, recipeHash: medRecipe.RecipeHash)
        {
            PreferredBotCharacterId = CrewHelpers.GetCharacterKey(medBot!.Info!)
        });
        AutoBuildRegistry.SetConfig(noFabCfg);
        ItemIndex.Rebuild();
        AutoBuildCoordinator.OnScan();

        var noFabStatus = AutoBuildNetworking.GetLatestStatuses()
            .FirstOrDefault(s => string.Equals(s.PrefabId, medPrefabId, StringComparison.OrdinalIgnoreCase));
        ctx.Assert(
            noFabStatus != null && noFabStatus.Status == AutoBuildStatusCode.NoFabricator,
            $"Expected NoFabricator when medicalfabricator is broken/unavailable, got {noFabStatus?.Status.ToString() ?? "null"}.");

        // Part 2: Restore medicalfabricator and verify concurrent routing (medical -> medFab, wrench -> fab).
        medFab.Item.Condition = origMedCond;

        var medIngPrefab = medRecipe.RequiredItems.First().ItemPrefabs.First();
        int medIngTotal = medRecipe.RequiredItems.Sum(ri => ri.Amount);
        var medContainer = FindAccessibleContainer(ctx, medBot, medIngPrefab, medFab.Item.WorldPosition, minEmptySlots: medIngTotal);
        var stdContainer = FindAccessibleContainer(ctx, mechBot!, ctx.RequireItemPrefab("steel"), fab.Item.WorldPosition, minEmptySlots: 4);

        var spawnedIngs = new List<SpawnHandle<Item>>();
        foreach (var req in medRecipe.RequiredItems)
        {
            var p = req.ItemPrefabs.First();
            for (int i = 0; i < req.Amount; i++)
            {
                spawnedIngs.Add(SpawnInContainer(ctx, p.Identifier.Value, medContainer));
            }
        }
        spawnedIngs.AddRange(SpawnIngredientsForRecipe(ctx, fab, "wrench", stdContainer));
        yield return GameTestWait.Until(() => spawnedIngs.TrueForAll(h => h.IsSpawned), 5f, "ingredients spawned");

        int wrenchBefore = CountStorage("wrench".ToIdentifier());
        var bothCfg = new AutoBuildConfig { Enabled = true };
        bothCfg.Entries.Add(new AutoBuildEntry(medPrefabId, minCount: medBefore + 1, recipeHash: medRecipe.RecipeHash)
        {
            PreferredBotCharacterId = CrewHelpers.GetCharacterKey(medBot.Info!)
        });
        bothCfg.Entries.Add(new AutoBuildEntry("wrench", minCount: wrenchBefore + 1)
        {
            PreferredBotCharacterId = CrewHelpers.GetCharacterKey(mechBot!.Info!)
        });
        AutoBuildRegistry.SetConfig(bothCfg);
        ItemIndex.Rebuild();
        UpdateScheduler.Wake(AutoBuildCoordinator.ScanTaskId);

        bool sawConcurrent = false;
        yield return GameTestWait.Until(
            () =>
            {
                var mj = AutoBuildCoordinator.GetJobForBot(medBot.ID);
                var sj = AutoBuildCoordinator.GetJobForBot(mechBot.ID);
                if (mj != null && sj != null && mj.MachineItemId == medFab.Item.ID && sj.MachineItemId == fab.Item.ID)
                {
                    sawConcurrent = true;
                }
                return sawConcurrent;
            },
            15f,
            "medical and regular fabricator jobs dispatched concurrently to their respective machines");

        ctx.Assert(sawConcurrent, "Expected concurrent routing to medicalfabricator and regular fabricator.");
    }

    private static IEnumerable<GameTestWait?> SuspendMidBuildPreAndPostFab(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        PreserveConfig(ctx);
        TrackCreatedItemsForCleanup(ctx, "weldingtool");

        var fab = FindFabricator(ctx, "weldingtool");
        Character? bot = null;
        var getBot = QueueTempCrewBot(ctx, "SuspendBot", fab.Item.WorldPosition, "mechanical", 100f);
        yield return GameTestWait.Until(() => (bot = getBot()) != null && bot.Submarine != null, 5f, "bot spawned");

        var steelPrefab = ctx.RequireItemPrefab("steel");
        var allCabs = FindAccessibleContainers(ctx, bot!, steelPrefab, minEmptySlots: 4);
        var farCab = allCabs.OrderByDescending(c => Vector2.DistanceSquared(c.Item.WorldPosition, fab.Item.WorldPosition)).First();

        var preIngs = SpawnIngredientsForRecipe(ctx, fab, "weldingtool", farCab);
        yield return GameTestWait.Until(() => preIngs.TrueForAll(h => h.IsSpawned), 5f, "distant ingredients spawned");

        int before = CountStorage("weldingtool".ToIdentifier());
        int charId = CrewHelpers.GetCharacterKey(bot!.Info!);

        // Phase A: Pre-fabrication suspend cancels the job and reports Suspended.
        var cfg = new AutoBuildConfig { Enabled = true };
        var entry = new AutoBuildEntry("weldingtool", minCount: before + 1) { PreferredBotCharacterId = charId };
        cfg.Entries.Add(entry);
        AutoBuildRegistry.SetConfig(cfg);
        ItemIndex.Rebuild();
        AutoBuildCoordinator.OnScan();

        yield return GameTestWait.Until(
            () => AutoBuildCoordinator.GetJobForBot(bot.ID) is { FabricationStarted: false },
            10f,
            "pre-fabrication job dispatched");

        var suspendedCfg = cfg.Clone();
        suspendedCfg.Entries[0].Suspended = true;
        AutoBuildRegistry.SetConfig(suspendedCfg);
        AutoBuildCoordinator.OnScan();

        ctx.Assert(AutoBuildCoordinator.GetJobForBot(bot.ID) == null, "Pre-fabrication suspend must cancel the active job.");
        var suspStatus = AutoBuildNetworking.GetLatestStatuses()
            .FirstOrDefault(s => string.Equals(s.PrefabId, "weldingtool", StringComparison.OrdinalIgnoreCase));
        ctx.Assert(
            suspStatus != null && suspStatus.Status == AutoBuildStatusCode.Suspended,
            $"Expected Suspended status after pre-fab suspend, got {suspStatus?.Status.ToString() ?? "null"}.");

        // Phase B: Post-fabrication (once item is produced and job enters IsPostFabrication) suspend keeps the job alive and stores the output.
        var nearCab = FindAccessibleContainer(ctx, bot!, steelPrefab, fab.Item.WorldPosition, minEmptySlots: 4);
        var postIngs = SpawnIngredientsForRecipe(ctx, fab, "weldingtool", nearCab);
        yield return GameTestWait.Until(() => postIngs.TrueForAll(h => h.IsSpawned), 5f, "nearby ingredients spawned for Phase B");

        var resumeCfg = cfg.Clone();
        resumeCfg.Entries[0].Suspended = false;
        AutoBuildRegistry.SetConfig(resumeCfg);
        ItemIndex.Rebuild();
        AutoBuildCoordinator.OnScan();

        yield return GameTestWait.Until(
            () => AutoBuildCoordinator.GetJobForBot(bot.ID) is { IsPostFabrication: true },
            30f,
            "fabrication produced output (IsPostFabrication)");

        var postSuspendCfg = resumeCfg.Clone();
        postSuspendCfg.Entries[0].Suspended = true;
        AutoBuildRegistry.SetConfig(postSuspendCfg);
        AutoBuildCoordinator.OnScan();

        ctx.Assert(
            AutoBuildCoordinator.GetJobForBot(bot.ID) != null || CountStorage("weldingtool".ToIdentifier()) >= before + 1,
            "Post-fabrication suspend must NOT cancel a job once output has been produced.");

        yield return GameTestWait.Until(
            () => CountStorage("weldingtool".ToIdentifier()) >= before + 1,
            30f,
            "post-fabrication suspended job finished and stored");
    }

    private static IEnumerable<GameTestWait?> UseConditionPartialIngredient(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        PreserveConfig(ctx);

        // Find a real recipe with a UseCondition == true ingredient that consumes < 100% condition (e.g., partial tank/fuel).
        Fabricator? targetFab = null;
        FabricationRecipe? targetRecipe = null;
        FabricationRecipe.RequiredItem? condReq = null;
        foreach (var item in Item.ItemList)
        {
            if (item == null || item.Removed || item.Submarine != Submarine.MainSub) { continue; }
            var f = item.GetComponent<Fabricator>();
            if (f == null || f.IsActive || item.Condition <= 0f) { continue; }
            foreach (var r in FabricatorAccess.GetRecipes(f).Values)
            {
                if (r?.TargetItem == null || r.RequiresRecipe || r.RequiredMoney > 0 || r.HideForNonTraitors) { continue; }
                if (!r.RequiredItems.All(ri => ri.ItemPrefabs.Any())) { continue; }
                var matchReq = r.RequiredItems.FirstOrDefault(ri => ri.UseCondition && ri.MinCondition > 0f && ri.MinCondition < 1f && ri.Amount == 1);
                if (matchReq != null)
                {
                    targetFab = f;
                    targetRecipe = r;
                    condReq = matchReq;
                    break;
                }
            }
            if (targetRecipe != null) { break; }
        }
        if (targetFab == null || targetRecipe == null || condReq == null)
        {
            ctx.Info("Skipped: no installed fabricator recipe exposes a partial UseCondition requirement (vanilla Barotrauma ships none).");
            yield break;
        }

        string targetPrefabId = targetRecipe!.TargetItem.Identifier.Value;
        string condIngPrefabId = condReq!.ItemPrefabs.First().Identifier.Value;
        TrackCreatedItemsForCleanup(ctx, targetPrefabId);
        TrackCreatedItemsForCleanup(ctx, condIngPrefabId);

        Character? bot = null;
        var getBot = QueueTempCrewBot(ctx, "CondBot", targetFab!.Item.WorldPosition, "mechanical", 100f);
        yield return GameTestWait.Until(() => (bot = getBot()) != null && bot.Submarine != null, 5f, "bot spawned");

        var firstPrefab = targetRecipe.RequiredItems.First().ItemPrefabs.First();
        int totalIngs = targetRecipe.RequiredItems.Sum(ri => ri.Amount);
        var container = FindAccessibleContainer(ctx, bot!, firstPrefab, targetFab.Item.WorldPosition, minEmptySlots: totalIngs + 2);

        SpawnHandle<Item>? condHandle = null;
        var ingHandles = new List<SpawnHandle<Item>>();
        foreach (var req in targetRecipe.RequiredItems)
        {
            var p = req.ItemPrefabs.First();
            for (int i = 0; i < req.Amount; i++)
            {
                var h = SpawnInContainer(ctx, p.Identifier.Value, container);
                ingHandles.Add(h);
                if (ReferenceEquals(req, condReq) && condHandle == null)
                {
                    condHandle = h;
                }
            }
        }
        yield return GameTestWait.Until(() => ingHandles.TrueForAll(h => h.IsSpawned), 5f, "UseCondition ingredients spawned");

        var partialItem = condHandle!.Value!;
        int before = CountStorage(targetPrefabId.ToIdentifier());
        int charId = CrewHelpers.GetCharacterKey(bot!.Info!);

        var cfg = new AutoBuildConfig { Enabled = true };
        cfg.Entries.Add(new AutoBuildEntry(targetPrefabId, minCount: before + 1, recipeHash: targetRecipe.RecipeHash)
        {
            PreferredBotCharacterId = charId
        });
        AutoBuildRegistry.SetConfig(cfg);
        ItemIndex.Rebuild();
        UpdateScheduler.Wake(AutoBuildCoordinator.ScanTaskId);

        yield return GameTestWait.Until(
            () => CountStorage(targetPrefabId.ToIdentifier()) >= before + 1 && AutoBuildCoordinator.GetJobForBot(bot.ID) == null,
            35f,
            "first UseCondition craft completed");

        ctx.Assert(
            !partialItem.Removed && partialItem.ConditionPercentage > 0f && partialItem.ConditionPercentage < 100f,
            string.Create(CultureInfo.InvariantCulture, $"Expected partial UseCondition ingredient '{condIngPrefabId}' to survive with 0 < condition < 100, got removed={partialItem.Removed}, cond={partialItem.ConditionPercentage:0.0}%."));

        // If enough condition remains for a second craft, respawn any non-UseCondition ingredients and verify reuse.
        if (partialItem.ConditionPercentage / 100f >= condReq.MinCondition - 1e-4f)
        {
            float condAfterFirst = partialItem.ConditionPercentage;
            var secondIngs = new List<SpawnHandle<Item>>();
            foreach (var req in targetRecipe.RequiredItems)
            {
                if (ReferenceEquals(req, condReq)) { continue; }
                var p = req.ItemPrefabs.First();
                for (int i = 0; i < req.Amount; i++)
                {
                    secondIngs.Add(SpawnInContainer(ctx, p.Identifier.Value, container));
                }
            }
            if (secondIngs.Count > 0)
            {
                yield return GameTestWait.Until(() => secondIngs.TrueForAll(h => h.IsSpawned), 5f, "second craft ingredients spawned");
            }

            var cfg2 = new AutoBuildConfig { Enabled = true };
            cfg2.Entries.Add(new AutoBuildEntry(targetPrefabId, minCount: before + 2, recipeHash: targetRecipe.RecipeHash)
            {
                PreferredBotCharacterId = charId
            });
            AutoBuildRegistry.SetConfig(cfg2);
            ItemIndex.Rebuild();
            UpdateScheduler.Wake(AutoBuildCoordinator.ScanTaskId);

            yield return GameTestWait.Until(
                () => CountStorage(targetPrefabId.ToIdentifier()) >= before + 2 && AutoBuildCoordinator.GetJobForBot(bot.ID) == null,
                35f,
                "second UseCondition craft completed reusing partial ingredient");

            ctx.Assert(
                partialItem.Removed || partialItem.ConditionPercentage < condAfterFirst,
                string.Create(CultureInfo.InvariantCulture, $"Expected partial UseCondition ingredient to be reused and lose condition on 2nd craft (before={condAfterFirst:0.0}%, after={partialItem.ConditionPercentage:0.0}%)."));
        }
    }

    private static IEnumerable<GameTestWait?> PlayerTakeoverMidJob(GameTestContext ctx)
    {
#if SERVER
        ctx.Info("Skipped on dedicated server (Character.Controlled is client-only).");
        yield break;
#else
        ctx.RequireRunningRound();
        PreserveConfig(ctx);
        TrackCreatedItemsForCleanup(ctx, "weldingtool");

        var originalControlled = Character.Controlled;
        ctx.OnCleanup(() => Character.Controlled = originalControlled);

        var fab = FindFabricator(ctx, "weldingtool");
        Character? bot = null;
        var getBot = QueueTempCrewBot(ctx, "TakeoverBot", fab.Item.WorldPosition, "mechanical", 100f);
        yield return GameTestWait.Until(() => (bot = getBot()) != null && bot.Submarine != null, 5f, "bot spawned");

        var steelPrefab = ctx.RequireItemPrefab("steel");
        var farCab = FindAccessibleContainers(ctx, bot!, steelPrefab, minEmptySlots: 4)
            .OrderByDescending(c => Vector2.DistanceSquared(c.Item.WorldPosition, fab.Item.WorldPosition))
            .First();
        var ings = SpawnIngredientsForRecipe(ctx, fab, "weldingtool", farCab);
        yield return GameTestWait.Until(() => ings.TrueForAll(h => h.IsSpawned), 5f, "ingredients spawned");

        int before = CountStorage("weldingtool".ToIdentifier());
        var cfg = new AutoBuildConfig { Enabled = true };
        cfg.Entries.Add(new AutoBuildEntry("weldingtool", minCount: before + 1)
        {
            PreferredBotCharacterId = CrewHelpers.GetCharacterKey(bot!.Info!)
        });
        AutoBuildRegistry.SetConfig(cfg);
        ItemIndex.Rebuild();
        AutoBuildCoordinator.OnScan();

        yield return GameTestWait.Until(
            () => AutoBuildCoordinator.GetJobForBot(bot.ID) is { FabricationStarted: false },
            10f,
            "pre-fabrication job dispatched");

        Character.Controlled = bot;
        AutoBuildCoordinator.OnScan();
        yield return GameTestWait.Seconds(0.5f);

        ctx.Assert(
            AutoBuildCoordinator.GetJobForBot(bot.ID) == null,
            "Expected Auto-Build job to be cancelled once player takes control of the bot.");
#endif
    }

    private static IEnumerable<GameTestWait?> StatusSnapshotRoundtripAndEquality(GameTestContext ctx)
    {
        var distA = new QualityDistribution(SupportsQuality: true, IsDeterministic: false, 0, 2, 0.25f, 0.50f, 0.25f, 0f);
        var distB = new QualityDistribution(SupportsQuality: true, IsDeterministic: false, 0, 2, 0.50f, 0.25f, 0.25f, 0f);

        var original = new List<AutoBuildEntryStatusSnapshot>
        {
            new("weldingtool", 2, 1, "Arthur", distA, "Bella", AutoBuildStatusCode.Building, "42", BatchAmount: 3, RecipeHash: 123456u)
        };

        string xml = AutoBuildNetworking.SerializeStatusesToXmlForTesting(original);
        var parsed = AutoBuildNetworking.DeserializeStatusesFromXmlForTesting(System.Xml.Linq.XElement.Parse(xml));

        ctx.Assert(parsed.Count == 1, "Expected 1 deserialized status snapshot.");
        var p = parsed[0];
        ctx.Assert(p.PrefabId == "weldingtool", $"Expected prefabId 'weldingtool', got '{p.PrefabId}'.");
        ctx.Assert(p.StorageCount == 2 && p.EquippedCount == 1, "StorageCount/EquippedCount mismatch after XML round-trip.");
        ctx.Assert(p.Status == AutoBuildStatusCode.Building, "Status code mismatch after XML round-trip.");
        ctx.Assert(p.BatchAmount == 3, "BatchAmount mismatch after XML round-trip.");
        ctx.Assert(p.RecipeHash == 123456u, "RecipeHash mismatch after XML round-trip.");
        ctx.Assert(p.BestBuilderName == "Arthur" && p.BestDeconstructorName == "Bella", "Bot names mismatch after XML round-trip.");
        ctx.Assert(p.StatusArg == "42", "StatusArg mismatch after XML round-trip.");
        ctx.Assert(p.BestBuilderQuality == distA, "QualityDistribution mismatch after XML round-trip.");

        var identical = new AutoBuildEntryStatus("weldingtool", 2, 1, "Arthur", distA, "Bella", AutoBuildStatusCode.Building, "42", BatchAmount: 3, RecipeHash: 123456u);
        ctx.Assert(AutoBuildNetworking.AreStatusesEqualForTesting(parsed, [identical]), "Expected AreStatusesEqual to return true for identical status.");

        ctx.Assert(!AutoBuildNetworking.AreStatusesEqualForTesting(parsed, [identical with { RecipeHash = 999u }]), "Expected inequality when RecipeHash differs.");
        ctx.Assert(!AutoBuildNetworking.AreStatusesEqualForTesting(parsed, [identical with { BestBuilderQuality = distB }]), "Expected inequality when QualityDistribution differs.");
        ctx.Assert(!AutoBuildNetworking.AreStatusesEqualForTesting(parsed, [identical with { StatusArg = "99" }]), "Expected inequality when StatusArg differs.");
        ctx.Assert(!AutoBuildNetworking.AreStatusesEqualForTesting(parsed, [identical with { BestBuilderName = "Carl" }]), "Expected inequality when BestBuilderName differs.");
        ctx.Assert(!AutoBuildNetworking.AreStatusesEqualForTesting(parsed, [identical with { StorageCount = 5 }]), "Expected inequality when StorageCount differs.");

        yield break;
    }

#if CLIENT
    private static IEnumerable<GameTestWait?> MpEditorClientEditSync(GameTestContext ctx)
    {
        ctx.RequireMultiplayerClientRound();
        ctx.Assert(BotPermissions.CanLocalClientManageBots(), "Multiplayer client cannot manage bots; the editor would ignore edits.");

        var original = AutoBuildRegistry.GetConfig();
        string presetName = "MpHarness";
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

        bool targetEnabled = !original.Enabled;
        ImprovedBots.Client.AutoBuild.AutoBuildEditor.ToggleEnabledForTesting();
        yield return GameTestWait.Until(
            () => AutoBuildRegistry.GetConfig().Enabled == targetEnabled,
            8f,
            "server sync after pause toggle");
        ctx.Assert(AutoBuildRegistry.GetConfig().Enabled == targetEnabled, "Pause toggle did not sync back from the server.");

        const string prefabId = "weldingtool";
        ImprovedBots.Client.AutoBuild.AutoBuildEditor.AddEntryForTesting(prefabId);
        yield return GameTestWait.Until(
            () => AutoBuildRegistry.GetConfig().Entries.Exists(e => string.Equals(e.PrefabId, prefabId, StringComparison.OrdinalIgnoreCase)),
            8f,
            "server sync after add item");
        ctx.Assert(
            AutoBuildRegistry.GetConfig().Entries.Exists(e => string.Equals(e.PrefabId, prefabId, StringComparison.OrdinalIgnoreCase)),
            "Added Auto-Build entry did not sync back from the server.");

        ImprovedBots.Client.AutoBuild.AutoBuildEditor.SavePresetForTesting(presetName);
        yield return GameTestWait.Until(
            () => AutoBuildRegistry.GetPresets().Any(p => string.Equals(p.Name, presetName, StringComparison.OrdinalIgnoreCase)),
            8f,
            "server sync after save preset");
        ctx.Assert(
            AutoBuildRegistry.GetPresets().Any(p => string.Equals(p.Name, presetName, StringComparison.OrdinalIgnoreCase)),
            "Saved Auto-Build preset did not sync back from the server.");
    }
#endif
}
#endif