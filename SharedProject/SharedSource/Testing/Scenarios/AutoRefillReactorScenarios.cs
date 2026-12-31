#if DEBUG
using System.Collections.Generic;
using System.Linq;
using Barotrauma;
using Barotrauma.Items.Components;
using ImprovedBots.AutoRefillReactor;
using ImprovedBots.Loadout;
using ImprovedBots.Scheduling;

namespace ImprovedBots.Testing.Scenarios;

/// <summary>
/// Live in-game integration tests for the Auto-Refill Reactor feature.
/// </summary>
internal static class AutoRefillReactorScenarios
{
    private const string SandboxSub = "Dugong";

    public static void Register()
    {
        GameTestRegistry.Register(new GameTest
        {
            Name = "autorefillreactor.refills_empty_reactor",
            Description = "When enabled, an unassigned bot removes an empty fuel rod from a powered-on reactor, inserts a fresh rod, and releases all reservations.",
            RequiredSub = SandboxSub,
            TimeoutSeconds = 40f,
            Run = RefillsEmptyReactor
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "autorefillreactor.skips_shutdown_reactor",
            Description = "When a reactor is shut down (PowerOn = false), Auto-Refill Reactor does not assign a bot or insert fuel even when empty.",
            RequiredSub = SandboxSub,
            TimeoutSeconds = 12f,
            Run = SkipsShutdownReactor
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "autorefillreactor.single_bot_reservation",
            Description = "With two idle bots and one empty powered-on reactor, only one bot reserves and refills it, and reservations are clean afterward.",
            RequiredSub = SandboxSub,
            TimeoutSeconds = 40f,
            Run = SingleBotReservation
        });
    }

    private static IEnumerable<GameTestWait?> RefillsEmptyReactor(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        var sub = Submarine.MainSub!;
        var (reactor, inv) = FindReactor(ctx, sub);
        var hull = reactor.Item.CurrentHull ?? Hull.HullList.FirstOrDefault(h => h.Submarine == sub);
        ctx.Assert(hull != null, "No hull found near reactor.");

        var snapshot = SnapshotReactor(reactor, inv);
        ctx.OnCleanup(() =>
        {
            AutoRefillReactorSettings.SetEnabledForTesting(null);
            AutoRefillReactorCoordinator.ClearAll();
            RestoreReactor(reactor, inv, snapshot);
        });

        // Empty reactor and insert one spent (0 condition) fuel rod.
        ClearReactorInventory(inv);
        var emptyRodRef = ctx.SpawnItem("fuelrod", hull!.WorldPosition);
        var freshRodRef = ctx.SpawnItem("fuelrod", hull.WorldPosition);
        yield return GameTestWait.Until(() => emptyRodRef.IsSpawned && freshRodRef.IsSpawned, 10f, "spawn fuel rods");

        var emptyRod = emptyRodRef.Value!;
        var freshRod = freshRodRef.Value!;
        emptyRod.Condition = 0f;
        freshRod.Condition = freshRod.MaxCondition;
        inv.TryPutItem(emptyRod, user: null);
        reactor.PowerOn = true;

        var getBot = ctx.SpawnCrewBot("ReactorRefillBot", hull.WorldPosition);
        yield return GameTestWait.Until(() => getBot() != null, 10f, "spawn crew bot");

        AutoRefillReactorSettings.SetEnabledForTesting(true);
        ItemIndex.Rebuild();
        UpdateScheduler.Wake(AutoRefillReactorCoordinator.TickTaskId);

        yield return GameTestWait.Until(
            () => inv.AllItems.Any(i => i == freshRod || (i.HasTag(Tags.ReactorFuel) && i.ConditionPercentage > 50f)),
            30f,
            "fresh fuel rod inserted into reactor");

        ctx.Assert(!inv.AllItems.Contains(emptyRod), "Empty fuel rod should have been removed from the reactor.");

        yield return GameTestWait.Until(
            () => !AutoRefillReactorCoordinator.ReactorReservations.IsReserved(reactor.Item.ID, Timing.TotalTimeUnpaused) &&
                  !LoadoutCoordinator.Reservations.IsReservedByOther(freshRod.ID, ushort.MaxValue, Timing.TotalTimeUnpaused),
            5f,
            "reactor and fuel rod reservations released");
    }

    private static IEnumerable<GameTestWait?> SkipsShutdownReactor(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        var sub = Submarine.MainSub!;
        var (reactor, inv) = FindReactor(ctx, sub);
        var hull = reactor.Item.CurrentHull ?? Hull.HullList.FirstOrDefault(h => h.Submarine == sub);
        ctx.Assert(hull != null, "No hull found near reactor.");

        var snapshot = SnapshotReactor(reactor, inv);
        ctx.OnCleanup(() =>
        {
            AutoRefillReactorSettings.SetEnabledForTesting(null);
            AutoRefillReactorCoordinator.ClearAll();
            RestoreReactor(reactor, inv, snapshot);
        });

        ClearReactorInventory(inv);
        var freshRodRef = ctx.SpawnItem("fuelrod", hull!.WorldPosition);
        yield return GameTestWait.Until(() => freshRodRef.IsSpawned, 10f, "spawn fresh fuel rod");
        freshRodRef.Value!.Condition = freshRodRef.Value.MaxCondition;
        reactor.PowerOn = false;
        if (Character.Controlled != null)
        {
            SetReactorLastUser(reactor, Character.Controlled);
        }

        var getBot = ctx.SpawnCrewBot("ReactorSkipBot", hull.WorldPosition);
        yield return GameTestWait.Until(() => getBot() != null, 10f, "spawn crew bot");
        var bot = getBot()!;

        AutoRefillReactorSettings.SetEnabledForTesting(true);
        ItemIndex.Rebuild();
        UpdateScheduler.Wake(AutoRefillReactorCoordinator.TickTaskId);

        yield return GameTestWait.Seconds(4.5f);

        ctx.Assert(
            !AutoRefillReactorCoordinator.HasActiveObjective(bot.ID),
            "Auto-Refill Reactor must not assign an objective for a shut-down reactor.");
        ctx.Assert(
            !AutoRefillReactorCoordinator.ReactorReservations.IsReserved(reactor.Item.ID, Timing.TotalTimeUnpaused),
            "Shut-down reactor must not be reserved.");
        ctx.Assert(inv.IsEmpty(), $"Shut-down reactor must not be refilled (powerOn={reactor.PowerOn}, count={inv.AllItems.Count()}).");
    }

    private static IEnumerable<GameTestWait?> SingleBotReservation(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        var sub = Submarine.MainSub!;
        var (reactor, inv) = FindReactor(ctx, sub);
        var hull = reactor.Item.CurrentHull ?? Hull.HullList.FirstOrDefault(h => h.Submarine == sub);
        ctx.Assert(hull != null, "No hull found near reactor.");

        var snapshot = SnapshotReactor(reactor, inv);
        ctx.OnCleanup(() =>
        {
            AutoRefillReactorSettings.SetEnabledForTesting(null);
            AutoRefillReactorCoordinator.ClearAll();
            RestoreReactor(reactor, inv, snapshot);
        });

        ClearReactorInventory(inv);
        var freshRodRef = ctx.SpawnItem("fuelrod", hull!.WorldPosition);
        yield return GameTestWait.Until(() => freshRodRef.IsSpawned, 10f, "spawn fresh fuel rod");
        freshRodRef.Value!.Condition = freshRodRef.Value.MaxCondition;
        reactor.PowerOn = true;

        var getBot1 = ctx.SpawnCrewBot("ReactorBotA", hull.WorldPosition);
        var getBot2 = ctx.SpawnCrewBot("ReactorBotB", hull.WorldPosition);
        yield return GameTestWait.Until(() => getBot1() != null && getBot2() != null, 10f, "spawn two crew bots");

        var bot1 = getBot1()!;
        var bot2 = getBot2()!;

        AutoRefillReactorSettings.SetEnabledForTesting(true);
        ItemIndex.Rebuild();
        UpdateScheduler.Wake(AutoRefillReactorCoordinator.TickTaskId);

        yield return GameTestWait.Until(
            () => AutoRefillReactorCoordinator.HasActiveObjective(bot1.ID) ||
                  AutoRefillReactorCoordinator.HasActiveObjective(bot2.ID) ||
                  inv.AllItems.Any(i => i.HasTag(Tags.ReactorFuel) && i.ConditionPercentage > 50f),
            10f,
            "at least one bot reacts to empty reactor");

        bool bothActive = AutoRefillReactorCoordinator.HasActiveObjective(bot1.ID) &&
                          AutoRefillReactorCoordinator.HasActiveObjective(bot2.ID);
        ctx.Assert(!bothActive, "Only one bot should be assigned to refill the same reactor.");

        yield return GameTestWait.Until(
            () => inv.AllItems.Any(i => i.HasTag(Tags.ReactorFuel) && i.ConditionPercentage > 50f),
            30f,
            "reactor refilled by single assigned bot");

        yield return GameTestWait.Until(
            () => !AutoRefillReactorCoordinator.ReactorReservations.IsReserved(reactor.Item.ID, Timing.TotalTimeUnpaused) &&
                  !LoadoutCoordinator.Reservations.IsReservedByOther(freshRodRef.Value.ID, ushort.MaxValue, Timing.TotalTimeUnpaused),
            5f,
            "reservations released after refill");
    }

    private static (ReactorBase Reactor, ItemInventory Inventory) FindReactor(GameTestContext ctx, Submarine sub)
    {
        ItemIndex.Rebuild();
        foreach (var item in ItemIndex.FindReactors())
        {
            if (item == null || item.Removed || item.Submarine != sub) { continue; }
            var reactor = item.GetComponent<ReactorBase>();
            var inv = item.GetComponent<ItemContainer>()?.Inventory;
            if (reactor != null && inv != null)
            {
                return (reactor, inv);
            }
        }
        ctx.Assert(false, "No reactor with inventory found on main submarine.");
        throw new System.InvalidOperationException("Unreachable");
    }

    private static void ClearReactorInventory(ItemInventory inv)
    {
        foreach (var item in inv.AllItemsMod.ToList())
        {
            inv.RemoveItem(item);
        }
    }

    private readonly record struct ReactorSnapshot(bool PowerOn, Character? LastUser, List<(Item Item, float Condition)> Items);

    private static ReactorSnapshot SnapshotReactor(ReactorBase reactor, ItemInventory inv)
    {
        var items = new List<(Item, float)>();
        foreach (var item in inv.AllItems)
        {
            if (item != null && !item.Removed)
            {
                items.Add((item, item.Condition));
            }
        }
        return new ReactorSnapshot(reactor.PowerOn, reactor.LastUser, items);
    }

    private static void RestoreReactor(ReactorBase reactor, ItemInventory inv, ReactorSnapshot snapshot)
    {
        ClearReactorInventory(inv);
        foreach (var (item, condition) in snapshot.Items)
        {
            if (item == null || item.Removed) { continue; }
            item.Condition = condition;
            inv.TryPutItem(item, user: null);
        }
        reactor.PowerOn = snapshot.PowerOn;
        SetReactorLastUser(reactor, snapshot.LastUser);
    }

    private static void SetReactorLastUser(ReactorBase reactor, Character? user)
    {
        HarmonyLib.AccessTools.Property(typeof(ReactorBase), nameof(ReactorBase.LastUser))?.SetValue(reactor, user);
    }
}
#endif
