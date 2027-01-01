using System.Reflection;
using Barotrauma;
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
    public Func<Character, int>? GetStateKey { get; init; }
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
        public int StateKey;
        public GUIComponent? Row;
        public GUIFrame? ObjectiveFrame;
        public GUIButton? BadgeButton;
        public GUIImage? BadgeImage;
        public GUIFrame? GlowFrame;
        public Action<Character>? OnCancel;
    }

    private static readonly FieldInfo? CrewListField =
        AccessTools.Field("Barotrauma.CrewManager:crewList");

    private static readonly Action<CrewManager, GUIComponent>? DisableOrderHighlightDelegate =
        CreateOpenAction<CrewManager, GUIComponent>(
            AccessTools.Method("Barotrauma.CrewManager:DisableOrderHighlight", [typeof(GUIComponent)]));

    private static readonly Func<CrewManager, GUIComponent, GUIComponent?>? GetObjectiveIconParentDelegate =
        CreateOpenFunc<CrewManager, GUIComponent, GUIComponent?>(
            AccessTools.Method("Barotrauma.CrewManager:GetObjectiveIconParent", [typeof(GUIComponent)]));

    private static readonly List<CrewListMissionBadgeProvider> Providers = [];
    private static readonly HashSet<string> KnownTags = new(StringComparer.Ordinal);
    private static readonly Dictionary<ushort, BotBadgeState> BotStates = [];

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

        var updateMethod = AccessTools.Method("Barotrauma.CrewManager:Update", [typeof(float)]);
        if (updateMethod != null)
        {
            _harmony.Patch(
                updateMethod,
                postfix: new HarmonyMethod(typeof(CrewListMissionBadgeManager), nameof(CrewManagerUpdatePostfix)));
        }

        var createObjIconMethod = AccessTools.Method(
        "Barotrauma.CrewManager:CreateObjectiveIcon", [typeof(GUIComponent), typeof(Sprite), typeof(LocalizedString)]);
        if (createObjIconMethod != null)
        {
            _harmony.Patch(
                createObjIconMethod,
                prefix: new HarmonyMethod(typeof(CrewListMissionBadgeManager), nameof(SuppressVanillaObjectiveIconPrefix)));
        }

        var removeObjIconMethod = AccessTools.Method(
        "Barotrauma.CrewManager:RemoveObjectiveIcon", [typeof(GUIComponent)]);
        if (removeObjIconMethod != null)
        {
            _harmony.Patch(
                removeObjIconMethod,
                prefix: new HarmonyMethod(typeof(CrewListMissionBadgeManager), nameof(SuppressVanillaObjectiveIconPrefix)));
        }

        var clientQuitMethod = AccessTools.Method("Barotrauma.Networking.GameClient:Quit");
        if (clientQuitMethod != null)
        {
            _harmony.Patch(
                clientQuitMethod,
                postfix: new HarmonyMethod(typeof(CrewListMissionBadgeManager), nameof(ClientQuitPostfix)));
        }

        var clientDisconnectMethod = AccessTools.Method("Barotrauma.Networking.GameClient:OnClientPeerDisconnect");
        if (clientDisconnectMethod != null)
        {
            _harmony.Patch(
                clientDisconnectMethod,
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

    internal static CrewListMissionBadge? TryResolveForBot(Character bot)
    {
        if (bot == null || bot.Removed || bot.IsDead) { return null; }
        for (int i = 0; i < Providers.Count; i++)
        {
            var provider = Providers[i];
            if (provider.IsBusy != null && !provider.IsBusy(bot)) { continue; }
            var badge = provider.Resolve(bot);
            if (badge.HasValue) { return badge; }
        }
        return null;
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
                        existingState.StateKey = 0;
                        existingState.ObjectiveFrame = null;
                        existingState.BadgeButton = null;
                        existingState.BadgeImage = null;
                        existingState.GlowFrame = null;
                        existingState.OnCancel = null;
                    }
                    continue;
                }

                if (!BotStates.TryGetValue(bot.ID, out var state))
                {
                    state = new BotBadgeState();
                    BotStates[bot.ID] = state;
                }

                int stateKey = activeProvider.GetStateKey != null ? activeProvider.GetStateKey(bot) : 0;

                // Steady-state fast path: same provider, same state key, & same valid UI widgets -> zero tree walks, zero allocations.
                if (string.Equals(state.ActiveProviderId, activeProvider.Id, StringComparison.Ordinal) &&
                    state.StateKey == stateKey &&
                    state.Row == row &&
                    state.ObjectiveFrame is { Visible: true, Parent: not null } &&
                    state.BadgeButton is { Parent: not null })
                {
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
                if (existing is GUIButton existingBtn && objectiveFrame.Visible)
                {
                    GUIImage? existingImg = state.BadgeImage is { Parent: not null } && state.BadgeImage.Parent == existingBtn
                        ? state.BadgeImage
                        : FindChildOfType<GUIImage>(existingBtn);
                    GUIFrame? existingGlow = existingImg != null
                        ? (state.GlowFrame is { Parent: not null } && state.GlowFrame.Parent == existingImg
                            ? state.GlowFrame
                            : FindChildOfType<GUIFrame>(existingImg))
                        : null;

                    ApplyBadgeVisuals(existingBtn, existingImg, existingGlow, in badge);

                    state.ActiveProviderId = activeProvider.Id;
                    state.ActiveTag = badge.Tag;
                    state.StateKey = stateKey;
                    state.Row = row;
                    state.ObjectiveFrame = objectiveFrame;
                    state.BadgeButton = existingBtn;
                    state.BadgeImage = existingImg;
                    state.GlowFrame = existingGlow;
                    state.OnCancel = badge.OnCancel;
                    continue;
                }

                Sprite? sprite = ExtendedCommandIconCache.GetSprite(badge.Icon);
                if (sprite == null) { continue; }

                objectiveFrame.ClearChildren();

                Color badgeColor = badge.Color;
                Character capturedBot = bot;

                // Match Barotrauma's native CrewManager.CreateObjectiveIcon structure inside a clickable GUIButton.
                var btn = new GUIButton(new RectTransform(Vector2.One, objectiveFrame.RectTransform), style: null)
                {
                    UserData = badge.Tag,
                    ToolTip = badge.ToolTip,
                    CanBeFocused = true,
                    PlaySoundOnSelect = badge.OnCancel != null,
                    HoverCursor = badge.OnCancel != null ? CursorState.Hand : CursorState.Default,
                    OnClicked = (_, _) =>
                    {
                        if (state.OnCancel == null) { return false; }
                        state.OnCancel(capturedBot);
                        RefreshBotBadge(capturedBot);
                        return true;
                    },
                    OnSecondaryClicked = (_, _) =>
                    {
                        if (state.OnCancel == null) { return false; }
                        state.OnCancel(capturedBot);
                        RefreshBotBadge(capturedBot);
                        return true;
                    }
                };

                var img = new GUIImage(new RectTransform(Vector2.One, btn.RectTransform), sprite, scaleToFit: true)
                {
                    CanBeFocused = false,
                    Color = badgeColor * 0.85f,
                    HoverColor = badgeColor,
                    PressedColor = badgeColor,
                    SelectedColor = badgeColor
                };

                var glow = new GUIFrame(new RectTransform(new Vector2(1.5f), img.RectTransform, Anchor.Center), "OuterGlowCircular")
                {
                    CanBeFocused = false,
                    Color = badgeColor
                };

                objectiveFrame.Visible = true;
                objectiveFrame.RectTransform.RecalculateChildren(resize: true);

                state.ActiveProviderId = activeProvider.Id;
                state.ActiveTag = badge.Tag;
                state.StateKey = stateKey;
                state.Row = row;
                state.ObjectiveFrame = objectiveFrame;
                state.BadgeButton = btn;
                state.BadgeImage = img;
                state.GlowFrame = glow;
                state.OnCancel = badge.OnCancel;
            }
        }
        catch (Exception)
        {
            // Ignore transient UI errors during crew-list rebuilds.
        }
    }

    private static void ApplyBadgeVisuals(
        GUIButton btn,
        GUIImage? img,
        GUIFrame? glow,
        in CrewListMissionBadge badge)
    {
        Color badgeColor = badge.Color;
        btn.ToolTip = badge.ToolTip;
        btn.PlaySoundOnSelect = badge.OnCancel != null;
        btn.HoverCursor = badge.OnCancel != null ? CursorState.Hand : CursorState.Default;

        if (img != null)
        {
            img.Color = badgeColor * 0.85f;
            img.HoverColor = badgeColor;
            img.PressedColor = badgeColor;
            img.SelectedColor = badgeColor;
        }

        if (glow != null)
        {
            glow.Color = badgeColor;
        }
    }

    private static void RefreshBotBadge(Character bot)
    {
        if (bot == null || !BotStates.TryGetValue(bot.ID, out var state)) { return; }
        if (state.ObjectiveFrame is not { Parent: not null }) { return; }

        bool alive = !bot.Removed && !bot.IsDead;
        CrewListMissionBadgeProvider? activeProvider = alive ? TryFindActiveProvider(bot) : null;
        if (activeProvider == null)
        {
            ClearOurBadgeIfPresent(state.ObjectiveFrame);
            state.ActiveProviderId = null;
            state.ActiveTag = null;
            state.StateKey = 0;
            state.ObjectiveFrame = null;
            state.BadgeButton = null;
            state.BadgeImage = null;
            state.GlowFrame = null;
            state.OnCancel = null;
            return;
        }

        int stateKey = activeProvider.GetStateKey != null ? activeProvider.GetStateKey(bot) : 0;
        CrewListMissionBadge? resolvedBadge = activeProvider.Resolve(bot);
        if (!resolvedBadge.HasValue) { return; }
        CrewListMissionBadge badge = resolvedBadge.Value;

        if (string.Equals(state.ActiveTag, badge.Tag, StringComparison.Ordinal) &&
            state.BadgeButton is { Parent: not null })
        {
            ApplyBadgeVisuals(state.BadgeButton, state.BadgeImage, state.GlowFrame, in badge);
            state.ActiveProviderId = activeProvider.Id;
            state.StateKey = stateKey;
            state.OnCancel = badge.OnCancel;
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
            new RectTransform(Vector2.One, extraIcons.RectTransform, Anchor.TopLeft, pivot: null, minSize: null, maxSize: null, ScaleBasis.Smallest),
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

#if DEBUG
    internal static bool TryGetBadgeForTesting(
        Character? bot,
        out GUIButton? button,
        out Color? glowColor,
        out string? activeTag)
    {
        button = null;
        glowColor = null;
        activeTag = null;
        if (bot == null) { return false; }

        if (!BotStates.TryGetValue(bot.ID, out var state) ||
            state.ActiveProviderId == null ||
            state.ObjectiveFrame is not { Visible: true, Parent: not null } ||
            state.BadgeButton is not { Parent: not null })
        {
            return false;
        }

        button = state.BadgeButton;
        glowColor = state.GlowFrame?.Color;
        activeTag = state.ActiveTag;
        return true;
    }
#endif
}