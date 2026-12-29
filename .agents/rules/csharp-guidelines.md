---
trigger: glob
globs: "**/*.cs"
description: "C# hot-path performance constraints and runtime lifecycle edge cases for ImprovedBots."
---
# C# Performance & Lifecycle Guidelines

## Performance (Hot Paths)
- Never allocate, clone presets, run LINQ, or scan `Item.ItemList` / full inventories inside per-frame update loops or Harmony patches on frequently queried AI/inventory getters (`KeepDivingGearOn`, `AllowAutomaticItemUnequipping`, `IsValidTarget`, etc.).
- Schedule periodic work through `UpdateScheduler` (with per-character staggering), query `ItemIndex`, and use O(1) per-bot caches invalidated on state/inventory changes.

## Lifecycle & Edge Cases
All features must explicitly handle these runtime transitions:
- **Death, revive & entity removal:** Immediately release reservations, caches, and active objectives on `Character.Kill` / `Character.Remove`; resume cleanly on revive or respawn.
- **Crew firing & renames:** Clear live bot state immediately on `CrewManager.RemoveCharacterInfo` (before the bot despawns next round), broadcast removals in multiplayer, and key per-crew data by `CharacterInfo.GetIdentifierUsingOriginalName()`.
- **Leaving the sub / undocking / player takeover:** Clear sub-bound tasks and temporary orders when a bot exits its allowed sub(s) (open water, outposts, wrecks, undocked shuttles) or becomes player-controlled.
- **Round transitions & campaign saves:** Persist via `PluginCampaignSaveDelegate` / `PluginCampaignLoadDelegate`, prune permanently dead or removed crew, and close open modal UIs on `PluginRoundEndedDelegate`.
- **Multiplayer disconnect & reconnect:** Re-sync full state on `PluginClientJoinedRoundDelegate`; on client disconnect (`GameClient.Quit`), close modals, clear server-synced session state, and reload local presets from disk so singleplayer data is never overwritten.
