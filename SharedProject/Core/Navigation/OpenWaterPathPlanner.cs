using System;
using System.Collections.Generic;

namespace ImprovedBots.Core.Navigation;

public readonly record struct NavPoint(float X, float Y);

public enum OpenWaterPlanOutcome
{
    ReachedGoal,
    BudgetExhausted,
    SearchExhausted
}

public sealed class OpenWaterPlannerScratch
{
    public Dictionary<(int X, int Y), bool> ClearCache { get; } = new(256);
    public PriorityQueue<(int X, int Y), float> Open { get; } = new(256);
    public Dictionary<(int X, int Y), (int X, int Y)> CameFrom { get; } = new(256);
    public Dictionary<(int X, int Y), float> GScore { get; } = new(256);
    public HashSet<(int X, int Y)> Closed { get; } = new(256);
    public List<NavPoint> RawPoints { get; } = new(32);
    public List<NavPoint> SmoothedPoints { get; } = new(16);

    public void Clear()
    {
        ClearCache.Clear();
        Open.Clear();
        CameFrom.Clear();
        GScore.Clear();
        Closed.Clear();
        RawPoints.Clear();
        SmoothedPoints.Clear();
    }
}

public sealed class OpenWaterPathPlan
{
    public IReadOnlyList<NavPoint> Waypoints { get; }
    public bool ReachedGoal { get; }
    public bool IsDirect { get; }
    public int ExpandedNodes { get; }
    public OpenWaterPlanOutcome Outcome { get; }

    public OpenWaterPathPlan(
        IReadOnlyList<NavPoint> waypoints,
        bool reachedGoal,
        bool isDirect,
        int expandedNodes,
        OpenWaterPlanOutcome? outcome = null)
    {
        Waypoints = waypoints;
        ReachedGoal = reachedGoal;
        IsDirect = isDirect;
        ExpandedNodes = expandedNodes;
        Outcome = outcome ?? (reachedGoal ? OpenWaterPlanOutcome.ReachedGoal : OpenWaterPlanOutcome.BudgetExhausted);
    }
}

/// <summary>
/// Pure 2D grid A* + line-of-sight string-pulling planner for open-water navigation around
/// submarines, wrecks, and cave terrain. Zero Barotrauma runtime dependencies.
/// </summary>
public static class OpenWaterPathPlanner
{
    public const float DefaultCellSize = 150f;
    public const int DefaultMaxExpandedNodes = 1600;

    private static readonly (int Dx, int Dy, float Cost)[] Directions =
    {
        (1, 0, 1f),
        (-1, 0, 1f),
        (0, 1, 1f),
        (0, -1, 1f),
        (1, 1, 1.41421356f),
        (1, -1, 1.41421356f),
        (-1, 1, 1.41421356f),
        (-1, -1, 1.41421356f),
    };

    public static OpenWaterPathPlan? Plan(
        NavPoint start,
        NavPoint goal,
        float goalAcceptanceRadius,
        Func<float, float, bool> isCellClear,
        Func<float, float, float, float, bool> isSegmentClear,
        float cellSize = DefaultCellSize,
        int maxExpandedNodes = DefaultMaxExpandedNodes,
        Func<float, float, float>? getCellPenalty = null,
        OpenWaterPlannerScratch? scratch = null)
    {
        if (cellSize <= 1f) { cellSize = DefaultCellSize; }
        if (maxExpandedNodes < 16) { maxExpandedNodes = 16; }
        if (goalAcceptanceRadius < 0f) { goalAcceptanceRadius = 0f; }

        float startToGoalDistSq = DistSq(start.X, start.Y, goal.X, goal.Y);
        if (startToGoalDistSq <= 1f || isSegmentClear(start.X, start.Y, goal.X, goal.Y))
        {
            return new OpenWaterPathPlan(new[] { goal }, reachedGoal: true, isDirect: true, expandedNodes: 0, OpenWaterPlanOutcome.ReachedGoal);
        }

        // Grid anchored at start so (0, 0) is always the exact bot position.
        var startCell = (X: 0, Y: 0);
        int goalGx = (int)MathF.Round((goal.X - start.X) / cellSize);
        int goalGy = (int)MathF.Round((goal.Y - start.Y) / cellSize);
        float acceptSq = goalAcceptanceRadius * goalAcceptanceRadius;
        float adjacentToSurfaceLimit = MathF.Max(goalAcceptanceRadius, cellSize) * 1.65f;
        float closeEnoughToSurfaceSq = adjacentToSurfaceLimit * adjacentToSurfaceLimit;

        // Bound search box generously around start & goal so unreachable pockets terminate quickly.
        int padCells = Math.Max(14, (int)MathF.Ceiling(MathF.Sqrt(startToGoalDistSq) / cellSize) + 12);
        int minGx = Math.Min(0, goalGx) - padCells;
        int maxGx = Math.Max(0, goalGx) + padCells;
        int minGy = Math.Min(0, goalGy) - padCells;
        int maxGy = Math.Max(0, goalGy) + padCells;

        scratch ??= new OpenWaterPlannerScratch();
        scratch.Clear();

        var clearCache = scratch.ClearCache;
        bool IsClear((int X, int Y) c)
        {
            if (c.X == 0 && c.Y == 0) { return true; }
            if (clearCache.TryGetValue(c, out bool cached)) { return cached; }
            float wx = start.X + c.X * cellSize;
            float wy = start.Y + c.Y * cellSize;
            bool ok = isCellClear(wx, wy);
            clearCache[c] = ok;
            return ok;
        }

        var open = scratch.Open;
        var cameFrom = scratch.CameFrom;
        var gScore = scratch.GScore;
        gScore[startCell] = 0f;
        var closed = scratch.Closed;

        open.Enqueue(startCell, OctileHeuristic(0, 0, goalGx, goalGy));

        (int X, int Y)? reachedCell = null;
        (int X, int Y) closestCell = startCell;
        float closestDistSq = startToGoalDistSq;
        int expanded = 0;

        while (open.Count > 0 && expanded < maxExpandedNodes)
        {
            var current = open.Dequeue();
            if (!closed.Add(current))
            {
                continue;
            }

            expanded++;
            float cx = start.X + current.X * cellSize;
            float cy = start.Y + current.Y * cellSize;
            float distSqToGoal = DistSq(cx, cy, goal.X, goal.Y);

            if (distSqToGoal < closestDistSq)
            {
                closestDistSq = distSqToGoal;
                closestCell = current;
            }

            if (current.X != 0 || current.Y != 0)
            {
                // Goal reached if within acceptance radius with clear LOS to goal,
                // or directly adjacent to a rock-embedded goal (e.g. attached ore vein).
                if (distSqToGoal <= acceptSq && isSegmentClear(cx, cy, goal.X, goal.Y))
                {
                    reachedCell = current;
                    break;
                }

                if (distSqToGoal <= closeEnoughToSurfaceSq &&
                    current.X == goalGx &&
                    current.Y == goalGy)
                {
                    reachedCell = current;
                    break;
                }
            }

            float currentG = gScore[current];
            for (int i = 0; i < Directions.Length; i++)
            {
                var (dx, dy, stepCost) = Directions[i];
                var next = (X: current.X + dx, Y: current.Y + dy);

                if (next.X < minGx || next.X > maxGx || next.Y < minGy || next.Y > maxGy)
                {
                    continue;
                }
                if (closed.Contains(next))
                {
                    continue;
                }

                bool nextIsGoalCell = next.X == goalGx && next.Y == goalGy;
                if (!nextIsGoalCell && !IsClear(next))
                {
                    continue;
                }

                // Prevent cutting diagonally across solid corners.
                if (dx != 0 && dy != 0)
                {
                    if (!IsClear((current.X + dx, current.Y)) || !IsClear((current.X, current.Y + dy)))
                    {
                        continue;
                    }
                }

                // If next is the goal cell itself and blocked (e.g. embedded in rock), stop at current if close enough.
                if (nextIsGoalCell && !IsClear(next))
                {
                    if (distSqToGoal <= closeEnoughToSurfaceSq)
                    {
                        reachedCell = current;
                        break;
                    }
                    continue;
                }

                float penalty = 0f;
                if (getCellPenalty != null && !nextIsGoalCell)
                {
                    float nwx = start.X + next.X * cellSize;
                    float nwy = start.Y + next.Y * cellSize;
                    penalty = MathF.Max(0f, getCellPenalty(nwx, nwy));
                }

                float tentativeG = currentG + stepCost + penalty;
                if (!gScore.TryGetValue(next, out float existingG) || tentativeG < existingG)
                {
                    cameFrom[next] = current;
                    gScore[next] = tentativeG;
                    float f = tentativeG + OctileHeuristic(next.X, next.Y, goalGx, goalGy) * 1.05f;
                    open.Enqueue(next, f);
                }
            }

            if (reachedCell.HasValue)
            {
                break;
            }
        }

        bool reached = reachedCell.HasValue;
        bool budgetExhausted = !reached && open.Count > 0 && expanded >= maxExpandedNodes;
        OpenWaterPlanOutcome outcome;
        (int X, int Y) endCell;
        if (reached)
        {
            endCell = reachedCell!.Value;
            outcome = OpenWaterPlanOutcome.ReachedGoal;
        }
        else if (budgetExhausted && closestCell != startCell && closestDistSq < startToGoalDistSq * 0.9f)
        {
            endCell = closestCell;
            outcome = OpenWaterPlanOutcome.BudgetExhausted;
        }
        else
        {
            return null;
        }

        // Reconstruct grid path (excluding start cell).
        var rawPoints = scratch.RawPoints;
        rawPoints.Clear();
        var cursor = endCell;
        while (cursor != startCell)
        {
            rawPoints.Add(new NavPoint(start.X + cursor.X * cellSize, start.Y + cursor.Y * cellSize));
            if (!cameFrom.TryGetValue(cursor, out cursor))
            {
                break;
            }
        }
        rawPoints.Reverse();

        // Append exact goal only if the final segment to goal is unobstructed; otherwise stop at the last clear cell
        // (crucial for ores embedded in rock walls so the bot stops cleanly in front of the wall within cutter reach).
        if (reached)
        {
            NavPoint last = rawPoints.Count > 0 ? rawPoints[^1] : start;
            if (DistSq(last.X, last.Y, goal.X, goal.Y) > 16f && isSegmentClear(last.X, last.Y, goal.X, goal.Y))
            {
                rawPoints.Add(goal);
            }
        }

        if (rawPoints.Count == 0)
        {
            return new OpenWaterPathPlan(new[] { goal }, reachedGoal: reached, isDirect: true, expandedNodes: expanded, outcome: outcome);
        }

        var smoothed = SmoothPath(start, rawPoints, isSegmentClear, scratch.SmoothedPoints);
        return new OpenWaterPathPlan(smoothed, reachedGoal: reached, isDirect: false, expandedNodes: expanded, outcome: outcome);
    }

    private const int SmoothLookaheadWindow = 20;

    private static List<NavPoint> SmoothPath(
        NavPoint start,
        List<NavPoint> rawPoints,
        Func<float, float, float, float, bool> isSegmentClear,
        List<NavPoint> buffer)
    {
        buffer.Clear();
        NavPoint anchor = start;
        int idx = 0;

        while (idx < rawPoints.Count)
        {
            int furthest = idx;
            int maxProbe = Math.Min(rawPoints.Count - 1, idx + SmoothLookaheadWindow);
            for (int probe = maxProbe; probe > idx; probe--)
            {
                if (isSegmentClear(anchor.X, anchor.Y, rawPoints[probe].X, rawPoints[probe].Y))
                {
                    furthest = probe;
                    break;
                }
            }

            NavPoint chosen = rawPoints[furthest];
            buffer.Add(chosen);
            anchor = chosen;
            idx = furthest + 1;
        }

        return new List<NavPoint>(buffer);
    }

    private static float OctileHeuristic(int ax, int ay, int bx, int by)
    {
        int dx = Math.Abs(ax - bx);
        int dy = Math.Abs(ay - by);
        int min = Math.Min(dx, dy);
        int max = Math.Max(dx, dy);
        return (max - min) + min * 1.41421356f;
    }

    private static float DistSq(float ax, float ay, float bx, float by)
    {
        float dx = ax - bx;
        float dy = ay - by;
        return dx * dx + dy * dy;
    }
}
