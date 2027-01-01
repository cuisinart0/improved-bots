#if DEBUG
using ImprovedBots.Common;
#if CLIENT
using ImprovedBots.Client.UI;
#endif
using ImprovedBots.Common.Items;
using ImprovedBots.Core.LootCorpses;
using ImprovedBots.Core.MineResources;
using ImprovedBots.Loadout;
using ImprovedBots.MineResources;
using ImprovedBots.Scheduling;
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System.Globalization;

namespace ImprovedBots.Testing.Scenarios;

/// <summary>
/// Live in-game integration tests for the Mine Resources feature.
/// </summary>
internal static class MineResourcesScenarios
{
    private const string SandboxSub = "Dugong";

    private static readonly string[] OrePrefabCandidates =
    [
        "iron", "copper", "tin", "lead", "titanium", "physicorium", "uranium", "thorium"
    ];

    private static readonly string[] PlantPrefabCandidates =
    [
        "fiberplant", "elastinplant", "aquaticpoppy", "saltplant", "slimebacteria"
    ];

    public static void Register()
    {
        GameTestRegistry.Register(new GameTest
        {
            Name = "mineresources.no_resources_in_range",
            Description = "Issuing Mine resources with no outside ores/plants in range keeps the bot inside.",
            TimeoutSeconds = 15f,
            RequiredSub = SandboxSub,
            Run = NoResourcesInRange
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "mineresources.inventory_full_preflight",
            Description = "Bot with full inventory and no matching partial stacks refuses without leaving sub.",
            TimeoutSeconds = 20f,
            RequiredSub = SandboxSub,
            Run = InventoryFullPreflight
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "mineresources.settings_range_filter",
            Description = "Adjusting MineResourcesSettings range excludes resources beyond the new radius.",
            TimeoutSeconds = 20f,
            RequiredSub = SandboxSub,
            Run = SettingsRangeFilter
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "mineresources.include_plants_filter",
            Description = "Harvest Plants While Mining excludes plant-only targets when disabled and accepts them when enabled.",
            TimeoutSeconds = 25f,
            RequiredSub = SandboxSub,
            Run = IncludePlantsFilter
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "mineresources.too_hurt_preflight",
            Description = "Bot below the low-health safety cutoff refuses outside mining without leaving the sub.",
            TimeoutSeconds = 20f,
            RequiredSub = SandboxSub,
            Run = TooHurtPreflight
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "mineresources.loose_ore_harvest_and_return",
            Description = "Bot equips diving gear, collects a loose outside ore, returns, stows suit, and drops the ore.",
            TimeoutSeconds = 150f,
            RequiredSub = SandboxSub,
            Run = LooseOreHarvestAndReturn
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "mineresources.standing_order_override_and_cancel",
            Description = "Mine resources overrides standing orders at priority 71 and cancels when a new vanilla order is issued.",
            TimeoutSeconds = 20f,
            RequiredSub = SandboxSub,
            Run = StandingOrderOverrideAndCancel
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "mineresources.scooter_borrow_and_return",
            Description = "When Grab Diving Scooter (Mining) is enabled, bot borrows a charged scooter, mines outside, and returns the scooter.",
            TimeoutSeconds = 150f,
            RequiredSub = SandboxSub,
            Run = ScooterBorrowAndReturn
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "mineresources.no_cutter_preflight",
            Description = "Attached ore with no available plasma cutter refuses without leaving the sub.",
            TimeoutSeconds = 25f,
            RequiredSub = SandboxSub,
            Run = NoCutterPreflight
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "mineresources.cutter_borrow_and_return",
            Description = "Bot borrows a fueled plasma cutter, cuts an attached outside ore, returns, and puts the cutter back in its cabinet.",
            TimeoutSeconds = 180f,
            RequiredSub = SandboxSub,
            Run = CutterBorrowAndReturn
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "mineresources.twohanded.cutter_stows_weapon_and_preserves_when_blocked",
            Description = "TryEquipPlasmaCutter stows a held 2H weapon into an empty Bag and never drops it when Bag is occupied.",
            TimeoutSeconds = 20f,
            RequiredSub = SandboxSub,
            Run = TwoHandedCutterStowsWeaponAndPreservesWhenBlocked
        });

#if CLIENT
        GameTestRegistry.Register(new GameTest
        {
            Name = "mineresources.badge_click_recall_and_return",
            Description = "Clicking the crew-list mining badge while paused recalls an outside miner, switches the badge to amber, and returns the bot to the sub.",
            TimeoutSeconds = 150f,
            RequiredSub = SandboxSub,
            Run = BadgeClickRecallAndReturn
        });
#endif
    }

    private static IEnumerable<GameTestWait?> NoResourcesInRange(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        DisableScooter(ctx);
        var sub = Submarine.MainSub!;
        var spawnHull = FindDryInteriorHull(sub);
        ctx.Assert(spawnHull != null, "No dry interior hull found.");

        var getBot = ctx.SpawnCrewBot("MineTesterEmpty", spawnHull!.WorldPosition);
        yield return GameTestWait.Until(() => getBot() != null, 10f, "spawn crew bot");
        var bot = getBot()!;
        RemoveCompetingOutsideResources(ctx, bot, keep: null);

        MineResourcesCoordinator.StartOrToggle(bot, issuer: null);
        yield return GameTestWait.Frames(5);

        ctx.Assert(!MineResourcesCoordinator.IsBotMining(bot), "Bot should not start mining when no resources are in range.");
        ctx.Assert(bot.CurrentHull != null, "Bot should remain inside the submarine.");
    }

    private static IEnumerable<GameTestWait?> InventoryFullPreflight(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        DisableScooter(ctx);
        var sub = Submarine.MainSub!;
        var spawnHull = FindDryInteriorHull(sub);
        ctx.Assert(spawnHull != null, "No dry interior hull found.");

        var getBot = ctx.SpawnCrewBot("MineTesterFull", spawnHull!.WorldPosition);
        yield return GameTestWait.Until(() => getBot() != null, 10f, "spawn crew bot");
        var bot = getBot()!;

        var wrenches = new List<SpawnHandle<Item>>();
        for (int i = 0; i < bot.Inventory.Capacity; i++)
        {
            if (bot.Inventory.SlotTypes[i] == InvSlotType.Any && !bot.Inventory.GetItemsAt(i).Any())
            {
                wrenches.Add(ctx.SpawnItem("wrench", bot.Inventory));
            }
        }
        yield return GameTestWait.Until(() => wrenches.TrueForAll(w => w.IsSpawned), 10f, "fill bot pockets");

        string oreId = ResolveOrePrefabId(ctx);
        Vector2 outsidePos = GetOutsideAirlockPosition(sub);
        Item ore = SpawnOutsideResource(ctx, oreId, outsidePos, bot, includePlants: false);
        ctx.Assert(
            !(MineableResource.TryFrom(ore, out var oreRes) && oreRes.RequiresPlasmaCutter),
            "Inventory-full preflight ore must be detached so cutter availability is irrelevant.");

        MineResourcesCoordinator.StartOrToggle(bot, issuer: null);
        yield return GameTestWait.Frames(5);

        ctx.Assert(!MineResourcesCoordinator.IsBotMining(bot), "Bot with full inventory and no partial stack match should refuse.");
        ctx.Assert(bot.CurrentHull != null, "Bot should stay inside.");
    }

    private static IEnumerable<GameTestWait?> SettingsRangeFilter(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        DisableScooter(ctx);
        var sub = Submarine.MainSub!;
        var spawnHull = FindDryInteriorHull(sub);
        ctx.Assert(spawnHull != null, "No dry interior hull found.");

        var getBot = ctx.SpawnCrewBot("MineTesterRange", spawnHull!.WorldPosition);
        yield return GameTestWait.Until(() => getBot() != null, 10f, "spawn crew bot");
        var bot = getBot()!;

        var bounds = BotLootAndReturnHelpers.GetSubWorldBounds(sub);
        // Place ore 25 m (2500 display units) outside right edge of sub.
        var farPos = new Vector2(bounds.MaxX + 2500f, (bounds.MinY + bounds.MaxY) * 0.5f);
        for (int i = 0; i < 10 && Hull.FindHull(farPos) != null; i++)
        {
            farPos.Y += 100f;
        }

        string oreId = ResolveOrePrefabId(ctx);
        SpawnOutsideResource(ctx, oreId, farPos, bot, includePlants: false);

        MineResourcesSettings.SetRangeMetersForTesting(15f);
        ctx.OnCleanup(() => MineResourcesSettings.SetRangeMetersForTesting(meters: null));

        MineResourcesCoordinator.StartOrToggle(bot, issuer: null);
        yield return GameTestWait.Frames(5);
        ctx.Assert(!MineResourcesCoordinator.IsBotMining(bot), "Ore at 25 m should be ignored when range is 15 m.");

        MineResourcesSettings.SetRangeMetersForTesting(40f);
        MineResourcesCoordinator.StartOrToggle(bot, issuer: null);
        yield return GameTestWait.Frames(2);
        ctx.Assert(MineResourcesCoordinator.IsBotMining(bot), "Ore at 25 m should be accepted when range is 40 m.");

        MineResourcesCoordinator.StartOrToggle(bot, issuer: null, forceCancel: true);
    }

    private static IEnumerable<GameTestWait?> IncludePlantsFilter(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        DisableScooter(ctx);
        var sub = Submarine.MainSub!;
        var spawnHull = FindDryInteriorHull(sub);
        ctx.Assert(spawnHull != null, "No dry interior hull found.");

        var getBot = ctx.SpawnCrewBot("MineTesterPlants", spawnHull!.WorldPosition);
        yield return GameTestWait.Until(() => getBot() != null, 10f, "spawn crew bot");
        var bot = getBot()!;

        string plantId = ResolvePlantPrefabId(ctx);
        Vector2 outsidePos = GetOutsideAirlockPosition(sub);
        Item plant = SpawnOutsideResource(ctx, plantId, outsidePos, bot, includePlants: true);
        ctx.Assert(plant.HasTag(MineableResource.PlantTag), "Plant prefab must carry the plant tag.");

        MineResourcesSettings.SetIncludePlantsForTesting(enabled: false);
        ctx.OnCleanup(() => MineResourcesSettings.SetIncludePlantsForTesting(enabled: null));

        MineResourcesCoordinator.StartOrToggle(bot, issuer: null);
        yield return GameTestWait.Frames(5);
        ctx.Assert(!MineResourcesCoordinator.IsBotMining(bot), "Plant-only target should be ignored when Harvest Plants is disabled.");

        MineResourcesSettings.SetIncludePlantsForTesting(enabled: true);
        MineResourcesCoordinator.StartOrToggle(bot, issuer: null);
        yield return GameTestWait.Frames(2);
        ctx.Assert(MineResourcesCoordinator.IsBotMining(bot), "Plant-only target should be accepted when Harvest Plants is enabled.");

        MineResourcesCoordinator.StartOrToggle(bot, issuer: null, forceCancel: true);
    }

    private static IEnumerable<GameTestWait?> TooHurtPreflight(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        DisableScooter(ctx);
        var sub = Submarine.MainSub!;
        var spawnHull = FindDryInteriorHull(sub);
        ctx.Assert(spawnHull != null, "No dry interior hull found.");

        var getBot = ctx.SpawnCrewBot("MineTesterHurt", spawnHull!.WorldPosition);
        yield return GameTestWait.Until(() => getBot() != null, 10f, "spawn crew bot");
        var bot = getBot()!;

        string oreId = ResolveOrePrefabId(ctx);
        Vector2 outsidePos = GetOutsideAirlockPosition(sub);
        SpawnOutsideResource(ctx, oreId, outsidePos, bot, includePlants: false);

        for (int i = 0; i < 30 && bot.HealthPercentage >= LootCorpsesConfig.MinHealthAbortPercent && !bot.IsDead; i++)
        {
            bot.CharacterHealth.ApplyAffliction(
                bot.AnimController.MainLimb,
                AfflictionPrefab.InternalDamage.Instantiate(8f));
        }

        ctx.Assert(!bot.IsDead, "Hurt-preflight bot must stay alive.");
        ctx.Assert(
            bot.HealthPercentage < LootCorpsesConfig.MinHealthAbortPercent,
            string.Create(CultureInfo.InvariantCulture, $"Bot health {bot.HealthPercentage:0.#}% must be below {LootCorpsesConfig.MinHealthAbortPercent}%."));

        MineResourcesCoordinator.StartOrToggle(bot, issuer: null);
        yield return GameTestWait.Frames(5);

        ctx.Assert(!MineResourcesCoordinator.IsBotMining(bot), "Hurt bot should refuse outside mining.");
        ctx.Assert(bot.CurrentHull != null, "Hurt bot should stay inside.");
    }

    private static IEnumerable<GameTestWait?> LooseOreHarvestAndReturn(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        DisableScooter(ctx);
        var sub = Submarine.MainSub!;
        var spawnHull = FindDryInteriorHull(sub);
        ctx.Assert(spawnHull != null, "No dry interior hull found.");

        var getBot = ctx.SpawnCrewBot("MineTesterLoose", spawnHull!.WorldPosition);
        yield return GameTestWait.Until(() => getBot() != null, 10f, "spawn crew bot");
        var bot = getBot()!;

        string oreId = ResolveOrePrefabId(ctx);
        Vector2 outsidePos = GetOutsideAirlockPosition(sub) + new Vector2(80f, 0f);
        Item ore = SpawnOutsideResource(ctx, oreId, outsidePos, bot, includePlants: false);
        ctx.Assert(!(MineableResource.TryFrom(ore, out var oreRes) && oreRes.RequiresPlasmaCutter), "Happy-path ore must be detached (no cutter phase).");

        MineResourcesCoordinator.StartOrToggle(bot, issuer: null);
        ctx.Assert(MineResourcesCoordinator.IsBotMining(bot), "Bot should begin mining.");

        yield return WaitForMiningCompletion(ctx, bot, 140f, "bot finishes mining and returns");

        ctx.Info($"After mine: botHull={bot.CurrentHull?.RoomName}, oreParent={ore.ParentInventory?.Owner}, oreSub={ore.Submarine?.Info?.Name}");
        ctx.Assert(bot.CurrentHull != null && bot.Submarine == sub, "Bot should be back inside the submarine.");
        ctx.Assert(ore.ParentInventory == null && ore.Submarine == sub, "Mined ore should be dropped on the sub floor.");
        ctx.Assert(bot.Inventory.FindEquippedItemByTag(Tags.HeavyDivingGear) == null, "Diving suit should be stowed/removed on return.");
    }

    private static IEnumerable<GameTestWait?> StandingOrderOverrideAndCancel(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        DisableScooter(ctx);
        var sub = Submarine.MainSub!;
        var spawnHull = FindDryInteriorHull(sub);
        ctx.Assert(spawnHull != null, "No dry interior hull found.");

        var getBot = ctx.SpawnCrewBot("MineTesterOrders", spawnHull!.WorldPosition);
        yield return GameTestWait.Until(() => getBot() != null, 10f, "spawn crew bot");
        var bot = getBot()!;
        var hai = (HumanAIController)bot.AIController;

        string oreId = ResolveOrePrefabId(ctx);
        Vector2 outsidePos = GetOutsideAirlockPosition(sub) + new Vector2(120f, 0f);
        SpawnOutsideResource(ctx, oreId, outsidePos, bot, includePlants: false);

        var cleanupPrefab = OrderPrefab.Prefabs["cleanupitems".ToIdentifier()];
        hai.ObjectiveManager.SetOrder(new Order(cleanupPrefab, Identifier.Empty, target: null, orderGiver: null), speak: false);
        yield return GameTestWait.Frames(2);

        MineResourcesCoordinator.StartOrToggle(bot, issuer: null);
        ctx.Assert(MineResourcesCoordinator.IsBotMining(bot), "Mine resources should override standing order.");
        yield return GameTestWait.Until(
            () => hai.ObjectiveManager.CurrentObjective is MineResourcesObjective,
            5f,
            "MineResourcesObjective becomes CurrentObjective");

        var waitPrefab = OrderPrefab.Prefabs["wait".ToIdentifier()];
        hai.ObjectiveManager.SetOrder(new Order(waitPrefab, Identifier.Empty, target: null, orderGiver: null), speak: false);
        yield return GameTestWait.Frames(2);

        ctx.Assert(!MineResourcesCoordinator.IsBotMining(bot), "Issuing a new vanilla order should cancel Mine resources.");
    }

    private static IEnumerable<GameTestWait?> ScooterBorrowAndReturn(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        var sub = Submarine.MainSub!;
        var spawnHull = FindDryInteriorHull(sub);
        ctx.Assert(spawnHull != null, "No dry interior hull found.");

        var getBot = ctx.SpawnCrewBot("MineTesterScooter", spawnHull!.WorldPosition);
        yield return GameTestWait.Until(() => getBot() != null, 10f, "spawn crew bot");
        var bot = getBot()!;

        Item? cabinet = Item.ItemList.Find(it =>
            it.Submarine == sub &&
            it.CurrentHull != null &&
            !it.HasTag(Tags.DontTakeItems) &&
            !it.HasTag(Tags.DivingGear) &&
            it.HasAccess(bot) &&
            it.GetComponent<ItemContainer>() is { Inventory: not null } cont &&
            !cont.Inventory.IsFull() &&
            cont.DrawInventory);
        ctx.Assert(cabinet != null, "No accessible cabinet with empty space found on sub.");

        var cabinetInv = cabinet!.GetComponent<ItemContainer>()!.Inventory;
        var scooter = ctx.SpawnItem("underwaterscooter", cabinetInv);
        yield return GameTestWait.Until(() => scooter.IsSpawned, 10f, "spawn scooter");

        var battery = ctx.SpawnItem("batterycell", scooter.Value!.OwnInventory!);
        yield return GameTestWait.Until(() => battery.IsSpawned, 10f, "spawn scooter battery");

        string oreId = ResolveOrePrefabId(ctx);
        Vector2 outsidePos = GetOutsideAirlockPosition(sub) + new Vector2(80f, 0f);
        Item ore = SpawnOutsideResource(ctx, oreId, outsidePos, bot, includePlants: false);

        MineResourcesSettings.SetUseScooterForTesting(enabled: false);
        ctx.OnCleanup(() => MineResourcesSettings.SetUseScooterForTesting(enabled: null));

        MineResourcesCoordinator.StartOrToggle(bot, issuer: null);
        yield return GameTestWait.Frames(5);
        ctx.Assert(!DivingScooter.BotHasAny(bot), "Bot must not grab scooter when mining scooter setting is disabled.");
        MineResourcesCoordinator.StartOrToggle(bot, issuer: null, forceCancel: true);
        yield return GameTestWait.Frames(2);

        MineResourcesSettings.SetUseScooterForTesting(enabled: true);
        MineResourcesCoordinator.StartOrToggle(bot, issuer: null);
        ctx.Assert(MineResourcesCoordinator.IsBotMining(bot), "Bot should begin mining with scooter enabled.");

        yield return WaitForMiningCompletion(ctx, bot, 140f, "bot finishes mining and returns scooter");

        ctx.Assert(bot.CurrentHull != null && bot.Submarine == sub, "Bot should be back inside the submarine.");
        ctx.Assert(ore.ParentInventory == null && ore.Submarine == sub, "Mined ore should be dropped on the sub floor.");
        ctx.Assert(!DivingScooter.BotHasAny(bot), "Bot should no longer carry the borrowed scooter.");
        ctx.Assert(scooter.Value!.ParentInventory == cabinetInv, "Borrowed scooter should be returned to its original cabinet.");
    }

    private static IEnumerable<GameTestWait?> NoCutterPreflight(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        DisableScooter(ctx);
        DisablePlants(ctx);
        var sub = Submarine.MainSub!;
        var spawnHull = FindDryInteriorHull(sub);
        ctx.Assert(spawnHull != null, "No dry interior hull found.");

        var getBot = ctx.SpawnCrewBot("MineTesterNoCutter", spawnHull!.WorldPosition);
        yield return GameTestWait.Until(() => getBot() != null, 10f, "spawn crew bot");
        var bot = getBot()!;

        ReserveExistingCutters(ctx, bot);

        string oreId = ResolveOrePrefabId(ctx);
        Vector2 outsidePos = GetOutsideAirlockPosition(sub) + new Vector2(80f, 0f);
        Item ore = SpawnAttachedOre(ctx, oreId, outsidePos, bot);
        ctx.Assert((MineableResource.TryFrom(ore, out var oreRes) && oreRes.RequiresPlasmaCutter), "No-cutter ore must require a plasma cutter.");

        MineResourcesCoordinator.StartOrToggle(bot, issuer: null);
        yield return GameTestWait.Frames(5);

        ctx.Assert(!MineResourcesCoordinator.IsBotMining(bot), "Bot should refuse mining when only attached ores are in range and no cutter is available.");
        ctx.Assert(bot.CurrentHull != null, "Bot should stay inside.");
    }

    private static IEnumerable<GameTestWait?> CutterBorrowAndReturn(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        DisableScooter(ctx);
        DisablePlants(ctx);
        var sub = Submarine.MainSub!;
        var spawnHull = FindDryInteriorHull(sub);
        ctx.Assert(spawnHull != null, "No dry interior hull found.");

        var getBot = ctx.SpawnCrewBot("MineTesterCutter", spawnHull!.WorldPosition);
        yield return GameTestWait.Until(() => getBot() != null, 10f, "spawn crew bot");
        var bot = getBot()!;

        // Hide stock cutters so the bot must borrow the one we spawn and return to our cabinet.
        ReserveExistingCutters(ctx, bot);

        Item? cabinet = Item.ItemList.Find(it =>
            it.Submarine == sub &&
            it.CurrentHull != null &&
            !it.HasTag(Tags.DontTakeItems) &&
            !it.HasTag(Tags.DivingGear) &&
            it.HasAccess(bot) &&
            it.GetComponent<ItemContainer>() is { Inventory: not null } cont &&
            cont.Inventory.CanProbablyBePut(ctx.RequireItemPrefab("plasmacutter")) &&
            cont.Inventory.EmptySlotCount >= 1 &&
            cont.DrawInventory);
        ctx.Assert(cabinet != null, "No accessible cabinet that can hold a plasma cutter found on sub.");

        var cabinetInv = cabinet!.GetComponent<ItemContainer>()!.Inventory;
        var cutter = ctx.SpawnItem("plasmacutter", cabinetInv);
        yield return GameTestWait.Until(() => cutter.IsSpawned, 10f, "spawn plasma cutter");

        var oxygen = ctx.SpawnItem("oxygentank", cutter.Value!.OwnInventory!);
        yield return GameTestWait.Until(() => oxygen.IsSpawned, 10f, "spawn cutter oxygen tank");
        ctx.Assert(PlasmaCutter.TryFrom(cutter.Value, out var spawnedCutter) && spawnedCutter.IsFueled, "Spawned plasma cutter must be fueled.");

        // FindBestAvailableCutterOnSub reads ItemIndex; rebuild so the freshly spawned cutter is visible
        // (stock cutters keep the cuttingequipment bucket non-empty, so the helper won't auto-rebuild).
        ItemIndex.Rebuild();

        string oreId = ResolveOrePrefabId(ctx);
        Vector2 outsidePos = GetOutsideAirlockPosition(sub) + new Vector2(80f, 0f);
        Item ore = SpawnAttachedOre(ctx, oreId, outsidePos, bot);

        var homeSub = BotLootAndReturnHelpers.ResolveHomeSub(bot, out var allowedSubs);
        ctx.Assert(homeSub != null, "Bot must resolve a home submarine.");
        Item? indexedCutter = MineResourcesHelpers.FindBestAvailableCutterOnSub(bot, allowedSubs, Timing.TotalTimeUnpaused);
        ctx.Assert(
            indexedCutter == cutter.Value,
            $"Preflight must see the spawned cabinet cutter (found={indexedCutter?.Prefab.Identifier.Value ?? "null"}#{indexedCutter?.ID}).");

        MineResourcesCoordinator.StartOrToggle(bot, issuer: null);
        ctx.Assert(MineResourcesCoordinator.IsBotMining(bot), "Bot should begin mining with a fueled cutter available.");

        yield return WaitForMiningCompletion(ctx, bot, 170f, "bot finishes cutting ore and returns cutter");

        ctx.Info($"After cut: botHull={bot.CurrentHull?.RoomName}, oreParent={ore.ParentInventory?.Owner}, oreSub={ore.Submarine?.Info?.Name}, cutterParent={cutter.Value!.ParentInventory?.Owner}");
        ctx.Assert(bot.CurrentHull != null && bot.Submarine == sub, "Bot should be back inside the submarine.");
        ctx.Assert(ore.ParentInventory == null && ore.Submarine == sub, "Cut ore should be dropped on the sub floor.");
        ctx.Assert(cutter.Value!.ParentInventory == cabinetInv, "Borrowed plasma cutter should be returned to its original cabinet.");
        ctx.Assert(bot.Inventory.FindEquippedItemByTag(Tags.HeavyDivingGear) == null, "Diving suit should be stowed/removed on return.");
        ctx.Assert(
            bot.Inventory.FindAllItems(PlasmaCutter.IsMatch, recursive: true).Count == 0,
            "Bot should no longer carry the borrowed plasma cutter.");
    }

    private static void DisableScooter(GameTestContext ctx)
    {
        MineResourcesSettings.SetUseScooterForTesting(enabled: false);
        ctx.OnCleanup(() => MineResourcesSettings.SetUseScooterForTesting(enabled: null));
    }

    private static void DisablePlants(GameTestContext ctx)
    {
        MineResourcesSettings.SetIncludePlantsForTesting(enabled: false);
        ctx.OnCleanup(() => MineResourcesSettings.SetIncludePlantsForTesting(enabled: null));
    }

    /// <summary>
    /// Remove every eligible outside mining target except <paramref name="keep"/> so the bot
    /// cannot finish (or stall) on a natural level mineral.
    /// </summary>
    private static void RemoveCompetingOutsideResources(GameTestContext ctx, Character bot, Item? keep)
    {
        int removed = 0;
        foreach (Item item in Item.ItemList.ToArray())
        {
            if (item == null || item.Removed || ReferenceEquals(item, keep)) { continue; }
            if (item.Submarine != null || item.CurrentHull != null) { continue; }
            if (!MineResourcesHelpers.IsEligibleResourceItem(item, bot, includePlants: true)) { continue; }

            Entity.Spawner?.AddEntityToRemoveQueue(item);
            removed++;
        }

        Entity.Spawner?.Update();
        ctx.Info(string.Create(CultureInfo.InvariantCulture, $"Removed {removed} competing outside resource(s)."));
    }

    /// <summary>
    /// Reserves every existing plasma cutter so preflight / grab logic cannot use stock Dugong tools.
    /// Uses a long TTL and releases on cleanup so later scenarios are unaffected.
    /// </summary>
    private static void ReserveExistingCutters(GameTestContext ctx, Character bot)
    {
        const ushort fakeOwnerId = ushort.MaxValue;
        const double ttlSeconds = 300.0;
        var reservedIds = new List<ushort>();
        double now = Timing.TotalTimeUnpaused;

        foreach (Item item in Item.ItemList)
        {
            if (!PlasmaCutter.IsMatch(item) || item.Removed) { continue; }
            if (item.GetRootInventoryOwner() is Character owner && owner == bot) { continue; }

            if (LoadoutCoordinator.Reservations.TryReserve(item.ID, fakeOwnerId, now, ttlSeconds))
            {
                reservedIds.Add(item.ID);
            }
        }

        ctx.Info($"Reserved {reservedIds.Count} existing plasma cutter(s) away from the mining bot.");
        ctx.OnCleanup(() =>
        {
            for (int i = 0; i < reservedIds.Count; i++)
            {
                LoadoutCoordinator.Reservations.Release(reservedIds[i], fakeOwnerId);
            }
        });
    }

    private static Item SpawnAttachedOre(GameTestContext ctx, string prefabId, Vector2 worldPos, Character bot)
    {
        Item ore = SpawnOutsideResource(ctx, prefabId, worldPos, bot, includePlants: false);
        var holdable = ore.GetComponent<Holdable>();
        ctx.Assert(holdable != null, $"Ore '{prefabId}' must have a Holdable component to attach.");
        ctx.Assert(
            MineableResource.GetLevelResourceComponent(ore) != null,
            $"Ore '{prefabId}' must have a LevelResource component.");

        holdable!.Attached = true;
        ctx.Assert(MineableResource.IsLevelResourceAttached(ore), "Ore Holdable.Attached must report as attached.");
        ctx.Assert((MineableResource.TryFrom(ore, out var oreRes) && oreRes.RequiresPlasmaCutter), "Attached ore must require a plasma cutter.");
        ctx.Assert(
            MineResourcesHelpers.IsEligibleResourceItem(ore, bot, includePlants: false),
            "Attached ore must remain an eligible mining target.");
        ctx.Info($"Attached ore '{prefabId}' (#{ore.ID}) for cutter scenarios.");
        return ore;
    }

    private static GameTestWait WaitForMiningCompletion(GameTestContext ctx, Character bot, float timeoutSeconds, string description)
    {
        MineResourcesPhase? lastPhase = null;
        double nextHeartbeat = Timing.TotalTimeUnpaused + 15.0;
        return GameTestWait.Until(() =>
        {
            var obj = MineResourcesCoordinator.GetActiveObjective(bot);
            double now = Timing.TotalTimeUnpaused;
            if (obj != null && (obj.Phase != lastPhase || now >= nextHeartbeat))
            {
                lastPhase = obj.Phase;
                nextHeartbeat = now + 15.0;
                var om = (bot.AIController as HumanAIController)?.ObjectiveManager;
                string curObj = om?.CurrentObjective?.DebugTag ?? "none";
                string leafObj = om?.CurrentObjective?.GetSubObjectivesRecursive(includingSelf: true).LastOrDefault()?.DebugTag ?? "none";
                ctx.Info($"[{bot.Name}] Phase -> {obj.Phase} (reason={obj.LastTransitionReason}, hull={bot.CurrentHull?.RoomName ?? "outside"}, pos={bot.WorldPosition}, activeObj={curObj}, leaf={leafObj})");
            }
            return !MineResourcesCoordinator.IsBotMining(bot);
        }, timeoutSeconds, description);
    }

    private static string ResolveOrePrefabId(GameTestContext ctx)
    {
        foreach (string id in OrePrefabCandidates)
        {
            if (ItemPrefab.Prefabs.TryGet(id.ToIdentifier(), out var prefab) &&
                prefab != null &&
                prefab.Tags.Contains(MineableResource.OreTag))
            {
                return id;
            }
        }

        throw ctx.Fail(
            "No ore-tagged mineral prefab found among candidates: " + string.Join(", ", OrePrefabCandidates));
    }

    private static string ResolvePlantPrefabId(GameTestContext ctx)
    {
        foreach (string id in PlantPrefabCandidates)
        {
            if (ItemPrefab.Prefabs.TryGet(id.ToIdentifier(), out var prefab) &&
                prefab != null &&
                prefab.Tags.Contains(MineableResource.PlantTag))
            {
                return id;
            }
        }

        throw ctx.Fail(
            "No plant-tagged prefab found among candidates: " + string.Join(", ", PlantPrefabCandidates));
    }

    private static Item SpawnOutsideResource(
        GameTestContext ctx,
        string prefabId,
        Vector2 worldPos,
        Character bot,
        bool includePlants)
    {
        var prefab = ItemPrefab.Find(name: null, prefabId.ToIdentifier());
        ctx.Assert(prefab != null, $"ItemPrefab '{prefabId}' not found.");

        Item? spawned = null;
        Entity.Spawner!.AddItemToSpawnQueue(prefab!, worldPos, onSpawned: item =>
        {
            spawned = item;
            if (item?.body != null)
            {
                item.body.FarseerBody.IgnoreGravity = true;
                item.body.LinearVelocity = Vector2.Zero;
            }
        });
        Entity.Spawner.Update();
        ctx.Assert(spawned != null && !spawned.Removed, $"Failed to spawn '{prefabId}' in world.");

        // Plants often require LevelResource or an attached Pickable/Holdable to be eligible.
        if (spawned!.HasTag(MineableResource.PlantTag) &&
            !MineResourcesHelpers.IsEligibleResourceItem(spawned, bot, includePlants: true))
        {
            var holdable = spawned.GetComponent<Holdable>();
            if (holdable != null)
            {
                holdable.Attached = true;
            }
        }

        ctx.Assert(
            MineResourcesHelpers.IsEligibleResourceItem(spawned, bot, includePlants),
            $"Spawned '{prefabId}' at {worldPos} is not an eligible mining resource " +
            $"(sub={spawned.Submarine?.Info?.Name ?? "null"}, hull={spawned.CurrentHull?.RoomName ?? "null"}, " +
            $"attached={MineableResource.IsLevelResourceAttached(spawned)}, " +
            $"levelResource={MineableResource.GetLevelResourceComponent(spawned) != null}).");
        ctx.Assert(
            spawned.Submarine == null && spawned.CurrentHull == null,
            $"Resource must spawn outside sub (sub={spawned.Submarine}, hull={spawned.CurrentHull}).");

        ctx.OnCleanup(() =>
        {
            if (spawned != null && !spawned.Removed)
            {
                Entity.Spawner?.AddEntityToRemoveQueue(spawned);
            }
        });
        // Natural DevSandbox minerals must not steal or stall the scenario after our target is handled.
        RemoveCompetingOutsideResources(ctx, bot, keep: spawned);
        ctx.Info($"Spawned outside resource '{prefabId}' at {spawned.WorldPosition}.");
        return spawned;
    }

    private static Hull? FindDryInteriorHull(Submarine sub)
    {
        Hull? airlock = Hull.HullList.Find(h => h.Submarine == sub && h.IsAirlock);
        Hull? bestWithSuitLocker = null;
        float bestWithSuitLockerDistSq = float.MaxValue;
        Hull? bestDry = null;
        float bestDryDistSq = float.MaxValue;

        foreach (Hull hull in Hull.HullList)
        {
            if (hull.Submarine != sub || hull.IsWetRoom || hull.WaterPercentage >= 5f) { continue; }

            float distSq = airlock != null
                ? Vector2.DistanceSquared(hull.WorldPosition, airlock.WorldPosition)
                : 0f;

            bool hasSuitLocker = Item.ItemList.Exists(it =>
                it.CurrentHull == hull &&
                it.HasTag("diving".ToIdentifier()) &&
                it.GetComponent<ItemContainer>() != null);

            if (hasSuitLocker && distSq < bestWithSuitLockerDistSq)
            {
                bestWithSuitLocker = hull;
                bestWithSuitLockerDistSq = distSq;
            }
            if (distSq < bestDryDistSq)
            {
                bestDry = hull;
                bestDryDistSq = distSq;
            }
        }

        return bestWithSuitLocker ?? bestDry;
    }

    private static Vector2 GetOutsideAirlockPosition(Submarine sub)
    {
        var bounds = BotLootAndReturnHelpers.GetSubWorldBounds(sub);
        float x = (bounds.MinX + bounds.MaxX) * 0.5f;
        foreach (Hull hull in Hull.HullList)
        {
            if (hull.Submarine == sub && hull.IsAirlock)
            {
                x = hull.WorldPosition.X;
                break;
            }
        }

        var pos = new Vector2(x, bounds.MaxY + 180f);
        for (int i = 0; i < 10 && Hull.FindHull(pos) != null; i++)
        {
            pos.Y += 100f;
        }
        return pos;
    }

#if CLIENT
    private static IEnumerable<GameTestWait?> BadgeClickRecallAndReturn(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        DisableScooter(ctx);
        MineResourcesSettings.SetIncludePlantsForTesting(enabled: false);
        ctx.OnCleanup(() => MineResourcesSettings.SetIncludePlantsForTesting(enabled: null));
        MineResourcesSettings.SetRangeMetersForTesting(40f);
        ctx.OnCleanup(() => MineResourcesSettings.SetRangeMetersForTesting(meters: null));

        var sub = Submarine.MainSub!;
        var spawnHull = FindDryInteriorHull(sub);
        ctx.Assert(spawnHull != null, "No dry interior hull found.");

        var getBot = ctx.SpawnCrewBot("MineTesterBadgeRecall", spawnHull!.WorldPosition);
        yield return GameTestWait.Until(() => getBot() != null, 10f, "spawn crew bot");
        var bot = getBot()!;

        RemoveCompetingOutsideResources(ctx, bot, keep: null);

        string oreId = ResolveOrePrefabId(ctx);
        Vector2 outsidePos = GetOutsideAirlockPosition(sub) + new Vector2(900f, 0f);
        for (int i = 0; i < 10 && Hull.FindHull(outsidePos) != null; i++)
        {
            outsidePos.Y += 100f;
        }
        Item ore = SpawnOutsideResource(ctx, oreId, outsidePos, bot, includePlants: false);
        ctx.Assert(!(MineableResource.TryFrom(ore, out var oreRes) && oreRes.RequiresPlasmaCutter), "Badge recall test ore must be detached.");

        MineResourcesCoordinator.StartOrToggle(bot, issuer: null);
        ctx.Assert(MineResourcesCoordinator.IsBotMining(bot), "Bot should begin mining.");
        ctx.Assert(!MineResourcesCoordinator.IsBotReturning(bot), "Bot should not be returning immediately after start.");

        GUIButton? badgeBtn = null;
        Color? glowColor = null;
        string? activeTag = null;
        yield return GameTestWait.Until(
            () => CrewListMissionBadgeManager.TryGetBadgeForTesting(bot, out badgeBtn, out glowColor, out activeTag) && badgeBtn != null,
            5f,
            "crew-list mining badge appears");

        ctx.Assert(activeTag == "improvedbots.missionbadge.mine", $"Expected mine badge tag, got '{activeTag}'.");
        ctx.Assert(glowColor == Color.LightGreen, $"Expected initial badge glow Color.LightGreen, got {glowColor}.");
        ctx.Assert(badgeBtn!.HoverCursor == CursorState.Hand, $"Expected Hand cursor on clickable badge, got {badgeBtn.HoverCursor}.");

        yield return GameTestWait.Until(
            () => bot.CurrentHull == null && MineResourcesCoordinator.IsBotMining(bot),
            60f,
            "miner exits sub into open water");
        ctx.Assert(!MineResourcesCoordinator.IsBotReturning(bot), "Miner should not be returning before badge click.");

        ctx.OnCleanup(() =>
        {
            if (GUI.PauseMenuOpen) { GUI.TogglePauseMenu(); }
        });

        if (!GUI.PauseMenuOpen) { GUI.TogglePauseMenu(); }
        yield return GameTestWait.Frames(1);
        ctx.Assert(GameMain.Instance?.Paused == true, "Game should be paused before clicking the badge.");

        bool handled = badgeBtn.OnClicked != null && badgeBtn.OnClicked(badgeBtn, badgeBtn.UserData);
        ctx.Assert(handled, "Clicking the active mining badge while paused must be handled.");
        ctx.Assert(MineResourcesCoordinator.IsBotReturning(bot), "Bot must immediately enter returning state on badge click.");

        var activeObj = MineResourcesCoordinator.GetActiveObjective(bot);
        ctx.Assert(
            activeObj?.Phase == MineResourcesPhase.ReturningToSub,
            $"Expected ReturningToSub phase after badge click, got {activeObj?.Phase}.");

        bool stillShown = CrewListMissionBadgeManager.TryGetBadgeForTesting(bot, out var updatedBtn, out var updatedGlow, out var updatedTag);
        ctx.Assert(stillShown && updatedBtn != null, "Returning badge must remain visible after recall click.");
        ctx.Assert(updatedTag == "improvedbots.missionbadge.mine", $"Expected mine badge tag while returning, got '{updatedTag}'.");
        ctx.Assert(
            updatedGlow == new Color(255, 200, 80, 255),
            $"Expected amber returning badge glow (255,200,80,255), got {updatedGlow}.");
        ctx.Assert(
            updatedBtn!.HoverCursor == CursorState.Default,
            $"Expected Default cursor on non-clickable returning badge, got {updatedBtn.HoverCursor}.");

        if (GUI.PauseMenuOpen) { GUI.TogglePauseMenu(); }
        yield return WaitForMiningCompletion(ctx, bot, 120f, "recalled bot returns to sub and finishes");

        ctx.Assert(bot.CurrentHull != null && bot.Submarine == sub, "Recalled bot should be back inside the submarine.");
        ctx.Assert(!MineResourcesCoordinator.IsBotMining(bot), "IsBotMining should be false after return completes.");
        ctx.Assert(!MineResourcesCoordinator.IsBotReturning(bot), "IsBotReturning should be false after return completes.");

        yield return GameTestWait.Frames(3);
        ctx.Assert(
            !CrewListMissionBadgeManager.TryGetBadgeForTesting(bot, out _, out _, out _),
            "Crew-list mission badge should clear after return completes.");
    }
#endif

    private static IEnumerable<GameTestWait?> TwoHandedCutterStowsWeaponAndPreservesWhenBlocked(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        var sub = Submarine.MainSub!;
        var spawnHull = FindDryInteriorHull(sub);
        ctx.Assert(spawnHull != null, "No dry interior hull found.");

        var getBot = ctx.SpawnCrewBot("TwoHandMineBot", spawnHull!.WorldPosition);
        yield return GameTestWait.Until(() => getBot() != null, 10f, "spawn temp crew bot");
        var tempBot = getBot()!;
        yield return GameTestWait.Frames(2);

        if (tempBot.Inventory.GetItemInLimbSlot(InvSlotType.Bag) is { } existingBag)
        {
            existingBag.Drop(tempBot);
        }

        var rifle = ctx.SpawnItem("assaultrifle", tempBot.WorldPosition);
        var cutter = ctx.SpawnItem("plasmacutter", tempBot.WorldPosition);
        var toolbelt = ctx.SpawnItem("toolbelt", tempBot.WorldPosition);
        yield return GameTestWait.Until(() => rifle.IsSpawned && cutter.IsSpawned && toolbelt.IsSpawned, 10f, "spawn rifle, cutter, and toolbelt");

        // Part A: empty Bag -> TryEquipPlasmaCutter should stow assaultrifle into Bag and equip cutter.
        bool equippedRifleA = tempBot.Inventory.TryPutItem(rifle.Value!, tempBot, [InvSlotType.LeftHand, InvSlotType.RightHand], createNetworkEvent: true);
        ctx.Assert(equippedRifleA, "Part A: failed to equip assaultrifle.");
        bool putCutterA = tempBot.TryPutItemInAnySlot(cutter.Value!);
        ctx.Assert(putCutterA, "Part A: failed to place plasmacutter in pocket.");
        ctx.Assert(tempBot.Inventory.GetItemInLimbSlot(InvSlotType.Bag) == null, "Part A: Bag must be empty.");

        bool resultA = PlasmaCutter.TryFrom(cutter.Value, out var cutterA) && cutterA.TryEquip(tempBot);
        ctx.Assert(resultA, "Part A: TryEquipPlasmaCutter should succeed when Bag is empty for a held 2H weapon.");
        ctx.Assert(tempBot.Inventory.GetItemInLimbSlot(InvSlotType.Bag) == rifle.Value, "Part A: assaultrifle should be stowed in Bag.");
        ctx.Assert(tempBot.HasEquippedItem(cutter.Value!), "Part A: plasmacutter should be equipped.");

        // Part B: occupied Bag -> TryEquipPlasmaCutter must never drop assaultrifle on the floor.
        bool putCutterB = tempBot.TryPutItemInAnySlot(cutter.Value!);
        ctx.Assert(putCutterB, "Part B: failed to move plasmacutter to pocket.");
        bool equippedRifleB = tempBot.Inventory.TryPutItem(rifle.Value!, tempBot, [InvSlotType.LeftHand, InvSlotType.RightHand], createNetworkEvent: true);
        ctx.Assert(equippedRifleB, "Part B: failed to re-equip assaultrifle.");
        bool equippedBelt = tempBot.Inventory.TryPutItem(toolbelt.Value!, tempBot, [InvSlotType.Bag], createNetworkEvent: true);
        ctx.Assert(equippedBelt, "Part B: failed to equip toolbelt in Bag.");

        if (PlasmaCutter.TryFrom(cutter.Value, out var cutterB)) { cutterB.TryEquip(tempBot); }
        ctx.Assert(tempBot.Inventory.Contains(rifle.Value!), "Part B: bot dropped assaultrifle when Bag was occupied during TryEquipPlasmaCutter.");
    }
}
#endif