# Update Scheduler (`scheduler`)

Status: **Implemented** — Core & integration verified via `test.ps1`; live `scheduler.interval` scenario added (`POST /test`).

## Overview

A shared service that lets features run work on a **fixed interval** (e.g. "scan for loadout items every 2 s") instead of every frame, from a **single** Harmony hook. Loadout is the first consumer, and other features can register their own tasks.

## Why a new feature

There is nothing reusable in the codebase today. The only per-frame hook is the private `GameMain.Update` postfix in [DebugBridge.cs](file:///c:/src/improved-bots/SharedProject/DebugBridge.cs#L64-L98), which only drains a main-thread queue. Barotrauma's own AI timers (`AIObjective`, `HumanAIController` update intervals) are per-objective and private, so features can't share them.

## Goals

- One `GameMain.Update` postfix owned by the scheduler. Features never patch the update loop themselves.
- Interval-based tasks driven by game `deltaTime`. They don't run while the game is paused and they follow the game's time scale.
- **Per-character staggering**, so 10 bots on a 2 s interval run one bot every ~0.2 s instead of all 10 on the same frame.
- **Scopes**, so a task only runs where it should (in-round only, authority only, client only, always).
- **Wake on demand**, so a task can run on the next tick (e.g. right after a loadout is assigned) without waiting for its interval.
- Exceptions are isolated per task and logged once (throttled), so one broken feature can't stall the others.
- Disposable handles, so features clean up on plugin unload.

## API (proposed)

```csharp
// Global task: runs once per interval.
IDisposable h = UpdateScheduler.Register(new ScheduledTask
{
    Id       = "loadout.index",
    Interval = 2f,                          // seconds of game time
    Scope    = TaskScope.InRound | TaskScope.Authority,
    Run      = elapsed => ItemIndex.Rebuild(),
});

// Per-character task: each bot gets its own phase offset across the interval.
IDisposable h2 = UpdateScheduler.RegisterPerCharacter(new CharacterTask
{
    Id       = "loadout.scan",
    Interval = 2f,
    Scope    = TaskScope.InRound | TaskScope.Authority,
    Filter   = c => c.IsBot && !c.IsDead && LoadoutAssignments.Has(c),
    Run      = (character, elapsed) => LoadoutObjective.Evaluate(character),
});

UpdateScheduler.Wake("loadout.scan");              // whole task on next tick
UpdateScheduler.Wake("loadout.scan", character);   // one character on next tick
```

| Scope flag | Meaning |
| --- | --- |
| `Always` | Every frame the update loop runs, including menus (e.g. DebugBridge queue). |
| `InRound` | `GameMain.GameSession?.IsRunning == true` and not paused. |
| `Authority` | Singleplayer, or server in multiplayer. This is where AI and inventory logic belongs. |
| `ClientOnly` | Client build only (UI refresh, etc.). |

Intervals can be changed at runtime (`task.Interval = x`) so they can later be exposed as a setting.

## Shared item index (recommended companion)

Scanning `Item.ItemList` once per bot gets expensive. Instead, a single global task rebuilds a lightweight **item index** per interval: prefab id → items, with position, hull, container and owner. The per-character tasks then query that index. Other features (e.g. "find nearest X") can reuse it.

## Files (proposed)

| File | Responsibility |
| --- | --- |
| `SharedProject/Scheduling/UpdateScheduler.cs` | Harmony postfix on `GameMain.Update(GameTime)`, task list, accumulation, scopes, wake, error isolation. |
| `SharedProject/Scheduling/ScheduledTask.cs` | `ScheduledTask`, `CharacterTask` and `TaskScope` definitions. |
| `SharedProject/Scheduling/ItemIndex.cs` | Optional shared item index, rebuilt by a scheduled task. |

`Plugin` initializes the scheduler before other features and disposes it last (`UnpatchSelf`, clears tasks). The DebugBridge main-thread queue can optionally migrate to an `Always` task, so there is only one update patch.

## Loadout usage

- `loadout.index`: global, 2 s. Rebuilds the item index.
- `loadout.scan`: per character, 2 s, staggered. Diffs the inventory against the effective loadout and queues a fetch objective if something is missing.
- `Wake` is called on assignment change, loadout edit, round start and character inventory change.
- Backoff: if no source is found for an item, that item is skipped for N scan cycles to avoid spam.

## Test Cases

- [ ] A task with a 2 s interval fires about every 2 s of game time and doesn't fire while paused.
- [ ] 10 bots on the same per-character task are spread across frames, not all on one frame.
- [ ] `Wake` runs the task on the next tick.
- [ ] A throwing task logs once and doesn't block other tasks.
- [ ] `Authority` tasks don't run on multiplayer clients.
- [ ] Plugin unload removes the patch and all tasks, and a reload doesn't double-register them.
