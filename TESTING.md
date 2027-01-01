# In-Game Testing

Detailed guidance for writing and running in-game tests (`POST /test` via `DebugBridge`). Run them with `mise run game:tests [--name ...] [--prefix ...]` (list with `mise run game:tests:list`); the `debug-bridge` skill documents the long-poll loop and options. See also the `launch` and `screenshot` skills under `.agents/skills/`.

## Multiplayer client suite

- `mise run game:mp:tests` starts a local `DedicatedServer`, launches the client, connects to `127.0.0.1:27015`, starts a Dugong sandbox round, and runs `MultiplayerClientOnly` scenarios (`Scripts/run_mp_game_tests.ps1`).
- Mark a scenario `MultiplayerClientOnly = true` when it must run on a connected client. Singleplayer and dedicated-server runs skip those scenarios unless they are requested by exact name.
- Multiplayer-client scenarios call `ctx.RequireMultiplayerClientRound()` and must not spawn entities; the dedicated server owns the round.
- The suite covers join snapshots plus client/server round trips: `mp.join_sync`, `mp.hud_editor_buttons_left_aligned`, `autobuild.mp_editor_client_edit_sync`, `autobuild.mp_config_preset_roundtrip`, `loadout.mp_editor_assignment_gearup_sync`, `loot.mp_looter_and_tag_sync`, `loot.mp_active_mission_sync`, `mineresources.mp_command_sync`, `lootcorpses.mp_command_sync`, `settings.mp_loot_range_sync`, `settings.mp_awayteam_hidden`, `settings.mp_autobuild_grace_gated`, `loot.mp_hear_range_rejects_order`, `mp.disconnect_clears_session`, and `loot.mp_join_mid_mission_sync`.
- After the round starts, the MP runner calls server DebugBridge `POST /stabilize` so the sandbox is godmoded, crew stay alive, and hostiles are removed. Disconnect/reconnect scenarios leave the multiplayer session (main menu or server list), dismiss vanilla permission/cheat popups, join the still-running dedicated-server round, and wait until the client is in-game. If a reconnected issuer cannot hear the target bot, the scenario asks `POST /bringplayer`. Hear-range rejection asks the server DebugBridge (`POST /isolatehear` / `POST /restorehear`) to drop radios and move the issuer out of voice range.
- Loot tagging needs an off-sub item; the client scenario asks the server DebugBridge (`POST /spawnoutside`) to spawn one, then removes it on cleanup.

## Scenario setup

- Set `RequiredSub = "Dugong"` (a `SubmarineInfo.Name`) on a `GameTest` when it needs a specific sub. If a different sub (or no round) is loaded, the runner restarts a DevSandbox round with it first (via the vanilla `mainmenu` teardown + `QuickStart`, fixed seed) and waits a few frames. Singleplayer client only; on the server the scenario fails if the sub doesn't match. Scenarios in one run are grouped by sub to minimize restarts; scenarios with no `RequiredSub` run first on whatever is loaded.
- The runner calls `SandboxStabilizer.Stabilize()` before every scenario (cheats on, main sub godmode, walls repaired, hulls drained, onboard fabricators/deconstructors sped up ~50× so craft waits stay short)
- Spawn scenario items inside an accessible `ItemContainer` (and spawn temp bots at that container) rather than loose on the floor, avoiding sub-drift, hatches, and vanilla `AIObjectiveCleanupItems`.
- Check both `Inventory.CanProbablyBePut(prefab)` and `EmptySlotCount >= needed` when picking a container; `securesteelcabinet` reports empty `mobilecontainer` slots even when main slots are full.
- Spawn world items sub-relative (`Hull.FindHull(pos)?.Submarine`) and wait until temp bots have non-null `Submarine` and `CurrentHull` before evaluating AI.
- Use `ctx.SpawnCrewBot(...)` for temporary crew bots so they spawn with an `idcard` in their Card slot (required by `Door.HasAccess` for `doorwbuttons`) and zero `WaitTimer`, with automatic cleanup.

## AI behavior pitfalls

- Don't test protected tools in hands during `AIObjectiveIdle` (vanilla `UnequipUnnecessaryItems` drops/unequips them); put them in pockets with a matching active order (e.g. `fixleaks` for `weldingtool`).
- Fill inventories with non-stackable items (e.g. `wrench`) when testing inventory-full drop logic.

## Outside navigation (`outsidenav.*`)

- Synthetic cave/ice geometry is spawned into `Level.Loaded.ExtraWalls` (`LevelWall` for permanent rock, `DestructibleLevelWall` for ice). Always `Dispose` + remove from `ExtraWalls` in `ctx.OnCleanup`.
- Ice walls mirror vanilla `Level.CreateIceChunk`: local (relative) vertices, then set `Body.Position` (sim units) and `Cell.Translation` (display units); keep `BodyType.Static` so slabs don't drift.
- Prefer Mine Resources for ice breakthrough (cutter borrow already proven); Loot for pure detours / unreachable sealed targets (`allowScooter: false`, no cutter).
- Run with `mise run game:tests --prefix outsidenav.`.

## Cleanup & diagnostics

- Prefer `ctx.SpawnCrewBot(...)` / `ctx.SpawnItem(...)` so removal is registered automatically; otherwise always register `ctx.OnCleanup(...)` for temp bots, items, presets, and assignments.
- Temp crew bots are removed from `CrewManager` (including the crew list) and despawned via `Entity.Spawner` at scenario end; the runner flushes the spawn/remove queue so they are gone before the next scenario.
- Inspect `ModData\ImprovedBots\test_run.log` for live failure traces.
