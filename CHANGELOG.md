# Changelog

All notable changes to **ImprovedBots** will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [0.6.0] - 2027-01-01

### Fixed
- **Multiplayer HUD editor buttons**: Bot Loadouts and Auto-Build HUD icons stay next to the Crew List, Command, and Tab Menu buttons on connected clients.
- **Multiplayer**: Fixed an issue where the plugin would fail to load in multiplayer servers.
- **Multiplayer Loot mission badge**: Connected clients now see the glowing Loot mission badge while a crewmate is actively gathering tagged loot.
- **Multiplayer bot orders**: Gear Up, Gather Resources, Loot Corpses, Loot assignment, Auto-Build cancel, and loot tagging now require the same hear range and friendly-crew checks the command menu already uses. Gear Up and Auto-Build cancel still work after those features are turned off for the next round.
- **Multiplayer disconnect cleanup**: Leaving a server, including timeouts and kicks, now clears ImprovedBots session state and reloads local presets.
- **Away Team settings in multiplayer**: Away Team Mod Settings rows stay hidden after hosting or joining a multiplayer session.
- **Auto-Build grace setting**: The Best Bot Ineligibility Grace Period slider is greyed out while Auto-Build is turned off.
- **Multiplayer outside-mission sync**: Connected clients now receive outside-phase and carried-item protection for Loot, Gather Resources, and Loot Corpses, including after joining mid-mission.
- **Multiplayer preset sync limits**: Loadout and Auto-Build edits and join snapshots are rejected when they exceed the shared payload or registry size caps.
- **Away Team in multiplayer**: Away Team Harmony patches stay uninstalled for the whole multiplayer session.
- **Multiplayer campaign saves**: Connected clients no longer write Loadout, Auto-Build, or Away Team campaign save data locally.

### Added
- **Auto-Refill Reactor**: Added an **Auto-Refill Reactor** checkbox under **Reactor** in Mod Settings (off by default). When enabled, idle bots automatically fetch a spare fuel rod, remove any spent rods, and refill powered-on reactors that are empty or critically low on fuel—even when no bot is assigned to operate the reactor.
- **Ore Contents on Mineral Scanner Hover**: Hovering over an ore marker on either a ship sonar or handheld sonar while the Mineral Scanner is active now also lists the minerals it deconstructs into (with amounts when more than one is produced). Toggleable under **Gather Resources** in Mod Settings via **Show Ore Contents on Mineral Scanner** (enabled by default).

## [0.5.0] - 2026-12-29

### Added
- **Auto-Deconstruct Filters (Empty Ammo Boxes & Delivery Crates)**: Added **Empty Ammo Box Filter** and **Delivery Crate Filter** buttons under **Auto-Deconstruct** in Mod Settings (using the shared filter dialog with **Allow all** / **Exclude all** controls) to exclude specific item types from auto-deconstruction. Sarissa items are excluded by default.
- **Auto-Build Ingredient Filtering**: Click the item name on any Auto-Build entry with multi-choice ingredients (such as ammo box recycling, fuel rods, or copper/tin substitutes) to choose which input items bots may use. The dialog groups slots cleanly, provides per-slot **Allow all** / **Exclude all** buttons, disables **Apply** when a slot is empty, excludes Sarissa items by default on newly added entries, persists with the campaign and presets, syncs in multiplayer, keeps excluded items out of fabricator inputs during crafting, and allows Auto-Deconstruct to break down excluded spent (0%) items normally.

## [0.4.10] - 2026-12-29

### Fixed
- **Auto-Build Ingredient Matching, Quality Buff Retries & Unreachable Fabricator Backoff**: Auto-build now matches the most restrictive recipe requirements first so broad ingredient slots do not consume items needed by narrower slots (for example, using a unique material where a flexible slot could accept an alternative). Saved fabrication-quality bonuses on specific item types and tags now properly reset quality-upgrade retry cooldowns when they change. Bots also now mark a fabricator as temporarily unreachable if pathfinding fails while clearing its output or moving to start a craft, preventing repeated retry loops.
- **Auto-Build Waiting for Best Builder While Looting**: When the best builder for an Auto-build entry is temporarily out looting, Auto-build now keeps them in mind and waits instead of immediately falling back to a lower-skill crewmate.
- **Auto-Build Enemy Alert Collector & Reactor Handoff**: Bots are no longer assigned to collect finished Auto-build items while enemies are aboard the submarine. Leaving a manually controlled reactor for Auto-build also now waits until the bot actually starts the Auto-build task, avoiding unnecessary switches to automatic reactor control when a higher-priority task or enemy alert keeps the bot at its station.
- **Auto-Build Multiplayer Crew Badge, Cancellation & Crew Sync**: In multiplayer, crewmates now see the Auto-build crew-list badge on bots that are actively crafting or deconstructing and can click it to cancel the bot's task (using the same bot-order permission rules as Gear Up). Auto-build also syncs loaded campaign settings to connected clients immediately on load, and servers now exclude fired or non-crew bots from Auto-build eligibility.
- **Auto-Build & Auto-Deconstruct Empty Ammo Box Conflict**: When empty ammo box auto-deconstruction is enabled, items reserved by an active Auto-build task and empty ammo boxes needed to refill an Auto-build entry below its minimum count are no longer marked for deconstruction, so bots can recycle them instead of breaking them down. Once the entry is fully stocked, unreserved empty boxes can still be auto-deconstructed.
- **Auto-Build Doorway & Room Boundary Pickup Loop**: Fixed bots repeatedly walking in place when picking up crafting ingredients or excess items to deconstruct that were already within direct reach through an open doorway or across a room boundary.
- **Auto-Build Storage in Hazardous Rooms & Output Collection**: When the first preferred storage container for a newly crafted item is in a flooded, burning, enemy-occupied, or disallowed room, bots now skip it and store the item in the next safe container instead of dropping it on the floor. Bots also no longer remotely drop or teleport finished items out of a fabricator when the fabricator is unreachable or in a hazardous room; they detach cleanly so another crewmate can collect the item later.
- **Auto-Build Device & Ordnance Container Exclusions**: Auto-build now excludes powered devices and ordnance (such as underwater scooters, railgun shells, depth-charge shells, depth-charge loaders, and radio or interface devices) when counting stock, pulling crafting ingredients, deconstructing excess items, or storing newly crafted items—matching the same rules used by Bot Loadouts.
- **Auto-Build Multi-Output Quality Upgrade Cleanup**: When a quality-upgrade craft produces multiple items at once and fails to beat the existing item's quality, bots now clear all remaining items in the batch (deconstructing or dropping them) instead of leaving extra outputs behind, while counting the failed attempt only once. Successful multi-item quality upgrades also reset storage container selection between items so each item is placed cleanly.
- **Auto-Build Power-Loss Yield Distance Check**: Bots waiting for a fabricator now track power loss regardless of standing distance and use normal interaction reach while waiting, so they properly step away after 10 seconds without power instead of remaining stuck at an unpowered fabricator. They also detach cleanly if the fabricator becomes unreachable while waiting.
- **Auto-Build Multiple Recipe Variant Isolation**: When you track both a default entry and a specific recipe variant for the same item, each row now keeps its own live status, waiting timer, and job ownership instead of swapping statuses or letting a suspended variant cancel the default build job.
- **Auto-Build Mid-Fabrication Interruption Handoff**: When a bot waiting for a fabricator to finish (or heading to collect its finished output) is interrupted by a player order, combat, Away Team duty, or another higher-priority task, it now hands off the job so a free crewmate collects and stores the finished item and frees the fabricator instead of keeping it locked until the original bot becomes free. If the interrupted bot is already carrying the finished item, it keeps ownership so another bot is not sent to take it from its inventory.
- **Auto-Build Multi-Fabricator Ingredient & Reachability Handling**: When a submarine has multiple fabricators and one is busy, locked, reserved, or selected by a player, Auto-build now selects a free fabricator for crafting and skips locked or busy fabricator input slots instead of pulling trapped ingredients from them (items in normal linked cabinets remain usable). Builder eligibility also checks all free candidate fabricators so an unreachable fabricator no longer blocks crafting when another is reachable.
- **Auto-Build Two-Handed Weapon Slinging & Multi-Trip Ingredient Gathering**: When freeing their hands during Auto-build tasks, bots now sling two-handed weapons (such as shotguns or assault rifles) onto an empty back slot instead of dropping them or getting stuck when the weapon is protected by a loadout. Bots with full pockets also no longer drop one carried crafting ingredient to pick up another, and instead deliver what they are carrying across multiple trips.
- **Auto-Build Linked Deconstructor Output Usage**: When a fabricator is linked to a deconstructor, Auto-build now treats the deconstructor's output slots (instead of its input slots) as linked ingredients, preventing start-and-cancel loops on items waiting to be deconstructed and skipping unnecessary hauling from the output slots.
- **Auto-Build Excess Deconstruction Tracking & Cancellation**: Excess deconstruction jobs now correctly report **Deconstructing** while in progress, prevent a second bot from being dispatched to over-deconstruct below the maximum count, and cancel cleanly when you suspend an entry, clear its maximum count, or raise its maximum count—without falsely cancelling a job after the bot has already picked up the item or while recycling a spent item.

## [0.4.9] - 2026-12-29

### Fixed
- **Two-Handed Weapon Protection Across Looting, Mining, and Scooters**: Bots now keep equipped two-handed weapons instead of dropping them when looting, gathering resources, grabbing underwater scooters, or picking up tools and equipment—even without an assigned loadout. When their back slot is empty, bots safely sling the weapon onto their back before freeing their hands; when their back slot is already occupied, they avoid grabbing bulky two-handed scooters or dropping the weapon to make room.

## [0.4.8] - 2026-12-28

### Changed
- **Gear Up Mission Badge Icon**: Switched the Gear Up crew-list mission badge from the shared pickaxe/ore icon to its own tactical vest icon.

### Fixed
- **Loadout Multi-Slot Wearable Equipping**: Equipping a wearable that also occupies a hand slot (such as a clown exosuit) now checks and clears the required hand slot first and equips the item into all required slots at once, instead of only partially equipping it while a hand is occupied.
- **Loadout Reassignment Immediately After Empty Loadout**: Reassigning a non-empty loadout right after switching a bot to an empty loadout now keeps **Gear up** active and properly resumes fetching items instead of discarding the task.
- **Gear Up Tooltip Accuracy for Carried Wearables**: Hovering **Gear up** no longer lists wearable items that a bot is already carrying in its pockets as items it needs to pick up, and no longer double-counts a single carried wearable toward both a wearable slot and a general item entry.
- **Bot Loadouts Item Picker Count Preservation**: Re-selecting an item that is already in a loadout from the **Bot Loadouts** item picker now keeps its existing count instead of resetting it to 1.
- **Loadout Nested Container Tracking**: Moving items directly into or out of a bot's carried toolbelt or backpack now immediately updates which items the bot treats as protected by its assigned loadout.
- **Loadout Busy-Bot Reservations & Player Takeover**: Prevented bots working on higher-priority orders from reserving loadout items they cannot immediately pick up, and cleared active **Gear up** tasks and reservations right away when a player takes control of a bot or when the bot leaves allowed submarines.
- **Loadout Container Filtering**: Allowed portable toolboxes as valid loadout pickup sources, while excluding powered devices and ordnance such as underwater scooters, radios/headsets, sonar beacons, railgun shells, and depth-charge shells.
- **Loadout Contained Items Lost on Upgrade or Swap**: Preserved items stored inside a swapped-out item (such as loaded magazines, fuel tanks, or toolbelt contents) by moving them into the replacement item, pockets, or other carried containers before returning or dropping the old item. Restored the old wearable item if equipping the replacement fails.
- **Loadout Battery & Oxygen Tank Upgrade Loop**: Required replacement battery cells and oxygen tanks during upgrades to meet the same minimum charge threshold (at least 50% or the configured depleted threshold) as depleted swaps, preventing bots from swapping a full item for a drained higher-quality one and looping back and forth.
- **Loadout Unreachable Upgrade & Swap Loop**: Stopped bots from repeatedly scheduling upgrades or depleted-item swaps that are currently on cooldown after failing to reach them, preventing infinite retry loops and stuck **Gear up** orders.
- **Two-Handed Loadout Weapon Stowing**: Allowed idle bots to stow held two-handed loadout weapons (and other stowable loadout items) into an empty back slot or pocket instead of leaving them stuck in hand, and stowed eligible held loadout weapons into the back slot before picking up another item instead of dropping them on the floor.
- **Two-Handed Loadout Gear-Up Stall**: Fixed bots stalling in front of cabinets (such as armories) when gearing up a two-handed weapon like an assault rifle by honoring proper interaction reach, clearing non-loadout items from the back slot when no backpack is assigned, and respecting failure cooldowns during an active **Gear up** pass so failed pickups finish cleanly instead of retrying forever.
- **Loadout Fallback to Reachable Lower-Quality Items**: When the best available copy of a loadout item is unreachable (for example, behind a locked door), bots now skip that specific unreachable item temporarily and fall back to a reachable lower-quality copy instead of giving up on the item type entirely.
- **Loadout Hand Protection for Active Orders & Two-Handed Weapons**: Bots no longer drop held tools needed for an active order (such as a welding tool while fixing leaks) when trying to equip a loadout item into their hands, and when equipping a two-handed item is blocked by either hand they now leave both hands untouched instead of dropping the other hand's item.
- **Loadout Fresh Item Detection on Gear Up**: Issuing **Gear up** now refreshes the submarine item list immediately so newly placed items are found right away instead of briefly being treated as missing, and moving an existing item out of another character's inventory (or refilling it / taking it out of a machine) into storage now wakes waiting bots to pick it up.
- **Loadout Diving Gear Protection**: Wearing non-diving outer armor (such as body armor) in a loadout no longer causes bots to keep emergency diving masks on indoors, and custom bot tasks (such as looting or mining) now respect assigned diving suits instead of taking them off.
- **Loadout Multiplayer Gear Up & Editor Fixes**: Synced active **Gear up** status to multiplayer clients so the crew-list mission badge appears and can be cancelled by clients, stopped assignment-only sync updates from wiping unsaved edits in the **Bot Loadouts** editor, and prevented deleting the last remaining loadout.
- **Loadout Two-Handed Conflicts & Multi-Order Tool Protection**: Improved conflict detection so non-weapon bulky items (such as duplicate fire extinguishers or toolbelts) are properly limited, stopped musical instruments like the guitar from being falsely flagged as backpack weapon conflicts, and protected tools needed by all assigned orders (not just the currently active one) from being dropped to make inventory space.

## [0.4.7] - 2026-12-28

### Fixed
- **Auto-Build Busy Machine Status & Multi-Bot Access**: Distinguished busy/occupied machines (**Fabricator busy**, **Deconstructor busy**) from missing machines (**No fabricator**, **No deconstructor**), checked fabricator reachability across all eligible crew bots instead of just one, and cleared full fabricator output slots onto the floor when needed.

## [0.4.6] - 2026-12-28

### Added
- **Loadout Conflict Status & Exclusion**: Added a **Status** column to the Bot Loadouts item grid that highlights two-handed weapon conflicts in red (either multiple two-handed weapons or a two-handed weapon alongside a Backpack / Toolbelt slot) and excludes conflicting two-handed weapons from the bot's active loadout.

### Fixed
- **Bot Loadouts Menu Icon Flicker**: Fixed icons flickering when pressing buttons in the Bot Loadouts editor by updating layout synchronously on rebuilds, adjusting item counts in place for `-`/`+` buttons, and keeping icon colors consistent across hover, press, and selected states.
- **Loadout Non-Pocketable & Two-Handed Weapons**: Fixed bots failing to pick up non-pocketable loadout items (such as assault rifles) and dropping existing rifles during upgrades or backpack equips by placing them into the back slot (when no backpack is configured) or hands, pausing briefly after failed transfers, and moving displaced loadout weapons to hands.

## [0.4.5] - 2026-12-28

### Fixed
- **Mod Settings Hotkey Capture**: Fixed hotkey rebinding immediately capturing already-held or stuck keys (such as Left Alt after Alt+Tab) by waiting for a fresh key press and allowing click-away cancellation even while a key is held.

## [0.4.4] - 2026-12-28

### Fixed
- **Auto-Build Railgun Canister & Turret Loader Storage**: Prevented Auto-Build from storing crafted items inside disallowed containers such as turret loaders, freed hands when picking up two-handed items like railgun canister shells, and preserved proper item reach distance so bots do not stall in front of railgun loaders or floor items.

## [0.4.3] - 2026-12-28

### Added
- **Auto-Build Per-Order Suspend**: Added a far-right **Suspend** column in the Auto-Build editor that marks an entry grey **Suspended**, cancels active pre-fabrication jobs, and saves across campaign saves, presets, and multiplayer sync.
- **Configurable Menu Hotkeys**: Added client-local Mod Settings keybinds to toggle the **Auto-Build** (default `F7`) and **Bot Loadouts** (default `F8`) windows in-game, with dynamic HUD button tooltips and click-to-rebind / `X`-to-unbind controls.

## [0.4.2] - 2026-12-27

### Changed
- **Auto-Build Mission Badge Icon**: Switched the Auto-Build crew-list mission badge from the shared pickaxe/ore icon to its own wrench-on-a-gear icon.
- **Generic Auto-Build Recycle Support**: Generalized recycling detection and empty-shell retrieval so all vanilla and modded recycle/refill recipes (welding fuel tanks, incendium tanks, gun magazines including depleted-fuel variants, ammo crates, fuel rods, etc.) work automatically, including pulling empty shells from unowned onboard tools, weapons, turret loaders, and reactors.

## [0.4.1] - 2026-12-27

### Fixed
- **Auto-Build Ammo Crate & Spent Shell Recycling**: Fixed empty ammo boxes in turret loaders and depleted fuel rods in reactors not being pulled for recycling, and updated the Auto-Build item picker so adding a default item automatically prefers recycling recipes rather than locking in the from-scratch recipe.

## [0.4.0] - 2026-12-27

### Added
- **Sonar Plant Scanner**: Displays harvestable wild plants in green on sonar whenever the Mineral Scanner upgrade is active (toggleable via **Show Plants on Mineral Scanner** in Mod Settings).
- **Away Team**: Singleplayer Away Team feature for assigning crew bots to accompany the player on away missions.
- **Repair Safety**: Configurable setting that blocks bots from attempting risky repairs when a single failure would incapacitate or kill them (credit to DonMcDerm).
- **Mod Settings Master Toggles**: Enable/disable toggles in Mod Settings for all features.
- **Auto-Build Recipe Variants**: Support for selecting and pinning specific fabrication recipe variants (credit to DonMcDerm).
- **Unified Crew-List Mission Badges & Bot Speech Pacing**: Mission badge indicating active bot tasks, with click-to-cancel, plus bot speech pacing to reduce chat spam (credit to DonMcDerm).
- **Open-Water Navigation**: Pathfinding and obstacle avoidance when outside the submarine (credit to DonMcDerm).
- **Gather Resources**: Order bots to gather nearby ores and plants within a configurable radius (credit to DonMcDerm).

### Changed
- **Auto-Build Pinned Bot Exclusivity**: Per-item pinned bots in Auto-Build are now strictly exclusive for crafting or quality-replacing that item and never fall back to another bot while that crew member is in the crew (even when busy, off-sub, looting, stunned, or player-controlled).
- **Loot Corpses Mission Badge Icon**: Switched the Loot Corpses crew-list mission badge from the shared pickaxe/ore icon to its own skull icon.
- **HUD Editor Buttons**: Moved the **Bot Loadouts** and **Auto-Build** editor dialog buttons out of the radial command menu to top-left HUD icon buttons (next to the Crew List / Command / Tab Menu buttons), leaving only per-bot assignments and **Gear up** in the radial menu.

### Removed
- Removed the debug-only **Say Hello** command from the Extended Commands menu.
- Removed mission diagnostic file logging from mission objectives, repair safety, and UI badges.

### Fixed
- **Auto-Build Reactor & Turret Preemption**: Fixed Auto-Build failing to preempt engineers on Operate Reactor (or gunners on idle turrets) when lower-priority background tasks (such as cleanup or minor wear) or multi-slot orders were present.
- **Auto-Build Editor Flickering**: Updated live counts, tooltips, status text, and row controls (steppers, tickboxes, bot dropdown) in place on status refreshes and button clicks instead of rebuilding all rows, headers, and presets dropdown, and preserved scroll position on structural edits.
- **Crew-List Mission Badge Recall & Returning Indicator**: Fixed clicking or right-clicking the crew-list mission badge failing to recall bots (including while paused), and updated Mine Resources and Loot Corpses badges to show an amber/gold **"Returning to the sub."** state once the bot is returning.
- **Performance Audit**: Eliminated redundant per-frame and per-update world and inventory scans and tightened navigation path recalculation caps across Open-Water Navigation, Mine Resources, Away Team, Repair Safety, Loot, Loot Corpses, Loadouts, Auto-Build, HUD editor buttons, and Crew-List Mission Badges.

## [0.3.7] - 2026-12-19

### Fixed
- **Frame-rate and AI responsiveness**: Reduced background memory churn and redundant inventory, docking, oxygen, and recipe lookups across Loadouts, Auto-Build, turret threat checks, Auto-Deconstruct, and Loot scanning.

## [0.3.6] - 2026-12-19

### Fixed
- **Performance on item-heavy submarines and outposts**: Eliminated several repeated scans causing performance issues.
- **Auto-Build teardown crash**: Prevented a crash when bots are removed during round teardown or when returning to the main menu.

## [0.3.5] - 2026-12-13

### Fixed
- **Auto-Build / Loadout stock detection on Descendant subs**: Storage cabinets with decorative lights were ignored.

Thanks [Logic530](https://github.com/Logic530) for the report!

## [0.3.4] - 2026-12-13

### Fixed
- **Dedicated server mod hash mismatch**: Release and Workshop packaging now normalizes mod XML file headers so SteamCMD servers no longer disagree with clients over case-sensitive XML declarations.

## [0.3.3] - 2026-12-13

### Added
- **Auto-Build per-item Bot column**: Each list entry can use **Auto** (best builder) or pin a specific crew bot for that item's Build / quality-upgrade jobs.

### Changed
- **Auto-Build item picker**: Restricted selection to craftable (buildable) items, excluding non-craftable or deconstruct-only items (such as Alien Pistol or Banana).

### Fixed
- **Auto-Build UI**: Fixed misaligned column headers, uneven column spacing, oversized checkbox bounds, and vertically stretched inline buttons in the Auto-Build editor window.

## [0.3.2] - 2026-12-12

### Added
- **Auto-Build Best Bot Ineligibility Grace Period**: Configurable Mod Setting (default **60 s**, `0–300 s`) to wait before falling back when the best builder is temporarily ineligible (stunned, left the sub, etc.).

### Fixed
- **Auto-Build**: The best builder no longer stays on "Waiting for [bot]" while they are only doing background loadout maintenance or Operate Reactor (Power up) on an already-powered reactor.
- **Auto-Build**: Recycles spent storage items when Max is set (fuel rods, oxygen and welding-fuel tanks, batteries, etc.).
- **Auto-Build**: Ranks builders by recipe skill so a low-skill gunner does not craft items like fuel rods ahead of a better engineer; waits while the best bot is busy or temporarily ineligible (configurable grace).
- **Auto-Build**: Prefers fabricator recycle recipes (spent fuel rods, empty welding-fuel tanks, ammo boxes, etc.) when their ingredients are available instead of crafting from scratch.

Thanks [lucasmitrak](https://steamcommunity.com/id/lucasmitrak) for the reports!

## [0.3.0] - 2026-12-09

### Added
- **Loot**: Tag individual off-sub items (loose, or inside open containers and corpse inventories) via **Shift + Middle Click** → **Loot this**, assign bots as **Looters** from Extended Commands, and have them make multiple trips to gather tagged loot into bags, pockets, and hands, drop it on the sub floor, and stay on standby. Includes crew-list badge, inventory-slot mark icon, floating world indicators, configurable **Loot Range**, and mutual exclusion with Away Team and Loot Corpses. Whole containers and corpses are not taggable.
- **Mod Settings section headers**: Localized section headers for **Loot**, **Loot Corpses**, **Diving Scooter Safety**, and **Auto-Deconstruct** in **Settings → Mod Settings → ImprovedBots**.
- **Release Build Provenance Attestations**: Added GitHub build provenance attestations to release packages.

### Changed
- **Auto-Deconstruct Empty Ammo Boxes**: Now only sweeps and marks eligible empty turret ammo boxes for deconstruction without assigning bots directly, leaving them for bots with the vanilla deconstruct order to handle.
- **Auto-Deconstruct Delivery Crates**: Now also marks store-delivered crates for deconstruction even when they still contain items (while leaving regular non-empty storage crates and cargo mission crates untouched).

## [0.2.4] - 2026-12-07

### Changed
- Minor dialog changes and updates to the Steam Workshop page.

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
- Improved Loot Corpses handling of large corpses resting on or clipped into the submarine (proper reach checks, open-water approach, and hull-clearance routing around bow and stern).
- Bots returning from looting now stow their diving suit in the nearest safe locker (including drained airlock lockers) before stepping into the nearest dry room to drop loot, avoiding unnecessary cross-sub detours.
- Improved automated in-game test runner reliability and compact one-line per-test output.

## [0.2.1] - 2026-12-06

### Changed
- Multiplayer bot management now requires Barotrauma's **Manage Bot Talents** permission or server owner.
- Added localized permission tooltips across all 13 official Barotrauma languages and updated multiplayer documentation.

## [0.2.0] - 2026-12-06

### Added
- **Loot Corpses** order in the Extended Command Menu (under *Looting* / *Loot*) allowing bots to automatically search dead human corpses and monsters for valuable items and move them into tagged containers or drop-off storage.

## [0.1.0] - 2026-12-06

### Added
- **Extended Command Menu**: Radial command wheel for issuing custom AI orders without cluttering Barotrauma's built-in order list.
- **Bot Loadouts & Gear Up**: Per-bot loadout presets, automatic gear-up behavior, and persistent crew loadout management across rounds and campaigns.
- **Auto-Build, Quality Builders & Deconstruction**: Smart crafting queue automation, skill-aware quality item crafting, and automated deconstruction orders.
- **Localization**: Localized text resource translations across all 13 official Barotrauma languages.
- **Build & Release Tooling**: Automated task runner, automated GitHub Releases, and Steam Workshop publishing pipeline.

[Unreleased]: https://github.com/cuisinart0/improved-bots/compare/0.6.0...HEAD
[0.6.0]: https://github.com/cuisinart0/improved-bots/compare/0.5.0...0.6.0
[0.5.0]: https://github.com/cuisinart0/improved-bots/compare/0.4.10...0.5.0
[0.4.10]: https://github.com/cuisinart0/improved-bots/compare/0.4.9...0.4.10
[0.4.9]: https://github.com/cuisinart0/improved-bots/compare/0.4.8...0.4.9
[0.4.8]: https://github.com/cuisinart0/improved-bots/compare/0.4.7...0.4.8
[0.4.7]: https://github.com/cuisinart0/improved-bots/compare/0.4.6...0.4.7
[0.4.6]: https://github.com/cuisinart0/improved-bots/compare/0.4.5...0.4.6
[0.4.5]: https://github.com/cuisinart0/improved-bots/compare/0.4.4...0.4.5
[0.4.4]: https://github.com/cuisinart0/improved-bots/compare/0.4.3...0.4.4
[0.4.3]: https://github.com/cuisinart0/improved-bots/compare/0.4.2...0.4.3
[0.4.2]: https://github.com/cuisinart0/improved-bots/compare/0.4.1...0.4.2
[0.4.1]: https://github.com/cuisinart0/improved-bots/compare/0.4.0...0.4.1
[0.4.0]: https://github.com/cuisinart0/improved-bots/compare/0.3.7...0.4.0
[0.3.7]: https://github.com/cuisinart0/improved-bots/compare/0.3.6...0.3.7
[0.3.6]: https://github.com/cuisinart0/improved-bots/compare/0.3.5...0.3.6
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
