# Mod Settings Master Toggles (`mod-settings`)

Master enable/disable toggles in **Settings → Mod Settings → ImprovedBots** (changes take effect next round) for major features: **Loadout**, **Auto-Build**, **Loot / Loot Corpses** (shared toggle), **Mine Resources**, and **Away Team** (implemented via `FeatureEnableLatch` and `FeatureGateRules` under `SharedProject/Core/Settings/`).

Each master toggle latches at round start so changing a setting mid-round takes effect on the next round rather than tearing down active jobs mid-mission, while changes between rounds apply immediately. When a master toggle is unchecked, its child settings in Mod Settings are greyed out (`IsAllowedToSet`), new missions/assignments are blocked, and cancel/recall commands plus cross-feature `ItemReservationManager` claims remain active so leftover work can still finish or be cancelled cleanly. Covered by unit tests in `Tests/Settings/FeatureEnableLatchTests.cs`.

Live multiplayer coverage includes `settings.mp_loot_range_sync`, which changes the server-authoritative Loot Range on a connected client and checks that the dedicated server applied it; `settings.mp_awayteam_hidden`, which checks that Away Team settings stay hidden in multiplayer; and `settings.mp_autobuild_grace_gated`, which checks that the Auto-Build grace slider is greyed out while the Auto-Build master toggle is off.
