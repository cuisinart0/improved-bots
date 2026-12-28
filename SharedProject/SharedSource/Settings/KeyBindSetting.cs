#nullable enable

using System;
using System.Xml.Linq;
using Barotrauma;
using Barotrauma.Networking;
using Barotrauma.Plugins;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace ImprovedBots.Settings;

/// <summary>
/// Client-local hotkey setting stored as a canonical <see cref="Keys"/> enum name (e.g. "F7", "None").
/// </summary>
public sealed class KeyBindSetting : BaseSetting<string>
{
    public LocalizedString Label { get; set; }
    public LocalizedString? ToolTip { get; set; }
    public Keys DefaultKey { get; }

    private string? _cachedRawValue;
    private Keys _cachedKey;

    public Keys Key
    {
        get
        {
            string current = Value;
            if (!ReferenceEquals(current, _cachedRawValue))
            {
                _cachedRawValue = current;
                _cachedKey = ParseKey(current);
            }
            return _cachedKey;
        }
    }

#if CLIENT
    private static KeyBindSetting? _activeListener;

    private GUIButton? _bindButton;
    private GUIButton? _clearButton;
    private bool _isListening;
    private bool _justStartedListening;
#endif

    public KeyBindSetting(Identifier identifier, Keys defaultKey, LocalizedString label)
        : base(identifier, defaultKey.ToString())
    {
        DefaultKey = defaultKey;
        Label = label;
        SyncMode = SettingSyncMode.NoSync;
        IsAllowedToSet = static (_, _) => true;
    }

    public static Keys ParseKey(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return Keys.None;
        }

        string trimmed = raw.Trim();
        if (trimmed.Equals(nameof(Keys.None), StringComparison.OrdinalIgnoreCase))
        {
            return Keys.None;
        }

        return Enum.TryParse(trimmed, ignoreCase: true, out Keys parsed) ? parsed : Keys.None;
    }

    public static string FormatKeyDisplay(Keys key)
    {
        if (key == Keys.None)
        {
            return Localization.Get("improvedbots.settings.hotkey.none", "None");
        }

        if (key >= Keys.D0 && key <= Keys.D9)
        {
            return ((char)('0' + (key - Keys.D0))).ToString();
        }

        return key.ToString();
    }

    public override void ResetToDefault()
    {
#if CLIENT
        StopListening();
#endif
        base.ResetToDefault();
    }

    public override void Apply()
    {
#if CLIENT
        StopListening();
#endif
        base.Apply();
    }

    public override void Revert()
    {
#if CLIENT
        StopListening();
#endif
        base.Revert();
    }

    public override void Load(XElement element)
    {
        string raw = element.GetAttributeString("value", DefaultValue);
        if (string.IsNullOrWhiteSpace(raw))
        {
            Value = DefaultValue;
            return;
        }

        string trimmed = raw.Trim();
        if (trimmed.Equals(nameof(Keys.None), StringComparison.OrdinalIgnoreCase))
        {
            Value = nameof(Keys.None);
            return;
        }

        Value = Enum.TryParse(trimmed, ignoreCase: true, out Keys parsed)
            ? parsed.ToString()
            : DefaultValue;
    }

    public override void Save(XElement element)
    {
        element.SetAttributeValue("value", Value);
    }

    public override void WriteMessage(IWriteMessage writeMessage) { }

    public override void ReadMessage(IReadMessage readMessage) { }

#if CLIENT
    public override void CreateUI()
    {
        MainUI = new GUIFrame(new RectTransform((1.0f, 0.07f), null), style: null);

        var row = new GUILayoutGroup(
            new RectTransform(Vector2.One, MainUI.RectTransform),
            isHorizontal: true,
            childAnchor: Anchor.CenterLeft)
        {
            Stretch = true,
            RelativeSpacing = 0.01f
        };

        var label = new GUITextBlock(
            new RectTransform((0.58f, 1.0f), row.RectTransform),
            Label,
            textAlignment: Alignment.CenterLeft);

        _bindButton = new GUIButton(
            new RectTransform((0.30f, 1.0f), row.RectTransform),
            FormatKeyDisplay(ParseKey(PendingValue)),
            style: "GUITextBoxNoIcon")
        {
            OnClicked = (_, _) =>
            {
                if (!CanClientEdit) { return false; }
                if (_isListening)
                {
                    StopListening();
                }
                else
                {
                    StartListening();
                }
                return true;
            }
        };

        _clearButton = new GUIButton(
            new RectTransform((0.10f, 1.0f), row.RectTransform),
            "×",
            style: "GUIButtonSmall")
        {
            ToolTip = Localization.Get("improvedbots.settings.hotkey.clear.tooltip", "Unbind hotkey"),
            OnClicked = (_, _) =>
            {
                if (!CanClientEdit) { return false; }
                StopListening();
                PendingValue = nameof(Keys.None);
                return true;
            }
        };

        if (ToolTip != null)
        {
            label.ToolTip = ToolTip;
            _bindButton.ToolTip = ToolTip;
        }

        _bindButton.OnAddedToGUIUpdateList = _ =>
        {
            bool canEdit = CanClientEdit;
            _bindButton.Enabled = canEdit;
            if (_clearButton != null)
            {
                _clearButton.Enabled = canEdit && ParseKey(PendingValue) != Keys.None;
            }

            if (!_isListening)
            {
                _bindButton.Selected = false;
                _bindButton.Text = FormatKeyDisplay(ParseKey(PendingValue));
            }
        };

        new GUICustomComponent(
            new RectTransform(Vector2.Zero, MainUI.RectTransform),
            onUpdate: (_, _) => UpdateListening());
    }

    private void StartListening()
    {
        if (_activeListener != null && _activeListener != this)
        {
            _activeListener.StopListening();
        }

        _activeListener = this;
        _isListening = true;
        _justStartedListening = true;
        if (_bindButton != null)
        {
            _bindButton.Selected = true;
            _bindButton.Text = Localization.Get("improvedbots.settings.hotkey.presskey", "Press a key...");
        }
    }

    public void StopListening()
    {
        if (_activeListener == this)
        {
            _activeListener = null;
        }

        _isListening = false;
        _justStartedListening = false;

        if (_bindButton != null)
        {
            _bindButton.Selected = false;
            _bindButton.Text = FormatKeyDisplay(ParseKey(PendingValue));
        }
    }

    public void DisposeUI()
    {
        StopListening();
    }

    private void UpdateListening()
    {
        if (!_isListening) { return; }

        if (!GUI.SettingsMenuOpen || MainUI?.Parent == null)
        {
            StopListening();
            return;
        }

        if (_justStartedListening)
        {
            _justStartedListening = false;
            return;
        }

        Keys[] pressedKeys = PlayerInput.GetKeyboardState.GetPressedKeys();
        if (pressedKeys.Length > 0)
        {
            for (int i = 0; i < pressedKeys.Length; i++)
            {
                if (pressedKeys[i] == Keys.Escape)
                {
                    StopListening();
                    return;
                }
            }

            for (int i = 0; i < pressedKeys.Length; i++)
            {
                Keys key = pressedKeys[i];
                if (key != Keys.None)
                {
                    PendingValue = key.ToString();
                    StopListening();
                    return;
                }
            }
        }
        else if (PlayerInput.PrimaryMouseButtonClicked() && GUI.MouseOn != _bindButton)
        {
            StopListening();
        }
    }
#endif
}
