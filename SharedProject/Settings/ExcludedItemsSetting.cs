#if CLIENT
using System.Globalization;
#endif
using System.Xml.Linq;
using Barotrauma;
using Barotrauma.Networking;
using Barotrauma.Plugins;
using ImprovedBots.Core.Common;
#if CLIENT
using Microsoft.Xna.Framework;
using ImprovedBots.UI;
#endif

namespace ImprovedBots.Settings;

/// <summary>
/// Server-authoritative Mod Settings entry storing excluded item prefab identifiers
/// via the reusable <c>ItemFilterModal</c>. Uses <see cref="ItemExclusionList.DefaultSentinel"/>
/// until customized so default exclusions (Sarissa items) apply automatically, while an empty string
/// persists an explicit "Allow all" choice.
/// </summary>
public sealed class ExcludedItemsSetting : BaseSetting<string>
{
    private const int MaxSerializedLength = 16384;

#if CLIENT
    private readonly Func<List<ItemPrefab>> _getEligiblePrefabs;
    private readonly LocalizedString _modalTitle;
    private readonly LocalizedString _modalHint;
    private readonly LocalizedString _groupLabel;
#endif

    public LocalizedString Label { get; set; }
    public LocalizedString? ToolTip { get; set; }

    private string? _cachedRawValue;
    private bool _cachedIsDefault = true;
    private HashSet<string> _cachedExcludedIds = new(StringComparer.OrdinalIgnoreCase);

#if CLIENT
    private GUIButton? _filterButton;
#endif

    public ExcludedItemsSetting(
        Identifier identifier,
        LocalizedString label,
        Func<List<ItemPrefab>> getEligiblePrefabs,
        LocalizedString modalTitle,
        LocalizedString modalHint,
        LocalizedString groupLabel)
        : base(identifier, ItemExclusionList.DefaultSentinel)
    {
        Label = label;
#if CLIENT
        _getEligiblePrefabs = getEligiblePrefabs ?? throw new ArgumentNullException(nameof(getEligiblePrefabs));
        _modalTitle = modalTitle;
        _modalHint = modalHint;
        _groupLabel = groupLabel;
#else
        _ = getEligiblePrefabs ?? throw new ArgumentNullException(nameof(getEligiblePrefabs));
        _ = modalTitle;
        _ = modalHint;
        _ = groupLabel;
#endif
        SyncMode = SettingSyncMode.ServerAuthority;
        IsAllowedToSet = static (_, client) => client == null || BotPermissions.CanManageBots(client);
    }

    public bool IsItemExcluded(ItemPrefab? prefab)
    {
        EnsureCache();
        return ItemExclusionList.IsExcluded(
            prefab?.Identifier.Value,
            prefab?.Name.Value,
            _cachedIsDefault,
            _cachedExcludedIds);
    }

    public override void ResetToDefault()
    {
#if CLIENT
        ItemFilterModal.Close();
#endif
        base.ResetToDefault();
    }

    public override void Apply()
    {
#if CLIENT
        ItemFilterModal.Close();
#endif
        base.Apply();
    }

    public override void Revert()
    {
#if CLIENT
        ItemFilterModal.Close();
#endif
        base.Revert();
    }

    public override void Load(XElement element)
    {
        var attr = element.Attribute("value");
        Value = attr == null ? DefaultValue : attr.Value;
    }

    public override void Save(XElement element)
    {
        element.SetAttributeValue("value", Value ?? DefaultValue);
    }

    public override void WriteMessage(IWriteMessage writeMessage)
    {
        string value = Value ?? DefaultValue;
        if (value.Length > MaxSerializedLength)
        {
            value = value[..MaxSerializedLength];
        }
        writeMessage.WriteString(value);
    }

    public override void ReadMessage(IReadMessage readMessage)
    {
        string value = readMessage.ReadString() ?? DefaultValue;
        if (value.Length > MaxSerializedLength)
        {
            value = value[..MaxSerializedLength];
        }
        Value = value;
    }

    private void EnsureCache()
    {
        string current = Value ?? DefaultValue;
        if (!string.Equals(current, _cachedRawValue, StringComparison.Ordinal))
        {
            _cachedRawValue = current;
            _cachedExcludedIds = ItemExclusionList.ParseSerialized(current, out _cachedIsDefault);
        }
    }

#if CLIENT
    private static string FormatButtonLabel(string? raw)
    {
        var parsed = ItemExclusionList.ParseSerialized(raw, out bool isDefault);
        if (isDefault)
        {
            return Localization.Get("improvedbots.autodeconstruct.settings.excludedcrates.default", "Filter... (Default)");
        }
        if (parsed.Count == 0)
        {
            return Localization.Get("improvedbots.autodeconstruct.settings.excludedcrates.allallowed", "Filter... (All allowed)");
        }
        return Localization.GetFormatted(
            "improvedbots.autodeconstruct.settings.excludedcrates.count",
            ("[count]", parsed.Count.ToString(CultureInfo.InvariantCulture))).Value;
    }

    public override void CreateUI()
    {
        MainUI = new GUIFrame(new RectTransform((1.0f, 0.07f), parent: null), style: null);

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

        _filterButton = new GUIButton(
            new RectTransform((0.40f, 1.0f), row.RectTransform),
            FormatButtonLabel(PendingValue),
            style: "GUIButtonSmall")
        {
            OnClicked = (_, _) =>
            {
                if (!CanClientEdit) { return false; }

                var prefabs = _getEligiblePrefabs();
                if (prefabs.Count == 0) { return false; }

                var initialExcluded = ItemExclusionList.ParseSerialized(PendingValue, out bool isDefault);
                if (isDefault)
                {
                    for (int i = 0; i < prefabs.Count; i++)
                    {
                        var prefab = prefabs[i];
                        if (ItemExclusionList.IsDefaultExcluded(prefab.Identifier.Value, prefab.Name.Value))
                        {
                            initialExcluded.Add(ItemExclusionList.NormalizeId(prefab.Identifier.Value));
                        }
                    }
                }

                var groups = new List<ItemFilterGroup>(1) { new(_groupLabel.Value, prefabs) };

                ItemFilterModal.Open(
                    _modalTitle,
                    _modalHint,
                    groups,
                    initialExcluded,
                    requireAtLeastOnePerGroup: false,
                    onApply: excluded => PendingValue = ItemExclusionList.Serialize(excluded));
                return true;
            }
        };

        if (ToolTip != null)
        {
            label.ToolTip = ToolTip;
            _filterButton.ToolTip = ToolTip;
        }

        _filterButton.OnAddedToGUIUpdateList = _ =>
        {
            _filterButton.Enabled = CanClientEdit;
            _filterButton.Text = FormatButtonLabel(PendingValue);
        };
    }
#endif
}