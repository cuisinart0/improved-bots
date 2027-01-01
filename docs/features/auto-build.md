# Auto-build (`auto-build`)

Status: **Designed** — Edge cases and architecture settled in a design review on 2026-12-01; ready for implementation.

**Auto-build** lets bots automatically maintain target stock levels of craftable and deconstructable items aboard the submarine. All bots share a single sub-wide auto-build list opened from the extended radial command menu (see [command-menu.md](command-menu.md)), evaluated periodically via the shared [Update Scheduler](scheduler.md) and `ItemIndex`.

## Overview

- A single **sub-wide active list** is shared across the crew. Users can also save, load, and delete **global named presets** (templates reusable across campaigns), following the same storage split as [Bot Loadouts](loadout.md).
- Each entry specifies an exact **`ItemPrefab`**, an optional **minimum count** (build when short), an optional **maximum count** (deconstruct excess in storage), an **"Include equipped"** toggle (count crew inventories toward minimum), a **"Replace lower quality"** toggle (re-roll storage items when a bot can beat their quality), and a per-item **Bot** choice (**Auto** or a pinned crew bot).
- Entries are ordered **top-to-bottom by priority**, so higher entries get materials and fabricator time first.
- A **global Enabled/Paused toggle** and a **global quality-upgrade probability threshold** (default **50%**) live in the Auto-build window.
- When an item needs building, the assigned builder (Auto = best on-sub bot, or the row's pinned bot) crafts it on an onboard fabricator and moves the result to storage. Building is **very low priority**. It can interrupt **background loadout maintenance** and a bot manning an **idle turret** when no threats are nearby. It still yields to gear-up, player orders, repairs, leaks, fires, combat, and emergencies.
- When storage exceeds an item's maximum (or a quality-upgrade attempt rolls `<= old quality`), the best on-sub deconstructor bot moves the excess/failed item to an onboard deconstructor.

## Decisions

| Topic | Decision |
| --- | --- |
| Multiplayer | **Server-authoritative**, matching Loadout. Clients with `ClientPermissions.ManageBotTalents` (or server owner) can edit the active list, global settings, and presets; the server validates, persists, and syncs list, presets, and active job status to all clients. Canceling a bot job requires hear range and a friendly crew bot. On disconnect, including kicks and timeouts, clients close the modal, clear server session state, and reload local presets from disk. Inbound edits and outbound snapshots are capped at 128 KB of XML, 256 active entries, and 64 presets; overflowing edits are rejected and oversized snapshots are not sent. Multiplayer clients skip local campaign load/save of the active list. |
| Storage | **Campaign-saved active list + global presets.** Global named presets live in an XML file in the mod data folder. The active list, global Enabled/Paused state, and quality threshold persist with the campaign/save (`PluginCampaignSaveDelegate` / `PluginCampaignLoadDelegate`). Fresh campaigns start with an empty active list (users can load any preset in one click). |
| Matching | **Exact prefab only** (no "or equivalent" tag matching), avoiding ambiguity between ammo variants and excess deconstruction. |
| Item picker | Allows only pickable **craftable** prefabs (excluding non-craftable / deconstruct-only items, hidden items, and ID cards). When `Max` is enabled, UI and model enforce `Max >= Min`. |
| Available count (Min) | Counts **usable (`ConditionPercentage > 0`)** items aboard allowed sub(s) in storage containers (including fixture cabinets with decorative lights, e.g. Home & Harbor Descendant lockers), racks/holders, chargers/refillers, and loose on the sub floor (matching Loadout's allowed sources). **Excludes** 0% / broken items, items loaded inside tools/turrets/devices/handheld lights, items inside fabricator/deconstructor input containers, illegitimate items, and `Item.DeconstructItems`. |
| Include equipped | When enabled on an entry, **all living friendly crew (bots + players) anywhere in the level** (including outside the sub or in an outpost, plus their backpacks/toolbelts/loaded tools) count toward **Min** only. Dead crew do not count. |
| Max quantity (Deconstruct) | Counts **usable (`> 0%`) items in sub storage only** (never equipped) for the excess check. When `Max` is set, also **recycles spent (`0%`) storage items** of that prefab first (fuel rods, O₂ / welding-fuel tanks, batteries, etc.), then deconstructs usable excess above Max (lowest quality, then lowest condition). Skips reserved items and refuses to deconstruct containers that would destroy **recoverable** contained loot (`RemoveContainedItemsOnDeconstruct`); internal hidden payloads (e.g. fuel rod `nucleargunbolt`) do not block. Q+ never targets 0% items. |
| Recipes | **Direct ingredients only** (no recursive intermediate crafting; users can add intermediates like Steel Bar to the list). Excludes recipes with `RequiredMoney > 0`, `HideForNonTraitors`, or locked `RequiresRecipe` (no eligible crew member unlocked it). **Pinned recipe variants (`RecipeHash != 0`):** non-default variants selected in the Add Item picker (e.g. explicit Recycle/Refill Fuel Rod, `depletedfuel` variants, `cheapitem` talent recipes, wire recolors, or modded alternates) strictly restrict crafting to that recipe. **Unpinned / default entries (`RecipeHash == 0`):** adding an item's default primary entry uses `RecipeHash == 0`, which considers all unlocked recipes and automatically **prefers recycle recipes** (any recipe requiring a spent/damaged input `MaxCondition < 1` — e.g. `0%` fuel rods in a reactor, `0%` ammo boxes in a turret loader, `0%` welding fuel tanks in an unowned tool, `0%` gun magazines in an unowned weapon) whenever their ingredients are available, then faster/cheaper recipes; falls back to from-scratch when recycle inputs are missing. Recycle may consume a spent/near-spent copy of the target prefab (`MaxCondition < 1`); full-condition self-consume stays blocked. |
| Ingredient sourcing | Bots may pull ingredients from accessible storage containers, linked cabinets, loose floor items, and `Deconstructor.OutputContainer` on allowed sub(s), including spent (`0%`) items when a recipe's condition range allows them. Items inside locked inventories (or nested inside locked containers) and input containers of busy, locked, reserved, or player-selected fabricators are never selected as ingredient sources (unlocked items in normal linked cabinets remain usable). **Consuming an ingredient is allowed even if it dips below another entry's Min** (that entry refills itself if raw materials exist), except an item is never consumed to build its own prefab unless the recipe is a recycle craft that explicitly requires a spent/near-spent copy. Preference order: (1) already in the selected free fabricator's input or linked containers, (2) lowest quality, (3) lowest valid condition (respecting `MinCondition`/`MaxCondition`/`UseCondition`), (4) empty of contained items, (5) nearest. Always respects `Item.HasAccess`, `DontTakeItemsUnlessEmergency`, and cross-feature reservations. |
| Ingredient filtering | Entries whose eligible recipe(s) contain multi-choice ingredient slots (`RequiredItem.ItemPrefabs.Count > 1`) store a flat per-entry exclusion list (`ExcludedIngredientIds`). All valid inputs are allowed by default; unchecking an item blocks it from any multi-choice slot on that row while keeping new modded variants allowed by default. Single-prefab slots are never filtered, and at least one allowed option must remain per slot. Saved in campaigns and presets, synced in multiplayer. When exclusions are active, bots stage allowed ingredients into `InputContainer` and drop unreserved excluded items from `InputContainer` before starting fabrication so Barotrauma's sort priority cannot consume them. Editing exclusions cancels pre-fabrication jobs reserving newly excluded items, and `CreateSpentRecycleProtector` stops protecting excluded spent (0%) items from Auto-Deconstruct. |
| Machines | **Onboard player-sub machines only** (`Fabricator`, `MedicalFabricator`, and normal `Deconstructor` with `!DeconstructItemsSimultaneously`, excluding Genetic Research Stations, outpost machines, and wreck machines). Skips broken (`Condition <= 0`), unpowered (before starting), hazardous/enemy hulls, and machines currently active or selected by a player. |
| Making room | If a reserved fabricator's `InputContainer` (or `OutputContainer` when full) lacks space, the bot drops unneeded items on the floor to make room. Never touches a machine currently selected by a player. |
| Waiting & interruption | After loading ingredients and starting fabrication, the bot **waits at the fabricator** until it finishes, then moves the output to storage (or deconstructor). If interrupted by a higher-priority order, combat, emergency, Away Team duty, or turret threat—or killed mid-craft—the fabricator stays running and the interrupted bot is detached (both on `OnDeselected` and via a `ValidateActiveJobs` safety net) as long as the produced output is not already carried by a living character; once complete, the preferred bot (if free) or another available on-sub bot collects and stores the output. |
| Live cancellation | If an item suddenly becomes available/free while under construction so the entry's need is satisfied (or the target old item for a quality replacement disappears), **immediately cancel fabrication** (`CancelFabricating`) and release reservations. |
| Post-build storage | Routed via Barotrauma's **`HumanAIController.FindSuitableContainer`** (respecting `PreferredContainers` — ammo to ammo shelves, meds to med cabinets, tools to tool/steel cabinets — then any accessible container with space), **skipping disallowed containers (`IsDisallowedStorageContainer`, e.g. `turretammosource` turret loaders, diving gear, tools, and crafting machines), containers off allowed subs, and containers in hazardous or enemy-occupied hulls** (adding skipped containers to `_ignoredContainers` and retrying the search). If the output is not yet carried and its source hull is hazardous, enemy-occupied, or unreachable, the bot marks the source unreachable and detaches cleanly without dropping or teleporting the item. Only when all valid storage containers are exhausted and the bot is carrying the item does it drop the item on the floor next to the fabricator so output stays unblocked. |
| Deconstruction flow | **Fire-and-forget** (matching vanilla `AIObjectiveDeconstructItem`): load item into an onboard normal deconstructor (dropping unneeded input items if full) and call `SetActive(true, bot, createNetworkEvent: true)`. Vanilla auto-moves outputs to linked cabinets; unlinked outputs remain available as crafting ingredients or for vanilla cleanup. |
| Quality replacement | Enabled only for items with a `<Quality>` component that are deconstructable. Targets **storage items only** (Loadout then swaps bots to upgraded storage items, returning old items to storage). Triggers when the best on-sub bot has `P(newQ > oldQ) >= GlobalQualityThresholdPercent` (default `50%`). On `newQ > oldQ`: store new item, then deconstruct old item. On `newQ <= oldQ`: deconstruct new item and retry. **Guard:** after **5 consecutive failed rolls** on a target, back off for a cooldown (`120 s`, cleared on skill/talent/list change) to prevent draining all materials. |
| Preferred bot (per item) | Each entry has optional `PreferredBotCharacterId` (`CharacterInfo.GetIdentifierUsingOriginalName()`). **Auto** (`null`) uses best-bot ranking below. A **pinned** bot is strictly exclusive for that prefab's **Build** and **QualityReplace** even if a stronger engineer exists: while that crew member is in the crew, no other bot will craft it — even if the pinned bot is busy, off-sub, actively looting, stunned, or temporarily player-controlled (the row waits as `Waiting for <Bot>`). Missing / fired pins clear to Auto (authority clears stale ids on `CrewManager.RemoveCharacterInfo`). Deconstruct still uses best available deconstructor. Craft AI priority is unchanged for Auto and pinned. |
| Best bot (build, Auto) | Among living Team1 crew bots (including temporarily off-sub / stunned), rank by: (1) highest expected quality / quality distribution, (2) **recipe skill score** (min character skill across the recipe's required skills — e.g. electrical for fuel rods), (3) fabrication output bonus talents (`OnItemFabricatedAmount`), (4) fastest fabrication speed (`GetRequiredTime`), (5) deterministic tie-breaker. **Always wait for the single best bot** — never delegate to a lower-skill bot (e.g. a gunner) while the best bot is genuinely busy or inside the ineligibility grace. **Busy** means a non-preemptable objective above base priority 15 (player orders other than idle-safe Operate Reactor / idle-safe turret, **Gear up**, repairs, leaks, fires, rescue, combat, emergencies), active looting (`LootCoordinator.IsBotActivelyLooting`), Away Team membership, or an Auto-build job already assigned to that bot. Actively looting bots remain in the ranking pool so best-bot waiting and the ineligibility grace period apply instead of falling back to a weaker bot. Background loadout maintenance and Operate Reactor on a powered reactor with no fuel swap (automatic or manual) are **not** busy. If the absolute best becomes temporarily ineligible (stun, left allowed sub, ragdoll, etc.), wait the configurable **Auto-Build Best Bot Ineligibility Grace Period** (Mod Setting, default **60 s**, `0–300 s`) before falling back; permanent loss (death / player / removed) cancels immediately. |
| Best-bot grace setting | Native Mod Settings `FloatSetting` slider (`improvedbots.autobuild.bestbotgrace`, label **Auto-Build Best Bot Ineligibility Grace Period**) under **Settings → Mod Settings → ImprovedBots → Auto-Build**: default `60 s`, range `0–300 s`, step `5 s`, `ServerAuthority`, requires Manage Bot Talents / owner in MP, and is greyed out while the Auto-Build master toggle is off. `0` = immediate fallback. |
| Best bot (deconstruct) | Barotrauma skills do not affect deconstruction output; **talents do**. Rank living on-sub bots by deconstruction output talents (`OnItemDeconstructedMaterial`, `OnItemDeconstructedInventory`, `OnItemDeconstructed`), then `StatTypes.DeconstructorSpeedMultiplier`, then distance/availability. Preferred-bot pins do **not** apply to deconstruct. |
| Priority & interruption | Base priority is **15** (above Idle `~1`; below vanilla repairs, leaks, fires, rescue, player orders, combat, and emergencies). **Background loadout** (`LoadoutObjective.BackgroundPriority` = 20), an **idle safe turret**, and an **Operate Reactor (Power up)** order on an already-powered reactor with no fuel/repair sub-objective (automatic **or manual** control) are preempted the same way: while a craft is assigned and nothing above 15 is a hard blocker, run priority is one above the highest of those preemptable priorities, capped below emergencies. When preempting reactor duty that was on **manual**, Auto-build sets **AutoTemp on** only after `AutoBuildObjective` wins `SortObjectives()` (vanilla only does this when deselecting in interact range) and restores **manual** (`AutoTemp` off) once the bot reselects the reactor under the same Operate Reactor order. While enemies are aboard, Auto-build does not dispatch jobs or assign collector bots to finished outputs. **Gear up**, Shutdown/Blow up reactor, unpowered startups, and active fuel swaps are not preempted. The idle-turret bump applies only when that turret order has **no target / is not firing or charging**, **no hostile creatures or enemy subs within turret range**, and no hard blocker (including no enemies aboard). The instant a threat enters turret range or boards the sub, priority drops so the bot returns to the turret. |
| Cross-feature reservations | Shares a unified/cross-checked reservation layer with Loadout (`ItemReservationManager` + machine reservations). Loadout will not take ingredients, excess items, or output items reserved by Auto-build, and Auto-build will not consume or deconstruct items reserved by Loadout or protected by Loadout on a bot. Auto-Deconstruct also skips items reserved by any active Auto-build job and skips spent (0%) items needed by active, non-suspended Auto-build recycle entries with a stock shortfall (while still allowing unreserved empty boxes to be deconstructed once the entry is stocked). |
| Concurrency | Multiple bots may work concurrently if the sub has multiple free fabricators (e.g. `Fabricator` + `MedicalFabricator`) and/or a `Deconstructor`, provided each job uses a distinct reserved machine, distinct bot, and non-overlapping reserved items. |
| UI & feedback | Top-left HUD icon button (`HudEditorButtons`, next to the Crew List / Command / Tab Menu buttons) or configurable client-local hotkey (Mod Settings `improvedbots.autobuild.hotkey`, default **`F7`**, `None` to unbind) opens/toggles the Auto-Build modal (`AutoBuildEditor`). Each row displays live counts (`Storage / Equipped`), a per-item **Bot** dropdown (Auto or pinned crew), quality tooltip for the effective builder, live status badge (`Stocked`, `Building`, `Deconstructing`, `Waiting for bot`, `Missing: ...`, `No fabricator`, `Recipe locked`, `Retry cooldown`, `Suspended`), and a far-right **Suspend** tickbox (persisted in campaign saves & presets; cancels active pre-fabrication jobs and shows grey `Suspended` until resumed). While a bot is assigned to an in-flight job (`AutoBuildCoordinator.IsBotBuilding`, synced to multiplayer clients via `AutoBuildSyncActiveBots`), the shared crew-list mission badge (`CrewListMissionBadgeManager` + `AutoBuildIcon`) appears; click/right-click calls `AutoBuildNetworking.RequestCancelBotJob` (direct in singleplayer, `AutoBuildClientCancelBotJob` RPC on multiplayer clients). Keep chat quiet for missing materials; brief localized bot chat only when starting or finishing a build/upgrade. |
| State guards & hazards | Same as Loadout: no work while unconscious, stunned, ragdolled, handcuffed, player-controlled, outside allowed sub(s), or with enemies aboard. Skip machines and ingredients in flooded, burning, high-pressure, enemy-occupied, or unreachable rooms, or paths requiring diving gear the bot isn't wearing. |
| Scan intervals | `autobuild.scan` runs globally every **2 s** (`InRound | Authority`) right after `ItemIndex` rebuild, plus `Wake` on list/preset edits, fabrication completion, and round start. `autobuild.threat` runs every **0.5 s** (`InRound | Authority`) to cache per-turret external threat booleans so `GetPriority()` stays O(1). |

## Edge Cases & Failure Modes

| Edge case | Handling |
| --- | --- |
| **Bot dies / removed / fired / player takes over mid-hauling** | Immediately release all item reservations, abandon `AutoBuildObjective`, and drop/leave any unstarted partial job. Ingredients already placed inside `InputContainer` remain usable by the next attempt. |
| **Bot dies / interrupted after `StartFabricating`** | Do **not** cancel fabrication. `ActiveFabricatorJob` stays tracked by `AutoBuildCoordinator` (keyed by fabricator entity ID). Once `Fabricator.OnItemFabricated` fires (or `IsActive` turns false and output appears), the coordinator assigns an available bot (preferring the original bot) to collect and store (or deconstruct) the finished item. |
| **Item becomes available while crafting** | On every scan (and `ItemIndex` new-item detection), coordinator re-checks active jobs. If a Min-fill job's target count is now `>= Min`, or a Quality-replace job's target old item was removed/upgraded, call `CancelFabricating()` immediately, release machine reservation, and clear the bot's wait state. |
| **Player selects or starts using a fabricator/deconstructor** | Never cancel a player-started job or drop items from a machine a player has selected (`Character.SelectedItem == machine.Item`). If a player opens a machine while a bot is en route to load it, abort that machine reservation and wait/pick another machine. |
| **Two-handed items (ammo boxes, railgun shells, crates)** | `AutoBuildObjective` sets `RequireBothHandsAvailable = true` when carrying two-handed items (stowing non-essential held items and calling `HumanAIController.ReequipUnequipped()` after transfer, while never dropping Loadout-protected items). |
| **Multi-output recipes & talents (`Amount > 1`, `OnItemFabricatedAmount`)** | Crafting 1 batch may spawn multiple items into `OutputContainer` (or on the floor if `OutputContainer` overflows). Coordinator tracks all spawned items from `OnItemFabricated` (and scans `OutputContainer` for matching prefabs) so all produced units are stored (or evaluated for quality replacement). UI displays batch size when `> 1` and notes if `Max < Min + batchSize - 1`. |
| **Stackable items (`MaxStackSize > 1`) & non-Quality items** | Mirrors Barotrauma's `Fabricator.GetFabricatedItemQuality`: items without `<Quality>` always produce Q0 (Quality Replace disabled); stackable items produce deterministic quality (`+1` if `PlusOnePercentage > 0`, `+2` if `PlusTwoPercentage > 0`, no random roll). |
| **Condition-based ingredients (`UseCondition`)** | Ingredients like fuel/ethanol that consume partial condition (`MinCondition`) are checked using `requiredItem.IsConditionSuitable(item.ConditionPercentage)` and never assumed destroyed if remaining condition stays `> 0`. |
| **Power blackout during fabrication** | Before starting, unpowered fabricators (`!HasPower`) are skipped. If power drops mid-craft (`State == FabricatorState.Paused`), the waiting bot waits up to a short grace window (`10 s`), then releases itself for other work (e.g. repairing the reactor!) while `ActiveFabricatorJob` remains tracked until power returns or it is cancelled. |
| **Fabricator `OutputContainer` full before starting** | Vanilla `StartFabricating` silently aborts if `OutputContainer` cannot fit the result. Before starting, bot clears blocking items from `OutputContainer` (dropping on floor if needed, matching `InputContainer` rule). |
| **Vanilla cleanup bot stealing staged ingredients** | Harmony patch on vanilla `AIObjectiveCleanupItems` / `AIObjectiveCleanupItem` skips items and containers currently reserved by `AutoBuildCoordinator` so cleanup bots never pull ingredients out of a reserved fabricator before `StartFabricating` locks it. |
| **Turret threat while bot is building** | `autobuild.threat` (0.5 s) scans hostile characters/enemy subs against each onboard turret's position + effective firing range (and sub-wide `HasEnemiesAboard`). Cached booleans let `AutoBuildObjective.GetPriority()` drop to `0` in O(1) the moment a monster approaches, returning the bot to its turret immediately. |
| **Best bot only maintaining their loadout** | Background loadout (priority 20) is preemptable. The best builder still starts the craft (`Waiting for <Bot>` is not shown) and runs one priority above that loadout objective. Gear up, real orders, and other work above priority 15 still wait, and a weaker bot is not used. |
| **Quality replacement infinite drain** | Per-target `ConsecutiveFailedRolls` counter caps re-rolls at **5**, then enters a `120 s` retry cooldown (shown as `Retry cooldown` in UI). Resets immediately if the best bot's skill/talents improve or the user edits the entry. |
| **Sub undocking / shuttle separation / outpost dock** | Only machines and storage on `allowedSubs` (main sub + docked player shuttles) are used. If a bot or reserved machine ends up on a detached shuttle or outpost, the job is immediately aborted and reservations released. |
| **Round end & campaign save/load** | On `PluginRoundEndedDelegate`: close open Auto-build modal, clear all active jobs, reservations, backoff/retry state, and threat caches. Active list + settings persist via `PluginCampaignSaveDelegate` / `PluginCampaignLoadDelegate`. |

## Architecture

Following the exact two-layer pattern of `Loadout`:
- **`Core/AutoBuild`** contains **pure C# logic with zero Barotrauma or Harmony references**, fully unit-tested under `Tests/AutoBuild/`.
- **`SharedProject/AutoBuild`** adapts Barotrauma entities (`Fabricator`, `Deconstructor`, `ItemIndex`, `Character`, `Turret`), manages the live state machine (`AutoBuildJob`), networking, persistence, and Harmony patches.
- **`ClientProject/AutoBuild`** provides the radial command registration and `GUIMessageBox` editor UI.

### File Layout (Proposed)

| Layer | File | Responsibility |
| --- | --- | --- |
| Core | `SharedProject/Core/AutoBuild/AutoBuildEntry.cs` | Model: `PrefabId`, `MinCount`, `MaxCount` (`int?`), `IncludeEquipped`, `ReplaceLowerQuality`, `PreferredBotCharacterId` (`int?`, null = Auto), validation (`Max >= Min`), cloning. |
| Core | `SharedProject/Core/AutoBuild/AutoBuildConfig.cs` | Active list model (`Enabled`, `QualityThresholdPercent`, ordered `List<AutoBuildEntry>`), named `AutoBuildPreset` model, and `AutoBuildXmlSerializer` (XML round-trip for active config & global presets). |
| Core | `SharedProject/Core/AutoBuild/QualityCalculator.cs` | Pure port of Barotrauma's `Fabricator.GetFabricatedItemQuality` math: computes exact quality tier probabilities (`P(Q=0..3)`), `MinQuality`, `MaxQuality`, `ExpectedQuality`, `ProbabilityStrictlyAbove(int currentQuality)`, and `CompareBots`. |
| Core | `SharedProject/Core/AutoBuild/AutoBuildPlanner.cs` | Pure decision engine: takes `AutoBuildConfig`, item count snapshots, candidate storage/ingredient snapshots, bot capability snapshots, available machine snapshots, active jobs, and retry-cooldown state; outputs ranked `AutoBuildAction`s (`Build`, `QualityReplace`, `DeconstructExcess`, `CancelJob`) and per-entry `AutoBuildEntryStatus` (for UI). |
| Core | `SharedProject/Core/AutoBuild/QualityRetryTracker.cs` | Tracks consecutive failed quality-replace rolls per target/prefab (cap = 5) and `120 s` cooldown expiration; clears on skill/config changes or round reset. |
| Core | `SharedProject/Core/AutoBuild/MachineReservationManager.cs` | TTL-backed reservation table for machines (`Fabricator` / `Deconstructor` entity IDs) and item batches, cross-checkable with `ItemReservationManager`. |
| Shared | `SharedProject/AutoBuild/AutoBuildRegistry.cs` | Loads/saves global named presets XML in mod data folder, holds active campaign `AutoBuildConfig`, hooks `PluginCampaignSaveDelegate` / `PluginCampaignLoadDelegate`, fires change events. |
| Shared | `SharedProject/AutoBuild/AutoBuildNetworking.cs` | Server-authoritative networking (`PluginNetHeader`: `AutoBuildSyncAll`, `AutoBuildSyncStatus`, `AutoBuildSyncActiveBots`, `AutoBuildClientUpdateConfig`, `AutoBuildClientUpsertPreset`, `AutoBuildClientDeletePreset`, `AutoBuildClientLoadPreset`, `AutoBuildClientCancelBotJob`). Broadcasts on campaign load, re-syncs on `PluginClientJoinedRoundDelegate` (including the latest status snapshot), and resets client session state on disconnect. |
| Shared | `SharedProject/AutoBuild/AutoBuildHelpers.cs` | Barotrauma adapters: recipe discovery & filtering, `QualityCalculator` input extraction from `Character` (skills + `IncreaseFabricationQuality` stats + `OnItemFabricatedAmount`), deconstructor talent scoring (`OnItemDeconstructed*`, `DeconstructorSpeedMultiplier`), onboard machine discovery, linked-container inspection, allowed storage/equipped counting, and turret threat caching. |
| Shared | `SharedProject/AutoBuild/AutoBuildJob.cs` | Stateful job record owned by `AutoBuildCoordinator` tracking an in-flight `Build` / `QualityReplace` / `Deconstruct` job across phases (`GatheringIngredients` -> `ClearingMachine` -> `StartingFabricator` -> `WaitingForFabricator` -> `CollectingOutput` -> `StoringOutput` / `DeconstructingItem`), surviving bot interruption once fabrication starts. |
| Shared | `SharedProject/AutoBuild/AutoBuildCoordinator.cs` | Orchestrator: registers `autobuild.scan` (2 s) and `autobuild.threat` (0.5 s) on `UpdateScheduler`, subscribes to `Fabricator.OnItemFabricated` (or polls completion), evaluates `AutoBuildPlanner`, dispatches/updates `AutoBuildJob`s, handles live cancellation, cross-checks reservations with `LoadoutCoordinator`, and cleans up on death/firing/round end. |
| Shared | `SharedProject/AutoBuild/AutoBuildObjective.cs` | `AIObjective` (base priority 15, or one above background loadout / an idle unthreatened turret when those are the only higher tasks) executing the bot-side steps of an assigned `AutoBuildJob` (pathing, hauling ingredients, clearing fabricator space, starting fabrication, waiting, moving output to `FindSuitableContainer`, loading deconstructor). |
| Shared | `SharedProject/AutoBuild/AutoBuildVanillaPatches.cs` | Harmony patches: prevent vanilla `AIObjectiveCleanupItems` / `AIObjectiveCleanupItem` from taking items reserved by Auto-build or staged in a reserved fabricator; hook `Character.Kill` / `Character.Remove` / `CrewManager.RemoveCharacterInfo` / `GameClient.Quit` (or share lifecycle dispatch with Loadout). |
| Client | `ClientProject/UI/HudEditorButtons.cs` | Renders the top-left HUD icon button that opens/toggles `AutoBuildEditor` (when `AutoBuildSettings.Enabled`). |
| Client | `ClientProject/AutoBuild/AutoBuildEditor.cs` | `GUIMessageBox` modal window: header controls (Enabled/Paused toggle, Quality Threshold %, Preset dropdown + Save/Load/Delete), ordered entry list with live counts, per-item **Bot** dropdown (Auto + crew), quality tooltip, status badge, reorder up/down, inline Min/Max/Equipped/Replace controls, and searchable item picker modal. |
| Content | `ContentPackageBuilder/Content/Texts/*/*ImprovedBots.xml` | All UI labels, status strings, tooltips, and bot chat lines in all 13 official Barotrauma languages. |
| Tests | `Tests/AutoBuild/*Tests.cs` | Unit tests for `AutoBuildXmlSerializer`, `QualityCalculator`, `AutoBuildPlanner`, `QualityRetryTracker`, `MachineReservationManager`. |
| Tests | `SharedProject/Testing/Scenarios/AutoBuildScenarios.cs` | Live in-game `GameTest` scenarios (basic build, linked container, live cancel, max deconstruct, quality replace + retry cap, idle turret interruption & threat return, death mid-craft recovery, loadout-background preemption). |

### Key Core Types (Rough Draft)

```csharp
namespace ImprovedBots.Core.AutoBuild;

public sealed class AutoBuildEntry
{
    public string PrefabId { get; set; } = string.Empty;
    public int MinCount { get; set; }                  // >= 0; locked to 0 if not craftable
    public int? MaxCount { get; set; }                 // null = unlimited; when set, >= MinCount
    public bool IncludeEquipped { get; set; }
    public bool ReplaceLowerQuality { get; set; }
    public int? PreferredBotCharacterId { get; set; }  // null = Auto; CharacterInfo key
}

public sealed class AutoBuildConfig
{
    public bool Enabled { get; set; } = true;
    public int QualityThresholdPercent { get; set; } = 50; // 1..100
    public List<AutoBuildEntry> Entries { get; } = new();
}

public readonly record struct QualityDistribution(
    bool SupportsQuality,
    bool IsDeterministic,
    int MinQuality,
    int MaxQuality,
    float ProbQ0,
    float ProbQ1,
    float ProbQ2,
    float ProbQ3)
{
    public float ExpectedQuality => ProbQ1 + 2f * ProbQ2 + 3f * ProbQ3;
    public float ProbabilityStrictlyAbove(int currentQuality) => currentQuality switch
    {
        < 0 => 100f,
        0 => (ProbQ1 + ProbQ2 + ProbQ3) * 100f,
        1 => (ProbQ2 + ProbQ3) * 100f,
        2 => ProbQ3 * 100f,
        _ => 0f
    };
}

public enum AutoBuildActionKind { Build, QualityReplace, DeconstructExcess }

public enum AutoBuildJobPhase
{
    GatheringIngredients,
    ClearingMachine,
    StartingFabricator,
    WaitingForFabricator,
    CollectingOutput,
    StoringOutput,
    DeconstructingItem,
    Completed,
    Cancelled
}
```

### Cross-Feature Integration Points

- **`ItemIndex`**: Reuse `ItemIndex.Rebuild()` (already running every 2 s). Add a lightweight optional hook or run `autobuild.scan` right after `ItemIndex` rebuilds so both Loadout and Auto-build share a single scan of `Item.ItemList`.
- **Reservations**: `LoadoutCoordinator.GatherCandidates` checks `!AutoBuildCoordinator.IsItemReserved(item.ID, bot.ID, now)`, and `AutoBuildHelpers` checks `!LoadoutCoordinator.Reservations.IsReservedByOther(item.ID, bot.ID, now)` so Loadout and Auto-build never fight over the same world item.
- **Loadout protection**: When `AutoBuildObjective` needs hand/pocket space, it checks `LoadoutCoordinator.IsItemProtectedByLoadout(character, item)` before temporarily stowing/moving anything.

## UI

- **Radial menu:**
  - Top-left HUD icon button (`HudEditorButtons`, next to the Crew List / Command / Tab Menu buttons in singleplayer and on multiplayer clients) opens the shared Auto-build modal directly.
- **Auto-build Modal (`GUIMessageBox`):**
  - **Top bar:**
    - Global **Enabled / Paused** toggle.
    - **Replace Quality Threshold** numeric input (`1–100%`, default `50%`).
    - **Presets** controls: dropdown of saved global presets + **Load**, **Save As…**, and **Delete** buttons.
    - **Add Item…** button (opens searchable icon grid matching `LoadoutEditor`, filtered to craftable prefabs).
  - **Entry list (scrollable, ordered by priority):**
    - Each row shows:
      - Up / Down priority buttons & Remove (`×`) button.
      - Item icon + localized name (with batch size badge e.g. `×2` if recipe produces > 1). On entries with multi-choice ingredient slots, the item name is clickable (light blue when filterable, yellow when filtered) to open an **Allowed Ingredients** modal with per-slot **Allow all** / **Exclude all** buttons, global **Allow all**, **Apply** (disabled if any slot has 0 allowed options), and **Cancel** buttons. Newly added entries exclude Sarissa items by default when another option exists in the slot.
      - **Counts:** `Storage: X` and `Equipped: Y` (live-refreshed while open).
      - **Min** numeric input (`0+`, disabled for deconstructable-only items) and **Max** numeric input (blank/`∞` = unlimited, enforced `>= Min`).
      - **Include equipped** checkbox.
      - **Replace lower quality** checkbox (disabled with tooltip if item lacks `<Quality>` or cannot be deconstructed).
      - **Bot:** dropdown **Auto** (default) or a living Team1 crew bot. Pin applies to Build/Q+ for that item only. Hover tooltip shows quality tiers for the effective builder and best deconstructor when Max/Replace is set.
      - **Live status badge:** `Stocked`, `Building (Arthur)`, `Deconstructing (Bea)`, `Waiting for Arthur`, `Missing: Steel Bar x2`, `Fabricator busy`, `Deconstructor busy`, `No fabricator`, `No deconstructor`, `Recipe locked`, `Retry cooldown (95s)`, or `Paused`.

## AI Behavior

### 1. Coordinator Scan (`autobuild.scan`, every 2 s)
1. If `!Config.Enabled` or enemies aboard or no valid allowed sub(s), update UI status and exit (cancelling unstarted gathering jobs if enemies board).
2. **Validate active jobs:**
   - For each active `Build` job: if live count now satisfies `Min`, call `CancelFabricating()` (if running) and release reservations.
   - For each active `QualityReplace` job: if the target old storage item is gone or already `>= expected`, cancel and release.
   - For each `WaitingForFabricator` job whose fabricator has finished (output spawned / `!IsActive`): transition to `CollectingOutput` and assign the original bot (or next available on-sub bot if original died/left).
   - Prune jobs whose machine was broken/removed or selected by a player before starting.
3. **Evaluate entries in list order (top to bottom):**
   - Count usable storage items (and living crew equipped items if `IncludeEquipped`).
   - **Check Min (Build):** if `effectiveCount + inFlightBuildCount < Min`, find valid onboard fabricator, prefer a **recycle recipe** when spent/near-spent inputs + other recycle ingredients are available (else from-scratch), pick the builder (pinned bot for that entry, else best on-sub builder), and required ingredients (subtracting ingredients already inside the fabricator or its accessible linked containers). If that bot is free, only on background loadout, or idle on an unthreatened turret, and a fabricator is free, reserve machine + ingredients and assign `Build` job. If the bot is genuinely busy (or temporarily ineligible within the grace period), wait (status: `Waiting for <Bot>`); Auto mode never falls back to a weaker bot while the best is waiting.
   - **Check spent recycle (deconstruct):** if `MaxCount.HasValue` and unreserved spent (`0%`) storage items exist (and Min did not already claim them for a fabricator recycle craft), deconstruct those first via an onboard normal `Deconstructor`.
   - **Check Max usable excess:** if `MaxCount.HasValue` and `storageCount - inFlightDeconstructCount > MaxCount`, pick lowest-quality, lowest-condition unreserved usable storage item and assign `DeconstructExcess` (before Q+, so excess is never quality-upgraded).
   - **Check Quality Replace:** if `ReplaceLowerQuality` is on, item supports Quality and is deconstructable, find lowest-quality unreserved **usable** (`> 0%`) storage item `oldItem` (`oldQ < 3`) among kept stock. Check best on-sub bot's `P(newQ > oldQ) >= QualityThresholdPercent` and `!QualityRetryTracker.IsOnCooldown(oldItem)`. If materials + fabricator + best bot are ready, reserve machine + ingredients + `oldItem` and assign `QualityReplace` job.

### 2. Bot Execution (`AutoBuildObjective`)
- **Build / QualityReplace:**
  1. **Gather ingredients:** for each needed ingredient not already in the fabricator's `InputContainer` or accessible linked containers, walk to it, pick it up (handling two-handed items safely), carry it to the fabricator, and place it into `InputContainer` (dropping unneeded items from `InputContainer` on the floor if full).
  2. **Clear output if full:** if `OutputContainer` lacks room for the recipe result, drop blocking items on the floor (unless a player selected the fabricator).
  3. **Start fabrication:** interact with the fabricator and invoke `StartFabricating(recipe, bot)`. Speak brief build line.
  4. **Wait:** stay near the fabricator while `IsActive && HasPower` (if power is lost for `> 10 s`, yield without cancelling).
  5. **Collect & finish:**
     - **Normal Build:** pick up output item(s) and move each to `HumanAIController.FindSuitableContainer` (fallback: drop on floor next to fabricator).
     - **Quality Replace:**
       - If `newItem.Quality > oldItem.Quality`: reset retry counter, store `newItem` in a suitable container, then move `oldItem` into an onboard deconstructor and activate it (`SetActive(true, bot, true)`).
       - If `newItem.Quality <= oldItem.Quality`: increment retry counter (triggering cooldown at 5), move `newItem` into an onboard deconstructor and activate it; next scan retries if not on cooldown and materials remain.
- **DeconstructExcess:**
  1. Walk to the reserved excess storage item and pick it up (handling two-handed items safely).
  2. Walk to the reserved onboard normal `Deconstructor`. If `InputContainer` is full of unneeded items (and no player has it selected), drop unneeded items on the floor.
  3. Put the item in `InputContainer`, call `SetActive(true, bot, createNetworkEvent: true)`, release reservation, and complete.

## Test Cases

### Unit Tests (`Tests/AutoBuild/`)
- [ ] `AutoBuildXmlSerializer` round-trips active config (`Enabled`, `QualityThresholdPercent`, ordered entries, nullable `MaxCount`) and global presets cleanly.
- [ ] `QualityCalculator` matches Barotrauma's `Fabricator.GetFabricatedItemQuality` across skill thresholds (`< 50`, `50–74`, `>= 75`), multi-skill recipes (min roll wins), `IncreaseFabricationQuality` stats, stackable deterministic items, and non-Quality items.
- [ ] `AutoBuildPlanner` respects list priority order, enforces `Max >= Min`, counts equipped items for Min only (never Max), allows consuming ingredients below another entry's Min (never self-consuming), and picks lowest quality then lowest condition for excess deconstruction.
- [ ] `AutoBuildPlanner` always waits for the single best on-sub builder bot (never falls back to a weaker bot) and ranks deconstructor bots by deconstruction talents + speed multiplier.
- [ ] `QualityRetryTracker` caps consecutive failed rolls at 5, enforces cooldown, and clears on skill/config change or round reset.
- [ ] `MachineReservationManager` prevents concurrent machine conflicts and expires stale reservations on TTL.

### Live In-Game Scenarios (`AutoBuildScenarios`)
- [ ] **Basic build & storage:** Set Welding Tool `Min = 2` with 0 in storage and ingredients available; best-skill bot loads fabricator, crafts 2 tools, and moves them into preferred storage containers.
- [ ] **Linked cabinet optimization:** Ingredients already inside a cabinet linked to the fabricator are used directly without hauling.
- [ ] **Linked deconstructor output (`autobuild.linked_deconstructor_io`):** When a fabricator is linked to a deconstructor, `Deconstructor.OutputContainer` (not `InputContainer`) is treated as a linked ingredient source.
- [ ] **Two-handed weapon bag sling (`autobuild.two_handed_weapon_bag_sling`):** A bot holding a Loadout-protected 2H weapon with full pockets and an empty back slot slings it onto the back slot when picking up/storing a 2H craft instead of dropping it or stalling.
- [ ] **Full-pocket multi-trip delivery (`autobuild.full_pockets_multi_ingredient_delivery`):** With all `Any` pockets full and no bag, a bot gathering 3+ distinct ingredients delivers them across multiple trips without dropping carried job items.
- [ ] **Include equipped:** With `IncludeEquipped = true`, a crew member carrying a Welding Tool (even outside the sub) counts toward `Min`; when they die, a replacement is built.
- [ ] **Live cancellation:** While a bot is fabricating an item, spawning/placing a free copy in storage cancels fabrication immediately.
- [ ] **Max deconstruction:** With 4 Wrenches in storage (varying qualities) and `Max = 2`, the best deconstructor bot deconstructs the 2 lowest-quality wrenches using an onboard normal deconstructor (ignoring Genetic Research Stations).
- [ ] **Excess deconstruction live tracking (`autobuild.deconstruct_excess_live_tracking`):** An active excess deconstruction job reports **Deconstructing** (not **Stocked**), counts toward in-flight deconstruction so extra bots are not dispatched, cancels when the entry is suspended or `Max` is cleared/raised, and is not falsely cancelled when the bot picks up the target item or recycles a spent item.
- [ ] **Spent fuel rod recycle (`autobuild.recycle_spent_fuelrod`):** With a 0% `fuelrod` and a full `fuelrod` in storage, `Max = 0`, and `ReplaceLowerQuality = true`, Auto-build deconstructs the spent rod (not only usable rods above Max). Q+ alone must not be required for spent-rod recycling.
- [ ] **Prefer fabricator recycle (`autobuild.prefer_fabricator_recycle`):** With Min shortfall and both recycle inputs (spent `0%` fuel rod + uranium) and from-scratch inputs (uranium + steel + lead) available, Auto-build selects the recycle fabricator recipe and does not consume steel/lead.
- [ ] **Prefer ammo box recycle (`autobuild.prefer_ammobox_recycle`):** With Min shortfall on an unpinned `coilgunammobox` entry and both recycle inputs (`0%` empty box in a turret loader + `lead`) and from-scratch inputs (`lead` + `aluminium`) available, Auto-build selects the recycle recipe and does not consume `aluminium`.
- [ ] **Railgun canister & full loader (`autobuild.railgun_canister_full_loader`):** With `railgunshellrack`s having 1 free slot and `railgunloadersmall` having 1 free slot, crafting `railguncanistershell` stores it in the rack (not `turretammosource`); with a full `6/6` `railgunloadersmall` containing a `0%` `railguncanistershell` while the bot holds tools in both hands, the bot frees a hand, acquires and recycles the `0%` canister, and stores it without stalling in front of the loader; and when both `railgunloadersmall` and all `railgunshellrack`s are full, the crafted canister drops on the floor (`Container == null`), counts as stocked, and completes cleanly.
- [ ] **Prefer SMG magazine recycle (`autobuild.prefer_smgmagazine_recycle`):** With Min shortfall on an unpinned `smgmagazine` entry and both recycle inputs (`0%` empty magazine inside an unowned `smg` + propulsion/core/jacket) and from-scratch inputs (`steel`) available, Auto-build selects the recycle recipe and does not consume `steel`.
- [ ] **Pinned recipe variant (`autobuild.pinned_recipe_variant`):** With both recycle and from-scratch `fuelrod` ingredients available, an entry pinned to the from-scratch `RecipeHash` strictly uses the from-scratch recipe and does not consume the spent fuel rod.
- [ ] **Multi-recipe entry isolation (`autobuild.multi_recipe_entry_isolation`):** An unpinned entry (`RecipeHash == 0`) and a suspended pinned sibling entry (`RecipeHash == concreteHash`) for the same prefab preserve distinct status snapshots, keep independent grace/dispatch keys, and the suspended pinned sibling never cancels the unpinned entry's active build job.
- [ ] **Best builder not gunner (`autobuild.best_bot_not_gunner`):** With a high-electrical engineer and a low-electrical gunner on an idle turret, fuel rods are crafted by the engineer; when the engineer is busy with a higher-priority order, Auto-build waits instead of falling back to the gunner.
- [ ] **Preferred bot pin (`autobuild.preferred_bot_pin`):** Pinning a weak gunner for `fuelrod` assigns that gunner even when a stronger engineer is free; clearing the pin back to Auto restores engineer selection.
- [ ] **Best-bot ineligibility grace (`autobuild.best_bot_ineligibility_grace`):** When the absolute-best engineer is temporarily off-sub, Auto-build waits the grace window instead of assigning a weaker gunner.
- [ ] **Quality replacement:** With a Q0 Welding Tool in storage, `ReplaceLowerQuality = true`, and a high-skill Mechanic (`P(Q > 0) >= 50%`), bot builds a higher-quality tool, stores it, and deconstructs the old Q0 tool; failed rolls are deconstructed and stop after 5 retries.
- [ ] **Multi-output quality replacement failure (`autobuild.quality_replace_multi_output_failure`):** When a multi-output quality replacement batch fails to beat the target quality, every item in the batch is deconstructed or dropped on the floor (none abandoned inside the fabricator or storage), and the retry tracker records only one failure per craft.
- [ ] **Saved quality stat capability signature (`autobuild.capability_signature_saved_quality_stat`):** Changing a bot's saved fabrication-quality stat bonus for an item's identifier or tag updates `AutoBuildHelpers.ComputeBotCapabilitySignature` so quality-upgrade retry cooldowns reset accordingly.
- [ ] **Medical fabricator routing (`autobuild.medical_fabricator_routing`):** Medical-only recipes report `NoFabricator` when the medical fabricator is unavailable, and dispatch concurrently to `medicalfabricator` alongside regular `fabricator` crafts when available.
- [ ] **Suspend mid-build pre- and post-fabrication (`autobuild.suspend_mid_build_pre_and_post_fab`):** Suspending an entry before output is produced cancels the job and reports `Suspended`; suspending once `IsPostFabrication` is true (output produced / collecting / storing) keeps the job alive until the item is stored.
- [ ] **UseCondition partial ingredient reuse (`autobuild.use_condition_partial_ingredient`):** Crafting a recipe with a partial `UseCondition` ingredient leaves the ingredient intact with reduced condition and reuses it on a subsequent craft when enough condition remains.
- [ ] **Player takeover mid-job (`autobuild.player_takeover_mid_job`):** Taking player control of a bot mid-job cancels its pre-fabrication Auto-build job cleanly.
- [ ] **Status snapshot round-trip & equality (`autobuild.status_snapshot_roundtrip_and_equality`):** `AutoBuildNetworking` XML round-trips all status snapshot fields including `QualityDistribution` and `RecipeHash`, and `AreStatusesEqual` detects changes in `RecipeHash`, `QualityDistribution`, `StatusArg`, `BestBuilderName`, and `StorageCount`.
- [ ] **Full fabricator space (`autobuild.full_fabricator_clear` / `autobuild.fabricator_full_input_and_output_clear`):** Unneeded junk filling both the fabricator's `InputContainer` and `OutputContainer` is dropped on the floor to make room, unless a player currently has the fabricator selected.
- [ ] **Busy machine status & checker fallback (`autobuild.machine_busy_and_checker_fallback`):** Busy/reserved machines report `Fabricator busy` / `Deconstructor busy` (not `No fabricator` / `No deconstructor`), and an unreachable bot does not block other eligible bots from fabricating.
- [ ] **Recycle with Auto-Deconstruct enabled (`autobuild.recycle_ammo_box_with_autodeconstruct_enabled`):** With Auto-Deconstruct empty ammo boxes enabled, a 0% `coilgunammobox` needed for an active Auto-build recycle entry with a shortfall is not marked in `Item.DeconstructItems` and gets recycled into a full box.
- [ ] **Cross-boundary ingredient reach (`autobuild.ingredient_across_hull_boundary`):** A bot standing in an adjacent hull across an open doorway can grab an ingredient directly when `CanInteractWith` is true without looping `AIObjectiveGoTo`.
- [ ] **Hazardous preferred container fallback (`autobuild.store_output_skips_hazardous_container`):** When the first preferred storage container for a crafted item is in a flooded hull, Auto-build ignores it and stores the output in a safe dry container instead of dropping it on the floor.
- [ ] **Idle turret interruption & threat return:** A bot ordered to man a turret steps off to build when no enemies are near, and immediately abandons building to return to the turret when a hostile creature approaches within turret range.
- [ ] **Preempt Operate Reactor (`autobuild.preempt_reactor_operate`):** With the best engineer manually operating a powered reactor (`AutoTemp` off), Auto-build flips AutoTemp on, assigns that engineer to craft (not a weaker gunner), then after the craft the engineer resumes Operate Reactor and restores manual control.
- [ ] **Death mid-craft recovery:** Killing the building bot after `StartFabricating` leaves the fabricator running; once complete, another on-sub bot collects and stores the output.
- [ ] **Mid-fabrication interruption handoff (`autobuild.mid_fabrication_interruption_handoff`):** Interrupting the building bot mid-fabrication with a standing player order (`wait`) detaches the busy bot (as long as the output is not already carried by a living character) so a free collector bot stores the finished item and releases the fabricator reservation.
- [ ] **Power-loss yield while waiting (`autobuild.wait_for_fabricator_power_loss_yield`):** A bot waiting within interaction reach (> 100 px from fabricator center) tracks power loss and yields after ~10 s while keeping the job alive; once power is restored, the output is collected and stored.
- [ ] **Multi-fabricator locked input (`autobuild.multi_fabricator_locked_input`):** With Fab #1 active and its `InputContainer` locked (containing an unreserved `steel`), Auto-build dispatches to free Fab #2 using cabinet `steel` and completes while Fab #1 is still active.
- [ ] **Loadout cross-reservation:** Loadout and Auto-build never fight over the same item, and Loadout auto-equips an upgraded item crafted by Auto-build.
- [ ] **Lit Descendant cabinet stock (`autobuild.lit_cabinet_storage_detection`):** Spawns a `descendantbasicstorage` (decorative `LightComponent`, no `Holdable`) with a wrench inside and a flashlight with a battery; asserts the cabinet wrench counts as storage and the flashlight battery does not. Skips if Home & Harbor is not installed.
- [ ] **Disallowed device & ordnance containers (`autobuild.disallowed_device_containers`):** Excludes `Propulsion` (`underwaterscooter`), `Projectile` (`railgunshell`), and `depthchargeammosource` (`depthchargeloader`) as storage and ingredient containers by delegating to the shared container-device filter in `LoadoutHelpers.IsDisallowedContainerDevice`.
- [ ] **Excluded ingredients (`autobuild.excluded_ingredients`):** With `coilgunammoboxpiercing` excluded on a `coilgunammobox` entry, `CreateSpentRecycleProtector` protects `0%` `coilgunammobox` but not `0%` `coilgunammoboxpiercing`; an excluded `0%` `coilgunammoboxpiercing` placed directly inside `fab.InputContainer` is dropped instead of consumed while the allowed `0%` `coilgunammobox` is recycled; and when only the excluded box remains (pinned to the recycle recipe), status reports `MissingMaterials`.
- [ ] **Campaign save/load & global presets:** Active list persists across campaign save/load; presets persist across restarts; multiplayer client edits sync from server to all clients and disconnect reloads local presets.
- [ ] **HUD editor buttons stay left-aligned (`smoke.hud_editor_buttons_left_aligned`, `mp.hud_editor_buttons_left_aligned`):** Bot Loadouts and Auto-Build HUD icons sit immediately after the vanilla Crew List / Command / Tab Menu buttons in singleplayer and on a connected multiplayer client.
- [ ] **Multiplayer editor edit sync (`autobuild.mp_editor_client_edit_sync`):** On a connected multiplayer client, Auto-Build editor pause, add-item, and save-preset edits round-trip through the dedicated server and appear in the client registry.
- [ ] **Multiplayer config, status, and preset round-trip (`autobuild.mp_config_preset_roundtrip`):** On a connected multiplayer client, quality-threshold edits, live status snapshots, preset load, and preset delete round-trip through the dedicated server.
- [ ] **Localization:** All UI strings, status labels, tooltips, and chat lines are present in all 13 official Barotrauma languages.
