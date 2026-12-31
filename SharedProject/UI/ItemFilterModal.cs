#if CLIENT
#nullable enable

using Barotrauma;
using ImprovedBots.Core.Common;
using Microsoft.Xna.Framework;

namespace ImprovedBots.UI;

public readonly record struct ItemFilterGroup(string Label, IReadOnlyList<ItemPrefab> Prefabs);

/// <summary>
/// Reusable modal dialog for excluding item prefabs across one or more groups.
/// Used by both the Auto-Build ingredient filter and the Auto-Deconstruct delivery crate filter.
/// </summary>
public static class ItemFilterModal
{
    private static GUIMessageBox? _modal;
    private static Action? _onClosed;

    public static bool IsOpen => _modal != null;

    public static void Close()
    {
        if (_modal == null) { return; }

        var closed = _onClosed;
        _onClosed = null;
        _modal.Close();
        _modal = null;
        closed?.Invoke();
    }

    public static bool TryHandleEscape()
    {
        if (_modal == null) { return false; }
        Close();
        return true;
    }

    public static void Open(
        LocalizedString title,
        LocalizedString hint,
        IReadOnlyList<ItemFilterGroup> groups,
        IEnumerable<string> initialExcludedIds,
        bool requireAtLeastOnePerGroup,
        Action<HashSet<string>> onApply,
        Action? onClosed = null)
    {
        Close();
        if (groups == null || groups.Count == 0) { return; }

        _onClosed = onClosed;

        var modal = new GUIMessageBox(
            title,
            string.Empty,
            [],
            relativeSize: new Vector2(0.46f, 0.62f),
            minSize: new Point(520, 420))
        {
            DrawOnTop = true
        };
        modal.Content.RelativeSpacing = 0.015f;

        var workingExcluded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (initialExcludedIds != null)
        {
            foreach (string raw in initialExcludedIds)
            {
                string id = ItemExclusionList.NormalizeId(raw);
                if (id.Length > 0)
                {
                    workingExcluded.Add(id);
                }
            }
        }

        var tickBoxes = new List<(string PrefabId, GUITickBox TickBox)>();
        var groupHeaders = new List<(ItemFilterGroup Group, GUITextBlock Label)>();
        GUIButton? applyButton = null;

        string lastAllowedTooltip = Localization.Get(
            "improvedbots.autobuild.ingredients.lastallowed",
            "At least one option must remain enabled for this ingredient.");

        void RefreshTickBoxes()
        {
            for (int i = 0; i < tickBoxes.Count; i++)
            {
                var (id, tb) = tickBoxes[i];
                tb.Selected = !workingExcluded.Contains(id);
            }

            bool allGroupsHaveAllowed = true;
            for (int g = 0; g < groupHeaders.Count; g++)
            {
                var (group, labelBlock) = groupHeaders[g];
                bool hasAllowed = false;
                for (int p = 0; p < group.Prefabs.Count; p++)
                {
                    string id = ItemExclusionList.NormalizeId(group.Prefabs[p].Identifier.Value);
                    if (!workingExcluded.Contains(id))
                    {
                        hasAllowed = true;
                        break;
                    }
                }

                if (requireAtLeastOnePerGroup && !hasAllowed)
                {
                    allGroupsHaveAllowed = false;
                    labelBlock.TextColor = Color.Orange;
                }
                else
                {
                    labelBlock.TextColor = GUIStyle.TextColorBright;
                }
            }

            if (applyButton != null)
            {
                applyButton.Enabled = !requireAtLeastOnePerGroup || allGroupsHaveAllowed;
                applyButton.ToolTip = applyButton.Enabled ? string.Empty : lastAllowedTooltip;
            }
        }

        var topBar = new GUILayoutGroup(
            new RectTransform(new Vector2(1.0f, 0.09f), modal.Content.RectTransform),
            isHorizontal: true,
            childAnchor: Anchor.CenterLeft)
        {
            Stretch = true,
            RelativeSpacing = 0.02f
        };

        new GUITextBlock(
            new RectTransform(new Vector2(0.74f, 1.0f), topBar.RectTransform),
            hint,
            font: GUIStyle.SmallFont,
            wrap: true,
            textAlignment: Alignment.CenterLeft);

        new GUIButton(
            new RectTransform(new Vector2(0.24f, 0.85f), topBar.RectTransform),
            Localization.Get("improvedbots.autobuild.ingredients.allowall", "Allow all"))
        {
            OnClicked = (_, _) =>
            {
                workingExcluded.Clear();
                RefreshTickBoxes();
                return true;
            }
        };

        var listBox = new GUIListBox(new RectTransform(new Vector2(1.0f, 0.77f), modal.Content.RectTransform))
        {
            KeepSpaceForScrollBar = true
        };

        var footer = new GUILayoutGroup(
            new RectTransform(new Vector2(1.0f, 0.09f), modal.Content.RectTransform),
            isHorizontal: true,
            childAnchor: Anchor.CenterRight)
        {
            RelativeSpacing = 0.02f
        };

        new GUIFrame(new RectTransform(new Vector2(0.56f, 1.0f), footer.RectTransform), style: null)
        {
            CanBeFocused = false
        };

        applyButton = new GUIButton(
            new RectTransform(new Vector2(0.20f, 0.88f), footer.RectTransform),
            Localization.Get("improvedbots.autobuild.ingredients.apply", "Apply"))
        {
            OnClicked = (_, _) =>
            {
                var result = new HashSet<string>(workingExcluded, StringComparer.OrdinalIgnoreCase);
                Close();
                onApply?.Invoke(result);
                return true;
            }
        };

        new GUIButton(
            new RectTransform(new Vector2(0.20f, 0.88f), footer.RectTransform),
            TextManager.Get("cancel").Fallback("Cancel"))
        {
            OnClicked = (_, _) =>
            {
                Close();
                return true;
            }
        };

        modal.Content.Recalculate();
        listBox.UpdateDimensions();

        const int rowHeightPx = 34;
        const int headerHeightPx = 32;
        const int iconSizePx = 24;
        int contentWidthPx = Math.Max(200, listBox.Content.Rect.Width);
        string allowAllText = Localization.Get("improvedbots.autobuild.ingredients.allowall", "Allow all");
        string excludeAllText = Localization.Get("improvedbots.autobuild.ingredients.excludeall", "Exclude all");

        for (int g = 0; g < groups.Count; g++)
        {
            var group = groups[g];
            var groupPrefabIds = group.Prefabs
                .Select(p => ItemExclusionList.NormalizeId(p.Identifier.Value))
                .Where(id => id.Length > 0)
                .ToList();

            var headerRow = new GUILayoutGroup(
                new RectTransform(new Point(contentWidthPx, headerHeightPx), listBox.Content.RectTransform),
                isHorizontal: true,
                childAnchor: Anchor.CenterLeft)
            {
                Stretch = false,
                AbsoluteSpacing = 6
            };

            const int btnWidthPx = 96;
            int labelWidthPx = Math.Max(100, contentWidthPx - (btnWidthPx * 2) - 24);
            var labelBlock = new GUITextBlock(
                new RectTransform(new Point(labelWidthPx, headerHeightPx), headerRow.RectTransform, isFixedSize: true),
                group.Label,
                font: GUIStyle.SubHeadingFont,
                textColor: GUIStyle.TextColorBright,
                textAlignment: Alignment.CenterLeft)
            {
                CanBeFocused = false
            };
            groupHeaders.Add((group, labelBlock));

            new GUIButton(
                new RectTransform(new Point(btnWidthPx, headerHeightPx - 6), headerRow.RectTransform, isFixedSize: true),
                allowAllText,
                style: "GUIButtonSmall")
            {
                OnClicked = (_, _) =>
                {
                    for (int i = 0; i < groupPrefabIds.Count; i++)
                    {
                        workingExcluded.Remove(groupPrefabIds[i]);
                    }
                    RefreshTickBoxes();
                    return true;
                }
            };

            new GUIButton(
                new RectTransform(new Point(btnWidthPx, headerHeightPx - 6), headerRow.RectTransform, isFixedSize: true),
                excludeAllText,
                style: "GUIButtonSmall")
            {
                OnClicked = (_, _) =>
                {
                    for (int i = 0; i < groupPrefabIds.Count; i++)
                    {
                        workingExcluded.Add(groupPrefabIds[i]);
                    }
                    RefreshTickBoxes();
                    return true;
                }
            };

            for (int p = 0; p < group.Prefabs.Count; p++)
            {
                var prefab = group.Prefabs[p];
                string prefabId = ItemExclusionList.NormalizeId(prefab.Identifier.Value);

                var rowFrame = new GUIFrame(
                    new RectTransform(new Point(contentWidthPx, rowHeightPx), listBox.Content.RectTransform),
                    style: "ListBoxElement")
                {
                    CanBeFocused = false
                };

                var row = new GUILayoutGroup(
                    new RectTransform(new Vector2(0.96f, 0.88f), rowFrame.RectTransform, Anchor.Center),
                    isHorizontal: true,
                    childAnchor: Anchor.CenterLeft)
                {
                    AbsoluteSpacing = 8
                };

                Sprite? icon = prefab.InventoryIcon ?? prefab.Sprite;
                if (icon != null)
                {
                    new GUIImage(
                        new RectTransform(new Point(iconSizePx, iconSizePx), row.RectTransform, isFixedSize: true),
                        icon,
                        scaleToFit: true)
                    {
                        Color = prefab.InventoryIconColor,
                        CanBeFocused = false
                    };
                }
                else
                {
                    new GUIFrame(
                        new RectTransform(new Point(iconSizePx, iconSizePx), row.RectTransform, isFixedSize: true),
                        style: null)
                    {
                        CanBeFocused = false
                    };
                }

                var tb = new GUITickBox(
                    new RectTransform(new Vector2(0.85f, 1.0f), row.RectTransform),
                    prefab.Name.Value)
                {
                    Selected = !workingExcluded.Contains(prefabId),
                    OnSelected = box =>
                        {
                            if (box.Selected)
                            {
                                workingExcluded.Remove(prefabId);
                            }
                            else
                            {
                                workingExcluded.Add(prefabId);
                            }
                            RefreshTickBoxes();
                            return true;
                        }
                };

                tickBoxes.Add((prefabId, tb));
            }
        }

        RefreshTickBoxes();
        _modal = modal;
    }
}
#endif