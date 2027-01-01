using System.Globalization;
using ImprovedBots.AutoBuild;
using ImprovedBots.Common;
using ImprovedBots.Core.AutoBuild;
using ImprovedBots.UI;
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
    private static GUIFrame? _headerHost;
    private static GUILayoutGroup? _headerRow;
    private static GUIListBox? _entriesList;

    private sealed class RowWidgets
    {
        public required string EntryKey { get; init; }
        public required string PrefabId { get; init; }
        public required bool IsCraftable { get; init; }
        public required bool CanQualityReplace { get; init; }
        public required int BatchAmount { get; init; }
        public required string ItemName { get; init; }
        public required string RecipeTooltip { get; init; }
        public required bool HasConfigurableIngredients { get; init; }
        public required GUITextBlock NameBlock { get; init; }
        public required GUITextBlock CountsText { get; init; }
        public required GUITextBlock MinValueText { get; init; }
        public required GUITextBlock MaxValueText { get; init; }
        public required GUITickBox EqTickBox { get; init; }
        public required GUITickBox QualityTickBox { get; init; }
        public required GUIDropDown BotDropdown { get; init; }
        public required GUITextBlock StatusText { get; init; }
        public required GUITickBox SuspendTickBox { get; init; }
        public int? LastPreferredBotCharacterId;
    }

    private static AutoBuildConfig _config = new();
    private static string? _selectedPresetId;
    private static bool _escapeHookRegistered;
    private static bool _updatingWidgets;
    private static List<PickerCandidate>? _cachedPickerCatalog;
    private static int _cachedPickerPrefabCount = -1;
    private static readonly List<RowWidgets> _rowWidgets = [];
    private static ColumnLayout? _lastHeaderLayout;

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
            [],
            relativeSize: new Vector2(0.72f, 0.78f),
            minSize: new Point(980, 560));

        _window.Content.RelativeSpacing = 0.012f;

        BuildTopBar(_window.Content);
        BuildPresetsBar(_window.Content);
        BuildColumnHeaders(_window.Content);

        _entriesList = new GUIListBox(new RectTransform(new Vector2(1.0f, 0.68f), _window.Content.RectTransform))
        {
            KeepSpaceForScrollBar = true
        };

        BuildFooter(_window.Content);

        _window.Content.Recalculate();
        _entriesList.UpdateDimensions();

        AutoBuildRegistry.ConfigChanged += OnConfigChanged;
        AutoBuildRegistry.PresetsChanged += OnPresetsChanged;
        AutoBuildNetworking.StatusUpdated += OnStatusUpdated;
        VanillaBotHooks.ClientQuit += Close;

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
        ItemFilterModal.Close();
        _window?.Close();
        _window = null;

        AutoBuildRegistry.ConfigChanged -= OnConfigChanged;
        AutoBuildRegistry.PresetsChanged -= OnPresetsChanged;
        AutoBuildNetworking.StatusUpdated -= OnStatusUpdated;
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

        _enabledButton = null;
        _thresholdText = null;
        _presetDropdown = null;
        _loadPresetButton = null;
        _deletePresetButton = null;
        _headerHost = null;
        _headerRow = null;
        _entriesList = null;
        _rowWidgets.Clear();
        _lastHeaderLayout = null;
        _updatingWidgets = false;
    }

    private static void OnRoundEnded(GameSession _) => Close();
    private static void OnConfigChanged() => RefreshAll(refreshPresets: false);
    private static void OnPresetsChanged() => RefreshPresetsDropdown();
    private static void OnStatusUpdated() => UpdateRowStatusesInPlace();

    private static bool OnEscapeKey()
    {
        if (ItemFilterModal.TryHandleEscape())
        {
            return true;
        }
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
            new RectTransform(new Vector2(0.36f, 1.0f), bar.RectTransform))
        {
            OnSelected = (_, data) =>
            {
                _selectedPresetId = data as string;
                UpdatePresetButtons();
                return true;
            }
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

    private const int RowHorizontalPadPx = 12;
    private const int ActionBtnWidthPx = 28;
    private const int ActionBtnHeightPx = 28;
    private const int ActionGroupGapPx = 4;
    private const int ActionsColumnWidthPx = (ActionBtnWidthPx * 3) + (ActionGroupGapPx * 2); // 92px

    private const int StepperBtnWidthPx = 26;
    private const int StepperBtnHeightPx = 28;
    private const int StepperGapPx = 4;
    private const int StepperValueWidthPx = 36;
    private const int StepperColumnWidthPx = (StepperBtnWidthPx * 2) + StepperValueWidthPx + (StepperGapPx * 2); // 96px
    private const int MinMaxColumnPaddingPx = 8;

    private const int JobIconSizePx = 20;
    private const int JobIconPadPx = 6;
    private static readonly object JobIconUserData = new();

    private readonly record struct ColumnLayout(
        int TotalRowPx,
        int HeaderLeftOffsetPx,
        int ColumnGapPx,
        int Actions,
        int Item,
        int Counts,
        int Min,
        int Max,
        int Eq,
        int Quality,
        int BestBot,
        int Status,
        int Suspend);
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
        FabricationRecipe? Recipe,
        AutoBuildHelpers.PrefabCapabilities Caps,
        AutoBuildEntryStatusSnapshot? Status,
        string ItemName,
        string RecipeTooltip,
        bool HasBatchWarning,
        int BatchAmount,
        string CountsText,
        string BotText,
        string StatusText,
        Color StatusColor);

    private readonly record struct PickerCandidate(
        ItemPrefab Prefab,
        string PrefabId,
        FabricationRecipe? Recipe,
        uint RecipeHash,
        string EntryKey,
        bool IsDefaultRecipe,
        string DisplayName,
        string IngredientsSummary,
        bool IsCraftable,
        bool SupportsQualityReplace);

    private static List<PickerCandidate> GetOrBuildPickerCatalog()
    {
        int prefabCount = ItemPrefab.Prefabs.Count();
        if (_cachedPickerCatalog != null && _cachedPickerPrefabCount == prefabCount)
        {
            return _cachedPickerCatalog;
        }

        var catalog = new List<PickerCandidate>();
        foreach (var prefab in ItemPrefab.Prefabs)
        {
            if (!AutoBuildHelpers.IsEligibleForPicker(prefab)) { continue; }
            string prefabId = AutoBuildEntry.NormalizeId(prefab.Identifier.Value);
            var caps = AutoBuildHelpers.GetPrefabCapabilities(prefab);
            bool supportsQualityReplace = caps.SupportsQuality && caps.CanNormalDeconstruct;
            var recipes = AutoBuildHelpers.GetEligibleRecipes(prefab);

            if (recipes.Count > 0)
            {
                for (int rIdx = 0; rIdx < recipes.Count; rIdx++)
                {
                    var recipe = recipes[rIdx];
                    bool isDefaultAuto = rIdx == 0 && !AutoBuildHelpers.IsRecycleRecipe(recipe);
                    uint candidateHash = isDefaultAuto ? 0 : recipe.RecipeHash;
                    string entryKey = AutoBuildEntry.BuildEntryKey(prefabId, candidateHash);
                    string displayName = !string.IsNullOrWhiteSpace(recipe.DisplayName.Value)
                        ? recipe.DisplayName.Value
                        : prefab.Name.Value;
                    if (recipe.Amount > 1)
                    {
                        displayName = string.Create(CultureInfo.InvariantCulture, $"{displayName} (Ã—{recipe.Amount})");
                    }

                    catalog.Add(new PickerCandidate(
                        Prefab: prefab,
                        PrefabId: prefabId,
                        Recipe: recipe,
                        RecipeHash: candidateHash,
                        EntryKey: entryKey,
                        IsDefaultRecipe: rIdx == 0,
                        DisplayName: displayName,
                        IngredientsSummary: AutoBuildHelpers.FormatRecipeIngredientsSummary(recipe),
                        IsCraftable: true,
                        SupportsQualityReplace: supportsQualityReplace));
                }
            }
            else
            {
                catalog.Add(new PickerCandidate(
                    Prefab: prefab,
                    PrefabId: prefabId,
                    Recipe: null,
                    RecipeHash: 0,
                    EntryKey: prefabId,
                    IsDefaultRecipe: true,
                    DisplayName: prefab.Name.Value,
                    IngredientsSummary: string.Empty,
                    IsCraftable: false,
                    SupportsQualityReplace: supportsQualityReplace));
            }
        }

        catalog.Sort(static (a, b) =>
        {
            int cmp = StringComparer.OrdinalIgnoreCase.Compare(a.DisplayName, b.DisplayName);
            return cmp != 0 ? cmp : StringComparer.OrdinalIgnoreCase.Compare(a.IngredientsSummary, b.IngredientsSummary);
        });

        _cachedPickerCatalog = catalog;
        _cachedPickerPrefabCount = prefabCount;
        return catalog;
    }

    private static void BuildColumnHeaders(GUILayoutGroup parent)
    {
        _headerHost = new GUIFrame(
            new RectTransform(new Vector2(1.0f, 0.045f), parent.RectTransform),
            style: null)
        {
            CanBeFocused = false
        };
    }

    private static void RebuildColumnHeaders(ColumnLayout layout)
    {
        if (_headerHost == null) { return; }
        if (_headerRow != null && _lastHeaderLayout.HasValue && _lastHeaderLayout.Value == layout)
        {
            return;
        }

        _headerHost.ClearChildren();
        _lastHeaderLayout = layout;

        int headerHeightPx = Math.Max(22, _headerHost.Rect.Height);
        _headerRow = new GUILayoutGroup(
            new RectTransform(new Point(layout.TotalRowPx, headerHeightPx), _headerHost.RectTransform, Anchor.CenterLeft, isFixedSize: true)
            {
                AbsoluteOffset = new Point(layout.HeaderLeftOffsetPx, 0)
            },
            isHorizontal: true,
            childAnchor: Anchor.CenterLeft)
        {
            Stretch = false,
            AbsoluteSpacing = layout.ColumnGapPx
        };

        AddHeader(_headerRow, layout.Actions, headerHeightPx, string.Empty, Alignment.Center);
        AddHeader(_headerRow, layout.Item, headerHeightPx, Localization.Get("improvedbots.autobuild.col.item", "Item"), Alignment.CenterLeft);
        AddHeader(_headerRow, layout.Counts, headerHeightPx, Localization.Get("improvedbots.autobuild.col.counts", "Sub / Eq"), Alignment.Center);
        AddHeader(_headerRow, layout.Min, headerHeightPx, Localization.Get("improvedbots.autobuild.col.min", "Min"), Alignment.Center);
        AddHeader(_headerRow, layout.Max, headerHeightPx, Localization.Get("improvedbots.autobuild.col.max", "Max"), Alignment.Center);
        AddHeader(_headerRow, layout.Eq, headerHeightPx, Localization.Get("improvedbots.autobuild.col.equipped", "Eq"), Alignment.Center);
        AddHeader(_headerRow, layout.Quality, headerHeightPx, Localization.Get("improvedbots.autobuild.col.quality", "Q+"), Alignment.Center);
        AddHeader(_headerRow, layout.BestBot, headerHeightPx, Localization.Get("improvedbots.autobuild.col.bot", "Bot"), Alignment.CenterLeft);
        AddHeader(_headerRow, layout.Status, headerHeightPx, Localization.Get("improvedbots.autobuild.col.status", "Status"), Alignment.CenterLeft);
        AddHeader(_headerRow, layout.Suspend, headerHeightPx, Localization.Get("improvedbots.autobuild.col.suspend", "Suspend"), Alignment.Center);
    }

    private static ColumnLayout ComputeColumnLayout(IReadOnlyList<RowDisplayData> rows)
    {
        _window?.RectTransform.RecalculateChildren(resize: true);
        int measuredContainerWidth = _entriesList?.Content.Rect.Width ?? 0;
        if (measuredContainerWidth < 100)
        {
            measuredContainerWidth = Math.Max(820, (_window?.Content.Rect.Width ?? 940) - 32);
        }

        int totalRowPx = Math.Max(760, measuredContainerWidth - (RowHorizontalPadPx * 2));
        int listLeftOffset = (_entriesList != null && _headerHost != null)
            ? Math.Max(0, _entriesList.Content.Rect.X - _headerHost.Rect.X)
            : 0;
        int headerLeftOffsetPx = listLeftOffset + RowHorizontalPadPx;

        int columnGapPx = Math.Clamp(((totalRowPx - 900) / 40) + 12, 12, 20);
        int totalGapsPx = columnGapPx * 9;

        int minHeaderW = (int)Math.Ceiling(MeasureSmallTextWidth(Localization.Get("improvedbots.autobuild.col.min", "Min")));
        int maxHeaderW = (int)Math.Ceiling(MeasureSmallTextWidth(Localization.Get("improvedbots.autobuild.col.max", "Max")));
        int eqHeaderW = (int)Math.Ceiling(MeasureSmallTextWidth(Localization.Get("improvedbots.autobuild.col.equipped", "Eq")));
        int qHeaderW = (int)Math.Ceiling(MeasureSmallTextWidth(Localization.Get("improvedbots.autobuild.col.quality", "Q+")));
        int suspendHeaderW = (int)Math.Ceiling(MeasureSmallTextWidth(Localization.Get("improvedbots.autobuild.col.suspend", "Suspend")));

        int minW = Math.Max(StepperColumnWidthPx + MinMaxColumnPaddingPx, minHeaderW + 12);
        int maxW = Math.Max(StepperColumnWidthPx + MinMaxColumnPaddingPx, maxHeaderW + 12);
        int eqW = Math.Max(52, eqHeaderW + 16);
        int qW = Math.Max(52, qHeaderW + 16);
        int suspendW = Math.Max(56, suspendHeaderW + 16);

        int countsW = Math.Max(76, (int)Math.Ceiling(MeasureSmallTextWidth(Localization.Get("improvedbots.autobuild.col.counts", "Sub / Eq"))) + 16);
        int itemDesired = Math.Max(160, (int)Math.Ceiling(MeasureSmallTextWidth(Localization.Get("improvedbots.autobuild.col.item", "Item"))) + 20);
        int botDesired = Math.Max(130, (int)Math.Ceiling(MeasureSmallTextWidth(Localization.Get("improvedbots.autobuild.col.bot", "Bot"))) + 24);
        int statusDesired = Math.Max(120, (int)Math.Ceiling(MeasureSmallTextWidth(Localization.Get("improvedbots.autobuild.col.status", "Status"))) + 20);

        for (int i = 0; i < rows.Count; i++)
        {
            var r = rows[i];
            countsW = Math.Max(countsW, (int)Math.Ceiling(MeasureSmallTextWidth(r.CountsText)) + 18);
            itemDesired = Math.Max(itemDesired, (int)Math.Ceiling(MeasureSmallTextWidth(r.ItemName)) + 48);
            botDesired = Math.Max(botDesired, (int)Math.Ceiling(MeasureSmallTextWidth(r.BotText)) + JobIconSizePx + 42);
            statusDesired = Math.Max(statusDesired, (int)Math.Ceiling(MeasureSmallTextWidth(r.StatusText)) + 20);
        }

        countsW = Math.Clamp(countsW, 76, 108);
        botDesired = Math.Clamp(botDesired, 130, 240);

        int fixedAndCounts = ActionsColumnWidthPx + countsW + minW + maxW + eqW + qW + suspendW + totalGapsPx;
        int flexAvailable = Math.Max(360, totalRowPx - fixedAndCounts);

        const int minItem = 150;
        const int minBot = 115;
        const int minStatus = 115;
        int minSum = minItem + minBot + minStatus;

        int itemW, botW;
        if (flexAvailable <= minSum)
        {
            float scale = (float)flexAvailable / minSum;
            itemW = (int)Math.Floor(minItem * scale);
            botW = (int)Math.Floor(minBot * scale);
        }
        else
        {
            // Keep Bot dropdown compact and comfortable; split the rest cleanly between Item and Status.
            int botTarget = Math.Clamp(Math.Max(botDesired, (int)Math.Round(flexAvailable * 0.22f, MidpointRounding.ToEven)), minBot, Math.Max(botDesired, 220));
            botW = Math.Min(botTarget, flexAvailable - minItem - minStatus);

            int remaining = flexAvailable - botW;
            int itemAndStatusDesired = itemDesired + statusDesired;
            float itemShare = itemAndStatusDesired > 0
                ? Math.Clamp(0.54f * 0.65f + ((float)itemDesired / itemAndStatusDesired) * 0.35f, 0.42f, 0.62f)
                : 0.54f;

            itemW = Math.Clamp((int)Math.Round(remaining * itemShare, MidpointRounding.ToEven), minItem, remaining - minStatus);
        }

        int itemPx = (int)MathF.Floor(itemW);
        int botPx = (int)MathF.Floor(botW);
        int statusPx = Math.Max(80, (int)MathF.Floor(flexAvailable) - itemPx - botPx);

        return new ColumnLayout(
            TotalRowPx: totalRowPx,
            HeaderLeftOffsetPx: headerLeftOffsetPx,
            ColumnGapPx: columnGapPx,
            Actions: ActionsColumnWidthPx,
            Item: itemPx,
            Counts: countsW,
            Min: minW,
            Max: maxW,
            Eq: eqW,
            Quality: qW,
            BestBot: botPx,
            Status: statusPx,
            Suspend: suspendW);
    }

    private static float MeasureSmallTextWidth(string? text)
    {
        if (string.IsNullOrEmpty(text)) { return 0f; }
        return GUIStyle.SmallFont.MeasureString(text).X;
    }

    private static void AddHeader(GUILayoutGroup parent, int widthPx, int heightPx, string text, Alignment align, string? tooltip = null)
    {
        new GUITextBlock(
            new RectTransform(new Point(widthPx, heightPx), parent.RectTransform, isFixedSize: true),
            text,
            font: GUIStyle.SmallFont,
            textColor: Color.LightGray,
            textAlignment: align)
        {
            ToolTip = tooltip ?? string.Empty
        };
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

    private static void RefreshAll(bool refreshPresets = true)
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
            _thresholdText.Text = string.Create(CultureInfo.InvariantCulture, $"{_config.QualityThresholdPercent}%");
        }

        if (refreshPresets)
        {
            RefreshPresetsDropdown();
        }

        if (_config.Entries.Count > 0 && EntriesStructureMatchesWidgets())
        {
            UpdateRowsInPlace();
        }
        else
        {
            RebuildEntriesList();
        }
    }

    private static bool EntriesStructureMatchesWidgets()
    {
        if (_rowWidgets.Count != _config.Entries.Count)
        {
            return false;
        }

        for (int i = 0; i < _rowWidgets.Count; i++)
        {
            if (!string.Equals(_rowWidgets[i].EntryKey, _config.Entries[i].EntryKey, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return true;
    }

    private static void UpdateRowsInPlace()
    {
        if (_window == null || _entriesList == null) { return; }

        _updatingWidgets = true;
        try
        {
            string unlimitedText = Localization.Get("improvedbots.autobuild.editor.unlimited", "âˆž");

            for (int i = 0; i < _rowWidgets.Count; i++)
            {
                var rw = _rowWidgets[i];
                var entry = _config.Entries[i];

                string minText = entry.MinCount.ToString(CultureInfo.InvariantCulture);
                if (!string.Equals(rw.MinValueText.Text.SanitizedValue, minText, StringComparison.Ordinal))
                {
                    rw.MinValueText.Text = minText;
                }

                string maxText = entry.MaxCount.HasValue
                    ? entry.MaxCount.Value.ToString(CultureInfo.InvariantCulture)
                    : unlimitedText;
                if (!string.Equals(rw.MaxValueText.Text.SanitizedValue, maxText, StringComparison.Ordinal))
                {
                    rw.MaxValueText.Text = maxText;
                }

                bool hasBatchWarning = rw.BatchAmount > 1 &&
                                       entry.MaxCount.HasValue &&
                                       entry.MaxCount.Value < entry.MinCount + rw.BatchAmount - 1;
                ApplyNameBlockAppearance(rw.NameBlock, rw.ItemName, rw.RecipeTooltip, entry, rw.HasConfigurableIngredients, hasBatchWarning);

                if (rw.EqTickBox.Selected != entry.IncludeEquipped)
                {
                    rw.EqTickBox.Selected = entry.IncludeEquipped;
                }

                bool qSelected = rw.CanQualityReplace && entry.ReplaceLowerQuality;
                if (rw.QualityTickBox.Selected != qSelected)
                {
                    rw.QualityTickBox.Selected = qSelected;
                }

                if (rw.LastPreferredBotCharacterId != entry.PreferredBotCharacterId)
                {
                    SyncBotDropdownSelection(rw.BotDropdown, entry.PreferredBotCharacterId);
                    rw.LastPreferredBotCharacterId = entry.PreferredBotCharacterId;
                }

                if (rw.SuspendTickBox.Selected != entry.Suspended)
                {
                    rw.SuspendTickBox.Selected = entry.Suspended;
                }
            }
        }
        finally
        {
            _updatingWidgets = false;
        }

        UpdateRowStatusesInPlace();
    }

    private static void SyncBotDropdownSelection(GUIDropDown dropdown, int? preferredBotCharacterId)
    {
        var children = dropdown.ListBox.Content.Children;
        int matchIdx = 0;
        BotDropdownData? matchData = null;

        int idx = 0;
        foreach (var child in children)
        {
            if (child.UserData is BotDropdownData data)
            {
                if (idx == 0)
                {
                    matchData = data;
                }
                if (data.CharacterKey == preferredBotCharacterId)
                {
                    matchIdx = idx;
                    matchData = data;
                    break;
                }
            }
            idx++;
        }

        dropdown.Select(matchIdx);
        if (matchData.HasValue)
        {
            ApplyBotDropdownSelection(dropdown, matchData.Value);
        }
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
            _presetDropdown.AddItem(Localization.Get("improvedbots.autobuild.editor.nopresets", "(No saved presets)"), userData: null);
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

    private static void UpdateRowStatusesInPlace()
    {
        if (_window == null || _entriesList == null) { return; }
        if (_rowWidgets.Count != _config.Entries.Count)
        {
            RebuildEntriesList();
            return;
        }

        var statuses = AutoBuildNetworking.GetLatestStatuses();
        var statusByKey = new Dictionary<string, AutoBuildEntryStatusSnapshot>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < statuses.Count; i++)
        {
            statusByKey[statuses[i].EntryKey] = statuses[i];
        }

        string defaultCountsTooltip = Localization.Get(
            "improvedbots.autobuild.col.counts.tooltip",
            "Sub / Equipped: count currently stored on your submarine / count carried by living crew.");
        string defaultBotTooltip = Localization.Get(
            "improvedbots.autobuild.tooltip.preferredbot",
            "Auto picks the best builder for this item. Pin a bot to force that crew member.");

        for (int i = 0; i < _rowWidgets.Count; i++)
        {
            var rw = _rowWidgets[i];
            statusByKey.TryGetValue(rw.EntryKey, out var status);

            string countsText = status != null ? string.Create(CultureInfo.InvariantCulture, $"{status.StorageCount} / {status.EquippedCount}") : "- / -";
            if (!string.Equals(rw.CountsText.Text.SanitizedValue, countsText, StringComparison.Ordinal))
            {
                rw.CountsText.Text = countsText;
            }
            rw.CountsText.ToolTip = status != null
                ? string.Create(CultureInfo.InvariantCulture, $"Stored on sub: {status.StorageCount}\nCarried by crew: {status.EquippedCount}"
)
                : defaultCountsTooltip;

            if (rw.IsCraftable)
            {
                rw.BotDropdown.ToolTip = status != null
                    ? FormatBestBotTooltip(status)
                    : defaultBotTooltip;
            }

            var (statusText, statusColor) = FormatStatus(status, _config.Enabled, _config.Entries[i].Suspended);
            if (!string.Equals(rw.StatusText.Text.SanitizedValue, statusText, StringComparison.Ordinal))
            {
                rw.StatusText.Text = statusText;
            }
            rw.StatusText.TextColor = statusColor;
            rw.StatusText.ToolTip = statusText;
        }
    }

    private static void RebuildEntriesList()
    {
        if (_entriesList == null) { return; }
        float savedScroll = _entriesList.BarScroll;
        _entriesList.Content.ClearChildren();
        _rowWidgets.Clear();

        if (_config.Entries.Count == 0)
        {
            RebuildColumnHeaders(ComputeColumnLayout([]));
            AddInlineAddItemRow(isEmpty: true);
            return;
        }

        var statuses = AutoBuildNetworking.GetLatestStatuses();
        var statusByKey = new Dictionary<string, AutoBuildEntryStatusSnapshot>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < statuses.Count; i++)
        {
            statusByKey[statuses[i].EntryKey] = statuses[i];
        }

        var crewOptions = CollectCrewBotOptions();
        var rows = new List<RowDisplayData>(_config.Entries.Count);
        for (int i = 0; i < _config.Entries.Count; i++)
        {
            var entry = _config.Entries[i];
            ItemPrefab.Prefabs.TryGet(entry.PrefabId.ToIdentifier(), out var prefab);
            var caps = AutoBuildHelpers.GetPrefabCapabilities(prefab);
            FabricationRecipe? recipe = caps.IsCraftable
                ? AutoBuildHelpers.FindRecipeByHash(prefab, entry.RecipeHash)
                : null;
            statusByKey.TryGetValue(entry.EntryKey, out var status);

            int batch = status?.BatchAmount ?? (recipe != null ? Math.Max(1, recipe.Amount) : caps.DefaultBatchAmount);
            string baseDisplayName = !string.IsNullOrWhiteSpace(recipe?.DisplayName.Value)
                ? recipe!.DisplayName.Value
                : (prefab?.Name.Value ?? entry.PrefabId);
            string itemName = batch > 1 ? string.Create(CultureInfo.InvariantCulture, $"{baseDisplayName} (Ã—{batch})") : baseDisplayName;
            string ingredientsSummary = AutoBuildHelpers.FormatRecipeIngredientsSummary(recipe);
            bool hasBatchWarning = batch > 1 && entry.MaxCount.HasValue && entry.MaxCount.Value < entry.MinCount + batch - 1;
            string countsText = status != null ? string.Create(CultureInfo.InvariantCulture, $"{status.StorageCount} / {status.EquippedCount}") : "- / -";
            string botText = FormatPreferredBotLabel(entry, crewOptions);
            var (statusText, statusColor) = FormatStatus(status, _config.Enabled, entry.Suspended);

            rows.Add(new RowDisplayData(
                Index: i,
                Entry: entry,
                Prefab: prefab,
                Recipe: recipe,
                Caps: caps,
                Status: status,
                ItemName: itemName,
                RecipeTooltip: ingredientsSummary,
                HasBatchWarning: hasBatchWarning,
                BatchAmount: batch,
                CountsText: countsText,
                BotText: botText,
                StatusText: statusText,
                StatusColor: statusColor));
        }

        var layout = ComputeColumnLayout(rows);
        RebuildColumnHeaders(layout);

        int rowHeightPx = Math.Max(38, (int)Math.Round(_entriesList.Content.Rect.Height * 0.11f, MidpointRounding.ToEven));
        int rowInnerHeightPx = Math.Max(28, (int)Math.Round(rowHeightPx * 0.86f, MidpointRounding.ToEven));
        int itemIconSizePx = Math.Clamp(rowInnerHeightPx - 4, 22, 34);
        const int itemIconGapPx = 8;

        for (int i = 0; i < rows.Count; i++)
        {
            var rowData = rows[i];
            int index = rowData.Index;
            var entry = rowData.Entry;
            var prefab = rowData.Prefab;
            var caps = rowData.Caps;
            var status = rowData.Status;

            var rowFrame = new GUIFrame(
                new RectTransform(new Point(_entriesList.Content.Rect.Width, rowHeightPx), _entriesList.Content.RectTransform),
                style: "ListBoxElement")
            {
                CanBeFocused = false
            };

            var row = new GUILayoutGroup(
                new RectTransform(new Point(layout.TotalRowPx, rowInnerHeightPx), rowFrame.RectTransform, Anchor.CenterLeft, isFixedSize: true)
                {
                    AbsoluteOffset = new Point(RowHorizontalPadPx, 0)
                },
                isHorizontal: true,
                childAnchor: Anchor.CenterLeft)
            {
                Stretch = false,
                AbsoluteSpacing = layout.ColumnGapPx
            };

            // Priority up/down/remove
            var prioGroup = new GUILayoutGroup(
                new RectTransform(new Point(layout.Actions, rowInnerHeightPx), row.RectTransform, isFixedSize: true),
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
                    _config.RemoveEntry(entry.PrefabId, entry.RecipeHash);
                    CommitConfig();
                });

            // Item icon + name (+ batch badge)
            var itemGroup = new GUILayoutGroup(
                new RectTransform(new Point(layout.Item, rowInnerHeightPx), row.RectTransform, isFixedSize: true),
                isHorizontal: true,
                childAnchor: Anchor.CenterLeft)
            {
                Stretch = false,
                AbsoluteSpacing = itemIconGapPx
            };

            Sprite? icon = prefab?.InventoryIcon ?? prefab?.Sprite;
            if (icon != null)
            {
                new GUIImage(
                    new RectTransform(new Point(itemIconSizePx, itemIconSizePx), itemGroup.RectTransform, isFixedSize: true),
                    icon,
                    scaleToFit: true)
                {
                    Color = prefab!.InventoryIconColor
                };
            }
            else
            {
                new GUIFrame(
                    new RectTransform(new Point(itemIconSizePx, itemIconSizePx), itemGroup.RectTransform, isFixedSize: true),
                    style: null)
                {
                    CanBeFocused = false
                };
            }

            int itemNameWidthPx = Math.Max(40, layout.Item - itemIconSizePx - itemIconGapPx);
            var configurableSlots = caps.IsCraftable
                ? AutoBuildHelpers.GetConfigurableIngredientSlots(prefab, entry.RecipeHash)
                : [];
            bool hasConfigurableIngredients = configurableSlots.Count > 0;

            GUITextBlock nameBlock;
            if (hasConfigurableIngredients)
            {
                int capturedIndex = index;
                var nameBtn = new GUIButton(
                    new RectTransform(new Point(itemNameWidthPx, rowInnerHeightPx), itemGroup.RectTransform, isFixedSize: true),
                    style: null)
                {
                    OnClicked = (_, _) =>
                    {
                        OpenIngredientFilterModal(capturedIndex);
                        return true;
                    }
                };
                nameBlock = new GUITextBlock(
                    new RectTransform(Vector2.One, nameBtn.RectTransform),
                    rowData.ItemName,
                    font: GUIStyle.SmallFont,
                    textAlignment: Alignment.CenterLeft)
                {
                    CanBeFocused = false,
                    HoverTextColor = Color.White
                };
            }
            else
            {
                nameBlock = new GUITextBlock(
                    new RectTransform(new Point(itemNameWidthPx, rowInnerHeightPx), itemGroup.RectTransform, isFixedSize: true),
                    rowData.ItemName,
                    font: GUIStyle.SmallFont,
                    textAlignment: Alignment.CenterLeft);
            }

            ApplyNameBlockAppearance(nameBlock, rowData.ItemName, rowData.RecipeTooltip, entry, hasConfigurableIngredients, rowData.HasBatchWarning);

            // Live counts (Storage / Equipped)
            var countsBlock = new GUITextBlock(
                new RectTransform(new Point(layout.Counts, rowInnerHeightPx), row.RectTransform, isFixedSize: true),
                rowData.CountsText,
                font: GUIStyle.SmallFont,
                textAlignment: Alignment.Center)
            {
                ToolTip = status != null
                    ? string.Create(CultureInfo.InvariantCulture, $"Stored on sub: {status.StorageCount}\nCarried by crew: {status.EquippedCount}"
)
                    : Localization.Get("improvedbots.autobuild.col.counts.tooltip", "Sub / Equipped: count currently stored on your submarine / count carried by living crew.")
            };

            int rowIndex = index;

            // Min stepper
            var minValueBlock = BuildStepper(
                row,
                widthPx: layout.Min,
                heightPx: rowInnerHeightPx,
                valueText: entry.MinCount.ToString(CultureInfo.InvariantCulture),
                enabled: caps.IsCraftable,
                tooltip: caps.IsCraftable ? null : Localization.Get("improvedbots.autobuild.tooltip.notcraftable", "This item cannot be crafted (deconstruct-only)."),
                onMinus: () =>
                {
                    if (_updatingWidgets || rowIndex < 0 || rowIndex >= _config.Entries.Count) { return; }
                    var cur = _config.Entries[rowIndex];
                    if (cur.MinCount > 0)
                    {
                        cur.MinCount--;
                        CommitConfig();
                    }
                },
                onPlus: () =>
                {
                    if (_updatingWidgets || rowIndex < 0 || rowIndex >= _config.Entries.Count) { return; }
                    var cur = _config.Entries[rowIndex];
                    cur.MinCount = Math.Min(999, cur.MinCount + 1);
                    cur.Normalize(caps.IsCraftable, caps.SupportsQuality && caps.CanNormalDeconstruct);
                    CommitConfig();
                });

            // Max stepper
            string maxLabel = entry.MaxCount.HasValue
                ? entry.MaxCount.Value.ToString(CultureInfo.InvariantCulture)
                : Localization.Get("improvedbots.autobuild.editor.unlimited", "âˆž");
            var maxValueBlock = BuildStepper(
                row,
                widthPx: layout.Max,
                heightPx: rowInnerHeightPx,
                valueText: maxLabel,
                enabled: caps.CanNormalDeconstruct,
                tooltip: caps.CanNormalDeconstruct ? null : Localization.Get("improvedbots.autobuild.tooltip.nodeconstruct", "This item cannot be deconstructed."),
                onMinus: () =>
                {
                    if (_updatingWidgets || rowIndex < 0 || rowIndex >= _config.Entries.Count) { return; }
                    var cur = _config.Entries[rowIndex];
                    if (!cur.MaxCount.HasValue)
                    {
                        cur.MaxCount = Math.Max(cur.MinCount, 10);
                    }
                    else if (cur.MaxCount.Value > cur.MinCount)
                    {
                        cur.MaxCount--;
                    }
                    else
                    {
                        cur.MaxCount = null;
                    }
                    CommitConfig();
                },
                onPlus: () =>
                {
                    if (_updatingWidgets || rowIndex < 0 || rowIndex >= _config.Entries.Count) { return; }
                    var cur = _config.Entries[rowIndex];
                    cur.MaxCount = cur.MaxCount.HasValue
                        ? Math.Min(999, cur.MaxCount.Value + 1)
                        : cur.MinCount;
                    CommitConfig();
                });

            // Include Equipped tickbox (centered inside fixed-width holder)
            var eqTickBox = BuildCenteredTickBox(
                row,
                widthPx: layout.Eq,
                heightPx: rowInnerHeightPx,
                selected: entry.IncludeEquipped,
                enabled: true,
                tooltip: Localization.Get("improvedbots.autobuild.tooltip.includeequipped", "Count items carried by living crew anywhere in the level toward Min."),
                onSelected: selected =>
                {
                    if (_updatingWidgets || rowIndex < 0 || rowIndex >= _config.Entries.Count) { return; }
                    _config.Entries[rowIndex].IncludeEquipped = selected;
                    CommitConfig();
                });

            // Replace Lower Quality tickbox
            bool canQualityReplace = caps.IsCraftable && caps.SupportsQuality && caps.CanNormalDeconstruct;
            var qualityTickBox = BuildCenteredTickBox(
                row,
                widthPx: layout.Quality,
                heightPx: rowInnerHeightPx,
                selected: canQualityReplace && entry.ReplaceLowerQuality,
                enabled: canQualityReplace,
                tooltip: canQualityReplace
                    ? Localization.Get("improvedbots.autobuild.tooltip.replacequality", "Recraft lower-quality items in storage when the best bot has a high enough chance of beating their quality.")
                    : Localization.Get("improvedbots.autobuild.tooltip.noquality", "Quality replacement requires a craftable, deconstructible item with quality tiers."),
                onSelected: selected =>
                {
                    if (_updatingWidgets || rowIndex < 0 || rowIndex >= _config.Entries.Count) { return; }
                    _config.Entries[rowIndex].ReplaceLowerQuality = selected;
                    CommitConfig();
                });

            // Per-item builder: Auto or a pinned crew bot (Build / Q+ only).
            var botDropdown = BuildPreferredBotDropdown(
                row,
                widthPx: layout.BestBot,
                heightPx: rowInnerHeightPx,
                rowIndex,
                entry,
                caps.IsCraftable,
                status,
                crewOptions);

            // Live status badge
            var statusBlock = new GUITextBlock(
                new RectTransform(new Point(layout.Status, rowInnerHeightPx), row.RectTransform, isFixedSize: true),
                rowData.StatusText,
                font: GUIStyle.SmallFont,
                textColor: rowData.StatusColor,
                textAlignment: Alignment.CenterLeft)
            {
                ToolTip = rowData.StatusText
            };

            // Suspend tickbox (far right)
            var suspendTickBox = BuildCenteredTickBox(
                row,
                widthPx: layout.Suspend,
                heightPx: rowInnerHeightPx,
                selected: entry.Suspended,
                enabled: true,
                tooltip: Localization.Get(
                    "improvedbots.autobuild.tooltip.suspend",
                    "Suspend this auto-build order without removing it. Active crafting for this item will be cancelled until resumed."),
                onSelected: selected =>
                {
                    if (_updatingWidgets || rowIndex < 0 || rowIndex >= _config.Entries.Count) { return; }
                    _config.Entries[rowIndex].Suspended = selected;
                    CommitConfig();
                });

            _rowWidgets.Add(new RowWidgets
            {
                EntryKey = entry.EntryKey,
                PrefabId = entry.PrefabId,
                IsCraftable = caps.IsCraftable,
                CanQualityReplace = canQualityReplace,
                BatchAmount = rowData.BatchAmount,
                ItemName = rowData.ItemName,
                RecipeTooltip = rowData.RecipeTooltip,
                HasConfigurableIngredients = hasConfigurableIngredients,
                NameBlock = nameBlock,
                CountsText = countsBlock,
                MinValueText = minValueBlock,
                MaxValueText = maxValueBlock,
                EqTickBox = eqTickBox,
                QualityTickBox = qualityTickBox,
                BotDropdown = botDropdown,
                StatusText = statusBlock,
                SuspendTickBox = suspendTickBox,
                LastPreferredBotCharacterId = entry.PreferredBotCharacterId
            });
        }

        AddInlineAddItemRow(isEmpty: false);
        _entriesList.UpdateScrollBarSize();
        _entriesList.BarScroll = savedScroll;
    }

    private static void AddInlineAddItemRow(bool isEmpty)
    {
        if (_entriesList == null) { return; }

        string label = isEmpty
            ? $"+ {Localization.Get("improvedbots.autobuild.editor.additem", "Add item...")} ({Localization.Get("improvedbots.autobuild.editor.emptyhint", "no items configured yet")})"
            : $"+ {Localization.Get("improvedbots.autobuild.editor.additem", "Add item...")}";

        var addBtn = new GUIButton(
            new RectTransform(new Vector2(1.0f, isEmpty ? 0.13f : 0.10f), _entriesList.Content.RectTransform),
            text: label,
            style: "ListBoxElement")
        {
            TextColor = new Color(175, 225, 185, 255),
            HoverTextColor = Color.White,
            OnClicked = (_, _) =>
            {
                OpenItemPicker();
                return true;
            }
        };
        if (addBtn.TextBlock != null)
        {
            addBtn.TextBlock.TextAlignment = Alignment.Center;
        }
    }

    private static GUITickBox BuildCenteredTickBox(
        GUILayoutGroup parent,
        int widthPx,
        int heightPx,
        bool selected,
        bool enabled,
        string tooltip,
        Action<bool> onSelected)
    {
        var holder = new GUIFrame(
            new RectTransform(new Point(widthPx, heightPx), parent.RectTransform, isFixedSize: true),
            style: null)
        {
            CanBeFocused = false
        };

        var tickBox = new GUITickBox(
            new RectTransform(new Point(24, 24), holder.RectTransform, Anchor.Center, isFixedSize: true),
            string.Empty)
        {
            Selected = selected,
            Enabled = enabled,
            ToolTip = tooltip,
            OnSelected = tb =>
            {
                onSelected(tb.Selected);
                return true;
            }
        };

        int boxSize = Math.Clamp(tickBox.Box.RectTransform.MinSize.Y, 20, Math.Max(20, heightPx - 4));
        tickBox.RectTransform.MinSize = new Point(boxSize, boxSize);
        tickBox.RectTransform.MaxSize = new Point(boxSize, boxSize);
        tickBox.RectTransform.Resize(new Point(boxSize, boxSize), resizeChildren: true);
        return tickBox;
    }

    private static GUITextBlock BuildStepper(
        GUILayoutGroup parent,
        int widthPx,
        int heightPx,
        string valueText,
        bool enabled,
        string? tooltip,
        Action onMinus,
        Action onPlus)
    {
        var holder = new GUIFrame(
            new RectTransform(new Point(widthPx, heightPx), parent.RectTransform, isFixedSize: true),
            style: null)
        {
            CanBeFocused = false
        };

        var group = new GUILayoutGroup(
            new RectTransform(new Point(StepperColumnWidthPx, StepperBtnHeightPx), holder.RectTransform, Anchor.Center, isFixedSize: true),
            isHorizontal: true,
            childAnchor: Anchor.CenterLeft)
        {
            Stretch = false,
            AbsoluteSpacing = StepperGapPx
        };

        CreateInlineButton(group.RectTransform, "-", StepperBtnWidthPx, StepperBtnHeightPx, enabled, tooltip, onMinus);

        var valueBlock = new GUITextBlock(
            new RectTransform(new Point(StepperValueWidthPx, StepperBtnHeightPx), group.RectTransform, isFixedSize: true),
            valueText,
            font: GUIStyle.SmallFont,
            textColor: enabled ? Color.White : Color.Gray,
            textAlignment: Alignment.Center)
        {
            ToolTip = tooltip ?? string.Empty
        };

        CreateInlineButton(group.RectTransform, "+", StepperBtnWidthPx, StepperBtnHeightPx, enabled, tooltip, onPlus);
        return valueBlock;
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
        var btn = new GUIButton(new RectTransform(new Point(widthPx, heightPx), parent, isFixedSize: true), text)
        {
            Enabled = enabled,
            ToolTip = tooltip ?? string.Empty,
            OnClicked = (_, _) => { onClick(); return true; }
        };
        btn.RectTransform.MinSize = Point.Zero;
        btn.Frame.RectTransform.MinSize = Point.Zero;
        btn.RectTransform.Resize(new Point(widthPx, heightPx), resizeChildren: true);
    }

    private static GUIDropDown BuildPreferredBotDropdown(
        GUILayoutGroup row,
        int widthPx,
        int heightPx,
        int rowIndex,
        AutoBuildEntry entry,
        bool enabled,
        AutoBuildEntryStatusSnapshot? status,
        List<CrewBotOption> crewOptions)
    {
        var holder = new GUIFrame(
            new RectTransform(new Point(widthPx, heightPx), row.RectTransform, isFixedSize: true),
            style: null)
        {
            CanBeFocused = false
        };

        int dropdownHeightPx = Math.Clamp(heightPx - 6, ActionBtnHeightPx, 34);
        var dropdown = new GUIDropDown(
            new RectTransform(new Point(widthPx, dropdownHeightPx), holder.RectTransform, Anchor.Center, isFixedSize: true))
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
        var autoData = new BotDropdownData(CharacterKey: null, autoLabel, JobIcon: null, Color.White);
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
            if (_updatingWidgets || rowIndex < 0 || rowIndex >= _config.Entries.Count)
            {
                return false;
            }
            if (data is not BotDropdownData selected)
            {
                return false;
            }

            _config.Entries[rowIndex].PreferredBotCharacterId = selected.CharacterKey;
            if (rowIndex < _rowWidgets.Count)
            {
                _rowWidgets[rowIndex].LastPreferredBotCharacterId = selected.CharacterKey;
            }
            ApplyBotDropdownSelection(dropdown, selected);
            CommitConfig();
            return true;
        };

        return dropdown;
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

            int key = CrewHelpers.GetCharacterKey(bot.Info);
            if (!seen.Add(key)) { continue; }

            string name = bot.Info.DisplayName ?? bot.Name;
            if (string.IsNullOrWhiteSpace(name)) { name = string.Create(CultureInfo.InvariantCulture, $"Bot {key}"); }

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

    private static string FormatBestBotTooltip(AutoBuildEntryStatusSnapshot status)
    {
        var lines = new List<string>();
        if (!string.IsNullOrEmpty(status.BestBuilderName))
        {
            if (status.BestBuilderQuality is { SupportsQuality: true } q)
            {
                lines.Add(string.Create(CultureInfo.InvariantCulture, $"{status.BestBuilderName}: {GetQualityName(0)} {q.ProbQ0 * 100f:0}% / {GetQualityName(1)} {q.ProbQ1 * 100f:0}% / {GetQualityName(2)} {q.ProbQ2 * 100f:0}% / {GetQualityName(3)} {q.ProbQ3 * 100f:0}%"));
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
        return string.Join('\n', lines);
    }

    private static (string Text, Color Color) FormatStatus(AutoBuildEntryStatusSnapshot? status, bool enabled, bool suspended)
    {
        if (suspended)
        {
            return (Localization.Get("improvedbots.autobuild.status.suspended", "Suspended"), Color.Gray);
        }
        if (!enabled)
        {
            return (Localization.Get("improvedbots.autobuild.status.paused", "Paused"), Color.Gray);
        }
        if (status == null || status.Status == AutoBuildStatusCode.Suspended)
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
            AutoBuildStatusCode.FabricatorBusy => (Localization.Get("improvedbots.autobuild.status.fabricatorbusy", "Fabricator busy"), Color.Khaki),
            AutoBuildStatusCode.DeconstructorBusy => (Localization.Get("improvedbots.autobuild.status.deconstructorbusy", "Deconstructor busy"), Color.Khaki),
            AutoBuildStatusCode.RecipeLocked => (Localization.Get("improvedbots.autobuild.status.recipelocked", "Recipe locked"), Color.OrangeRed),
            AutoBuildStatusCode.RetryCooldown => (Localization.GetFormatted("improvedbots.autobuild.status.retrycooldown", ("[seconds]", status.StatusArg ?? "0")).Value, Color.Khaki),
            AutoBuildStatusCode.Paused => (Localization.Get("improvedbots.autobuild.status.paused", "Paused"), Color.Gray),
            AutoBuildStatusCode.EnemiesAboard => (Localization.Get("improvedbots.autobuild.status.enemiesaboard", "Enemies aboard"), Color.Red),
            AutoBuildStatusCode.Suspended => (Localization.Get("improvedbots.autobuild.status.suspended", "Suspended"), Color.Gray),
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

    private static void CommitConfig()
    {
        _config.Normalize();
        AutoBuildNetworking.RequestUpdateConfig(_config.Clone());
    }

    private static void OpenItemPicker()
    {
        ClosePicker();

        var existingKeys = new HashSet<string>(_config.Entries.Select(e => e.EntryKey), StringComparer.OrdinalIgnoreCase);
        var existingDefaultPrefabs = new HashSet<string>(
            _config.Entries.Where(e => e.RecipeHash == 0).Select(e => e.PrefabId),
            StringComparer.OrdinalIgnoreCase);

        var catalog = GetOrBuildPickerCatalog();
        var candidates = new List<PickerCandidate>(catalog.Count);
        for (int i = 0; i < catalog.Count; i++)
        {
            var cand = catalog[i];
            if (existingKeys.Contains(cand.EntryKey)) { continue; }
            if (cand.IsCraftable && cand.IsDefaultRecipe && existingDefaultPrefabs.Contains(cand.PrefabId)) { continue; }
            candidates.Add(cand);
        }

        var modal = new GUIMessageBox(
            Localization.Get("improvedbots.autobuild.editor.additem", "Add item..."),
            string.Empty,
            [Localization.Get("improvedbots.autobuild.editor.close", "Close")],
            relativeSize: new Vector2(0.62f, 0.70f),
            minSize: new Point(620, 460))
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
                : candidates.Where(c =>
                    c.DisplayName.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                    c.Prefab.Name.Value.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                    c.Prefab.Identifier.Value.Contains(q, StringComparison.OrdinalIgnoreCase))
                    .Take(120);

            foreach (var cand in filtered)
            {
                var prefab = cand.Prefab;
                string tooltipText = cand.IsCraftable && !string.IsNullOrEmpty(cand.IngredientsSummary)
                    ? $"{cand.DisplayName}\n{cand.IngredientsSummary}"
                    : cand.DisplayName;

                var btn = new GUIButton(
                    new RectTransform(new Vector2(1.0f, 0.10f), resultsList.Content.RectTransform),
                    style: "ListBoxElement")
                {
                    ToolTip = tooltipText,
                    OnClicked = (_, _) =>
                    {
                        var defaultExcluded = cand.IsCraftable
                            ? AutoBuildHelpers.GetDefaultExcludedIngredientIds(prefab, cand.RecipeHash)
                            : null;
                        var newEntry = new AutoBuildEntry(
                            prefab.Identifier.Value,
                            minCount: cand.IsCraftable ? 1 : 0,
                            maxCount: null,
                            includeEquipped: false,
                            replaceLowerQuality: false,
                            recipeHash: cand.RecipeHash,
                            excludedIngredientIds: defaultExcluded);
                        newEntry.Normalize(cand.IsCraftable, cand.SupportsQualityReplace);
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
                    new RectTransform(new Vector2(0.48f, 1.0f), row.RectTransform),
                    cand.DisplayName,
                    textAlignment: Alignment.CenterLeft)
                {
                    CanBeFocused = false
                };

                string rightHint = cand.IsCraftable
                    ? (!string.IsNullOrEmpty(cand.IngredientsSummary) ? cand.IngredientsSummary : prefab.Identifier.Value)
                    : Localization.Get("improvedbots.autobuild.picker.decononly", "[Deconstruct only]");

                new GUITextBlock(
                    new RectTransform(new Vector2(0.38f, 1.0f), row.RectTransform),
                    rightHint,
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
            [
                TextManager.Get("ok").Fallback("Save"),
                TextManager.Get("cancel").Fallback("Cancel")
            ],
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
        _pickerModal?.Close();
        _pickerModal = null;
    }

    private static void CloseSavePresetModal()
    {
        _savePresetModal?.Close();
        _savePresetModal = null;
    }

    private static void ApplyNameBlockAppearance(
        GUITextBlock nameBlock,
        string itemName,
        string recipeTooltip,
        AutoBuildEntry entry,
        bool hasConfigurableIngredients,
        bool hasBatchWarning)
    {
        bool isFiltered = hasConfigurableIngredients && entry.ExcludedIngredientIds.Count > 0;

        if (!string.Equals(nameBlock.Text.SanitizedValue, itemName, StringComparison.Ordinal))
        {
            nameBlock.Text = itemName;
        }

        var tooltipLines = new List<string>(4);
        if (!string.IsNullOrEmpty(recipeTooltip))
        {
            tooltipLines.Add(recipeTooltip);
        }

        if (isFiltered)
        {
            var excludedNames = new List<string>(entry.ExcludedIngredientIds.Count);
            foreach (string id in entry.ExcludedIngredientIds.Order(StringComparer.OrdinalIgnoreCase))
            {
                if (ItemPrefab.Prefabs.TryGet(id.ToIdentifier(), out var exPrefab) && !string.IsNullOrWhiteSpace(exPrefab.Name.Value))
                {
                    excludedNames.Add(exPrefab.Name.Value);
                }
                else
                {
                    excludedNames.Add(id);
                }
            }

            tooltipLines.Add(Localization.GetFormatted(
                "improvedbots.autobuild.tooltip.excludedingredients",
                ("[items]", string.Join(", ", excludedNames))).Value);
        }

        if (hasConfigurableIngredients)
        {
            tooltipLines.Add(Localization.Get(
                "improvedbots.autobuild.tooltip.clickingredients",
                "Click to choose allowed ingredients."));
        }

        if (hasBatchWarning)
        {
            tooltipLines.Add(Localization.GetFormatted(
                "improvedbots.autobuild.tooltip.batchwarning",
                ("[batch]", Math.Max(1, _rowWidgets.Find(w => w.NameBlock == nameBlock)?.BatchAmount ?? 1).ToString(CultureInfo.InvariantCulture))).Value);
            nameBlock.TextColor = Color.Orange;
        }
        else if (isFiltered)
        {
            nameBlock.TextColor = Color.Yellow;
        }
        else if (hasConfigurableIngredients)
        {
            nameBlock.TextColor = Color.LightSkyBlue;
        }
        else
        {
            nameBlock.TextColor = GUIStyle.TextColorNormal;
        }

        string tooltip = tooltipLines.Count > 0 ? string.Join('\n', tooltipLines) : itemName;
        nameBlock.ToolTip = tooltip;
        if (nameBlock.Parent is GUIButton btn)
        {
            btn.ToolTip = tooltip;
        }
    }

    private static void OpenIngredientFilterModal(int entryIndex)
    {
        if (entryIndex < 0 || entryIndex >= _config.Entries.Count) { return; }

        var entry = _config.Entries[entryIndex];
        ItemPrefab.Prefabs.TryGet(entry.PrefabId.ToIdentifier(), out var prefab);
        if (prefab == null) { return; }

        var slots = AutoBuildHelpers.GetConfigurableIngredientSlots(prefab, entry.RecipeHash);
        if (slots.Count == 0) { return; }

        var recipe = AutoBuildHelpers.FindRecipeByHash(prefab, entry.RecipeHash);
        string itemName = !string.IsNullOrWhiteSpace(recipe?.DisplayName.Value)
            ? recipe.DisplayName.Value
            : prefab.Name.Value;

        var groups = new List<ItemFilterGroup>(slots.Count);
        for (int i = 0; i < slots.Count; i++)
        {
            groups.Add(new ItemFilterGroup(slots[i].Label, slots[i].Prefabs));
        }

        string entryKey = entry.EntryKey;
        ItemFilterModal.Open(
            Localization.GetFormatted("improvedbots.autobuild.ingredients.title", ("[item]", itemName)),
            Localization.Get(
                "improvedbots.autobuild.ingredients.hint",
                "Uncheck items you do not want bots to use for this entry."),
            groups,
            entry.ExcludedIngredientIds,
            requireAtLeastOnePerGroup: true,
            onApply: excluded =>
            {
                if (entryIndex >= 0 && entryIndex < _config.Entries.Count &&
                    string.Equals(_config.Entries[entryIndex].EntryKey, entryKey, StringComparison.OrdinalIgnoreCase))
                {
                    _config.Entries[entryIndex].SetExcludedIngredients(excluded);
                    CommitConfig();
                }
            });
    }

#if DEBUG
    /// <summary>Opens the editor if needed and toggles pause through the same commit path as the status button.</summary>
    internal static void ToggleEnabledForTesting()
    {
        if (_window == null) { Open(); }
        _config.Enabled = !_config.Enabled;
        CommitConfig();
    }

    /// <summary>Opens the editor if needed and adds an entry through the same commit path as the item picker.</summary>
    internal static void AddEntryForTesting(string prefabId)
    {
        if (_window == null) { Open(); }
        var entry = new AutoBuildEntry(prefabId, minCount: 1);
        entry.Normalize();
        _config.AddOrUpdateEntry(entry);
        CommitConfig();
    }

    /// <summary>Opens the editor if needed and saves a named preset through the same path as Save As.</summary>
    internal static void SavePresetForTesting(string name)
    {
        if (_window == null) { Open(); }
        string id = AutoBuildRegistry.CreateUniquePresetId(name);
        var preset = AutoBuildPreset.FromConfig(id, name, _config);
        _selectedPresetId = id;
        AutoBuildNetworking.RequestUpsertPreset(preset);
    }

    /// <summary>Opens the editor if needed and loads a preset through the same path as the Load button.</summary>
    internal static void LoadPresetForTesting(string presetId)
    {
        if (_window == null) { Open(); }
        _selectedPresetId = presetId;
        AutoBuildNetworking.RequestLoadPreset(presetId);
    }

    /// <summary>Opens the editor if needed and deletes a preset through the same path as the Delete button.</summary>
    internal static void DeletePresetForTesting(string presetId)
    {
        if (_window == null) { Open(); }
        _selectedPresetId = presetId;
        AutoBuildNetworking.RequestDeletePreset(presetId);
        _selectedPresetId = null;
    }

    /// <summary>Opens the editor if needed and commits a new quality threshold.</summary>
    internal static void SetQualityThresholdForTesting(int percent)
    {
        if (_window == null) { Open(); }
        _config.QualityThresholdPercent = percent;
        CommitConfig();
    }
#endif
}