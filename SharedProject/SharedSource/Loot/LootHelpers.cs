using System;
using System.Collections.Generic;
using System.Linq;
using ImprovedBots.Common;
using ImprovedBots.Core.Loot;
using ImprovedBots.Core.Looting;
using ImprovedBots.Loadout;
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;

namespace ImprovedBots.Loot;

/// <summary>
/// Barotrauma adapters for tagged-item eligibility, container vs. individual item enumeration,
/// target grouping, and reach checks. Shared sub/slot/transfer/suit helpers live in <see cref="BotLootAndReturnHelpers"/>.
/// </summary>
public static class LootHelpers
{
    public static Submarine? GetRootSubmarine(Item? item)
    {
        if (item == null || item.Removed) { return null; }
        Item root = item.RootContainer ?? item;
        return root.Submarine ?? item.Submarine;
    }

    public static Hull? GetRootHull(Item? item)
    {
        if (item == null || item.Removed) { return null; }
        Item root = item.RootContainer ?? item;
        return root.CurrentHull ?? item.CurrentHull;
    }

    public static Vector2 GetRootWorldPosition(Item item)
    {
        Item root = item.RootContainer ?? item;
        return root.WorldPosition;
    }

    public static bool IsOwnedByLivingCharacter(Item? item)
    {
        if (item == null || item.Removed) { return false; }
        Item root = item.RootContainer ?? item;
        return root.ParentInventory?.Owner is Character c && !c.Removed && !c.IsDead;
    }

    public static Character? GetOwningDeadCharacter(Item? item)
    {
        if (item == null || item.Removed) { return null; }
        Item root = item.RootContainer ?? item;
        return root.ParentInventory?.Owner is Character c && !c.Removed && c.IsDead ? c : null;
    }

    public static bool IsCorpseOnAllowedSub(Character? corpse, HashSet<Submarine> allowedSubs)
    {
        if (corpse == null || corpse.Removed) { return true; }

        Submarine? sub = corpse.Submarine;
        return sub != null && allowedSubs.Contains(sub);
    }

    /// <summary>
    /// Whole corpses cannot be tagged — open the corpse inventory and tag individual items instead.
    /// </summary>
    public static bool CanTagCorpseForLooting(Character? corpse, Character? actor) => false;

    public static bool IsItemOnAllowedSub(Item? item, HashSet<Submarine> allowedSubs)
    {
        if (item == null || item.Removed) { return true; }

        Submarine? rootSub = GetRootSubmarine(item);
        return rootSub != null && allowedSubs.Contains(rootSub);
    }

    public static HashSet<Submarine> GetPlayerAllowedSubmarines(Character? actor)
    {
        var subs = new HashSet<Submarine>();
        FillPlayerAllowedSubmarines(actor, subs);
        return subs;
    }

    public static void FillPlayerAllowedSubmarines(Character? actor, HashSet<Submarine> destination)
    {
        if (actor != null && !actor.Removed)
        {
            LoadoutHelpers.FillAllowedSubmarines(actor, destination);
            return;
        }

        destination.Clear();
        if (Submarine.MainSub != null)
        {
            destination.Add(Submarine.MainSub);
            foreach (var docked in Submarine.MainSub.GetConnectedSubs())
            {
                if (docked != null && docked.TeamID == Submarine.MainSub.TeamID && !docked.Info.IsOutpost)
                {
                    destination.Add(docked);
                }
            }
        }
    }

    /// <summary>
    /// Returns true if <paramref name="item"/> can be tagged via the contextual radial menu:
    /// off the player's own allowed subs (friendly outposts are allowed), not carried by a living character,
    /// pickable, and <b>not</b> a storage container (tag items inside containers/corpses instead).
    /// </summary>
    public static bool CanTagForLooting(Item? item, Character? actor)
    {
        if (item == null || item.Removed || !item.IsPlayerTeamInteractable || item.IsHidden || item.IsStuckInHandSlot)
        {
            return false;
        }

        if (IsOwnedByLivingCharacter(item))
        {
            return false;
        }

        // Whole cabinets/crates/shelves/ammo racks are not taggable — open them and tag contents.
        if (BotLootAndReturnHelpers.IsStorageContainerItem(item, out _))
        {
            return false;
        }

        var allowedSubs = GetPlayerAllowedSubmarines(actor);
        if (IsItemOnAllowedSub(item, allowedSubs))
        {
            return false;
        }

        return item.GetComponent<Pickable>() != null;
    }

    public static List<ushort> GetTagTargetIds(Item item, bool includeStack)
    {
        var ids = new List<ushort>(4);
        if (item == null || item.Removed) { return ids; }

        if (includeStack && item.ParentInventory != null)
        {
            int slotIndex = item.ParentInventory.FindIndex(item);
            if (slotIndex >= 0)
            {
                foreach (Item stacked in item.ParentInventory.GetItemsAt(slotIndex))
                {
                    if (stacked != null && !stacked.Removed)
                    {
                        ids.Add(stacked.ID);
                    }
                }
                if (ids.Count > 0) { return ids; }
            }
        }

        ids.Add(item.ID);
        return ids;
    }

    /// <summary>
    /// Enumerates all pickable non-storage items inside a tagged storage container (recursively into
    /// nested storage containers), skipping untagged 0%-condition items and ID cards while honoring
    /// any explicitly tagged item inside. Storage containers themselves are never returned for carry.
    /// </summary>
    public static void CollectLootableFromStorageContainer(
        Item containerItem,
        Character bot,
        HashSet<ushort> seenIds,
        List<Item> result,
        int depth = 0)
    {
        if (containerItem == null || containerItem.Removed || depth > 5) { return; }
        if (!BotLootAndReturnHelpers.IsStorageContainerItem(containerItem, out var container) || container?.Inventory == null)
        {
            return;
        }

        var inv = container.Inventory;
        for (int i = 0; i < inv.Capacity; i++)
        {
            foreach (Item child in inv.GetItemsAt(i))
            {
                if (child == null || child.Removed || !seenIds.Add(child.ID)) { continue; }
                if (!child.IsInteractable(bot) || child.IsHidden || child.IsStuckInHandSlot) { continue; }

                // Nested storage container (e.g. briefcase in cabinet, crate on crate shelf): recurse into its contents.
                if (BotLootAndReturnHelpers.IsStorageContainerItem(child, out _))
                {
                    CollectLootableFromStorageContainer(child, bot, seenIds, result, depth + 1);
                    continue;
                }

                if (child.GetComponent<Pickable>() == null)
                {
                    continue;
                }

                bool explicitlyTagged = TaggedLootRegistry.IsTagged(child.ID);
                if (!explicitlyTagged)
                {
                    if (LoadoutHelpers.IsIdCard(child.Prefab) || child.ConditionPercentage <= 0f)
                    {
                        continue;
                    }
                }

                // Un-storable wearables (e.g. diving suits) cannot fit in pockets/hands; extract their usable contents instead.
                if (BotLootAndReturnHelpers.IsUnstorableOrBulky(child) &&
                    !BotLootAndReturnHelpers.FitsInSingleHand(child) &&
                    !BotLootAndReturnHelpers.RequiresBothHands(child))
                {
                    if (child.OwnInventory?.Container is { DrawInventory: true } wearableContainer)
                    {
                        for (int s = 0; s < wearableContainer.Inventory.Capacity; s++)
                        {
                            foreach (Item nested in wearableContainer.Inventory.GetItemsAt(s))
                            {
                                if (nested == null || nested.Removed || !seenIds.Add(nested.ID)) { continue; }
                                if (nested.GetComponent<Pickable>() == null || !nested.IsInteractable(bot) || nested.IsHidden) { continue; }
                                bool nestedExplicit = TaggedLootRegistry.IsTagged(nested.ID);
                                if (!nestedExplicit && (LoadoutHelpers.IsIdCard(nested.Prefab) || nested.ConditionPercentage <= 0f))
                                {
                                    continue;
                                }
                                result.Add(nested);
                            }
                        }
                    }
                    continue;
                }

                result.Add(child);
            }
        }
    }

    public static bool HasAnyLootableItemsInContainer(Item containerItem, Character bot)
    {
        var seen = new HashSet<ushort>();
        var items = new List<Item>();
        CollectLootableFromStorageContainer(containerItem, bot, seen, items);
        return items.Count > 0;
    }

    /// <summary>
    /// Enumerates lootable items inside a tagged corpse's inventory (skipping ID cards and untagged 0% items,
    /// extracting nested usable contents from unstorable wearables such as diving suits).
    /// </summary>
    public static void CollectLootableFromCorpse(
        Character corpse,
        Character bot,
        HashSet<ushort> seenIds,
        List<Item> result)
    {
        if (corpse?.Inventory == null || bot == null || bot.Removed) { return; }

        var inv = corpse.Inventory;
        for (int i = 0; i < inv.Capacity; i++)
        {
            if (CharacterInventory.HealthInterfaceSlots.HasFlag(inv.SlotTypes[i]))
            {
                continue;
            }

            foreach (Item child in inv.GetItemsAt(i))
            {
                CollectLootableFromCorpseItem(child, bot, seenIds, result, depth: 0);
            }
        }
    }

    private static void CollectLootableFromCorpseItem(
        Item item,
        Character bot,
        HashSet<ushort> seenIds,
        List<Item> result,
        int depth)
    {
        if (item == null || item.Removed || depth > 4 || !seenIds.Add(item.ID))
        {
            return;
        }

        if (item.GetComponent<Pickable>() == null ||
            !item.IsInteractable(bot) ||
            item.IsHidden ||
            item.IsStuckInHandSlot)
        {
            return;
        }

        bool explicitlyTagged = TaggedLootRegistry.IsTagged(item.ID);
        bool isIdCard = LoadoutHelpers.IsIdCard(item.Prefab);

        // Nested storage containers (e.g. briefcase on a corpse): recurse like cabinet extraction.
        if (BotLootAndReturnHelpers.IsStorageContainerItem(item, out _))
        {
            CollectLootableFromStorageContainer(item, bot, seenIds, result, depth + 1);
            return;
        }

        if (BotLootAndReturnHelpers.IsUnstorableOrBulky(item) &&
            !BotLootAndReturnHelpers.FitsInSingleHand(item) &&
            !BotLootAndReturnHelpers.RequiresBothHands(item))
        {
            if (item.OwnInventory?.Container is { DrawInventory: true } wearableContainer)
            {
                for (int s = 0; s < wearableContainer.Inventory.Capacity; s++)
                {
                    foreach (Item nested in wearableContainer.Inventory.GetItemsAt(s))
                    {
                        CollectLootableFromCorpseItem(nested, bot, seenIds, result, depth + 1);
                    }
                }
            }
            return;
        }

        if (!explicitlyTagged && (isIdCard || item.ConditionPercentage <= 0f))
        {
            return;
        }

        result.Add(item);
    }

    public static bool HasAnyLootableItemsInCorpse(Character corpse, Character bot)
    {
        var seen = new HashSet<ushort>();
        var items = new List<Item>();
        CollectLootableFromCorpse(corpse, bot, seen, items);
        return items.Count > 0;
    }

    /// <summary>
    /// Groups all valid tagged items into navigable approach targets (loose items directly,
    /// root container for items tagged inside containers, or the owning corpse for items tagged
    /// inside corpse inventories), with exact lootable items and fit checks for each target.
    /// </summary>
    public static List<LootTargetSnapshot> GatherTargetSnapshots(
        Character bot,
        HashSet<Submarine> allowedSubs,
        out Dictionary<ushort, Entity> approachEntityById,
        out Dictionary<ushort, List<Item>> lootItemsByTargetId,
        out HashSet<ushort> taggedContainerTargetIds)
    {
        var snapshots = new List<LootTargetSnapshot>();
        approachEntityById = new Dictionary<ushort, Entity>();
        lootItemsByTargetId = new Dictionary<ushort, List<Item>>();
        taggedContainerTargetIds = new HashSet<ushort>();

        ushort[] taggedIds = TaggedLootRegistry.GetSnapshot();
        if (taggedIds.Length == 0 || bot == null || bot.Removed)
        {
            return snapshots;
        }

        var seenItemsByTarget = new Dictionary<ushort, HashSet<ushort>>();
        var staleWholeTagsToUntag = new List<ushort>();

        for (int i = 0; i < taggedIds.Length; i++)
        {
            ushort id = taggedIds[i];
            Entity? entity = Entity.FindEntityByID(id);
            if (entity == null) { continue; }

            // Stale whole-corpse tags (no longer supported) — drop them.
            if (entity is Character)
            {
                staleWholeTagsToUntag.Add(id);
                continue;
            }

            if (entity is not Item item || item.Removed) { continue; }
            if (IsItemOnAllowedSub(item, allowedSubs)) { continue; }
            if (IsOwnedByLivingCharacter(item)) { continue; }
            if (!item.IsInteractable(bot) || item.IsHidden || item.IsStuckInHandSlot) { continue; }

            // Stale whole-container tags (no longer supported) — drop them.
            if (BotLootAndReturnHelpers.IsStorageContainerItem(item, out _))
            {
                staleWholeTagsToUntag.Add(id);
                continue;
            }

            if (item.GetComponent<Pickable>() == null) { continue; }

            Character? owningCorpse = GetOwningDeadCharacter(item);
            if (owningCorpse != null)
            {
                if (IsCorpseOnAllowedSub(owningCorpse, allowedSubs)) { continue; }
                if (owningCorpse.Inventory == null || !owningCorpse.IsInventoryAccessibleTo(bot)) { continue; }

                if (!approachEntityById.ContainsKey(owningCorpse.ID))
                {
                    approachEntityById[owningCorpse.ID] = owningCorpse;
                    lootItemsByTargetId[owningCorpse.ID] = new List<Item>();
                    seenItemsByTarget[owningCorpse.ID] = new HashSet<ushort>();
                }

                if (seenItemsByTarget[owningCorpse.ID].Add(item.ID))
                {
                    lootItemsByTargetId[owningCorpse.ID].Add(item);
                }
                continue;
            }

            Item approach = item.RootContainer ?? item;
            if (!approachEntityById.ContainsKey(approach.ID))
            {
                approachEntityById[approach.ID] = approach;
                lootItemsByTargetId[approach.ID] = new List<Item>();
                seenItemsByTarget[approach.ID] = new HashSet<ushort>();
            }

            if (seenItemsByTarget[approach.ID].Add(item.ID))
            {
                lootItemsByTargetId[approach.ID].Add(item);
            }
        }

        if (staleWholeTagsToUntag.Count > 0)
        {
            TaggedLootRegistry.SetTaggedMany(staleWholeTagsToUntag, tag: false);
        }

        foreach (var kv in approachEntityById)
        {
            ushort targetId = kv.Key;
            Entity approach = kv.Value;
            var items = lootItemsByTargetId[targetId];
            if (items.Count == 0) { continue; }

            var candidates = BotLootAndReturnHelpers.ToCandidateItems(items, allowZeroConditionPredicate: static it => TaggedLootRegistry.IsTagged(it.ID));
            var botSlots = BotLootAndReturnHelpers.BuildBotSlotSnapshots(bot, items, out _, includeHandSlots: true);
            bool canFit = LootItemSelector.CanAnyItemFit(candidates, botSlots, allowHandSlots: true);
            bool isMultiItemContainer =
                (approach is Item approachItem && BotLootAndReturnHelpers.IsStorageContainerItem(approachItem, out _) && items.Count > 1) ||
                (approach is Character && items.Count > 1);

            Vector2 pos = approach.WorldPosition;
            snapshots.Add(new LootTargetSnapshot(
                targetId,
                pos.X,
                pos.Y,
                IsOnAllowedSub: false,
                HasLootableItems: true,
                CanFitInBotInventory: canFit,
                IsSharedContainerFallback: isMultiItemContainer));
        }

        return snapshots;
    }

    public static bool IsWithinLootReach(Character bot, Entity targetEntity)
    {
        if (bot == null || targetEntity == null || bot.Removed) { return false; }

        if (targetEntity is Character corpse)
        {
            float reach = LootCorpses.LootCorpsesHelpers.GetCorpseLootReach(corpse);
            return LootCorpses.LootCorpsesHelpers.IsWithinCorpseLootReach(bot, corpse, reach);
        }

        if (targetEntity is Item item)
        {
            return IsWithinItemLootReach(bot, item);
        }

        return false;
    }

    public static bool IsWithinItemLootReach(Character bot, Item targetEntity)
    {
        if (bot == null || targetEntity == null || bot.Removed || targetEntity.Removed) { return false; }

        Hull? targetHull = GetRootHull(targetEntity);
        bool sameSide = (bot.CurrentHull == null && targetHull == null) ||
                        (bot.CurrentHull != null && bot.CurrentHull == targetHull);
        if (!sameSide) { return false; }

        if (bot.CanInteractWith(targetEntity))
        {
            return true;
        }

        float reach = Math.Max(Character.MaxCharacterInteractionDistance, targetEntity.InteractDistance + 40f);
        Vector2 targetPos = GetRootWorldPosition(targetEntity);
        return Vector2.DistanceSquared(bot.WorldPosition, targetPos) <= reach * reach &&
               bot.CanSeeTarget(targetEntity);
    }

    public static bool HasAnyTaggedLootInRange(Character bot, HashSet<Submarine> allowedSubs, Submarine homeSub)
    {
        if (TaggedLootRegistry.Count == 0 || homeSub == null) { return false; }

        var bounds = BotLootAndReturnHelpers.GetSubWorldBounds(homeSub);
        float rangeDisplay = LootSettings.RangeDisplayUnits;
        var snapshots = GatherTargetSnapshots(bot, allowedSubs, out _, out _, out _);
        for (int i = 0; i < snapshots.Count; i++)
        {
            if (LootConfig.IsWithinRange(snapshots[i].WorldX, snapshots[i].WorldY, bounds, rangeDisplay))
            {
                return true;
            }
        }
        return false;
    }
}
