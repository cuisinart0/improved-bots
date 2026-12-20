# Changelog

All notable changes to **ImprovedBots** will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added
- **Mine Resources**: Order bots from the Extended Commands menu to suit up, optionally grab an underwater scooter, swim outside via open-water A* navigation (avoiding caves/ice/hazards), and mine nearby ores and plants within a configurable radius.
- **Away Team**: Singleplayer Away Team feature for assigning crew bots to accompany the player on away missions.
- **Repair Safety**: Configurable Mod Setting (enabled by default, with configurable minimum post-failure health margin) that blocks bots from attempting risky repairs when a single failure would incapacitate or kill them.
- **Mod Settings Master Toggles**: Round-latched enable/disable toggles in Mod Settings for Loadout, Auto-Build, Loot / Loot Corpses, and Mine Resources (taking effect next round and greying out child settings when disabled).
- **Auto-Build Recipe Variants**: Support for selecting and pinning specific fabrication recipe variants (`RecipeHash`) per Auto-Build entry (coexisting with automatic recycle-recipe preference for unpinned entries).
- **Unified Crew-List Mission Badges & Bot Speech Pacing**: Shared crew-list mission badge (`MissionIcon.png`) indicating active bot tasks (Auto-Build, Gear Up, Loot, Loot Corpses, Mine Resources) with click-to-cancel, plus bot speech pacing to reduce chat spam.

### Changed
- **Open-Water Navigation**: Ported exterior bot swimming (Loot, Loot Corpses, Mine Resources) to `OpenWaterNavigator` with A* pathfinding and ice/cave avoidance, removing the obsolete Underwater Scooter near-sub range hack and its settings.

### Removed
- Removed the `DEBUG`-only **Say Hello** command from the Extended Commands menu.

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
- **Auto-Build / Loadout stock detection on Descendant subs**: Storage cabinets with decorative lights (e.g. `descendantbasicstorage*` / `descendantmedcabinet` on DAV Knuckleduster) were treated as non-storage because of their `LightComponent`, so items inside were ignored while loose floor items still counted. Fixture cabinets with lights are allowed again; handheld lights that hold batteries (flashlights, etc.) stay excluded. Covered by `autobuild.lit_cabinet_storage_detection` and `loadout.lit_cabinet_source` (skip when Home & Harbor is not installed).

Thanks [Logic530](https://github.com/Logic530) for the report!

## [0.3.4] - 2026-12-13

### Fixed
- **Dedicated server mod hash mismatch**: Release/Workshop packaging now normalizes `filelist.xml` / `PluginInfo.xml` with the same .NET `XDocument.Save` path Barotrauma clients use on install (via `Tools/ContentPackageStamp`, including `gameversion` + `expectedhash`). Fixes SteamCMD servers disagreeing with clients over case-sensitive XML declaration differences (`UTF-8` vs `utf-8`).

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
- **Auto-Build**: The best builder no longer stays on "Waiting for [bot]" while they are only doing background loadout maintenance or Operate Reactor (Power up) on an already-powered reactor — automatic or manual control. Auto-build interrupts those (the same way it interrupts an idle safe turret) and still waits, without using a weaker bot, when the best builder is on a real order, gear-up, repair, active fuel swap, or other higher-priority work, or is temporarily ineligible within the grace period. Leaving a **manual** reactor for a craft flips **AutoTemp on**, then restores **manual** once the bot reselects the reactor under the same order.
- **Auto-Build**: Recycles spent (`0%`) storage items when Max is set (fuel rods, O₂ / welding-fuel tanks, batteries, etc.), allowing fuel rods with internal payloads like `nucleargunbolt` to deconstruct, and preferring Max culling over Q+ so empties and excess are not blocked by quality upgrades.
- **Auto-Build**: Ranks builders by recipe skill so a low-skill gunner does not craft items like fuel rods ahead of a better engineer; waits while the best bot is busy or temporarily ineligible (configurable grace).
- **Auto-Build**: Prefers fabricator recycle recipes (spent fuel rods, empty welding-fuel tanks, ammo boxes, etc.) when their ingredients are available instead of crafting from scratch.

Thanks [lucasmitrak](https://steamcommunity.com/id/lucasmitrak) for the reports!

## [0.3.0] - 2026-12-09

### Added
- **Loot**: Tag individual off-sub items (loose, or inside open containers/corpse inventories) via **Shift + Middle Click** → **Loot this**, assign bots as **Looters** from Extended Commands, and have them multi-trip gather tagged loot into bags/pockets/hands, drop it on the sub floor, and stay on standby. Includes crew-list badge, inventory-slot mark icon, floating world indicators, configurable **Loot Range**, and mutual exclusion with Away Team / Loot Corpses. Whole containers and corpses are not taggable.
- **Mod Settings section headers**: Localized section headers for **Loot**, **Loot Corpses**, **Diving Scooter Safety**, and **Auto-Deconstruct** in **Settings → Mod Settings → ImprovedBots**.
- **Release Build Provenance Attestations**: Added `actions/attest-build-provenance` to `.github/workflows/release.yml` to cryptographically attest release archives and compiled `.dll` binaries from `cuisinart0/improved-bots`.

### Changed
- **Auto-Deconstruct Empty Ammo Boxes**: Now only sweeps and marks eligible empty turret ammo boxes for deconstruction (`Item.DeconstructItems`) without assigning bots directly, leaving them for bots with the vanilla **Deconstruct Items** (`deconstructitems`) order to handle.
- **Auto-Deconstruct Delivery Crates**: Now also marks store-delivered crates (`CampaignMode.InteractionType.Cargo`) for deconstruction even when they still contain items (while leaving regular non-empty storage crates and cargo mission crates untouched).

## [0.2.4] - 2026-12-07

### Changed
- **Auto-Deconstruct Delivery Crates**: Now only auto-marks eligible empty delivery crates for deconstruction (`Item.DeconstructItems`), leaving them for bots with the vanilla **Deconstruct Items** (`deconstructitems`) order to handle.
- Minor dialog changes & changes to steam page

## [0.2.3] - 2026-12-06

### Added
- **Auto-Deconstruct Empty Ammo Boxes & Delivery Crates**: Two independent Mod Settings checkboxes (**Auto-Deconstruct Empty Ammo Boxes** and **Auto-Deconstruct Delivery Crates**) that let idle bots automatically move empty turret ammo boxes and empty item delivery crates to an available Deconstructor and break them down, while leaving cargo mission crates and non-empty crates untouched.

### Changed
- **Diving Scooter Safety**: Lowered the minimum **Bot Scooter Min Distance** slider bound from `10 m` to `1 m` (in `1 m` steps), keeping `10 m` as the default.

## [0.2.2] - 2026-12-06

### Added
- **Loot Corpses — Grab Diving Scooter**: Optional Mod Setting (enabled by default) allowing looting bots without a scooter to borrow an available charged diving scooter before swimming out and return it to its original container or spot when done.
- **Diving Scooter Safety**: Independent Mod Settings (**Restrict Bot Scooters Near Sub** toggle + **Bot Scooter Min Distance** `10–100 m` slider, default `10 m`) preventing bots from using diving scooters near the submarine hull.

### Fixed
- Improved Loot Corpses handling of large corpses resting on or clipped into the submarine (limb-aware interaction reach, open-water limb approach, and 3-stage hull clearance routing around bow/stern).
- Bots returning from looting now stow their diving suit in the nearest safe locker (including drained airlock lockers) before stepping into the nearest dry room to drop loot, avoiding unnecessary cross-sub detours.
- Fixed PowerShell parameter splatting in `mise run game:tests` and added compact one-line per-test output.

## [0.2.1] - 2026-12-06

### Changed
- Multiplayer bot management (editing/assigning Loadouts, editing Auto-build config/presets, and changing the Corpse Loot Range mod setting) now requires Barotrauma's **Manage Bot Talents** permission or server owner. Live bot orders (**Gear up** and **Loot corpses**) remain usable by any alive crew member.
- Added localized permission tooltips across all 13 official Barotrauma languages and updated multiplayer documentation.

## [0.2.0] - 2026-12-06

### Added
- **Loot Corpses** order in the Extended Command Menu (under *Looting* / *Loot*) allowing bots to automatically search dead human corpses and monsters for valuable items and move them into tagged containers or drop-off storage.
- Steam Workshop preview thumbnail (`docs/images/workshop-preview.png`) and formatted Steam Workshop description (`docs/steam-workshop-description.bbcode`).

### Changed
- Updated repository and author links to `cuisinart0/improved-bots` and added a direct GitHub repository link in Workshop and README documentation.
- Updated `publish-workshop` workflow to automatically deploy the Steam Workshop preview image and BBCode description on release.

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
