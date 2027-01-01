using System.Globalization;
using System.Xml.Linq;
using Barotrauma;
using ImprovedBots.Common;
using ImprovedBots.Core.Loadout;
using ImprovedBots.Loadout;
using Microsoft.Xna.Framework;

namespace ImprovedBots.Client.Loadout;

/// <summary>
/// Modal UI window for creating, editing, duplicating, deleting, and resetting bot loadouts.
/// </summary>
internal static class LoadoutEditor
{
    private static GUIMessageBox? _window;
    private static GUIMessageBox? _pickerModal;
    private static GUIMessageBox? _confirmModal;

    private static GUIListBox? _presetList;
    private static GUITextBox? _nameBox;
    private static GUILayoutGroup? _slotsContainer;
    private static GUIListBox? _itemsList;
    private static GUIButton? _deleteButton;
    private static readonly List<GUITextBlock> _itemStatusBlocks = [];

    private static Core.Loadout.Loadout? _editingCopy;
    private static string? _editingBaselineXml;
    private static string? _selectedId;
    private static bool _escapeHookRegistered;

    public static bool IsOpen => _window != null;

    public static void Open()
    {
        if (!BotPermissions.CanLocalClientManageBots()) { return; }

        if (_window != null)
        {
            RefreshFromRegistry();
            return;
        }

        _window = new GUIMessageBox(
            Localization.Get("improvedbots.loadout.editor.title", "Bot Loadouts"),
            string.Empty,
            [],
            relativeSize: new Vector2(0.72f, 0.78f),
            minSize: new Point(780, 520));

        _window.Content.RelativeSpacing = 0.015f;

        var mainSplit = new GUILayoutGroup(
            new RectTransform(new Vector2(1.0f, 0.90f), _window.Content.RectTransform),
            isHorizontal: true,
            childAnchor: Anchor.TopLeft)
        {
            Stretch = true,
            RelativeSpacing = 0.015f
        };

        BuildLeftPane(mainSplit);
        BuildRightPane(mainSplit);
        BuildFooter(_window.Content);

        LoadoutRegistry.Changed += OnRegistryChanged;
        VanillaBotHooks.ClientQuit += Close;
        if (!_escapeHookRegistered)
        {
            _escapeHookRegistered = true;
            Plugin.HookService.RegisterHook<PluginHandleEscapeKeyDelegate>(OnEscapeKey);
            Plugin.HookService.RegisterHook<PluginRoundEndedDelegate>(OnRoundEnded);
        }

        RecalculateLayoutTree(_window.Content);
        RefreshFromRegistry();
    }

    public static void Close()
    {
        ClosePicker();
        CloseConfirm();
        _window?.Close();
        _window = null;

        LoadoutRegistry.Changed -= OnRegistryChanged;
        VanillaBotHooks.ClientQuit -= Close;
        if (_escapeHookRegistered)
        {
            _escapeHookRegistered = false;
            try
            {
                Plugin.HookService.DeregisterHook<PluginHandleEscapeKeyDelegate>(OnEscapeKey);
                Plugin.HookService.DeregisterHook<PluginRoundEndedDelegate>(OnRoundEnded);
            }
            catch
            {
                // Ignore during shutdown.
            }
        }

        _presetList = null;
        _nameBox = null;
        _slotsContainer = null;
        _itemsList = null;
        _deleteButton = null;
        _itemStatusBlocks.Clear();
        _editingCopy = null;
        _editingBaselineXml = null;
    }

    private static void OnRoundEnded(GameSession _) => Close();

    private static bool OnEscapeKey()
    {
        if (_confirmModal != null)
        {
            CloseConfirm();
            return true;
        }
        if (_pickerModal != null)
        {
            ClosePicker();
            return true;
        }
        if (_window != null)
        {
            Close();
            return true;
        }
        return false;
    }

    private static void BuildLeftPane(GUILayoutGroup parent)
    {
        var leftCol = new GUILayoutGroup(
            new RectTransform(new Vector2(0.28f, 1.0f), parent.RectTransform))
        {
            Stretch = true,
            RelativeSpacing = 0.015f
        };

        _presetList = new GUIListBox(new RectTransform(new Vector2(1.0f, 0.80f), leftCol.RectTransform))
        {
            OnSelected = (_, data) =>
            {
                if (data is Core.Loadout.Loadout selected)
                {
                    SelectLoadout(selected.Id);
                }
                return true;
            }
        };

        var row1 = new GUILayoutGroup(
            new RectTransform(new Vector2(1.0f, 0.09f), leftCol.RectTransform),
            isHorizontal: true)
        {
            Stretch = true,
            RelativeSpacing = 0.02f
        };

        new GUIButton(
            new RectTransform(new Vector2(0.49f, 1.0f), row1.RectTransform),
            Localization.Get("improvedbots.loadout.editor.new", "New"))
        {
            OnClicked = (_, _) => { CreateNewLoadout(); return true; }
        };

        new GUIButton(
            new RectTransform(new Vector2(0.49f, 1.0f), row1.RectTransform),
            Localization.Get("improvedbots.loadout.editor.duplicate", "Duplicate"))
        {
            OnClicked = (_, _) => { DuplicateSelectedLoadout(); return true; }
        };

        var row2 = new GUILayoutGroup(
            new RectTransform(new Vector2(1.0f, 0.09f), leftCol.RectTransform),
            isHorizontal: true)
        {
            Stretch = true,
            RelativeSpacing = 0.02f
        };

        _deleteButton = new GUIButton(
            new RectTransform(new Vector2(0.42f, 1.0f), row2.RectTransform),
            Localization.Get("improvedbots.loadout.editor.delete", "Delete"))
        {
            OnClicked = (_, _) => { DeleteSelectedLoadout(); return true; }
        };

        new GUIButton(
            new RectTransform(new Vector2(0.56f, 1.0f), row2.RectTransform),
            Localization.Get("improvedbots.loadout.editor.resettodefault", "Reset defaults"))
        {
            OnClicked = (_, _) => { PromptResetDefaults(); return true; }
        };
    }

    private static void BuildRightPane(GUILayoutGroup parent)
    {
        var rightCol = new GUILayoutGroup(
            new RectTransform(new Vector2(0.70f, 1.0f), parent.RectTransform))
        {
            Stretch = true,
            RelativeSpacing = 0.015f
        };

        // Name row
        var nameRow = new GUILayoutGroup(
            new RectTransform(new Vector2(1.0f, 0.08f), rightCol.RectTransform),
            isHorizontal: true,
            childAnchor: Anchor.CenterLeft)
        {
            Stretch = true,
            RelativeSpacing = 0.02f
        };

        new GUITextBlock(
            new RectTransform(new Vector2(0.18f, 1.0f), nameRow.RectTransform),
            Localization.Get("improvedbots.loadout.editor.name", "Name"),
            textAlignment: Alignment.CenterLeft);

        _nameBox = new GUITextBox(new RectTransform(new Vector2(0.80f, 1.0f), nameRow.RectTransform));
        _nameBox.OnTextChanged += (_, text) =>
        {
            if (_editingCopy != null)
            {
                _editingCopy.Name = text;
            }
            return true;
        };

        // Wearable slots header + row
        new GUITextBlock(
            new RectTransform(new Vector2(1.0f, 0.055f), rightCol.RectTransform),
            Localization.Get("improvedbots.loadout.editor.wearableslots", "Wearable Slots"),
            font: GUIStyle.SubHeadingFont,
            textAlignment: Alignment.CenterLeft);

        _slotsContainer = new GUILayoutGroup(
            new RectTransform(new Vector2(1.0f, 0.21f), rightCol.RectTransform),
            isHorizontal: true)
        {
            Stretch = true,
            RelativeSpacing = 0.01f
        };

        // General items header + Add button
        var itemsHeaderRow = new GUILayoutGroup(
            new RectTransform(new Vector2(1.0f, 0.075f), rightCol.RectTransform),
            isHorizontal: true,
            childAnchor: Anchor.CenterLeft)
        {
            Stretch = true,
            RelativeSpacing = 0.02f
        };

        new GUITextBlock(
            new RectTransform(new Vector2(0.70f, 1.0f), itemsHeaderRow.RectTransform),
            Localization.Get("improvedbots.loadout.editor.generalitems", "General Items"),
            font: GUIStyle.SubHeadingFont,
            textAlignment: Alignment.CenterLeft);

        new GUIButton(
            new RectTransform(new Vector2(0.28f, 1.0f), itemsHeaderRow.RectTransform),
            Localization.Get("improvedbots.loadout.editor.additem", "Add item..."))
        {
            OnClicked = (_, _) => { OpenItemPicker(slotFilter: null); return true; }
        };

        var colHeaderFrame = new GUIFrame(
            new RectTransform(new Vector2(1.0f, 0.045f), rightCol.RectTransform),
            style: null);

        var colHeaderRow = new GUILayoutGroup(
            new RectTransform(new Vector2(0.98f, 1.0f), colHeaderFrame.RectTransform, Anchor.Center),
            isHorizontal: true,
            childAnchor: Anchor.CenterLeft)
        {
            RelativeSpacing = 0.015f
        };

        new GUIFrame(
            new RectTransform(new Vector2(0.90f, 0.90f), colHeaderRow.RectTransform, scaleBasis: ScaleBasis.BothHeight),
            style: null);

        new GUITextBlock(
            new RectTransform(new Vector2(0.40f, 1.0f), colHeaderRow.RectTransform),
            Localization.Get("improvedbots.loadout.editor.col.item", "Item"),
            font: GUIStyle.SmallFont,
            textColor: Color.LightGray,
            textAlignment: Alignment.CenterLeft);

        new GUITextBlock(
            new RectTransform(new Vector2(0.24f, 1.0f), colHeaderRow.RectTransform),
            Localization.Get("improvedbots.loadout.editor.col.status", "Status"),
            font: GUIStyle.SmallFont,
            textColor: Color.LightGray,
            textAlignment: Alignment.CenterLeft);

        _itemsList = new GUIListBox(new RectTransform(new Vector2(1.0f, 0.49f), rightCol.RectTransform));
    }

    private static void BuildFooter(GUILayoutGroup parent)
    {
        var footer = new GUILayoutGroup(
            new RectTransform(new Vector2(1.0f, 0.08f), parent.RectTransform),
            isHorizontal: true,
            childAnchor: Anchor.CenterRight)
        {
            RelativeSpacing = 0.02f
        };

        new GUIButton(
            new RectTransform(new Vector2(0.18f, 0.9f), footer.RectTransform),
            Localization.Get("improvedbots.loadout.editor.close", "Close"))
        {
            OnClicked = (_, _) =>
            {
                Close();
                return true;
            }
        };

        new GUIButton(
            new RectTransform(new Vector2(0.18f, 0.9f), footer.RectTransform),
            Localization.Get("improvedbots.loadout.editor.save", "Save"))
        {
            OnClicked = (_, _) =>
            {
                CommitCurrentEdits();
                return true;
            }
        };
    }

    private static void OnRegistryChanged()
    {
        if (_window != null)
        {
            RefreshFromRegistry();
        }
    }

    private static void RefreshFromRegistry()
    {
        if (_presetList == null) { return; }

        var all = LoadoutRegistry.GetAll();
        _presetList.Content.ClearChildren();

        if (all.Count == 0)
        {
            _selectedId = null;
            _editingCopy = null;
            _editingBaselineXml = null;
            RecalculateLayoutTree(_presetList);
            RebuildRightPaneContents();
            return;
        }

        if (string.IsNullOrEmpty(_selectedId) ||
            all.All(l => !string.Equals(l.Id, _selectedId, StringComparison.OrdinalIgnoreCase)))
        {
            _selectedId = all[0].Id;
        }

        foreach (var preset in all)
        {
            var frame = new GUIFrame(
                new RectTransform(new Vector2(1.0f, 0.10f), _presetList.Content.RectTransform),
                style: "ListBoxElement")
            {
                UserData = preset
            };

            new GUITextBlock(
                new RectTransform(new Vector2(0.92f, 0.9f), frame.RectTransform, Anchor.Center),
                preset.Name,
                textAlignment: Alignment.CenterLeft)
            {
                CanBeFocused = false
            };

            if (string.Equals(preset.Id, _selectedId, StringComparison.OrdinalIgnoreCase))
            {
                _presetList.Select(preset, GUIListBox.Force.Yes);
            }
        }

        RecalculateLayoutTree(_presetList);

        if (_deleteButton != null)
        {
            _deleteButton.Enabled = all.Count > 1;
        }

        var selected = all.FirstOrDefault(l => string.Equals(l.Id, _selectedId, StringComparison.OrdinalIgnoreCase)) ?? all[0];
        string selectedXml = LoadoutXmlSerializer.ToXml(selected).ToString(SaveOptions.DisableFormatting);
        if (_editingCopy != null &&
            string.Equals(_editingCopy.Id, selected.Id, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(selectedXml, _editingBaselineXml, StringComparison.Ordinal))
        {
            // Keep unsaved in-progress edits when unrelated registry events fire.
            return;
        }

        _editingCopy = selected.Clone();
        _editingBaselineXml = selectedXml;
        RebuildRightPaneContents();
    }

    private static void SelectLoadout(string id)
    {
        if (string.Equals(_selectedId, id, StringComparison.OrdinalIgnoreCase) && _editingCopy != null)
        {
            return;
        }

        _selectedId = id;
        var found = LoadoutRegistry.GetById(id);
        _editingCopy = found?.Clone();
        _editingBaselineXml = found != null
            ? LoadoutXmlSerializer.ToXml(found).ToString(SaveOptions.DisableFormatting)
            : null;
        RebuildRightPaneContents();
    }

    private static void RebuildRightPaneContents()
    {
        if (_deleteButton != null)
        {
            _deleteButton.Enabled = LoadoutRegistry.GetAll().Count > 1;
        }
        if (_nameBox != null)
        {
            _nameBox.Text = _editingCopy?.Name ?? string.Empty;
            _nameBox.Enabled = true;
        }

        RebuildWearableSlots();
        RebuildItemsList();
    }

    private static void RebuildWearableSlots()
    {
        if (_slotsContainer == null) { return; }
        _slotsContainer.ClearChildren();

        for (int i = 0; i < LoadoutSlots.DisplayOrder.Length; i++)
        {
            LoadoutSlot slot = LoadoutSlots.DisplayOrder[i];
            string? prefabId = _editingCopy?.GetSlot(slot);
            ItemPrefab? prefab = !string.IsNullOrEmpty(prefabId) && ItemPrefab.Prefabs.TryGet(prefabId.ToIdentifier(), out var p)
                ? p
                : null;

            var card = new GUIFrame(
                new RectTransform(new Vector2(0.19f, 1.0f), _slotsContainer.RectTransform),
                style: "InnerFrame");

            var inner = new GUILayoutGroup(
                new RectTransform(new Vector2(0.92f, 0.92f), card.RectTransform, Anchor.Center))
            {
                Stretch = true,
                RelativeSpacing = 0.08f
            };

            var headerRow = new GUILayoutGroup(
                new RectTransform(new Vector2(1.0f, 0.30f), inner.RectTransform),
                isHorizontal: true,
                childAnchor: Anchor.CenterLeft);

            new GUITextBlock(
                new RectTransform(new Vector2(0.78f, 1.0f), headerRow.RectTransform),
                ToolBox.LimitString(GetSlotDisplayName(slot), GUIStyle.SmallFont, 92),
                font: GUIStyle.SmallFont,
                textAlignment: Alignment.CenterLeft);

            if (!string.IsNullOrEmpty(prefabId))
            {
                new GUIButton(
                    new RectTransform(new Vector2(0.22f, 1.0f), headerRow.RectTransform),
                    "×")
                {
                    ToolTip = Localization.Get("improvedbots.loadout.editor.clear", "Clear"),
                    OnClicked = (_, _) =>
                    {
                        _editingCopy?.SetSlot(slot, prefabId: null);
                        RebuildWearableSlots();
                        if (slot == LoadoutSlot.Backpack)
                        {
                            RefreshItemRowStatuses();
                        }
                        return true;
                    }
                };
            }

            var pickBtn = new GUIButton(
                new RectTransform(new Vector2(1.0f, 0.38f), inner.RectTransform))
            {
                OnClicked = (_, _) =>
                {
                    if (_editingCopy != null)
                    {
                        OpenItemPicker(slot);
                    }
                    return true;
                }
            };

            Sprite? icon = prefab?.InventoryIcon ?? prefab?.Sprite;
            if (icon != null)
            {
                Color iconColor = prefab?.InventoryIconColor ?? Color.White;
                new GUIImage(
                    new RectTransform(new Vector2(0.85f, 0.85f), pickBtn.RectTransform, Anchor.Center),
                    icon,
                    scaleToFit: true)
                {
                    CanBeFocused = false,
                    Color = iconColor,
                    HoverColor = iconColor,
                    PressedColor = iconColor,
                    SelectedColor = iconColor
                };
            }
            else if (string.IsNullOrEmpty(prefabId))
            {
                new GUITextBlock(
                    new RectTransform(new Vector2(1.0f, 1.0f), pickBtn.RectTransform, Anchor.Center),
                    Localization.Get("improvedbots.loadout.editor.empty", "Empty"),
                    font: GUIStyle.SmallFont,
                    textAlignment: Alignment.Center,
                    textColor: Color.Gray)
                {
                    CanBeFocused = false
                };
            }

            string itemLabel = prefab != null
                ? ToolBox.LimitString(prefab.Name.Value, GUIStyle.SmallFont, 110).Value
                : (!string.IsNullOrEmpty(prefabId) ? ToolBox.LimitString(prefabId, GUIStyle.SmallFont, 110).Value : string.Empty);

            new GUITextBlock(
                new RectTransform(new Vector2(1.0f, 0.24f), inner.RectTransform),
                itemLabel,
                font: GUIStyle.SmallFont,
                textAlignment: Alignment.TopCenter,
                textColor: prefab != null ? GUIStyle.TextColorNormal : Color.Gray)
            {
                Padding = new Vector4(0, 4, 0, 0),
                CanBeFocused = false
            };
        }

        RecalculateLayoutTree(_slotsContainer);
    }

    private static void RebuildItemsList()
    {
        if (_itemsList == null) { return; }
        _itemsList.Content.ClearChildren();
        _itemStatusBlocks.Clear();

        if (_editingCopy == null) { return; }

        for (int i = 0; i < _editingCopy.Items.Count; i++)
        {
            var entry = _editingCopy.Items[i];
            int index = i;

            ItemPrefab? prefab = ItemPrefab.Prefabs.TryGet(entry.PrefabId.ToIdentifier(), out var p) ? p : null;

            var rowFrame = new GUIFrame(
                new RectTransform(new Vector2(1.0f, 0.14f), _itemsList.Content.RectTransform),
                style: "ListBoxElement");

            var row = new GUILayoutGroup(
                new RectTransform(new Vector2(0.98f, 0.90f), rowFrame.RectTransform, Anchor.Center),
                isHorizontal: true,
                childAnchor: Anchor.CenterLeft)
            {
                RelativeSpacing = 0.015f
            };

            Sprite? icon = prefab?.InventoryIcon ?? prefab?.Sprite;
            if (icon != null)
            {
                Color iconColor = prefab?.InventoryIconColor ?? Color.White;
                new GUIImage(
                    new RectTransform(new Vector2(0.90f, 0.90f), row.RectTransform, scaleBasis: ScaleBasis.BothHeight),
                    icon,
                    scaleToFit: true)
                {
                    CanBeFocused = false,
                    Color = iconColor,
                    HoverColor = iconColor,
                    PressedColor = iconColor,
                    SelectedColor = iconColor
                };
            }

            new GUITextBlock(
                new RectTransform(new Vector2(0.40f, 1.0f), row.RectTransform),
                prefab != null ? prefab.Name.Value : entry.PrefabId,
                textAlignment: Alignment.CenterLeft);

            var statusText = new GUITextBlock(
                new RectTransform(new Vector2(0.24f, 1.0f), row.RectTransform),
                string.Empty,
                font: GUIStyle.SmallFont,
                textAlignment: Alignment.CenterLeft);
            _itemStatusBlocks.Add(statusText);

            // - / count / +
            var minusBtn = new GUIButton(
                new RectTransform(new Vector2(0.055f, 0.80f), row.RectTransform),
                "-");

            var countText = new GUITextBlock(
                new RectTransform(new Vector2(0.06f, 1.0f), row.RectTransform),
                entry.Count.ToString(CultureInfo.InvariantCulture),
                textAlignment: Alignment.Center);

            var plusBtn = new GUIButton(
                new RectTransform(new Vector2(0.055f, 0.80f), row.RectTransform),
                "+");

            minusBtn.OnClicked = (_, _) =>
            {
                if (entry.Count > 1)
                {
                    entry.Count--;
                    countText.Text = entry.Count.ToString(CultureInfo.InvariantCulture);
                    RefreshItemRowStatuses();
                }
                return true;
            };

            plusBtn.OnClicked = (_, _) =>
            {
                entry.Count = Math.Min(99, entry.Count + 1);
                countText.Text = entry.Count.ToString(CultureInfo.InvariantCulture);
                RefreshItemRowStatuses();
                return true;
            };

            new GUIButton(
                new RectTransform(new Vector2(0.06f, 0.80f), row.RectTransform),
                "×")
            {
                OnClicked = (_, _) =>
                {
                    if (index >= 0 && index < _editingCopy.Items.Count)
                    {
                        _editingCopy.Items.RemoveAt(index);
                        RebuildItemsList();
                    }
                    return true;
                }
            };
        }

        RefreshItemRowStatuses();
        RecalculateLayoutTree(_itemsList);
    }

    private static void RefreshItemRowStatuses()
    {
        if (_editingCopy == null) { return; }

        var conflicts = LoadoutResolver.GetItemConflicts(
            _editingCopy.Slots,
            _editingCopy.Items,
            LoadoutHelpers.IsNonPocketableTwoHanded,
            LoadoutHelpers.CanUseBagSlot);

        int count = Math.Min(conflicts.Length, _itemStatusBlocks.Count);
        for (int i = 0; i < count; i++)
        {
            var statusBlock = _itemStatusBlocks[i];
            switch (conflicts[i])
            {
                case LoadoutItemConflict.BackpackSlot:
                    statusBlock.Text = Localization.Get("improvedbots.loadout.editor.conflict.backpack", "Conflict: Backpack");
                    statusBlock.TextColor = GUIStyle.Red;
                    statusBlock.ToolTip = Localization.Get(
                        "improvedbots.loadout.editor.conflict.backpack.tooltip",
                        "Conflicts with the Backpack / Toolbelt slot. Excluded from bot loadout.");
                    break;
                case LoadoutItemConflict.MultipleTwoHandedWeapons:
                    statusBlock.Text = Localization.Get("improvedbots.loadout.editor.conflict.twohanded", "Conflict: 2H weapon");
                    statusBlock.TextColor = GUIStyle.Red;
                    statusBlock.ToolTip = Localization.Get(
                        "improvedbots.loadout.editor.conflict.twohanded.tooltip",
                        "Only one two-handed weapon can be carried. Extra two-handed weapons are excluded from bot loadout.");
                    break;
                default:
                    statusBlock.Text = string.Empty;
                    statusBlock.TextColor = GUIStyle.TextColorNormal;
                    statusBlock.ToolTip = string.Empty;
                    break;
            }
        }
    }

    private static void CommitCurrentEdits()
    {
        if (_editingCopy == null) { return; }
        string trimmedName = (_nameBox?.Text ?? _editingCopy.Name).Trim();
        _editingCopy.Name = string.IsNullOrEmpty(trimmedName) ? _editingCopy.Id : trimmedName;
        LoadoutNetworking.RequestUpsert(_editingCopy.Clone());
    }

    private static void CreateNewLoadout()
    {
        string defaultName = Localization.Get("improvedbots.loadout.editor.newname", "New Loadout");
        string newId = LoadoutRegistry.CreateUniqueId("loadout");
        var created = new Core.Loadout.Loadout(newId, defaultName);
        _selectedId = newId;
        LoadoutNetworking.RequestUpsert(created);
    }

    private static void DuplicateSelectedLoadout()
    {
        if (_editingCopy == null) { return; }
        string newName = $"{_editingCopy.Name} Copy";
        string newId = LoadoutRegistry.CreateUniqueId(newName);
        var dup = _editingCopy.Clone();
        dup.Id = newId;
        dup.Name = newName;
        _selectedId = newId;
        LoadoutNetworking.RequestUpsert(dup);
    }

    private static void DeleteSelectedLoadout()
    {
        if (_editingCopy == null) { return; }
        if (LoadoutRegistry.GetAll().Count <= 1) { return; }
        string idToDelete = _editingCopy.Id;
        _selectedId = null;
        LoadoutNetworking.RequestDelete(idToDelete);
    }

    private static void PromptResetDefaults()
    {
        CloseConfirm();
        var confirm = new GUIMessageBox(
            Localization.Get("improvedbots.loadout.editor.resetconfirm.title", "Reset Loadouts?"),
            Localization.Get("improvedbots.loadout.editor.resetconfirm.body", "Restore the five default loadouts? Custom presets will be replaced."),
            [
                TextManager.Get("yes").Fallback("Yes"),
                TextManager.Get("cancel").Fallback("Cancel")
            ])
        {
            DrawOnTop = true
        };

        confirm.Buttons[0].OnClicked = (_, _) =>
        {
            _selectedId = null;
            LoadoutNetworking.RequestResetDefaults();
            CloseConfirm();
            return true;
        };
        confirm.Buttons[1].OnClicked = (_, _) =>
        {
            CloseConfirm();
            return true;
        };
        _confirmModal = confirm;
    }

    private static void OpenItemPicker(LoadoutSlot? slotFilter)
    {
        ClosePicker();
        if (_editingCopy == null) { return; }

        InvSlotType requiredSlot = slotFilter?.ToInvSlotType() ?? InvSlotType.None;
        var candidates = ItemPrefab.Prefabs
            .Where(p => LoadoutHelpers.IsPickableNonIdCardPrefab(p) &&
                        (requiredSlot == InvSlotType.None ||
                         (LoadoutHelpers.GetPrefabAllowedSlots(p) & requiredSlot) != InvSlotType.None))
            .OrderBy(p => p.Name.Value, StringComparer.OrdinalIgnoreCase)
            .ToList();

        string title = slotFilter.HasValue
            ? GetSlotDisplayName(slotFilter.Value)
            : Localization.Get("improvedbots.loadout.editor.additem", "Add item...");

        var modal = new GUIMessageBox(
            title,
            string.Empty,
            [Localization.Get("improvedbots.loadout.editor.close", "Close")],
            relativeSize: new Vector2(0.55f, 0.68f),
            minSize: new Point(560, 440))
        {
            DrawOnTop = true
        };
        modal.Content.RelativeSpacing = 0.015f;

        modal.Buttons[0].OnClicked = (_, _) =>
        {
            ClosePicker();
            return true;
        };

        var searchBox = new GUITextBox(
            new RectTransform(new Vector2(1.0f, 0.08f), modal.Content.RectTransform),
            createClearButton: true)
        {
            ToolTip = Localization.Get("improvedbots.loadout.editor.search", "Search items...")
        };

        var resultsList = new GUIListBox(
            new RectTransform(new Vector2(1.0f, 0.88f), modal.Content.RectTransform));

        void PopulateResults(string query)
        {
            resultsList.Content.ClearChildren();
            string q = (query ?? string.Empty).Trim();

            var filtered = string.IsNullOrEmpty(q)
                ? candidates.Take(120)
                : candidates.Where(p =>
                    p.Name.Value.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                    p.Identifier.Value.Contains(q, StringComparison.OrdinalIgnoreCase))
                    .Take(120);

            foreach (var prefab in filtered)
            {
                var btn = new GUIButton(
                    new RectTransform(new Vector2(1.0f, 0.10f), resultsList.Content.RectTransform),
                    style: "ListBoxElement")
                {
                    OnClicked = (_, _) =>
                    {
                        if (_editingCopy != null)
                        {
                            if (slotFilter.HasValue)
                            {
                                _editingCopy.SetSlot(slotFilter.Value, prefab.Identifier.Value);
                                RebuildWearableSlots();
                                if (slotFilter.Value == LoadoutSlot.Backpack)
                                {
                                    RefreshItemRowStatuses();
                                }
                            }
                            else
                            {
                                PickGeneralItemForEdit(_editingCopy, prefab.Identifier.Value);
                                RebuildItemsList();
                            }
                        }
                        ClosePicker();
                        return true;
                    }
                };

                var row = new GUILayoutGroup(
                    new RectTransform(new Vector2(0.96f, 0.88f), btn.RectTransform, Anchor.Center),
                    isHorizontal: true,
                    childAnchor: Anchor.CenterLeft)
                {
                    CanBeFocused = false,
                    RelativeSpacing = 0.02f
                };

                Sprite? icon = prefab.InventoryIcon ?? prefab.Sprite;
                if (icon != null)
                {
                    Color iconColor = prefab.InventoryIconColor;
                    new GUIImage(
                        new RectTransform(new Vector2(0.90f, 0.90f), row.RectTransform, scaleBasis: ScaleBasis.BothHeight),
                        icon,
                        scaleToFit: true)
                    {
                        CanBeFocused = false,
                        Color = iconColor,
                        HoverColor = iconColor,
                        PressedColor = iconColor,
                        SelectedColor = iconColor
                    };
                }

                new GUITextBlock(
                    new RectTransform(new Vector2(0.58f, 1.0f), row.RectTransform),
                    prefab.Name.Value,
                    textAlignment: Alignment.CenterLeft)
                {
                    CanBeFocused = false
                };

                new GUITextBlock(
                    new RectTransform(new Vector2(0.28f, 1.0f), row.RectTransform),
                    prefab.Identifier.Value,
                    font: GUIStyle.SmallFont,
                    textColor: Color.Gray,
                    textAlignment: Alignment.CenterRight)
                {
                    CanBeFocused = false
                };
            }

            RecalculateLayoutTree(resultsList);
        }

        searchBox.OnTextChanged += (_, text) =>
        {
            PopulateResults(text);
            return true;
        };

        RecalculateLayoutTree(modal.Content);
        PopulateResults(string.Empty);
        _pickerModal = modal;
    }

    internal static void PickGeneralItemForEdit(Core.Loadout.Loadout copy, string prefabId)
    {
        copy.AddItemIfMissing(prefabId, 1);
    }

#if DEBUG
    /// <summary>Opens the editor if needed, creates a loadout, adds an item, and saves through the editor commit path.</summary>
    internal static string CreateLoadoutForTesting(string name, string itemPrefabId)
    {
        if (_window == null) { Open(); }
        string newId = LoadoutRegistry.CreateUniqueId(name);
        var created = new Core.Loadout.Loadout(newId, name);
        created.AddOrUpdateItem(itemPrefabId, 1);
        _selectedId = newId;
        _editingCopy = created;
        if (_nameBox != null) { _nameBox.Text = name; }
        CommitCurrentEdits();
        return newId;
    }

    /// <summary>Opens the editor if needed and deletes a loadout through the same path as the Delete button.</summary>
    internal static void DeleteLoadoutForTesting(string loadoutId)
    {
        if (_window == null) { Open(); }
        SelectLoadout(loadoutId);
        DeleteSelectedLoadout();
    }
#endif

    private static void ClosePicker()
    {
        _pickerModal?.Close();
        _pickerModal = null;
    }

    private static void CloseConfirm()
    {
        _confirmModal?.Close();
        _confirmModal = null;
    }

    private static void RecalculateLayoutTree(GUIComponent root)
    {
        if (root is GUILayoutGroup layoutGroup)
        {
            layoutGroup.Recalculate();
        }
        else if (root is GUIListBox listBox)
        {
            listBox.UpdateScrollBarSize();
            listBox.UpdateDimensions();
            listBox.RecalculateChildren();
        }

        foreach (var child in root.Children)
        {
            RecalculateLayoutTree(child);
        }
    }

    private static string GetSlotDisplayName(LoadoutSlot slot) => slot switch
    {
        LoadoutSlot.Headgear => Localization.Get("improvedbots.loadout.slot.headgear", "Headgear"),
        LoadoutSlot.Outer => Localization.Get("improvedbots.loadout.slot.outer", "Outer Clothing"),
        LoadoutSlot.Inner => Localization.Get("improvedbots.loadout.slot.inner", "Inner Clothing"),
        LoadoutSlot.Headset => Localization.Get("improvedbots.loadout.slot.headset", "Headset"),
        LoadoutSlot.Backpack => Localization.Get("improvedbots.loadout.slot.backpack", "Backpack / Toolbelt"),
        _ => slot.ToString()
    };
}