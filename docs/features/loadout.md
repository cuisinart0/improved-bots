# Bot Loadouts (`loadout`)

Status: **Implemented** — Edge cases settled in a design review on 2026-11-30; Core & build verified (`test.ps1` + `build.ps1 -NoDeploy`), live scenarios ready in `LoadoutScenarios`.

A **loadout** is a named collection of items that a bot tries to gather into its inventory. Bots are assigned one or more loadouts from the radial command menu (see [command-menu.md](command-menu.md)).

## Overview

- Five default loadouts are created on first run: **Engineer, Security Officer, Mechanic, Medic, Captain**. Users can edit, rename, delete and add loadouts.
- A loadout has **dedicated wearable slots** plus a **general item list**:
  - Slots: **Headgear, Outer clothing/armor, Inner clothing, Headset, Backpack/Toolbelt**. There are no handheld slots, and ID cards are never allowed.
  - General items: entries of `(ItemPrefab identifier, count)`, stored in the backpack, toolbelt or pockets. Weapons and tools go here. Vanilla AI moves them to the bot's hands when it needs them.
- A bot may be assigned **multiple loadouts**. The effective loadout is the union of their items. If the same item is listed more than once, the **highest count** wins. For conflicting wearable slots, the **earliest-assigned** loadout wins.
- The bot keeps its loadout topped up. Checks run on the shared [Update Scheduler](scheduler.md).

## Decisions

| Topic | Decision |
| --- | --- |
| Multiplayer | The server is in control. It owns loadouts and assignments, and editing presets or assigning loadouts requires `ClientPermissions.ManageBotTalents` (or server owner). The `Gear up` order remains open to any alive crew member who can be heard by the target bot. Canceling Gear Up still works after Loadout is turned off for the next round. Inbound edits and outbound snapshots are capped at 128 KB of XML, 64 loadouts, and 128 item entries per loadout; overflowing edits are rejected and oversized snapshots are not sent. Multiplayer clients skip local campaign load/save of assignments. |
| Storage | Loadout presets live in a global user file in the mod data folder. Assignments are saved with the campaign/save. |
| Unassignment | Collected items are **kept**. Nothing is returned or dropped. The same applies when an entry is removed from an assigned loadout. |
| Pre-owned items | Any matching item the bot already carries **counts** toward the loadout, wherever it came from. This includes items inside containers or tools it carries. |
| Matching | **Exact prefab** matching. |
| Priority | Background fetching is a normal **low-priority objective** (priority 20) that competes through vanilla's priority system. Auto-build crafts may interrupt it; the **Gear up** order is not interrupted. |
| "Gear up" command | A radial command that acts like a **player order**. It overrides idle and low-priority work, but combat and self-preservation still win. It ends when the loadout is complete or nothing more can be found. |
| Search range | **Own sub only**, plus docked shuttles/drones that belong to it. No outposts, wrecks or other subs. There is no distance cap. Nothing runs while the bot is **outside the sub**. |
| Allowed sources | Storage containers (including fixture cabinets with decorative lights, e.g. Home & Harbor Descendant lockers), loose items on the floor, racks/holders built for the item, and **chargers/refillers** (battery cells, oxygen tanks). Not allowed: fabricator/deconstructor outputs, bodies, other characters, items loaded in other devices or handheld lights. |
| Access | Vanilla rules apply. Restricted storage is used only if the bot's ID card grants access (`Item.HasAccess`). Containers tagged `DontTakeItemsUnlessEmergency` are never used, and the bot never steals. |
| Item choice | **Highest quality first, then condition/charge, then distance.** The bot will cross the sub for an Excellent item. Broken items and empty items are skipped. |
| Upgrades | If a strictly **higher-quality** match turns up, the bot swaps to it. The old item goes back where the new one came from, and the bot says in chat that it is getting a better item. |
| Depleted consumables | Only **battery cells and oxygen tanks** are swapped. Below a threshold (default 20%), the bot fetches a fuller one and puts the depleted one back at the source (charger/refiller). Other consumables are only fetched when missing. |
| Contents | A tool counts **as-is**, loaded or not. Ammo, cells and tanks are separate entries, and the bot loads them into its tools the way vanilla bots do. |
| Partial fill | The bot takes what is available and marks the entry **partial**. It retries the rest on a backoff (~30 s), or right away when the item index sees a new matching item. An active **Gear up** order clears prior backoff when started and stays active through partial fill, but respects backoff recorded during the pass if an item transfer fails or is unreachable so it never loops infinitely. |
| Chat feedback | One short message per scan pass listing everything missing (e.g. "Couldn't find: SMG Magazine x2, Toolbelt"). Each item is reported **once per round** unless the situation changes. |
| Competition | **Reservations**: an item a bot is heading for is reserved, so other bots skip it. First come, first served. Bots never take from each other. |
| Vanilla conflicts | **The loadout wins.** Vanilla is patched so it never cleans up, returns or unequips an item the bot's loadout wants (e.g. a diving suit in the armor slot stays on). Vanilla may still swap gear temporarily in an emergency, and the loadout restores it afterwards. |
| Inventory full | Fetch order is wearable slots first (**backpack/toolbelt first**, since they add space), then general items in list order. To make room, the bot **drops non-loadout items on the floor where it stands**, except items needed by an order it is working on. |
| Lifecycle | Assignments are tied to the crew member (`CharacterInfo`). They **persist across rounds and respawns**, and are removed when the bot is fired or dies permanently. |
| State guards | No scanning or fetching while the bot is unconscious, stunned, ragdolled, handcuffed, player-controlled or outside the sub, or while **enemies are aboard**. "Gear up" ignores the enemies-aboard guard, but the bot still never paths through rooms with enemies or fights its way to an item. |
| Hazards | Items in flooded, burning, high-pressure or unreachable rooms are skipped, as are paths that need diving gear the bot isn't wearing. These count as "not found" and are retried on backoff. |
| Scan interval | Every 2 s, staggered per bot, via the [Update Scheduler](scheduler.md). Assignment changes, loadout edits, round start and inventory changes trigger an immediate check (`Wake`). |
| UI & hotkey | Top-left HUD icon button (`HudEditorButtons`) or configurable client-local hotkey (Mod Settings `improvedbots.loadout.hotkey`, default **`F8`**, `None` to unbind) opens/toggles the Bot Loadouts editor (`LoadoutEditor`). |

## Default Loadouts

Five **empty** default loadout groups are seeded on first run for players to customize: **Captain** (`captain`), **Engineer** (`engineer`), **Mechanic** (`mechanic`), **Medic** (`medicaldoctor`), and **Security Officer** (`securityofficer`). **"Reset to default"** restores those five empty groups. ID cards are never allowed in a loadout.

## Architecture

| Layer | File (proposed) | Responsibility |
| --- | --- | --- |
| Shared | `SharedProject/Loadout/Loadout.cs` | Model: Id, Name, wearable slots, item entries (`identifier`, `count`), XML (de)serialization. |
| Shared | `SharedProject/Loadout/LoadoutRegistry.cs` | Loads and saves presets, seeds the defaults, CRUD, change events. |
| Shared | `SharedProject/Loadout/LoadoutAssignments.cs` | Maps `CharacterInfo` to an ordered list of loadout ids. Save/load, and resolving the effective loadout (union, highest count, first-assigned slot wins). |
| Shared | `SharedProject/Loadout/LoadoutNetworking.cs` | Messages: sync loadouts to clients, edit loadout, assign/unassign, gear up. |
| Shared | `SharedProject/Loadout/LoadoutPlanner.cs` | Compares inventory with the effective loadout (missing, partial, upgrade and depleted lists), picks sources from the item index, manages reservations and backoff. |
| Shared | `SharedProject/Loadout/LoadoutObjective.cs` | Low-priority background objective, plus the high-priority "Gear up" order. Fetches, equips, swaps and drops items to make room. |
| Shared | `SharedProject/Loadout/LoadoutVanillaPatches.cs` | Harmony patches that stop vanilla cleanup, return and unequip logic from touching items the loadout wants. |
| Client | `ClientProject/Loadout/LoadoutAssignMenu.cs` | Radial "Loadouts" submenu (toggle assignment), plus the "Gear up" command. |
| Client | `ClientProject/UI/HudEditorButtons.cs` | Top-left HUD icon button that opens/toggles `LoadoutEditor` (when `LoadoutSettings.Enabled`). |
| Client | `ClientProject/Loadout/LoadoutEditor.cs` | `GUIMessageBox` editor: loadout list, name, wearable slots, searchable item picker, counts. |
| Content | `ContentPackageBuilder/Content/Texts/*/*ImprovedBots.xml` | All strings in all 13 official Barotrauma languages, including the bots' chat lines. |

## UI

- **Top-left HUD button (`HudEditorButtons`):** Next to the Crew List / Command / Tab Menu buttons in singleplayer and on multiplayer clients; opens/toggles the Bot Loadouts editor (`LoadoutEditor`).
- **Radial menu:**
  - "Loadouts" (`GetSubCommands`) lists each loadout, with a checkmark if it's assigned.
  - "Gear up" is a separate command. Hovering it on a bot shows the bot's assigned loadout(s) and lists each item it will pick up (with count when > 1) along with the loadout name(s) each item came from (or notes when all loadout items are already carried).
- **Crew-list mission badge:** While `LoadoutCoordinator.IsBotGearingUp` is true, the shared glowing `objectiveicon` badge (`CrewListMissionBadgeManager` + `ExtendedCommandDefaults.GearUpIcon`) appears; click/right-click calls `LoadoutNetworking.RequestCancelGearUp`.
- **Editor:**
  - **Left:** list of loadouts, with new, duplicate, delete and reset-to-default.
  - **Right:** wearable slot buttons (the picker filters by slot compatibility and excludes ID cards) and a general item list with a **Status** column. Conflicting two-handed weapons (more than one two-handed weapon, or a two-handed weapon alongside a **Backpack / Toolbelt** slot) are highlighted in red and excluded from the bot's effective loadout at runtime. Each entry has a count input. The "Add item" picker has a search box and an icon grid from `ItemPrefab.Prefabs`.

## AI Behavior

1. **Guards:** skip if any state guard applies (see Decisions).
2. **Resolve** the effective loadout.
3. **Compare** it with the inventory, including nested containers. The result is a list of missing slot items, missing or partial general items, available upgrades, and depleted cells or tanks.
4. **Order:** backpack/toolbelt first, then the other wearables, then general items in list order.
5. **Pick sources** from the item index:
   - Same sub, allowed source type, access OK, not reserved, not in a hazardous room, reachable.
   - Sort by quality, then condition, then distance.
6. **Reserve** the chosen item, fetch it, and equip or stash it. If the inventory is full, drop non-loadout items first.
7. **Swaps:** for upgrades and depleted cells or tanks, put the old item back at the new item's source.
8. **Failures:** mark entries partial or not found, back off, and send a single chat message listing what's missing.

## Test Cases

- [ ] First launch seeds the five empty default loadout groups (**Captain**, **Engineer**, **Mechanic**, **Medic**, **Security Officer**). Edits persist across restarts, and "Reset to default" restores those five empty groups.
- [ ] Pre-owned starting gear (including nested items) satisfies a matching job loadout with zero missing items and every matching item marked as desired.
- [ ] Assigning one loadout makes the bot collect all available items. Wearables go into the correct slots, backpack first.
- [ ] Two loadouts with conflicting headgear: the first assigned wins. A shared item uses the highest count.
- [ ] Unassigning keeps the collected items.
- [ ] Spawn gear that matches the loadout is counted, and no duplicate is fetched.
- [ ] Partial fill: 2 of 4 magazines are taken, one chat message is sent, and the bot picks up the rest when more appear.
- [ ] Highest quality is chosen even when it's farther away. A better item appearing later triggers a swap with a chat line.
- [ ] A depleted oxygen tank or battery cell is swapped, and the empty one goes back into the refiller/charger.
- [ ] An unprivileged bot (not Captain/Security; never the Controlled character) never takes from the armory. A Security Officer does.
- [ ] Two bots, one helmet: only one goes for it, and there is no tug-of-war.
- [ ] A diving suit in the armor slot is not removed by vanilla tidy-up. After a vanilla emergency swap, the loadout restores it.
- [ ] Inventory full: non-loadout items are dropped where the bot stands, but never a tool it's using for an order.
- [ ] No fetching outside the sub, with enemies aboard (except "Gear up"), or into flooded or burning rooms.
- [ ] Lit Descendant cabinet source (`loadout.lit_cabinet_source`): bot collects a loadout item from a spawned `descendantbasicstorage` (decorative light); batteries inside flashlights are not allowed sources. Skips if Home & Harbor is not installed.
- [ ] Two-handed weapon acquisition & upgrade (`loadout.twohanded.acquire_and_upgrade`): bot picks up a two-handed weapon (`assaultrifle`) into `InvSlotType.Bag` or hands and upgrades to a higher-quality rifle without dropping it.
- [ ] Two-handed weapon conflicts (`loadout.twohanded.conflicts_excluded`): conflicting two-handed weapons (with a `Backpack` slot or multiple two-handed weapons) are flagged and excluded from the bot's effective loadout.
- [ ] Two-handed weapon occupied Bag & Gear up backoff (`loadout.twohanded.armory_occupied_bag_and_gearup_backoff`): bot vacates a non-loadout item from `InvSlotType.Bag` to equip a two-handed weapon, and backs off cleanly if all slots are blocked by loadout-desired items.
- [ ] Two-handed weapon idle stowing & `TakeItem` survival (`loadout.twohanded.survives_idle_and_takeitem`): held two-handed loadout weapon is stowed into an empty `InvSlotType.Bag` slot during idle AI and stowed rather than dropped when `AIController.TakeItem` equips another item.
- [ ] Unreachable upgrade backoff (`loadout.upgrade.unreachable_backoff_terminates_gearup`): when a higher-quality upgrade is behind locked doors, failed navigation records backoff without clearing it so `Gear up` terminates cleanly.
- [ ] Unreachable candidate fallback (`loadout.upgrade.unreachable_falls_back_to_reachable_candidate`): when the highest-quality copy of an item is behind locked doors, the bot temporarily ignores that specific item and falls back to a reachable lower-quality copy in an accessible cabinet.
- [ ] Two-handed hand protection & atomic clearing (`loadout.twohanded.hands_protect_order_tool_and_no_partial_drop`): equipping a two-handed loadout item never drops an active-order tool from hand and never partially drops the other hand when either hand cannot be cleared.
- [ ] Fresh index & source transition wake (`loadout.gearup.fresh_index_and_source_transition_wake`): `Gear up` immediately refreshes `ItemIndex` so newly spawned items are found without entering backoff, and moving an already-indexed item from a character into a cabinet clears backoff and wakes waiting bots.
- [ ] Depleted vs quality no oscillation (`loadout.depleted_vs_quality_no_oscillation`): a bot carrying a full quality-0 oxygen tank ignores a 5% quality-2 tank and does not oscillate between `GeneralUpgrade` and `DepletedConsumableSwap`.
- [ ] Contained items preserved on upgrade/swap (`loadout.upgrade.preserves_contained_items`): upgrading a loaded weapon preserves its magazine inside the replacement, and swapping a wearable container (e.g., toolbelt to backpack) migrates contained items.
- [ ] Toolbox allowed & powered devices/ordnance blocked (`loadout.sources.toolbox_allowed_devices_blocked`): items inside a `toolbox` are allowed loadout sources, while batteries and explosives inside `underwaterscooter`, `sonarbeacon`, `headset` (when holding an inventory), and `railgunshell` are excluded.
- [ ] Busy bot does not starve Gear up (`loadout.reservation.busy_bot_does_not_starve_gearup`): a bot on a higher-priority order does not phantom-reserve a unique loadout item, allowing another bot's `Gear up` order to acquire it.
- [ ] Player takeover clears Gear up (`loadout.lifecycle.player_takeover_clears_gearup`): taking control of a gearing-up bot clears `Gear up` state and releases its item reservations via `GetPriority` / `ShouldSkipBotFast`.
- [ ] Non-diving Outer armor & plugin diving gear protection (`loadout.outer_armor_and_plugin_divinggear`): non-diving outer armor (`bodyarmor`) does not keep an emergency `divingmask` equipped indoors, and plugin `AIObjective` subclasses (`LootObjective`) keep an assigned `divingsuit` on.
- [ ] Multiplayer delete guard, editor edit preservation & Gear up cancel/sync (`loadout.networking.delete_guard_and_editor_sync`): deleting the last remaining loadout is blocked, identical loadout sync XML does not fire `LoadoutRegistry.Changed`, `RequestCancelGearUp` cancels active Gear up orders, and client-synced Gear up bot IDs round-trip cleanly.
- [ ] Non-weapon 2H conflicts, `guitar` exclusion & multi-order drop protection (`loadout.conflicts_and_multiorder_protection`): `guitar` is not flagged as a two-handed weapon or Backpack conflict, duplicate `extinguisher` entries cap to 1, duplicate `toolbelt` in General Items is excluded with a Backpack assigned, and secondary orders in `CurrentOrders` protect their tools from being dropped when pockets are full.
- [ ] Nested container cache invalidation (`loadout.cache.nested_container_invalidates_desired`): removing or inserting an item directly inside a bot's carried `toolbelt` (`ItemInventory`) immediately invalidates `DesiredCache` without waiting for the periodic scan.
- [ ] Front-assignment cache invalidation (`loadout.assignments.assign_front_invalidates_cache`): calling `LoadoutAssignments.AssignFront` immediately invalidates `ResolvedCache` so the new front loadout wins slot precedence.
- [ ] Item picker preserves existing count (`loadout.editor.picker_preserves_existing_count`): re-selecting an item already in the loadout in `LoadoutEditor` keeps its configured count instead of resetting it to 1.
- [ ] Gear up tooltip carried wearable parity (`loadout.gearup.tooltip_owned_wearable_not_listed_as_pickup`): a wearable already carried in a bot's pocket is claimed for the wearable slot and not listed as missing or under "Will pick up" in the Gear up tooltip.
- [ ] Reassign after empty clears abandon (`loadout.lifecycle.reassign_after_empty_clears_abandon`): switching a bot to an empty loadout and immediately reassigning a non-empty loadout on the same tick clears `Abandon` on the reused `LoadoutObjective` so `Gear up` stays active and fetches the item.
- [ ] Multi-slot wearable equips all required slots (`loadout.wearable.multislot_exosuit_equips_all_slots`): equipping a `clownexosuit` (`OuterClothes+RightHand`) while pockets are full of loadout items and `RightHand` holds a non-loadout screwdriver clears the occupied hand slot first and immediately equips the exosuit into both `OuterClothes` and `RightHand`.
- [ ] Dedicated Gear up mission badge icon (`loadout.gearup.dedicated_badge_icon`): the active Gear up crew-list mission badge uses `ExtendedCommandDefaults.GearUpIcon` rather than the shared `ExtendedCommandDefaults.MissionIcon`.
- [ ] Two-handed weapon `TakeItem` stowing without loadout (`loadout.twohanded.takeitem_stows_without_loadout`): vanilla `AIController.TakeItem` stows a held Bag-eligible two-handed weapon into an empty `InvSlotType.Bag` slot even when the bot has no loadout assigned.
- [ ] "Gear up" overrides idle work but yields to combat and self-preservation.
- [ ] Hovering "Gear up" on a bot lists the missing items it will pick up and the loadout(s) each item came from.
- [ ] Assignments survive save/load and respawn, and are removed when the bot is fired.
- [ ] Multiplayer: a client edit reaches the server and all clients.
- [ ] **Multiplayer editor, assignment, and Gear up sync (`loadout.mp_editor_assignment_gearup_sync`):** On a connected multiplayer client, creating and deleting a loadout, assigning it to a bot, and starting/cancelling Gear up round-trip through the dedicated server.
- [ ] **HUD editor buttons stay left-aligned (`smoke.hud_editor_buttons_left_aligned`, `mp.hud_editor_buttons_left_aligned`):** Bot Loadouts and Auto-Build HUD icons sit immediately after the vanilla Crew List / Command / Tab Menu buttons in singleplayer and on a connected multiplayer client.
- [ ] All strings, including chat lines, are localized in all 13 official Barotrauma languages.
