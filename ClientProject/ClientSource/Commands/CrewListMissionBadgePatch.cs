using System;
using System.Reflection;
using ImprovedBots.Commands;
using ImprovedBots.Diagnostics;
using ImprovedBots.LootCorpses;
using ImprovedBots.MineResources;
using Barotrauma;
using HarmonyLib;
using Microsoft.Xna.Framework;

namespace ImprovedBots.Client.Commands;

/// <summary>
/// Displays a glowing circular mission badge (Mine resources / Loot corpses) in Barotrauma's native
/// 4th crew-list objective slot (<c>extraicons/objectiveicon</c>) whenever a bot is actively running
/// an ImprovedBots mission, even if all 3 vanilla order slots are filled. Clicking or right-clicking
/// the badge recalls the bot.
/// </summary>
internal static class CrewListMissionBadgePatch
{
    private const string MineBadgeTag = "improvedbots.missionbadge.mine";
    private const string LootBadgeTag = "improvedbots.missionbadge.loot";

    private static Harmony? _harmony;
    private static bool _loggedError;

    private static readonly FieldInfo? CrewListField =
        AccessTools.Field(typeof(CrewManager), "crewList");

    private static readonly MethodInfo? DisableOrderHighlightMethod =
        AccessTools.Method(typeof(CrewManager), "DisableOrderHighlight", new[] { typeof(GUIComponent) });

    private static readonly MethodInfo? GetObjectiveIconParentMethod =
        AccessTools.Method(typeof(CrewManager), "GetObjectiveIconParent", new[] { typeof(GUIComponent) });

    public static void Apply()
    {
        if (_harmony != null) { return; }

        _harmony = new Harmony("improvedbots.crewlist.missionbadge");
        _loggedError = false;

        var updateMethod = AccessTools.Method(typeof(CrewManager), "Update", new[] { typeof(float) });
        if (updateMethod != null)
        {
            _harmony.Patch(
                updateMethod,
                postfix: new HarmonyMethod(typeof(CrewListMissionBadgePatch), nameof(CrewManagerUpdatePostfix)));
        }

        var createObjIconMethod = AccessTools.Method(
            typeof(CrewManager),
            "CreateObjectiveIcon",
            new[] { typeof(GUIComponent), typeof(Sprite), typeof(LocalizedString) });
        if (createObjIconMethod != null)
        {
            _harmony.Patch(
                createObjIconMethod,
                prefix: new HarmonyMethod(typeof(CrewListMissionBadgePatch), nameof(SuppressVanillaObjectiveIconPrefix)));
        }

        var removeObjIconMethod = AccessTools.Method(
            typeof(CrewManager),
            "RemoveObjectiveIcon",
            new[] { typeof(GUIComponent) });
        if (removeObjIconMethod != null)
        {
            _harmony.Patch(
                removeObjIconMethod,
                prefix: new HarmonyMethod(typeof(CrewListMissionBadgePatch), nameof(SuppressVanillaObjectiveIconPrefix)));
        }

        MissionDiagnosticsLog.Write(
            null,
            null,
            "ui",
            "CrewListBadge",
            "patch_applied",
            $"update={updateMethod != null}; createObj={createObjIconMethod != null}; removeObj={removeObjIconMethod != null}; crewListField={CrewListField != null}");
    }

    public static void Remove()
    {
        _harmony?.UnpatchSelf();
        _harmony = null;
    }

    private static bool SuppressVanillaObjectiveIconPrefix(GUIComponent? characterComponent)
    {
        if (characterComponent?.UserData is Character bot && !bot.IsPlayer && !bot.Removed && !bot.IsDead)
        {
            if (MineResourcesCoordinator.IsBotMining(bot) || LootCorpsesCoordinator.IsBotLooting(bot))
            {
                // Keep our custom mission badge intact so vanilla doesn't wipe it every frame.
                return false;
            }
        }
        return true;
    }

    private static void CrewManagerUpdatePostfix(CrewManager __instance)
    {
        try
        {
            if (__instance == null || CrewListField == null) { return; }

            var crewList = CrewListField.GetValue(__instance) as GUIListBox;
            if (crewList?.Content == null) { return; }

            foreach (GUIComponent row in crewList.Content.Children)
            {
                // On multiplayer clients bot.AIController is null, so bot.IsBot is false —
                // check !bot.IsPlayer instead (matching Barotrauma's CrewManager.CreateObjectiveIcon).
                if (row?.UserData is not Character bot || bot.IsPlayer) { continue; }

                bool alive = !bot.Removed && !bot.IsDead;
                bool isMining = alive && MineResourcesCoordinator.IsBotMining(bot);
                bool isLooting = alive && !isMining && LootCorpsesCoordinator.IsBotLooting(bot);

                if (!isMining && !isLooting)
                {
                    var existingFrame = GetObjectiveFrame(__instance, row);
                    if (existingFrame != null)
                    {
                        ClearOurBadgeIfPresent(existingFrame);
                    }
                    continue;
                }

                var objectiveFrame = GetOrCreateObjectiveFrame(__instance, row);
                if (objectiveFrame == null) { continue; }

                // Dim vanilla order glows so it's immediately clear the bot is actively mining/looting.
                DisableOrderHighlightMethod?.Invoke(__instance, new object[] { row });

                string desiredTag = isMining ? MineBadgeTag : LootBadgeTag;
                GUIComponent? existing = objectiveFrame.GetChildByUserData(desiredTag);
                if (existing != null && objectiveFrame.Visible)
                {
                    // Support left-click recall in addition to right-click OnSecondaryClicked.
                    if (GUI.MouseOn == existing && PlayerInput.PrimaryMouseButtonClicked())
                    {
                        TriggerRecall(bot, isMining);
                    }
                    continue;
                }

                ExtendedCommandIcon iconDesc = isMining
                    ? ExtendedCommandDefaults.MineResourcesIcon
                    : ExtendedCommandDefaults.LootCorpsesIcon;
                Sprite? sprite = ExtendedCommandIconCache.GetSprite(iconDesc);
                if (sprite == null) { continue; }

                string tooltip = isMining
                    ? Localization.Get(
                        "improvedbots.command.mineresources.active.description",
                        "Currently mining resources. Click to recall this bot back to the sub.")
                    : Localization.Get(
                        "improvedbots.command.lootcorpses.active.description",
                        "Currently looting corpses. Click to recall this bot back to the sub.");

                objectiveFrame.ClearChildren();

                Color badgeColor = Color.LightGreen;
                Character capturedBot = bot;
                bool capturedIsMining = isMining;

                // Match Barotrauma's native CrewManager.CreateObjectiveIcon structure directly inside objectiveFrame.
                var img = new GUIImage(new RectTransform(Vector2.One, objectiveFrame.RectTransform), sprite, scaleToFit: true)
                {
                    UserData = desiredTag,
                    ToolTip = tooltip,
                    CanBeFocused = true,
                    HoverCursor = CursorState.Hand,
                    Color = badgeColor * 0.85f,
                    HoverColor = badgeColor,
                    PressedColor = badgeColor,
                    SelectedColor = badgeColor,
                    OnSecondaryClicked = (_, _) =>
                    {
                        TriggerRecall(capturedBot, capturedIsMining);
                        return true;
                    }
                };

                new GUIFrame(new RectTransform(new Vector2(1.5f), img.RectTransform, Anchor.Center), "OuterGlowCircular")
                {
                    CanBeFocused = false,
                    Color = badgeColor
                };

                objectiveFrame.Visible = true;
                objectiveFrame.RectTransform.RecalculateChildren(true);

                MissionDiagnosticsLog.Write(
                    bot,
                    null,
                    "ui",
                    isMining ? "MineBadge" : "LootBadge",
                    "badge_shown",
                    $"rowRect={row.Rect}; objRect={objectiveFrame.Rect}; imgRect={img.Rect}");
            }
        }
        catch (Exception ex)
        {
            if (!_loggedError)
            {
                _loggedError = true;
                MissionDiagnosticsLog.Write(null, null, "ui", "CrewListBadge", "badge_error", ex.ToString());
            }
        }
    }

    private static void TriggerRecall(Character bot, bool isMining)
    {
        if (bot.Removed || bot.IsDead) { return; }
        if (isMining)
        {
            MineResourcesNetworking.RequestToggle(bot, Character.Controlled, cancel: true);
        }
        else
        {
            LootCorpsesNetworking.RequestToggle(bot, Character.Controlled, cancel: true);
        }
    }

    private static GUIFrame? GetOrCreateObjectiveFrame(CrewManager crewManager, GUIComponent row)
    {
        GUIFrame? existing = GetObjectiveFrame(crewManager, row);
        if (existing != null)
        {
            return existing;
        }

        // On multiplayer clients, AddCharacterToCrewList skips creating "objectiveicon" when
        // character.IsBot is false (because AIController is server-only). Create it inside "extraicons".
        var extraIcons = row.GetChild<GUILayoutGroup>()?.GetChildByUserData("extraicons") as GUIFrame;
        if (extraIcons == null) { return null; }

        return new GUIFrame(
            new RectTransform(Vector2.One, extraIcons.RectTransform, Anchor.TopLeft, null, null, null, ScaleBasis.Smallest),
            style: null)
        {
            CanBeFocused = false,
            UserData = "objectiveicon",
            Visible = false
        };
    }

    private static GUIFrame? GetObjectiveFrame(CrewManager crewManager, GUIComponent row)
    {
        if (GetObjectiveIconParentMethod != null)
        {
            return GetObjectiveIconParentMethod.Invoke(crewManager, new object[] { row }) as GUIFrame;
        }

        return row.GetChild<GUILayoutGroup>()
            ?.GetChildByUserData("extraicons")
            ?.GetChildByUserData("objectiveicon") as GUIFrame;
    }

    private static void ClearOurBadgeIfPresent(GUIFrame objectiveFrame)
    {
        if (objectiveFrame.GetChildByUserData(MineBadgeTag) != null ||
            objectiveFrame.GetChildByUserData(LootBadgeTag) != null)
        {
            objectiveFrame.ClearChildren();
            objectiveFrame.Visible = false;
        }
    }
}
