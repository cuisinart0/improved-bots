#if DEBUG
using ImprovedBots.Common;
using ImprovedBots.Common.Items;
using ImprovedBots.Core.LootCorpses;
using ImprovedBots.LootCorpses;
using ImprovedBots.Scheduling;
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;

namespace ImprovedBots.Testing.Scenarios;

/// <summary>
/// Live in-game integration tests for the Loot Corpses feature.
/// </summary>
internal static class LootCorpsesScenarios
{
    private const string SandboxSub = "Dugong";

    public static void Register()
    {
        GameTestRegistry.Register(new GameTest
        {
            Name = "lootcorpses.no_corpses_in_range",
            Description = "Issuing Loot corpses with no outside corpses in range keeps the bot inside and speaks in chat.",
            TimeoutSeconds = 15f,
            RequiredSub = SandboxSub,
            Run = NoCorpsesInRange
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "lootcorpses.inventory_full_preflight",
            Description = "Bot with full inventory and no matching partial stacks refuses without leaving sub.",
            TimeoutSeconds = 20f,
            RequiredSub = SandboxSub,
            Run = InventoryFullPreflight
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "lootcorpses.settings_range_filter",
            Description = "Adjusting LootCorpsesSettings range excludes corpses beyond the new radius.",
            TimeoutSeconds = 20f,
            RequiredSub = SandboxSub,
            Run = SettingsRangeFilter
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "lootcorpses.single_and_multi_corpse",
            Description = "Bot equips diving gear, loots 2 outside monsters, ignores dead friendly crew, returns, stows suit, and drops loot.",
            TimeoutSeconds = 150f,
            RequiredSub = SandboxSub,
            Run = SingleAndMultiCorpse
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "lootcorpses.stacking_and_backpack",
            Description = "Bot tops off existing partial stack first, uses backpack slots, and preserves backpack on drop.",
            TimeoutSeconds = 150f,
            RequiredSub = SandboxSub,
            Run = StackingAndBackpack
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "lootcorpses.standing_order_override_and_cancel",
            Description = "Loot corpses overrides standing orders at priority 71 and cancels when a new vanilla order is issued.",
            TimeoutSeconds = 20f,
            RequiredSub = SandboxSub,
            Run = StandingOrderOverrideAndCancel
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "lootcorpses.dead_human_filters",
            Description = "Bot loots dead human outside, skips ID card, 0% empty tank, and worn suit, and extracts non-empty O2 tank.",
            TimeoutSeconds = 150f,
            RequiredSub = SandboxSub,
            Run = DeadHumanFilters
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "lootcorpses.scooter_borrow_and_return",
            Description = "When Grab Underwater Scooter is enabled, bot borrows a charged scooter from a cabinet, loots outside, and returns the scooter to the same cabinet.",
            TimeoutSeconds = 150f,
            RequiredSub = SandboxSub,
            Run = ScooterBorrowAndReturn
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "lootcorpses.large_corpse_on_sub",
            Description = "Bot loots a large hammerhead corpse resting right on top of the submarine hull.",
            TimeoutSeconds = 150f,
            RequiredSub = SandboxSub,
            Run = LargeCorpseOnSub
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "lootcorpses.twohanded.skips_cargoscooter_when_bag_occupied",
            Description = "FindBestAvailableScooter does not select a two-handed cargo scooter when the bot holds an unstowable 2H weapon with an occupied Bag slot.",
            TimeoutSeconds = 20f,
            RequiredSub = SandboxSub,
            Run = TwoHandedSkipsCargoScooterWhenBagOccupied
        });
    }

    private static IEnumerable<GameTestWait?> NoCorpsesInRange(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        var sub = Submarine.MainSub!;
        var spawnHull = FindDryInteriorHull(sub);
        ctx.Assert(spawnHull != null, "No dry interior hull found.");

        var getBot = ctx.SpawnCrewBot("LootTesterEmpty", spawnHull!.WorldPosition);
        yield return GameTestWait.Until(() => getBot() != null, 10f, "spawn crew bot");
        var bot = getBot()!;

        LootCorpsesCoordinator.StartOrToggle(bot, issuer: null);
        yield return GameTestWait.Frames(5);

        ctx.Assert(!LootCorpsesCoordinator.IsBotLooting(bot), "Bot should not start looting when no corpses are in range.");
        ctx.Assert(bot.CurrentHull != null, "Bot should remain inside the submarine.");
    }

    private static IEnumerable<GameTestWait?> InventoryFullPreflight(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        var sub = Submarine.MainSub!;
        var spawnHull = FindDryInteriorHull(sub);
        ctx.Assert(spawnHull != null, "No dry interior hull found.");

        var getBot = ctx.SpawnCrewBot("LootTesterFull", spawnHull!.WorldPosition);
        yield return GameTestWait.Until(() => getBot() != null, 10f, "spawn crew bot");
        var bot = getBot()!;

        // Fill all Any slots with non-stackable wrenches.
        var wrenches = new List<SpawnHandle<Item>>();
        for (int i = 0; i < bot.Inventory.Capacity; i++)
        {
            if (bot.Inventory.SlotTypes[i] == InvSlotType.Any && !bot.Inventory.GetItemsAt(i).Any())
            {
                wrenches.Add(ctx.SpawnItem("wrench", bot.Inventory));
            }
        }
        yield return GameTestWait.Until(() => wrenches.TrueForAll(w => w.IsSpawned), 10f, "fill bot pockets");

        Vector2 outsidePos = GetOutsideAirlockPosition(sub);
        Character? corpse = null;
        var corpseLoot = new SpawnHandle<Item>();
        SpawnDeadHuman(ctx, "DeadBanditFull", CharacterTeamType.Team2, outsidePos, c =>
        {
            corpse = c;
            corpseLoot = ctx.SpawnItem("antibleeding1", c.Inventory);
        });
        yield return GameTestWait.Until(() => corpse != null && corpseLoot.IsSpawned, 10f, "spawn outside corpse");
        ctx.Assert(corpse!.Submarine == null && corpse.CurrentHull == null, $"Corpse must spawn outside sub (sub={corpse.Submarine}, hull={corpse.CurrentHull}).");

        LootCorpsesCoordinator.StartOrToggle(bot, issuer: null);
        yield return GameTestWait.Frames(5);

        ctx.Assert(!LootCorpsesCoordinator.IsBotLooting(bot), "Bot with full inventory and no partial stack match should refuse.");
        ctx.Assert(bot.CurrentHull != null, "Bot should stay inside.");
    }

    private static IEnumerable<GameTestWait?> SettingsRangeFilter(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        var sub = Submarine.MainSub!;
        var spawnHull = FindDryInteriorHull(sub);
        ctx.Assert(spawnHull != null, "No dry interior hull found.");

        var getBot = ctx.SpawnCrewBot("LootTesterRange", spawnHull!.WorldPosition);
        yield return GameTestWait.Until(() => getBot() != null, 10f, "spawn crew bot");
        var bot = getBot()!;

        var bounds = BotLootAndReturnHelpers.GetSubWorldBounds(sub);
        // Place corpse 25 m (2500 display units) outside right edge of sub.
        var farPos = new Vector2(bounds.MaxX + 2500f, (bounds.MinY + bounds.MaxY) * 0.5f);
        Character? corpse = null;
        var loot = new SpawnHandle<Item>();
        SpawnDeadHuman(ctx, "DeadBanditFar", CharacterTeamType.Team2, farPos, c =>
        {
            corpse = c;
            loot = ctx.SpawnItem("steel", c.Inventory);
        });
        yield return GameTestWait.Until(() => corpse != null && loot.IsSpawned, 10f, "spawn far corpse");

        LootCorpsesSettings.SetRangeMetersForTesting(15f);
        ctx.OnCleanup(() => LootCorpsesSettings.SetRangeMetersForTesting(meters: null));

        LootCorpsesCoordinator.StartOrToggle(bot, issuer: null);
        yield return GameTestWait.Frames(5);
        ctx.Assert(!LootCorpsesCoordinator.IsBotLooting(bot), "Corpse at 25 m should be ignored when range is 15 m.");

        LootCorpsesSettings.SetRangeMetersForTesting(40f);
        LootCorpsesCoordinator.StartOrToggle(bot, issuer: null);
        yield return GameTestWait.Frames(2);
        ctx.Assert(LootCorpsesCoordinator.IsBotLooting(bot), "Corpse at 25 m should be accepted when range is 40 m.");

        LootCorpsesCoordinator.StartOrToggle(bot, issuer: null, forceCancel: true);
    }

    private static IEnumerable<GameTestWait?> SingleAndMultiCorpse(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        var sub = Submarine.MainSub!;
        var spawnHull = FindDryInteriorHull(sub);
        ctx.Assert(spawnHull != null, "No dry interior hull found.");

        var getBot = ctx.SpawnCrewBot("LootTesterMulti", spawnHull!.WorldPosition);
        yield return GameTestWait.Until(() => getBot() != null, 10f, "spawn crew bot");
        var bot = getBot()!;

        Vector2 outsidePos = GetOutsideAirlockPosition(sub);
        Character? monster1 = null;
        Character? monster2 = null;
        Character? friendlyCorpse = null;
        var loot1 = new SpawnHandle<Item>();
        var loot2 = new SpawnHandle<Item>();
        var friendlyItem = new SpawnHandle<Item>();

        SpawnDeadHuman(ctx, "PirateOne", CharacterTeamType.Team2, outsidePos + new Vector2(80f, 0f), c =>
        {
            monster1 = c;
            loot1 = ctx.SpawnItem("steel", c.Inventory);
        });
        SpawnDeadHuman(ctx, "PirateTwo", CharacterTeamType.Team2, outsidePos + new Vector2(180f, 0f), c =>
        {
            monster2 = c;
            loot2 = ctx.SpawnItem("iron", c.Inventory);
        });
        SpawnDeadHuman(ctx, "FriendlyDead", CharacterTeamType.Team1, outsidePos + new Vector2(40f, 0f), c =>
        {
            friendlyCorpse = c;
            friendlyItem = ctx.SpawnItem("titanium", c.Inventory);
        });

        yield return GameTestWait.Until(
            () => monster1 != null && monster2 != null && friendlyCorpse != null &&
                  loot1.IsSpawned && loot2.IsSpawned && friendlyItem.IsSpawned,
            10f,
            "spawn outside corpses");
        ctx.Assert(monster1!.Submarine == null && monster2!.Submarine == null && friendlyCorpse!.Submarine == null,
            $"All corpses must spawn outside sub (m1={monster1!.Submarine}, m2={monster2!.Submarine}, f={friendlyCorpse!.Submarine}).");

        LootCorpsesCoordinator.StartOrToggle(bot, issuer: null);
        ctx.Assert(LootCorpsesCoordinator.IsBotLooting(bot), "Bot should begin looting.");

        yield return WaitForLootCompletion(ctx, bot, 140f, "bot finishes looting and returns");

        ctx.Info($"After loot: botHull={bot.CurrentHull?.RoomName}, loot1Parent={loot1.Value!.ParentInventory?.Owner}, loot1Sub={loot1.Value.Submarine?.Info?.Name}, loot2Parent={loot2.Value!.ParentInventory?.Owner}, loot2Sub={loot2.Value.Submarine?.Info?.Name}");
        ctx.Assert(bot.CurrentHull != null && bot.Submarine == sub, "Bot should be back inside the submarine.");
        ctx.Assert(loot1.Value!.ParentInventory == null && loot1.Value.Submarine == sub, "Loot 1 should be dropped on the sub floor.");
        ctx.Assert(loot2.Value!.ParentInventory == null && loot2.Value.Submarine == sub, "Loot 2 should be dropped on the sub floor.");
        ctx.Assert(friendlyItem.Value!.ParentInventory == friendlyCorpse!.Inventory, "Friendly corpse item must not be looted.");
        ctx.Assert(bot.Inventory.FindEquippedItemByTag(Tags.HeavyDivingGear) == null, "Diving suit should be stowed/removed on return.");
    }

    private static IEnumerable<GameTestWait?> StackingAndBackpack(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        var sub = Submarine.MainSub!;
        var spawnHull = FindDryInteriorHull(sub);
        ctx.Assert(spawnHull != null, "No dry interior hull found.");

        var getBot = ctx.SpawnCrewBot("LootTesterBag", spawnHull!.WorldPosition);
        yield return GameTestWait.Until(() => getBot() != null, 10f, "spawn crew bot");
        var bot = getBot()!;

        var backpack = ctx.SpawnItem("backpack", bot.Inventory);
        var existingSteel = ctx.SpawnItem("steel", bot.Inventory);
        yield return GameTestWait.Until(() => backpack.IsSpawned && existingSteel.IsSpawned, 10f, "spawn backpack and partial steel");

        int bagSlot = bot.Inventory.FindLimbSlot(InvSlotType.Bag);
        bot.Inventory.TryPutItem(backpack.Value!, bagSlot, allowSwapping: true, allowCombine: false, user: bot);

        Vector2 outsidePos = GetOutsideAirlockPosition(sub);
        Character? corpse = null;
        var corpseSteel = new SpawnHandle<Item>();
        SpawnDeadHuman(ctx, "PirateStack", CharacterTeamType.Team2, outsidePos + new Vector2(60f, 0f), c =>
        {
            corpse = c;
            corpseSteel = ctx.SpawnItem("steel", c.Inventory);
        });
        yield return GameTestWait.Until(() => corpse != null && corpseSteel.IsSpawned, 10f, "spawn corpse with steel");
        ctx.Assert(corpse!.Submarine == null && corpse.CurrentHull == null, "Stacking corpse must spawn outside sub.");

        LootCorpsesCoordinator.StartOrToggle(bot, issuer: null);
        yield return WaitForLootCompletion(ctx, bot, 140f, "bot completes stack loot");

        ctx.Info($"Stacking result: corpseSteelParent={corpseSteel.Value!.ParentInventory?.Owner}, corpseSteelSub={corpseSteel.Value.Submarine?.Info?.Name}");
        ctx.Assert(bot.HasEquippedItem(backpack.Value!), "Bot must keep its backpack after dropping loot.");
        ctx.Assert(existingSteel.Value!.ParentInventory == bot.Inventory, "Pre-existing steel must remain in bot inventory.");
        ctx.Assert(corpseSteel.Value!.ParentInventory == null && corpseSteel.Value.Submarine == sub, "Newly looted steel should be dropped on sub floor.");
        ctx.Assert(bot.Inventory.FindEquippedItemByTag(Tags.HeavyDivingGear) == null, "Diving suit should be stowed/removed on return.");
    }

    private static IEnumerable<GameTestWait?> StandingOrderOverrideAndCancel(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        var sub = Submarine.MainSub!;
        var spawnHull = FindDryInteriorHull(sub);
        ctx.Assert(spawnHull != null, "No dry interior hull found.");

        var getBot = ctx.SpawnCrewBot("LootTesterOrders", spawnHull!.WorldPosition);
        yield return GameTestWait.Until(() => getBot() != null, 10f, "spawn crew bot");
        var bot = getBot()!;
        var hai = (HumanAIController)bot.AIController;

        Vector2 outsidePos = GetOutsideAirlockPosition(sub);
        Character? corpse = null;
        var loot = new SpawnHandle<Item>();
        SpawnDeadHuman(ctx, "PirateOrderTest", CharacterTeamType.Team2, outsidePos + new Vector2(120f, 0f), c =>
        {
            corpse = c;
            loot = ctx.SpawnItem("steel", c.Inventory);
        });
        yield return GameTestWait.Until(() => corpse != null && loot.IsSpawned, 10f, "spawn corpse");
        ctx.Assert(corpse!.Submarine == null && corpse.CurrentHull == null, "Order-test corpse must spawn outside sub.");

        // Give standing order first.
        var cleanupPrefab = OrderPrefab.Prefabs["cleanupitems".ToIdentifier()];
        hai.ObjectiveManager.SetOrder(new Order(cleanupPrefab, Identifier.Empty, target: null, orderGiver: null), speak: false);
        yield return GameTestWait.Frames(2);

        LootCorpsesCoordinator.StartOrToggle(bot, issuer: null);
        ctx.Assert(LootCorpsesCoordinator.IsBotLooting(bot), "Loot corpses should override standing order.");
        yield return GameTestWait.Until(() => hai.ObjectiveManager.CurrentObjective is LootCorpsesObjective, 5f, "LootCorpsesObjective becomes CurrentObjective");

        // Issue new vanilla wait order -> should cancel Loot corpses immediately.
        var waitPrefab = OrderPrefab.Prefabs["wait".ToIdentifier()];
        hai.ObjectiveManager.SetOrder(new Order(waitPrefab, Identifier.Empty, target: null, orderGiver: null), speak: false);
        yield return GameTestWait.Frames(2);

        ctx.Assert(!LootCorpsesCoordinator.IsBotLooting(bot), "Issuing a new vanilla order should cancel Loot corpses.");
    }

    private static IEnumerable<GameTestWait?> DeadHumanFilters(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        var sub = Submarine.MainSub!;
        var spawnHull = FindDryInteriorHull(sub);
        ctx.Assert(spawnHull != null, "No dry interior hull found.");

        var getBot = ctx.SpawnCrewBot("LootTesterHuman", spawnHull!.WorldPosition);
        yield return GameTestWait.Until(() => getBot() != null, 10f, "spawn crew bot");
        var bot = getBot()!;

        var bounds = BotLootAndReturnHelpers.GetSubWorldBounds(sub);
        var corpsePos = new Vector2((bounds.MinX + bounds.MaxX) * 0.5f, bounds.MaxY + 120f);
        for (int i = 0; i < 10 && Hull.FindHull(corpsePos) != null; i++)
        {
            corpsePos.Y += 100f;
        }
        Character? deadHuman = null;
        var idCard = new SpawnHandle<Item>();
        var emptyTank = new SpawnHandle<Item>();
        var divingSuit = new SpawnHandle<Item>();
        var suitFullTank = new SpawnHandle<Item>();
        var bandage = new SpawnHandle<Item>();

        SpawnDeadHuman(ctx, "DeadPirate", CharacterTeamType.Team2, corpsePos, c =>
        {
            deadHuman = c;
            idCard = ctx.SpawnItem("idcard", c.Inventory);
            emptyTank = ctx.SpawnItem("oxygentank", c.Inventory, condition: 0f);
            divingSuit = ctx.SpawnItem("divingsuit", c.Inventory);
            bandage = ctx.SpawnItem("antibleeding1", c.Inventory);
        });

        yield return GameTestWait.Until(
            () => deadHuman != null && idCard.IsSpawned && emptyTank.IsSpawned && divingSuit.IsSpawned && bandage.IsSpawned,
            10f,
            "spawn dead human gear");

        int outerSlot = deadHuman!.Inventory.FindLimbSlot(InvSlotType.OuterClothes);
        deadHuman.Inventory.TryPutItem(divingSuit.Value!, outerSlot, allowSwapping: true, allowCombine: false, user: deadHuman);
        suitFullTank = ctx.SpawnItem("oxygentank", divingSuit.Value!.OwnInventory!);
        yield return GameTestWait.Until(() => suitFullTank.IsSpawned, 10f, "spawn O2 tank inside corpse suit");
        ctx.Assert(deadHuman.Submarine == null && deadHuman.CurrentHull == null, "Dead human must spawn outside sub.");

        LootCorpsesCoordinator.StartOrToggle(bot, issuer: null);
        yield return WaitForLootCompletion(ctx, bot, 140f, "bot finishes looting dead human");

        ctx.Info($"DeadHuman result: bandageParent={bandage.Value!.ParentInventory?.Owner}, bandageSub={bandage.Value.Submarine?.Info?.Name}, tankParent={suitFullTank.Value!.ParentInventory?.Owner}, tankSub={suitFullTank.Value.Submarine?.Info?.Name}");
        ctx.Assert(bandage.Value!.ParentInventory == null && bandage.Value.Submarine == sub, "Bandage should be looted and dropped on sub floor.");
        ctx.Assert(suitFullTank.Value!.ParentInventory == null && suitFullTank.Value.Submarine == sub, "Full O2 tank inside worn suit should be extracted and dropped.");
        ctx.Assert(idCard.Value!.ParentInventory == deadHuman.Inventory, "ID card must be skipped.");
        ctx.Assert(emptyTank.Value!.ParentInventory == deadHuman.Inventory, "0% empty O2 tank must be skipped.");
        ctx.Assert(divingSuit.Value!.ParentInventory == deadHuman.Inventory, "Un-storable diving suit must be skipped.");
    }

    private static GameTestWait WaitForLootCompletion(GameTestContext ctx, Character bot, float timeoutSeconds, string description)
    {
        LootCorpsesPhase? lastPhase = null;
        double nextHeartbeat = Timing.TotalTimeUnpaused + 15.0;
        return GameTestWait.Until(() =>
        {
            var obj = LootCorpsesCoordinator.GetActiveObjective(bot);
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
            return !LootCorpsesCoordinator.IsBotLooting(bot);
        }, timeoutSeconds, description);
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

    private static void SpawnDeadHuman(
        GameTestContext ctx,
        string name,
        CharacterTeamType team,
        Vector2 worldPos,
        Action<Character> onReady)
    {
        var info = new CharacterInfo("human".ToIdentifier(), name);
        Character? spawned = null;

        Entity.Spawner.AddCharacterToSpawnQueue("human".ToIdentifier(), worldPos, info, c =>
        {
            if (c != null && !c.Removed)
            {
                c.TeamID = team;
                c.Kill(CauseOfDeathType.Unknown, causeOfDeathAffliction: null, log: false);
                spawned = c;
                ctx.Info($"Spawned '{name}' at {c.WorldPosition} (sub={c.Submarine?.Info?.Name ?? "null"}, hull={c.CurrentHull?.RoomName ?? "null"}).");
                onReady(c);
            }
        });

        ctx.OnCleanup(() =>
    {
        if (spawned != null && !spawned.Removed)
        {
            Entity.Spawner?.AddEntityToRemoveQueue(spawned);
        }
    });
    }

    private static IEnumerable<GameTestWait?> ScooterBorrowAndReturn(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        var sub = Submarine.MainSub!;
        var spawnHull = FindDryInteriorHull(sub);
        ctx.Assert(spawnHull != null, "No dry interior hull found.");

        var getBot = ctx.SpawnCrewBot("LootTesterScooter", spawnHull!.WorldPosition);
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

        Vector2 outsidePos = GetOutsideAirlockPosition(sub);
        Character? corpse = null;
        var loot = new SpawnHandle<Item>();
        SpawnDeadHuman(ctx, "PirateScooter", CharacterTeamType.Team2, outsidePos + new Vector2(80f, 0f), c =>
        {
            corpse = c;
            loot = ctx.SpawnItem("steel", c.Inventory);
        });
        yield return GameTestWait.Until(() => corpse != null && loot.IsSpawned, 10f, "spawn outside corpse");

        // Verify disabled setting skips borrowing scooter.
        LootCorpsesSettings.SetUseScooterForTesting(enabled: false);
        ctx.OnCleanup(() => LootCorpsesSettings.SetUseScooterForTesting(enabled: null));

        LootCorpsesCoordinator.StartOrToggle(bot, issuer: null);
        yield return GameTestWait.Frames(5);
        ctx.Assert(!DivingScooter.BotHasAny(bot), "Bot must not grab scooter when setting is disabled.");
        LootCorpsesCoordinator.StartOrToggle(bot, issuer: null, forceCancel: true);
        yield return GameTestWait.Frames(2);

        // Verify enabled setting borrows scooter, completes loot, and returns scooter to same cabinet.
        LootCorpsesSettings.SetUseScooterForTesting(enabled: true);
        LootCorpsesCoordinator.StartOrToggle(bot, issuer: null);
        ctx.Assert(LootCorpsesCoordinator.IsBotLooting(bot), "Bot should begin looting with scooter enabled.");

        yield return WaitForLootCompletion(ctx, bot, 140f, "bot finishes looting and returns scooter");

        ctx.Assert(bot.CurrentHull != null && bot.Submarine == sub, "Bot should be back inside the submarine.");
        ctx.Assert(loot.Value!.ParentInventory == null && loot.Value.Submarine == sub, "Loot should be dropped on the sub floor.");
        ctx.Assert(!DivingScooter.BotHasAny(bot), "Bot should no longer carry the borrowed scooter.");
        ctx.Assert(scooter.Value!.ParentInventory == cabinetInv, "Borrowed scooter should be returned to its original cabinet.");
    }

    private static IEnumerable<GameTestWait?> LargeCorpseOnSub(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        var sub = Submarine.MainSub!;
        var spawnHull = FindDryInteriorHull(sub);
        ctx.Assert(spawnHull != null, "No dry interior hull found.");

        var getBot = ctx.SpawnCrewBot("LootTesterLarge", spawnHull!.WorldPosition);
        yield return GameTestWait.Until(() => getBot() != null, 10f, "spawn crew bot");
        var bot = getBot()!;

        var bounds = BotLootAndReturnHelpers.GetSubWorldBounds(sub);
        Vector2 outsidePos = GetOutsideAirlockPosition(sub);
        var roofPos = new Vector2(outsidePos.X, bounds.MaxY + 40f);

        Character? hammerhead = null;
        var loot = new SpawnHandle<Item>();
        Entity.Spawner!.AddCharacterToSpawnQueue("hammerhead".ToIdentifier(), roofPos, c =>
        {
            if (c != null && !c.Removed)
            {
                c.Kill(CauseOfDeathType.Unknown, causeOfDeathAffliction: null, log: false);
                hammerhead = c;
                loot = ctx.SpawnItem("titanium", c.Inventory);
            }
        });
        ctx.OnCleanup(() =>
        {
            if (hammerhead != null && !hammerhead.Removed)
            {
                Entity.Spawner?.AddEntityToRemoveQueue(hammerhead);
            }
        });

        yield return GameTestWait.Until(() => hammerhead != null && loot.IsSpawned, 10f, "spawn large hammerhead corpse on sub");

        LootCorpsesCoordinator.StartOrToggle(bot, issuer: null);
        ctx.Assert(LootCorpsesCoordinator.IsBotLooting(bot), "Bot should begin looting large corpse on sub.");

        yield return WaitForLootCompletion(ctx, bot, 140f, "bot finishes looting large corpse on sub");

        ctx.Assert(bot.CurrentHull != null && bot.Submarine == sub, "Bot should be back inside the submarine.");
        ctx.Assert(loot.Value!.ParentInventory == null && loot.Value.Submarine == sub, "Loot from large corpse should be dropped on the sub floor.");
    }

    private static IEnumerable<GameTestWait?> TwoHandedSkipsCargoScooterWhenBagOccupied(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        var sub = Submarine.MainSub!;
        var spawnHull = FindDryInteriorHull(sub);
        ctx.Assert(spawnHull != null, "No dry interior hull found.");

        var getBot = ctx.SpawnCrewBot("TwoHandScooterBot", spawnHull!.WorldPosition);
        yield return GameTestWait.Until(() => getBot() != null, 10f, "spawn temp crew bot");
        var tempBot = getBot()!;
        yield return GameTestWait.Frames(2);

        if (tempBot.Inventory.GetItemInLimbSlot(InvSlotType.Bag) is { } existingBag)
        {
            existingBag.Drop(tempBot);
        }

        var toolbelt = ctx.SpawnItem("toolbelt", tempBot.WorldPosition);
        var rifle = ctx.SpawnItem("assaultrifle", tempBot.WorldPosition);
        var cargoScooter = ctx.SpawnItem("cargoscooter", tempBot.WorldPosition);
        yield return GameTestWait.Until(() => toolbelt.IsSpawned && rifle.IsSpawned && cargoScooter.IsSpawned, 10f, "spawn toolbelt, rifle, and cargoscooter");

        var battery = ctx.SpawnItem("batterycell", cargoScooter.Value!.OwnInventory!);
        yield return GameTestWait.Until(() => battery.IsSpawned, 10f, "spawn battery in cargoscooter");

        bool equippedBelt = tempBot.Inventory.TryPutItem(toolbelt.Value!, tempBot, [InvSlotType.Bag], createNetworkEvent: true);
        ctx.Assert(equippedBelt, "Failed to equip toolbelt in Bag slot.");
        bool equippedRifle = tempBot.Inventory.TryPutItem(rifle.Value!, tempBot, [InvSlotType.LeftHand, InvSlotType.RightHand], createNetworkEvent: true);
        ctx.Assert(equippedRifle, "Failed to equip assaultrifle in both hands.");

        // Fill Any pockets so ScooterSelector strongly prefers the cargoscooter with cargo slots.
        var fillers = new List<SpawnHandle<Item>>();
        for (int i = 0; i < 16; i++)
        {
            fillers.Add(ctx.SpawnItem("wrench", tempBot.Inventory));
        }
        yield return GameTestWait.Until(() => fillers.TrueForAll(f => f.IsSpawned), 10f, "fill pockets with wrenches");

        // Ensure cargoscooter is indexed and discoverable.
        ItemIndex.Rebuild();
        var allowedSubs = new HashSet<Submarine>();
        SubmarineHelpers.FillAllowedSubmarines(tempBot, allowedSubs);

        var chosen = ScooterSearchHelpers.FindBestAvailableScooter(tempBot, allowedSubs, Timing.TotalTimeUnpaused);
        ctx.Assert(
            chosen == null || chosen.AllowedSlots.Contains(InvSlotType.Any),
            $"LootCorpses must not pick a two-handed cargo scooter when bot holds an unstowable 2H weapon with an occupied Bag slot. Chose: {chosen?.Prefab?.Identifier.Value}");
    }
}
#endif