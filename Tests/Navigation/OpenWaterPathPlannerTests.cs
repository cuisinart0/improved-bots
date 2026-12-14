using System;
using FluentAssertions;
using ImprovedBots.Core.Navigation;
using Xunit;

namespace ImprovedBots.Tests.Navigation;

public sealed class OpenWaterPathPlannerTests
{
    [Fact]
    public void Plan_ReturnsDirectPath_WhenUnobstructed()
    {
        var plan = OpenWaterPathPlanner.Plan(
            new NavPoint(0f, 0f),
            new NavPoint(1200f, -600f),
            goalAcceptanceRadius: 120f,
            isCellClear: (_, _) => true,
            isSegmentClear: (_, _, _, _) => true);

        plan.Should().NotBeNull();
        plan!.IsDirect.Should().BeTrue();
        plan.ReachedGoal.Should().BeTrue();
        plan.Waypoints.Should().HaveCount(1);
        plan.Waypoints[0].Should().Be(new NavPoint(1200f, -600f));
    }

    [Fact]
    public void Plan_RoutesAroundSubmarineAndCaveWall()
    {
        // Solid sub box [-600..600, -200..200] between start (0, 350) and goal (0, -450).
        bool IsPointBlocked(float x, float y) => x >= -600f && x <= 600f && y >= -200f && y <= 200f;

        bool IsSegmentClear(float x0, float y0, float x1, float y1)
        {
            const int steps = 24;
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps;
                if (IsPointBlocked(x0 + (x1 - x0) * t, y0 + (y1 - y0) * t))
                {
                    return false;
                }
            }
            return true;
        }

        var plan = OpenWaterPathPlanner.Plan(
            new NavPoint(0f, 350f),
            new NavPoint(0f, -450f),
            goalAcceptanceRadius: 120f,
            isCellClear: (x, y) => !IsPointBlocked(x, y),
            isSegmentClear: IsSegmentClear,
            cellSize: 150f);

        plan.Should().NotBeNull();
        plan!.IsDirect.Should().BeFalse();
        plan.ReachedGoal.Should().BeTrue();
        plan.Waypoints.Count.Should().BeGreaterThanOrEqualTo(2);
        plan.Waypoints.Count.Should().BeLessThanOrEqualTo(6);

        // Verify every smoothed segment stays completely clear of the obstacle.
        NavPoint prev = new(0f, 350f);
        foreach (var wp in plan.Waypoints)
        {
            IsSegmentClear(prev.X, prev.Y, wp.X, wp.Y).Should().BeTrue();
            prev = wp;
        }
    }

    [Fact]
    public void Plan_StopsCleanlyAtRockSurface_ForEmbeddedOre()
    {
        // Solid rock wall at x >= 450; ore embedded at x = 520, y = 0.
        bool IsBlocked(float x, float y) => x >= 450f;

        bool IsSegmentClear(float x0, float y0, float x1, float y1)
        {
            const int steps = 16;
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps;
                if (IsBlocked(x0 + (x1 - x0) * t, y0 + (y1 - y0) * t))
                {
                    return false;
                }
            }
            return true;
        }

        var plan = OpenWaterPathPlanner.Plan(
            new NavPoint(0f, 0f),
            new NavPoint(520f, 0f),
            goalAcceptanceRadius: 150f,
            isCellClear: (x, y) => !IsBlocked(x, y),
            isSegmentClear: IsSegmentClear,
            cellSize: 150f);

        plan.Should().NotBeNull();
        plan!.ReachedGoal.Should().BeTrue();
        plan.Waypoints[^1].X.Should().BeLessThan(450f);
    }

    [Fact]
    public void Plan_ReturnsNull_WhenCompletelyWalledOff()
    {
        // Bot sealed inside a small closed box [-100..100, -100..100].
        bool IsClear(float x, float y) => MathF.Abs(x) <= 100f && MathF.Abs(y) <= 100f;

        var plan = OpenWaterPathPlanner.Plan(
            new NavPoint(0f, 0f),
            new NavPoint(1200f, 0f),
            goalAcceptanceRadius: 120f,
            isCellClear: IsClear,
            isSegmentClear: (x0, y0, x1, y1) => IsClear(x0, y0) && IsClear(x1, y1),
            cellSize: 150f);

        plan.Should().BeNull();
    }

    [Fact]
    public void Plan_ReturnsBudgetExhaustedPartial_WhenNodeCapHitWithProgress()
    {
        // Corridor requiring a long detour around a wall so a tiny node budget exhausts mid-search while making progress.
        bool IsBlocked(float x, float y) => x >= 400f && x <= 550f && y >= -1200f && y <= 1200f;

        bool IsSegmentClear(float x0, float y0, float x1, float y1)
        {
            const int steps = 24;
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps;
                if (IsBlocked(x0 + (x1 - x0) * t, y0 + (y1 - y0) * t))
                {
                    return false;
                }
            }
            return true;
        }

        var plan = OpenWaterPathPlanner.Plan(
            new NavPoint(0f, 0f),
            new NavPoint(900f, 0f),
            goalAcceptanceRadius: 100f,
            isCellClear: (x, y) => !IsBlocked(x, y),
            isSegmentClear: IsSegmentClear,
            cellSize: 150f,
            maxExpandedNodes: 20);

        plan.Should().NotBeNull();
        plan!.ReachedGoal.Should().BeFalse();
        plan.Outcome.Should().Be(OpenWaterPlanOutcome.BudgetExhausted);
        plan.Waypoints.Should().NotBeEmpty();
    }

    [Fact]
    public void Plan_ReturnsNull_WhenSearchExhausted()
    {
        bool IsClear(float x, float y) => x >= -150f && x <= 150f && y >= -150f && y <= 150f;

        var plan = OpenWaterPathPlanner.Plan(
            new NavPoint(0f, 0f),
            new NavPoint(900f, 0f),
            goalAcceptanceRadius: 100f,
            isCellClear: IsClear,
            isSegmentClear: (x0, y0, x1, y1) => IsClear(x0, y0) && IsClear(x1, y1),
            cellSize: 150f,
            maxExpandedNodes: 500);

        plan.Should().BeNull();
    }

    [Fact]
    public void Plan_DetoursAroundSoftPenaltyHazard_WhenClearRouteExists()
    {
        // Soft hazard disc centered at (450, 0) with radius 180.
        static bool InSoftZone(float x, float y) => (x - 450f) * (x - 450f) + y * y <= 180f * 180f;

        static bool IsSegmentClear(float x0, float y0, float x1, float y1)
        {
            const int steps = 24;
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps;
                if (InSoftZone(x0 + (x1 - x0) * t, y0 + (y1 - y0) * t))
                {
                    return false;
                }
            }
            return true;
        }

        var plan = OpenWaterPathPlanner.Plan(
            new NavPoint(0f, 0f),
            new NavPoint(900f, 0f),
            goalAcceptanceRadius: 120f,
            isCellClear: (_, _) => true,
            isSegmentClear: IsSegmentClear,
            cellSize: 150f,
            getCellPenalty: (x, y) => InSoftZone(x, y) ? 12f : 0f);

        plan.Should().NotBeNull();
        plan!.ReachedGoal.Should().BeTrue();
        plan.Outcome.Should().Be(OpenWaterPlanOutcome.ReachedGoal);
        plan.IsDirect.Should().BeFalse();

        NavPoint prev = new(0f, 0f);
        foreach (var wp in plan.Waypoints)
        {
            IsSegmentClear(prev.X, prev.Y, wp.X, wp.Y).Should().BeTrue();
            prev = wp;
        }
    }

    [Fact]
    public void Plan_TraversesSoftPenaltyTunnel_WhenNoDetourExists()
    {
        // Narrow corridor |y| <= 80; soft hazard covers x in [300..600].
        static bool IsTunnelClear(float x, float y) => MathF.Abs(y) <= 80f;
        static bool InSoftZone(float x, float y) => x >= 300f && x <= 600f;

        static bool IsSegmentClear(float x0, float y0, float x1, float y1)
        {
            const int steps = 16;
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps;
                float x = x0 + (x1 - x0) * t;
                float y = y0 + (y1 - y0) * t;
                if (!IsTunnelClear(x, y) || InSoftZone(x, y))
                {
                    return false;
                }
            }
            return true;
        }

        var plan = OpenWaterPathPlanner.Plan(
            new NavPoint(0f, 0f),
            new NavPoint(900f, 0f),
            goalAcceptanceRadius: 120f,
            isCellClear: IsTunnelClear,
            isSegmentClear: IsSegmentClear,
            cellSize: 150f,
            getCellPenalty: (x, y) => InSoftZone(x, y) ? 12f : 0f);

        plan.Should().NotBeNull();
        plan!.ReachedGoal.Should().BeTrue();
        plan.Outcome.Should().Be(OpenWaterPlanOutcome.ReachedGoal);
    }

    [Fact]
    public void Plan_ReusesScratchBufferAcrossCalls()
    {
        var scratch = new OpenWaterPlannerScratch();

        // First call: blocked wall forcing detour.
        bool IsBlocked1(float x, float y) => x >= 250f && x <= 400f && y >= -300f && y <= 300f;
        bool IsSegClear1(float x0, float y0, float x1, float y1)
        {
            for (int i = 0; i <= 16; i++)
            {
                float t = i / 16f;
                if (IsBlocked1(x0 + (x1 - x0) * t, y0 + (y1 - y0) * t)) { return false; }
            }
            return true;
        }

        var plan1 = OpenWaterPathPlanner.Plan(
            new NavPoint(0f, 0f),
            new NavPoint(750f, 0f),
            120f,
            (x, y) => !IsBlocked1(x, y),
            IsSegClear1,
            scratch: scratch);

        plan1.Should().NotBeNull();
        plan1!.ReachedGoal.Should().BeTrue();
        plan1.IsDirect.Should().BeFalse();

        // Second call with same scratch: open water (no wall) should return direct path.
        var plan2 = OpenWaterPathPlanner.Plan(
            new NavPoint(0f, 0f),
            new NavPoint(750f, 0f),
            120f,
            (_, _) => true,
            (_, _, _, _) => true,
            scratch: scratch);

        plan2.Should().NotBeNull();
        plan2!.ReachedGoal.Should().BeTrue();
        plan2.IsDirect.Should().BeTrue();
    }
}
