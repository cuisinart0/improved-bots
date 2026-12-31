# Auto-Refill Reactor (`auto-refill-reactor`)

Allows idle, unassigned bots to automatically refill powered-on reactors that are out of or critically low on fuel, toggled via **Settings → Mod Settings → ImprovedBots → Reactor → Auto-Refill Reactor** (disabled by default, server-authoritative in multiplayer).

## Polling & Eligibility
- Driven by a 2-second `ScheduledTask` (`autorefillreactor.tick`) registered with `UpdateScheduler` under `TaskScope.InRound | TaskScope.Authority`.
- Uses `ItemIndex.FindReactors()` (captured before the `Pickable` filter) and `ItemIndex.FindByTag(Tags.ReactorFuel)` so scans never walk `Item.ItemList`.
- Only considers reactors aboard `Submarine.MainSub` and connected friendly non-outpost subs that are:
  - powered on (`PowerOn == true`) and not broken (`Condition > 0`),
  - interactable, not hidden, and not in a hull with active fires or enemies,
  - not reserved in `AutoRefillReactorCoordinator.ReactorReservations`,
  - not actively operated by a bot (`AIObjectiveOperateItem`) or selected by a player,
  - at or below `AutoRefillReactorConfig.LowFuelThresholdPercent` (10% total remaining condition) with either a free slot or at least one empty (`Condition <= 0`) rod to swap out.

## Bot & Fuel Selection
Pure selection rules live in `SharedProject/SharedSource/Core/AutoRefillReactor/`:
- `AutoRefillReactorPlanner.SelectBestBot` prefers a bot already carrying a usable spare fuel rod (excluding rods inside diving suits/exosuits), then one not busy with another mod objective, then closest to the reactor, then lowest bot ID.
- Eligible bots must be alive, bot-controlled, `Team1`, not escorted, conscious, have usable hands, be aboard an allowed sub, not be on the Away Team, and have current objective priority below `AutoRefillReactorObjective.RefillPriority` (45f, below orders at 50f and emergencies).
- `AutoRefillReactorPlanner.SelectBestFuelRod` checks the chosen bot's inventory first, then indexed world fuel rods (excluding characters, reactors, fabricators, deconstructors, hazardous hulls, `LoadoutCoordinator.Reservations`, and `AutoBuildCoordinator` reservations). Prefers matching the existing rod prefab, then highest condition, then closest distance, then lowest item ID.

## Reservations & Lifecycle
- Both the reactor claim (`AutoRefillReactorCoordinator.ReactorReservations`) and fuel-rod claim (`LoadoutCoordinator.Reservations`) are backed by the generic thread-safe TTL `ReservationTable` (`45s` TTL, renewed every `5s` while active).
- If fuel-rod reservation fails after claiming the reactor, the reactor reservation is released immediately.
- Once in range with the fuel rod, `AutoRefillReactorObjective` removes any empty rods (`Drop` + `StoreItem`), inserts the fresh rod into the reactor container, and releases both reservations. If the reactor is already refilled before arrival, any carried rod is stored back and reservations are released.
- Harmony patches on `Character.Kill`, `Character.Remove`, and `CrewManager.RemoveCharacterInfo`, plus round-end and tick pruning (leaving the sub, death, player takeover, Away Team join), immediately cancel active objectives and release reservations.
