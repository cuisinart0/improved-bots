# Mine Resources

Order a crew bot to gear up, swim outside the submarine, harvest nearby mineral ores and aquatic plants, and bring them back inside.

## Overview
- **Menu entry:** Extended command menu (lightbulb) → **Mine resources** (click again while active to recall).
- **Targets:** World-space mineral ores (`ore` tag + `LevelResource`) and, when enabled, harvestable wild plants (`plant` tag + `Pickable`) within the configured range of the submarine's bounds.
- **Gear management:** Automatically borrows an available fueled plasma cutter (and charged diving scooter, if enabled) from allowed sub storage before heading out, refuels the cutter from spare oxygen tanks in inventory if needed (never firing welding fuel), parks and re-grabs two-handed cargo scooters neutrally buoyant beside the bot while cutting attached ores (monitoring drift and prioritizing recovery before returning or escaping), and returns borrowed gear to its origin container on completion.
- **Voicelines:** Bots announce in chat when heading out, if no resources/cutter/suit/space are available, when recalling due to full inventory, empty cutter oxygen, low air/health, or when no more reachable resources remain, and when dropping off mined cargo.

## Mod Settings
- **Resource Mining Range** (`10–300 m`, default `100 m`): Maximum distance from the submarine bounds to search for ores and plants.
- **Grab Diving Scooter (Mining)** (default `true`): Borrow a charged diving scooter before swimming out and return it afterward.
- **Harvest Plants While Mining** (default `true`): Also collect nearby wild aquatic plants alongside ores.

## Architecture
- `SharedProject/SharedSource/Core/MineResources/` — pure C# configuration, TTL reservation table (`ResourceReservationManager`), and nearest-target selector (`ResourceTargetSelector`).
- `SharedProject/SharedSource/MineResources/` — `MineResourcesSettings`, `MineResourcesNetworking`, `MineResourcesHelpers`, `MineResourcesCoordinator`, `MineResourcesObjective`, `MineResourcesVanillaPatches`.
- `ClientProject/ClientSource/MineResources/MineResourcesMenu.cs` — extended radial command menu registration and dynamic tooltip.
- Reuses `LootCorpsesHelpers`, `LootItemSelector`, and `SubClearanceNavigator` for sub bounds, stack-preferring inventory placement, diving suit stowing, dry-hull selection, and hull clearance navigation.
