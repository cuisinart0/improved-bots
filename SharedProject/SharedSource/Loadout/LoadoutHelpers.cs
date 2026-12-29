using System;
using System.Collections.Generic;
using System.Linq;
using ImprovedBots.Core.Loadout;
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;

namespace ImprovedBots.Loadout;

/// <summary>
/// Barotrauma-specific adapters for prefab slot/tag inspection, source filtering, hazard/enemy guards,
/// and character inventory snapshotting.
/// </summary>
public static class LoadoutHelpers
{
    private static readonly object CacheLock = new();
    private static readonly Dictionary<Identifier, InvSlotType> PrefabSlotCache = new();
    private static readonly Dictionary<Identifier, bool> TwoHandedWeaponCache = new();
    private static readonly Dictionary<Identifier, bool> NonPocketableTwoHandedCache = new();
    private static readonly Identifier MobileBatteryTag = "mobilebattery".ToIdentifier();
    private static readonly Identifier OxygenSourceTag = "oxygensource".ToIdentifier();
    private static readonly HashSet<string> BatteryOrOxygenIds = new(StringComparer.OrdinalIgnoreCase)
    {
        "batterycell",
        "fulguriumbatterycell",
        "oxygentank",
        "oxygenitetank"
    };

    public static InvSlotType ToInvSlotType(this LoadoutSlot slot) => slot switch
    {
        LoadoutSlot.Backpack => InvSlotType.Bag,
        LoadoutSlot.Headgear => InvSlotType.Head,
        LoadoutSlot.Outer => InvSlotType.OuterClothes,
        LoadoutSlot.Inner => InvSlotType.InnerClothes,
        LoadoutSlot.Headset => InvSlotType.Headset,
        _ => InvSlotType.None
    };

    public static LoadoutSlot? FromInvSlotType(InvSlotType invSlot) => invSlot switch
    {
        InvSlotType.Bag => LoadoutSlot.Backpack,
        InvSlotType.Head => LoadoutSlot.Headgear,
        InvSlotType.OuterClothes => LoadoutSlot.Outer,
        InvSlotType.InnerClothes => LoadoutSlot.Inner,
        InvSlotType.Headset => LoadoutSlot.Headset,
        _ => null
    };

    public static void ClearCaches()
    {
        lock (CacheLock)
        {
            PrefabSlotCache.Clear();
            TwoHandedWeaponCache.Clear();
            NonPocketableTwoHandedCache.Clear();
        }
    }

    public static bool IsBatteryOrOxygen(Item item)
    {
        if (item?.Prefab == null) { return false; }
        if (BatteryOrOxygenIds.Contains(item.Prefab.Identifier.Value)) { return true; }
        return item.HasTag(MobileBatteryTag) || item.HasTag(OxygenSourceTag);
    }

    public static bool IsIdCard(ItemPrefab? prefab)
    {
        if (prefab == null) { return false; }
        if (Core.Loadout.Loadout.IsForbiddenPrefabId(prefab.Identifier.Value)) { return true; }
        if (prefab.Tags.Contains("identitycard".ToIdentifier()) || prefab.Tags.Contains("idcard".ToIdentifier())) { return true; }
        return (GetPrefabAllowedSlots(prefab) & InvSlotType.Card) != InvSlotType.None;
    }

    public static bool IsPickableNonIdCardPrefab(ItemPrefab? prefab)
    {
        if (prefab == null || prefab.HideInMenus || IsIdCard(prefab)) { return false; }
        return GetPrefabAllowedSlots(prefab) != InvSlotType.None;
    }

    public static bool IsTwoHandedWeapon(string? prefabId)
    {
        if (string.IsNullOrWhiteSpace(prefabId)) { return false; }
        return ItemPrefab.Prefabs.TryGet(prefabId.ToIdentifier(), out var prefab) && IsTwoHandedWeapon(prefab);
    }

    public static bool IsTwoHandedWeapon(ItemPrefab? prefab)
    {
        if (prefab == null || prefab.Identifier.IsEmpty) { return false; }

        lock (CacheLock)
        {
            if (TwoHandedWeaponCache.TryGetValue(prefab.Identifier, out bool cached))
            {
                return cached;
            }
        }

        bool isTwoHanded =
            (GetPrefabAllowedSlots(prefab) & InvSlotType.Any) == InvSlotType.None &&
            HasTwoHandedSlotCombo(prefab, depth: 0) &&
            IsWeaponPrefab(prefab, depth: 0);

        lock (CacheLock)
        {
            TwoHandedWeaponCache[prefab.Identifier] = isTwoHanded;
        }
        return isTwoHanded;
    }

    public static bool IsNonPocketableTwoHanded(string? prefabId)
    {
        if (string.IsNullOrWhiteSpace(prefabId)) { return false; }
        return ItemPrefab.Prefabs.TryGet(prefabId.ToIdentifier(), out var prefab) && IsNonPocketableTwoHanded(prefab);
    }

    public static bool IsNonPocketableTwoHanded(ItemPrefab? prefab)
    {
        if (prefab == null || prefab.Identifier.IsEmpty) { return false; }

        lock (CacheLock)
        {
            if (NonPocketableTwoHandedCache.TryGetValue(prefab.Identifier, out bool cached))
            {
                return cached;
            }
        }

        bool isNonPocketableTwoHanded =
            (GetPrefabAllowedSlots(prefab) & InvSlotType.Any) == InvSlotType.None &&
            HasTwoHandedSlotCombo(prefab, depth: 0);

        lock (CacheLock)
        {
            NonPocketableTwoHandedCache[prefab.Identifier] = isNonPocketableTwoHanded;
        }
        return isNonPocketableTwoHanded;
    }

    public static bool CanUseBagSlot(string? prefabId)
    {
        if (string.IsNullOrWhiteSpace(prefabId)) { return false; }
        return ItemPrefab.Prefabs.TryGet(prefabId.ToIdentifier(), out var prefab) && CanUseBagSlot(prefab);
    }

    public static bool CanUseBagSlot(ItemPrefab? prefab)
    {
        if (prefab == null) { return false; }
        return (GetPrefabAllowedSlots(prefab) & InvSlotType.Bag) != InvSlotType.None;
    }

    private static bool HasTwoHandedSlotCombo(ItemPrefab prefab, int depth)
    {
        if (depth > 4) { return false; }

        var config = prefab.ConfigElement;
        if (config != null)
        {
            foreach (var child in config.Elements())
            {
                string elemName = child.Name.LocalName.ToLowerInvariant();
                bool isHoldOrWear = elemName is "pickable" or "holdable" or "wearable" or "meleeweapon" or "idcard";
                string? slotsAttr = child.GetAttributeString("slots", null);

                if (!isHoldOrWear && string.IsNullOrEmpty(slotsAttr))
                {
                    continue;
                }

                if (child.GetAttributeBool("canbepicked", true) == false || child.GetAttributeBool("pickable", true) == false)
                {
                    continue;
                }

                if (string.IsNullOrWhiteSpace(slotsAttr))
                {
                    continue;
                }

                foreach (string combo in slotsAttr.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    bool hasLeft = false;
                    bool hasRight = false;
                    foreach (string part in combo.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    {
                        if (string.Equals(part, "bothhands", StringComparison.OrdinalIgnoreCase))
                        {
                            return true;
                        }
                        if (string.Equals(part, "lefthand", StringComparison.OrdinalIgnoreCase))
                        {
                            hasLeft = true;
                        }
                        else if (string.Equals(part, "righthand", StringComparison.OrdinalIgnoreCase))
                        {
                            hasRight = true;
                        }
                    }

                    if (hasLeft && hasRight)
                    {
                        return true;
                    }
                }
            }
        }

        if (!prefab.VariantOf.IsEmpty && ItemPrefab.Prefabs.TryGet(prefab.VariantOf, out var parent))
        {
            return HasTwoHandedSlotCombo(parent, depth + 1);
        }

        return false;
    }

    private static bool IsWeaponPrefab(ItemPrefab prefab, int depth)
    {
        if (depth > 4) { return false; }
        if (prefab.Tags.Contains("instrument".ToIdentifier())) { return false; }
        if (prefab.Tags.Contains(Tags.Weapon)) { return true; }

        var config = prefab.ConfigElement;
        if (config != null)
        {
            foreach (var child in config.Elements())
            {
                string elemName = child.Name.LocalName.ToLowerInvariant();
                if (elemName is "rangedweapon" or "meleeweapon")
                {
                    return true;
                }
            }
        }

        if (!prefab.VariantOf.IsEmpty && ItemPrefab.Prefabs.TryGet(prefab.VariantOf, out var parent))
        {
            return IsWeaponPrefab(parent, depth + 1);
        }

        return false;
    }

    private static readonly InvSlotType[] BagSlotOnly = [InvSlotType.Bag];

    /// <summary>
    /// Slings a bag-eligible held item (e.g., shotgun, assault rifle) into the character's empty
    /// <see cref="InvSlotType.Bag"/> slot to free hands without dropping the item on the floor.
    /// </summary>
    public static bool TrySlingToEmptyBagSlot(Character character, Item item)
    {
        var inv = character?.Inventory;
        if (inv == null || item == null || item.Removed || item.Prefab == null) { return false; }
        if (inv.GetItemInLimbSlot(InvSlotType.Bag) != null) { return false; }
        if ((GetPrefabAllowedSlots(item.Prefab) & InvSlotType.Bag) == InvSlotType.None) { return false; }
        return inv.TryPutItem(item, character, BagSlotOnly, createNetworkEvent: true);
    }

    public static InvSlotType GetPrefabAllowedSlots(ItemPrefab? prefab)
    {
        if (prefab == null || prefab.Identifier.IsEmpty) { return InvSlotType.None; }

        lock (CacheLock)
        {
            if (PrefabSlotCache.TryGetValue(prefab.Identifier, out var cached))
            {
                return cached;
            }
        }

        InvSlotType slots = ExtractSlotsUncached(prefab, depth: 0);
        lock (CacheLock)
        {
            PrefabSlotCache[prefab.Identifier] = slots;
        }
        return slots;
    }

    private static InvSlotType ExtractSlotsUncached(ItemPrefab prefab, int depth)
    {
        if (depth > 4) { return InvSlotType.None; }

        InvSlotType combined = InvSlotType.None;
        var config = prefab.ConfigElement;
        if (config != null)
        {
            foreach (var child in config.Elements())
            {
                string elemName = child.Name.LocalName.ToLowerInvariant();
                bool isHoldOrWear = elemName is "pickable" or "holdable" or "wearable" or "meleeweapon" or "idcard";
                string? slotsAttr = child.GetAttributeString("slots", null);

                if (!isHoldOrWear && string.IsNullOrEmpty(slotsAttr))
                {
                    continue;
                }

                if (child.GetAttributeBool("canbepicked", true) == false || child.GetAttributeBool("pickable", true) == false)
                {
                    continue;
                }

                if (string.IsNullOrWhiteSpace(slotsAttr))
                {
                    if (isHoldOrWear)
                    {
                        combined |= InvSlotType.Any;
                    }
                    continue;
                }

                foreach (string combo in slotsAttr.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    foreach (string part in combo.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    {
                        if (string.Equals(part, "bothhands", StringComparison.OrdinalIgnoreCase))
                        {
                            combined |= InvSlotType.LeftHand | InvSlotType.RightHand;
                        }
                        else if (Enum.TryParse<InvSlotType>(part, ignoreCase: true, out var parsed))
                        {
                            combined |= parsed;
                        }
                    }
                }
            }
        }

        if (combined == InvSlotType.None && !prefab.VariantOf.IsEmpty &&
            ItemPrefab.Prefabs.TryGet(prefab.VariantOf, out var parent))
        {
            combined = ExtractSlotsUncached(parent, depth + 1);
        }

        return combined;
    }

    public static HashSet<Submarine> GetAllowedSubmarines(Character bot)
    {
        var result = new HashSet<Submarine>();
        FillAllowedSubmarines(bot, result);
        return result;
    }

    public static void FillAllowedSubmarines(Character? bot, HashSet<Submarine> destination)
    {
        destination.Clear();
        if (bot == null || bot.Removed) { return; }

        Submarine? root = null;
        if (Submarine.MainSub != null &&
            !Submarine.MainSub.Info.IsOutpost &&
            Submarine.MainSub.TeamID == bot.TeamID)
        {
            root = Submarine.MainSub;
        }
        else if (Submarine.MainSubs != null)
        {
            var mainSubs = Submarine.MainSubs;
            for (int i = 0; i < mainSubs.Length; i++)
            {
                var s = mainSubs[i];
                if (s != null && !s.Info.IsOutpost && s.Info.IsPlayer && s.TeamID == bot.TeamID)
                {
                    root = s;
                    break;
                }
            }
        }

        if (root == null && bot.Submarine != null &&
            !bot.Submarine.Info.IsOutpost &&
            bot.Submarine.Info.IsPlayer &&
            bot.Submarine.TeamID == bot.TeamID)
        {
            root = bot.Submarine;
        }

        if (root == null) { return; }

        destination.Add(root);
        foreach (var connected in root.GetConnectedSubs())
        {
            if (connected != null &&
                !connected.Info.IsOutpost &&
                connected.Info.IsPlayer &&
                connected.TeamID == bot.TeamID)
            {
                destination.Add(connected);
            }
        }
    }

    public static bool HasEnemiesAboard(HashSet<Submarine> allowedSubs, Character bot)
    {
        if (allowedSubs.Count == 0) { return false; }

        var chars = Character.CharacterList;
        for (int i = 0; i < chars.Count; i++)
        {
            var other = chars[i];
            if (other == null || other.Removed || other.IsDead || other.IsUnconscious || other.IsHandcuffed) { continue; }
            if (other.Submarine == null || !allowedSubs.Contains(other.Submarine)) { continue; }
            if (!Character.IsOnFriendlyTeam(bot, other))
            {
                return true;
            }
        }
        return false;
    }

    public static void CollectEnemyHulls(Character bot, HashSet<Hull> destination)
    {
        destination.Clear();
        if (bot == null) { return; }

        var chars = Character.CharacterList;
        for (int i = 0; i < chars.Count; i++)
        {
            var other = chars[i];
            if (other == null || other.Removed || other.IsDead || other.IsUnconscious || other.IsHandcuffed) { continue; }
            var hull = other.CurrentHull;
            if (hull == null) { continue; }
            if (!Character.IsOnFriendlyTeam(bot, other))
            {
                destination.Add(hull);
            }
        }
    }

    public static bool HullHasEnemy(Hull? hull, Character bot)
    {
        if (hull == null) { return false; }
        var chars = Character.CharacterList;
        for (int i = 0; i < chars.Count; i++)
        {
            var other = chars[i];
            if (other == null || other.Removed || other.IsDead || other.IsUnconscious || other.IsHandcuffed) { continue; }
            if (other.CurrentHull != hull) { continue; }
            if (!Character.IsOnFriendlyTeam(bot, other))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Allocation-free check used by <see cref="LoadoutObjective.GetPriority"/>.
    /// Sets <paramref name="shouldClearState"/> when the bot is no longer an eligible AI bot on an allowed submarine
    /// (e.g., player takeover, removed, or left the sub).
    /// </summary>
    public static bool ShouldSkipBotFast(Character? bot, bool isGearUp, out bool shouldClearState)
    {
        shouldClearState = false;
        if (bot == null || bot.Removed || !bot.IsBot || bot.IsPlayer)
        {
            shouldClearState = true;
            return true;
        }
        if (bot.IsDead || bot.IsUnconscious || bot.Stun > 0f || bot.IsRagdolled || bot.IsHandcuffed) { return true; }
        if (bot.AIController is not HumanAIController) { return true; }

#if CLIENT
        if (Character.Controlled == bot)
        {
            shouldClearState = true;
            return true;
        }
#endif

        if (!IsBotOnAllowedSub(bot, out Submarine? root))
        {
            shouldClearState = true;
            return true;
        }

        if (!isGearUp && root != null && HasEnemiesAboardFast(root, bot))
        {
            return true;
        }

        return false;
    }

    private static bool IsBotOnAllowedSub(Character bot, out Submarine? root)
    {
        root = null;
        var botSub = bot.Submarine;
        if (botSub == null) { return false; }

        if (Submarine.MainSub != null &&
            !Submarine.MainSub.Info.IsOutpost &&
            Submarine.MainSub.TeamID == bot.TeamID)
        {
            root = Submarine.MainSub;
        }
        else if (Submarine.MainSubs != null)
        {
            var mainSubs = Submarine.MainSubs;
            for (int i = 0; i < mainSubs.Length; i++)
            {
                var s = mainSubs[i];
                if (s != null && !s.Info.IsOutpost && s.Info.IsPlayer && s.TeamID == bot.TeamID)
                {
                    root = s;
                    break;
                }
            }
        }

        if (root == null &&
            !botSub.Info.IsOutpost &&
            botSub.Info.IsPlayer &&
            botSub.TeamID == bot.TeamID)
        {
            root = botSub;
        }

        if (root == null) { return false; }
        if (botSub == root) { return true; }
        if (botSub.Info.IsOutpost || !botSub.Info.IsPlayer || botSub.TeamID != bot.TeamID) { return false; }

        foreach (var connected in root.GetConnectedSubs())
        {
            if (connected == botSub) { return true; }
        }
        return false;
    }

    private static bool HasEnemiesAboardFast(Submarine root, Character bot)
    {
        var chars = Character.CharacterList;
        for (int i = 0; i < chars.Count; i++)
        {
            var other = chars[i];
            if (other == null || other.Removed || other.IsDead || other.IsUnconscious || other.IsHandcuffed) { continue; }
            var otherSub = other.Submarine;
            if (otherSub == null) { continue; }

            bool onAllowedSub = otherSub == root;
            if (!onAllowedSub && !otherSub.Info.IsOutpost && otherSub.Info.IsPlayer && otherSub.TeamID == bot.TeamID)
            {
                foreach (var connected in root.GetConnectedSubs())
                {
                    if (connected == otherSub)
                    {
                        onAllowedSub = true;
                        break;
                    }
                }
            }

            if (onAllowedSub && !Character.IsOnFriendlyTeam(bot, other))
            {
                return true;
            }
        }
        return false;
    }

    public static bool ShouldSkipBot(Character? bot, bool isGearUp, out HashSet<Submarine> allowedSubs)
    {
        allowedSubs = new HashSet<Submarine>();
        return ShouldSkipBot(bot, isGearUp, allowedSubs);
    }

    public static bool ShouldSkipBot(Character? bot, bool isGearUp, HashSet<Submarine> allowedSubsBuffer)
    {
        allowedSubsBuffer.Clear();
        if (bot == null || bot.Removed || !bot.IsBot || bot.IsDead || bot.IsPlayer) { return true; }
        if (bot.IsUnconscious || bot.Stun > 0f || bot.IsRagdolled || bot.IsHandcuffed) { return true; }
        if (bot.AIController is not HumanAIController) { return true; }

#if CLIENT
        if (Character.Controlled == bot) { return true; }
#endif

        FillAllowedSubmarines(bot, allowedSubsBuffer);
        if (bot.Submarine == null || !allowedSubsBuffer.Contains(bot.Submarine)) { return true; }
        if (!isGearUp && HasEnemiesAboard(allowedSubsBuffer, bot)) { return true; }
        return false;
    }

    public static bool IsHullHazardous(Hull? hull, Character bot)
    {
        if (hull == null) { return true; }
        if (hull.FireCount > 0) { return true; }

        if (hull.LethalPressure > 0f)
        {
            if (!HumanAIController.HasDivingSuit(bot, conditionPercentage: 1f, requireOxygenTank: true))
            {
                return true;
            }
        }

        if (bot.AIController is HumanAIController hai && hai.NeedsDivingGear(hull, out bool needsSuit))
        {
            bool hasGear = needsSuit
                ? HumanAIController.HasDivingSuit(bot, conditionPercentage: 1f, requireOxygenTank: true)
                : HumanAIController.HasDivingGear(bot, conditionPercentage: 1f, requireOxygenTank: true);
            if (!hasGear)
            {
                return true;
            }
        }
        else if (hull.WaterPercentage > 50f &&
                 !HumanAIController.HasDivingGear(bot, conditionPercentage: 1f, requireOxygenTank: true))
        {
            return true;
        }

        return false;
    }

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

    public static bool IsAllowedSource(Item item, Character bot, HashSet<Submarine> allowedSubs)
    {
        if (item == null || item.Removed || item.Prefab == null) { return false; }
        if (item.Submarine == null || !allowedSubs.Contains(item.Submarine)) { return false; }
        if (item.Illegitimate || item.HasBallastFloraInHull) { return false; }
        if (Core.Loadout.Loadout.IsForbiddenPrefabId(item.Prefab.Identifier.Value)) { return false; }
        if (Item.DeconstructItems.Contains(item)) { return false; }

        if (!HasUnattachedPickable(item)) { return false; }
        if (!item.HasAccess(bot)) { return false; }

        Entity? rootOwner = item.GetRootInventoryOwner();
        if (rootOwner is Character) { return false; }

        if (rootOwner is Item rootItem)
        {
            if (rootItem.Removed || !rootItem.IsInteractable(bot)) { return false; }
            if (rootItem.Submarine == null || !allowedSubs.Contains(rootItem.Submarine)) { return false; }
        }

        for (Item? container = item.Container; container != null; container = container.Container)
        {
            if (!container.HasAccess(bot)) { return false; }
            if (container.HasTag(Tags.DontTakeItems) || container.HasTag(Tags.DontTakeItemsUnlessEmergency)) { return false; }
            if (container.IsClaimedByBallastFlora) { return false; }

            var containerComp = container.GetComponent<ItemContainer>();
            if (containerComp != null && !containerComp.HasRequiredItems(bot, addMessage: false)) { return false; }

            if (IsDisallowedContainerDevice(container)) { return false; }
        }

        return true;
    }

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

    private static bool IsDisallowedContainerDevice(Item container)
    {
        if (container.HasTag(Tags.DivingGear) ||
            container.HasTag(Tags.HeavyDivingGear) ||
            container.HasTag(Tags.LightDivingGear) ||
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

    public static List<ItemSnapshot> BuildInventorySnapshots(Character bot)
    {
        var snapshots = new List<ItemSnapshot>();
        if (bot?.Inventory == null) { return snapshots; }

        var directSlotsByItem = new Dictionary<ushort, LoadoutSlot>();
        for (int i = 0; i < bot.Inventory.Capacity; i++)
        {
            var slotType = bot.Inventory.SlotTypes[i];
            var mapped = FromInvSlotType(slotType);
            if (mapped == null) { continue; }

            foreach (var slotItem in bot.Inventory.GetItemsAt(i))
            {
                if (slotItem != null)
                {
                    directSlotsByItem[slotItem.ID] = mapped.Value;
                }
            }
        }

        var allItems = bot.Inventory.FindAllItems(recursive: true);
        var activeOrderToolIds = GetActiveOrderProtectedItemIds(bot, allItems);

        for (int i = 0; i < allItems.Count; i++)
        {
            var item = allItems[i];
            if (item == null || item.Removed || item.Prefab == null) { continue; }

            string prefabId = item.Prefab.Identifier.Value;
            LoadoutSlot? equippedSlot = directSlotsByItem.TryGetValue(item.ID, out var slot) ? slot : null;

            bool isBatOrOxy = IsBatteryOrOxygen(item);
            bool isProtected =
                IsIdCard(item.Prefab) ||
                activeOrderToolIds.Contains(item.ID) ||
                bot.Inventory.IsInLimbSlot(item, InvSlotType.Card);

            snapshots.Add(new ItemSnapshot(
                ItemId: item.ID,
                PrefabId: prefabId,
                Quality: item.Quality,
                ConditionPercentage: item.ConditionPercentage,
                EquippedSlot: equippedSlot,
                IsBatteryOrOxygen: isBatOrOxy,
                IsProtectedFromDrop: isProtected));
        }

        return snapshots;
    }

    public static bool IsItemProtectedByActiveOrder(Character bot, Item item)
    {
        if (bot.AIController is not HumanAIController hai) { return false; }
        var currentOrder = hai.ObjectiveManager.CurrentOrder;
        if (currentOrder != null && DoesOrderProtectItem(currentOrder.Identifier, item))
        {
            return true;
        }

        var currentOrders = hai.ObjectiveManager.CurrentOrders;
        for (int i = 0; i < currentOrders.Count; i++)
        {
            var order = currentOrders[i];
            if (order == null) { continue; }
            if (DoesOrderProtectItem(order.Identifier, item) ||
                (order.Objective != null && DoesOrderProtectItem(order.Objective.Identifier, item)))
            {
                return true;
            }
        }

        return false;
    }

    private static bool DoesOrderProtectItem(Identifier orderId, Item item)
    {
        if (orderId.IsEmpty) { return false; }
        if (orderId.Contains("leak") && (item.HasTag("weldingequipment".ToIdentifier()) || item.Prefab.Identifier == "weldingtool" || item.Prefab.Identifier == "weldingfueltank"))
        {
            return true;
        }
        if (orderId.Contains("repair") && (item.HasTag("wrench".ToIdentifier()) || item.HasTag("screwdriver".ToIdentifier()) || item.Prefab.Identifier == "wrench" || item.Prefab.Identifier == "screwdriver"))
        {
            return true;
        }
        if (orderId.Contains("rescue") && item.HasTag(Tags.MedicalItem))
        {
            return true;
        }
        if ((orderId.Contains("fight") || orderId.Contains("weapons")) && (item.HasTag(Tags.Weapon) || HasWeaponComponent(item)))
        {
            return true;
        }
        if (orderId.Contains("extinguish") && (item.Prefab.Identifier == "extinguisher" || item.HasTag("extinguisher".ToIdentifier())))
        {
            return true;
        }
        return false;
    }

    private static HashSet<ushort> GetActiveOrderProtectedItemIds(Character bot, List<Item> allOwned)
    {
        var protectedIds = new HashSet<ushort>();
        var right = bot.Inventory?.GetItemInLimbSlot(InvSlotType.RightHand);
        if (right != null) { protectedIds.Add(right.ID); }
        var left = bot.Inventory?.GetItemInLimbSlot(InvSlotType.LeftHand);
        if (left != null) { protectedIds.Add(left.ID); }

        if (bot.AIController is not HumanAIController hai) { return protectedIds; }

        var currentObj = hai.ObjectiveManager.CurrentObjective;
        var currentOrder = hai.ObjectiveManager.CurrentOrder;
        bool hasAnyOrder = currentOrder != null || hai.ObjectiveManager.CurrentOrders.Count > 0;
        if (!hasAnyOrder && currentObj is AIObjectiveIdle) { return protectedIds; }

        // Protect items targeted or required by active/ordered vanilla objectives (repair, leaks, fire, medical, combat).
        if (hasAnyOrder)
        {
            foreach (var item in allOwned)
            {
                if (item != null && IsItemProtectedByActiveOrder(bot, item))
                {
                    protectedIds.Add(item.ID);
                }
            }
        }

        return protectedIds;
    }

    private static bool HasWeaponComponent(Item item)
    {
        var comps = item.Components;
        for (int i = 0; i < comps.Count; i++)
        {
            string name = comps[i].GetType().Name;
            if (name is "RangedWeapon" or "MeleeWeapon")
            {
                return true;
            }
        }
        return false;
    }
}
