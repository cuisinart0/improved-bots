#nullable enable

using Barotrauma;
using Barotrauma.Networking;
using Barotrauma.Plugins;
using Microsoft.Xna.Framework;
using System.Xml.Linq;

namespace ImprovedBots.Settings;

/// <summary>
/// Non-editable, non-persisted Mod Settings row that draws a section header.
/// </summary>
public sealed class HeaderSetting : ISetting
{
    public Identifier Identifier { get; }
    public LocalizedString Label { get; }
    public SettingSyncMode SyncMode => SettingSyncMode.NoSync;
    public SettingIsAllowedToSetDelegate IsAllowedToSet { get; } = static (_, _) => false;
    public bool HasPendingChanges => false;
    public bool IsDirty { get; set; }
    public bool ShowInUI { get; set; } = true;

#if CLIENT
    private GUIFrame? _mainUi;
#endif

    public HeaderSetting(Identifier identifier, LocalizedString label)
    {
        Identifier = identifier;
        Label = label;
    }

    public static void Register(ISettingsService settingsService, Identifier identifier, LocalizedString label)
    {
        if (settingsService.RetrieveSetting<HeaderSetting>(identifier) != null)
        {
            return;
        }

        settingsService.RegisterSetting(new HeaderSetting(identifier, label));
    }

    public void ResetToDefault() { }

    public void Apply() { }

    public void Revert() { }

    public bool ShouldSave() => false;

    public void Load(XElement element) { }

    public void Save(XElement element) { }

    public void WriteMessage(IWriteMessage writeMessage) { }

    public void ReadMessage(IReadMessage readMessage) { }

#if CLIENT
    public void AddUI(GUIFrame content)
    {
        if (_mainUi == null)
        {
            CreateUI();
        }

        if (_mainUi != null)
        {
            _mainUi.RectTransform.Parent = content.RectTransform;
        }
    }

    private void CreateUI()
    {
        _mainUi = new GUIFrame(new RectTransform((1.0f, 0.07f), null), style: null);

        new GUITextBlock(
            new RectTransform(Vector2.One, _mainUi.RectTransform),
            Label,
            font: GUIStyle.SubHeadingFont,
            textAlignment: Alignment.CenterLeft);
    }
#endif
}
