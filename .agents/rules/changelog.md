---
trigger: glob
globs: "CHANGELOG.md"
description: "Player-facing formatting and language rules for CHANGELOG.md entries."
---
# Changelog Style

- Add entries under `## [Unreleased]` for any bugfix, feature change, or new feature (not needed for cleanups or nits).
- Write entries in plain, player-facing language describing *what* was added or *what behavior* was fixed — never reference code symbols, class/method/property names, XML tags/attributes, internal slot/enum names, or raw prefab IDs (e.g., write "assault rifle", "back slot", or "Bot Loadouts editor", not `assaultrifle`, `InvSlotType.Bag`, `DepletedConsumableSwap`, or `LoadoutEditor`).
