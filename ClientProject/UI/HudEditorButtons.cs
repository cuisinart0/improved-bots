using System.Reflection;
using Barotrauma;
using HarmonyLib;
using ImprovedBots.AutoBuild;
using ImprovedBots.Client.AutoBuild;
using ImprovedBots.Client.Commands;
using ImprovedBots.Client.Loadout;
using ImprovedBots.Commands;
using ImprovedBots.Loadout;
using ImprovedBots.Settings;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace ImprovedBots.Client.UI;

/// <summary>
/// Renders top-left HUD icon buttons (next to Barotrauma's Crew List / Command / Tab Menu buttons)
/// for opening the Bot Loadouts and Auto-Build editor dialogs.
/// </summary>
internal static class HudEditorButtons
{
    private const string HudAtlasPath = "Content/UI/HudEditorButtons.png";

    private static readonly ExtendedCommandIcon LoadoutsNoneIcon = new(HudAtlasPath, new Rectangle(0, 0, 111, 66));
    private static readonly ExtendedCommandIcon LoadoutsHoverIcon = new(HudAtlasPath, new Rectangle(0, 66, 111, 66));
    private static readonly ExtendedCommandIcon LoadoutsPressedIcon = new(HudAtlasPath, new Rectangle(0, 132, 111, 66));
    private static readonly ExtendedCommandIcon LoadoutsSelectedIcon = new(HudAtlasPath, new Rectangle(0, 198, 111, 66));

    private static readonly ExtendedCommandIcon AutoBuildNoneIcon = new(HudAtlasPath, new Rectangle(111, 0, 111, 66));
    private static readonly ExtendedCommandIcon AutoBuildHoverIcon = new(HudAtlasPath, new Rectangle(111, 66, 111, 66));
    private static readonly ExtendedCommandIcon AutoBuildPressedIcon = new(HudAtlasPath, new Rectangle(111, 132, 111, 66));
    private static readonly ExtendedCommandIcon AutoBuildSelectedIcon = new(HudAtlasPath, new Rectangle(111, 198, 111, 66));

    private static readonly Color EnabledTint = Color.White;
    private static readonly Color DisabledTint = new(150, 150, 150, 165);

    private static Harmony? _harmony;
    private static bool _roundHookRegistered;

    private static GUILayoutGroup? _buttonGroup;
    private static GUIButton? _loadoutsButton;
    private static GUIImage? _loadoutsIcon;
    private static GUIButton? _autoBuildButton;
    private static GUIImage? _autoBuildIcon;

    private static Point _lastResolution;
    private static float _lastScale;
    private static bool? _lastCanManage;
    private static bool? _lastShowLoadouts;
    private static bool? _lastShowAutoBuild;
    private static Keys? _lastLoadoutHotkey;
    private static Keys? _lastAutoBuildHotkey;
    private static GUIComponent.ComponentState? _lastLoadoutsState;
    private static GUIComponent.ComponentState? _lastAutoBuildState;
    private static int _lastOffsetX = -1;

    private static RichString? _cachedLoadoutsTooltip;
    private static RichString? _cachedAutoBuildTooltip;
    private static RichString? _cachedDisabledTooltip;

    public static void Apply()
    {
        if (_harmony != null) { return; }

        _harmony = new Harmony("improvedbots.ui.hudeditorbuttons");
        MethodInfo? addToGuiMethod = AccessTools.Method("Barotrauma.GameSession:AddToGUIUpdateList");
        if (addToGuiMethod != null)
        {
            _harmony.Patch(
                addToGuiMethod,
                postfix: new HarmonyMethod(typeof(HudEditorButtons), nameof(GameSessionAddToGUIUpdateListPostfix)));
        }

        if (!_roundHookRegistered)
        {
            _roundHookRegistered = true;
            Plugin.HookService.RegisterHook<PluginRoundEndedDelegate>(OnRoundEnded);
        }
    }

    public static void Remove()
    {
        if (_roundHookRegistered)
        {
            _roundHookRegistered = false;
            try
            {
                Plugin.HookService.DeregisterHook<PluginRoundEndedDelegate>(OnRoundEnded);
            }
            catch
            {
                // Ignore during shutdown.
            }
        }

        _harmony?.UnpatchSelf();
        _harmony = null;
        DestroyButtons();
    }

    private static void OnRoundEnded(GameSession _) => DestroyButtons();

    private static void GameSessionAddToGUIUpdateListPostfix(GameSession __instance)
    {
        if (GUI.DisableHUD || __instance == null || !__instance.IsRunning) { return; }

        if (__instance.GameMode is CampaignMode campaign && (campaign.ForceMapUI || campaign.ShowCampaignUI))
        {
            return;
        }

        if (CoroutineManager.IsCoroutineRunning("LevelTransition") ||
            CoroutineManager.IsCoroutineRunning("SubmarineTransition"))
        {
            return;
        }

        bool showLoadouts = LoadoutSettings.Enabled;
        bool showAutoBuild = AutoBuildSettings.Enabled;

        if (!showLoadouts && LoadoutEditor.IsOpen)
        {
            LoadoutEditor.Close();
        }
        if (!showAutoBuild && AutoBuildEditor.IsOpen)
        {
            AutoBuildEditor.Close();
        }

        if (!showLoadouts && !showAutoBuild) { return; }

        if (_buttonGroup == null ||
            _lastResolution.X != GameMain.GraphicsWidth ||
            _lastResolution.Y != GameMain.GraphicsHeight ||
            Math.Abs(_lastScale - GUI.Scale) > 0.001f)
        {
            CreateButtons();
        }

        if (_buttonGroup == null) { return; }

        bool canManage = BotPermissions.CanLocalClientManageBots();
        Keys loadoutHotkey = LoadoutSettings.MenuHotkey;
        Keys autoBuildHotkey = AutoBuildSettings.MenuHotkey;

        HandleHotkeys(showLoadouts, showAutoBuild, canManage, loadoutHotkey, autoBuildHotkey);

        bool permissionChanged = _lastCanManage != canManage;
        bool hotkeyChanged = _lastLoadoutHotkey != loadoutHotkey || _lastAutoBuildHotkey != autoBuildHotkey;
        if (permissionChanged || hotkeyChanged)
        {
            EnsureCachedTooltips(loadoutHotkey, autoBuildHotkey, rebuildForHotkeys: hotkeyChanged);
            _lastCanManage = canManage;
            _lastLoadoutHotkey = loadoutHotkey;
            _lastAutoBuildHotkey = autoBuildHotkey;
        }

        bool visibilityChanged = _lastShowLoadouts != showLoadouts || _lastShowAutoBuild != showAutoBuild;
        _lastShowLoadouts = showLoadouts;
        _lastShowAutoBuild = showAutoBuild;

        if (_loadoutsButton != null && _loadoutsIcon != null)
        {
            _loadoutsButton.Visible = showLoadouts;
            _loadoutsButton.IgnoreLayoutGroups = !showLoadouts;
            _loadoutsButton.Enabled = canManage;
            _loadoutsButton.Selected = LoadoutEditor.IsOpen;
            if (_lastLoadoutsState != _loadoutsButton.State)
            {
                _lastLoadoutsState = _loadoutsButton.State;
                _loadoutsIcon.Sprite = ResolveStateSprite(
                    _loadoutsButton.State,
                    LoadoutsNoneIcon,
                    LoadoutsHoverIcon,
                    LoadoutsPressedIcon,
                    LoadoutsSelectedIcon);
            }
            if (permissionChanged || hotkeyChanged)
            {
                _loadoutsButton.ToolTip = (canManage ? _cachedLoadoutsTooltip : _cachedDisabledTooltip) ?? RichString.Rich(string.Empty);
                if (permissionChanged)
                {
                    Color tint = canManage ? EnabledTint : DisabledTint;
                    _loadoutsIcon.Color = tint;
                    _loadoutsIcon.HoverColor = tint;
                    _loadoutsIcon.SelectedColor = tint;
                }
            }
        }

        if (_autoBuildButton != null && _autoBuildIcon != null)
        {
            _autoBuildButton.Visible = showAutoBuild;
            _autoBuildButton.IgnoreLayoutGroups = !showAutoBuild;
            _autoBuildButton.Enabled = canManage;
            _autoBuildButton.Selected = AutoBuildEditor.IsOpen;
            if (_lastAutoBuildState != _autoBuildButton.State)
            {
                _lastAutoBuildState = _autoBuildButton.State;
                _autoBuildIcon.Sprite = ResolveStateSprite(
                    _autoBuildButton.State,
                    AutoBuildNoneIcon,
                    AutoBuildHoverIcon,
                    AutoBuildPressedIcon,
                    AutoBuildSelectedIcon);
            }
            if (permissionChanged || hotkeyChanged)
            {
                _autoBuildButton.ToolTip = (canManage ? _cachedAutoBuildTooltip : _cachedDisabledTooltip) ?? RichString.Rich(string.Empty);
                if (permissionChanged)
                {
                    Color tint = canManage ? EnabledTint : DisabledTint;
                    _autoBuildIcon.Color = tint;
                    _autoBuildIcon.HoverColor = tint;
                    _autoBuildIcon.SelectedColor = tint;
                }
            }
        }

        UpdateGroupBounds(__instance, visibilityChanged);

        _buttonGroup.AddToGUIUpdateList();
    }

    private static void CreateButtons()
    {
        DestroyButtons();

        _buttonGroup = new GUILayoutGroup(
            HUDLayoutSettings.ToRectTransform(HUDLayoutSettings.ButtonAreaTop, GUI.Canvas),
            isHorizontal: true,
            childAnchor: Anchor.CenterLeft)
        {
            AbsoluteSpacing = HUDLayoutSettings.Padding,
            CanBeFocused = false
        };

        Point buttonSize = GameSession.GetToggleButtonSize();

        (_loadoutsButton, _loadoutsIcon) = CreateIconButton(
            _buttonGroup.RectTransform,
            buttonSize,
            LoadoutsNoneIcon,
            static (_, _) =>
            {
                if (!LoadoutSettings.Enabled || !BotPermissions.CanLocalClientManageBots()) { return false; }
                if (LoadoutEditor.IsOpen) { LoadoutEditor.Close(); }
                else
                {
                    if (AutoBuildEditor.IsOpen) { AutoBuildEditor.Close(); }
                    LoadoutEditor.Open();
                }
                return true;
            });

        (_autoBuildButton, _autoBuildIcon) = CreateIconButton(
            _buttonGroup.RectTransform,
            buttonSize,
            AutoBuildNoneIcon,
            static (_, _) =>
            {
                if (!AutoBuildSettings.Enabled || !BotPermissions.CanLocalClientManageBots()) { return false; }
                if (AutoBuildEditor.IsOpen) { AutoBuildEditor.Close(); }
                else
                {
                    if (LoadoutEditor.IsOpen) { LoadoutEditor.Close(); }
                    AutoBuildEditor.Open();
                }
                return true;
            });

        _lastResolution = new Point(GameMain.GraphicsWidth, GameMain.GraphicsHeight);
        _lastScale = GUI.Scale;
    }

    private static (GUIButton Button, GUIImage Icon) CreateIconButton(
        RectTransform parent,
        Point buttonSize,
        ExtendedCommandIcon initialIcon,
        GUIButton.OnClickedHandler onClicked)
    {
        var button = new GUIButton(new RectTransform(buttonSize, parent), style: null)
        {
            Color = Color.Transparent,
            HoverColor = Color.Transparent,
            SelectedColor = Color.Transparent,
            PressedColor = Color.Transparent,
            DisabledColor = Color.Transparent,
            OutlineColor = Color.Transparent,
            CanBeFocused = true,
            OnClicked = onClicked
        };
        button.RectTransform.MinSize = buttonSize;
        button.RectTransform.MaxSize = buttonSize;
        button.RectTransform.NonScaledSize = buttonSize;

        Sprite? sprite = ExtendedCommandIconCache.GetSprite(initialIcon);
        var icon = new GUIImage(
            new RectTransform(Vector2.One, button.RectTransform, Anchor.Center),
            sprite,
            scaleToFit: true)
        {
            Color = EnabledTint,
            HoverColor = EnabledTint,
            SelectedColor = EnabledTint,
            CanBeFocused = false
        };

        return (button, icon);
    }

    private static Sprite? ResolveStateSprite(
        GUIComponent.ComponentState state,
        ExtendedCommandIcon none,
        ExtendedCommandIcon hover,
        ExtendedCommandIcon pressed,
        ExtendedCommandIcon selected)
    {
        ExtendedCommandIcon chosen = state switch
        {
            GUIComponent.ComponentState.Pressed => pressed,
            GUIComponent.ComponentState.Hover or GUIComponent.ComponentState.HoverSelected => hover,
            GUIComponent.ComponentState.Selected => selected,
            _ => none
        };
        return ExtendedCommandIconCache.GetSprite(chosen);
    }

    private static void UpdateGroupBounds(GameSession session, bool forceRecalculate)
    {
        if (_buttonGroup == null) { return; }

        Rectangle area = HUDLayoutSettings.ButtonAreaTop;
        int maxRight = area.X;

        if (session.TopLeftButtonGroup is { } topLeftGroup)
        {
            var rt = topLeftGroup.RectTransform;
            for (int i = 0; i < rt.CountChildren; i++)
            {
                var child = rt.GetChild(i).GUIComponent;
                // Place these icons after the vanilla HUD toggle buttons. Multiplayer also keeps a
                // wide respawn frame in this group after the local player has spawned.
                if (child is not GUIButton || !child.Visible || child.IgnoreLayoutGroups || child.Rect.Width <= 0)
                {
                    continue;
                }
                if (child.Rect.Right > maxRight)
                {
                    maxRight = child.Rect.Right;
                }
            }
        }

        int offsetX = maxRight > area.X
            ? maxRight + HUDLayoutSettings.Padding - area.X
            : 0;

        if (_lastOffsetX != offsetX || forceRecalculate)
        {
            _lastOffsetX = offsetX;
            _buttonGroup.RectTransform.AbsoluteOffset = new Point(offsetX, 0);
            _buttonGroup.Recalculate();
        }
    }

    private static void HandleHotkeys(
        bool showLoadouts,
        bool showAutoBuild,
        bool canManage,
        Keys loadoutHotkey,
        Keys autoBuildHotkey)
    {
        if (!canManage || !CanProcessHotkeys()) { return; }

        if (!AutoBuildEditor.IsOpen && !LoadoutEditor.IsOpen && GUIMessageBox.MessageBoxes.Count > 0)
        {
            return;
        }

        if (showAutoBuild && autoBuildHotkey != Keys.None && PlayerInput.KeyHit(autoBuildHotkey))
        {
            if (AutoBuildEditor.IsOpen)
            {
                AutoBuildEditor.Close();
            }
            else
            {
                if (LoadoutEditor.IsOpen) { LoadoutEditor.Close(); }
                AutoBuildEditor.Open();
            }
        }
        else if (showLoadouts && loadoutHotkey != Keys.None && PlayerInput.KeyHit(loadoutHotkey))
        {
            if (LoadoutEditor.IsOpen)
            {
                LoadoutEditor.Close();
            }
            else
            {
                if (AutoBuildEditor.IsOpen) { AutoBuildEditor.Close(); }
                LoadoutEditor.Open();
            }
        }
    }

    private static bool CanProcessHotkeys()
    {
        if (GameMain.GameSession?.GameMode is not { Paused: true } && GUI.InputBlockingMenuOpen)
        {
            return false;
        }

        return !GUI.PauseMenuOpen &&
               !GUI.SettingsMenuOpen &&
               !GameSession.IsTabMenuOpen &&
               !CharacterHUD.IsCampaignInterfaceOpen &&
               GameMain.GameSession?.Campaign is not { SlideshowPlayer: { Finished: false, Visible: true } } &&
               GUI.KeyboardDispatcher.Subscriber is not GUITextBox;
    }

    private static void EnsureCachedTooltips(Keys loadoutHotkey, Keys autoBuildHotkey, bool rebuildForHotkeys)
    {
        if (rebuildForHotkeys || _cachedLoadoutsTooltip == null || _cachedAutoBuildTooltip == null)
        {
            string loadoutsTitle = Localization.Get("improvedbots.loadout.editor.title", "Bot Loadouts");
            string loadoutsTitleWithKey = loadoutHotkey != Keys.None
                ? $"{loadoutsTitle} ({KeyBindSetting.FormatKeyDisplay(loadoutHotkey)})"
                : loadoutsTitle;
            string loadoutsDesc = Localization.Get("improvedbots.command.loadouts.edit.description", "Open the bot loadout editor.");
            _cachedLoadoutsTooltip = RichString.Rich($"{loadoutsTitleWithKey}\n{loadoutsDesc}");

            string autoBuildTitle = Localization.Get("improvedbots.autobuild.editor.title", "Auto-Build");
            string autoBuildTitleWithKey = autoBuildHotkey != Keys.None
                ? $"{autoBuildTitle} ({KeyBindSetting.FormatKeyDisplay(autoBuildHotkey)})"
                : autoBuildTitle;
            string autoBuildDesc = Localization.Get("improvedbots.command.autobuild.description", "Configure sub-wide automatic fabrication and quality upgrades.");
            _cachedAutoBuildTooltip = RichString.Rich($"{autoBuildTitleWithKey}\n{autoBuildDesc}");
        }

        _cachedDisabledTooltip ??= RichString.Rich(Localization.Get(BotPermissions.ManageBotsRequiredKey, "Requires Manage Bot Talents permission."));
    }

#if DEBUG
    internal static bool TryGetVisibleButtonRects(out Rectangle? loadoutsRect, out Rectangle? autoBuildRect)
    {
        loadoutsRect = _loadoutsButton is { Visible: true } loadouts && loadouts.Rect.Width > 0
            ? loadouts.Rect
            : null;
        autoBuildRect = _autoBuildButton is { Visible: true } autoBuild && autoBuild.Rect.Width > 0
            ? autoBuild.Rect
            : null;
        return loadoutsRect.HasValue || autoBuildRect.HasValue;
    }
#endif

    private static void DestroyButtons()
    {
        if (_buttonGroup != null)
        {
            _buttonGroup.RectTransform.Parent = null;
            _buttonGroup = null;
        }
        _loadoutsButton = null;
        _loadoutsIcon = null;
        _autoBuildButton = null;
        _autoBuildIcon = null;
        _lastResolution = Point.Zero;
        _lastScale = 0f;
        _lastCanManage = null;
        _lastShowLoadouts = null;
        _lastShowAutoBuild = null;
        _lastLoadoutHotkey = null;
        _lastAutoBuildHotkey = null;
        _lastLoadoutsState = null;
        _lastAutoBuildState = null;
        _lastOffsetX = -1;
        _cachedLoadoutsTooltip = null;
        _cachedAutoBuildTooltip = null;
        _cachedDisabledTooltip = null;
    }
}