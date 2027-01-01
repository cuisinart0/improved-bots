using Barotrauma;
using Barotrauma.Items.Components;

namespace ImprovedBots.Common.Items;

/// <summary>
/// Lightweight wrapper around a non-equipment storage container item and its <see cref="ItemContainer"/>.
/// </summary>
public readonly struct StorageContainer
{
    public Item Item { get; }
    public ItemContainer Container { get; }

    private StorageContainer(Item item, ItemContainer container)
    {
        Item = item;
        Container = container;
    }

    public static bool TryFrom(Item? item, out StorageContainer storage)
    {
        if (BotLootAndReturnHelpers.IsStorageContainerItem(item, out ItemContainer? container) &&
            container != null)
        {
            storage = new StorageContainer(item!, container);
            return true;
        }

        storage = default;
        return false;
    }

    public ItemInventory? Inventory => Container.Inventory;
}