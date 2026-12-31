using Barotrauma;
using Microsoft.Xna.Framework;

namespace ImprovedBots.Common;

/// <summary>
/// Shared helpers for safe interior <see cref="AIObjectiveGoTo"/> navigation and direct-reach checks.
/// </summary>
public static class InteriorNavigationHelpers
{
    public static AIObjectiveGoTo CreateSafeInteriorGoTo(
        ISpatialEntity target,
        Character character,
        AIObjectiveManager objectiveManager,
        float? minimumCloseEnoughDistance = null,
        float? closeEnough = null,
        bool allowNullWaypointHull = false)
    {
        var goTo = new AIObjectiveGoTo(
            target,
            character,
            objectiveManager,
            getDivingGearIfNeeded: false,
            minimumCloseEnoughDistance: minimumCloseEnoughDistance ?? AIObjectiveGetItem.DefaultReach)
        {
            AllowGoingOutside = false,
            SpeakIfFails = false,
            ExtraNodeFilter = node =>
                (allowNullWaypointHull && node.Waypoint?.CurrentHull == null) ||
                !HullSafetyHelpers.IsHullUnsafeForBot(node.Waypoint?.CurrentHull, character)
        };

        if (closeEnough.HasValue)
        {
            goTo.CloseEnough = closeEnough.Value;
        }

        return goTo;
    }

    public static bool IsWithinDirectReach(
        Character character,
        Entity? target,
        Hull? targetHull,
        bool allowNullTargetHull = true)
    {
        if (character == null || target == null || target.Removed) { return false; }
        if (target is Item targetItem && character.CanInteractWith(targetItem, checkLinked: false))
        {
            return true;
        }

        return Vector2.Distance(character.WorldPosition, target.WorldPosition) <= AIObjectiveGetItem.MaxReach &&
               ((allowNullTargetHull && targetHull == null) || character.CurrentHull == targetHull);
    }
}
