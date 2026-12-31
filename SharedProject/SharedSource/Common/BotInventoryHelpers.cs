using System;
using System.Collections.Generic;
using Barotrauma;

namespace ImprovedBots.Common;

/// <summary>
/// Shared prefab slot classification, handedness/bulkiness checks, and hand-to-pocket/bag stowing helpers.
/// </summary>
public static class BotInventoryHelpers
{
    private static readonly object CacheLock = new();
    private static readonly Dictionary<Identifier, InvSlotType> PrefabSlotCache = new();
    private static readonly InvSlotType[] BagSlotOnly = [InvSlotType.Bag];

    public static void ClearCaches()
    {
        lock (CacheLock)
        {
            PrefabSlotCache.Clear();
        }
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

    public static bool IsUnstorableOrBulky(Item item)
    {
        if (item == null || item.Removed) { return true; }
        return !item.AllowedSlots.Contains(InvSlotType.Any);
    }

    public static bool RequiresBothHands(Item item)
    {
        if (item == null || item.Removed) { return false; }

        bool hasBothHands = false;
        bool hasSingleHand = false;
        if (item.AllowedSlots is HashSet<InvSlotType> slotSet)
        {
            foreach (var slot in slotSet)
            {
                if (slot.HasFlag(CharacterInventory.HandSlots))
                {
                    hasBothHands = true;
                }
                else if (slot is InvSlotType.LeftHand or InvSlotType.RightHand or InvSlotType.Any)
                {
                    hasSingleHand = true;
                }
            }
        }
        else
        {
            foreach (var slot in item.AllowedSlots)
            {
                if (slot.HasFlag(CharacterInventory.HandSlots))
                {
                    hasBothHands = true;
                }
                else if (slot is InvSlotType.LeftHand or InvSlotType.RightHand or InvSlotType.Any)
                {
                    hasSingleHand = true;
                }
            }
        }

        return hasBothHands && !hasSingleHand;
    }

    public static bool FitsInSingleHand(Item item)
    {
        if (item == null || item.Removed) { return false; }
        if (item.AllowedSlots is HashSet<InvSlotType> slotSet)
        {
            foreach (var slot in slotSet)
            {
                if (slot is InvSlotType.LeftHand or InvSlotType.RightHand or InvSlotType.Any)
                {
                    return true;
                }
            }
            return false;
        }

        foreach (var slot in item.AllowedSlots)
        {
            if (slot is InvSlotType.LeftHand or InvSlotType.RightHand or InvSlotType.Any)
            {
                return true;
            }
        }
        return false;
    }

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

    /// <summary>
    /// Attempts to stow a single held item into an <see cref="InvSlotType.Any"/> pocket,
    /// then an empty <see cref="InvSlotType.Bag"/> slot, then an optional fallback container item.
    /// </summary>
    public static bool TryStowHeldItem(Character bot, Item? held, Item? fallbackContainerItem = null)
    {
        if (bot?.Inventory == null || held == null || held.Removed) { return false; }

        if (held.AllowedSlots.Contains(InvSlotType.Any) && bot.TryPutItemInAnySlot(held))
        {
            return true;
        }

        if (bot.Inventory.GetItemInLimbSlot(InvSlotType.Bag) == null)
        {
            if (TrySlingToEmptyBagSlot(bot, held) ||
                (held.AllowedSlots.Contains(InvSlotType.Bag) && bot.TryPutItemInBag(held)))
            {
                return true;
            }
        }

        if (held.AllowedSlots.Contains(InvSlotType.Any) &&
            fallbackContainerItem?.OwnInventory != null &&
            fallbackContainerItem != held &&
            !fallbackContainerItem.Removed)
        {
            return fallbackContainerItem.OwnInventory.TryPutItem(held, bot, createNetworkEvent: true);
        }

        return false;
    }

    public static void TryStowHandItems(Character bot, Item? fallbackContainerItem = null)
    {
        var inv = bot?.Inventory;
        if (inv == null) { return; }

        Item? right = inv.GetItemInLimbSlot(InvSlotType.RightHand);
        TryStowHeldItem(bot!, right, fallbackContainerItem);

        Item? left = inv.GetItemInLimbSlot(InvSlotType.LeftHand);
        if (left != right)
        {
            TryStowHeldItem(bot!, left, fallbackContainerItem);
        }
    }

    /// <summary>
    /// If the bot has an empty Bag slot and is holding a weapon that only fits in Bag (not Any pockets),
    /// stows that weapon into the Bag slot so hands are freed without dropping it.
    /// </summary>
    public static bool TryStowBagEligibleHeldWeapon(Character bot)
    {
        if (bot?.Inventory == null || bot.Inventory.GetItemInLimbSlot(InvSlotType.Bag) != null)
        {
            return false;
        }

        if (TryStowBagEligibleHeldWeaponSlot(bot, bot.Inventory.GetItemInLimbSlot(InvSlotType.RightHand)))
        {
            return true;
        }

        var left = bot.Inventory.GetItemInLimbSlot(InvSlotType.LeftHand);
        return left != bot.Inventory.GetItemInLimbSlot(InvSlotType.RightHand) &&
               TryStowBagEligibleHeldWeaponSlot(bot, left);
    }

    private static bool TryStowBagEligibleHeldWeaponSlot(Character bot, Item? held)
    {
        if (held == null || held.Removed || held.Prefab == null || !held.HasTag(Tags.Weapon))
        {
            return false;
        }

        var allowed = GetPrefabAllowedSlots(held.Prefab);
        if ((allowed & InvSlotType.Any) == InvSlotType.None)
        {
            return TrySlingToEmptyBagSlot(bot, held);
        }

        return false;
    }

    /// <summary>
    /// Returns true if the bot is holding an item in either hand that cannot be stowed into an available
    /// <see cref="InvSlotType.Any"/> pocket OR an empty <see cref="InvSlotType.Bag"/> slot.
    /// </summary>
    public static bool HasUnstowableHeldItem(Character bot)
    {
        if (bot?.Inventory == null) { return false; }

        bool bagEmpty = bot.Inventory.GetItemInLimbSlot(InvSlotType.Bag) == null;
        var right = bot.Inventory.GetItemInLimbSlot(InvSlotType.RightHand);
        if (IsHeldItemUnstowable(bot, right, bagEmpty))
        {
            return true;
        }

        var left = bot.Inventory.GetItemInLimbSlot(InvSlotType.LeftHand);
        return left != right && IsHeldItemUnstowable(bot, left, bagEmpty);
    }

    private static bool IsHeldItemUnstowable(Character bot, Item? held, bool bagEmpty)
    {
        if (held == null || held.Removed) { return false; }

        bool canFitAny = held.AllowedSlots.Contains(InvSlotType.Any) && bot.Inventory.IsAnySlotAvailable(held);
        bool canFitBag = held.AllowedSlots.Contains(InvSlotType.Bag) && bagEmpty;
        return !canFitAny && !canFitBag;
    }

    public enum InventoryWalkAction
    {
        Continue,
        SkipChildren,
        Stop
    }

    public delegate InventoryWalkAction InventoryItemVisitor<TState>(
        Item item,
        Inventory parentInventory,
        ref TState state);

    /// <summary>
    /// Allocation-free recursive walk over a character or item <see cref="Inventory"/>
    /// with two-handed slot deduplication at depth 0. Returns <c>true</c> if stopped early.
    /// </summary>
    public static bool WalkInventory<TState>(
        Inventory? inv,
        ref TState state,
        InventoryItemVisitor<TState> visitor,
        int maxDepth = 4) =>
        inv != null && WalkInventoryRecursive(inv, ref state, visitor, depth: 0, maxDepth);

    private static bool WalkInventoryRecursive<TState>(
        Inventory inv,
        ref TState state,
        InventoryItemVisitor<TState> visitor,
        int depth,
        int maxDepth)
    {
        if (depth > maxDepth) { return false; }

        int leftHandSlot = -1;
        Item? rightHandItem = null;
        if (depth == 0 && inv is CharacterInventory charInv)
        {
            leftHandSlot = charInv.FindLimbSlot(InvSlotType.LeftHand);
            rightHandItem = charInv.GetItemInLimbSlot(InvSlotType.RightHand);
        }

        for (int i = 0; i < inv.Capacity; i++)
        {
            var items = inv.GetItemsAt(i);
            if (items is IReadOnlyList<Item> slotItems)
            {
                for (int j = 0; j < slotItems.Count; j++)
                {
                    var item = slotItems[j];
                    if (item == null || item.Removed) { continue; }
                    if (i == leftHandSlot && item == rightHandItem) { continue; }
                    if (VisitItemRecursive(item, inv, ref state, visitor, depth, maxDepth))
                    {
                        return true;
                    }
                }
            }
            else
            {
                foreach (var item in items)
                {
                    if (item == null || item.Removed) { continue; }
                    if (i == leftHandSlot && item == rightHandItem) { continue; }
                    if (VisitItemRecursive(item, inv, ref state, visitor, depth, maxDepth))
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    private static bool VisitItemRecursive<TState>(
        Item item,
        Inventory parentInv,
        ref TState state,
        InventoryItemVisitor<TState> visitor,
        int depth,
        int maxDepth)
    {
        var action = visitor(item, parentInv, ref state);
        if (action == InventoryWalkAction.Stop) { return true; }
        if (action == InventoryWalkAction.SkipChildren) { return false; }

        var ownInvs = item.OwnInventories;
        if (ownInvs != null)
        {
            for (int k = 0; k < ownInvs.Length; k++)
            {
                if (WalkInventoryRecursive(ownInvs[k], ref state, visitor, depth + 1, maxDepth))
                {
                    return true;
                }
            }
        }

        return false;
    }
}
