---
name: launch
description: Launch Barotrauma visibly into the user's desktop session via Steam, advance past the "Press any key to continue" and mod approval prompts if needed, and wait until DebugBridge is ready.
---

# Launch Barotrauma

Starts or restarts Barotrauma visibly via Steam, advances past startup and mod approval prompts, and waits until `DebugBridge` (`http://127.0.0.1:17777`) is ready. Requires Steam (`steam.exe`) to be running.

> Do not read `scripts/launch.ps1` unless there is a problem, to save context.

## Usage

Run from the repository root (`c:\src\improved-bots`):

```powershell
# Launch (or attach to running instance) and wait for DebugBridge
pwsh -NoProfile -ExecutionPolicy Bypass -File .agents\skills\launch\scripts\launch.ps1

# Stop any running Barotrauma first, launch fresh, and save a screenshot if it fails
pwsh -NoProfile -ExecutionPolicy Bypass -File .agents\skills\launch\scripts\launch.ps1 -Restart -ScreenshotOnFail "$env:TEMP\baro_fail.png"
```

## Parameters
- `-Restart`: Stops any running `Barotrauma` process before launching.
- `-TimeoutSeconds` (default `45`): Maximum seconds to wait for `http://127.0.0.1:17777/health`.
- `-ScreenshotOnFail`: Optional PNG path to capture the `Barotrauma` window if `DebugBridge` does not become ready before timeout.

Outputs JSON to stdout (`ready`, `elapsedSeconds`, `pid`, `lastScreenState`, `actionsTaken`, `status`).

## Cleanup

Always shut down Barotrauma when you finish your in-game testing or inspection session (unless the user explicitly asked to leave it running):

```powershell
Get-Process -Name Barotrauma -ErrorAction SilentlyContinue | Stop-Process -Force
```
