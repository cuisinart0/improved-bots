# Gather Resources (`MineResources`)

Order a crew bot to gear up, swim outside the submarine, gather nearby mineral ores and aquatic plants, and bring them back inside.

## Overview
- **Menu entry:** Extended command menu (lightbulb) → **Gather resources** (click again while active to recall).
- **Crew-list mission badge:** While gathering resources, the bot shows the shared glowing `objectiveicon` badge via `CrewListMissionBadgeManager` (`MissionIcon.png`); click or right-click recalls the bot (works while paused too), switching the badge to amber/gold (`"Returning to the sub."`) while returning.
- **Targets:** World-space mineral ores (`ore` tag + `LevelResource`) and, when enabled, harvestable wild plants (`plant` tag + `Pickable`) within the configured range of the submarine's bounds.
- **Gear management:** Automatically borrows an available fueled plasma cutter (and charged diving scooter, if enabled) from allowed sub storage before heading out, refuels the cutter from spare oxygen tanks in inventory if needed (never firing welding fuel), parks and re-grabs two-handed cargo scooters neutrally buoyant beside the bot while cutting attached ores (monitoring drift and prioritizing recovery before returning or escaping), and returns borrowed gear to its origin container on completion.
- **Voicelines:** Bots announce in chat when heading out, if no resources/cutter/suit/space are available, when recalling due to full inventory, empty cutter oxygen, low air/health, or when no more reachable resources remain, and when dropping off gathered cargo.

## Mod Settings
- **Enable Gather Resources** (default `true`): Enables/disables Gather Resources orders (takes effect next round).
- **Resource Gathering Range** (`10–300 m`, default `100 m`): Maximum distance from the submarine bounds to search for ores and plants.
- **Grab Diving Scooter (Gathering)** (default `true`): Borrow a charged diving scooter before swimming out and return it afterward.
- **Harvest Plants While Gathering** (default `true`): Also collect nearby wild aquatic plants alongside ores.
- **Show Plants on Mineral Scanner** (default `true`): Client-side sonar overlay (`SonarPlantScannerPatch`) that displays harvestable wild plant clusters in green whenever a sonar's Mineral Scanner upgrade is active.
- **Show Ore Contents on Mineral Scanner** (default `true`): Client-side sonar hover enhancement (`SonarOreMineralPatch`) that displays the deconstructed mineral outputs of an ore when hovering over its mineral-scanner blip on ship-built or handheld sonar.

## Architecture
- `SharedProject/Core/MineResources/` — pure C# configuration, TTL reservation table (`ResourceReservationManager`), and nearest-target selector (`ResourceTargetSelector`).
- `SharedProject/MineResources/` — `MineResourcesSettings`, `MineResourcesNetworking`, `MineResourcesHelpers`, `MineResourcesCoordinator`, `MineResourcesObjective`, `MineResourcesVanillaPatches`. Multiplayer Gather Resources orders require hear range and a living friendly crew bot. Active, returning, outside-phase, and tracked mined-item state sync to connected clients.
- `ClientProject/MineResources/MineResourcesMenu.cs` — extended radial command menu registration and dynamic tooltip.
- `SharedProject/Core/Sonar/OreMineralFormatter.cs` — pure C# aggregation and formatting for mineral-scanner ore output labels.
- `ClientProject/Sonar/SonarOreMineralPatch.cs` — client-side `Sonar.DrawMarker` Harmony patch enriching mineral hover labels on ship-built and handheld sonars with deconstructed mineral outputs.
- `ClientProject/Sonar/SonarPlantScannerPatch.cs` — client-side `Sonar.DrawSonar` Harmony patch rendering green mineral-scanner markers for harvestable wild plant clusters.
- Shared crew-list mission badge via `CrewListMissionBadgeManager` / `CrewListMissionBadges` (`ClientProject/UI/`), using `ExtendedCommandDefaults.MissionIcon`.
- Reuses `LootItemSelector`, `BotLootAndReturnHelpers`, `OutsideMissionHelpers`, `OutsideReturnPhaseHelpers`, `OutsideExcursionMissionState`, `ScooterSearchHelpers`, `OutsideNavigationHelpers`, and `OpenWaterNavigator` for sub bounds, stack-preferring inventory placement, diving suit stowing, dry-hull selection, scooter lookup, mission bookkeeping, airlock exit/return, and exterior A* swimming.
- **Away Team:** if the miner is on the [Away Team](away-team.md), inventory-full / nothing-left / outside recall keeps carried items, skips return / suit stow / floor drop-off, and resumes Follow/Hold in place. While mining with no controlled away-team member, other members follow the miner; Away Team Follow/Hold rewrites do not cancel the mission.

## In-Game Scenarios
Registered as `mineresources.*` via `MineResourcesScenarios` (`RequiredSub = Dugong`). Run with `mise run game:tests --prefix mineresources.`.

| Scenario | Coverage |
| --- | --- |
| `mineresources.no_resources_in_range` | Pre-flight refuse when no ores/plants are in range |
| `mineresources.inventory_full_preflight` | Full pockets with no partial-stack match refuse without leaving |
| `mineresources.settings_range_filter` | Range override excludes/includes a far ore |
| `mineresources.include_plants_filter` | Harvest Plants toggle gates plant-only targets |
| `mineresources.too_hurt_preflight` | Health below 40% refuses outside mining |
| `mineresources.loose_ore_harvest_and_return` | Detached ore happy path: suit up, collect, return, stow, drop |
| `mineresources.standing_order_override_and_cancel` | Priority override + cancel on new vanilla order |
| `mineresources.scooter_borrow_and_return` | Grab Diving Scooter (Mining) borrow/return to origin cabinet |
| `mineresources.no_cutter_preflight` | Attached ore + stock cutters reserved away → refuse |
| `mineresources.cutter_borrow_and_return` | Borrow fueled plasma cutter, cut attached ore, return cutter to cabinet |
| `mineresources.badge_click_recall_and_return` | Clicking the crew-list mining badge while paused recalls an outside miner, switches badge to amber, and returns bot to sub |
| `mineresources.mp_command_sync` | Multiplayer client Gather resources order is accepted by the dedicated server and either starts or refuses in chat |

Open-water pathfinding / ice breakthrough coverage lives under `outsidenav.*` (`OutsideNavScenarios`), including `outsidenav.icewall_breakthrough` (rock chamber sealed by a synthetic ice door).

Unit coverage for pure selection/reservation/config lives under `Tests/MineResources/`.

- [ ] **Cutter stows 2H weapon and preserves when blocked (`mineresources.twohanded.cutter_stows_weapon_and_preserves_when_blocked`):** `TryEquipPlasmaCutter` stows a held Bag-eligible two-handed weapon into an empty `Bag` slot before equipping the plasma cutter, and never drops the weapon when `Bag` is occupied.
