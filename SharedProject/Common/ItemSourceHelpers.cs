using ImprovedBots.Common.Items;
using Barotrauma;
using Barotrauma.Items.Components;
using ImprovedBots.Loadout;
using ImprovedBots.Scheduling;

namespace ImprovedBots.Common;

/// <summary>
/// Shared allocation-free onboard item source, container-device, and wearable exclusion checks.
/// </summary>
public static class ItemSourceHelpers
{
    private static readonly HashSet<string> DisallowedComponentTypeNames = new(StringComparer.Ordinal)
    {
        "Fabricator",
        "Deconstructor",
        "ResearchStation",
        "GeneticResearchStation",
        "Reactor",
        "Turret",
        "RangedWeapon",
        "MeleeWeapon",
        "RepairTool",
        "Sonar",
        "StatusHUD",
        "Propulsion",
        "WifiComponent",
        "CustomInterface",
        "Projectile"
    };

    /// <summary>
    /// Allocation-free check for whether <paramref name="item"/> has at least one pickable, unattached <see cref="Pickable"/> component.
    /// </summary>
    public static bool HasUnattachedPickable(Item item)
    {
        var components = item.Components;
        for (int i = 0; i < components.Count; i++)
        {
            if (components[i] is Pickable p && p.CanBePicked && !p.IsAttached)
            {
                return true;
            }
        }
        return false;
    }

    public static bool IsInsideWearableOrDivingGear(Item item)
    {
        Item? parent = item.Container;
        while (parent != null)
        {
            if (DivingSuit.IsAnyDivingGear(parent) ||
                parent.GetComponent<Wearable>() != null)
            {
                return true;
            }
            parent = parent.Container;
        }
        return false;
    }

    public static bool IsDisallowedContainerDevice(Item container)
    {
        if (DivingSuit.IsAnyDivingGear(container) ||
            container.HasTag("turretammosource".ToIdentifier()) ||
            container.HasTag("depthchargeammosource".ToIdentifier()) ||
            container.HasTag("railgunammo".ToIdentifier()) ||
            container.HasTag("depthchargeammo".ToIdentifier()))
        {
            return true;
        }

        // Handheld lights (flashlight, etc.) hold batteries and must not count as sources.
        // Fixture cabinets may also have decorative LightComponents (e.g. Home & Harbor
        // descendantbasicstorage on DAV Knuckleduster) and those must remain allowed.
        if (container.GetComponent<LightComponent>() != null &&
            container.GetComponent<Holdable>() != null)
        {
            return true;
        }

        var comps = container.Components;
        for (int i = 0; i < comps.Count; i++)
        {
            var comp = comps[i];
            if (comp is ItemContainer or LightComponent or Pickable or Holdable or Repairable or ConnectionPanel)
            {
                continue;
            }
            if (comp is Fabricator or Deconstructor or ReactorBase or Turret or RangedWeapon or RepairTool)
            {
                return true;
            }
            string typeName = comp.GetType().Name;
            if (typeName == "MeleeWeapon" && container.HasTag("mobilecontainer".ToIdentifier()))
            {
                continue;
            }
            if (DisallowedComponentTypeNames.Contains(typeName))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Baseline onboard pickable check shared by storage-count and bot-pickup filters.
    /// Excludes removed/illegitimate/flora-affected items, items marked for deconstruction,
    /// non-pickable fixtures, and items currently owned by a character.
    /// </summary>
    public static bool IsOnboardStorageCandidate(Item? item, HashSet<Submarine> allowedSubs, out Entity? rootOwner)
    {
        rootOwner = null;
        if (item == null || item.Removed || item.Prefab == null) { return false; }
        if (item.Submarine == null || !allowedSubs.Contains(item.Submarine)) { return false; }
        if (item.Illegitimate || item.HasBallastFloraInHull) { return false; }
        if (Item.DeconstructItems.Contains(item)) { return false; }
        if (!HasUnattachedPickable(item)) { return false; }

        rootOwner = item.GetRootInventoryOwner();
        if (rootOwner is Character) { return false; }

        if (rootOwner is Item rootItem)
        {
            if (rootItem.Removed || rootItem.Submarine == null || !allowedSubs.Contains(rootItem.Submarine))
            {
                return false;
            }
        }

        return true;
    }

    public static bool IsAllowedBotSource(Item? item, Character bot, HashSet<Submarine> allowedSubs)
    {
        if (!IsOnboardStorageCandidate(item, allowedSubs, out Entity? rootOwner)) { return false; }
        if (!item!.HasAccess(bot)) { return false; }

        if (rootOwner is Item rootItem && !rootItem.IsInteractable(bot))
        {
            return false;
        }

        if (!AreParentContainersAccessible(
                item,
                bot,
                requireDontTakeTags: true,
                allowDisallowedDevices: false,
                checkLockedInventory: false,
                checkRequiredItems: true))
        {
            return false;
        }

        return true;
    }

    public static bool AreParentContainersAccessible(
        Item item,
        Character bot,
        bool requireDontTakeTags,
        bool allowDisallowedDevices,
        bool checkLockedInventory = false,
        bool checkRequiredItems = true,
        Func<Item, bool>? allowDisallowedContainer = null)
    {
        for (Item? container = item.Container; container != null; container = container.Container)
        {
            if (!container.HasAccess(bot)) { return false; }
            if (checkLockedInventory && container.ParentInventory?.Locked == true) { return false; }
            if (requireDontTakeTags &&
                (container.HasTag(Tags.DontTakeItems) || container.HasTag(Tags.DontTakeItemsUnlessEmergency)))
            {
                return false;
            }
            if (container.IsClaimedByBallastFlora) { return false; }

            if (checkRequiredItems)
            {
                var containerComp = container.GetComponent<ItemContainer>();
                if (containerComp != null && !containerComp.HasRequiredItems(bot, addMessage: false)) { return false; }
            }

            if (!allowDisallowedDevices &&
                IsDisallowedContainerDevice(container) &&
                (allowDisallowedContainer == null || !allowDisallowedContainer(container)))
            {
                return false;
            }
        }

        return true;
    }

    public static bool IsAvailableIndexedSourceForBot(
        in ItemIndex.IndexedItem entry,
        Character bot,
        HashSet<Submarine> allowedSubs,
        double now,
        bool checkReservation = true)
    {
        if (!IsAllowedBotSource(entry.Item, bot, allowedSubs)) { return false; }
        if (HullSafetyHelpers.IsHullUnsafeForBot(entry.Hull, bot)) { return false; }
        if (checkReservation && LoadoutCoordinator.Reservations.IsReservedByOther(entry.Item.ID, bot.ID, now)) { return false; }
        return true;
    }
}