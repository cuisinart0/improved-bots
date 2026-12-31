using Barotrauma;

namespace ImprovedBots.Common;

/// <summary>
/// Zero-allocation wrapper around a character's <see cref="CharacterInventory"/> providing
/// named limb-slot accessors and a deduplicated <see cref="HeldItems"/> enumerator.
/// </summary>
public readonly struct BotInventory
{
    public CharacterInventory Inventory { get; }

    public BotInventory(CharacterInventory inventory)
    {
        Inventory = inventory;
    }

    public static bool TryFrom(Character? bot, out BotInventory inventory)
    {
        if (bot?.Inventory != null)
        {
            inventory = new BotInventory(bot.Inventory);
            return true;
        }

        inventory = default;
        return false;
    }

    public Item? RightHand => Inventory.GetItemInLimbSlot(InvSlotType.RightHand);
    public Item? LeftHand => Inventory.GetItemInLimbSlot(InvSlotType.LeftHand);
    public Item? Bag => Inventory.GetItemInLimbSlot(InvSlotType.Bag);
    public Item? OuterClothes => Inventory.GetItemInLimbSlot(InvSlotType.OuterClothes);
    public Item? Head => Inventory.GetItemInLimbSlot(InvSlotType.Head);

    public bool IsBagEmpty => Bag == null;
    public bool AreBothHandsEmpty => RightHand == null && LeftHand == null;

    public Item? GetSlot(InvSlotType slot) => Inventory.GetItemInLimbSlot(slot);

    /// <summary>
    /// Zero-allocation enumerable over non-null, non-removed held items in RightHand -&gt; LeftHand order,
    /// automatically deduplicating two-handed items occupying both hand slots.
    /// </summary>
    public HeldItemsEnumerable HeldItems() => new(RightHand, LeftHand);

    public readonly struct HeldItemsEnumerable
    {
        private readonly Item? _first;
        private readonly Item? _second;

        internal HeldItemsEnumerable(Item? right, Item? left)
        {
            Item? r = right != null && !right.Removed ? right : null;
            Item? l = left != null && !left.Removed && left != r ? left : null;
            if (r != null)
            {
                _first = r;
                _second = l;
            }
            else
            {
                _first = l;
                _second = null;
            }
        }

        public HeldItemsEnumerator GetEnumerator() => new(_first, _second);
    }

    public struct HeldItemsEnumerator
    {
        private readonly Item? _first;
        private readonly Item? _second;
        private Item? _current;
        private int _index;

        internal HeldItemsEnumerator(Item? first, Item? second)
        {
            _first = first;
            _second = second;
            _current = null;
            _index = 0;
        }

        public Item Current => _current!;

        public bool MoveNext()
        {
            if (_index == 0)
            {
                _index = 1;
                if (_first != null)
                {
                    _current = _first;
                    return true;
                }
                return false;
            }

            if (_index == 1)
            {
                _index = 2;
                if (_second != null)
                {
                    _current = _second;
                    return true;
                }
            }

            return false;
        }
    }
}
