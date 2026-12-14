# Open-Water Navigation & Cave Hazards (`open-water-navigation`)

Unified 2D grid A\* pathfinding, cave-hazard avoidance, breakthrough obstacle cutting, and airlock handoff for bots swimming outside the submarine.

## Overview

- Replaces ad-hoc straight-line exterior swimming and submarine-avoidance heuristics with a single physics-backed 2D A\* navigator (`OpenWaterNavigator`) backed by a pure-core planner (`OpenWaterPathPlanner`).
- Used by **Mine Resources** (`MineResourcesObjective`), **Loot** (`LootObjective`), **Loot Corpses** (`LootCorpsesObjective`), and **Away Team** (`AwayTeamVanillaPatches` for outside follow/hold).
- Routes cleanly around submarine hulls, wrecks, cave terrain (`Level` walls), and hazardous `LevelObject` triggers (ice/crystal spikes, gas/thermal vents, tangled seaweed, hydrothermal jets).
- When normal paths are blocked by a destructible ice wall (`DestructibleLevelWall`) or breakable spike (`LevelObject`) and `canBreakObstacles` is enabled (with a plasma cutter available), plans a breakthrough route and cuts the obstacle from a safe standoff distance.

## Architecture

| Layer | File | Responsibility |
| --- | --- | --- |
| Core | `SharedProject/SharedSource/Core/Navigation/OpenWaterPathPlanner.cs` | Pure 2D grid A\* (`DefaultCellSize = 150f`, `DefaultMaxExpandedNodes = 1600`), Octile heuristic, corner-cut prevention, rock-embedded goal handling, soft-penalty cost support, `BudgetExhausted` vs `SearchExhausted` outcomes, pooled `OpenWaterPlannerScratch`, and greedy LOS string-pulling (`SmoothPath`). |
| Shared | `SharedProject/SharedSource/Navigation/OpenWaterNavigator.cs` | Runtime controller (`Step`, `CutPendingObstacle`, `DescribeState`, `LastPlanInfo`): Farseer collision queries (`Physics.CollisionLevel \| Physics.CollisionWall`), hard/soft `CaveHazardZone` collection, 3-pass planning with per-frame replan budget & staggering, scooter-aware steering, obstacle cut blacklisting, and stuck/unreachable tracking. |
| Shared | `SharedProject/SharedSource/Common/OutsideNavigationHelpers.cs` | Shared airlock exit/entry/return helpers (`FindNearestExteriorWaypoint`, `TryOpenNearbyExteriorDoor` with cooldown + cached hull controllers, `FindBestSubEntryTarget` with excluded-gap fallback, `GetExteriorEntryApproachPos`, `CreateAirlockOrReturnObjective`). |
| Tests | `Tests/Navigation/OpenWaterPathPlannerTests.cs` | Pure unit tests for direct paths, hull/cave detours, corner-cut prevention, rock-embedded goals, `BudgetExhausted` vs `SearchExhausted`, soft-penalty detour/tunnel traversal, and scratch buffer reuse. |

## 3-Pass A\* Pathfinding Pipeline

`OpenWaterPathPlanner.Plan` anchors a 2D grid at the bot's exact position `(0, 0)`, short-circuits to a direct segment when `isSegmentClear(start, goal)` holds, and otherwise searches an 8-directional grid with Octile heuristic (`1.05x` weight) and diagonal corner-cut prevention (both cardinal neighbors must be clear). `SmoothPath` then applies greedy line-of-sight string-pulling to collapse staircase grid waypoints into clean segments.

`OpenWaterNavigator.PlanRoute` runs up to three passes in order:

| Pass | Grid Cell Size | Swimmer Clearance | Corridor Half-Width | Max Expanded Nodes | Notes |
| --- | --- | --- | --- | --- | --- |
| **1. Coarse** | `150 px` | `52 px` | `44 px` | `1600` | Fast default pass avoiding all cave terrain, subs/wrecks, and cave hazards. |
| **2. Fine squeeze** | `75 px` | `30 px` | `26 px` | `2800` | Fallback when coarse cannot reach the goal (narrow cave gaps, tight hull clearances). |
| **3. Breakthrough** | `75 px` | `30 px` | `26 px` | `2800` | Runs only when `canBreakObstacles` is true. Ignores destructible ice walls and destructible hazard objects (`ignoreDestructibles: true`), then locates the first blocking `BreakableObstacleTarget` along the path via `FindFirstBreakableObstacleAlongPath`. |

- **Rock-embedded goals:** When the goal cell itself is inside solid rock (e.g., an ore vein attached to a cave wall), `OpenWaterPathPlanner` stops at the adjacent clear cell within `max(goalAcceptanceRadius, cellSize) * 1.65f` so the bot parks cleanly in front of the wall within tool reach.
- **Outcomes & partial progress:** `OpenWaterPathPlanner.Plan` distinguishes `OpenWaterPlanOutcome.ReachedGoal`, `BudgetExhausted` (node cap hit while making progress), and `SearchExhausted` (open set emptied, returns `null`). On `BudgetExhausted`, `OpenWaterNavigator` continues advancing as long as consecutive partial plans shrink distance to the goal by at least `100 px`; `SearchExhausted` increments the unreachable counter.
- **Replan budgeting & scratch reuse:** Per-bot `OpenWaterPlannerScratch` pools all A\* collections across replans. Replan timers are staggered by `(bot.ID % 10) * 0.15 s` and gated by a global per-frame cap (`MaxReplansPerFrame = 2` when the bot already has an active plan).

## Collision & Cave Hazards

- **Terrain & hull checks:** `IsCellClear` and `IsCorridorClear` query Farseer against `Physics.CollisionLevel | Physics.CollisionWall` (ignoring `ignoreHullForGoalSub` within `115 px` of a target sub/wreck entry).
- **Hazard collection (`CollectNearbyHazards` / `IsHazardousTrigger`):** Scans `Level.Loaded.LevelObjects` near the start–goal corridor for active hazardous `LevelTrigger`s, split into:
  - **Hard blocks (`IsSoftHazard = false`):** Damaging triggers (white ice/crystal spikes, gas/acid/thermal vents, explosions, spore clouds), excluding `TriggerOnce` spikes that have already shattered.
  - **Soft penalties (`IsSoftHazard = true`):** Movement-only triggers (tangled seaweed/roots with `LimitVelocity`, hydrothermal jets, strong cave currents). These add a `+12` traversal penalty per overlapping zone so A\* detours around them when clear space exists, yet still traverses narrow tunnels when no detour exists.
- **Outward escape:** If a bot starts *already inside* a `CaveHazardZone`, `PointHitsAnyHazard` and `SegmentHitsAnyHazard` allow movement strictly outward (`nextDistSq > startDistSq`) so the bot can swim free instead of being trapped by A\*.

## Waypoint Following, Steering & Replanning

- **Waypoint advance & look-ahead:** Advances when within `115 px` on the coarse grid or `55 px` on the fine grid, and opportunistically skips to `waypointIndex + 1` whenever `IsCorridorClear` holds (throttled to every `0.25 s`).
- **Scooter control:** Enables underwater scooter steering (`allowScooter`) only on the coarse grid when `distToGoal > 500 px` and `distToWaypoint >= 300 px`, disabling and stowing pocketable scooters on fine-grid squeezes, short turns, arrival, close approach, or obstacle cutting.
- **Replan triggers:** Replans every `ReplanIntervalSeconds = 2.0 s` (subject to the per-frame budget when an active plan exists), when the goal moves `> 200 px`, when `Submarine.MainSub` moves `> 150 px`, or when progress `< 40 px` over `StuckReplanSeconds = 3.5 s`.
- **Unreachable detection:** Returns `OpenWaterNavStatus.Unreachable` after `MaxConsecutiveStuckReplans = 3` or `MaxConsecutiveUnreachableReplans = 2` consecutive failed/non-progressing replans. Both counters reset while actively cutting a live `PendingObstacle` so pressing against an ice wall does not trip stuck detection.

## Breakthrough Obstacle Cutting (`CutPendingObstacle`)

- **Tool prep:** Finds a fueled plasma cutter in inventory (or refuels an empty one via `MineResourcesHelpers.TryRefuelCutterFromInventory`) and equips it; returns `ObstacleCutResult.CannotCut` if none is available and suppresses breakthrough for the current goal until it moves.
- **Safe standoff & aim:** Positions the bot between `minDist = max(armAndBarrel + 42 px, HazardRadius + 48 px)` and `maxIdealDist = max(minDist + 25 px, armAndBarrel + toolRange * 0.80f)` so spike trigger radii are not tripped, and applies barrel-parallax compensation plus a slight sweep if obstacle health has not dropped.
- **Timeout & blacklist:** Returns `ObstacleCutResult.TimedOut` if obstacle health makes no progress for `ObstacleCutNoProgressTimeoutSeconds = 8.0 s`, and blacklists the obstacle for `30 s` so Pass 3 does not repeatedly re-select the same unbreakable/stalled target.

## Airlock Exit / Entry Handoff (`OutsideNavigationHelpers`)

- **Exit:** `FindNearestExteriorWaypoint` picks an exterior (`CurrentHull == null`) `SpawnType.Path` waypoint on the sub, preferring open-water nodes (not sitting on a door/gap threshold) within 1–2 hops of an interior node. `TryOpenNearbyExteriorDoor` nudges closed airlock doors or wired door buttons (using a `0.75 s` per-bot cooldown, direct door links/connections, and a lazily cached per-hull controller list) if interior pathing stalls at the outer hatch.
- **Return & foreign sub entry:** `FindBestSubEntryTarget` selects the best entry airlock/gap/hull on the target sub (excluding any `Gap` IDs previously reported unreachable for that target) and `GetExteriorEntryApproachPos` offsets the approach `60 px` toward the exterior side of the gap. `LootObjective` and `LootCorpsesObjective` iterate through alternate entry candidates on `Unreachable` before skipping the target, and `CreateAirlockOrReturnObjective` hands control back to vanilla interior navigation (`AIObjectiveGoTo` / `AIObjectiveReturn`) once inside.

## Diagnostics & Verification

- **Diagnostics:** `OpenWaterNavigator.DescribeState(bot)` and `LastPlanInfo` emit compact status strings (`nav=A*(wp=...,direct=...,exp=...,fine=...,haz=...)` or `nav=Break(...)`) used by `MissionDiagnosticsLog` and DebugBridge.
- **Unit tests:** `Tests/Navigation/OpenWaterPathPlannerTests.cs` (`dotnet test Tests\ImprovedBots.Tests.csproj`).
- **In-game scenarios:** Covered across `MineResourcesScenarios` (ice/cave/spike navigation), `LootScenarios` (`loot.openwater_detour_past_hull`), `LootCorpsesScenarios`, and `AwayTeamScenarios`.
