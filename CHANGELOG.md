# Changelog

All notable changes to **ImprovedBots** will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Fixed
- **Loadout Busy-Bot Phantom Reservations & Player-Takeover Cleanup**: Prevented bots executing higher-priority orders from reserving loadout items they cannot immediately fetch (clearing stale tasks when reservation fails or target resolution returns `null`), and cleared `Gear up` state and reservations promptly on player takeover or when leaving allowed subs in both `LoadoutObjective.GetPriority` and `LoadoutCoordinator.EvaluateBot`.
- **Loadout Source Container Filtering (`toolbox` vs. Powered Devices & Ordnance)**: Allowed `mobilecontainer` items with a `MeleeWeapon` component (such as `toolbox`) as loadout sources, while excluding items containing `Propulsion`, `WifiComponent`, `CustomInterface`, or `Projectile` components and `depthchargeammosource` / `railgunammo` / `depthchargeammo` tags (such as underwater scooters, radios/headsets, sonar beacons, and railgun/depth-charge shells).
- **Loadout Contained Items Lost on Upgrade or Wearable Swap**: Computed desired owned item IDs before dropping the old swap-out item and migrated contained items (such as loaded magazines, fuel tanks, or toolbelt contents) into the replacement item, pockets, or other owned containers before returning or dropping the old item. Restored the old wearable item if equipping the replacement fails.
- **Loadout Battery/Oxygen Upgrade Oscillation**: Required battery cells and oxygen tanks considered for `GeneralUpgrade` to meet the same minimum charge threshold (`max(depletedThresholdPercent, 50%)`) as `DepletedConsumableSwap`, preventing bots from swapping a full tank/cell for a depleted higher-quality one and oscillating back and forth.
- **Loadout Upgrade & Depleted-Swap Backoff**: Stopped `LoadoutPlanner.Plan` from scheduling upgrades or depleted swaps (or clearing backoff via `SatisfiedEntryIds`) for entries currently in backoff, preventing infinite retry loops and hung `Gear up` orders when an upgrade or swap target is unreachable.
- **Two-Handed Loadout Weapon Stowing & `TakeItem` Protection**: Allowed vanilla idle auto-unequip to stow held two-handed loadout weapons (and other stowable held loadout items) into an empty `InvSlotType.Bag` or `Any` slot instead of blocking `AllowAutomaticItemUnequipping`, and prefixed `AIController.TakeItem` to stow `Bag`-eligible held loadout weapons before vanilla drops them on the floor.
- **Two-Handed Loadout Gear-Up Stall**: Fixed bots getting stuck in front of cabinets (such as armories) when gearing up a two-handed weapon (`assaultrifle`) by preserving `AIObjectiveGoTo`'s item interaction reach and checking `Character.CanInteractWith`, vacating non-loadout items from `InvSlotType.Bag` when no Backpack loadout slot is set, and respecting failure backoff during an active `Gear up` pass so failed transfers terminate cleanly instead of retrying forever.

## [0.4.7] - 2026-12-28

### Fixed
- **Auto-Build Busy Machine Status & Multi-Bot Reachability**: Distinguish busy/occupied machines (`Fabricator busy`, `Deconstructor busy`) from missing machines (`No fabricator`, `No deconstructor`), check fabricator access/reachability across all eligible crew bots instead of gating on a single bot, and ensure full fabricator `OutputContainer` slots are cleared onto the floor when needed.

## [0.4.6] - 2026-12-28

### Added
- **Loadout Conflict Status & Exclusion**: Added a **Status** column to the Bot Loadouts item grid (`LoadoutEditor`) that highlights two-handed weapon conflicts in red (either multiple two-handed weapons or a two-handed weapon alongside a Backpack / Toolbelt slot) and excludes conflicting two-handed weapons from the bot's effective loadout at runtime.

### Fixed
- **Bot Loadouts Menu Icon Flicker**: Fixed icons flickering when pressing buttons in the Bot Loadouts editor (`LoadoutEditor`) by recalculating layout synchronously on rebuilds, updating item counts in place for `-`/`+` buttons, and preserving `InventoryIconColor` across hover/press/selected states.
- **Loadout Non-Pocketable & Two-Handed Weapons**: Fixed bots failing to pick up non-pocketable general loadout items (such as assault rifles) and dropping existing rifles during upgrades or backpack equips by equipping them into `InvSlotType.Bag` (when no backpack is configured) or hand slots, backing off on failed transfers, and moving displaced loadout weapons to hands.

## [0.4.5] - 2026-12-28

### Fixed
- **Mod Settings Hotkey Capture**: Fixed hotkey rebinding immediately capturing already-held or stuck keys (such as `LeftAlt` after Alt+Tab) by requiring a rising-edge key press (`PlayerInput.KeyHit`) and allowing click-away cancellation even while a key is held.

## [0.4.4] - 2026-12-28

### Fixed
- **Auto-Build Railgun Canister & Turret Loader Storage**: Prevented Auto-build from storing crafted items into disallowed containers such as turret loaders (`turretammosource`), freed held hands when acquiring hand-only items like `railguncanistershell` (`slots="LeftHand,RightHand"`), and preserved `AIObjectiveGoTo`'s item reach radius so bots do not stall in front of railgun loaders or floor items.

## [0.4.3] - 2026-12-28

### Added
- **Auto-Build Per-Order Suspend**: Added a far-right **Suspend** column in the Auto-Build editor (`AutoBuildEditor`) that sets the entry's status to grey `Suspended`, cancels active pre-fabrication jobs, and persists in campaign saves, presets, and multiplayer sync.
- **Configurable Menu Hotkeys**: Added client-local Mod Settings keybinds (`KeyBindSetting`) to toggle the **Auto-Build** (default `F7`) and **Bot Loadouts** (default `F8`) windows in-game, with dynamic HUD button tooltips and click-to-rebind / `X`-to-unbind UI.

## [0.4.2] - 2026-12-27

### Changed
- **Auto-Build Mission Badge Icon**: Switched the Auto-Build crew-list mission badge from the shared pickaxe/ore icon (`MissionIcon`) to its own wrench-on-a-gear icon (`AutoBuildIcon`).
- **Generic Auto-Build Recycle Support**: Generalized `IsRecycleRecipe` (`MaxCondition < 1`) and `0%` spent-shell retrieval so all vanilla and modded recycle/refill recipes (welding fuel tanks, incendium tanks, gun magazines including depleted-fuel variants, ammo crates, fuel rods, etc.) work automatically, including pulling `0%` spent shells from unowned onboard tools, weapons, turret loaders, and reactors.

## [0.4.1] - 2026-12-27

### Fixed
- **Auto-Build Ammo Crate & Spent Shell Recycling**: Fixed `FillIngredientPool` not passing `allowZeroCondition: true` (which blocked retrieving empty `0%` ammo boxes from turret loaders and `0%` fuel rods from reactors), and updated the Auto-Build item picker so adding a default item uses unpinned auto-prefer-recycle (`RecipeHash = 0`) rather than pinning the from-scratch recipe.

## [0.4.0] - 2026-12-27

### Added

- **Sonar Plant Scanner**: Displays harvestable wild plants in green on sonar whenever the Mineral Scanner upgrade is active (toggleable via **Show Plants on Mineral Scanner** in Mod Settings).
- **Away Team**: Singleplayer Away Team feature for assigning crew bots to accompany the player on away missions.
- **Repair Safety**: Configurable setting that blocks bots from attempting risky repairs when a single failure would incapacitate or kill them (credit to DonMcDerm)
- **Mod Settings Master Toggles**: Enable/disable toggles in Mod Settings for all features.
- **Auto-Build Recipe Variants**: Support for selecting and pinning specific fabrication recipe variants (credit to DonMcDerm)
- **Unified Crew-List Mission Badges & Bot Speech Pacing**: Mission badge indicating active bot tasks, with click-to-cancel, plus bot speech pacing to reduce chat spam (credit to DonMcDerm)
- **Open-Water Navigation**: A* pathfinding and obstacle avoidance when outside of the sub (credit to DonMcDerm)
- **Gather Resources**: Order bots to gather nearby ores and plants within a configurable radius (credit to DonMcDerm)

### Changed
- **Auto-Build Pinned Bot Exclusivity**: Per-item pinned bots in Auto-Build are now strictly exclusive for crafting/quality-replacing that item and never fall back to another bot while that crew member is in the crew (even when busy, off-sub, looting, stunned, or player-controlled).
- **Loot Corpses Mission Badge Icon**: Switched the Loot Corpses crew-list mission badge from the shared pickaxe/ore icon (`MissionIcon`) to its own skull icon (`LootCorpsesIcon`).
- **HUD Editor Buttons**: Moved the **Bot Loadouts** and **Auto-Build** editor dialog buttons out of the radial command menu to top-left HUD icon buttons (`HudEditorButtons`, next to the Crew List / Command / Tab Menu buttons), leaving only per-bot assignments and **Gear up** in the radial menu.

### Removed
- Removed the `DEBUG`-only **Say Hello** command from the Extended Commands menu.
- Removed `MissionDiagnosticsLog` file logging from mission objectives, repair safety, and UI badges.

### Fixed
- **Auto-Build Reactor & Turret Preemption**: Fixed Auto-Build failing to preempt engineers on Operate Reactor (or gunners on idle turrets) when lower-priority autonomous objectives (such as cleanup or minor wear) or multi-slot orders were present.
- **Auto-Build Editor Flickering**: Updated live counts, tooltips, status text, and row controls (steppers, tickboxes, bot dropdown) in-place on status refreshes and button clicks instead of rebuilding all rows, headers, and presets dropdown, and preserved scroll position on structural edits.
- **Crew-List Mission Badge Recall & Returning Indicator**: Fixed clicking or right-clicking the crew-list mission badge failing to recall bots (including while paused) by using a native `GUIButton` and allowing user-initiated command/cancel actions while paused; Mine Resources and Loot Corpses badges now switch to an amber/gold `"Returning to the sub."` state once the bot is returning.
- **0.4.x Performance Audit**: Eliminated per-frame and per-AI-tick allocations, reflection, and redundant world/inventory scans across Open-Water Navigation, Mine Resources, Away Team, Repair Safety, Loot/Loot Corpses, Loadout cleanup, Auto-Build, HUD editor buttons, and Crew-List Mission Badges; indexed oxygen tanks and plasma cutters in `ItemIndex` and capped per-frame A* replanning and smoothing lookahead.

## [0.3.7] - 2026-12-19

### Fixed
- **Per-frame and per-AI-tick allocations**: Eliminated `Character.HeldItems` iterator allocations in Loadout/Auto-Build hand checks, bypassed `Submarine.GetDockedBorders` LINQ allocations when undocked or docked only to outposts, guarded repeated `TryAddSubObjective` / `NavigateTo` lambda allocations in `LoadoutObjective` and `AutoBuildObjective`, reused per-objective submarine/ingredient buffers, and walked bot inventories directly in `GetTotalOxygenRatio`.
- **Periodic scan, planner, and recipe allocations**: Reused scratch buffers in `RefreshTurretThreats`, `AutoDeconstructCoordinator.Tick`, and `LootCoordinator.OnTick`, cached Loot crew key strings and Auto-Build recipe requirement snapshots, replaced LINQ sorting/scanning in `LoadoutPlanner` and `LoadoutCoordinator` with indexed loops, and avoided `Item.AllowedSlots` enumerator boxing.

## [0.3.6] - 2026-12-19

### Fixed
- **Performance on item-heavy submarines and outposts**: Eliminated several repeated scans causing performance issues.
- **Auto-Build teardown crash**: Prevented a `NullReferenceException` when bots are removed during round teardown / returning to the main menu.

## [0.3.5] - 2026-12-13

### Fixed
- **Auto-Build / Loadout stock detection on Descendant subs**: Storage cabinets with decorative lights were ignored.

Thanks [Logic530](https://github.com/Logic530) for the report!

## [0.3.4] - 2026-12-13

### Fixed
- **Dedicated server mod hash mismatch**: Release/Workshop packaging now normalizes `filelist.xml` / `PluginInfo.xml`. Fixes SteamCMD servers disagreeing with clients over case-sensitive XML declaration differences (`UTF-8` vs `utf-8`).

## [0.3.3] - 2026-12-13

### Added
- **Auto-Build per-item Bot column**: Each list entry can use **Auto** (best builder) or pin a specific crew bot for that item's Build / quality-upgrade jobs.

### Changed
- **Auto-Build item picker**: Restricted selection to craftable (buildable) items, excluding non-craftable / deconstruct-only items (e.g., Alien Pistol, Banana).

### Fixed
- **Auto-Build UI**: Fixed misaligned column headers, uneven column spacing, oversized checkbox bounds, and vertically stretched inline buttons in the Auto-Build editor window.

## [0.3.2] - 2026-12-12

### Added
- **Auto-Build Best Bot Ineligibility Grace Period**: Configurable Mod Setting (default **60 s**, `0–300 s`) to wait before falling back when the best builder is temporarily ineligible (stunned, left the sub, etc.).

### Fixed
- **Auto-Build**: The best builder no longer stays on "Waiting for [bot]" while they are only doing background loadout maintenance or Operate Reactor (Power up) on an already-powered reactor.
- **Auto-Build**: Recycles spent storage items when Max is set (fuel rods, O₂ / welding-fuel tanks, batteries, etc.).
- **Auto-Build**: Ranks builders by recipe skill so a low-skill gunner does not craft items like fuel rods ahead of a better engineer; waits while the best bot is busy or temporarily ineligible (configurable grace).
- **Auto-Build**: Prefers fabricator recycle recipes (spent fuel rods, empty welding-fuel tanks, ammo boxes, etc.) when their ingredients are available instead of crafting from scratch.

Thanks [lucasmitrak](https://steamcommunity.com/id/lucasmitrak) for the reports!

## [0.3.0] - 2026-12-09

### Added

- **Loot**: Tag individual off-sub items (loose, or inside open containers/corpse inventories) via **Shift + Middle Click** → **Loot this**, assign bots as **Looters** from Extended Commands, and have them multi-trip gather tagged loot into bags/pockets/hands, drop it on the sub floor, and stay on standby. Includes crew-list badge, inventory-slot mark icon, floating world indicators, configurable **Loot Range**, and mutual exclusion with Away Team / Loot Corpses. Whole containers and corpses are not taggable.
- **Mod Settings section headers**: Localized section headers for **Loot**, **Loot Corpses**, **Diving Scooter Safety**, and **Auto-Deconstruct** in **Settings → Mod Settings → ImprovedBots**.
- **Release Build Provenance Attestations**: Added github Provenance Attestations because why not?

### Changed
- **Auto-Deconstruct Empty Ammo Boxes**: Now only sweeps and marks eligible empty turret ammo boxes for deconstruction without assigning bots directly, leaving them for bots with the vanilla deconstruct order to handle.
- **Auto-Deconstruct Delivery Crates**: Now also marks store-delivered crates for deconstruction even when they still contain items (while leaving regular non-empty storage crates and cargo mission crates untouched).

## [0.2.4] - 2026-12-07

### Changed

- Minor dialog changes & changes to steam page

## [0.2.3] - 2026-12-06

### Added
- **Auto-Deconstruct Empty Ammo Boxes & Delivery Crates**: Idle bots automatically move empty turret ammo boxes and empty item delivery crates to an available Deconstructor and break them down.

### Changed

- **Diving Scooter Safety**: Lowered the minimum **Bot Scooter Min Distance** slider bound from `10 m` to `1 m` (in `1 m` steps), keeping `10 m` as the default.

## [0.2.2] - 2026-12-06

### Added
- **Loot Corpses — Grab Diving Scooter**: Optional Mod Setting (enabled by default) allowing looting bots without a scooter to borrow an available charged diving scooter before swimming out and return it to its original container or spot when done.
- **Diving Scooter Safety**: Setting to prevent bots from using diving scooters near the submarine hull.

### Fixed
- Improved Loot Corpses handling of large corpses resting on or clipped into the submarine (limb-aware interaction reach, open-water limb approach, and 3-stage hull clearance routing around bow/stern).
- Bots returning from looting now stow their diving suit in the nearest safe locker (including drained airlock lockers) before stepping into the nearest dry room to drop loot, avoiding unnecessary cross-sub detours.
- Fixed PowerShell parameter splatting in `mise run game:tests` and added compact one-line per-test output.

## [0.2.1] - 2026-12-06

### Changed

- Multiplayer bot management  now requires Barotrauma's **Manage Bot Talents** permission or server owner.
- Added localized permission tooltips across all 13 official Barotrauma languages and updated multiplayer documentation.

## [0.2.0] - 2026-12-06

### Added

- **Loot Corpses** order in the Extended Command Menu (under *Looting* / *Loot*) allowing bots to automatically search dead human corpses and monsters for valuable items and move them into tagged containers or drop-off storage.

## [0.1.0] - 2026-12-06

### Added
- **Extended Command Menu**: Radial command wheel for issuing custom AI orders without cluttering Barotrauma's built-in order list.
- **Bot Loadouts & Gear Up**: Per-bot loadout presets, automatic gear-up behavior, and persistent crew loadout management across rounds and campaigns.
- **Auto-Build, Quality Builders & Deconstruction**: Smart crafting queue automation, skill-aware quality item crafting, and automated deconstruction orders.
- **Localization**: Full `<infotexts>` translations across all 13 official Barotrauma languages.
- **Build & Release Tooling**: `mise` task runner, automated GitHub Releases, and Steam Workshop publishing pipeline.

[Unreleased]: https://github.com/cuisinart0/improved-bots/compare/0.3.5...HEAD
[0.3.5]: https://github.com/cuisinart0/improved-bots/compare/0.3.4...0.3.5
[0.3.4]: https://github.com/cuisinart0/improved-bots/compare/0.3.3...0.3.4
[0.3.3]: https://github.com/cuisinart0/improved-bots/compare/0.3.2...0.3.3
[0.3.2]: https://github.com/cuisinart0/improved-bots/compare/0.3.0...0.3.2
[0.3.0]: https://github.com/cuisinart0/improved-bots/compare/0.2.5...0.3.0
[0.2.5]: https://github.com/cuisinart0/improved-bots/compare/0.2.4...0.2.5
[0.2.4]: https://github.com/cuisinart0/improved-bots/compare/0.2.3...0.2.4
[0.2.3]: https://github.com/cuisinart0/improved-bots/compare/0.2.2...0.2.3
[0.2.2]: https://github.com/cuisinart0/improved-bots/compare/0.2.1...0.2.2
[0.2.1]: https://github.com/cuisinart0/improved-bots/compare/0.2.0...0.2.1
[0.2.0]: https://github.com/cuisinart0/improved-bots/compare/0.1.0...0.2.0
[0.1.0]: https://github.com/cuisinart0/improved-bots/releases/tag/0.1.0
