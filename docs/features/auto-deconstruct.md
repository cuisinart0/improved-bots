# Auto Deconstruct

## Overview
Adds four settings to Barotrauma's native Mod Settings menu:
1. **Auto-Deconstruct Empty Ammo Boxes** (`improvedbots.autodeconstruct.emptyammoboxes`, default `false`) — automatically marks empty turret ammo boxes in `Item.DeconstructItems` so bots with the vanilla cleanup/deconstruct order handle deconstructing them.
2. **Empty Ammo Box Filter** (`improvedbots.autodeconstruct.excludedammoboxes`, default excludes Sarissa items) — opens the reusable item filter modal (`ItemFilterModal`) to exclude specific empty ammo box types from auto-deconstruction (with **Allow all** / **Exclude all** buttons).
3. **Auto-Deconstruct Delivery Crates** (`improvedbots.autodeconstruct.deliverycrates`, default `false`) — automatically marks store-delivered crates (even when they still contain items) and empty item delivery crates in `Item.DeconstructItems` so bots with the vanilla cleanup/deconstruct order handle deconstructing them.
4. **Delivery Crate Filter** (`improvedbots.autodeconstruct.excludedcrates`, default excludes Sarissa items) — opens the reusable item filter modal (`ItemFilterModal`) to exclude specific delivery crate types from auto-deconstruction (with **Allow all** / **Exclude all** buttons).

All settings use `SettingSyncMode.ServerAuthority` and require `BotPermissions.CanManageBots(client)` in multiplayer.

## Eligibility Rules
- **Empty Ammo Boxes**: Items on the crew's allowed submarines (`Submarine.MainSub` and connected same-team subs) with tag `ammobox` and `Condition <= 0f`.
- **Delivery Crates**: Items on the crew's allowed submarines with tags `crate` and `allowcleanup`, without `cargomission`, that either:
  - Are store-delivered crates (`CampaignInteractionType == CampaignMode.InteractionType.Cargo`, remembered by item ID in `StoreDeliveryCrateIds` until removed or picked up by a player), even when they still contain items; or
  - Have an empty `OwnInventory`.
- **Common Guards**:
  - `AllowDeconstruct` must be `true`, and item must not require another item to deconstruct.
  - Item must not be ignored (`OrderedToBeIgnored`, `NonInteractable`, `NonPlayerTeamInteractable`, `IsHidden`), inside a `Deconstructor` or `Fabricator`, held/owned by a character (unless already auto-marked and currently carried by a bot), or in a burning hull.

## Architecture
- `Core/AutoDeconstruct/AutoDeconstructConfig.cs` — Defaults and scan interval.
- `Core/Common/ItemExclusionList.cs` — Shared normalization, serialization, and default-exclusion rules (Sarissa items).
- `UI/ItemFilterModal.cs` — Shared modal dialog used by both Auto-Build ingredient filtering and Auto-Deconstruct delivery crate filtering.
- `Settings/ExcludedItemsSetting.cs` — Reusable server-authoritative Mod Settings entry opening `ItemFilterModal` for empty ammo box and delivery crate exclusions.
- `AutoDeconstruct/AutoDeconstructSettings.cs` — Registers the settings in `ISettingsService` and provides testing overrides.
- `AutoDeconstruct/AutoDeconstructCoordinator.cs` — Scheduled every `2.0s` via `UpdateScheduler` (`TaskScope.InRound | TaskScope.Authority`), queries `ItemIndex` by tag, and marks/unmarks eligible items in `Item.DeconstructItems` so vanilla cleanup/deconstruct orders handle them and won't put them back on shelves.

## In-Game Test Scenarios
- `autodeconstruct.empty_ammo_box` — Verifies an empty `coilgunammobox` is auto-marked in `Item.DeconstructItems` and deconstructed by a bot with the vanilla `deconstructitems` order while leaving a full `coilgunammobox` unmarked and untouched.
- `autodeconstruct.delivery_crate` — Verifies an empty `metalcrate` is auto-marked in `Item.DeconstructItems` and deconstructed by a bot with the vanilla `deconstructitems` order while leaving a non-empty `metalcrate` and a `cargomission`-tagged `metalcrate` unmarked and untouched.
- `autodeconstruct.store_crate` — Verifies a store-delivered `metalcrate` (`CampaignMode.InteractionType.Cargo`) is auto-marked in `Item.DeconstructItems` and deconstructed even while containing an item (preserving its contents), while a regular non-empty storage `metalcrate` remains unmarked and untouched.
- `autodeconstruct.excluded_ammo_box` — Verifies an excluded empty ammo box type is never auto-marked or deconstructed while an allowed empty ammo box type is auto-marked and deconstructed.
- `autodeconstruct.excluded_crate` — Verifies an excluded delivery crate type is never auto-marked or deconstructed while an allowed crate type is auto-marked and deconstructed, and verifies default exclusion of Sarissa items.
