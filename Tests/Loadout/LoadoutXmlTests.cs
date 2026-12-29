using System.Collections.Generic;
using ImprovedBots.Core.Loadout;
using FluentAssertions;
using Xunit;

namespace ImprovedBots.Tests.LoadoutTests;

public sealed class LoadoutXmlTests
{
    [Fact]
    public void DefaultLoadouts_MatchDocumentedPresets()
    {
        var defaults = DefaultLoadouts.CreateAll();
        defaults.Should().HaveCount(5);

        defaults.Select(l => (l.Id, l.Name)).Should().BeEquivalentTo(new[]
        {
            ("captain", "Captain"),
            ("engineer", "Engineer"),
            ("mechanic", "Mechanic"),
            ("medicaldoctor", "Medic"),
            ("securityofficer", "Security Officer")
        }, opts => opts.WithStrictOrdering());

        foreach (var preset in defaults)
        {
            preset.Items.Should().BeEmpty();
            foreach (var slot in LoadoutSlots.DisplayOrder)
            {
                preset.GetSlot(slot).Should().BeNull();
            }
        }
    }

    [Fact]
    public void XmlRoundTrip_PreservesSlotsAndItems_AndRejectsIdCards()
    {
        var custom = new ImprovedBots.Core.Loadout.Loadout(" Boarding ", "Boarding Team");
        custom.SetSlot(LoadoutSlot.Outer, "divingsuit");
        custom.SetSlot(LoadoutSlot.Headgear, "idcard"); // forbidden
        custom.AddOrUpdateItem("smg", 1);
        custom.AddOrUpdateItem("smgmagazine", 4);
        custom.AddOrUpdateItem("identitycard", 1); // forbidden

        var xml = LoadoutXmlSerializer.ToXml([custom]);
        var restored = LoadoutXmlSerializer.FromXml(xml);

        restored.Should().ContainSingle();
        var item = restored[0];
        item.Id.Should().Be("Boarding");
        item.Name.Should().Be("Boarding Team");
        item.GetSlot(LoadoutSlot.Outer).Should().Be("divingsuit");
        item.GetSlot(LoadoutSlot.Headgear).Should().BeNull();
        item.Items.Should().HaveCount(2);
        item.Items[0].Should().BeEquivalentTo(new LoadoutEntry("smg", 1));
        item.Items[1].Should().BeEquivalentTo(new LoadoutEntry("smgmagazine", 4));
    }

    [Fact]
    public void AssignmentsXmlRoundTrip_PreservesOrderedLists()
    {
        var map = new Dictionary<int, List<string>>
        {
            [12345] = ["captain", "boarding"],
            [67890] = ["medic"]
        };

        var xml = LoadoutXmlSerializer.AssignmentsToXml(map);
        var restored = LoadoutXmlSerializer.AssignmentsFromXml(xml);

        restored.Should().HaveCount(2);
        restored[12345].Should().Equal("captain", "boarding");
        restored[67890].Should().Equal("medic");
    }

    [Fact]
    public void AddItemIfMissing_PreservesExistingCount_AndAddsNewItems()
    {
        var loadout = new ImprovedBots.Core.Loadout.Loadout("test", "Test");
        loadout.AddOrUpdateItem("bandage", 6);

        loadout.AddItemIfMissing("BANDAGE", 1).Should().BeFalse();
        loadout.Items.Should().ContainSingle(e => e.PrefabId == "bandage" && e.Count == 6);

        loadout.AddItemIfMissing("wrench", 1).Should().BeTrue();
        loadout.Items.Should().Contain(e => e.PrefabId == "wrench" && e.Count == 1);

        loadout.AddItemIfMissing("idcard", 1).Should().BeFalse();
        loadout.Items.Should().NotContain(e => e.PrefabId == "idcard");
    }
}
