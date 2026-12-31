using FluentAssertions;
using ImprovedBots.Core.AutoRefillReactor;
using Xunit;

namespace ImprovedBots.Tests.AutoRefillReactor;

public sealed class AutoRefillReactorPlannerTests
{
    [Fact]
    public void NeedsRefill_HandlesPowerBrokenFuelAndSlotStates()
    {
        AutoRefillReactorPlanner.NeedsRefill(new ReactorFuelState(
            PowerOn: false, IsBroken: false, TotalRemainingConditionPercent: 0f, HasFreeSlot: true, EmptyRodCount: 1))
            .Should().BeFalse();

        AutoRefillReactorPlanner.NeedsRefill(new ReactorFuelState(
            PowerOn: true, IsBroken: true, TotalRemainingConditionPercent: 0f, HasFreeSlot: true, EmptyRodCount: 1))
            .Should().BeFalse();

        AutoRefillReactorPlanner.NeedsRefill(new ReactorFuelState(
            PowerOn: true, IsBroken: false, TotalRemainingConditionPercent: 10.1f, HasFreeSlot: true, EmptyRodCount: 0))
            .Should().BeFalse();

        AutoRefillReactorPlanner.NeedsRefill(new ReactorFuelState(
            PowerOn: true, IsBroken: false, TotalRemainingConditionPercent: 10.0f, HasFreeSlot: true, EmptyRodCount: 0))
            .Should().BeTrue();

        AutoRefillReactorPlanner.NeedsRefill(new ReactorFuelState(
            PowerOn: true, IsBroken: false, TotalRemainingConditionPercent: 0f, HasFreeSlot: false, EmptyRodCount: 1))
            .Should().BeTrue();

        AutoRefillReactorPlanner.NeedsRefill(new ReactorFuelState(
            PowerOn: true, IsBroken: false, TotalRemainingConditionPercent: 5f, HasFreeSlot: false, EmptyRodCount: 0))
            .Should().BeFalse();
    }

    [Fact]
    public void SelectBestBot_PrefersRodInInventoryThenNotBusyThenDistanceThenId()
    {
        var candidates = new[]
        {
            new ReactorRefillBotCandidate(BotId: 5, HasUsableFuelRodInInventory: false, BusyWithOtherModObjective: false, DistanceSqToReactor: 10f),
            new ReactorRefillBotCandidate(BotId: 4, HasUsableFuelRodInInventory: true, BusyWithOtherModObjective: true, DistanceSqToReactor: 999f),
            new ReactorRefillBotCandidate(BotId: 2, HasUsableFuelRodInInventory: true, BusyWithOtherModObjective: false, DistanceSqToReactor: 500f),
            new ReactorRefillBotCandidate(BotId: 3, HasUsableFuelRodInInventory: true, BusyWithOtherModObjective: false, DistanceSqToReactor: 500f),
            new ReactorRefillBotCandidate(BotId: 1, HasUsableFuelRodInInventory: true, BusyWithOtherModObjective: false, DistanceSqToReactor: 600f),
        };

        AutoRefillReactorPlanner.SelectBestBot(candidates).Should().Be(2);
    }

    [Fact]
    public void SelectBestFuelRod_PrefersMatchingPrefabThenHighestConditionThenDistanceThenId()
    {
        var candidates = new[]
        {
            new FuelRodCandidate(ItemId: 10, MatchesExistingReactorRodPrefab: false, ConditionPercentage: 100f, DistanceSqToBot: 1f),
            new FuelRodCandidate(ItemId: 11, MatchesExistingReactorRodPrefab: true, ConditionPercentage: 50f, DistanceSqToBot: 1f),
            new FuelRodCandidate(ItemId: 12, MatchesExistingReactorRodPrefab: true, ConditionPercentage: 80f, DistanceSqToBot: 500f),
            new FuelRodCandidate(ItemId: 13, MatchesExistingReactorRodPrefab: true, ConditionPercentage: 80f, DistanceSqToBot: 200f),
            new FuelRodCandidate(ItemId: 9, MatchesExistingReactorRodPrefab: true, ConditionPercentage: 80f, DistanceSqToBot: 200f),
        };

        AutoRefillReactorPlanner.SelectBestFuelRod(candidates).Should().Be(9);
    }
}
