using System;
using System.Collections.Generic;

namespace ImprovedBots.Core.LootCorpses;

public readonly record struct ScooterCandidateSnapshot(
    ushort ItemId,
    float WorldX,
    float WorldY,
    float BatteryConditionPercentage,
    int Quality,
    bool FitsInAnySlot,
    bool ProvidesCargoSlots,
    bool IsReservedByOther);

/// <summary>
/// Pure scooter eligibility filtering and best-candidate selection for Loot Corpses.
/// </summary>
public static class ScooterSelector
{
    public static ScooterCandidateSnapshot? SelectBest(
        IReadOnlyList<ScooterCandidateSnapshot> candidates,
        float botX,
        float botY,
        int botEmptyLootSlots)
    {
        ScooterCandidateSnapshot? best = null;
        bool bestHealthyBattery = false;
        float bestDistSq = float.MaxValue;

        for (int i = 0; i < candidates.Count; i++)
        {
            var candidate = candidates[i];
            if (candidate.IsReservedByOther || candidate.BatteryConditionPercentage <= 0f)
            {
                continue;
            }

            // Don't consume the bot's sole remaining loot slot with a pocketable non-cargo scooter.
            if (botEmptyLootSlots < 2 && !candidate.ProvidesCargoSlots)
            {
                continue;
            }

            bool healthyBattery = candidate.BatteryConditionPercentage >= LootCorpsesConfig.PreferredScooterBatteryPercent;
            float dx = candidate.WorldX - botX;
            float dy = candidate.WorldY - botY;
            float distSq = dx * dx + dy * dy;

            if (best == null)
            {
                best = candidate;
                bestHealthyBattery = healthyBattery;
                bestDistSq = distSq;
                continue;
            }

            if (healthyBattery != bestHealthyBattery)
            {
                if (healthyBattery)
                {
                    best = candidate;
                    bestHealthyBattery = true;
                    bestDistSq = distSq;
                }
                continue;
            }

            if (distSq < bestDistSq - 0.001f)
            {
                best = candidate;
                bestDistSq = distSq;
            }
            else if (Math.Abs(distSq - bestDistSq) <= 0.001f)
            {
                if (candidate.BatteryConditionPercentage > best.Value.BatteryConditionPercentage ||
                    (Math.Abs(candidate.BatteryConditionPercentage - best.Value.BatteryConditionPercentage) <= 0.001f &&
                     (candidate.Quality > best.Value.Quality ||
                      (candidate.Quality == best.Value.Quality && candidate.ItemId < best.Value.ItemId))))
                {
                    best = candidate;
                    bestDistSq = distSq;
                }
            }
        }

        return best;
    }
}
