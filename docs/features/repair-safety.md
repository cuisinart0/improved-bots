# Repair Safety (`repair-safety`)

Prevents bots from knocking themselves unconscious or killing themselves on risky repairs by evaluating live failure damage before starting a repair attempt.

## Overview

- Inspects the target `Repairable`'s live `OnFailure` `StatusEffect`s (already scaled by `CampaignSettings.RepairFailMultiplier`), accounts for the bot's limb/wearable `DamageModifier`s and character/talent resistances, and blocks the repair if a single failure would drop the bot's vitality to or below the configured safety floor.
- Automatically adapts to difficulty, modded items, armor, and talents because it evaluates live game objects rather than hardcoded damage tables.
- Repairs that are already in progress (`AIObjectiveRepairItem.IsRepairing(bot, item)`) are never interrupted mid-bar, because Barotrauma rolls `CheckCharacterSuccess` before starting the repair.

## Architecture

| Layer | File | Responsibility |
| --- | --- | --- |
| Core | `SharedProject/SharedSource/Core/RepairSafety/RepairSafetyConfig.cs` | Defaults, slider bounds (`0–50%`, step `5%`), `GuaranteedSuccessDegree = 0.5f`, `WarningCooldownSeconds = 35.0`, and clamping. |
| Core | `SharedProject/SharedSource/Core/RepairSafety/RepairRiskEvaluator.cs` | Pure-core math: `ComputeEffectiveStrength` and `ShouldBlockRiskyRepair`. |
| Shared | `SharedProject/SharedSource/RepairSafety/RepairSafetySettings.cs` | Mod Settings registration (`improvedbots.repairsafety.enabled`, `improvedbots.repairsafety.minhpmargin`) with `ServerAuthority` sync and master-toggle gating of the child slider. |
| Shared | `SharedProject/SharedSource/RepairSafety/RepairSafetyPatch.cs` | Harmony patches on `AIObjectiveRepairItems.IsValidTarget` (postfix) and `AIObjectiveRepairItem.Act` (prefix), plus per-bot vitality warning latch. |
| Tests | `Tests/RepairSafety/RepairRiskEvaluatorTests.cs` | Pure unit tests covering abyssal 5x shocks, guaranteed-success bypass, resistance reduction, zero-damage failures, and NaN/bounds handling. |

## Mod Settings

| Setting ID | Type | Default | Range / Notes |
| --- | --- | --- | --- |
| `improvedbots.repairsafety.enabled` | `BooleanSetting` | `true` | Master toggle (**Settings → Mod Settings → ImprovedBots**). `ServerAuthority`; requires `BotPermissions.CanManageBots`. |
| `improvedbots.repairsafety.minhpmargin` | `FloatSetting` | `15%` | `0%–50%` (step `5%`). Minimum post-failure vitality percentage of `MaxVitality` (`0%` refuses only if one failure would drop vitality `<= 0`). Disabled/greyed out in UI when `IsMasterUiEnabled` is `false`. |

## Risk Evaluation & Patch Behavior

1. **Guaranteed success bypass:** Since Barotrauma's `Repairable.CheckCharacterSuccess` rolls `Rand.Range(0f, 0.5f) < RepairDegreeOfSuccess`, any `repairDegreeOfSuccess >= 0.5f` has a `0%` failure chance and is always allowed.
2. **Zero-damage bypass:** Failures that deal no vitality loss (e.g., unpowered devices or stun-only effects) are always allowed.
3. **Floor comparison:** `safetyFloor = (maxVitality * clampedPercent) / 100f` and `projectedVitality = currentVitality - estimatedFailVitalityLoss`. Repairs are blocked when `projectedVitality <= safetyFloor`.
4. **Harmony hooks:**
   - `AIObjectiveRepairItems.IsValidTarget` (postfix): sets `__result = false` when blocked so bots skip unsafe targets and pick safe ones instead; speaks a localized warning (`improvedbots.repairsafety.chat.toodangerous`) only if the bot is on an active repair order.
   - `AIObjectiveRepairItem.Act` (prefix): cancels/blocks direct single-item repair objectives when unsafe (unless `AIObjectiveRepairItem.IsRepairing(bot, item)` is already active).
5. **Warning anti-spam:** `WarnedUntilVitalityExceeds` tracks each bot's vitality when warned so the warning does not repeat until the bot heals back above that threshold (cleared on round end and plugin unload).

## Verification

- **Unit tests:** `Tests/RepairSafety/RepairRiskEvaluatorTests.cs` (`dotnet test Tests\ImprovedBots.Tests.csproj`).
