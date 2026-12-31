using System;
using System.Collections.Generic;
using System.Reflection;
using Barotrauma;
using HarmonyLib;
using Microsoft.Xna.Framework;

namespace ImprovedBots.Client.UI;

/// <summary>
/// Visual and interaction description for a single small badge rendered on a crew-list row.
/// </summary>
internal readonly record struct CrewListBadge(
    Sprite Sprite,
    Color Color,
    LocalizedString ToolTip,
    Func<Character, bool>? OnRightClick = null);

/// <summary>
/// Provider registered with <see cref="CrewListBadgeManager"/> to display an optional badge per crew member.
/// </summary>
internal sealed class CrewListBadgeProvider
{
    public required string Id { get; init; }
    public required string UserData { get; init; }
    public int Order { get; init; }
    public required Func<Character, CrewListBadge?> Resolve { get; init; }
}

/// <summary>
/// Reusable client HUD component that patches <see cref="CrewManager.AddCharacterToCrewList"/> once
/// and renders zero or more ordered side-by-side badges inside each crew row's <c>extraicons</c> frame
/// with event-driven updates and zero per-frame allocations.
/// </summary>
internal static class CrewListBadgeManager
{
    public const string BadgeStripUserData = "improvedbots.crewlist.badges";

    private static readonly FieldInfo? CrewListField = AccessTools.Field(typeof(CrewManager), "crewList");
    private static readonly List<CrewListBadgeProvider> Providers = new();

    private static Harmony? _harmony;

    public static void Apply()
    {
        if (_harmony != null) { return; }

        _harmony = new Harmony("ImprovedBots.Client.CrewListBadgeManager");

        var addCharacterMethod = AccessTools.Method(
            typeof(CrewManager),
            nameof(CrewManager.AddCharacterToCrewList),
            new[] { typeof(Character) });
        if (addCharacterMethod != null)
        {
            _harmony.Patch(
                addCharacterMethod,
                postfix: new HarmonyMethod(typeof(CrewListBadgeManager), nameof(AddCharacterToCrewListPostfix)));
        }

        RefreshAll();
    }

    public static void Remove()
    {
        RemoveAllBadgeStrips();
        Providers.Clear();

        _harmony?.UnpatchSelf();
        _harmony = null;
    }

    public static void RegisterProvider(CrewListBadgeProvider provider)
    {
        if (provider == null) { return; }

        Providers.RemoveAll(p => string.Equals(p.Id, provider.Id, StringComparison.Ordinal));
        Providers.Add(provider);
        Providers.Sort(static (a, b) =>
        {
            int orderCmp = a.Order.CompareTo(b.Order);
            return orderCmp != 0 ? orderCmp : string.CompareOrdinal(a.Id, b.Id);
        });

        RefreshAll();
    }

    public static void UnregisterProvider(string providerId)
    {
        if (string.IsNullOrEmpty(providerId)) { return; }

        CrewListBadgeProvider? removed = null;
        for (int i = 0; i < Providers.Count; i++)
        {
            if (string.Equals(Providers[i].Id, providerId, StringComparison.Ordinal))
            {
                removed = Providers[i];
                Providers.RemoveAt(i);
                break;
            }
        }

        if (removed != null)
        {
            RemoveBadgeChildrenForUserData(removed.UserData);
            RefreshAll();
        }
    }

    public static void RefreshAll()
    {
        var crewList = GetCrewListBox();
        if (crewList == null) { return; }

        foreach (var child in crewList.Content.Children)
        {
            if (child?.UserData is Character character)
            {
                SyncRowBadges(child, character);
            }
        }
    }

    public static void RefreshCharacter(Character? character)
    {
        if (character == null) { return; }

        var crewList = GetCrewListBox();
        if (crewList == null) { return; }

        foreach (var child in crewList.Content.Children)
        {
            if (ReferenceEquals(child?.UserData, character))
            {
                SyncRowBadges(child, character);
                break;
            }
        }
    }

    private static GUIListBox? GetCrewListBox()
    {
        var crewManager = GameMain.GameSession?.CrewManager;
        if (crewManager == null) { return null; }
        return CrewListField?.GetValue(crewManager) as GUIListBox;
    }

    private static void AddCharacterToCrewListPostfix(Character character, GUIComponent __result)
    {
        if (__result == null || character == null) { return; }
        SyncRowBadges(__result, character);
    }

    private static void SyncRowBadges(GUIComponent rowComponent, Character character)
    {
        var extraIcons = FindExtraIconsFrame(rowComponent);
        if (extraIcons == null) { return; }

        var strip = extraIcons.GetChildByUserData(BadgeStripUserData) as GUILayoutGroup;
        if (Providers.Count == 0)
        {
            if (strip != null) { strip.Visible = false; }
            return;
        }

        if (strip == null)
        {
            strip = new GUILayoutGroup(
                new RectTransform(Vector2.One, extraIcons.RectTransform, Anchor.CenterRight),
                isHorizontal: true,
                childAnchor: Anchor.CenterRight)
            {
                CanBeFocused = false,
                Stretch = false,
                RelativeSpacing = 0.04f,
                UserData = BadgeStripUserData
            };
        }

        bool anyVisible = false;
        for (int i = 0; i < Providers.Count; i++)
        {
            var provider = Providers[i];
            var badge = provider.Resolve(character);
            var badgeImage = strip.GetChildByUserData(provider.UserData) as GUIImage;

            if (!badge.HasValue || badge.Value.Sprite == null)
            {
                if (badgeImage != null)
                {
                    badgeImage.Visible = false;
                }
                continue;
            }

            var b = badge.Value;
            if (badgeImage == null)
            {
                badgeImage = new GUIImage(
                    new RectTransform(new Vector2(0.85f), strip.RectTransform, Anchor.CenterRight, scaleBasis: ScaleBasis.Smallest),
                    b.Sprite,
                    scaleToFit: true)
                {
                    CanBeFocused = true,
                    UserData = provider.UserData
                };
            }

            badgeImage.Sprite = b.Sprite;
            badgeImage.Color = b.Color;
            badgeImage.HoverColor = b.Color;
            badgeImage.PressedColor = b.Color;
            badgeImage.SelectedColor = b.Color;
            badgeImage.ToolTip = b.ToolTip;
            badgeImage.OnSecondaryClicked = b.OnRightClick != null
                ? (_, _) => b.OnRightClick(character)
                : null;
            badgeImage.Visible = true;
            anyVisible = true;
        }

        strip.Visible = anyVisible;
        if (anyVisible)
        {
            strip.Recalculate();
        }
    }

    private static void RemoveBadgeChildrenForUserData(string userData)
    {
        var crewList = GetCrewListBox();
        if (crewList == null) { return; }

        foreach (var child in crewList.Content.Children)
        {
            var strip = FindExtraIconsFrame(child)?.GetChildByUserData(BadgeStripUserData);
            var existing = strip?.GetChildByUserData(userData);
            if (existing != null && strip != null)
            {
                strip.RemoveChild(existing);
            }
        }
    }

    private static void RemoveAllBadgeStrips()
    {
        var crewList = GetCrewListBox();
        if (crewList == null) { return; }

        foreach (var child in crewList.Content.Children)
        {
            var extraIcons = FindExtraIconsFrame(child);
            var strip = extraIcons?.GetChildByUserData(BadgeStripUserData);
            if (strip != null && extraIcons != null)
            {
                extraIcons.RemoveChild(strip);
            }
        }
    }

    private static GUIComponent? FindExtraIconsFrame(GUIComponent? rowComponent) =>
        rowComponent?
            .FindChild(static c => c is GUILayoutGroup)?
            .GetChildByUserData("extraicons");
}
