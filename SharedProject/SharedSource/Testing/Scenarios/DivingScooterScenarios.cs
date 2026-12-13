#if DEBUG
using System.Collections.Generic;
using System.Linq;
using ImprovedBots.DivingScooter;
using Barotrauma;
using Microsoft.Xna.Framework;

namespace ImprovedBots.Testing.Scenarios;

/// <summary>
/// Live in-game scenarios for the independent Underwater Scooter safety feature.
/// </summary>
internal static class DivingScooterScenarios
{
    private const string SandboxSub = "Dugong";

    public static void Register()
    {
        GameTestRegistry.Register(new GameTest
        {
            Name = "divingscooter.restrict_near_sub",
            Description = "When Restrict Bot Underwater Scooters Near Sub is enabled, a bot swimming outside within the configured distance does not equip its underwater scooter.",
            TimeoutSeconds = 30f,
            RequiredSub = SandboxSub,
            Run = RestrictNearSub
        });
    }

    private static IEnumerable<GameTestWait?> RestrictNearSub(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        var sub = Submarine.MainSub!;
        var spawnHull = Hull.HullList.FirstOrDefault(h => h.Submarine == sub && !h.IsWetRoom && !h.IsAirlock)
                        ?? Hull.HullList.FirstOrDefault(h => h.Submarine == sub);
        ctx.Assert(spawnHull != null, "No interior hull found on sub.");

        var getBot = ctx.SpawnCrewBot("ScooterRestrictBot", spawnHull!.WorldPosition);
        yield return GameTestWait.Until(() => getBot() != null, 10f, "spawn crew bot");
        var bot = getBot()!;

        var suit = ctx.SpawnItem("divingsuit", bot.Inventory);
        var tank = ctx.SpawnItem("oxygentank", bot.Inventory);
        var scooter = ctx.SpawnItem("underwaterscooter", bot.Inventory);
        yield return GameTestWait.Until(() => suit.IsSpawned && tank.IsSpawned && scooter.IsSpawned, 10f, "spawn gear and scooter");

        var battery = ctx.SpawnItem("batterycell", scooter.Value!.OwnInventory!);
        yield return GameTestWait.Until(() => battery.IsSpawned, 10f, "spawn scooter battery");

        bot.TryPutItemInAnySlot(suit.Value!);
        suit.Value!.OwnInventory!.TryPutItem(tank.Value!, bot);
        int outerSlot = bot.Inventory.FindLimbSlot(InvSlotType.OuterClothes);
        bot.Inventory.TryPutItem(suit.Value!, outerSlot, allowSwapping: true, allowCombine: false, user: bot);

        Rectangle borders = sub.GetDockedBorders(ignoreOutposts: true);
        float centerX = sub.WorldPosition.X + borders.X + borders.Width * 0.5f;
        float topY = sub.WorldPosition.Y + borders.Y;

        Vector2 startPos = new Vector2(centerX, topY + 250f);
        for (int i = 0; i < 10 && Hull.FindHull(startPos) != null; i++)
        {
            startPos.Y += 100f;
        }
        Vector2 destPos = startPos + new Vector2(1000f, 0f);

        DivingScooterSettings.SetRestrictNearSubForTesting(true);
        ctx.OnCleanup(() => DivingScooterSettings.SetRestrictNearSubForTesting(null));

        bot.TeleportTo(startPos);
        yield return GameTestWait.Frames(2);

        var hai = bot.AIController as HumanAIController;
        ctx.Assert(hai != null, "Bot must have HumanAIController.");

        var goTo = new AIObjectiveGoTo(
            new OrderTarget(destPos, hull: null),
            bot,
            hai!.ObjectiveManager,
            repeat: true,
            getDivingGearIfNeeded: false,
            minimumCloseEnoughDistance: 60f)
        {
            AllowGoingOutside = true,
            UsePathingOutside = false,
            SpeakIfFails = false
        };
        hai.ObjectiveManager.AddObjective(goTo);

        for (int i = 0; i < 6; i++)
        {
            yield return GameTestWait.Seconds(0.25f);
            ctx.Assert(!bot.HasEquippedItem(Tags.Scooter), "Bot must not equip underwater scooter while within configured sub clearance.");
        }
    }
}
#endif
