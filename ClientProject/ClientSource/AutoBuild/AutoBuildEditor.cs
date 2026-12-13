using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ImprovedBots.AutoBuild;
using ImprovedBots.Core.AutoBuild;
using Barotrauma;
using Microsoft.Xna.Framework;

namespace ImprovedBots.Client.AutoBuild;

/// <summary>
/// Modal UI window for configuring the sub-wide Auto-build priority list,
/// global enabled/paused state, quality threshold, and named presets.
/// </summary>
internal static class AutoBuildEditor
{
    private static GUIMessageBox? _window;
    private static GUIMessageBox? _pickerModal;
    private static GUIMessageBox? _savePresetModal;

    private static GUIButton? _enabledButton;
    private static GUITextBlock? _thresholdText;
    private static GUIDropDown? _presetDropdown;
    private static GUIButton? _loadPresetButton;
    private static GUIButton? _deletePresetButton;
    private static GUILayoutGroup? _headerRow;
    private static GUIListBox? _entriesList;

    private static AutoBuildConfig _config = new();
    private static string? _selectedPresetId;
    private static bool _escapeHookRegistered;

    public static bool IsOpen => _window != null;

    public static void Open()
    {
        if (!BotPermissions.CanLocalClientManageBots()) { return; }

        if (_window != null)
        {
            RefreshAll();
            return;
        }

        _window = new GUIMessageBox(
            Localization.Get("improvedbots.autobuild.editor.title", "Auto-Build"),
            string.Empty,
            Array.Empty<LocalizedString>(),
            relativeSize: new Vector2(0.84f, 0.80f),
            minSize: new Point(920, 560));

        _window.Content.RelativeSpacing = 0.012f;

        BuildTopBar(_window.Content);
        BuildPresetsBar(_window.Content);
        BuildColumnHeaders(_window.Content);

        _entriesList = new GUIListBox(new RectTransform(new Vector2(1.0f, 0.68f), _window.Content.RectTransform));

        BuildFooter(_window.Content);

        AutoBuildRegistry.ConfigChanged += OnConfigChanged;
        AutoBuildRegistry.PresetsChanged += OnPresetsChanged;
        AutoBuildNetworking.StatusUpdated += OnStatusUpdated;
        AutoBuildVanillaPatches.ClientDisconnected += Close;

        if (!_escapeHookRegistered)
        {
            _escapeHookRegistered = true;
            Plugin.HookService.RegisterHook<PluginHandleEscapeKeyDelegate>(OnEscapeKey);
            Plugin.HookService.RegisterHook<PluginRoundEndedDelegate>(OnRoundEnded);
        }

        RefreshAll();
    }

    public static void Close()
    {
        ClosePicker();
        CloseSavePresetModal();

        if (_window != null)
        {
            _window.Close();
            _window = null;
        }

        AutoBuildRegistry.ConfigChanged -= OnConfigChanged;
        AutoBuildRegistry.PresetsChanged -= OnPresetsChanged;
        AutoBuildNetworking.StatusUpdated -= OnStatusUpdated;
        AutoBuildVanillaPatches.ClientDisconnected -= Close;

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

        _enabledButton = null;
        _thresholdText = null;
        _presetDropdown = null;
        _loadPresetButton = null;
        _deletePresetButton = null;
        _headerRow = null;
        _entriesList = null;
    }

    private static void OnRoundEnded(GameSession _) => Close();
    private static void OnConfigChanged() => RefreshAll();
    private static void OnPresetsChanged() => RefreshPresetsDropdown();
    private static void OnStatusUpdated() => RebuildEntriesList();

    private static bool OnEscapeKey()
    {
        if (_savePresetModal != null)
        {
            CloseSavePresetModal();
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

    private static void BuildTopBar(GUILayoutGroup parent)
    {
        var bar = new GUILayoutGroup(
            new RectTransform(new Vector2(1.0f, 0.065f), parent.RectTransform),
            isHorizontal: true,
            childAnchor: Anchor.CenterLeft)
        {
            Stretch = true,
            RelativeSpacing = 0.015f
        };

        _enabledButton = new GUIButton(
            new RectTransform(new Vector2(0.18f, 1.0f), bar.RectTransform),
            string.Empty)
        {
            OnClicked = (_, _) =>
            {
                _config.Enabled = !_config.Enabled;
                CommitConfig();
                return true;
            }
        };

        new GUITextBlock(
            new RectTransform(new Vector2(0.24f, 1.0f), bar.RectTransform),
            Localization.Get("improvedbots.autobuild.editor.threshold", "Quality upgrade threshold:"),
            textAlignment: Alignment.CenterRight)
        {
            ToolTip = Localization.Get(
                "improvedbots.autobuild.editor.threshold.tooltip",
                "Minimum probability (%) that the best builder bot crafts an item of strictly higher quality than an existing item in storage before attempting an upgrade.")
        };

        new GUIButton(
            new RectTransform(new Vector2(0.045f, 0.90f), bar.RectTransform),
            "-")
        {
            OnClicked = (_, _) =>
            {
                _config.QualityThresholdPercent = Math.Clamp(_config.QualityThresholdPercent - 5, 1, 100);
                CommitConfig();
                return true;
            }
        };

        _thresholdText = new GUITextBlock(
            new RectTransform(new Vector2(0.08f, 1.0f), bar.RectTransform),
            "50%",
            textAlignment: Alignment.Center);

        new GUIButton(
            new RectTransform(new Vector2(0.045f, 0.90f), bar.RectTransform),
            "+")
        {
            OnClicked = (_, _) =>
            {
                _config.QualityThresholdPercent = Math.Clamp(_config.QualityThresholdPercent + 5, 1, 100);
                CommitConfig();
                return true;
            }
        };

        new GUIFrame(new RectTransform(new Vector2(0.14f, 1.0f), bar.RectTransform), style: null);

        new GUIButton(
            new RectTransform(new Vector2(0.20f, 1.0f), bar.RectTransform),
            Localization.Get("improvedbots.autobuild.editor.additem", "Add item..."))
        {
            OnClicked = (_, _) =>
            {
                OpenItemPicker();
                return true;
            }
        };
    }

    private static void BuildPresetsBar(GUILayoutGroup parent)
    {
        var bar = new GUILayoutGroup(
            new RectTransform(new Vector2(1.0f, 0.065f), parent.RectTransform),
            isHorizontal: true,
            childAnchor: Anchor.CenterLeft)
        {
            Stretch = true,
            RelativeSpacing = 0.012f
        };

        new GUITextBlock(
            new RectTransform(new Vector2(0.10f, 1.0f), bar.RectTransform),
            Localization.Get("improvedbots.autobuild.editor.presets", "Presets:"),
            textAlignment: Alignment.CenterLeft);

        _presetDropdown = new GUIDropDown(
            new RectTransform(new Vector2(0.36f, 1.0f), bar.RectTransform));
        _presetDropdown.OnSelected = (_, data) =>
        {
            _selectedPresetId = data as string;
            UpdatePresetButtons();
            return true;
        };

        _loadPresetButton = new GUIButton(
            new RectTransform(new Vector2(0.14f, 1.0f), bar.RectTransform),
            Localization.Get("improvedbots.autobuild.editor.loadpreset", "Load"))
        {
            OnClicked = (_, _) =>
            {
                if (!string.IsNullOrWhiteSpace(_selectedPresetId))
                {
                    AutoBuildNetworking.RequestLoadPreset(_selectedPresetId);
                }
                return true;
            }
        };

        new GUIButton(
            new RectTransform(new Vector2(0.16f, 1.0f), bar.RectTransform),
            Localization.Get("improvedbots.autobuild.editor.savepreset", "Save As..."))
        {
            OnClicked = (_, _) =>
            {
                OpenSavePresetModal();
                return true;
            }
        };

        _deletePresetButton = new GUIButton(
            new RectTransform(new Vector2(0.14f, 1.0f), bar.RectTransform),
            Localization.Get("improvedbots.autobuild.editor.deletepreset", "Delete"))
        {
            OnClicked = (_, _) =>
            {
                if (!string.IsNullOrWhiteSpace(_selectedPresetId))
                {
                    AutoBuildNetworking.RequestDeletePreset(_selectedPresetId);
                    _selectedPresetId = null;
                }
                return true;
            }
        };
    }

    private const int ColumnGapPx = 6;
    private const int ActionBtnWidthPx = 26;
    private const int ActionBtnHeightPx = 24;
    private const int ActionGroupGapPx = 3;
    private const int ActionsColumnWidthPx = (ActionBtnWidthPx * 3) + (ActionGroupGapPx * 2); // 84px

    private const int StepperBtnWidthPx = 24;
    private const int StepperBtnHeightPx = 24;
    private const int StepperGapPx = 3;
    private const int StepperValueWidthPx = 36;
    private const int StepperColumnWidthPx = (StepperBtnWidthPx * 2) + StepperValueWidthPx + (StepperGapPx * 2); // 90px

    private const int JobIconSizePx = 20;
    private const int JobIconPadPx = 6;
    private static readonly object JobIconUserData = new();

    private readonly record struct ColumnLayout(
        float TotalRowPx,
        float Actions,
        float Item,
        float Counts,
        float Min,
        float Max,
        float Eq,
        float Quality,
        float BestBot,
        float Status);

    private readonly record struct CrewBotOption(
        string Name,
        int CharacterKey,
        Sprite? JobIcon,
        Color JobColor);

    private readonly record struct BotDropdownData(
        int? CharacterKey,
        string Name,
        Sprite? JobIcon,
        Color JobColor);

    private readonly record struct RowDisplayData(
        int Index,
        AutoBuildEntry Entry,
        ItemPrefab? Prefab,
        AutoBuildHelpers.PrefabCapabilities Caps,
        AutoBuildEntryStatusSnapshot? Status,
        string ItemName,
        bool HasBatchWarning,
        int BatchAmount,
        string CountsText,
        string BotText,
        string StatusText,
        Color StatusColor);

    private static void BuildColumnHeaders(GUILayoutGroup parent)
    {
        _headerRow = new GUILayoutGroup(
            new RectTransform(new Vector2(0.98f, 0.045f), parent.RectTransform),
            isHorizontal: true,
            childAnchor: Anchor.CenterLeft)
        {
            Stretch = false,
            AbsoluteSpacing = ColumnGapPx
        };

        RebuildColumnHeaders(ComputeColumnLayout(Array.Empty<RowDisplayData>()));
    }

    private static void RebuildColumnHeaders(ColumnLayout layout)
    {
        if (_headerRow == null) { return; }
        _headerRow.ClearChildren();

        AddHeader(_headerRow, layout.Actions / layout.TotalRowPx, string.Empty, Alignment.Center);
        AddHeader(_headerRow, layout.Item / layout.TotalRowPx, Localization.Get("improvedbots.autobuild.col.item", "Item"), Alignment.CenterLeft);
        AddHeader(_headerRow, layout.Counts / layout.TotalRowPx, Localization.Get("improvedbots.autobuild.col.counts", "Sub / Eq"), Alignment.Center);
        AddHeader(_headerRow, layout.Min / layout.TotalRowPx, Localization.Get("improvedbots.autobuild.col.min", "Min"), Alignment.Center);
        AddHeader(_headerRow, layout.Max / layout.TotalRowPx, Localization.Get("improvedbots.autobuild.col.max", "Max"), Alignment.Center);
        AddHeader(_headerRow, layout.Eq / layout.TotalRowPx, Localization.Get("improvedbots.autobuild.col.equipped", "Eq"), Alignment.Center);
        AddHeader(_headerRow, layout.Quality / layout.TotalRowPx, Localization.Get("improvedbots.autobuild.col.quality", "Q+"), Alignment.Center);
        AddHeader(_headerRow, layout.BestBot / layout.TotalRowPx, Localization.Get("improvedbots.autobuild.col.bot", "Bot"), Alignment.CenterLeft);
        AddHeader(_headerRow, layout.Status / layout.TotalRowPx, Localization.Get("improvedbots.autobuild.col.status", "Status"), Alignment.CenterLeft);
    }

    private static ColumnLayout ComputeColumnLayout(IReadOnlyList<RowDisplayData> rows)
    {
        int measuredContainerWidth = _entriesList?.Content.Rect.Width ?? 0;
        if (measuredContainerWidth < 100)
        {
            measuredContainerWidth = Math.Max(820, (_window?.Content.Rect.Width ?? 940) - 32);
        }

        float totalRowPx = Math.Max(780f, (measuredContainerWidth - 20) * 0.98f);
        const float totalGapsPx = ColumnGapPx * 8f;

        float eqHeaderW = MeasureSmallTextWidth(Localization.Get("improvedbots.autobuild.col.equipped", "Eq"));
        float qHeaderW = MeasureSmallTextWidth(Localization.Get("improvedbots.autobuild.col.quality", "Q+"));
        float eqW = Math.Max(38f, eqHeaderW + 12f);
        float qW = Math.Max(38f, qHeaderW + 12f);

        float countsW = Math.Max(64f, MeasureSmallTextWidth(Localization.Get("improvedbots.autobuild.col.counts", "Sub / Eq")) + 12f);
        float itemDesired = Math.Max(140f, MeasureSmallTextWidth(Localization.Get("improvedbots.autobuild.col.item", "Item")) + 16f);
        float botDesired = Math.Max(95f, MeasureSmallTextWidth(Localization.Get("improvedbots.autobuild.col.bot", "Bot")) + 16f);
        float statusDesired = Math.Max(110f, MeasureSmallTextWidth(Localization.Get("improvedbots.autobuild.col.status", "Status")) + 16f);

        for (int i = 0; i < rows.Count; i++)
        {
            var r = rows[i];
            countsW = Math.Max(countsW, MeasureSmallTextWidth(r.CountsText) + 14f);
            itemDesired = Math.Max(itemDesired, MeasureSmallTextWidth(r.ItemName) + 40f);
            botDesired = Math.Max(botDesired, MeasureSmallTextWidth(r.BotText) + 16f);
            statusDesired = Math.Max(statusDesired, MeasureSmallTextWidth(r.StatusText) + 16f);
        }

        countsW = Math.Clamp(countsW, 64f, 96f);

        float fixedAndCounts = ActionsColumnWidthPx + countsW + StepperColumnWidthPx + StepperColumnWidthPx + eqW + qW + totalGapsPx;
        float flexAvailable = Math.Max(340f, totalRowPx - fixedAndCounts);

        const float minItem = 140f;
        const float minBot = 90f;
        const float minStatus = 110f;
        float minSum = minItem + minBot + minStatus;

        float itemW, botW, statusW;
        if (flexAvailable <= minSum)
        {
            float scale = flexAvailable / minSum;
            itemW = minItem * scale;
            botW = minBot * scale;
            statusW = minStatus * scale;
        }
        else
        {
            float desiredSum = itemDesired + botDesired + statusDesired;
            if (desiredSum <= flexAvailable)
            {
                float extra = flexAvailable - desiredSum;
                itemW = itemDesired + extra * 0.45f;
                botW = botDesired + extra * 0.25f;
                statusW = statusDesired + extra * 0.30f;
            }
            else
            {
                float extra = flexAvailable - minSum;
                float overItem = Math.Max(0f, itemDesired - minItem);
                float overBot = Math.Max(0f, botDesired - minBot);
                float overStatus = Math.Max(0f, statusDesired - minStatus);
                float overSum = Math.Max(1f, overItem + overBot + overStatus);
                itemW = minItem + extra * (overItem / overSum);
                botW = minBot + extra * (overBot / overSum);
                statusW = minStatus + extra * (overStatus / overSum);
            }
        }

        return new ColumnLayout(
            TotalRowPx: totalRowPx,
            Actions: ActionsColumnWidthPx,
            Item: itemW,
            Counts: countsW,
            Min: StepperColumnWidthPx,
            Max: StepperColumnWidthPx,
            Eq: eqW,
            Quality: qW,
            BestBot: botW,
            Status: statusW);
    }

    private static float MeasureSmallTextWidth(string? text)
    {
        if (string.IsNullOrEmpty(text)) { return 0f; }
        return GUIStyle.SmallFont.MeasureString(text).X;
    }

    private static void AddHeader(GUILayoutGroup parent, float width, string text, Alignment align)
    {
        new GUITextBlock(
            new RectTransform(new Vector2(width, 1.0f), parent.RectTransform),
            text,
            font: GUIStyle.SmallFont,
            textColor: Color.LightGray,
            textAlignment: align);
    }

    private static void BuildFooter(GUILayoutGroup parent)
    {
        var footer = new GUILayoutGroup(
            new RectTransform(new Vector2(1.0f, 0.07f), parent.RectTransform),
            isHorizontal: true,
            childAnchor: Anchor.CenterRight)
        {
            Stretch = false,
            RelativeSpacing = 0.02f
        };

        new GUIButton(
            new RectTransform(new Vector2(0.18f, 1.0f), footer.RectTransform),
            Localization.Get("improvedbots.autobuild.editor.close", "Close"))
        {
            OnClicked = (_, _) =>
            {
                Close();
                return true;
            }
        };
    }

    private static void RefreshAll()
    {
        if (_window == null) { return; }

        _config = AutoBuildRegistry.GetConfig();

        if (_enabledButton != null)
        {
            _enabledButton.Text = _config.Enabled
                ? Localization.Get("improvedbots.autobuild.editor.enabled", "Status: Enabled")
                : Localization.Get("improvedbots.autobuild.editor.paused", "Status: Paused");
            _enabledButton.Color = _config.Enabled ? new Color(110, 210, 120, 255) : new Color(220, 170, 90, 255);
        }

        if (_thresholdText != null)
        {
            _thresholdText.Text = $"{_config.QualityThresholdPercent}%";
        }

        RefreshPresetsDropdown();
        RebuildEntriesList();
    }

    private static void RefreshPresetsDropdown()
    {
        if (_presetDropdown == null) { return; }
        _presetDropdown.ClearChildren();

        var presets = AutoBuildRegistry.GetPresets();
        int selectedIndex = -1;
        for (int i = 0; i < presets.Count; i++)
        {
            var p = presets[i];
            _presetDropdown.AddItem(p.Name, p.Id);
            if (string.Equals(p.Id, _selectedPresetId, StringComparison.OrdinalIgnoreCase))
            {
                selectedIndex = i;
            }
        }

        if (presets.Count == 0)
        {
            _presetDropdown.AddItem(Localization.Get("improvedbots.autobuild.editor.nopresets", "(No saved presets)"), null);
            _presetDropdown.Select(0);
            _selectedPresetId = null;
        }
        else if (selectedIndex >= 0)
        {
            _presetDropdown.Select(selectedIndex);
        }
        else
        {
            _presetDropdown.Select(0);
            _selectedPresetId = presets[0].Id;
        }

        UpdatePresetButtons();
    }

    private static void UpdatePresetButtons()
    {
        bool hasSelection = !string.IsNullOrWhiteSpace(_selectedPresetId);
        if (_loadPresetButton != null) { _loadPresetButton.Enabled = hasSelection; }
        if (_deletePresetButton != null) { _deletePresetButton.Enabled = hasSelection; }
    }

    private static void RebuildEntriesList()
    {
        if (_entriesList == null) { return; }
        _entriesList.Content.ClearChildren();

        if (_config.Entries.Count == 0)
        {
            RebuildColumnHeaders(ComputeColumnLayout(Array.Empty<RowDisplayData>()));
            new GUITextBlock(
                new RectTransform(new Vector2(1.0f, 0.14f), _entriesList.Content.RectTransform),
                Localization.Get("improvedbots.autobuild.editor.empty", "No items configured. Click 'Add item...' to begin."),
                textColor: Color.Gray,
                textAlignment: Alignment.Center);
            return;
        }

        var statuses = AutoBuildNetworking.GetLatestStatuses();
        var statusByPrefab = new Dictionary<string, AutoBuildEntryStatusSnapshot>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < statuses.Count; i++)
        {
            statusByPrefab[statuses[i].PrefabId] = statuses[i];
        }

        var crewOptions = CollectCrewBotOptions();
        var rows = new List<RowDisplayData>(_config.Entries.Count);
        for (int i = 0; i < _config.Entries.Count; i++)
        {
            var entry = _config.Entries[i];
            ItemPrefab.Prefabs.TryGet(entry.PrefabId.ToIdentifier(), out var prefab);
            var caps = AutoBuildHelpers.GetPrefabCapabilities(prefab);
            statusByPrefab.TryGetValue(entry.PrefabId, out var status);

            int batch = status?.BatchAmount ?? caps.DefaultBatchAmount;
            string itemName = prefab?.Name.Value ?? entry.PrefabId;
            if (batch > 1) { itemName = $"{itemName} (×{batch})"; }
            bool hasBatchWarning = batch > 1 && entry.MaxCount.HasValue && entry.MaxCount.Value < entry.MinCount + batch - 1;
            string countsText = status != null ? $"{status.StorageCount} / {status.EquippedCount}" : "- / -";
            string botText = FormatPreferredBotLabel(entry, crewOptions);
            var (statusText, statusColor) = FormatStatus(status, _config.Enabled);

            rows.Add(new RowDisplayData(
                Index: i,
                Entry: entry,
                Prefab: prefab,
                Caps: caps,
                Status: status,
                ItemName: itemName,
                HasBatchWarning: hasBatchWarning,
                BatchAmount: batch,
                CountsText: countsText,
                BotText: botText,
                StatusText: statusText,
                StatusColor: statusColor));
        }

        var layout = ComputeColumnLayout(rows);
        RebuildColumnHeaders(layout);

        for (int i = 0; i < rows.Count; i++)
        {
            var rowData = rows[i];
            int index = rowData.Index;
            var entry = rowData.Entry;
            var prefab = rowData.Prefab;
            var caps = rowData.Caps;
            var status = rowData.Status;

            var rowFrame = new GUIFrame(
                new RectTransform(new Vector2(1.0f, 0.11f), _entriesList.Content.RectTransform),
                style: "ListBoxElement")
            {
                CanBeFocused = false
            };

            var row = new GUILayoutGroup(
                new RectTransform(new Vector2(0.98f, 0.88f), rowFrame.RectTransform, Anchor.Center),
                isHorizontal: true,
                childAnchor: Anchor.CenterLeft)
            {
                Stretch = false,
                AbsoluteSpacing = ColumnGapPx
            };

            // Priority up/down/remove
            var prioGroup = new GUILayoutGroup(
                new RectTransform(new Vector2(layout.Actions / layout.TotalRowPx, 1.0f), row.RectTransform),
                isHorizontal: true,
                childAnchor: Anchor.CenterLeft)
            {
                Stretch = false,
                AbsoluteSpacing = ActionGroupGapPx
            };

            CreateInlineButton(prioGroup.RectTransform, "^", ActionBtnWidthPx, ActionBtnHeightPx,
                enabled: index > 0, tooltip: null,
                onClick: () =>
                {
                    if (_config.MoveEntry(index, index - 1)) { CommitConfig(); }
                });
            CreateInlineButton(prioGroup.RectTransform, "v", ActionBtnWidthPx, ActionBtnHeightPx,
                enabled: index < _config.Entries.Count - 1, tooltip: null,
                onClick: () =>
                {
                    if (_config.MoveEntry(index, index + 1)) { CommitConfig(); }
                });
            CreateInlineButton(prioGroup.RectTransform, "X", ActionBtnWidthPx, ActionBtnHeightPx,
                enabled: true, tooltip: null,
                onClick: () =>
                {
                    _config.RemoveEntry(entry.PrefabId);
                    CommitConfig();
                });

            // Item icon + name (+ batch badge)
            var itemGroup = new GUILayoutGroup(
                new RectTransform(new Vector2(layout.Item / layout.TotalRowPx, 1.0f), row.RectTransform),
                isHorizontal: true,
                childAnchor: Anchor.CenterLeft)
            {
                Stretch = true,
                RelativeSpacing = 0.03f
            };

            Sprite? icon = prefab?.InventoryIcon ?? prefab?.Sprite;
            if (icon != null)
            {
                new GUIImage(
                    new RectTransform(new Vector2(0.85f, 0.85f), itemGroup.RectTransform, scaleBasis: ScaleBasis.BothHeight),
                    icon,
                    scaleToFit: true)
                {
                    Color = prefab!.InventoryIconColor
                };
            }

            var nameBlock = new GUITextBlock(
                new RectTransform(new Vector2(0.76f, 1.0f), itemGroup.RectTransform),
                rowData.ItemName,
                font: GUIStyle.SmallFont,
                textAlignment: Alignment.CenterLeft);

            if (rowData.HasBatchWarning)
            {
                nameBlock.ToolTip = Localization.GetFormatted(
                    "improvedbots.autobuild.tooltip.batchwarning",
                    ("[batch]", rowData.BatchAmount.ToString(CultureInfo.InvariantCulture))).Value;
                nameBlock.TextColor = Color.Orange;
            }

            // Live counts (Storage / Equipped)
            new GUITextBlock(
                new RectTransform(new Vector2(layout.Counts / layout.TotalRowPx, 1.0f), row.RectTransform),
                rowData.CountsText,
                font: GUIStyle.SmallFont,
                textAlignment: Alignment.Center);

            // Min stepper
            BuildStepper(
                row,
                width: layout.Min / layout.TotalRowPx,
                valueText: entry.MinCount.ToString(CultureInfo.InvariantCulture),
                enabled: caps.IsCraftable,
                tooltip: caps.IsCraftable ? null : Localization.Get("improvedbots.autobuild.tooltip.notcraftable", "This item cannot be crafted (deconstruct-only)."),
                onMinus: () =>
                {
                    if (entry.MinCount > 0)
                    {
                        entry.MinCount--;
                        CommitConfig();
                    }
                },
                onPlus: () =>
                {
                    entry.MinCount = Math.Min(999, entry.MinCount + 1);
                    entry.Normalize(caps.IsCraftable, caps.SupportsQuality && caps.CanNormalDeconstruct);
                    CommitConfig();
                });

            // Max stepper
            string maxLabel = entry.MaxCount.HasValue
                ? entry.MaxCount.Value.ToString(CultureInfo.InvariantCulture)
                : Localization.Get("improvedbots.autobuild.editor.unlimited", "∞");
            BuildStepper(
                row,
                width: layout.Max / layout.TotalRowPx,
                valueText: maxLabel,
                enabled: caps.CanNormalDeconstruct,
                tooltip: caps.CanNormalDeconstruct ? null : Localization.Get("improvedbots.autobuild.tooltip.nodeconstruct", "This item cannot be deconstructed."),
                onMinus: () =>
                {
                    if (!entry.MaxCount.HasValue)
                    {
                        entry.MaxCount = Math.Max(entry.MinCount, 10);
                    }
                    else if (entry.MaxCount.Value > entry.MinCount)
                    {
                        entry.MaxCount--;
                    }
                    else
                    {
                        entry.MaxCount = null;
                    }
                    CommitConfig();
                },
                onPlus: () =>
                {
                    entry.MaxCount = entry.MaxCount.HasValue
                        ? Math.Min(999, entry.MaxCount.Value + 1)
                        : entry.MinCount;
                    CommitConfig();
                });

            // Include Equipped tickbox (centered inside fixed-width holder)
            var eqHolder = new GUIFrame(new RectTransform(new Vector2(layout.Eq / layout.TotalRowPx, 1.0f), row.RectTransform), style: null)
            {
                CanBeFocused = false
            };
            new GUITickBox(
                new RectTransform(new Point(22, 22), eqHolder.RectTransform, Anchor.Center),
                string.Empty)
            {
                Selected = entry.IncludeEquipped,
                ToolTip = Localization.Get("improvedbots.autobuild.tooltip.includeequipped", "Count items carried by living crew anywhere in the level toward Min."),
                OnSelected = tb =>
                {
                    entry.IncludeEquipped = tb.Selected;
                    CommitConfig();
                    return true;
                }
            };

            // Replace Lower Quality tickbox
            bool canQualityReplace = caps.IsCraftable && caps.SupportsQuality && caps.CanNormalDeconstruct;
            var qHolder = new GUIFrame(new RectTransform(new Vector2(layout.Quality / layout.TotalRowPx, 1.0f), row.RectTransform), style: null)
            {
                CanBeFocused = false
            };
            new GUITickBox(
                new RectTransform(new Point(22, 22), qHolder.RectTransform, Anchor.Center),
                string.Empty)
            {
                Selected = canQualityReplace && entry.ReplaceLowerQuality,
                Enabled = canQualityReplace,
                ToolTip = canQualityReplace
                    ? Localization.Get("improvedbots.autobuild.tooltip.replacequality", "Recraft lower-quality items in storage when the best bot has a high enough chance of beating their quality.")
                    : Localization.Get("improvedbots.autobuild.tooltip.noquality", "Quality replacement requires a craftable, deconstructible item with quality tiers."),
                OnSelected = tb =>
                {
                    entry.ReplaceLowerQuality = tb.Selected;
                    CommitConfig();
                    return true;
                }
            };

            // Per-item builder: Auto or a pinned crew bot (Build / Q+ only).
            BuildPreferredBotDropdown(
                row,
                layout.BestBot / layout.TotalRowPx,
                entry,
                caps.IsCraftable,
                status,
                crewOptions);

            // Live status badge
            new GUITextBlock(
                new RectTransform(new Vector2(layout.Status / layout.TotalRowPx, 1.0f), row.RectTransform),
                rowData.StatusText,
                font: GUIStyle.SmallFont,
                textColor: rowData.StatusColor,
                textAlignment: Alignment.CenterLeft)
            {
                ToolTip = rowData.StatusText
            };
        }
    }

    private static void BuildStepper(
        GUILayoutGroup parent,
        float width,
        string valueText,
        bool enabled,
        string? tooltip,
        Action onMinus,
        Action onPlus)
    {
        var group = new GUILayoutGroup(
            new RectTransform(new Vector2(width, 1.0f), parent.RectTransform),
            isHorizontal: true,
            childAnchor: Anchor.CenterLeft)
        {
            Stretch = false,
            AbsoluteSpacing = StepperGapPx
        };

        CreateInlineButton(group.RectTransform, "-", StepperBtnWidthPx, StepperBtnHeightPx, enabled, tooltip, onMinus);

        new GUITextBlock(
            new RectTransform(new Point(StepperValueWidthPx, StepperBtnHeightPx), group.RectTransform),
            valueText,
            font: GUIStyle.SmallFont,
            textColor: enabled ? Color.White : Color.Gray,
            textAlignment: Alignment.Center)
        {
            ToolTip = tooltip ?? string.Empty
        };

        CreateInlineButton(group.RectTransform, "+", StepperBtnWidthPx, StepperBtnHeightPx, enabled, tooltip, onPlus);
    }

    private static void CreateInlineButton(
        RectTransform parent,
        string text,
        int widthPx,
        int heightPx,
        bool enabled,
        string? tooltip,
        Action onClick)
    {
        var btn = new GUIButton(new RectTransform(new Point(widthPx, heightPx), parent), text)
        {
            Enabled = enabled,
            ToolTip = tooltip ?? string.Empty,
            OnClicked = (_, _) => { onClick(); return true; }
        };
        btn.RectTransform.MinSize = Point.Zero;
        btn.Frame.RectTransform.MinSize = Point.Zero;
    }

    private static void BuildPreferredBotDropdown(
        GUILayoutGroup row,
        float width,
        AutoBuildEntry entry,
        bool enabled,
        AutoBuildEntryStatusSnapshot? status,
        List<CrewBotOption> crewOptions)
    {
        var dropdown = new GUIDropDown(
            new RectTransform(new Vector2(width, 1.0f), row.RectTransform))
        {
            Enabled = enabled,
            AllowNonText = true,
            ToolTip = enabled
                ? (status != null
                    ? FormatBestBotTooltip(status)
                    : Localization.Get(
                        "improvedbots.autobuild.tooltip.preferredbot",
                        "Auto picks the best builder for this item. Pin a bot to force that crew member."))
                : Localization.Get("improvedbots.autobuild.tooltip.notcraftable", "This item cannot be crafted (deconstruct-only).")
        };

        string autoLabel = Localization.Get("improvedbots.autobuild.editor.autobot", "Auto");
        var autoData = new BotDropdownData(null, autoLabel, null, Color.White);
        AddBotDropdownOption(dropdown, autoData);

        int selectedIndex = 0;
        var selectedData = autoData;
        for (int i = 0; i < crewOptions.Count; i++)
        {
            var option = crewOptions[i];
            var data = new BotDropdownData(option.CharacterKey, option.Name, option.JobIcon, option.JobColor);
            AddBotDropdownOption(dropdown, data);
            if (entry.PreferredBotCharacterId == option.CharacterKey)
            {
                selectedIndex = i + 1;
                selectedData = data;
            }
        }

        dropdown.Select(selectedIndex);
        ApplyBotDropdownSelection(dropdown, selectedData);

        dropdown.AfterSelected = (_, data) =>
        {
            if (data is not BotDropdownData selected)
            {
                return false;
            }

            entry.PreferredBotCharacterId = selected.CharacterKey;
            ApplyBotDropdownSelection(dropdown, selected);
            CommitConfig();
            return true;
        };
    }

    private static void ApplyBotDropdownSelection(GUIDropDown dropdown, BotDropdownData selected)
    {
        dropdown.Button.Text = selected.Name;
        SetDropdownJobIcon(dropdown, selected.JobIcon, selected.JobColor);
    }

    private static void AddBotDropdownOption(GUIDropDown dropdown, BotDropdownData data)
    {
        int rowHeight = Math.Max(ActionBtnHeightPx, dropdown.Button.Rect.Height);
        int rowWidth = Math.Max(120, dropdown.ListBox.Content.Rect.Width);

        var frame = new GUIFrame(
            new RectTransform(new Point(rowWidth, rowHeight), dropdown.ListBox.Content.RectTransform)
            {
                IsFixedSize = false
            },
            style: "ListBoxElement")
        {
            UserData = data
        };

        var layout = new GUILayoutGroup(
            new RectTransform(new Vector2(0.96f, 0.9f), frame.RectTransform, Anchor.Center),
            isHorizontal: true,
            childAnchor: Anchor.CenterLeft)
        {
            Stretch = false,
            AbsoluteSpacing = JobIconPadPx,
            CanBeFocused = false
        };

        if (data.JobIcon != null)
        {
            new GUIImage(
                new RectTransform(new Point(JobIconSizePx, JobIconSizePx), layout.RectTransform),
                data.JobIcon,
                scaleToFit: true)
            {
                Color = data.JobColor,
                CanBeFocused = false
            };
        }
        else
        {
            new GUIFrame(
                new RectTransform(new Point(JobIconSizePx, JobIconSizePx), layout.RectTransform),
                style: null)
            {
                CanBeFocused = false
            };
        }

        new GUITextBlock(
            new RectTransform(new Vector2(1.0f, 1.0f), layout.RectTransform),
            data.Name,
            font: GUIStyle.SmallFont,
            textAlignment: Alignment.CenterLeft)
        {
            CanBeFocused = false
        };
    }

    private static void SetDropdownJobIcon(GUIDropDown dropdown, Sprite? jobIcon, Color jobColor)
    {
        var button = dropdown.Button;
        for (int i = button.CountChildren - 1; i >= 0; i--)
        {
            var child = button.GetChild(i);
            if (ReferenceEquals(child.UserData, JobIconUserData))
            {
                button.RemoveChild(child);
            }
        }

        var textBlock = button.TextBlock;
        if (jobIcon == null)
        {
            textBlock.Padding = new Vector4(8f, textBlock.Padding.Y, textBlock.Padding.Z, textBlock.Padding.W);
            return;
        }

        new GUIImage(
            new RectTransform(new Point(JobIconSizePx, JobIconSizePx), button.RectTransform, Anchor.CenterLeft)
            {
                AbsoluteOffset = new Point(JobIconPadPx, 0)
            },
            jobIcon,
            scaleToFit: true)
        {
            UserData = JobIconUserData,
            Color = jobColor,
            CanBeFocused = false
        };

        textBlock.Padding = new Vector4(
            JobIconPadPx + JobIconSizePx + JobIconPadPx,
            textBlock.Padding.Y,
            textBlock.Padding.Z,
            textBlock.Padding.W);
    }

    private static List<CrewBotOption> CollectCrewBotOptions()
    {
        var options = new List<CrewBotOption>();
        var seen = new HashSet<int>();
        var chars = Character.CharacterList;
        for (int i = 0; i < chars.Count; i++)
        {
            var bot = chars[i];
            if (!AutoBuildHelpers.IsCrewBotCandidate(bot) || bot.Info == null) { continue; }

            int key = bot.Info.GetIdentifierUsingOriginalName();
            if (!seen.Add(key)) { continue; }

            string name = bot.Info.DisplayName ?? bot.Name;
            if (string.IsNullOrWhiteSpace(name)) { name = $"Bot {key}"; }

            var jobPrefab = bot.Info.Job?.Prefab;
            options.Add(new CrewBotOption(
                name,
                key,
                jobPrefab?.IconSmall,
                jobPrefab?.UIColor ?? Color.White));
        }

        options.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        return options;
    }

    private static string FormatPreferredBotLabel(AutoBuildEntry entry, List<CrewBotOption> crewOptions)
    {
        if (entry.PreferredBotCharacterId.HasValue)
        {
            for (int i = 0; i < crewOptions.Count; i++)
            {
                if (crewOptions[i].CharacterKey == entry.PreferredBotCharacterId.Value)
                {
                    return crewOptions[i].Name;
                }
            }
        }

        return Localization.Get("improvedbots.autobuild.editor.autobot", "Auto");
    }

    private static string FormatBestBotSummary(AutoBuildEntryStatusSnapshot? status)
    {
        if (status == null || string.IsNullOrEmpty(status.BestBuilderName))
        {
            return status?.BestDeconstructorName ?? "-";
        }

        if (status.BestBuilderQuality is not { SupportsQuality: true } q)
        {
            return status.BestBuilderName;
        }

        if (q.IsDeterministic)
        {
            return $"{status.BestBuilderName} ({GetQualityShortName(q.MinQuality)})";
        }

        return $"{status.BestBuilderName} ({GetQualityShortName(q.MinQuality)}..{GetQualityShortName(q.MaxQuality)})";
    }

    private static string FormatBestBotTooltip(AutoBuildEntryStatusSnapshot status)
    {
        var lines = new List<string>();
        if (!string.IsNullOrEmpty(status.BestBuilderName))
        {
            if (status.BestBuilderQuality is { SupportsQuality: true } q)
            {
                lines.Add($"{status.BestBuilderName}: {GetQualityName(0)} {q.ProbQ0 * 100f:0}% / {GetQualityName(1)} {q.ProbQ1 * 100f:0}% / {GetQualityName(2)} {q.ProbQ2 * 100f:0}% / {GetQualityName(3)} {q.ProbQ3 * 100f:0}%");
            }
            else
            {
                lines.Add(status.BestBuilderName);
            }
        }
        if (!string.IsNullOrEmpty(status.BestDeconstructorName))
        {
            lines.Add(Localization.GetFormatted("improvedbots.autobuild.tooltip.bestdecon", ("[bot]", status.BestDeconstructorName)).Value);
        }
        return string.Join("\n", lines);
    }

    private static (string Text, Color Color) FormatStatus(AutoBuildEntryStatusSnapshot? status, bool enabled)
    {
        if (!enabled)
        {
            return (Localization.Get("improvedbots.autobuild.status.paused", "Paused"), Color.Gray);
        }
        if (status == null)
        {
            return ("...", Color.LightGray);
        }

        return status.Status switch
        {
            AutoBuildStatusCode.Stocked => (Localization.Get("improvedbots.autobuild.status.stocked", "Stocked"), Color.LightGreen),
            AutoBuildStatusCode.Building => (Localization.GetFormatted("improvedbots.autobuild.status.building", ("[bot]", status.StatusArg ?? "?")).Value, Color.Cyan),
            AutoBuildStatusCode.Deconstructing => (Localization.GetFormatted("improvedbots.autobuild.status.deconstructing", ("[bot]", status.StatusArg ?? "?")).Value, Color.LightSkyBlue),
            AutoBuildStatusCode.WaitingForBot => (Localization.GetFormatted("improvedbots.autobuild.status.waitingforbot", ("[bot]", status.StatusArg ?? "?")).Value, Color.Yellow),
            AutoBuildStatusCode.MissingMaterials => (Localization.GetFormatted("improvedbots.autobuild.status.missing", ("[items]", status.StatusArg ?? "?")).Value, Color.Orange),
            AutoBuildStatusCode.NoFabricator => (Localization.Get("improvedbots.autobuild.status.nofabricator", "No fabricator"), Color.OrangeRed),
            AutoBuildStatusCode.NoDeconstructor => (Localization.Get("improvedbots.autobuild.status.nodeconstructor", "No deconstructor"), Color.OrangeRed),
            AutoBuildStatusCode.RecipeLocked => (Localization.Get("improvedbots.autobuild.status.recipelocked", "Recipe locked"), Color.OrangeRed),
            AutoBuildStatusCode.RetryCooldown => (Localization.GetFormatted("improvedbots.autobuild.status.retrycooldown", ("[seconds]", status.StatusArg ?? "0")).Value, Color.Khaki),
            AutoBuildStatusCode.Paused => (Localization.Get("improvedbots.autobuild.status.paused", "Paused"), Color.Gray),
            AutoBuildStatusCode.EnemiesAboard => (Localization.Get("improvedbots.autobuild.status.enemiesaboard", "Enemies aboard"), Color.Red),
            _ => ("-", Color.LightGray)
        };
    }

    private static string GetQualityName(int q) => q switch
    {
        0 => Localization.Get("improvedbots.autobuild.quality.normal", "Normal"),
        1 => Localization.Get("improvedbots.autobuild.quality.good", "Good"),
        2 => Localization.Get("improvedbots.autobuild.quality.excellent", "Excellent"),
        _ => Localization.Get("improvedbots.autobuild.quality.masterwork", "Masterwork")
    };

    private static string GetQualityShortName(int q) => q switch
    {
        0 => "Q0",
        1 => "Q1",
        2 => "Q2",
        _ => "Q3"
    };

    private static void CommitConfig()
    {
        _config.Normalize();
        AutoBuildNetworking.RequestUpdateConfig(_config.Clone());
    }

    private static void OpenItemPicker()
    {
        ClosePicker();

        var existing = new HashSet<string>(_config.Entries.Select(e => e.PrefabId), StringComparer.OrdinalIgnoreCase);
        var candidates = ItemPrefab.Prefabs
            .Where(p => AutoBuildHelpers.IsEligibleForPicker(p) && !existing.Contains(p.Identifier.Value))
            .OrderBy(p => p.Name.Value, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var modal = new GUIMessageBox(
            Localization.Get("improvedbots.autobuild.editor.additem", "Add item..."),
            string.Empty,
            new LocalizedString[] { Localization.Get("improvedbots.autobuild.editor.close", "Close") },
            relativeSize: new Vector2(0.55f, 0.68f),
            minSize: new Point(560, 440))
        {
            DrawOnTop = true
        };
        modal.Content.RelativeSpacing = 0.015f;
        modal.Buttons[0].OnClicked = (_, _) => { ClosePicker(); return true; };

        var searchBox = new GUITextBox(
            new RectTransform(new Vector2(1.0f, 0.08f), modal.Content.RectTransform),
            createClearButton: true)
        {
            ToolTip = Localization.Get("improvedbots.autobuild.editor.search", "Search items...")
        };

        var resultsList = new GUIListBox(new RectTransform(new Vector2(1.0f, 0.88f), modal.Content.RectTransform));

        void Populate(string query)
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
                var caps = AutoBuildHelpers.GetPrefabCapabilities(prefab);
                var btn = new GUIButton(
                    new RectTransform(new Vector2(1.0f, 0.10f), resultsList.Content.RectTransform),
                    style: "ListBoxElement")
                {
                    OnClicked = (_, _) =>
                    {
                        var newEntry = new AutoBuildEntry(
                            prefab.Identifier.Value,
                            minCount: caps.IsCraftable ? 1 : 0,
                            maxCount: null,
                            includeEquipped: false,
                            replaceLowerQuality: false);
                        newEntry.Normalize(caps.IsCraftable, caps.SupportsQuality && caps.CanNormalDeconstruct);
                        _config.AddOrUpdateEntry(newEntry);
                        CommitConfig();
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
                    new GUIImage(
                        new RectTransform(new Vector2(0.90f, 0.90f), row.RectTransform, scaleBasis: ScaleBasis.BothHeight),
                        icon,
                        scaleToFit: true)
                    {
                        CanBeFocused = false,
                        Color = prefab.InventoryIconColor
                    };
                }

                new GUITextBlock(
                    new RectTransform(new Vector2(0.56f, 1.0f), row.RectTransform),
                    prefab.Name.Value,
                    textAlignment: Alignment.CenterLeft)
                {
                    CanBeFocused = false
                };

                string tagHint = caps.IsCraftable ? string.Empty : Localization.Get("improvedbots.autobuild.picker.decononly", "[Deconstruct only]");
                new GUITextBlock(
                    new RectTransform(new Vector2(0.30f, 1.0f), row.RectTransform),
                    string.IsNullOrEmpty(tagHint) ? prefab.Identifier.Value : tagHint,
                    font: GUIStyle.SmallFont,
                    textColor: Color.Gray,
                    textAlignment: Alignment.CenterRight)
                {
                    CanBeFocused = false
                };
            }
        }

        searchBox.OnTextChanged += (_, text) => { Populate(text); return true; };
        Populate(string.Empty);
        _pickerModal = modal;
    }

    private static void OpenSavePresetModal()
    {
        CloseSavePresetModal();

        var modal = new GUIMessageBox(
            Localization.Get("improvedbots.autobuild.editor.savepreset.title", "Save Auto-Build Preset"),
            string.Empty,
            new LocalizedString[]
            {
                TextManager.Get("ok").Fallback("Save"),
                TextManager.Get("cancel").Fallback("Cancel")
            },
            relativeSize: new Vector2(0.35f, 0.24f),
            minSize: new Point(380, 180))
        {
            DrawOnTop = true
        };

        var nameBox = new GUITextBox(
            new RectTransform(new Vector2(0.95f, 0.45f), modal.Content.RectTransform),
            text: Localization.Get("improvedbots.autobuild.editor.newpresetname", "New Preset"));

        modal.Buttons[0].OnClicked = (_, _) =>
        {
            string name = (nameBox.Text ?? string.Empty).Trim();
            if (!string.IsNullOrEmpty(name))
            {
                string id = AutoBuildRegistry.CreateUniquePresetId(name);
                var preset = AutoBuildPreset.FromConfig(id, name, _config);
                _selectedPresetId = id;
                AutoBuildNetworking.RequestUpsertPreset(preset);
            }
            CloseSavePresetModal();
            return true;
        };

        modal.Buttons[1].OnClicked = (_, _) =>
        {
            CloseSavePresetModal();
            return true;
        };

        _savePresetModal = modal;
    }

    private static void ClosePicker()
    {
        if (_pickerModal != null)
        {
            _pickerModal.Close();
            _pickerModal = null;
        }
    }

    private static void CloseSavePresetModal()
    {
        if (_savePresetModal != null)
        {
            _savePresetModal.Close();
            _savePresetModal = null;
        }
    }
}
