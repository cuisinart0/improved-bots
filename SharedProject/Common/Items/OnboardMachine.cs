using Barotrauma;
using Barotrauma.Items.Components;

namespace ImprovedBots.Common.Items;

/// <summary>
/// Shared TryFrom helpers for onboard fabricators, deconstructors, and reactors.
/// </summary>
public readonly struct FabricatorMachine
{
    public Item Item { get; }
    public Fabricator Fabricator { get; }

    private FabricatorMachine(Item item, Fabricator fabricator)
    {
        Item = item;
        Fabricator = fabricator;
    }

    public static bool TryFrom(Item? item, out FabricatorMachine machine)
    {
        if (item.TryGetComponent(out Fabricator fabricator))
        {
            machine = new FabricatorMachine(item!, fabricator);
            return true;
        }

        machine = default;
        return false;
    }
}

public readonly struct DeconstructorMachine
{
    public Item Item { get; }
    public Deconstructor Deconstructor { get; }

    private DeconstructorMachine(Item item, Deconstructor deconstructor)
    {
        Item = item;
        Deconstructor = deconstructor;
    }

    public static bool TryFrom(Item? item, out DeconstructorMachine machine)
    {
        if (item.TryGetComponent(out Deconstructor deconstructor))
        {
            machine = new DeconstructorMachine(item!, deconstructor);
            return true;
        }

        machine = default;
        return false;
    }
}

public readonly struct ReactorMachine
{
    public Item Item { get; }
    public Reactor Reactor { get; }

    private ReactorMachine(Item item, Reactor reactor)
    {
        Item = item;
        Reactor = reactor;
    }

    public static bool TryFrom(Item? item, out ReactorMachine machine)
    {
        if (item.TryGetComponent(out Reactor reactor))
        {
            machine = new ReactorMachine(item!, reactor);
            return true;
        }

        machine = default;
        return false;
    }
}