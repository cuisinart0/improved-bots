using System.Collections.Generic;

namespace ImprovedBots.Core.AutoRefillReactor;

public readonly record struct ReactorFuelState(
    bool PowerOn,
    bool IsBroken,
    float TotalRemainingConditionPercent,
    bool HasFreeSlot,
    int EmptyRodCount);

public readonly record struct ReactorRefillBotCandidate(
    ushort BotId,
    bool HasUsableFuelRodInInventory,
    bool BusyWithOtherModObjective,
    float DistanceSqToReactor);

public readonly record struct FuelRodCandidate(
    ushort ItemId,
    bool MatchesExistingReactorRodPrefab,
    float ConditionPercentage,
    float DistanceSqToBot);

/// <summary>
/// Pure selection rules for determining when a reactor needs refueling,
/// which bot should refill it, and which fuel rod should be used.
/// </summary>
public static class AutoRefillReactorPlanner
{
    public static bool NeedsRefill(in ReactorFuelState state)
    {
        if (!state.PowerOn || state.IsBroken)
        {
            return false;
        }

        if (state.TotalRemainingConditionPercent > AutoRefillReactorConfig.LowFuelThresholdPercent)
        {
            return false;
        }

        return state.HasFreeSlot || state.EmptyRodCount > 0;
    }

    public static ushort? SelectBestBot(IReadOnlyList<ReactorRefillBotCandidate> candidates)
    {
        if (candidates.Count == 0) { return null; }

        ReactorRefillBotCandidate best = candidates[0];
        for (int i = 1; i < candidates.Count; i++)
        {
            ReactorRefillBotCandidate cur = candidates[i];
            if (IsBetterBot(in cur, in best))
            {
                best = cur;
            }
        }

        return best.BotId;
    }

    public static ushort? SelectBestFuelRod(IReadOnlyList<FuelRodCandidate> candidates)
    {
        if (candidates.Count == 0) { return null; }

        FuelRodCandidate best = candidates[0];
        for (int i = 1; i < candidates.Count; i++)
        {
            FuelRodCandidate cur = candidates[i];
            if (IsBetterFuelRod(in cur, in best))
            {
                best = cur;
            }
        }

        return best.ItemId;
    }

    private static bool IsBetterBot(in ReactorRefillBotCandidate a, in ReactorRefillBotCandidate b)
    {
        if (a.HasUsableFuelRodInInventory != b.HasUsableFuelRodInInventory)
        {
            return a.HasUsableFuelRodInInventory;
        }

        if (a.BusyWithOtherModObjective != b.BusyWithOtherModObjective)
        {
            return !a.BusyWithOtherModObjective;
        }

        if (a.DistanceSqToReactor != b.DistanceSqToReactor)
        {
            return a.DistanceSqToReactor < b.DistanceSqToReactor;
        }

        return a.BotId < b.BotId;
    }

    private static bool IsBetterFuelRod(in FuelRodCandidate a, in FuelRodCandidate b)
    {
        if (a.MatchesExistingReactorRodPrefab != b.MatchesExistingReactorRodPrefab)
        {
            return a.MatchesExistingReactorRodPrefab;
        }

        if (a.ConditionPercentage != b.ConditionPercentage)
        {
            return a.ConditionPercentage > b.ConditionPercentage;
        }

        if (a.DistanceSqToBot != b.DistanceSqToBot)
        {
            return a.DistanceSqToBot < b.DistanceSqToBot;
        }

        return a.ItemId < b.ItemId;
    }
}
