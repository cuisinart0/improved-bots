---
name: debug-bridge
description: Interact with a running DEBUG build of ImprovedBots over the local HTTP DebugBridge (status, characters, console commands, and DevSandbox quickstart).
---

# ImprovedBots HTTP DebugBridge

Local loopback HTTP bridge in `#if DEBUG` builds (`http://127.0.0.1:17777/` on Client, `http://127.0.0.1:17778/` on Server). Use the `launch` skill first if Barotrauma is not running or `GET /health` is not responding.

> Do not read `Scripts/run_game_tests.ps1` unless there is a problem, to save context.

## Usage

```powershell
# Start a sandbox round from the main menu
Invoke-RestMethod -Method Post -Uri http://127.0.0.1:17777/quickstart -ContentType "application/json" -Body '{"sub":"Dugong","fixedSeed":true,"difficulty":50}' -TimeoutSec 20

# Inspect crew & AI objectives
Invoke-RestMethod http://127.0.0.1:17777/characters

# Run in-game scenario tests (`smoke.*`, `loadout.*`, `lootcorpses.*`, `mineresources.*`, …)
pwsh -NoProfile -ExecutionPolicy Bypass -File Scripts/run_game_tests.ps1 -Prefix smoke.
```

`mise.toml` also wraps the test runner: `mise run game:tests:list`, `mise run game:tests`, `mise run game:tests --name smoke.round.bot,loadout.quality.upgrade`, `mise run game:tests --prefix smoke.,loadout.`. Multiplayer-client scenarios run with `mise run game:mp:tests` (all `MultiplayerClientOnly` scenarios by default).

## Parameters (`run_game_tests.ps1`)
- `-List`: Print registered scenario names and descriptions without running.
- `-Name`: Comma-separated exact scenario names (combines with `-Prefix`; env: `NAMES`).
- `-Prefix`: Comma-separated scenario name prefixes (env: `PREFIX`).
- `-Port` (default `17777`): Bridge port (`17778` for Server).
- `-WaitSeconds` (default `25`, max `120`): Per long-poll request timeout.
- `-MaxSeconds` (default `1800`): Overall run timeout.

Exit codes: `0` all passed, `1` any failed, `2` bridge error or overall timeout. See [TESTING.md](../../../TESTING.md) for scenario setup details.

## Endpoints
- `GET /health` — bridge status and available endpoints.
- `GET /status` — session state (`target`, `loadingScreenOpen`, `isSingleplayer`, `isMultiplayerClient`, `hasSession`, `isRunning`, `roundDuration`, `characterCount`; client also reports `isConnected`, `inLobby`).
- `GET /characters` — active characters (`id`, `name`, `species`, `isDead`, `isPlayer`, `isBot`, `aiType`, `currentOrder`, `currentObjective`).
- `POST /command` — execute a Barotrauma console command on the main thread (JSON `{"command":"..."}` or plain text).
- `POST /quickstart` *(Client only)* — start a `DevSandbox` round from the main menu (`{"sub":"Dugong","fixedSeed":true,"difficulty":50}` or empty body for random sub).
- `POST /connect` *(Client only)* — connect to a local dedicated server from the main menu or server list (`{"endpoint":"127.0.0.1:27015"}` or empty body for the default). DEBUG client builds also auto-close vanilla Permissions Changed and Cheats Enabled dialogs so they cannot stall automated joins.
- `POST /disconnect` *(Client only)* — quit the current multiplayer session.
- `POST /startround` *(Server only)* — select sandbox + sub and start a round (`{"sub":"Dugong"}` or empty body for Dugong).
- `POST /stabilize` *(Server only)* — stabilize the sandbox, godmode crew/player characters, and remove hostiles.
- `GET /modstate` *(Server only)* — server-authoritative ImprovedBots snapshot (`lootRange`, `autoBuildEnabled`, `autoBuildEntryCount`, `loadoutCount`, `taggedLootCount`).
- `POST /spawnoutside` *(Server only)* — queue a pickable item just outside the main sub (`{"prefab":"weldingfueltank"}`).
- `POST /removeentity` *(Server only)* — queue removal of an entity by id (`{"id":123}`).
- `POST /isolatehear` *(Server only)* — drop equipped radios and teleport the connected player out of voice range of a crew bot.
- `POST /restorehear` *(Server only)* — restore the player position and dropped radios from `/isolatehear`.
- `POST /bringplayer` *(Server only)* — teleport the connected player to a crew bot (`{"id":123}` or empty body for the first living Team1 bot).
- `GET /commandmenu` *(Client only)* — inspect the open `CrewManager` radial command menu (`isOpen`, `targetCharacterId`, `targetCharacterName`, `targetIsBot`, `returnNodeHotkey`, `optionNodes`).
- `POST /commandmenu/open` *(Client only)* — open the radial command menu (defaults to first alive bot; optional JSON `{"id": 123}`, `{"name": "..."}`, or `{"character": "bot"|"player"|"none"}`).
- `POST /commandmenu/click` *(Client only)* — click a node in the open radial command menu (`{"hotkey": 6}`, `{"index": 0}`, or `{"return": true}`).
- `POST /commandmenu/close` *(Client only)* — close the radial command menu.
- `GET /chat` *(Client only)* — read recent chat messages from the active `ChatBox`.
- `GET /test` — list scenarios, `isRunning`, and `lastReport`; supports `?wait=N` (max `120`) long-polling while a run is in progress.
- `POST /test` — run scenarios (`?wait=N`, default `25`, max `120`, `0` immediate); optional body: empty for all, plain text name, or JSON `{"name":"...","names":[...],"prefix":"...","prefixes":[...]}`. Returns `200` with `GameTestReport`, `202` with `{running, progress}`, or `409` if already running; logs to `ModData\ImprovedBots\test_run.log` (`test_run_server.log` on Server).
