using System;
using System.Collections.Generic;
using System.Reflection;
using Barotrauma;
using Barotrauma.Networking;
using Barotrauma.Plugins;
using HarmonyLib;
using ImprovedBots.Client.Commands;
using ImprovedBots.Commands;
using Microsoft.Xna.Framework;

namespace ImprovedBots.Client.UI;

/// <summary>
/// Visual + cancel callback for a glowing mission badge in the crew-list <c>objectiveicon</c> slot.
/// </summary>
internal readonly record struct CrewListMissionBadge(
    string Tag,
    ExtendedCommandIcon Icon,
    Color Color,
    LocalizedString ToolTip,
    Action<Character>? OnCancel = null);

/// <summary>
/// Provider registered with <see cref="CrewListMissionBadgeManager"/> for a single "bot is busy" feature.
/// Only the highest-priority active provider (lowest <see cref="Order"/>) is shown per bot.
/// </summary>
internal sealed class CrewListMissionBadgeProvider
{
    public required string Id { get; init; }
    public int Order { get; init; }
    public Func<Character, bool>? IsBusy { get; init; }
    public required Func<Character, CrewListMissionBadge?> Resolve { get; init; }
}

/// <summary>
/// Shared client HUD for ImprovedBots "bot is busy" missions: renders a glowing circular badge in
/// Barotrauma's native 4th crew-list objective slot (<c>extraicons/objectiveicon</c>) even when all
/// 3 vanilla order slots are filled. Features register providers with busy detection + cancel callbacks.
/// </summary>
internal static class CrewListMissionBadgeManager
{
    private sealed class BotBadgeState
    {
        public string? ActiveProviderId;
        public string? ActiveTag;
        public GUIComponent? Row;
        public GUIFrame? ObjectiveFrame;
        public GUIImage? BadgeImage;
        public Action<Character>? OnCancel;
    }

    private static readonly FieldInfo? CrewListField =
        AccessTools.Field(typeof(CrewManager), "crewList");

    private static readonly Action<CrewManager, GUIComponent>? DisableOrderHighlightDelegate =
        CreateOpenAction<CrewManager, GUIComponent>(
            AccessTools.Method(typeof(CrewManager), "DisableOrderHighlight", new[] { typeof(GUIComponent) }));

    private static readonly Func<CrewManager, GUIComponent, GUIComponent?>? GetObjectiveIconParentDelegate =
        CreateOpenFunc<CrewManager, GUIComponent, GUIComponent?>(
            AccessTools.Method(typeof(CrewManager), "GetObjectiveIconParent", new[] { typeof(GUIComponent) }));

    private static readonly List<CrewListMissionBadgeProvider> Providers = new();
    private static readonly HashSet<string> KnownTags = new(StringComparer.Ordinal);
    private static readonly Dictionary<ushort, BotBadgeState> BotStates = new();

    private static Harmony? _harmony;
    private static bool _roundEndHookRegistered;

    private static Action<T1, T2>? CreateOpenAction<T1, T2>(MethodInfo? method)
    {
        if (method == null) { return null; }
        try
        {
            return (Action<T1, T2>)Delegate.CreateDelegate(typeof(Action<T1, T2>), method);
        }
        catch
        {
            return null;
        }
    }

    private static Func<T1, T2, TResult>? CreateOpenFunc<T1, T2, TResult>(MethodInfo? method)
    {
        if (method == null) { return null; }
        try
        {
            return (Func<T1, T2, TResult>)Delegate.CreateDelegate(typeof(Func<T1, T2, TResult>), method);
        }
        catch
        {
            return null;
        }
    }

    public static void Apply()
    {
        if (_harmony != null) { return; }

        _harmony = new Harmony("improvedbots.crewlist.missionbadge");

        var updateMethod = AccessTools.Method(typeof(CrewManager), "Update", new[] { typeof(float) });
        if (updateMethod != null)
        {
            _harmony.Patch(
                updateMethod,
                postfix: new HarmonyMethod(typeof(CrewListMissionBadgeManager), nameof(CrewManagerUpdatePostfix)));
        }

        var createObjIconMethod = AccessTools.Method(
            typeof(CrewManager),
            "CreateObjectiveIcon",
            new[] { typeof(GUIComponent), typeof(Sprite), typeof(LocalizedString) });
        if (createObjIconMethod != null)
        {
            _harmony.Patch(
                createObjIconMethod,
                prefix: new HarmonyMethod(typeof(CrewListMissionBadgeManager), nameof(SuppressVanillaObjectiveIconPrefix)));
        }

        var removeObjIconMethod = AccessTools.Method(
            typeof(CrewManager),
            "RemoveObjectiveIcon",
            new[] { typeof(GUIComponent) });
        if (removeObjIconMethod != null)
        {
            _harmony.Patch(
                removeObjIconMethod,
                prefix: new HarmonyMethod(typeof(CrewListMissionBadgeManager), nameof(SuppressVanillaObjectiveIconPrefix)));
        }

        var clientQuitMethod = AccessTools.Method(typeof(GameClient), nameof(GameClient.Quit));
        if (clientQuitMethod != null)
        {
            _harmony.Patch(
                clientQuitMethod,
                postfix: new HarmonyMethod(typeof(CrewListMissionBadgeManager), nameof(ClientQuitPostfix)));
        }

        if (!_roundEndHookRegistered)
        {
            Plugin.HookService.RegisterHook<PluginRoundEndedDelegate>(OnRoundEnded);
            _roundEndHookRegistered = true;
        }
    }

    public static void Remove()
    {
        if (_roundEndHookRegistered)
        {
            _roundEndHookRegistered = false;
            try
            {
                Plugin.HookService.DeregisterHook<PluginRoundEndedDelegate>(OnRoundEnded);
            }
            catch
            {
                // Ignore during shutdown.
            }
        }

        Providers.Clear();
        KnownTags.Clear();
        BotStates.Clear();
        _harmony?.UnpatchSelf();
        _harmony = null;
    }

    private static void OnRoundEnded(GameSession _) => BotStates.Clear();

    private static void ClientQuitPostfix() => BotStates.Clear();

    public static void RegisterProvider(CrewListMissionBadgeProvider provider)
    {
        if (provider == null) { return; }

        Providers.RemoveAll(p => string.Equals(p.Id, provider.Id, StringComparison.Ordinal));
        Providers.Add(provider);
        Providers.Sort(static (a, b) =>
        {
            int orderCmp = a.Order.CompareTo(b.Order);
            return orderCmp != 0 ? orderCmp : string.CompareOrdinal(a.Id, b.Id);
        });
    }

    public static void UnregisterProvider(string providerId)
    {
        if (string.IsNullOrEmpty(providerId)) { return; }
        Providers.RemoveAll(p => string.Equals(p.Id, providerId, StringComparison.Ordinal));
    }

    public static bool IsBotBusy(Character? bot)
    {
        if (bot == null || bot.Removed || bot.IsDead || bot.IsPlayer) { return false; }
        return TryFindActiveProvider(bot) != null;
    }

    private static CrewListMissionBadgeProvider? TryFindActiveProvider(Character bot)
    {
        for (int i = 0; i < Providers.Count; i++)
        {
            var provider = Providers[i];
            if (provider.IsBusy != null)
            {
                if (provider.IsBusy(bot)) { return provider; }
            }
            else if (provider.Resolve(bot).HasValue)
            {
                return provider;
            }
        }

        return null;
    }

    private static bool SuppressVanillaObjectiveIconPrefix(GUIComponent? characterComponent)
    {
        if (characterComponent?.UserData is Character bot && IsBotBusy(bot))
        {
            // Keep our custom mission badge intact so vanilla doesn't wipe it every frame.
            return false;
        }

        return true;
    }

    private static void CrewManagerUpdatePostfix(CrewManager __instance)
    {
        try
        {
            if (__instance == null || CrewListField == null || Providers.Count == 0) { return; }

            var crewList = CrewListField.GetValue(__instance) as GUIListBox;
            if (crewList?.Content == null) { return; }

            var contentRt = crewList.Content.RectTransform;
            for (int r = 0; r < contentRt.CountChildren; r++)
            {
                GUIComponent? row = contentRt.GetChild(r).GUIComponent;
                // On multiplayer clients bot.AIController is null, so bot.IsBot is false —
                // check !bot.IsPlayer instead (matching Barotrauma's CrewManager.CreateObjectiveIcon).
                if (row?.UserData is not Character bot || bot.IsPlayer) { continue; }

                bool alive = !bot.Removed && !bot.IsDead;
                CrewListMissionBadgeProvider? activeProvider = alive ? TryFindActiveProvider(bot) : null;

                if (activeProvider == null)
                {
                    if (BotStates.TryGetValue(bot.ID, out var existingState) && existingState.ActiveProviderId != null)
                    {
                        var existingFrame = existingState.Row == row && existingState.ObjectiveFrame != null
                            ? existingState.ObjectiveFrame
                            : GetObjectiveFrame(__instance, row);
                        if (existingFrame != null)
                        {
                            ClearOurBadgeIfPresent(existingFrame);
                        }
                        existingState.ActiveProviderId = null;
                        existingState.ActiveTag = null;
                        existingState.ObjectiveFrame = null;
                        existingState.BadgeImage = null;
                        existingState.OnCancel = null;
                    }
                    continue;
                }

                if (!BotStates.TryGetValue(bot.ID, out var state))
                {
                    state = new BotBadgeState();
                    BotStates[bot.ID] = state;
                }

                // Steady-state fast path: same provider & same valid UI widgets -> zero tree walks, zero allocations.
                if (string.Equals(state.ActiveProviderId, activeProvider.Id, StringComparison.Ordinal) &&
                    state.Row == row &&
                    state.ObjectiveFrame is { Visible: true, Parent: not null } &&
                    state.BadgeImage is { Parent: not null })
                {
                    if (state.OnCancel != null &&
                        GUI.MouseOn == state.BadgeImage &&
                        PlayerInput.PrimaryMouseButtonClicked())
                    {
                        state.OnCancel(bot);
                    }
                    continue;
                }

                CrewListMissionBadge? resolvedBadge = activeProvider.Resolve(bot);
                if (!resolvedBadge.HasValue) { continue; }
                CrewListMissionBadge badge = resolvedBadge.Value;

                KnownTags.Add(badge.Tag);

                var objectiveFrame = GetOrCreateObjectiveFrame(__instance, row);
                if (objectiveFrame == null) { continue; }

                // Dim vanilla order glows so it's immediately clear the bot is on an ImprovedBots mission.
                DisableOrderHighlightDelegate?.Invoke(__instance, row);

                GUIComponent? existing = FindChildByUserData(objectiveFrame, badge.Tag);
                if (existing is GUIImage existingImg && objectiveFrame.Visible)
                {
                    state.ActiveProviderId = activeProvider.Id;
                    state.ActiveTag = badge.Tag;
                    state.Row = row;
                    state.ObjectiveFrame = objectiveFrame;
                    state.BadgeImage = existingImg;
                    state.OnCancel = badge.OnCancel;

                    if (badge.OnCancel != null &&
                        GUI.MouseOn == existingImg &&
                        PlayerInput.PrimaryMouseButtonClicked())
                    {
                        badge.OnCancel(bot);
                    }
                    continue;
                }

                Sprite? sprite = ExtendedCommandIconCache.GetSprite(badge.Icon);
                if (sprite == null) { continue; }

                objectiveFrame.ClearChildren();

                Color badgeColor = badge.Color;
                Character capturedBot = bot;
                Action<Character>? onCancel = badge.OnCancel;

                // Match Barotrauma's native CrewManager.CreateObjectiveIcon structure directly inside objectiveFrame.
                var img = new GUIImage(new RectTransform(Vector2.One, objectiveFrame.RectTransform), sprite, scaleToFit: true)
                {
                    UserData = badge.Tag,
                    ToolTip = badge.ToolTip,
                    CanBeFocused = true,
                    HoverCursor = CursorState.Hand,
                    Color = badgeColor * 0.85f,
                    HoverColor = badgeColor,
                    PressedColor = badgeColor,
                    SelectedColor = badgeColor,
                    OnSecondaryClicked = onCancel == null
                        ? null
                        : (_, _) =>
                        {
                            onCancel(capturedBot);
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

                state.ActiveProviderId = activeProvider.Id;
                state.ActiveTag = badge.Tag;
                state.Row = row;
                state.ObjectiveFrame = objectiveFrame;
                state.BadgeImage = img;
                state.OnCancel = badge.OnCancel;
            }
        }
        catch (Exception)
        {
            // Ignore transient UI errors during crew-list rebuilds.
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
        var layoutGroup = FindChildOfType<GUILayoutGroup>(row);
        var extraIcons = layoutGroup != null ? FindChildByUserData(layoutGroup, "extraicons") as GUIFrame : null;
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
        if (GetObjectiveIconParentDelegate != null)
        {
            return GetObjectiveIconParentDelegate(crewManager, row) as GUIFrame;
        }

        var layoutGroup = FindChildOfType<GUILayoutGroup>(row);
        var extraIcons = layoutGroup != null ? FindChildByUserData(layoutGroup, "extraicons") : null;
        return extraIcons != null ? FindChildByUserData(extraIcons, "objectiveicon") as GUIFrame : null;
    }

    private static void ClearOurBadgeIfPresent(GUIFrame objectiveFrame)
    {
        var rt = objectiveFrame.RectTransform;
        for (int i = 0; i < rt.CountChildren; i++)
        {
            var child = rt.GetChild(i).GUIComponent;
            if (child?.UserData is string tag && KnownTags.Contains(tag))
            {
                objectiveFrame.ClearChildren();
                objectiveFrame.Visible = false;
                return;
            }
        }
    }

    private static T? FindChildOfType<T>(GUIComponent parent) where T : GUIComponent
    {
        var rt = parent.RectTransform;
        for (int i = 0; i < rt.CountChildren; i++)
        {
            if (rt.GetChild(i).GUIComponent is T typed)
            {
                return typed;
            }
        }
        return null;
    }

    private static GUIComponent? FindChildByUserData(GUIComponent parent, string userData)
    {
        var rt = parent.RectTransform;
        for (int i = 0; i < rt.CountChildren; i++)
        {
            var child = rt.GetChild(i).GUIComponent;
            if (child?.UserData is string s && string.Equals(s, userData, StringComparison.Ordinal))
            {
                return child;
            }
        }
        return null;
    }
}
