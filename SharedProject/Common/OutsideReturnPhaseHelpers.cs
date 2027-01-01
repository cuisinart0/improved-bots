using ImprovedBots.Common.Items;
using Barotrauma;
using Barotrauma.Items.Components;

namespace ImprovedBots.Common;

/// <summary>
/// Shared dry-hull movement, diving-suit stow, and tracked-item drop helpers for outside missions.
/// </summary>
public static class OutsideReturnPhaseHelpers
{
    public enum DryHullMoveResult
    {
        LeftHomeSub,
        AlreadyDry,
        NoOtherDryHull,
        GoingToDryHull
    }

    public static DryHullMoveResult EvaluateDryHullMove(
        Character character,
        HashSet<Submarine> allowedSubs,
        AIObjectiveGoTo? goToObjective)
    {
        if (character.CurrentHull == null ||
            character.Submarine == null ||
            !allowedSubs.Contains(character.Submarine))
        {
            return DryHullMoveResult.LeftHomeSub;
        }

        if (HullSafetyHelpers.IsDrySafeHull(character.CurrentHull, character))
        {
            return DryHullMoveResult.AlreadyDry;
        }

        if (goToObjective != null)
        {
            return DryHullMoveResult.GoingToDryHull;
        }

        Hull? dryHull = BotLootAndReturnHelpers.FindNearestDrySafeInteriorHull(character, character.Submarine);
        if (dryHull == null || dryHull == character.CurrentHull)
        {
            return DryHullMoveResult.NoOtherDryHull;
        }

        return DryHullMoveResult.GoingToDryHull;
    }

    public static Hull? FindDryHullTarget(Character character) =>
        character.Submarine == null
            ? null
            : BotLootAndReturnHelpers.FindNearestDrySafeInteriorHull(character, character.Submarine);

    public enum SuitStowDecision
    {
        StillOutside,
        NoRemovableSuit,
        NoSuitFound,
        DropNoLocker,
        MoveToLocker
    }

    public readonly record struct SuitStowPlan(
        SuitStowDecision Decision,
        DivingSuit Suit,
        ItemContainer? LockerContainer);

    public static SuitStowPlan PlanSuitStow(Character character, HashSet<Submarine> allowedSubs, bool requireOnAllowedSub)
    {
        if (requireOnAllowedSub &&
            (character.CurrentHull == null ||
             character.Submarine == null ||
             !allowedSubs.Contains(character.Submarine)))
        {
            return new SuitStowPlan(SuitStowDecision.StillOutside, default, LockerContainer: null);
        }

        if (!DivingSuit.BotHasRemovable(character))
        {
            return new SuitStowPlan(SuitStowDecision.NoRemovableSuit, default, LockerContainer: null);
        }

        if (!DivingSuit.TryGetEquipped(character, out var suit))
        {
            return new SuitStowPlan(SuitStowDecision.NoSuitFound, default, LockerContainer: null);
        }

        Item? locker = suit.FindLocker(character, allowedSubs);
        var lockerContainer = locker?.GetComponent<ItemContainer>();
        if (lockerContainer == null)
        {
            return new SuitStowPlan(SuitStowDecision.DropNoLocker, suit, LockerContainer: null);
        }

        return new SuitStowPlan(SuitStowDecision.MoveToLocker, suit, lockerContainer);
    }

    public static void DropSuitIfSafe(Character character, DivingSuit suit)
    {
        Item divingSuit = suit.Item;
        if (!divingSuit.Removed &&
            character.HasEquippedItem(divingSuit) &&
            HullSafetyHelpers.IsSafeToStowSuitHull(character.CurrentHull, character) &&
            suit.ShouldRemoveFor(character, character.CurrentHull))
        {
            divingSuit.Drop(character);
        }

        character.AIController?.ReequipUnequipped();
    }
}