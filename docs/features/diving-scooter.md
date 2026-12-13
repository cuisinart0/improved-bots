# Underwater Scooter Safety (`Restrict Bot Underwater Scooters Near Sub`)

Prevents AI bots from equipping or running underwater scooters while inside or within the configured distance (default **10 m**, `1000` display units) of the submarine's world-space AABB, so vanilla Barotrauma's obstacle-free scooter steering does not drive bots straight into the hull, ballast, or turrets.

## Decisions

| Topic | Decision |
| --- | --- |
| Independence | Completely standalone feature under `Core/DivingScooter/` and `DivingScooter/` with zero coupling to `LootCorpses`, `Loadout`, or `AutoBuild`. Applies to all `AIObjectiveGoTo` movement (loot orders, follow orders, exterior repairs, etc.). |
| Clearance threshold | Default **10 m** (`1000` display units, configurable from **1–100 m** in `1 m` steps) measured from the nearest point on `Submarine.MainSub.GetDockedBorders(ignoreOutposts: true)`. |
| Setting | Registered on Barotrauma's native `ISettingsService` (**Settings → Mod Settings → ImprovedBots**) using `BooleanSetting` (`improvedbots.scooter.restrictnearsub`, default `true`) + `FloatSetting` slider (`improvedbots.scooter.mindistance`, `10 m` – `100 m`, step `5 m`, default `10 m`, `SyncMode = SettingSyncMode.ServerAuthority`, requires `ManageBotTalents` or server owner in MP). |
| Vanilla patch | Lightweight prefix on `AIObjectiveGoTo.Act(float)` using cached `AccessTools.FieldRefAccess` (`useScooter`, `checkScooterTimer`) — zero allocations and no `Item.ItemList` scans. While within clearance, clears `useScooter`, sets `checkScooterTimer = 0.25f`, and stows any pocket scooter held in `LeftHand`/`RightHand` back into `InvSlotType.Any`. |
| Cleanup | `DivingScooterVanillaPatches.Remove()` and `DivingScooterSettings.Dispose()` clean up cleanly on plugin unload. |

## Architecture

| Layer | File | Responsibility |
| --- | --- | --- |
| Core | `SharedSource/Core/DivingScooter/DivingScooterConfig.cs` | Pure constants (`10 m` default / `1–100 m` slider) and AABB clearance math. |
| Shared | `SharedSource/DivingScooter/DivingScooterSettings.cs` | Registers `BooleanSetting` (`improvedbots.scooter.restrictnearsub`) on `ISettingsService` with server authority & MP sync. |
| `Harmony` | `SharedSource/DivingScooter/DivingScooterVanillaPatches.cs` | Harmony prefix on `AIObjectiveGoTo.Act(float)` enforcing the clearance guard and hand-slot stowing. |
| Tests | `Tests/DivingScooter/DivingScooterConfigTests.cs` | Unit tests for defaults and 25 m AABB clearance math. |
| Scenarios | `SharedSource/Testing/Scenarios/DivingScooterScenarios.cs` | Live scenario `divingscooter.restrict_near_sub` on `Dugong`. |

## Localization Keys (All 13 Official Barotrauma Languages)

| Key | English Text |
| --- | --- |
| `improvedbots.scooter.settings.restrictnearsub` | `Restrict Bot Underwater Scooters Near Sub` |
| `improvedbots.scooter.settings.restrictnearsub.tooltip` | `Prevents bots from using underwater scooters while within the configured distance of the submarine so they don't get stuck against the hull.` |
| `improvedbots.scooter.settings.mindistance` | `Bot Underwater Scooter Min Distance` |
| `improvedbots.scooter.settings.mindistance.tooltip` | `Minimum distance from the submarine (in meters) before bots are allowed to use underwater scooters.` |

## Test Cases

### Unit Tests (`Tests/DivingScooter/`)
- [x] `DivingScooterConfigTests`: verifies defaults (`true`, `10 m == 1000`, `1–100 m` clamping) and AABB clearance math inside bounds, within 10 m, on the 10 m boundary, and outside 10 m (including diagonal corners).

### Live In-Game Scenarios (`DivingScooterScenarios`)
- [ ] **`divingscooter.restrict_near_sub`:** Spawns a suited bot outside `Dugong` within the configured clearance carrying a charged `underwaterscooter`, orders it `10 m` away, and asserts the bot keeps the scooter unequipped while within the clearance zone.
