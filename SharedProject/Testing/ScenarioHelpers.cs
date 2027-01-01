#if DEBUG
using ImprovedBots.Common;
using ImprovedBots.Common.Items;
using ImprovedBots.Loadout;
using ImprovedBots.MineResources;
#if CLIENT
using ImprovedBots.Client.UI;
#endif
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
#if CLIENT
using System.Globalization;
#endif

namespace ImprovedBots.Testing;

/// <summary>
/// Shared in-game scenario helpers for dry-hull spawn points, outside airlock positions,
/// and mining cleanup.
/// </summary>
internal static class ScenarioHelpers
{
    public static readonly Identifier DivingLockerTag = ItemTags.DivingLocker;

    public static Hull? FindDryInteriorHull(Submarine sub)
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
                it.HasTag(DivingLockerTag) &&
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

    public static Hull? FindAnyDryInteriorHull(Submarine sub) =>
        Hull.HullList.Find(h =>
            h != null &&
            !h.Removed &&
            h.Submarine == sub &&
            !h.IsWetRoom &&
            h.CeilingHeight > 100f);

    public static Vector2 GetOutsideAirlockPosition(Submarine sub, float yOffset = 180f)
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

        var pos = new Vector2(x, bounds.MaxY + yOffset);
        for (int i = 0; i < 10 && Hull.FindHull(pos) != null; i++)
        {
            pos.Y += 100f;
        }
        return pos;
    }

    public static void DisableMiningScooter(GameTestContext ctx)
    {
        MineResourcesSettings.SetUseScooterForTesting(enabled: false);
        ctx.OnCleanup(() => MineResourcesSettings.SetUseScooterForTesting(enabled: null));
    }

    public static void DisableMiningPlants(GameTestContext ctx)
    {
        MineResourcesSettings.SetIncludePlantsForTesting(enabled: false);
        ctx.OnCleanup(() => MineResourcesSettings.SetIncludePlantsForTesting(enabled: null));
    }

    public static void RemoveCompetingOutsideResources(GameTestContext ctx, Character bot, Item? keep)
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
        ctx.Info(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Removed {removed} competing outside resource(s)."));
    }

    public static void ReserveExistingCutters(GameTestContext ctx, Character bot)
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

        ctx.OnCleanup(() =>
        {
            foreach (ushort id in reservedIds)
            {
                LoadoutCoordinator.Reservations.Release(id, fakeOwnerId);
            }
        });
        ctx.Info($"Reserved {reservedIds.Count} existing plasma cutter(s) away from the mining bot.");
    }

#if CLIENT
    /// <summary>
    /// Asserts Bot Loadouts / Auto-Build HUD icons sit immediately after the vanilla top-left
    /// toggle buttons rather than drifting toward the center of the screen.
    /// </summary>
    public static void AssertHudEditorButtonsLeftAligned(GameTestContext ctx)
    {
        ctx.Assert(
            HudEditorButtons.TryGetVisibleButtonRects(out Rectangle? loadoutsRect, out Rectangle? autoBuildRect),
            "Bot Loadouts / Auto-Build HUD buttons were not visible.");

        var topLeftGroup = GameMain.GameSession?.TopLeftButtonGroup;
        ctx.Assert(topLeftGroup != null, "Vanilla top-left HUD buttons are missing.");

        int lastToggleRight = HUDLayoutSettings.ButtonAreaTop.X;
        var rt = topLeftGroup!.RectTransform;
        for (int i = 0; i < rt.CountChildren; i++)
        {
            if (rt.GetChild(i).GUIComponent is not GUIButton toggle ||
                !toggle.Visible ||
                toggle.IgnoreLayoutGroups ||
                toggle.Rect.Width <= 0)
            {
                continue;
            }

            if (toggle.Rect.Right > lastToggleRight)
            {
                lastToggleRight = toggle.Rect.Right;
            }
        }

        Rectangle first = loadoutsRect ?? autoBuildRect!.Value;
        int expectedX = lastToggleRight + HUDLayoutSettings.Padding;
        ctx.Assert(
            Math.Abs(first.X - expectedX) <= 2,
            string.Create(CultureInfo.InvariantCulture, $"HUD editor buttons start at X={first.X}, expected about {expectedX} next to the vanilla top-left buttons."));
        ctx.Assert(
            first.Right < GameMain.GraphicsWidth / 2,
            string.Create(CultureInfo.InvariantCulture, $"HUD editor buttons extend to X={first.Right}, which is not left-justified on a {GameMain.GraphicsWidth}px screen."));

        if (loadoutsRect is { } loadouts && autoBuildRect is { } autoBuild)
        {
            ctx.Assert(autoBuild.X >= loadouts.Right, "Auto-Build HUD button should sit to the right of the Bot Loadouts button.");
        }
    }
#endif
}
#endif