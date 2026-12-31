using ImprovedBots.Core.Loadout;

namespace ImprovedBots.Tests.LoadoutTests;

public sealed class LoadoutPlannerTests
{
    [Fact]
    public void Plan_FetchesBackpackBeforeOtherWearablesAndGeneralItems()
    {
        var loadout = new ImprovedBots.Core.Loadout.Loadout("eng", "Eng");
        loadout.SetSlot(LoadoutSlot.Headgear, "baseballcap");
        loadout.SetSlot(LoadoutSlot.Backpack, "toolbelt");
        loadout.AddOrUpdateItem("wrench", 1);
        var effective = LoadoutResolver.Resolve([loadout]);

        var candidates = new Dictionary<string, SourceCandidate[]>(StringComparer.Ordinal)
        {
            ["baseballcap"] = [new SourceCandidate(10, "baseballcap", 0, 100f, 50f, IsAvailable: true)],
            ["toolbelt"] = [new SourceCandidate(11, "toolbelt", 0, 100f, 150f, IsAvailable: true)],
            ["wrench"] = [new SourceCandidate(12, "wrench", 0, 100f, 20f, IsAvailable: true)]
        };

        var result = LoadoutPlanner.Plan(
            effective,
            [],
            prefab => candidates.GetValueOrDefault(prefab, []));

        result.NextTask.Should().NotBeNull();
        result.NextTask!.Kind.Should().Be(LoadoutNeedKind.WearableMissing);
        result.NextTask.TargetSlot.Should().Be(LoadoutSlot.Backpack);
        result.NextTask.TargetSourceItemId.Should().Be(11);
    }

    [Fact]
    public void Plan_CountsPreOwnedItemsAndProtectsThem()
    {
        var mechanic = new ImprovedBots.Core.Loadout.Loadout("mechanic", "Mechanic");
        mechanic.SetSlot(LoadoutSlot.Headgear, "baseballcap");
        mechanic.SetSlot(LoadoutSlot.Headset, "headset");
        mechanic.SetSlot(LoadoutSlot.Backpack, "toolbelt");
        mechanic.AddOrUpdateItem("wrench", 1);
        mechanic.AddOrUpdateItem("screwdriver", 1);
        mechanic.AddOrUpdateItem("weldingtool", 1);
        mechanic.AddOrUpdateItem("weldingfueltank", 1);
        mechanic.AddOrUpdateItem("plasmacutter", 1);
        mechanic.AddOrUpdateItem("oxygentank", 1);

        var effective = LoadoutResolver.Resolve([mechanic]);
        var owned = new[]
        {
            new ItemSnapshot(1, "baseballcap", 0, 100f, LoadoutSlot.Headgear, IsBatteryOrOxygen: false, IsProtectedFromDrop: false),
            new ItemSnapshot(2, "headset", 0, 100f, LoadoutSlot.Headset, IsBatteryOrOxygen: false, IsProtectedFromDrop: false),
            new ItemSnapshot(3, "toolbelt", 0, 100f, LoadoutSlot.Backpack, IsBatteryOrOxygen: false, IsProtectedFromDrop: false),
            new ItemSnapshot(4, "wrench", 0, 100f, EquippedSlot: null, IsBatteryOrOxygen: false, IsProtectedFromDrop: false),
            new ItemSnapshot(5, "screwdriver", 0, 100f, EquippedSlot: null, IsBatteryOrOxygen: false, IsProtectedFromDrop: false),
            new ItemSnapshot(6, "weldingtool", 0, 100f, EquippedSlot: null, IsBatteryOrOxygen: false, IsProtectedFromDrop: false),
            new ItemSnapshot(7, "weldingfueltank", 0, 100f, EquippedSlot: null, IsBatteryOrOxygen: false, IsProtectedFromDrop: false),
            new ItemSnapshot(8, "plasmacutter", 0, 100f, EquippedSlot: null, IsBatteryOrOxygen: false, IsProtectedFromDrop: false),
            new ItemSnapshot(9, "oxygentank", 0, 100f, EquippedSlot: null, IsBatteryOrOxygen: true, IsProtectedFromDrop: false),
            new ItemSnapshot(99, "banana", 0, 100f, EquippedSlot: null, IsBatteryOrOxygen: false, IsProtectedFromDrop: false)
        };

        var result = LoadoutPlanner.Plan(
            effective,
            owned,
            static _ => []);

        result.NextTask.Should().BeNull();
        result.MissingEntries.Should().BeEmpty();
        result.DesiredOwnedItemIds.Should().BeEquivalentTo(new ushort[] { 1, 2, 3, 4, 5, 6, 7, 8, 9 });
        result.DesiredOwnedItemIds.Should().NotContain(99);
    }

    [Fact]
    public void Plan_PrefersQualityThenConditionThenDistance_AndSkipsBrokenOrEmpty()
    {
        var loadout = new ImprovedBots.Core.Loadout.Loadout("t", "T");
        loadout.AddOrUpdateItem("wrench", 1);
        var effective = LoadoutResolver.Resolve([loadout]);

        var raw = new[]
        {
            new SourceCandidate(1, "wrench", Quality: 3, ConditionPercentage: 0f, Distance: 10f, IsAvailable: true),    // broken
            new SourceCandidate(2, "wrench", Quality: 1, ConditionPercentage: 100f, Distance: 15f, IsAvailable: true),
            new SourceCandidate(3, "wrench", Quality: 2, ConditionPercentage: 60f, Distance: 500f, IsAvailable: true),  // higher quality despite distance
            new SourceCandidate(4, "wrench", Quality: 2, ConditionPercentage: 60f, Distance: 200f, IsAvailable: true)   // wins tie via closer distance
        };

        var result = LoadoutPlanner.Plan(effective, [], _ => raw);

        result.NextTask.Should().NotBeNull();
        result.NextTask!.TargetSourceItemId.Should().Be(4);
    }

    [Fact]
    public void Plan_MatchesExactPrefabOnly()
    {
        var exact = new ImprovedBots.Core.Loadout.Loadout("exact", "Exact");
        exact.AddOrUpdateItem("oxygentank", 1);

        var otherOwned = new[]
        {
            new ItemSnapshot(5, "oxygenitetank", 0, 100f, EquippedSlot: null, IsBatteryOrOxygen: true, IsProtectedFromDrop: false)
        };

        var missingPlan = LoadoutPlanner.Plan(LoadoutResolver.Resolve([exact]), otherOwned, static _ => []);
        missingPlan.MissingEntries.Should().ContainSingle(m => m.PrefabId == "oxygentank" && m.MissingCount == 1);
        missingPlan.DesiredOwnedItemIds.Should().BeEmpty();

        var exactOwned = new[]
        {
            new ItemSnapshot(6, "oxygentank", 0, 100f, EquippedSlot: null, IsBatteryOrOxygen: true, IsProtectedFromDrop: false)
        };

        var matchedPlan = LoadoutPlanner.Plan(LoadoutResolver.Resolve([exact]), exactOwned, static _ => []);
        matchedPlan.MissingEntries.Should().BeEmpty();
        matchedPlan.DesiredOwnedItemIds.Should().Contain(6);
    }

    [Fact]
    public void Plan_TriggersQualityUpgradeSwap()
    {
        var loadout = new ImprovedBots.Core.Loadout.Loadout("t", "T");
        loadout.SetSlot(LoadoutSlot.Headgear, "baseballcap");
        var effective = LoadoutResolver.Resolve([loadout]);

        var owned = new[]
        {
            new ItemSnapshot(10, "baseballcap", Quality: 1, ConditionPercentage: 100f, LoadoutSlot.Headgear, IsBatteryOrOxygen: false, IsProtectedFromDrop: false)
        };
        var candidates = new[]
        {
            new SourceCandidate(20, "baseballcap", Quality: 1, ConditionPercentage: 100f, Distance: 10f, IsAvailable: true),
            new SourceCandidate(21, "baseballcap", Quality: 3, ConditionPercentage: 90f, Distance: 300f, IsAvailable: true)
        };

        var result = LoadoutPlanner.Plan(effective, owned, _ => candidates);

        result.NextTask.Should().NotBeNull();
        result.NextTask!.Kind.Should().Be(LoadoutNeedKind.WearableUpgrade);
        result.NextTask.TargetSourceItemId.Should().Be(21);
        result.NextTask.SwapOutItemId.Should().Be(10);
    }

    [Fact]
    public void Plan_SwapsDepletedBatteryOrOxygenBelowThreshold_ButNotOtherConsumables()
    {
        var loadout = new ImprovedBots.Core.Loadout.Loadout("t", "T");
        loadout.AddOrUpdateItem("oxygentank", 1);
        loadout.AddOrUpdateItem("weldingfueltank", 1);
        var effective = LoadoutResolver.Resolve([loadout]);

        var owned = new[]
        {
            new ItemSnapshot(1, "oxygentank", 0, 12f, EquippedSlot: null, IsBatteryOrOxygen: true, IsProtectedFromDrop: false),
            new ItemSnapshot(2, "weldingfueltank", 0, 10f, EquippedSlot: null, IsBatteryOrOxygen: false, IsProtectedFromDrop: false)
        };
        var candidates = new Dictionary<string, SourceCandidate[]>(StringComparer.Ordinal)
        {
            ["oxygentank"] = [new SourceCandidate(50, "oxygentank", 0, 100f, 50f, IsAvailable: true)],
            ["weldingfueltank"] = [new SourceCandidate(51, "weldingfueltank", 0, 100f, 50f, IsAvailable: true)]
        };

        var result = LoadoutPlanner.Plan(effective, owned, p => candidates.GetValueOrDefault(p, []));
        result.NextTask.Should().NotBeNull();
        result.NextTask!.Kind.Should().Be(LoadoutNeedKind.DepletedConsumableSwap);
        result.NextTask.TargetSourceItemId.Should().Be(50);
        result.NextTask.SwapOutItemId.Should().Be(1);

        // Once oxygen tank is swapped to full, weldingfueltank at 10% does NOT trigger a depleted swap.
        var afterSwap = new[]
        {
            new ItemSnapshot(50, "oxygentank", 0, 100f, EquippedSlot: null, IsBatteryOrOxygen: true, IsProtectedFromDrop: false),
            new ItemSnapshot(2, "weldingfueltank", 0, 10f, EquippedSlot: null, IsBatteryOrOxygen: false, IsProtectedFromDrop: false)
        };
        var secondResult = LoadoutPlanner.Plan(effective, afterSwap, p => candidates.GetValueOrDefault(p, []));
        secondResult.NextTask.Should().BeNull();
    }

    [Fact]
    public void Plan_EquipsCarriedWearableBeforeFetchingFromSub()
    {
        var loadout = new ImprovedBots.Core.Loadout.Loadout("t", "T");
        loadout.SetSlot(LoadoutSlot.Headgear, "baseballcap");
        var effective = LoadoutResolver.Resolve([loadout]);

        var owned = new[]
        {
            new ItemSnapshot(77, "baseballcap", 0, 100f, EquippedSlot: null, IsBatteryOrOxygen: false, IsProtectedFromDrop: false)
        };

        var result = LoadoutPlanner.Plan(effective, owned, static _ => []);

        result.NextTask.Should().NotBeNull();
        result.NextTask!.Kind.Should().Be(LoadoutNeedKind.WearableEquipOwned);
        result.NextTask.TargetSlot.Should().Be(LoadoutSlot.Headgear);
        result.NextTask.TargetSourceItemId.Should().Be(77);
    }

    [Fact]
    public void Plan_ReportsPartialFillMissingCount()
    {
        var loadout = new ImprovedBots.Core.Loadout.Loadout("sec", "Sec");
        loadout.AddOrUpdateItem("smgmagazine", 4);
        var effective = LoadoutResolver.Resolve([loadout]);

        // Bot already collected 2 of 4, and no more sources exist.
        var owned = new[]
        {
            new ItemSnapshot(1, "smgmagazine", 0, 100f, EquippedSlot: null, IsBatteryOrOxygen: false, IsProtectedFromDrop: false),
            new ItemSnapshot(2, "smgmagazine", 0, 100f, EquippedSlot: null, IsBatteryOrOxygen: false, IsProtectedFromDrop: false)
        };

        var result = LoadoutPlanner.Plan(effective, owned, static _ => []);

        result.NextTask.Should().BeNull();
        result.MissingEntries.Should().ContainSingle().Which.Should().Be(("smgmagazine", 2));
    }

    [Fact]
    public void GetMissingItemsWithSources_ListsRemainingCountsAndUnequippedWearables()
    {
        var first = new ImprovedBots.Core.Loadout.Loadout("a", "Captain");
        first.SetSlot(LoadoutSlot.Headgear, "baseballcap");
        first.AddOrUpdateItem("revolverround", 6);

        var second = new ImprovedBots.Core.Loadout.Loadout("b", "Security");
        second.AddOrUpdateItem("revolverround", 6);
        second.AddOrUpdateItem("stunbaton", 1);

        var attributed = LoadoutResolver.ResolveWithSources([first, second]);

        // Cap carried in pocket (not equipped in Headgear), 2 revolver rounds owned, stunbaton owned.
        var owned = new[]
        {
            new ItemSnapshot(1, "baseballcap", 0, 100f, EquippedSlot: null, IsBatteryOrOxygen: false, IsProtectedFromDrop: false),
            new ItemSnapshot(2, "revolverround", 0, 100f, EquippedSlot: null, IsBatteryOrOxygen: false, IsProtectedFromDrop: false),
            new ItemSnapshot(3, "revolverround", 0, 100f, EquippedSlot: null, IsBatteryOrOxygen: false, IsProtectedFromDrop: false),
            new ItemSnapshot(4, "stunbaton", 0, 100f, EquippedSlot: null, IsBatteryOrOxygen: false, IsProtectedFromDrop: false)
        };

        // Carried cap satisfies the headgear slot via local equip (so only missing revolver rounds are listed).
        var missing = LoadoutPlanner.GetMissingItemsWithSources(attributed, owned);
        missing.Should().ContainSingle();
        missing[0].Should().BeEquivalentTo(new AttributedLoadoutItem(Slot: null, "revolverround", 4, ["Captain", "Security"]));

        // When cap is worn and all 6 rounds are owned, missing list is empty.
        var allOwned = new[]
        {
            new ItemSnapshot(1, "baseballcap", 0, 100f, EquippedSlot: LoadoutSlot.Headgear, IsBatteryOrOxygen: false, IsProtectedFromDrop: false),
            new ItemSnapshot(2, "revolverround", 0, 100f, EquippedSlot: null, IsBatteryOrOxygen: false, IsProtectedFromDrop: false),
            new ItemSnapshot(3, "revolverround", 0, 100f, EquippedSlot: null, IsBatteryOrOxygen: false, IsProtectedFromDrop: false),
            new ItemSnapshot(4, "revolverround", 0, 100f, EquippedSlot: null, IsBatteryOrOxygen: false, IsProtectedFromDrop: false),
            new ItemSnapshot(5, "revolverround", 0, 100f, EquippedSlot: null, IsBatteryOrOxygen: false, IsProtectedFromDrop: false),
            new ItemSnapshot(6, "revolverround", 0, 100f, EquippedSlot: null, IsBatteryOrOxygen: false, IsProtectedFromDrop: false),
            new ItemSnapshot(7, "revolverround", 0, 100f, EquippedSlot: null, IsBatteryOrOxygen: false, IsProtectedFromDrop: false),
            new ItemSnapshot(8, "stunbaton", 0, 100f, EquippedSlot: null, IsBatteryOrOxygen: false, IsProtectedFromDrop: false)
        };

        LoadoutPlanner.GetMissingItemsWithSources(attributed, allOwned).Should().BeEmpty();
    }

    [Fact]
    public void Plan_RespectsBackoffOnUpgradesAndDepletedSwaps_AndDoesNotClearBackoff()
    {
        var loadout = new ImprovedBots.Core.Loadout.Loadout("t", "T");
        loadout.SetSlot(LoadoutSlot.Headgear, "clownmask");
        loadout.AddOrUpdateItem("assaultrifle", 1);
        loadout.AddOrUpdateItem("oxygentank", 1);
        var effective = LoadoutResolver.Resolve([loadout]);

        var owned = new[]
        {
            new ItemSnapshot(1, "clownmask", Quality: 0, ConditionPercentage: 100f, LoadoutSlot.Headgear, IsBatteryOrOxygen: false, IsProtectedFromDrop: false),
            new ItemSnapshot(2, "assaultrifle", Quality: 0, ConditionPercentage: 100f, EquippedSlot: null, IsBatteryOrOxygen: false, IsProtectedFromDrop: false),
            new ItemSnapshot(3, "oxygentank", Quality: 0, ConditionPercentage: 10f, EquippedSlot: null, IsBatteryOrOxygen: true, IsProtectedFromDrop: false)
        };

        var candidates = new Dictionary<string, SourceCandidate[]>(StringComparer.Ordinal)
        {
            ["clownmask"] = [new SourceCandidate(11, "clownmask", Quality: 3, ConditionPercentage: 100f, Distance: 20f, IsAvailable: true)],
            ["assaultrifle"] = [new SourceCandidate(12, "assaultrifle", Quality: 3, ConditionPercentage: 100f, Distance: 20f, IsAvailable: true)],
            ["oxygentank"] = [new SourceCandidate(13, "oxygentank", Quality: 0, ConditionPercentage: 100f, Distance: 20f, IsAvailable: true)]
        };

        var result = LoadoutPlanner.Plan(
            effective,
            owned,
            p => candidates.GetValueOrDefault(p, []),
            isInBackoff: _ => true);

        result.NextTask.Should().BeNull();
        result.SatisfiedEntryIds.Should().BeEmpty();
    }

    [Fact]
    public void Plan_DoesNotUpgradeBatteryOrOxygenToLowChargeCandidate()
    {
        var loadout = new ImprovedBots.Core.Loadout.Loadout("t", "T");
        loadout.AddOrUpdateItem("oxygentank", 1);
        var effective = LoadoutResolver.Resolve([loadout]);

        var owned = new[]
        {
            new ItemSnapshot(1, "oxygentank", Quality: 0, ConditionPercentage: 100f, EquippedSlot: null, IsBatteryOrOxygen: true, IsProtectedFromDrop: false)
        };

        var lowChargeCandidates = new[]
        {
            new SourceCandidate(10, "oxygentank", Quality: 2, ConditionPercentage: 5f, Distance: 10f, IsAvailable: true),
            new SourceCandidate(11, "oxygentank", Quality: 2, ConditionPercentage: 30f, Distance: 15f, IsAvailable: true)
        };

        var blockedResult = LoadoutPlanner.Plan(effective, owned, _ => lowChargeCandidates);
        blockedResult.NextTask.Should().BeNull();

        var healthyCandidates = new[]
        {
            new SourceCandidate(10, "oxygentank", Quality: 2, ConditionPercentage: 5f, Distance: 10f, IsAvailable: true),
            new SourceCandidate(12, "oxygentank", Quality: 2, ConditionPercentage: 80f, Distance: 20f, IsAvailable: true)
        };

        var upgradeResult = LoadoutPlanner.Plan(effective, owned, _ => healthyCandidates);
        upgradeResult.NextTask.Should().NotBeNull();
        upgradeResult.NextTask!.Kind.Should().Be(LoadoutNeedKind.GeneralUpgrade);
        upgradeResult.NextTask.TargetSourceItemId.Should().Be(12);
        upgradeResult.NextTask.SwapOutItemId.Should().Be(1);
    }

    [Fact]
    public void GetMissingItemsWithSources_ClaimsOwnedUnequippedWearable_AndDoesNotDoubleCountGeneral()
    {
        var loadout = new ImprovedBots.Core.Loadout.Loadout("t", "T");
        loadout.SetSlot(LoadoutSlot.Headgear, "clownmask");
        loadout.AddOrUpdateItem("clownmask", 1);

        var attributed = LoadoutResolver.ResolveWithSources([loadout]);

        // Bot carries only ONE clownmask in pocket (not worn).
        // The wearable slot claims it via local equip, so it must NOT be double-counted for the general item.
        var owned = new[]
        {
            new ItemSnapshot(1, "clownmask", Quality: 0, ConditionPercentage: 100f, EquippedSlot: null, IsBatteryOrOxygen: false, IsProtectedFromDrop: false)
        };

        var missing = LoadoutPlanner.GetMissingItemsWithSources(attributed, owned);
        missing.Should().ContainSingle();
        missing[0].Should().BeEquivalentTo(new AttributedLoadoutItem(Slot: null, "clownmask", 1, ["T"]));

        // When the loadout ONLY asks for the wearable slot and the bot carries one in pocket, nothing is missing.
        var wearableOnly = new ImprovedBots.Core.Loadout.Loadout("w", "W");
        wearableOnly.SetSlot(LoadoutSlot.Headgear, "clownmask");
        var wearableAttributed = LoadoutResolver.ResolveWithSources([wearableOnly]);
        LoadoutPlanner.GetMissingItemsWithSources(wearableAttributed, owned).Should().BeEmpty();
    }
}