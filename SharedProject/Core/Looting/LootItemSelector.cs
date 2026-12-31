using System;
using System.Collections.Generic;

namespace ImprovedBots.Core.Looting;

public enum BotSlotKind
{
    StorageContainer,
    AnyPocket,
    LeftHand,
    RightHand
}

public readonly record struct LootCandidateItem(
    ushort ItemId,
    string PrefabId,
    int Quality,
    float ConditionRatio,
    int MaxStackSize,
    bool IsIdCard,
    bool IsUnstorableOrBulky,
    bool CanFitInAnyPocket,
    bool FitsInSingleHand = false,
    bool RequiresBothHands = false,
    bool AllowZeroCondition = false);

public sealed class BotSlotState
{
    private BotSlotKind _kind = BotSlotKind.AnyPocket;

    public ushort ContainerId { get; init; } // 0 = character inventory slot
    public int SlotIndex { get; init; }

    public BotSlotKind Kind
    {
        get => _kind;
        init => _kind = value;
    }

    public bool IsStorageContainer
    {
        get => _kind == BotSlotKind.StorageContainer;
        init => _kind = value ? BotSlotKind.StorageContainer : BotSlotKind.AnyPocket;
    }

    public bool IsHandSlot => _kind is BotSlotKind.LeftHand or BotSlotKind.RightHand;

    public string? ExistingPrefabId { get; set; }
    public int ExistingCount { get; set; }
    public int MaxStackSize { get; set; } = 1;
    public int? ExistingQuality { get; set; }
    public float? ExistingConditionRatio { get; set; }
    public Func<ushort, bool>? CanAcceptItem { get; init; }

    public BotSlotState Clone() => new()
    {
        ContainerId = ContainerId,
        SlotIndex = SlotIndex,
        Kind = Kind,
        ExistingPrefabId = ExistingPrefabId,
        ExistingCount = ExistingCount,
        MaxStackSize = MaxStackSize,
        ExistingQuality = ExistingQuality,
        ExistingConditionRatio = ExistingConditionRatio,
        CanAcceptItem = CanAcceptItem
    };
}

public readonly record struct LootPlacementPlan(
    ushort ItemId,
    ushort TargetContainerId, // 0 = character inventory
    int TargetSlotIndex,
    bool StacksOntoExisting,
    BotSlotKind TargetSlotKind = BotSlotKind.AnyPocket,
    bool UsesBothHands = false);

public sealed record LootPlanResult(
    IReadOnlyList<LootPlacementPlan> Placements,
    bool RanOutOfSpace,
    int SkippedUnstorableCount);

/// <summary>
/// Shared pure item prioritization and placement planner for Loot Corpses and Loot.
/// Fill priority: (1) existing partial stacks -> (2) carried storage wearables -> (3) Any pockets -> (4) optional hands last.
/// </summary>
public static class LootItemSelector
{
    public static bool IsLootableItem(in LootCandidateItem item, bool allowHandSlots = false)
    {
        if (string.IsNullOrEmpty(item.PrefabId))
        {
            return false;
        }

        if (!item.AllowZeroCondition)
        {
            if (item.IsIdCard || item.ConditionRatio <= 0f)
            {
                return false;
            }
        }

        if (item.IsUnstorableOrBulky)
        {
            return allowHandSlots && (item.FitsInSingleHand || item.RequiresBothHands);
        }

        return true;
    }

    public static bool AreConditionsStackCompatible(float aRatio, float bRatio)
    {
        bool aFull = aRatio >= 0.9999f;
        bool bFull = bRatio >= 0.9999f;
        if (aFull && bFull) { return true; }

        bool aZero = aRatio <= 0.0001f;
        bool bZero = bRatio <= 0.0001f;
        return aZero && bZero;
    }

    public static bool CanStackIntoSlot(in LootCandidateItem item, BotSlotState slot)
    {
        if (slot.IsHandSlot || item.IsUnstorableOrBulky || item.MaxStackSize <= 1 || slot.ExistingCount <= 0)
        {
            return false;
        }

        if (!string.Equals(slot.ExistingPrefabId, item.PrefabId, StringComparison.Ordinal))
        {
            return false;
        }

        int effectiveMax = Math.Min(item.MaxStackSize, slot.MaxStackSize);
        if (slot.ExistingCount >= effectiveMax)
        {
            return false;
        }

        if (slot.ExistingQuality.HasValue && slot.ExistingQuality.Value != item.Quality)
        {
            return false;
        }

        if (slot.ExistingConditionRatio.HasValue &&
            !AreConditionsStackCompatible(slot.ExistingConditionRatio.Value, item.ConditionRatio))
        {
            return false;
        }

        return slot.CanAcceptItem == null || slot.CanAcceptItem(item.ItemId);
    }

    public static bool CanPlaceInEmptySlot(in LootCandidateItem item, BotSlotState slot, bool allowHandSlots = false)
    {
        if (slot.ExistingCount > 0)
        {
            return false;
        }

        switch (slot.Kind)
        {
            case BotSlotKind.StorageContainer:
                if (item.IsUnstorableOrBulky) { return false; }
                break;

            case BotSlotKind.AnyPocket:
                if (item.IsUnstorableOrBulky || !item.CanFitInAnyPocket) { return false; }
                break;

            case BotSlotKind.LeftHand:
            case BotSlotKind.RightHand:
                if (!allowHandSlots) { return false; }
                if (item.RequiresBothHands)
                {
                    // Handled via FindBothEmptyHandSlots so both hands are verified empty together.
                    return false;
                }
                if (!item.FitsInSingleHand && !item.CanFitInAnyPocket)
                {
                    return false;
                }
                break;

            default:
                return false;
        }

        return slot.CanAcceptItem == null || slot.CanAcceptItem(item.ItemId);
    }

    public static bool HasAnyEmptySlot(IReadOnlyList<BotSlotState> slots, bool includeHandSlots = false)
    {
        for (int i = 0; i < slots.Count; i++)
        {
            if (!includeHandSlots && slots[i].IsHandSlot) { continue; }
            if (slots[i].ExistingCount == 0)
            {
                return true;
            }
        }
        return false;
    }

    public static bool CanSingleItemFit(
        in LootCandidateItem item,
        IReadOnlyList<BotSlotState> slots,
        bool allowHandSlots = false)
    {
        if (!IsLootableItem(in item, allowHandSlots)) { return false; }

        if (allowHandSlots && item.RequiresBothHands)
        {
            return TryFindEmptyHandPair(in item, slots, out _, out _);
        }

        for (int j = 0; j < slots.Count; j++)
        {
            var slot = slots[j];
            if (CanStackIntoSlot(in item, slot) || CanPlaceInEmptySlot(in item, slot, allowHandSlots))
            {
                return true;
            }
        }

        return false;
    }

    public static bool CanAnyItemFit(
        IReadOnlyList<LootCandidateItem> items,
        IReadOnlyList<BotSlotState> slots,
        bool allowHandSlots = false)
    {
        for (int i = 0; i < items.Count; i++)
        {
            var item = items[i];
            if (CanSingleItemFit(in item, slots, allowHandSlots))
            {
                return true;
            }
        }

        return false;
    }

    public static LootPlanResult PlanLooting(
        IReadOnlyList<LootCandidateItem> sourceItems,
        IReadOnlyList<BotSlotState> initialBotSlots,
        bool allowHandSlots = false)
    {
        var workingSlots = new List<BotSlotState>(initialBotSlots.Count);
        var carriedPrefabs = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < initialBotSlots.Count; i++)
        {
            var cloned = initialBotSlots[i].Clone();
            workingSlots.Add(cloned);
            if (!cloned.IsHandSlot && cloned.ExistingCount > 0 && !string.IsNullOrEmpty(cloned.ExistingPrefabId))
            {
                carriedPrefabs.Add(cloned.ExistingPrefabId);
            }
        }

        var remaining = new List<LootCandidateItem>(sourceItems.Count);
        int skippedCount = 0;
        for (int i = 0; i < sourceItems.Count; i++)
        {
            var item = sourceItems[i];
            if (IsLootableItem(in item, allowHandSlots))
            {
                remaining.Add(item);
            }
            else
            {
                skippedCount++;
            }
        }

        var placements = new List<LootPlacementPlan>();
        bool ranOutOfSpace = false;

        while (remaining.Count > 0)
        {
            int bestIndex = -1;
            int bestTier = int.MaxValue;
            BotSlotState? bestTargetSlot = null;
            BotSlotState? bestSecondHandSlot = null;
            bool bestStacksOntoExisting = false;
            bool bestUsesBothHands = false;

            for (int i = 0; i < remaining.Count; i++)
            {
                var candidate = remaining[i];
                BotSlotState? targetSlot = null;
                BotSlotState? secondHandSlot = null;
                bool stacksOntoExisting = false;
                bool usesBothHands = false;
                int tier;

                if (allowHandSlots && candidate.RequiresBothHands)
                {
                    if (!TryFindEmptyHandPair(in candidate, workingSlots, out var primaryHand, out var secondaryHand))
                    {
                        continue;
                    }
                    targetSlot = primaryHand;
                    secondHandSlot = secondaryHand;
                    usesBothHands = true;
                    tier = 3; // Hand bulky item (runs after wearable/pocket fills)
                }
                else
                {
                    var stackSlot = FindBestStackSlot(in candidate, workingSlots);
                    if (stackSlot != null)
                    {
                        targetSlot = stackSlot;
                        stacksOntoExisting = true;
                        tier = 0;
                    }
                    else
                    {
                        var emptySlot = FindBestEmptySlot(in candidate, workingSlots, allowHandSlots);
                        if (emptySlot == null)
                        {
                            continue;
                        }

                        targetSlot = emptySlot;
                        if (emptySlot.IsHandSlot)
                        {
                            // Prioritize bulky hand-only items (e.g. ammo boxes) into hands ahead of regular overflow.
                            tier = candidate.IsUnstorableOrBulky ? 3 : 4;
                        }
                        else if (candidate.MaxStackSize > 1 && carriedPrefabs.Contains(candidate.PrefabId))
                        {
                            tier = 1;
                        }
                        else
                        {
                            tier = 2;
                        }
                    }
                }

                if (bestIndex < 0 ||
                    tier < bestTier ||
                    (tier == bestTier && CompareSameTier(in candidate, remaining[bestIndex]) < 0))
                {
                    bestIndex = i;
                    bestTier = tier;
                    bestTargetSlot = targetSlot;
                    bestSecondHandSlot = secondHandSlot;
                    bestStacksOntoExisting = stacksOntoExisting;
                    bestUsesBothHands = usesBothHands;
                }
            }

            if (bestIndex < 0 || bestTargetSlot == null)
            {
                ranOutOfSpace = remaining.Count > 0;
                break;
            }

            var chosen = remaining[bestIndex];
            remaining.RemoveAt(bestIndex);

            placements.Add(new LootPlacementPlan(
                chosen.ItemId,
                bestTargetSlot.ContainerId,
                bestTargetSlot.SlotIndex,
                bestStacksOntoExisting,
                bestTargetSlot.Kind,
                bestUsesBothHands));

            if (bestStacksOntoExisting)
            {
                bestTargetSlot.ExistingCount++;
            }
            else
            {
                MarkSlotOccupied(bestTargetSlot, in chosen);
                if (bestUsesBothHands && bestSecondHandSlot != null)
                {
                    MarkSlotOccupied(bestSecondHandSlot, in chosen);
                }

                if (!bestTargetSlot.IsHandSlot)
                {
                    carriedPrefabs.Add(chosen.PrefabId);
                }
            }
        }

        return new LootPlanResult(placements, ranOutOfSpace, skippedCount);
    }

    private static void MarkSlotOccupied(BotSlotState slot, in LootCandidateItem item)
    {
        slot.ExistingPrefabId = item.PrefabId;
        slot.ExistingCount = 1;
        slot.MaxStackSize = Math.Max(1, item.MaxStackSize);
        slot.ExistingQuality = item.Quality;
        slot.ExistingConditionRatio = item.ConditionRatio;
    }

    private static BotSlotState? FindBestStackSlot(in LootCandidateItem item, List<BotSlotState> slots)
    {
        BotSlotState? pocketMatch = null;
        for (int i = 0; i < slots.Count; i++)
        {
            var slot = slots[i];
            if (!CanStackIntoSlot(in item, slot)) { continue; }
            if (slot.Kind == BotSlotKind.StorageContainer)
            {
                return slot;
            }
            pocketMatch ??= slot;
        }
        return pocketMatch;
    }

    private static BotSlotState? FindBestEmptySlot(in LootCandidateItem item, List<BotSlotState> slots, bool allowHandSlots)
    {
        BotSlotState? pocketMatch = null;
        BotSlotState? rightHandMatch = null;
        BotSlotState? leftHandMatch = null;

        for (int i = 0; i < slots.Count; i++)
        {
            var slot = slots[i];
            if (!CanPlaceInEmptySlot(in item, slot, allowHandSlots)) { continue; }

            switch (slot.Kind)
            {
                case BotSlotKind.StorageContainer:
                    return slot;
                case BotSlotKind.AnyPocket:
                    pocketMatch ??= slot;
                    break;
                case BotSlotKind.RightHand:
                    rightHandMatch ??= slot;
                    break;
                case BotSlotKind.LeftHand:
                    leftHandMatch ??= slot;
                    break;
            }
        }

        return pocketMatch ?? rightHandMatch ?? leftHandMatch;
    }

    private static bool TryFindEmptyHandPair(
        in LootCandidateItem item,
        IReadOnlyList<BotSlotState> slots,
        out BotSlotState? primaryHand,
        out BotSlotState? secondaryHand)
    {
        BotSlotState? rightHand = null;
        BotSlotState? leftHand = null;

        for (int i = 0; i < slots.Count; i++)
        {
            var slot = slots[i];
            if (slot.ExistingCount > 0) { continue; }
            if (slot.Kind == BotSlotKind.RightHand)
            {
                rightHand ??= slot;
            }
            else if (slot.Kind == BotSlotKind.LeftHand)
            {
                leftHand ??= slot;
            }
        }

        if (rightHand != null &&
            leftHand != null &&
            (rightHand.CanAcceptItem == null || rightHand.CanAcceptItem(item.ItemId)) &&
            (leftHand.CanAcceptItem == null || leftHand.CanAcceptItem(item.ItemId)))
        {
            primaryHand = rightHand;
            secondaryHand = leftHand;
            return true;
        }

        primaryHand = null;
        secondaryHand = null;
        return false;
    }

    private static int CompareSameTier(in LootCandidateItem a, in LootCandidateItem b)
    {
        int qualityCmp = b.Quality.CompareTo(a.Quality);
        if (qualityCmp != 0) { return qualityCmp; }

        int prefabCmp = string.CompareOrdinal(a.PrefabId, b.PrefabId);
        if (prefabCmp != 0) { return prefabCmp; }

        return a.ItemId.CompareTo(b.ItemId);
    }
}
