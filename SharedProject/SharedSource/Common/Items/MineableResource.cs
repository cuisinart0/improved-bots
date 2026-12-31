using System;
using System.Linq.Expressions;
using ImprovedBots.Core.MineResources;
using Barotrauma;
using Barotrauma.Items.Components;

namespace ImprovedBots.Common.Items;

/// <summary>
/// Lightweight wrapper around a mineable outside ore or harvestable plant resource item.
/// </summary>
public readonly struct MineableResource
{
    public static readonly Identifier OreTag = "ore".ToIdentifier();
    public static readonly Identifier PlantTag = "plant".ToIdentifier();

    private static readonly Type? LevelResourceType =
        typeof(ItemComponent).Assembly.GetType("Barotrauma.Items.Components.LevelResource");

    private static readonly Func<ItemComponent, bool>? LevelResourceAttachedGetter =
        BuildPropertyGetter<bool>(LevelResourceType, "Attached");

    private static readonly Func<ItemComponent, float>? LevelResourceDeattachDurationGetter =
        BuildPropertyGetter<float>(LevelResourceType, "DeattachDuration");

    private static readonly Func<ItemComponent, float>? LevelResourceDeattachTimerGetter =
        BuildPropertyGetter<float>(LevelResourceType, "DeattachTimer");

    public Item Item { get; }

    private MineableResource(Item item)
    {
        Item = item;
    }

    private static Func<ItemComponent, T>? BuildPropertyGetter<T>(Type? targetType, string propName)
    {
        if (targetType == null) { return null; }
        var prop = targetType.GetProperty(propName);
        if (prop == null) { return null; }

        var param = Expression.Parameter(typeof(ItemComponent), "c");
        var cast = Expression.Convert(param, targetType);
        var access = Expression.Property(cast, prop);
        return Expression.Lambda<Func<ItemComponent, T>>(access, param).Compile();
    }

    public static bool IsMatch(Item? item) =>
        item != null &&
        !item.Removed &&
        (item.HasTag(PlantTag) || item.HasTag(OreTag));

    public static bool TryFrom(Item? item, out MineableResource resource)
    {
        if (IsMatch(item))
        {
            resource = new MineableResource(item!);
            return true;
        }

        resource = default;
        return false;
    }

    public bool IsPlant => Item.HasTag(PlantTag);

    public bool IsOre => Item.HasTag(OreTag);

    public ItemComponent? LevelResourceComponent => GetLevelResourceComponent(Item);

    public bool IsAttached => IsLevelResourceAttached(Item);

    public float DeattachTimer => GetDeattachTimer(Item);

    public Pickable? HandPickablePlant => GetHandPickablePlant(Item);

    public bool RequiresPlasmaCutter
    {
        get
        {
            if (Item.Removed || IsPlant)
            {
                return false;
            }

            var lr = GetLevelResourceComponent(Item);
            return lr != null && LevelResourceAttachedGetter != null && LevelResourceAttachedGetter(lr);
        }
    }

    public bool TryBuildSnapshot(Character bot, bool includePlants, out ResourceCandidateSnapshot snapshot)
    {
        snapshot = default;
        if (Item.Removed || Item.Submarine != null || Item.ParentInventory != null)
        {
            return false;
        }

        if (!Item.IsInteractable(bot) || Item.IsHidden || BotInventoryHelpers.IsUnstorableOrBulky(Item))
        {
            return false;
        }

        var levelResource = GetLevelResourceComponent(Item);

        if (IsPlant)
        {
            if (!includePlants) { return false; }
            var pickable = GetHandPickablePlant(Item);
            if (pickable == null || (levelResource == null && !pickable.IsAttached))
            {
                return false;
            }

            snapshot = new ResourceCandidateSnapshot(
                Item.ID,
                Item.WorldPosition.X,
                Item.WorldPosition.Y,
                RequiresPlasmaCutter: false,
                IsPlant: true,
                IsInsideSubOrOutpost: false);
            return true;
        }

        if (IsOre && levelResource != null && float.IsFinite(GetDeattachDuration(levelResource)))
        {
            snapshot = new ResourceCandidateSnapshot(
                Item.ID,
                Item.WorldPosition.X,
                Item.WorldPosition.Y,
                RequiresPlasmaCutter: LevelResourceAttachedGetter != null && LevelResourceAttachedGetter(levelResource),
                IsPlant: false,
                IsInsideSubOrOutpost: false);
            return true;
        }

        return false;
    }

    public static ItemComponent? GetLevelResourceComponent(Item? item)
    {
        if (item == null || item.Removed || LevelResourceType == null) { return null; }

        var components = item.Components;
        for (int i = 0; i < components.Count; i++)
        {
            var c = components[i];
            if (LevelResourceType.IsInstanceOfType(c))
            {
                return c;
            }
        }

        return null;
    }

    public static bool IsLevelResourceAttached(Item? item)
    {
        var lr = GetLevelResourceComponent(item);
        if (lr != null && LevelResourceAttachedGetter != null)
        {
            return LevelResourceAttachedGetter(lr);
        }

        return item?.GetComponent<Holdable>()?.Attached ?? false;
    }

    public static float GetDeattachTimer(Item? item)
    {
        var lr = GetLevelResourceComponent(item);
        return lr != null && LevelResourceDeattachTimerGetter != null
            ? LevelResourceDeattachTimerGetter(lr)
            : 0f;
    }

    private static float GetDeattachDuration(ItemComponent levelResource) =>
        LevelResourceDeattachDurationGetter != null
            ? LevelResourceDeattachDurationGetter(levelResource)
            : 1f;

    public static Pickable? GetHandPickablePlant(Item? item)
    {
        if (item == null || item.Removed) { return null; }

        var components = item.Components;
        for (int i = 0; i < components.Count; i++)
        {
            if (components[i] is Pickable pickable &&
                pickable.CanBePicked &&
                float.IsFinite(pickable.PickingTime) &&
                pickable.PickingTime < float.MaxValue)
            {
                return pickable;
            }
        }

        return null;
    }
}
