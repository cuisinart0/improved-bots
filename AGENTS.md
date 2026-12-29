# ImprovedBots Development Workflow

`ImprovedBots` is a pure C# Barotrauma plugin built on the `BaseBaroPlugin` architecture for extending Barotrauma's AI.

## Repository & Reference Paths
- **Solution:** `WindowsSolution.sln` (`SharedProject`, `ClientProject`, `ServerProject`, `ContentPackageBuilder`, `PluginToolbox`)
- **Build Config:** `BuildData.props` (`ModName`, `UsePublicizedAssemblies`) and `UserBuildData.props` (`ModDeployDir`)
- **Reference Codebases:** `..\Barotrauma` (Barotrauma source)

## Build & Workflow
- **Dev Setup:** `pwsh -NoProfile -ExecutionPolicy Bypass -File Scripts/setup.ps1` (also works with `powershell` 5.1) or `mise run setup` (checks WinGet, Git, `mise`, PowerShell 7+, .NET SDK/Runtime >= 8.0, Windows Build >= 19041, and `UserBuildData.props`; supports `--check` / `-CheckOnly` and `--yes` / `-Yes` to install missing tools via `winget`).
- **Build:** `pwsh -NoProfile -ExecutionPolicy Bypass -File build.ps1 [-StopGame] [-NoDeploy]` (`-StopGame` closes `Barotrauma.exe` before deploying to `LocalMods`; `-NoDeploy` compile-checks to `bin\TempDeploy` while the game is running).
- **Localization:** All user-facing text must be localized across all 13 Barotrauma languages (see `.agents/rules/localization.md`).
- **Changelog:** Always update `CHANGELOG.md` under `## [Unreleased]` for any bugfix, feature change, or new feature; not needed for cleanups or nits (see `.agents/rules/changelog.md`).
- **Feature Specs:** Feature specifications live under `docs/features/`. Update the matching file when extending a feature or adding test scenarios (see `.agents/rules/feature-specs.md`).
- **In-Game Testing:** Verify features through `DebugBridge` (`POST /test`) on `DevSandbox`; read [TESTING.md](TESTING.md) before writing or running tests, and always shut down `Barotrauma` when done unless the user asked to keep it open (see `.agents/rules/testing.md`).
- **In-Game Prerequisites:** **ImprovedBots** enabled in **Settings -> Mods**, and **Pause on Focus Lost** unchecked.

## Skills

Workspace skills under `.agents/skills/` cover the interactive game loop:
- `launch` — launch/restart Barotrauma visibly via Steam, advance past startup prompts, and wait for `DebugBridge`.
- `screenshot` — capture a PNG screenshot of the visible Barotrauma window.
- `debug-bridge` — `DebugBridge` endpoints (`http://127.0.0.1:17777/` Client, `17778` Server) and PowerShell test commands (`/quickstart`, `/command`, `/characters`, `/status`).