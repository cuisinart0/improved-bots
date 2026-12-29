using ImprovedBots.Core.Loadout;
using FluentAssertions;
using Xunit;

namespace ImprovedBots.Tests.LoadoutTests;

public sealed class LoadoutResolverTests
{
    [Fact]
    public void Resolve_EarliestAssignedWearableSlotWins()
    {
        var first = new ImprovedBots.Core.Loadout.Loadout("a", "First");
        first.SetSlot(LoadoutSlot.Headgear, "baseballcap");

        var second = new ImprovedBots.Core.Loadout.Loadout("b", "Second");
        second.SetSlot(LoadoutSlot.Headgear, "ballistichelmet1");
        second.SetSlot(LoadoutSlot.Outer, "bodyarmor");

        var effective = LoadoutResolver.Resolve([first, second]);

        effective.Slots[LoadoutSlot.Headgear].Should().Be("baseballcap");
        effective.Slots[LoadoutSlot.Outer].Should().Be("bodyarmor");
    }

    [Fact]
    public void Resolve_UnionsGeneralItems_HighestCountWins()
    {
        var first = new ImprovedBots.Core.Loadout.Loadout("a", "First");
        first.AddOrUpdateItem("revolverround", 6);
        first.AddOrUpdateItem("bandage", 2);

        var second = new ImprovedBots.Core.Loadout.Loadout("b", "Second");
        second.AddOrUpdateItem("revolverround", 12);
        second.AddOrUpdateItem("wrench", 1);

        var effective = LoadoutResolver.Resolve([first, second]);

        effective.Items.Should().HaveCount(3);
        effective.Items[0].Should().BeEquivalentTo(new LoadoutEntry("revolverround", 12));
        effective.Items[1].Should().BeEquivalentTo(new LoadoutEntry("bandage", 2));
        effective.Items[2].Should().BeEquivalentTo(new LoadoutEntry("wrench", 1));
    }

    [Fact]
    public void ResolveWithSources_AttributesWinningSlotsAndSharedItems()
    {
        var first = new ImprovedBots.Core.Loadout.Loadout("a", "Captain");
        first.SetSlot(LoadoutSlot.Headgear, "baseballcap");
        first.AddOrUpdateItem("revolverround", 6);

        var second = new ImprovedBots.Core.Loadout.Loadout("b", "Security");
        second.SetSlot(LoadoutSlot.Headgear, "ballistichelmet1");
        second.SetSlot(LoadoutSlot.Backpack, "toolbelt");
        second.AddOrUpdateItem("revolverround", 12);
        second.AddOrUpdateItem("stunbaton", 1);

        var attributed = LoadoutResolver.ResolveWithSources([first, second]);

        attributed.Should().HaveCount(4);
        attributed[0].Should().BeEquivalentTo(new AttributedLoadoutItem(LoadoutSlot.Backpack, "toolbelt", 1, ["Security"]));
        attributed[1].Should().BeEquivalentTo(new AttributedLoadoutItem(LoadoutSlot.Headgear, "baseballcap", 1, ["Captain"]));
        attributed[2].Should().BeEquivalentTo(new AttributedLoadoutItem(null, "revolverround", 12, ["Captain", "Security"]));
        attributed[3].Should().BeEquivalentTo(new AttributedLoadoutItem(null, "stunbaton", 1, ["Security"]));
    }

    private static bool IsTestTwoHandedWeapon(string id) =>
        id is "assaultrifle" or "shotgun" or "hmg";

    [Fact]
    public void GetItemConflicts_BackpackWithTwoHandedWeapon_MarksBackpackConflict()
    {
        var loadout = new ImprovedBots.Core.Loadout.Loadout("sec", "Security");
        loadout.SetSlot(LoadoutSlot.Backpack, "toolbelt");
        loadout.AddOrUpdateItem("assaultrifle", 1);
        loadout.AddOrUpdateItem("assaultrifleammo", 3);

        var conflicts = LoadoutResolver.GetItemConflicts(loadout.Slots, loadout.Items, IsTestTwoHandedWeapon);

        conflicts.Should().Equal(LoadoutItemConflict.BackpackSlot, LoadoutItemConflict.None);
    }

    [Fact]
    public void GetItemConflicts_NoBackpack_SingleTwoHandedQty1_NoConflict()
    {
        var loadout = new ImprovedBots.Core.Loadout.Loadout("sec", "Security");
        loadout.AddOrUpdateItem("assaultrifle", 1);
        loadout.AddOrUpdateItem("assaultrifleammo", 2);

        var conflicts = LoadoutResolver.GetItemConflicts(loadout.Slots, loadout.Items, IsTestTwoHandedWeapon);

        conflicts.Should().Equal(LoadoutItemConflict.None, LoadoutItemConflict.None);
    }

    [Fact]
    public void GetItemConflicts_NoBackpack_SingleTwoHandedQtyAbove1_MarksMultipleConflict()
    {
        var loadout = new ImprovedBots.Core.Loadout.Loadout("sec", "Security");
        loadout.AddOrUpdateItem("assaultrifle", 2);

        var conflicts = LoadoutResolver.GetItemConflicts(loadout.Slots, loadout.Items, IsTestTwoHandedWeapon);

        conflicts.Should().Equal(LoadoutItemConflict.MultipleTwoHandedWeapons);
    }

    [Fact]
    public void GetItemConflicts_NoBackpack_MultipleTwoHandedWeapons_MarksSecondAndLater()
    {
        var loadout = new ImprovedBots.Core.Loadout.Loadout("sec", "Security");
        loadout.AddOrUpdateItem("assaultrifle", 1);
        loadout.AddOrUpdateItem("shotgun", 1);
        loadout.AddOrUpdateItem("bandage", 2);

        var conflicts = LoadoutResolver.GetItemConflicts(loadout.Slots, loadout.Items, IsTestTwoHandedWeapon);

        conflicts.Should().Equal(
            LoadoutItemConflict.None,
            LoadoutItemConflict.MultipleTwoHandedWeapons,
            LoadoutItemConflict.None);
    }

    [Fact]
    public void Resolve_ExcludesConflictingTwoHandedWeapons_AndClampsFirstToOne()
    {
        var first = new ImprovedBots.Core.Loadout.Loadout("a", "First");
        first.AddOrUpdateItem("assaultrifle", 2);
        first.AddOrUpdateItem("shotgun", 1);
        first.AddOrUpdateItem("bandage", 3);

        var effective = LoadoutResolver.Resolve([first], IsTestTwoHandedWeapon);

        effective.Items.Should().HaveCount(2);
        effective.Items[0].Should().BeEquivalentTo(new LoadoutEntry("assaultrifle", 1));
        effective.Items[1].Should().BeEquivalentTo(new LoadoutEntry("bandage", 3));
    }

    [Fact]
    public void Resolve_CrossLoadoutBackpackAndTwoHandedWeapon_ExcludesTwoHandedWeapon()
    {
        var first = new ImprovedBots.Core.Loadout.Loadout("a", "Engineer");
        first.SetSlot(LoadoutSlot.Backpack, "toolbelt");

        var second = new ImprovedBots.Core.Loadout.Loadout("b", "Security");
        second.AddOrUpdateItem("assaultrifle", 1);
        second.AddOrUpdateItem("assaultrifleammo", 2);

        var effective = LoadoutResolver.Resolve([first, second], IsTestTwoHandedWeapon);
        var attributed = LoadoutResolver.ResolveWithSources([first, second], IsTestTwoHandedWeapon);

        effective.Slots[LoadoutSlot.Backpack].Should().Be("toolbelt");
        effective.Items.Should().BeEquivalentTo([new LoadoutEntry("assaultrifleammo", 2)]);
        attributed.Should().HaveCount(2);
        attributed[0].PrefabId.Should().Be("toolbelt");
        attributed[1].PrefabId.Should().Be("assaultrifleammo");
    }

    private static bool IsTestNonPocketableTwoHanded(string id) =>
        id is "assaultrifle" or "shotgun" or "guitar" or "extinguisher";

    private static bool TestCanUseBagSlot(string id) =>
        id is "assaultrifle" or "shotgun" or "toolbelt";

    [Fact]
    public void NonBagTwoHandedItem_WithBackpack_IsAllowedWithoutConflict()
    {
        var loadout = new ImprovedBots.Core.Loadout.Loadout("bard", "Bard");
        loadout.SetSlot(LoadoutSlot.Backpack, "toolbelt");
        loadout.AddOrUpdateItem("guitar", 1);

        var conflicts = LoadoutResolver.GetItemConflicts(
            loadout.Slots,
            loadout.Items,
            IsTestNonPocketableTwoHanded,
            TestCanUseBagSlot);
        var effective = LoadoutResolver.Resolve([loadout], IsTestNonPocketableTwoHanded, TestCanUseBagSlot);

        conflicts.Should().Equal(LoadoutItemConflict.None);
        effective.Items.Should().BeEquivalentTo([new LoadoutEntry("guitar", 1)]);
    }

    [Fact]
    public void BagUsingNonWeapon_WithBackpack_IsExcludedAndFlagged()
    {
        var loadout = new ImprovedBots.Core.Loadout.Loadout("eng", "Engineer");
        loadout.SetSlot(LoadoutSlot.Backpack, "toolbelt");
        loadout.AddOrUpdateItem("toolbelt", 1);

        var conflicts = LoadoutResolver.GetItemConflicts(
            loadout.Slots,
            loadout.Items,
            IsTestNonPocketableTwoHanded,
            TestCanUseBagSlot);
        var effective = LoadoutResolver.Resolve([loadout], IsTestNonPocketableTwoHanded, TestCanUseBagSlot);

        conflicts.Should().Equal(LoadoutItemConflict.BackpackSlot);
        effective.Items.Should().BeEmpty();
    }

    [Fact]
    public void NonWeaponTwoHanded_CountAboveOne_IsCappedToOneAndFlagged()
    {
        var loadout = new ImprovedBots.Core.Loadout.Loadout("fire", "Firefighter");
        loadout.AddOrUpdateItem("extinguisher", 2);

        var conflicts = LoadoutResolver.GetItemConflicts(
            loadout.Slots,
            loadout.Items,
            IsTestNonPocketableTwoHanded,
            TestCanUseBagSlot);
        var effective = LoadoutResolver.Resolve([loadout], IsTestNonPocketableTwoHanded, TestCanUseBagSlot);

        conflicts.Should().Equal(LoadoutItemConflict.MultipleTwoHandedWeapons);
        effective.Items.Should().BeEquivalentTo([new LoadoutEntry("extinguisher", 1)]);
    }
}
