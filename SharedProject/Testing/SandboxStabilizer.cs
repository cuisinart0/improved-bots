#if DEBUG
using System.Globalization;
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;

namespace ImprovedBots.Testing;

/// <summary>
/// Idempotent "make the main sub safe for AI scenarios" step.
/// </summary>
internal static class SandboxStabilizer
{
    /// <summary>
    /// Multiplier applied to onboard fabricators/deconstructors so Auto-Build scenarios finish crafts
    /// in under a second instead of waiting on vanilla recipe times. Kept well below the editable max
    /// (1000) so mid-craft assertions (e.g. death while fabricating) still observe an active machine.
    /// </summary>
    private const float TestMachineSpeed = 50f;

    /// <summary>Main thread only. Returns a short description of what was changed.</summary>
    public static string Stabilize()
    {
        var sub = Submarine.MainSub;
        if (sub == null) { return "no main sub"; }

        DebugBridge.TryExecuteConsoleCommand("enablecheats");
        sub.GodMode = true;
        Submarine.LockX = true;
        Submarine.LockY = true;
        sub.Velocity = Vector2.Zero;
        sub.EnableMaintainPosition();

        foreach (var wall in Structure.WallList.ToList())
        {
            if (wall.Submarine != sub) { continue; }
            for (int i = 0; i < wall.SectionCount; i++)
            {
                wall.AddDamage(i, -100000.0f);
            }
        }

        foreach (var hull in Hull.HullList)
        {
            if (hull.Submarine == sub) { hull.WaterVolume = 0.0f; }
        }

        int fabCount = 0;
        int deconCount = 0;
        foreach (var item in Item.ItemList)
        {
            if (item.Removed || item.Submarine != sub) { continue; }

            if (item.GetComponent<Fabricator>() is { } fabricator)
            {
                fabricator.FabricationSpeed = TestMachineSpeed;
                fabCount++;
            }

            if (item.GetComponent<Deconstructor>() is { } deconstructor)
            {
                deconstructor.DeconstructionSpeed = TestMachineSpeed;
                deconCount++;
            }

            if (item.GetComponent<Reactor>() is not { } reactor) { continue; }

            item.Condition = item.MaxCondition;
            if (item.OwnInventory != null)
            {
                foreach (var fuel in item.OwnInventory.AllItems)
                {
                    if (fuel != null && !fuel.Removed)
                    {
                        fuel.Condition = fuel.MaxCondition;
                    }
                }
            }

            reactor.PowerOn = true;
            reactor.AutoTemp = true;
        }

        return string.Create(CultureInfo.InvariantCulture, $"stabilized '{sub.Info?.Name}' (godmode, position locked, walls repaired, hulls drained, reactor on auto, {fabCount} fabricator(s)/{deconCount} deconstructor(s) @ {TestMachineSpeed:0}x)");
    }
}
#endif