using System.Linq;
using ImprovedBots.Common;
using ImprovedBots.Core.DivingScooter;
using Barotrauma;
using HarmonyLib;
using Microsoft.Xna.Framework;

namespace ImprovedBots.DivingScooter;

/// <summary>
/// Prevents bots from equipping or running underwater scooters while within the configured clearance of the submarine
/// so vanilla AIObjectiveGoTo obstacle-free scooter steering does not drive them into the hull.
/// </summary>
internal static class DivingScooterVanillaPatches
{
    private static readonly AccessTools.FieldRef<AIObjectiveGoTo, bool>? UseScooterRef =
        AccessTools.FieldRefAccess<AIObjectiveGoTo, bool>("useScooter");

    private static readonly AccessTools.FieldRef<AIObjectiveGoTo, float>? CheckScooterTimerRef =
        AccessTools.FieldRefAccess<AIObjectiveGoTo, float>("checkScooterTimer");

    private static Harmony? _harmony;

    public static void Apply()
    {
        if (_harmony != null) { return; }

        _harmony = new Harmony("ImprovedBots.DivingScooter.VanillaPatches");

        var actMethod = AccessTools.Method(typeof(AIObjectiveGoTo), "Act", new[] { typeof(float) });
        if (actMethod != null)
        {
            _harmony.Patch(actMethod, prefix: new HarmonyMethod(typeof(DivingScooterVanillaPatches), nameof(GoToActPrefix)));
        }
    }

    public static void Remove()
    {
        _harmony?.UnpatchSelf();
        _harmony = null;
    }

    private static void GoToActPrefix(AIObjectiveGoTo __instance)
    {
        if (!DivingScooterSettings.RestrictNearSub || UseScooterRef == null || CheckScooterTimerRef == null)
        {
            return;
        }

        if (__instance?.character is not { IsBot: true, Removed: false } bot)
        {
            return;
        }

        if (!IsWithinSubRestriction(bot))
        {
            return;
        }

        UseScooterRef(__instance) = false;
        CheckScooterTimerRef(__instance) = 0.25f;
        StowEquippedPocketScooter(bot);
    }

    private static bool IsWithinSubRestriction(Character bot)
    {
        if (bot.CurrentHull != null) { return true; }

        var sub = Submarine.MainSub;
        if (sub == null) { return false; }

        Rectangle borders = BotLootAndReturnHelpers.GetDockedBordersIgnoreOutposts(sub);
        float minX = sub.WorldPosition.X + borders.X;
        float maxX = minX + borders.Width;
        float minY = sub.WorldPosition.Y + borders.Y - borders.Height;
        float maxY = minY + borders.Height;

        return DivingScooterConfig.IsWithinSubClearance(
            bot.WorldPosition.X,
            bot.WorldPosition.Y,
            minX,
            minY,
            maxX,
            maxY,
            DivingScooterSettings.MinClearanceDisplayUnits);
    }

    private static void StowEquippedPocketScooter(Character bot)
    {
        var inv = bot.Inventory;
        if (inv == null) { return; }

        StowSlotIfScooter(bot, inv, InvSlotType.LeftHand);
        StowSlotIfScooter(bot, inv, InvSlotType.RightHand);
    }

    private static void StowSlotIfScooter(Character bot, CharacterInventory inv, InvSlotType slotType)
    {
        int slot = inv.FindLimbSlot(slotType);
        if (slot < 0) { return; }

        Item? item = inv.GetItemAt(slot);
        if (item == null || item.Removed || !item.HasTag(Tags.Scooter)) { return; }
        if (!item.AllowedSlots.Contains(InvSlotType.Any)) { return; }

        bot.TryPutItemInAnySlot(item);
    }
}
