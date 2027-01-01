using Barotrauma;
using Microsoft.Xna.Framework;

namespace ImprovedBots.Common;

/// <summary>
/// Recheck-interval cache of the nearest exterior airlock waypoint used when returning to the home sub.
/// </summary>
public struct OutsideReturnWaypointCache
{
    public WayPoint? ExitWaypoint { readonly get; set; }
    public Submarine? ExitWaypointSub { readonly get; set; }
    public float Timer { readonly get; set; }

    public void Tick(float deltaTime) =>
        Timer = Math.Max(0f, Timer - deltaTime);

    public WayPoint? Refresh(Submarine homeSub, Vector2 botWorldPosition, float intervalSeconds)
    {
        if (ExitWaypointSub != homeSub ||
            ExitWaypoint == null ||
            ExitWaypoint.Removed ||
            Timer <= 0f)
        {
            ExitWaypoint = OutsideNavigationHelpers.FindNearestExteriorWaypoint(homeSub, botWorldPosition);
            ExitWaypointSub = homeSub;
            Timer = intervalSeconds;
        }

        return ExitWaypoint;
    }

    public void Clear()
    {
        ExitWaypoint = null;
        ExitWaypointSub = null;
        Timer = 0f;
    }
}