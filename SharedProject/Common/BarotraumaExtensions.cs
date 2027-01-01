using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;

namespace ImprovedBots.Common;

/// <summary>
/// Thin Barotrauma entity predicates used in guards and LINQ so features stop repeating
/// Removed / IsDead / HumanAIController / distance checks.
/// </summary>
public static class BarotraumaExtensions
{
    public static bool IsPresent(this Entity? entity) =>
        entity is { Removed: false };

    public static bool IsAbsent(this Entity? entity) =>
        entity is null or { Removed: true };

    public static bool IsAliveAndPresent(this Character? character) =>
        character is { Removed: false, IsDead: false };

    public static bool IsAbsentOrDead(this Character? character) =>
        character is null or { Removed: true } or { IsDead: true };

    public static bool IsOutside(this Character? character) =>
        character is { Removed: false, CurrentHull: null };

    public static bool IsOutside(this Item? item) =>
        item is { Removed: false, CurrentHull: null };

    public static bool IsActiveCombatant(this Character? character) =>
        character is
        {
            Removed: false,
            IsDead: false,
            IsUnconscious: false,
            IsHandcuffed: false
        };

    public static bool TryGetHumanAI(this Character? character, out HumanAIController humanAI)
    {
        if (character is { Removed: false, AIController: HumanAIController hai })
        {
            humanAI = hai;
            return true;
        }

        humanAI = null!;
        return false;
    }

    public static bool TryGetLivingBot(ushort entityId, out Character bot)
    {
        if (Entity.FindEntityByID(entityId) is Character candidate &&
            candidate.IsAliveAndPresent() &&
            candidate.IsBot)
        {
            bot = candidate;
            return true;
        }

        bot = null!;
        return false;
    }

    public static bool TryFindItem(ushort entityId, out Item item)
    {
        if (Entity.FindEntityByID(entityId) is Item candidate && candidate.IsPresent())
        {
            item = candidate;
            return true;
        }

        item = null!;
        return false;
    }

    public static bool IsPresentWithId(this Item? item, HashSet<ushort> ids) =>
        item.IsPresent() && ids.Contains(item!.ID);

    public static bool HasCondition(this Item? item) =>
        item.IsPresent() && item!.Condition > 0f;

    public static bool HasComponent<T>(this Item? item)
        where T : ItemComponent =>
        item.IsPresent() && item!.GetComponent<T>() != null;

    public static bool TryGetComponent<T>(this Item? item, out T component)
        where T : ItemComponent
    {
        if (item.IsPresent())
        {
            T? found = item!.GetComponent<T>();
            if (found != null)
            {
                component = found;
                return true;
            }
        }

        component = null!;
        return false;
    }

    public static bool IsInteractableFor(this Item? item, Character bot) =>
        item.IsPresent() &&
        item!.IsInteractable(bot) &&
        item.HasAccess(bot) &&
        !item.IsHidden &&
        !item.IsStuckInHandSlot;

    public static bool IsOnAllowedSub(this Item? item, HashSet<Submarine> allowedSubs) =>
        item.IsPresent() &&
        item!.Submarine != null &&
        allowedSubs.Contains(item.Submarine);

    public static bool IsOnAllowedSub(this Character? character, HashSet<Submarine> allowedSubs) =>
        character.IsPresent() &&
        character!.Submarine != null &&
        allowedSubs.Contains(character.Submarine);

    public static bool IsCarriedBy(this Item? item, Entity owner) =>
        item.IsPresent() && item!.GetRootInventoryOwner() == owner;

    public static float DistanceSquaredTo(this ISpatialEntity a, ISpatialEntity b) =>
        Vector2.DistanceSquared(a.WorldPosition, b.WorldPosition);

    public static bool IsWithinRadius(this ISpatialEntity a, ISpatialEntity b, float radius) =>
        a.DistanceSquaredTo(b) <= radius * radius;

    public static bool IsWithinRadius(this Vector2 a, Vector2 b, float radius) =>
        Vector2.DistanceSquared(a, b) <= radius * radius;

    public static List<Item> FindPresentItems(
        this Inventory inventory,
        Predicate<Item>? predicate = null,
        bool recursive = false) =>
        inventory.FindAllItems(
            it => it.IsPresent() && (predicate == null || predicate(it)),
            recursive);
}