---
trigger: glob
globs: "**/Testing/**/*.cs, TESTING.md"
description: "In-game DebugBridge testing rules, cleanup requirements, and TESTING.md reference."
---
# In-Game Testing

- Features are verified in a running game through `DebugBridge` (`POST /test`) on a `DevSandbox` sub (auto-stabilized before each scenario).
- Tests must clean up everything they spawn via `ctx.OnCleanup(...)`.
- Read [TESTING.md](TESTING.md) before writing or running in-game tests for scenario setup, AI pitfalls, and diagnostics.
- Always shut down `Barotrauma` when finished running in-game tests (unless the user explicitly asked to keep the game open): `Get-Process -Name Barotrauma -ErrorAction SilentlyContinue | Stop-Process -Force`.
- Multiplayer-client scenarios run through `mise run game:mp:tests`, which also starts and stops `DedicatedServer` unless `-KeepOpen` is passed.
