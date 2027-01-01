#if DEBUG
using System.Diagnostics;
using System.Globalization;
using Barotrauma;
#if CLIENT
using ImprovedBots.Client.UI;
#endif

namespace ImprovedBots.Testing.Scenarios;

/// <summary>Scenarios that verify the in-game test harness itself.</summary>
internal static class SmokeScenarios
{
    private const string SandboxSub = "Dugong";

    public static void Register()
    {
        GameTestRegistry.Register(new GameTest
        {
            Name = "smoke.runner.waits",
            Description = "Runner waits (seconds, frames, until) work. Needs no round.",
            TimeoutSeconds = 10f,
            Run = RunnerWaits
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "smoke.round.bot",
            Description = "A round is running and has at least one alive crew bot.",
            TimeoutSeconds = 5f,
            RequiredSub = SandboxSub,
            Run = RoundHasBot
        });

        GameTestRegistry.Register(new GameTest
        {
            Name = "smoke.spawn.inventory",
            Description = "Spawn a wrench into a bot's inventory, confirm it arrives, and remove it on cleanup.",
            TimeoutSeconds = 15f,
            RequiredSub = SandboxSub,
            Run = SpawnIntoInventory
        });

#if CLIENT
        GameTestRegistry.Register(new GameTest
        {
            Name = "smoke.hud_editor_buttons_left_aligned",
            Description = "Bot Loadouts and Auto-Build HUD icons sit next to the vanilla top-left toggle buttons.",
            TimeoutSeconds = 10f,
            RequiredSub = SandboxSub,
            Run = HudEditorButtonsLeftAligned
        });
#endif
    }

    private static IEnumerable<GameTestWait?> RunnerWaits(GameTestContext ctx)
    {
        var sw = Stopwatch.StartNew();
        yield return GameTestWait.Seconds(0.5f);
        ctx.Assert(sw.Elapsed.TotalSeconds >= 0.5, string.Create(CultureInfo.InvariantCulture, $"Seconds wait returned early ({sw.Elapsed.TotalSeconds:0.###}s)."));

        yield return GameTestWait.Frames(3);
        yield return null;

        bool flag = false;
        ctx.OnCleanup(() => ctx.Info("Cleanup ran."));
        yield return GameTestWait.Until(() => flag = true, 1f, "flag set");
        ctx.Assert(flag, "Until wait did not evaluate its condition.");
    }

    private static IEnumerable<GameTestWait?> RoundHasBot(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        ctx.Assert(GameMain.GameSession?.SubmarineInfo?.Name == SandboxSub,
            $"Expected sub '{SandboxSub}' but found '{GameMain.GameSession?.SubmarineInfo?.Name}'.");
        ctx.Assert(Submarine.MainSub?.GodMode == true, "Sandbox was not stabilized (main sub godmode off).");
        var bot = ctx.RequireBot();
        ctx.Info($"Found bot {bot.Name} (#{bot.ID}).");
        yield break;
    }

    private static IEnumerable<GameTestWait?> SpawnIntoInventory(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        var bot = ctx.RequireBot();

        var wrench = ctx.SpawnItem("wrench", bot.Inventory);
        yield return GameTestWait.Until(() => wrench.IsSpawned, 5f, "wrench spawned");
        yield return GameTestWait.Until(() => bot.Inventory.Contains(wrench.Value!), 5f, "wrench in bot inventory");
        ctx.Info($"Wrench #{wrench.Value!.ID} is in {bot.Name}'s inventory.");
    }

#if CLIENT
    private static IEnumerable<GameTestWait?> HudEditorButtonsLeftAligned(GameTestContext ctx)
    {
        ctx.RequireRunningRound();
        yield return GameTestWait.Until(
            () => HudEditorButtons.TryGetVisibleButtonRects(out _, out _),
            5f,
            "HUD editor buttons visible");
        ScenarioHelpers.AssertHudEditorButtonsLeftAligned(ctx);
    }
#endif
}
#endif