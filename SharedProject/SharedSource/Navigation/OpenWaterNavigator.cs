using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Barotrauma;
using Barotrauma.Items.Components;
using FarseerPhysics;
using FarseerPhysics.Dynamics;
using ImprovedBots.Core.Navigation;
using ImprovedBots.LootCorpses;
using ImprovedBots.MineResources;
using Microsoft.Xna.Framework;
using Voronoi2;

namespace ImprovedBots.Navigation;

internal enum OpenWaterNavStatus
{
    Moving,
    Arrived,
    BreakObstacle,
    Unreachable
}

internal enum ObstacleCutResult
{
    Cutting,
    Destroyed,
    CannotCut,
    TimedOut
}

internal readonly record struct CaveHazardZone(
    Vector2 Center,
    float Radius,
    bool IsDestructible,
    bool IsSoftHazard,
    LevelObject LevelObject);

internal sealed class BreakableObstacleTarget
{
    public Vector2 HitWorldPos { get; }
    public float HazardRadius { get; }
    public float SafeStandoffDistance { get; }
    public DestructibleLevelWall? Wall { get; }
    public LevelObject? LevelObject { get; }

    public BreakableObstacleTarget(
        Vector2 hitWorldPos,
        float hazardRadius,
        float safeStandoffDistance,
        DestructibleLevelWall? wall,
        LevelObject? levelObject)
    {
        HitWorldPos = hitWorldPos;
        HazardRadius = hazardRadius;
        SafeStandoffDistance = safeStandoffDistance;
        Wall = wall;
        LevelObject = levelObject;
    }

    public bool IsAlive
    {
        get
        {
            if (Wall != null)
            {
                return !Wall.Destroyed && Wall.Health > 0f && Wall.Body != null;
            }
            if (LevelObject != null)
            {
                if (LevelObject.Health <= 0f) { return false; }
                if (LevelObject.Triggers != null && LevelObject.Triggers.Count > 0)
                {
                    bool allTriggered = true;
                    for (int i = 0; i < LevelObject.Triggers.Count; i++)
                    {
                        if (!LevelObject.Triggers[i].IsTriggered)
                        {
                            allTriggered = false;
                            break;
                        }
                    }
                    if (allTriggered) { return false; }
                }
                return true;
            }
            return false;
        }
    }

    public float CurrentHealth => Wall?.Health ?? LevelObject?.Health ?? 0f;

    public string Describe() =>
        Wall != null
            ? $"icewall(hp={Wall.Health:F0},pos=({HitWorldPos.X:F0},{HitWorldPos.Y:F0}))"
            : $"hazard({LevelObject?.Prefab?.Identifier.Value ?? "obj"},hp={LevelObject?.Health ?? 0f:F0},r={HazardRadius:F0})";
}

/// <summary>
/// Unified open-water 2D A* navigator + scooter-aware steering controller.
/// Uses exact Farseer physics collision against cave terrain (Level walls) and submarine/wreck hulls,
/// routes around damaging/trapping cave hazards (white spikes, tangled seaweed, gas/thermal vents),
/// and can plan breakthrough paths through destructible ice walls and breakable spikes when carrying
/// a plasma cutter.
/// </summary>
internal sealed class OpenWaterNavigator
{
    private const float CellSize = 150f;
    private const float FineCellSize = 75f;
    private const float SwimmerClearanceRadius = 52f;
    private const float FineSwimmerClearanceRadius = 30f;
    private const float CorridorHalfWidth = 44f;
    private const float FineCorridorHalfWidth = 26f;
    private const int FineMaxExpandedNodes = 2800;
    private const float WaypointReachDistance = 115f;
    private const float FineWaypointReachDistance = 55f;
    private const float ReplanIntervalSeconds = 2.0f;
    private const float LookAheadIntervalSeconds = 0.25f;
    private const float GoalMovedReplanDistance = 200f;
    private const float SubMovedReplanDistance = 150f;
    private const float ScooterMinDistance = 500f;
    private const float ScooterMinSegmentDistance = 300f;
    private const float StuckProgressDistance = 40f;
    private const float StuckReplanSeconds = 3.5f;
    private const int MaxConsecutiveStuckReplans = 3;
    private const int MaxConsecutiveUnreachableReplans = 2;
    private const float ObstacleCutNoProgressTimeoutSeconds = 8.0f;
    private const double ObstacleBlacklistSeconds = 30.0;
    private const int MaxReplansPerFrame = 2;
    private const float SoftHazardPenalty = 12f;
    private const float PartialProgressShrinkMin = 100f;
    private const float GoalSubIgnoreRadiusSq = 115f * 115f;

    private static readonly Category ObstacleCategories = Physics.CollisionLevel | Physics.CollisionWall;
    private static readonly List<InvSlotType> HandSlots = new() { InvSlotType.RightHand, InvSlotType.LeftHand };

    private static double _budgetFrameTime = -1.0;
    private static int _replansThisFrame;

    private OpenWaterPathPlan? _plan;
    private int _waypointIndex;
    private Vector2 _plannedGoal;
    private Vector2 _lastSubPos;
    private float _replanTimer;
    private bool _replanStaggerInitialized;
    private float _lookAheadTimer;
    private float _stuckTimer;
    private Vector2 _lastProgressPos;
    private int _consecutiveStuckReplans;
    private int _consecutiveUnreachableReplans;
    private float _lastPartialGoalDist = -1f;
    private bool _usingScooter;
    private bool _usedFineGrid;
    private readonly List<CaveHazardZone> _hazards = new();
    private bool _hasSoftHazards;
    private readonly OpenWaterPlannerScratch _scratch = new();
    private readonly Dictionary<object, double> _blacklistedObstacles = new();
    private readonly HashSet<Body> _blacklistedWallBodies = new();
    private readonly List<object> _expiredObstaclesBuffer = new();
    private bool _suppressBreakthroughForGoal;
    private float _cutSweepPhase;
    private float _cutSweepOffset;
    private float _cutBarrelOffsetSmoothed;
    private float _cutNoProgressTimer;
    private float _cutLastHealth = -1f;
    private float _pocketScooterLookupCooldown;

    private bool _filterIgnoreGoalSub;
    private Submarine? _filterGoalSub;
    private bool _filterIgnoreDestructibles;
    private BreakableObstacleTarget? _filterObstacle;
    private readonly Predicate<Fixture> _fixtureFilterDelegate;
    private readonly Predicate<Fixture> _ignoringObstacleFilterDelegate;

    private Vector2 _passStart;
    private Vector2 _passGoal;
    private Submarine? _passIgnoreHullForGoalSub;
    private float _passClearanceRadius;
    private float _passCorridorHalfWidth;
    private bool _passIgnoreDestructibles;
    private readonly Func<float, float, bool> _passIsCellClearDelegate;
    private readonly Func<float, float, float, float, bool> _passIsSegmentClearDelegate;
    private readonly Func<float, float, float> _passGetCellPenaltyDelegate;

    public OpenWaterNavigator()
    {
        _fixtureFilterDelegate = FixtureFilterCallback;
        _ignoringObstacleFilterDelegate = IgnoringObstacleFilterCallback;
        _passIsCellClearDelegate = PassIsCellClear;
        _passIsSegmentClearDelegate = PassIsSegmentClear;
        _passGetCellPenaltyDelegate = PassGetCellPenalty;
    }

    private bool PassIsCellClear(float wx, float wy) =>
        IsCellClear(wx, wy, _passStart, _passIgnoreHullForGoalSub, _passGoal, _passClearanceRadius, _passIgnoreDestructibles);

    private bool PassIsSegmentClear(float x0, float y0, float x1, float y1) =>
        IsCorridorClear(x0, y0, x1, y1, _passStart, _passIgnoreHullForGoalSub, _passGoal, _passCorridorHalfWidth, _passIgnoreDestructibles);

    private float PassGetCellPenalty(float wx, float wy) =>
        GetSoftHazardPenalty(wx, wy, _passClearanceRadius);

    private bool FixtureFilterCallback(Fixture fixture)
    {
        object? ud = fixture?.Body?.UserData;
        if (_filterIgnoreGoalSub && ud is SubmarineBody subBody && subBody.Submarine == _filterGoalSub)
        {
            return false;
        }
        if (_filterIgnoreDestructibles)
        {
            if (ud is VoronoiCell { IsDestructible: true } cell)
            {
                if (_blacklistedWallBodies.Count > 0 && cell.Body != null && _blacklistedWallBodies.Contains(cell.Body))
                {
                    return true;
                }
                return false;
            }
            if (ud is LevelObject lvlObj && lvlObj.Prefab != null && lvlObj.Prefab.TakeLevelWallDamage && lvlObj.Health > 0f)
            {
                if (IsObstacleBlacklisted(null, lvlObj))
                {
                    return true;
                }
                return false;
            }
        }
        return true;
    }

    private bool IgnoringObstacleFilterCallback(Fixture fixture)
    {
        var obs = _filterObstacle;
        if (obs == null) { return true; }

        object? ud = fixture?.Body?.UserData;
        if (obs.Wall != null && ud is VoronoiCell cell && cell.Body == obs.Wall.Body)
        {
            return false;
        }
        if (obs.LevelObject != null && ReferenceEquals(ud, obs.LevelObject))
        {
            return false;
        }
        return true;
    }

    public static void ClearStaticState()
    {
        _budgetFrameTime = -1.0;
        _replansThisFrame = 0;
    }

    private static bool TryConsumeFrameReplanBudget(bool hasActivePlan)
    {
        double now = Timing.TotalTimeUnpaused;
        if (Math.Abs(now - _budgetFrameTime) > 1e-6)
        {
            _budgetFrameTime = now;
            _replansThisFrame = 0;
        }

        int limit = hasActivePlan ? MaxReplansPerFrame : MaxReplansPerFrame + 1;
        if (_replansThisFrame < limit)
        {
            _replansThisFrame++;
            return true;
        }

        return false;
    }

    private enum PlanInfoKind : byte
    {
        None = 0,
        Coarse,
        Fine,
        Breakthrough,
        BreakthroughKeep,
        FinePartial,
        Failed
    }

    public BreakableObstacleTarget? PendingObstacle { get; private set; }
    private PlanInfoKind _lastPlanKind;
    private int _lastPlanCoarseExp;
    private int _lastPlanFineExp;
    private int _lastPlanBreakExp;
    private int _lastPlanHazardCount;
    private Vector2 _lastPlanGoal;
    private BreakableObstacleTarget? _lastPlanObstacle;

    public string LastPlanInfo => _lastPlanKind switch
    {
        PlanInfoKind.Coarse => $"coarse(exp={_lastPlanCoarseExp},haz={_lastPlanHazardCount},reached=True)",
        PlanInfoKind.Fine => $"fine(exp={_lastPlanFineExp},haz={_lastPlanHazardCount},reached=True)",
        PlanInfoKind.Breakthrough => $"breakthrough(exp={_lastPlanBreakExp},obs={_lastPlanObstacle?.Describe()})",
        PlanInfoKind.BreakthroughKeep => $"breakthroughKeep({_lastPlanObstacle?.Describe()})",
        PlanInfoKind.FinePartial => $"finePartial(exp={_lastPlanFineExp},haz={_lastPlanHazardCount})",
        PlanInfoKind.Failed => $"failed(coarseExp={_lastPlanCoarseExp},fineExp={_lastPlanFineExp},haz={_lastPlanHazardCount},goal=({_lastPlanGoal.X:F0},{_lastPlanGoal.Y:F0}))",
        _ => string.Empty
    };
    public bool HasActivePlan => _plan != null && _waypointIndex < _plan.Waypoints.Count;

    public void Reset()
    {
        _plan = null;
        _waypointIndex = 0;
        _plannedGoal = Vector2.Zero;
        _lastSubPos = Vector2.Zero;
        _replanTimer = 0f;
        _replanStaggerInitialized = false;
        _lookAheadTimer = 0f;
        _stuckTimer = 0f;
        _lastProgressPos = Vector2.Zero;
        _consecutiveStuckReplans = 0;
        _consecutiveUnreachableReplans = 0;
        _lastPartialGoalDist = -1f;
        _usingScooter = false;
        _usedFineGrid = false;
        _hazards.Clear();
        _hasSoftHazards = false;
        _blacklistedObstacles.Clear();
        _blacklistedWallBodies.Clear();
        _pocketScooterLookupCooldown = 0f;
        _suppressBreakthroughForGoal = false;
        ClearPendingObstacle();
        _lastPlanKind = PlanInfoKind.None;
        _lastPlanObstacle = null;
    }

    public void ClearPendingObstacle()
    {
        PendingObstacle = null;
        _cutSweepPhase = 0f;
        _cutSweepOffset = 0f;
        _cutBarrelOffsetSmoothed = 0f;
        _cutNoProgressTimer = 0f;
        _cutLastHealth = -1f;
    }

    public string DescribeState(Character bot)
    {
        if (PendingObstacle != null && PendingObstacle.IsAlive)
        {
            float obsDist = Vector2.Distance(bot.WorldPosition, PendingObstacle.HitWorldPos);
            return string.Format(
                CultureInfo.InvariantCulture,
                "nav=Break({0},dist={1:F0},hazards={2})",
                PendingObstacle.Describe(),
                obsDist,
                _hazards.Count);
        }

        if (_plan == null || _waypointIndex >= _plan.Waypoints.Count)
        {
            return "nav=none";
        }

        NavPoint wp = _plan.Waypoints[_waypointIndex];
        float wpDist = Vector2.Distance(bot.WorldPosition, new Vector2(wp.X, wp.Y));
        return string.Format(
            CultureInfo.InvariantCulture,
            "nav=A*(wp={0}/{1},direct={2},exp={3},wpDist={4:F0},scooter={5},fine={6},haz={7})",
            _waypointIndex + 1,
            _plan.Waypoints.Count,
            _plan.IsDirect,
            _plan.ExpandedNodes,
            wpDist,
            _usingScooter,
            _usedFineGrid,
            _hazards.Count);
    }

    public OpenWaterNavStatus Step(
        Character bot,
        Vector2 goalWorldPos,
        float goalAcceptanceRadius,
        float deltaTime,
        bool allowScooter,
        Submarine? ignoreHullForGoalSub = null,
        bool canBreakObstacles = false)
    {
        if (bot == null || bot.Removed || bot.CurrentHull != null)
        {
            return OpenWaterNavStatus.Moving;
        }

        _pocketScooterLookupCooldown = Math.Max(0f, _pocketScooterLookupCooldown - deltaTime);

        Vector2 botPos = bot.WorldPosition;
        if (!_replanStaggerInitialized)
        {
            _replanStaggerInitialized = true;
            _replanTimer = -((bot.ID % 10) * 0.15f);
        }

        // If our pending obstacle was broken (by us or another crewmate), immediately clear & replan.
        if (PendingObstacle != null && !PendingObstacle.IsAlive)
        {
            ClearPendingObstacle();
            _plan = null;
            _replanTimer = ReplanIntervalSeconds;
        }

        // If heading to break a specific ice wall or destructible spike, check whether we're in safe cutting range.
        if (PendingObstacle != null && PendingObstacle.IsAlive && canBreakObstacles)
        {
            float distToObs = Vector2.Distance(botPos, PendingObstacle.HitWorldPos);
            if (distToObs <= PendingObstacle.SafeStandoffDistance + 55f &&
                IsLineClearIgnoringObstacle(botPos, PendingObstacle.HitWorldPos, PendingObstacle))
            {
                _usingScooter = false;
                return OpenWaterNavStatus.BreakObstacle;
            }
        }

        float distToGoal = Vector2.Distance(botPos, goalWorldPos);
        if (distToGoal <= goalAcceptanceRadius &&
            IsLineClear(botPos, goalWorldPos, ignoreHullForGoalSub, goalWorldPos, ignoreDestructibles: false) &&
            !SegmentHitsAnyHazard(botPos.X, botPos.Y, goalWorldPos.X, goalWorldPos.Y, botPos, 18f, ignoreDestructibleHazards: false))
        {
            _usingScooter = false;
            ClearPendingObstacle();
            bot.AIController.SteeringManager.Reset();
            return OpenWaterNavStatus.Arrived;
        }

        // Progress & stuck tracking.
        if (_lastProgressPos == Vector2.Zero)
        {
            _lastProgressPos = botPos;
        }
        else if (Vector2.DistanceSquared(botPos, _lastProgressPos) >= StuckProgressDistance * StuckProgressDistance)
        {
            _lastProgressPos = botPos;
            _stuckTimer = 0f;
            _consecutiveStuckReplans = 0;
        }
        else
        {
            _stuckTimer += deltaTime;
        }

        Vector2 currentSubPos = Submarine.MainSub?.WorldPosition ?? Vector2.Zero;
        _replanTimer += deltaTime;
        _lookAheadTimer += deltaTime;

        bool goalMoved = Vector2.DistanceSquared(goalWorldPos, _plannedGoal) > GoalMovedReplanDistance * GoalMovedReplanDistance;
        if (goalMoved)
        {
            _suppressBreakthroughForGoal = false;
            _lastPartialGoalDist = -1f;
        }

        bool stuckReplan = _stuckTimer >= StuckReplanSeconds;
        bool needsReplan =
            _plan == null ||
            _waypointIndex >= _plan.Waypoints.Count ||
            _replanTimer >= ReplanIntervalSeconds ||
            goalMoved ||
            Vector2.DistanceSquared(currentSubPos, _lastSubPos) > SubMovedReplanDistance * SubMovedReplanDistance ||
            stuckReplan;

        if (needsReplan && TryConsumeFrameReplanBudget(HasActivePlan))
        {
            if (stuckReplan)
            {
                _stuckTimer = 0f;
                _lastProgressPos = botPos;
                _consecutiveStuckReplans++;
            }

            _plan = PlanRoute(
                botPos,
                goalWorldPos,
                goalAcceptanceRadius,
                ignoreHullForGoalSub,
                canBreakObstacles && !_suppressBreakthroughForGoal);
            _waypointIndex = 0;
            _plannedGoal = goalWorldPos;
            _lastSubPos = currentSubPos;
            _replanTimer = 0f;

            if (PendingObstacle != null && PendingObstacle.IsAlive && canBreakObstacles && !_suppressBreakthroughForGoal)
            {
                // Actively breaking ice/spikes — never declare the goal unreachable mid-cut
                // (pressing into the wall trips stuck detection and used to skip the ore with
                // "no more reachable resources" while the ice was nearly destroyed).
                _consecutiveStuckReplans = 0;
                _consecutiveUnreachableReplans = 0;
                _lastPartialGoalDist = -1f;
                float obsDist = Vector2.Distance(botPos, PendingObstacle.HitWorldPos);
                if (obsDist <= PendingObstacle.SafeStandoffDistance + 55f &&
                    IsLineClearIgnoringObstacle(botPos, PendingObstacle.HitWorldPos, PendingObstacle))
                {
                    _usingScooter = false;
                    return OpenWaterNavStatus.BreakObstacle;
                }
            }
            else if (stuckReplan && _consecutiveStuckReplans > MaxConsecutiveStuckReplans)
            {
                _usingScooter = false;
                Reset();
                return OpenWaterNavStatus.Unreachable;
            }

            if (_plan != null && _plan.ReachedGoal)
            {
                _lastPartialGoalDist = -1f;
                _consecutiveUnreachableReplans = 0;
            }
            else if (_plan != null && _plan.Outcome == OpenWaterPlanOutcome.BudgetExhausted && PendingObstacle == null)
            {
                // Long cave routes can hit the per-pass node cap before reaching the goal.
                // Keep advancing as long as each partial replan shrinks distance to the goal.
                bool madePartialProgress = _lastPartialGoalDist < 0f || distToGoal <= _lastPartialGoalDist - PartialProgressShrinkMin;
                if (madePartialProgress)
                {
                    _lastPartialGoalDist = distToGoal;
                    _consecutiveUnreachableReplans = 0;
                }
                else
                {
                    _consecutiveUnreachableReplans++;
                    if (_consecutiveUnreachableReplans >= MaxConsecutiveUnreachableReplans)
                    {
                        _usingScooter = false;
                        Reset();
                        return OpenWaterNavStatus.Unreachable;
                    }
                }
            }
            else if (_plan == null || _plan.Waypoints.Count == 0 || (!_plan.ReachedGoal && PendingObstacle == null))
            {
                _consecutiveUnreachableReplans++;
                if (_consecutiveUnreachableReplans >= MaxConsecutiveUnreachableReplans)
                {
                    _usingScooter = false;
                    Reset();
                    return OpenWaterNavStatus.Unreachable;
                }
            }
            else
            {
                _consecutiveUnreachableReplans = 0;
            }

            if (_plan == null || _plan.Waypoints.Count == 0)
            {
                _usingScooter = false;
                return OpenWaterNavStatus.Moving;
            }
        }

        // Advance through reached waypoints (and allow throttled opportunistic look-ahead shortcutting).
        float reachDist = _usedFineGrid ? FineWaypointReachDistance : WaypointReachDistance;
        float reachDistSq = reachDist * reachDist;
        bool checkedLookAhead = false;
        while (_plan != null && _waypointIndex < _plan.Waypoints.Count)
        {
            NavPoint wp = _plan.Waypoints[_waypointIndex];
            Vector2 wpVec = new(wp.X, wp.Y);
            if (Vector2.DistanceSquared(botPos, wpVec) <= reachDistSq)
            {
                _waypointIndex++;
                continue;
            }

            // If we can already see a further waypoint cleanly (and hazard-free), skip ahead.
            if (_lookAheadTimer >= LookAheadIntervalSeconds && _waypointIndex + 1 < _plan.Waypoints.Count)
            {
                checkedLookAhead = true;
                NavPoint nextWp = _plan.Waypoints[_waypointIndex + 1];
                float corridorHalf = _usedFineGrid ? FineCorridorHalfWidth : CorridorHalfWidth;
                if (IsCorridorClear(botPos.X, botPos.Y, nextWp.X, nextWp.Y, botPos, ignoreHullForGoalSub, goalWorldPos, corridorHalf, ignoreDestructibles: false))
                {
                    _waypointIndex++;
                    continue;
                }
            }

            break;
        }
        if (checkedLookAhead)
        {
            _lookAheadTimer = 0f;
        }

        if (_plan == null || _waypointIndex >= _plan.Waypoints.Count)
        {
            if (PendingObstacle != null && PendingObstacle.IsAlive && canBreakObstacles)
            {
                _usingScooter = false;
                return OpenWaterNavStatus.BreakObstacle;
            }

            if (Vector2.Distance(botPos, goalWorldPos) <= MathF.Max(goalAcceptanceRadius * 1.4f, CellSize * 1.15f))
            {
                _usingScooter = false;
                bot.AIController.SteeringManager.Reset();
                return OpenWaterNavStatus.Arrived;
            }

            // Force replan on next tick if still far from goal.
            _plan = null;
            return OpenWaterNavStatus.Moving;
        }

        NavPoint activeWp = _plan.Waypoints[_waypointIndex];
        Vector2 targetPos = new(activeWp.X, activeWp.Y);
        SteerToward(bot, targetPos, distToGoal, deltaTime, allowScooter);
        return OpenWaterNavStatus.Moving;
    }

    /// <summary>
    /// Aims and fires the bot's plasma cutter from a safe standoff distance to shatter the
    /// <see cref="PendingObstacle"/> (destructible ice wall or breakable ice/crystal spike).
    /// </summary>
    public ObstacleCutResult CutPendingObstacle(Character bot, float deltaTime)
    {
        var obs = PendingObstacle;
        if (obs == null || !obs.IsAlive)
        {
            ClearPendingObstacle();
            return ObstacleCutResult.Destroyed;
        }

        Item? cutter = null;
        var inv = bot.Inventory;
        if (inv != null)
        {
            Item? right = inv.GetItemInLimbSlot(InvSlotType.RightHand);
            if (MineResourcesHelpers.IsCutterFueled(right)) { cutter = right; }
            else
            {
                Item? left = inv.GetItemInLimbSlot(InvSlotType.LeftHand);
                if (MineResourcesHelpers.IsCutterFueled(left)) { cutter = left; }
            }
        }
        cutter ??= MineResourcesHelpers.FindPlasmaCutterInInventory(bot, requireFueled: true);
        if (cutter == null)
        {
            Item? unfueled = MineResourcesHelpers.FindPlasmaCutterInInventory(bot, requireFueled: false);
            if (unfueled != null && MineResourcesHelpers.TryRefuelCutterFromInventory(bot, unfueled))
            {
                cutter = unfueled;
            }
        }

        if (cutter == null || cutter.GetComponent<RepairTool>() is not { } repairTool)
        {
            _suppressBreakthroughForGoal = true;
            ClearPendingObstacle();
            _plan = null;
            return ObstacleCutResult.CannotCut;
        }

        if (!MineResourcesHelpers.TryEquipPlasmaCutter(bot, cutter))
        {
            _suppressBreakthroughForGoal = true;
            ClearPendingObstacle();
            _plan = null;
            return ObstacleCutResult.CannotCut;
        }

        bot.AnimController.SimplePhysicsEnabled = false;
        bot.SelectedItem = null;
        bot.SelectedSecondaryItem = null;

        Vector2 targetPos = obs.HitWorldPos;
        Vector2 aimSource = bot.AnimController.AimSourceWorldPos;
        Vector2 toTarget = targetPos - aimSource;
        float dist = toTarget.Length();
        float toolRange = Math.Max(repairTool.Range, 120f);
        Vector2 barrelWorldPos = cutter.WorldPosition + repairTool.TransformedBarrelPos;
        float armAndBarrel = Math.Clamp(Vector2.Distance(aimSource, barrelWorldPos), 70f, 125f);

        // Keep safely outside any spike trigger radius while still keeping the cutter beam squarely on the obstacle.
        float minDist = Math.Max(armAndBarrel + 42f, obs.HazardRadius > 0f ? obs.HazardRadius + 48f : 0f);
        float maxIdealDist = Math.Max(minDist + 25f, armAndBarrel + toolRange * 0.80f);

        Vector2 beamDir = Vector2.UnitX;
        if (cutter.body != null)
        {
            float beamAngle = cutter.body.Rotation + MathHelper.ToRadians(repairTool.BarrelRotation);
            beamDir = new Vector2(MathF.Cos(beamAngle), MathF.Sin(beamAngle)) * cutter.body.Dir;
        }

        // Barrel-parallax compensation + slight sweep if health hasn't dropped yet.
        Vector2 aimPoint = targetPos;
        if (dist > 1f)
        {
            Vector2 perpTarget = new Vector2(-toTarget.Y / dist, toTarget.X / dist);
            Vector2 perpBeam = new Vector2(-beamDir.Y, beamDir.X);
            float rawOffset = Math.Clamp(Vector2.Dot(barrelWorldPos - aimSource, perpBeam), -26f, 26f);
            _cutBarrelOffsetSmoothed = MathHelper.Lerp(_cutBarrelOffsetSmoothed, rawOffset, Math.Min(1f, 6f * deltaTime));
            aimPoint -= perpTarget * _cutBarrelOffsetSmoothed;

            if (_cutNoProgressTimer > 0.4f)
            {
                _cutSweepPhase += deltaTime * 3.2f;
                _cutSweepOffset = MathF.Sin(_cutSweepPhase) * 22f;
            }
            aimPoint += perpTarget * _cutSweepOffset;
        }

        bot.CursorPosition = aimPoint;
        if (bot.Submarine != null)
        {
            bot.CursorPosition -= bot.Submarine.Position;
        }

        if (cutter.RequireAimToUse)
        {
            bot.SetInput(InputType.Aim, hit: false, held: true);
        }

        bot.AIController.SteeringManager.Reset();
        Vector2 fromBarrel = targetPos - barrelWorldPos;
        float alongBeam = Vector2.Dot(beamDir, fromBarrel);

        if (dist > 1f)
        {
            if (dist < minDist || alongBeam < 35f)
            {
                bot.AIController.SteeringManager.SteeringManual(deltaTime, -(toTarget / dist));
            }
            else if (dist > maxIdealDist || alongBeam > toolRange * 0.88f)
            {
                bot.AIController.SteeringManager.SteeringManual(deltaTime, toTarget / dist);
            }
        }

        if (bot.AnimController.InWater && dist > 1f)
        {
            Limb? torso = bot.AnimController.GetLimb(LimbType.Torso);
            if (torso != null)
            {
                float targetRot = MathUtils.VectorToAngle((ConvertUnits.ToSimUnits(bot.CursorPosition) - torso.SimPosition) * bot.AnimController.Dir);
                bot.AnimController.Collider.SmoothRotate(targetRot, 4f);
            }
        }

        float barrelDist = fromBarrel.Length();
        if (cutter.body != null && cutter.body.Enabled && alongBeam >= 15f && barrelDist <= toolRange * 1.15f)
        {
            float lenSq = fromBarrel.LengthSquared();
            if (lenSq > 0.0001f)
            {
                float cosAngle = alongBeam / MathF.Sqrt(lenSq);
                if (cosAngle > 0.5f)
                {
                    bool friendlyInWay = false;
                    foreach (Body hit in Submarine.PickBodies(cutter.SimPosition, ConvertUnits.ToSimUnits(targetPos), null, Category.Cat2))
                    {
                        if (hit.UserData is Character c &&
                            c != bot &&
                            (c.TeamID == bot.TeamID || c.TeamID == CharacterTeamType.FriendlyNPC))
                        {
                            friendlyInWay = true;
                            break;
                        }
                    }

                    if (!friendlyInWay)
                    {
                        bot.SetInput(InputType.Shoot, hit: false, held: true);
                        repairTool.Use(deltaTime, bot);
                    }
                }
            }
        }

        if (!obs.IsAlive)
        {
            ClearPendingObstacle();
            _plan = null;
            return ObstacleCutResult.Destroyed;
        }

        float hp = obs.CurrentHealth;
        if (_cutLastHealth < 0f || hp < _cutLastHealth - 0.05f)
        {
            _cutLastHealth = hp;
            _cutNoProgressTimer = 0f;
            return ObstacleCutResult.Cutting;
        }

        _cutNoProgressTimer += deltaTime;
        if (_cutNoProgressTimer >= ObstacleCutNoProgressTimeoutSeconds)
        {
            object? key = obs.Wall ?? (object?)obs.LevelObject;
            if (key != null)
            {
                _blacklistedObstacles[key] = Timing.TotalTimeUnpaused + ObstacleBlacklistSeconds;
                if (obs.Wall?.Body != null)
                {
                    _blacklistedWallBodies.Add(obs.Wall.Body);
                }
            }
            ClearPendingObstacle();
            _plan = null;
            return ObstacleCutResult.TimedOut;
        }

        return ObstacleCutResult.Cutting;
    }

    private OpenWaterPathPlan? PlanRoute(
        Vector2 start,
        Vector2 goal,
        float goalAcceptanceRadius,
        Submarine? ignoreHullForGoalSub,
        bool canBreakObstacles)
    {
        PruneExpiredBlacklistedObstacles();
        CollectNearbyHazards(start, goal);
        BreakableObstacleTarget? previousObstacle =
            PendingObstacle != null && PendingObstacle.IsAlive ? PendingObstacle : null;
        ClearPendingObstacle();

        _passStart = start;
        _passGoal = goal;
        _passIgnoreHullForGoalSub = ignoreHullForGoalSub;
        Func<float, float, float>? penaltyFunc = _hasSoftHazards ? _passGetCellPenaltyDelegate : null;

        // Pass 1: Fast coarse 150 px A* avoiding all cave terrain, subs, and hard cave hazards (soft hazards penalized).
        _passClearanceRadius = SwimmerClearanceRadius;
        _passCorridorHalfWidth = CorridorHalfWidth;
        _passIgnoreDestructibles = false;
        var coarse = OpenWaterPathPlanner.Plan(
            new NavPoint(start.X, start.Y),
            new NavPoint(goal.X, goal.Y),
            goalAcceptanceRadius,
            isCellClear: _passIsCellClearDelegate,
            isSegmentClear: _passIsSegmentClearDelegate,
            cellSize: CellSize,
            maxExpandedNodes: OpenWaterPathPlanner.DefaultMaxExpandedNodes,
            getCellPenalty: penaltyFunc,
            scratch: _scratch);

        if (coarse != null && coarse.ReachedGoal)
        {
            _usedFineGrid = false;
            _lastPlanKind = PlanInfoKind.Coarse;
            _lastPlanCoarseExp = coarse.ExpandedNodes;
            _lastPlanHazardCount = _hazards.Count;
            _lastPlanObstacle = null;
            return coarse;
        }

        // Pass 2: Fine 75 px squeeze A* still avoiding hard cave hazards (soft hazards penalized).
        _passClearanceRadius = FineSwimmerClearanceRadius;
        _passCorridorHalfWidth = FineCorridorHalfWidth;
        _passIgnoreDestructibles = false;
        var fine = OpenWaterPathPlanner.Plan(
            new NavPoint(start.X, start.Y),
            new NavPoint(goal.X, goal.Y),
            goalAcceptanceRadius,
            isCellClear: _passIsCellClearDelegate,
            isSegmentClear: _passIsSegmentClearDelegate,
            cellSize: FineCellSize,
            maxExpandedNodes: FineMaxExpandedNodes,
            getCellPenalty: penaltyFunc,
            scratch: _scratch);

        if (fine != null && fine.ReachedGoal)
        {
            _usedFineGrid = true;
            _lastPlanKind = PlanInfoKind.Fine;
            _lastPlanFineExp = fine.ExpandedNodes;
            _lastPlanHazardCount = _hazards.Count;
            _lastPlanObstacle = null;
            return fine;
        }

        // Pass 3: Breakthrough A* — if carrying a plasma cutter and normal paths are blocked by a
        // destructible ice wall or breakable spike, route up to the first blocking obstacle to cut it open.
        if (canBreakObstacles)
        {
            _passClearanceRadius = FineSwimmerClearanceRadius;
            _passCorridorHalfWidth = FineCorridorHalfWidth;
            _passIgnoreDestructibles = true;
            var breakthrough = OpenWaterPathPlanner.Plan(
                new NavPoint(start.X, start.Y),
                new NavPoint(goal.X, goal.Y),
                goalAcceptanceRadius,
                isCellClear: _passIsCellClearDelegate,
                isSegmentClear: _passIsSegmentClearDelegate,
                cellSize: FineCellSize,
                maxExpandedNodes: FineMaxExpandedNodes,
                getCellPenalty: penaltyFunc,
                scratch: _scratch);

            if (breakthrough != null && breakthrough.ReachedGoal)
            {
                var obstacle = FindFirstBreakableObstacleAlongPath(start, breakthrough.Waypoints, out var approachWaypoints);
                if (obstacle != null)
                {
                    PendingObstacle = obstacle;
                    _usedFineGrid = true;
                    _lastPlanKind = PlanInfoKind.Breakthrough;
                    _lastPlanBreakExp = breakthrough.ExpandedNodes;
                    _lastPlanObstacle = obstacle;
                    return new OpenWaterPathPlan(approachWaypoints, reachedGoal: true, isDirect: false, expandedNodes: breakthrough.ExpandedNodes, OpenWaterPlanOutcome.ReachedGoal);
                }
            }

            // Keep cutting the previous ice/spike across replan frames where the new raycast
            // briefly misses (bot pressed into the fixture, sweeping aim, etc.).
            if (previousObstacle != null && previousObstacle.IsAlive && !IsObstacleBlacklisted(previousObstacle.Wall, previousObstacle.LevelObject))
            {
                PendingObstacle = previousObstacle;
                _usedFineGrid = true;
                _lastPlanKind = PlanInfoKind.BreakthroughKeep;
                _lastPlanObstacle = previousObstacle;
                Vector2 keepPos = previousObstacle.HitWorldPos;
                Vector2 dir = start - keepPos;
                float len = dir.Length();
                Vector2 standoff = len > 1f
                    ? keepPos + (dir / len) * previousObstacle.SafeStandoffDistance
                    : start;
                return new OpenWaterPathPlan(
                    new[] { new NavPoint(standoff.X, standoff.Y) },
                    reachedGoal: true,
                    isDirect: false,
                    expandedNodes: breakthrough?.ExpandedNodes ?? 0,
                    OpenWaterPlanOutcome.ReachedGoal);
            }
        }

        if (fine != null && coarse == null)
        {
            _usedFineGrid = true;
            _lastPlanKind = PlanInfoKind.FinePartial;
            _lastPlanFineExp = fine.ExpandedNodes;
            _lastPlanHazardCount = _hazards.Count;
            _lastPlanObstacle = null;
            return fine;
        }

        _usedFineGrid = false;
        _lastPlanKind = PlanInfoKind.Failed;
        _lastPlanCoarseExp = coarse?.ExpandedNodes ?? -1;
        _lastPlanFineExp = fine?.ExpandedNodes ?? -1;
        _lastPlanHazardCount = _hazards.Count;
        _lastPlanGoal = goal;
        _lastPlanObstacle = null;
        return coarse;
    }

    private BreakableObstacleTarget? FindFirstBreakableObstacleAlongPath(
        Vector2 start,
        IReadOnlyList<NavPoint> waypoints,
        out List<NavPoint> approachWaypoints)
    {
        approachWaypoints = new List<NavPoint>(waypoints.Count);
        Vector2 prev = start;

        for (int i = 0; i < waypoints.Count; i++)
        {
            Vector2 next = new(waypoints[i].X, waypoints[i].Y);

            // Check destructible LevelWall (ice block) along segment prev -> next.
            BreakableObstacleTarget? wallObs = RaycastDestructibleWall(prev, next);

            // Check destructible LevelObject hazard (white ice/crystal spikes) along segment prev -> next.
            BreakableObstacleTarget? spikeObs = FindDestructibleHazardOnSegment(prev, next);

            BreakableObstacleTarget? chosen = null;
            if (wallObs != null && spikeObs != null)
            {
                chosen = Vector2.DistanceSquared(prev, wallObs.HitWorldPos) <= Vector2.DistanceSquared(prev, spikeObs.HitWorldPos)
                    ? wallObs
                    : spikeObs;
            }
            else
            {
                chosen = wallObs ?? spikeObs;
            }

            if (chosen != null)
            {
                // Build a clean standoff approach waypoint right in front of the obstacle along (prev -> hit).
                Vector2 dirFromHit = prev - chosen.HitWorldPos;
                float len = dirFromHit.Length();
                Vector2 standoffPos = len > 1f
                    ? chosen.HitWorldPos + (dirFromHit / len) * chosen.SafeStandoffDistance
                    : prev;

                if (Vector2.DistanceSquared(start, standoffPos) > 25f * 25f)
                {
                    approachWaypoints.Add(new NavPoint(standoffPos.X, standoffPos.Y));
                }
                else
                {
                    approachWaypoints.Add(new NavPoint(prev.X, prev.Y));
                }
                return chosen;
            }

            approachWaypoints.Add(waypoints[i]);
            prev = next;
        }

        return null;
    }

    private BreakableObstacleTarget? RaycastDestructibleWall(Vector2 aWorld, Vector2 bWorld)
    {
        if (Level.Loaded == null) { return null; }

        Vector2 aSim = ConvertUnits.ToSimUnits(aWorld);
        Vector2 bSim = ConvertUnits.ToSimUnits(bWorld);
        Body? hit = Submarine.PickBody(
            aSim,
            bSim,
            ignoredBodies: null,
            collisionCategory: Physics.CollisionLevel,
            ignoreSensors: true,
            allowInsideFixture: false);

        if (hit?.UserData is VoronoiCell { IsDestructible: true } cell)
        {
            DestructibleLevelWall? wall = null;
            var extraWalls = Level.Loaded.ExtraWalls;
            for (int i = 0; i < extraWalls.Count; i++)
            {
                if (extraWalls[i].Body == cell.Body)
                {
                    wall = extraWalls[i] as DestructibleLevelWall;
                    break;
                }
            }
            if (wall != null && !wall.Destroyed && wall.Health > 0f && !IsObstacleBlacklisted(wall, null))
            {
                Vector2 hitWorld = ConvertUnits.ToDisplayUnits(Submarine.LastPickedPosition);
                return new BreakableObstacleTarget(hitWorld, hazardRadius: 0f, safeStandoffDistance: 175f, wall, levelObject: null);
            }
        }
        else if (hit?.UserData is LevelObject lvlObj && lvlObj.Prefab != null && lvlObj.Prefab.TakeLevelWallDamage && lvlObj.Health > 0f && !IsObstacleBlacklisted(null, lvlObj))
        {
            float radius = 120f;
            if (lvlObj.Triggers != null && lvlObj.Triggers.Count > 0)
            {
                radius = float.MinValue;
                for (int i = 0; i < lvlObj.Triggers.Count; i++)
                {
                    if (lvlObj.Triggers[i].ColliderRadius > radius)
                    {
                        radius = lvlObj.Triggers[i].ColliderRadius;
                    }
                }
            }
            float standoff = Math.Max(radius + 65f, 175f);
            return new BreakableObstacleTarget(lvlObj.WorldPosition, radius, standoff, wall: null, lvlObj);
        }

        return null;
    }

    private BreakableObstacleTarget? FindDestructibleHazardOnSegment(Vector2 aWorld, Vector2 bWorld)
    {
        BreakableObstacleTarget? best = null;
        float bestDistSq = float.MaxValue;

        for (int i = 0; i < _hazards.Count; i++)
        {
            var h = _hazards[i];
            if (!h.IsDestructible || h.LevelObject.Health <= 0f || IsObstacleBlacklisted(null, h.LevelObject)) { continue; }

            float pad = h.Radius + FineCorridorHalfWidth;
            if (PointToSegmentDistSq(h.Center.X, h.Center.Y, aWorld.X, aWorld.Y, bWorld.X, bWorld.Y) <= pad * pad)
            {
                float dSq = Vector2.DistanceSquared(aWorld, h.Center);
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    float standoff = Math.Max(h.Radius + 65f, 175f);
                    best = new BreakableObstacleTarget(h.Center, h.Radius, standoff, wall: null, h.LevelObject);
                }
            }
        }

        return best;
    }

    private void CollectNearbyHazards(Vector2 start, Vector2 goal)
    {
        _hazards.Clear();
        _hasSoftHazards = false;
        var lom = Level.Loaded?.LevelObjectManager;
        if (lom == null) { return; }

        Vector2 mid = (start + goal) * 0.5f;
        float searchRadius = Vector2.Distance(start, goal) * 0.5f + 2200f;

        foreach (LevelObject obj in lom.GetAllObjects(mid, searchRadius))
        {
            if (obj?.Prefab == null || obj.Triggers == null || obj.Triggers.Count == 0) { continue; }
            if (obj.Prefab.TakeLevelWallDamage && obj.Health <= 0f) { continue; }

            for (int i = 0; i < obj.Triggers.Count; i++)
            {
                LevelTrigger trigger = obj.Triggers[i];
                if (trigger?.PhysicsBody == null || !trigger.PhysicsBody.Enabled || trigger.ColliderRadius <= 5f)
                {
                    continue;
                }

                // TriggerOnce spike that has already shattered/disarmed is no longer hazardous.
                if (obj.Prefab.TakeLevelWallDamage && trigger.IsTriggered)
                {
                    continue;
                }

                if (!IsHazardousTrigger(obj, trigger, out bool isSoftHazard)) { continue; }

                if (isSoftHazard) { _hasSoftHazards = true; }
                _hazards.Add(new CaveHazardZone(
                    trigger.WorldPosition,
                    trigger.ColliderRadius,
                    obj.Prefab.TakeLevelWallDamage,
                    isSoftHazard,
                    obj));
            }
        }
    }

    private static bool IsHazardousTrigger(LevelObject obj, LevelTrigger trigger, out bool isSoftHazard)
    {
        if (obj.Prefab.TakeLevelWallDamage)
        {
            isSoftHazard = false;
            return true;
        }

        // Spore / infection clouds.
        if (trigger.InfectIdentifier != Identifier.Empty)
        {
            isSoftHazard = false;
            return true;
        }

        // Damaging / exploding / oxygen-draining gas & acid vents.
        if (trigger.StatusEffects != null)
        {
            foreach (StatusEffect effect in trigger.StatusEffects)
            {
                if (effect == null) { continue; }
                if (effect.Afflictions != null && effect.Afflictions.Count > 0)
                {
                    isSoftHazard = false;
                    return true;
                }
                if (effect.Explosions != null && effect.Explosions.Any())
                {
                    isSoftHazard = false;
                    return true;
                }

                foreach (var (propName, propValue) in effect.PropertyEffects)
                {
                    if (propName == "condition" && propValue is float f && f < 0f)
                    {
                        isSoftHazard = false;
                        return true;
                    }
                }
            }
        }

        // Movement-only hazards: tangled seaweed/roots (LimitVelocity), hydrothermal jets, and strong cave currents.
        if (trigger.ForceMode == LevelTrigger.TriggerForceMode.LimitVelocity ||
            trigger.Force.LengthSquared() > 1f)
        {
            isSoftHazard = true;
            return true;
        }

        isSoftHazard = false;
        return false;
    }

    private float GetSoftHazardPenalty(float wx, float wy, float clearance)
    {
        float penalty = 0f;
        for (int i = 0; i < _hazards.Count; i++)
        {
            var h = _hazards[i];
            if (!h.IsSoftHazard) { continue; }

            float limit = h.Radius + clearance;
            float dx = wx - h.Center.X;
            float dy = wy - h.Center.Y;
            if (dx * dx + dy * dy < limit * limit)
            {
                penalty += SoftHazardPenalty;
            }
        }
        return penalty;
    }

    private bool PointHitsAnyHazard(float wx, float wy, Vector2 startPos, float clearance, bool ignoreDestructibleHazards)
    {
        for (int i = 0; i < _hazards.Count; i++)
        {
            var h = _hazards[i];
            if (h.IsSoftHazard) { continue; }
            if (ignoreDestructibleHazards && h.IsDestructible && !IsObstacleBlacklisted(null, h.LevelObject)) { continue; }

            float limit = h.Radius + clearance;
            float limitSq = limit * limit;
            float dx = wx - h.Center.X;
            float dy = wy - h.Center.Y;
            float dSq = dx * dx + dy * dy;
            if (dSq < limitSq)
            {
                // If the bot started already inside this hazard (e.g. tangled seaweed), allow moving strictly outward!
                float startDx = startPos.X - h.Center.X;
                float startDy = startPos.Y - h.Center.Y;
                float startDSq = startDx * startDx + startDy * startDy;
                if (startDSq < limitSq && dSq > startDSq + 100f)
                {
                    continue;
                }
                return true;
            }
        }
        return false;
    }

    private bool SegmentHitsAnyHazard(float x0, float y0, float x1, float y1, Vector2 startPos, float corridorHalfWidth, bool ignoreDestructibleHazards)
    {
        for (int i = 0; i < _hazards.Count; i++)
        {
            var h = _hazards[i];
            if (ignoreDestructibleHazards && h.IsDestructible && !IsObstacleBlacklisted(null, h.LevelObject)) { continue; }

            float limit = h.Radius + corridorHalfWidth;
            float limitSq = limit * limit;
            if (PointToSegmentDistSq(h.Center.X, h.Center.Y, x0, y0, x1, y1) < limitSq)
            {
                // Allow escaping outward if bot started inside this hazard.
                float startDSq = Vector2.DistanceSquared(startPos, h.Center);
                float endDSq = (x1 - h.Center.X) * (x1 - h.Center.X) + (y1 - h.Center.Y) * (y1 - h.Center.Y);
                if (startDSq < limitSq && endDSq > startDSq + 100f)
                {
                    continue;
                }
                return true;
            }
        }
        return false;
    }

    private static float PointToSegmentDistSq(float px, float py, float ax, float ay, float bx, float by)
    {
        float abx = bx - ax;
        float aby = by - ay;
        float abLenSq = abx * abx + aby * aby;
        if (abLenSq < 1e-4f)
        {
            float dx = px - ax;
            float dy = py - ay;
            return dx * dx + dy * dy;
        }
        float t = Math.Clamp(((px - ax) * abx + (py - ay) * aby) / abLenSq, 0f, 1f);
        float cx = ax + abx * t;
        float cy = ay + aby * t;
        float ex = px - cx;
        float ey = py - cy;
        return ex * ex + ey * ey;
    }

    private void SteerToward(Character bot, Vector2 waypointWorldPos, float totalDistToGoal, float deltaTime, bool allowScooter)
    {
        Vector2 toWp = waypointWorldPos - bot.WorldPosition;
        float wpDistSq = toWp.LengthSquared();
        if (wpDistSq < 1f)
        {
            _usingScooter = false;
            return;
        }

        Vector2 dir = toWp / MathF.Sqrt(wpDistSq);
        bool wantsScooter = allowScooter && !_usedFineGrid && totalDistToGoal > ScooterMinDistance && wpDistSq >= ScooterMinSegmentDistance * ScooterMinSegmentDistance;

        Item? scooter = null;
        if (wantsScooter)
        {
            scooter = FindOrEquipChargedScooter(bot);
        }
        else
        {
            StowPocketableScooter(bot);
        }

        _usingScooter = scooter != null && bot.HasEquippedItem(scooter);

        if (_usingScooter)
        {
            bot.AIController.SteeringManager.Reset();
            bot.ReleaseSecondaryItem();
            bot.CursorPosition = waypointWorldPos;
            if (bot.Submarine != null)
            {
                bot.CursorPosition -= bot.Submarine.Position;
            }

            bot.AIController.SteeringManager.SteeringManual(1f, dir);
            bot.SetInput(InputType.Aim, hit: false, held: true);
            bot.SetInput(InputType.Shoot, hit: false, held: true);
        }
        else
        {
            bot.ReleaseSecondaryItem();
            bot.AIController.SteeringManager.SteeringManual(deltaTime, dir);
            if (bot.AnimController.InWater)
            {
                bot.AIController.SteeringManager.SteeringAvoid(deltaTime, 2.0f);
            }
        }
    }

    private Item? FindOrEquipChargedScooter(Character bot)
    {
        var inv = bot.Inventory;
        if (inv == null) { return null; }

        Item? right = inv.GetItemInLimbSlot(InvSlotType.RightHand);
        if (IsChargedScooter(right)) { return right; }

        Item? left = inv.GetItemInLimbSlot(InvSlotType.LeftHand);
        if (IsChargedScooter(left)) { return left; }

        if (_pocketScooterLookupCooldown > 0f)
        {
            return null;
        }
        _pocketScooterLookupCooldown = 0.75f;

        if ((right != null && !right.AllowedSlots.Contains(InvSlotType.Any)) ||
            (left != null && !left.AllowedSlots.Contains(InvSlotType.Any)))
        {
            return null;
        }

        Item? pocketScooter = null;
        int leftHandSlot = inv.FindLimbSlot(InvSlotType.LeftHand);
        for (int i = 0; i < inv.Capacity; i++)
        {
            if (i == leftHandSlot) { continue; }
            var items = inv.GetItemsAt(i);
            if (items is IReadOnlyList<Item> slotItems)
            {
                for (int j = 0; j < slotItems.Count; j++)
                {
                    if (IsChargedScooter(slotItems[j]))
                    {
                        pocketScooter = slotItems[j];
                        break;
                    }
                }
            }
            else
            {
                foreach (Item item in items)
                {
                    if (IsChargedScooter(item))
                    {
                        pocketScooter = item;
                        break;
                    }
                }
            }
            if (pocketScooter != null) { break; }
        }
        if (pocketScooter == null) { return null; }

        if (right != null && !bot.TryPutItemInAnySlot(right) && inv.GetItemInLimbSlot(InvSlotType.Bag) == null)
        {
            bot.TryPutItemInBag(right);
        }
        if (left != null && left != right && !bot.TryPutItemInAnySlot(left) && inv.GetItemInLimbSlot(InvSlotType.Bag) == null)
        {
            bot.TryPutItemInBag(left);
        }

        if (inv.TryPutItem(pocketScooter, bot, HandSlots, createNetworkEvent: true))
        {
            return pocketScooter;
        }

        return null;
    }

    private static bool IsChargedScooter(Item? item) =>
        item != null &&
        !item.Removed &&
        item.HasTag(Tags.Scooter) &&
        LootCorpsesHelpers.GetScooterBestBatteryPercent(item) > 0f;

    private static void StowPocketableScooter(Character bot)
    {
        var inv = bot.Inventory;
        if (inv == null) { return; }

        TryStowScooterSlot(bot, inv, InvSlotType.RightHand);
        TryStowScooterSlot(bot, inv, InvSlotType.LeftHand);
    }

    private static void TryStowScooterSlot(Character bot, CharacterInventory inv, InvSlotType slot)
    {
        Item? item = inv.GetItemInLimbSlot(slot);
        if (item == null || item.Removed || !item.HasTag(Tags.Scooter)) { return; }
        if (!item.AllowedSlots.Contains(InvSlotType.Any)) { return; }

        bot.TryPutItemInAnySlot(item);
    }

    private bool IsCellClear(
        float wx,
        float wy,
        Vector2 startPos,
        Submarine? ignoreHullForGoalSub,
        Vector2 goalWorldPos,
        float clearanceRadius,
        bool ignoreDestructibles)
    {
        if (IsInsideAnyBlockedHull(wx, wy, ignoreHullForGoalSub, goalWorldPos))
        {
            return false;
        }

        if (PointHitsAnyHazard(wx, wy, startPos, clearanceRadius, ignoreDestructibles))
        {
            return false;
        }

        float r = clearanceRadius;
        Vector2 left = ConvertUnits.ToSimUnits(new Vector2(wx - r, wy));
        Vector2 right = ConvertUnits.ToSimUnits(new Vector2(wx + r, wy));
        Vector2 down = ConvertUnits.ToSimUnits(new Vector2(wx, wy - r));
        Vector2 up = ConvertUnits.ToSimUnits(new Vector2(wx, wy + r));

        Predicate<Fixture>? filter = BuildFixtureFilter(ignoreHullForGoalSub, wx, wy, goalWorldPos, ignoreDestructibles);
        if (Submarine.PickBody(left, right, null, ObstacleCategories, ignoreSensors: true, customPredicate: filter, allowInsideFixture: true) != null)
        {
            return false;
        }
        if (Submarine.PickBody(down, up, null, ObstacleCategories, ignoreSensors: true, customPredicate: filter, allowInsideFixture: true) != null)
        {
            return false;
        }

        return true;
    }

    private bool IsCorridorClear(
        float x0,
        float y0,
        float x1,
        float y1,
        Vector2 startPos,
        Submarine? ignoreHullForGoalSub,
        Vector2 goalWorldPos,
        float corridorHalfWidth,
        bool ignoreDestructibles)
    {
        float dx = x1 - x0;
        float dy = y1 - y0;
        float lenSq = dx * dx + dy * dy;
        if (lenSq < 1f) { return true; }

        if (SegmentHitsAnyHazard(x0, y0, x1, y1, startPos, corridorHalfWidth, ignoreDestructibles))
        {
            return false;
        }

        float len = MathF.Sqrt(lenSq);
        float nx = -dy / len * corridorHalfWidth;
        float ny = dx / len * corridorHalfWidth;

        int hullSamples = Math.Clamp((int)(len / 120f), 1, 24);
        for (int i = 1; i < hullSamples; i++)
        {
            float t = i / (float)hullSamples;
            float sx = x0 + dx * t;
            float sy = y0 + dy * t;
            if (IsInsideAnyBlockedHull(sx, sy, ignoreHullForGoalSub, goalWorldPos))
            {
                return false;
            }
        }

        Vector2 a = new(x0, y0);
        Vector2 b = new(x1, y1);
        Vector2 perp = new(nx, ny);

        return IsLineClear(a, b, ignoreHullForGoalSub, goalWorldPos, ignoreDestructibles) &&
               IsLineClear(a + perp, b + perp, ignoreHullForGoalSub, goalWorldPos, ignoreDestructibles) &&
               IsLineClear(a - perp, b - perp, ignoreHullForGoalSub, goalWorldPos, ignoreDestructibles);
    }

    private bool IsLineClear(
        Vector2 aWorld,
        Vector2 bWorld,
        Submarine? ignoreHullForGoalSub,
        Vector2 goalWorldPos,
        bool ignoreDestructibles)
    {
        Vector2 aSim = ConvertUnits.ToSimUnits(aWorld);
        Vector2 bSim = ConvertUnits.ToSimUnits(bWorld);
        Predicate<Fixture>? filter = BuildFixtureFilter(ignoreHullForGoalSub, bWorld.X, bWorld.Y, goalWorldPos, ignoreDestructibles);

        return Submarine.PickBody(
            aSim,
            bSim,
            ignoredBodies: null,
            collisionCategory: ObstacleCategories,
            ignoreSensors: true,
            customPredicate: filter,
            allowInsideFixture: true) == null;
    }

    private bool IsLineClearIgnoringObstacle(Vector2 aWorld, Vector2 bWorld, BreakableObstacleTarget obstacle)
    {
        Vector2 aSim = ConvertUnits.ToSimUnits(aWorld);
        Vector2 bSim = ConvertUnits.ToSimUnits(bWorld);
        _filterObstacle = obstacle;

        return Submarine.PickBody(
            aSim,
            bSim,
            ignoredBodies: null,
            collisionCategory: ObstacleCategories,
            ignoreSensors: true,
            customPredicate: _ignoringObstacleFilterDelegate,
            allowInsideFixture: false) == null;
    }

    private Predicate<Fixture>? BuildFixtureFilter(
        Submarine? ignoreHullForGoalSub,
        float testX,
        float testY,
        Vector2 goalWorldPos,
        bool ignoreDestructibles)
    {
        bool ignoreGoalSub = false;
        if (ignoreHullForGoalSub != null)
        {
            float dx = testX - goalWorldPos.X;
            float dy = testY - goalWorldPos.Y;
            ignoreGoalSub = dx * dx + dy * dy <= GoalSubIgnoreRadiusSq;
        }

        if (!ignoreGoalSub && !ignoreDestructibles)
        {
            return null;
        }

        _filterIgnoreGoalSub = ignoreGoalSub;
        _filterGoalSub = ignoreHullForGoalSub;
        _filterIgnoreDestructibles = ignoreDestructibles;
        return _fixtureFilterDelegate;
    }

    private void PruneExpiredBlacklistedObstacles()
    {
        if (_blacklistedObstacles.Count == 0) { return; }
        double now = Timing.TotalTimeUnpaused;
        _expiredObstaclesBuffer.Clear();
        foreach (var kvp in _blacklistedObstacles)
        {
            if (now >= kvp.Value)
            {
                _expiredObstaclesBuffer.Add(kvp.Key);
            }
        }
        for (int i = 0; i < _expiredObstaclesBuffer.Count; i++)
        {
            object key = _expiredObstaclesBuffer[i];
            _blacklistedObstacles.Remove(key);
            if (key is DestructibleLevelWall wall && wall.Body != null)
            {
                _blacklistedWallBodies.Remove(wall.Body);
            }
        }
    }

    private bool IsObstacleBlacklisted(DestructibleLevelWall? wall, LevelObject? levelObject)
    {
        if (_blacklistedObstacles.Count == 0) { return false; }
        double now = Timing.TotalTimeUnpaused;
        if (wall != null && _blacklistedObstacles.TryGetValue(wall, out double wallExp) && now < wallExp)
        {
            return true;
        }
        if (levelObject != null && _blacklistedObstacles.TryGetValue(levelObject, out double objExp) && now < objExp)
        {
            return true;
        }
        return false;
    }

    private static bool IsInsideAnyBlockedHull(float wx, float wy, Submarine? ignoreHullForGoalSub, Vector2 goalWorldPos)
    {
        Hull? hull = Hull.FindHull(new Vector2(wx, wy), useWorldCoordinates: true);
        if (hull == null) { return false; }

        if (ignoreHullForGoalSub != null && hull.Submarine == ignoreHullForGoalSub)
        {
            float dx = wx - goalWorldPos.X;
            float dy = wy - goalWorldPos.Y;
            if (dx * dx + dy * dy <= GoalSubIgnoreRadiusSq)
            {
                return false;
            }
        }

        return true;
    }
}
