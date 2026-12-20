using System;
using System.Collections.Generic;
using ImprovedBots.Core.RepairSafety;
using Barotrauma;
using Barotrauma.Items.Components;
using Barotrauma.Plugins;
using HarmonyLib;
using Microsoft.Xna.Framework;

namespace ImprovedBots.RepairSafety;

/// <summary>
/// Prevents bots from killing or knocking themselves unconscious on risky repairs.
/// Inspects the live Repairable's OnFailure StatusEffects (already scaled by CampaignSettings.RepairFailMultiplier),
/// accounts for the bot's clothing/armor/talent resistances and current vitality, and skips the repair
/// if a single failure would drop the bot below the configured safety margin.
/// </summary>
internal static class RepairSafetyPatch
{
    private const string HarmonyId = "ImprovedBots.RepairSafety";
    private static readonly Identifier ElectricalSkillId = "electrical".ToIdentifier();
    private static readonly Identifier SpeechIdTooDangerous = "improvedbots.repairtoodangerous".ToIdentifier();

    private static Harmony? _harmony;
    private static bool _roundEndHookRegistered;
    /// <summary>
    /// Per-bot vitality threshold that must be exceeded (i.e. bot healed above threshold) before
    /// repeating the "too injured to risk repairing" chat warning. Prevents all repair-warning spam.
    /// </summary>
    private static readonly Dictionary<ushort, float> WarnedUntilVitalityExceeds = new();
    private static readonly Dictionary<(ushort BotId, ushort ItemId), CachedRiskAssessment> RiskCache = new();
    private static readonly List<(ushort BotId, ushort ItemId)> RiskPruneBuffer = new();
    private const double RiskCacheTtlSeconds = 0.5;

    private readonly record struct CachedRiskAssessment(
        RepairRiskAssessment Assessment,
        double ExpiresAt,
        float Vitality);

    internal readonly record struct RepairRiskAssessment(
        bool ShouldBlock,
        float DegreeOfSuccess,
        float EstimatedFailVitalityLoss,
        float CurrentVitality,
        float ProjectedVitality,
        float SafetyFloor);

    public static void Apply()
    {
        if (_harmony != null) { return; }

        _harmony = new Harmony(HarmonyId);

        var isValidTargetMethod = AccessTools.Method(typeof(AIObjectiveRepairItems), "IsValidTarget", new[] { typeof(Item) });
        if (isValidTargetMethod != null)
        {
            _harmony.Patch(
                isValidTargetMethod,
                postfix: new HarmonyMethod(typeof(RepairSafetyPatch), nameof(RepairItemsIsValidTargetPostfix)));
        }

        var repairItemActMethod = AccessTools.Method(typeof(AIObjectiveRepairItem), "Act", new[] { typeof(float) });
        if (repairItemActMethod != null)
        {
            _harmony.Patch(
                repairItemActMethod,
                prefix: new HarmonyMethod(typeof(RepairSafetyPatch), nameof(RepairItemActPrefix)));
        }

        var characterKillMethod = AccessTools.Method(typeof(Character), nameof(Character.Kill));
        if (characterKillMethod != null)
        {
            _harmony.Patch(
                characterKillMethod,
                postfix: new HarmonyMethod(typeof(RepairSafetyPatch), nameof(CharacterKillOrRemovePostfix)));
        }

        var characterRemoveMethod = AccessTools.Method(typeof(Character), nameof(Character.Remove));
        if (characterRemoveMethod != null)
        {
            _harmony.Patch(
                characterRemoveMethod,
                prefix: new HarmonyMethod(typeof(RepairSafetyPatch), nameof(CharacterKillOrRemovePostfix)));
        }

        if (!_roundEndHookRegistered)
        {
            Plugin.HookService.RegisterHook<PluginRoundEndedDelegate>(OnRoundEnded);
            _roundEndHookRegistered = true;
        }
    }

    public static void Remove()
    {
        _harmony?.UnpatchSelf();
        _harmony = null;

        if (_roundEndHookRegistered)
        {
            _roundEndHookRegistered = false;
            try
            {
                Plugin.HookService.DeregisterHook<PluginRoundEndedDelegate>(OnRoundEnded);
            }
            catch
            {
                // Ignore during shutdown.
            }
        }

        WarnedUntilVitalityExceeds.Clear();
        RiskCache.Clear();
    }

    private static void OnRoundEnded(GameSession _)
    {
        WarnedUntilVitalityExceeds.Clear();
        RiskCache.Clear();
    }

    private static void CharacterKillOrRemovePostfix(Character __instance)
    {
        if (__instance == null || !__instance.IsBot) { return; }
        ushort botId = __instance.ID;
        WarnedUntilVitalityExceeds.Remove(botId);

        if (RiskCache.Count == 0) { return; }
        RiskPruneBuffer.Clear();
        foreach (var key in RiskCache.Keys)
        {
            if (key.BotId == botId)
            {
                RiskPruneBuffer.Add(key);
            }
        }
        for (int i = 0; i < RiskPruneBuffer.Count; i++)
        {
            RiskCache.Remove(RiskPruneBuffer[i]);
        }
    }

    private static void RepairItemsIsValidTargetPostfix(AIObjectiveRepairItems __instance, Item item, ref bool __result)
    {
        if (!__result || !RepairSafetySettings.Enabled || item == null || item.Removed)
        {
            return;
        }

        if (__instance?.character is not { IsBot: true, Removed: false, IsDead: false } bot)
        {
            return;
        }

        // Clear the per-bot warning latch as soon as the bot heals back above their previous risky threshold.
        if (WarnedUntilVitalityExceeds.TryGetValue(bot.ID, out float warnedThreshold) &&
            bot.Vitality > warnedThreshold)
        {
            WarnedUntilVitalityExceeds.Remove(bot.ID);
        }

        var assessment = GetCachedOrEvaluateRepairRisk(bot, item);
        if (!assessment.ShouldBlock)
        {
            return;
        }

        __result = false;

        // Only speak if the bot is actively ordered to repair (avoid idle chatter)
        bool isOrder = __instance.objectiveManager?.IsOrder(__instance) == true;
        MaybeWarn(bot, item, assessment, speak: isOrder);
    }

    private static bool RepairItemActPrefix(AIObjectiveRepairItem __instance)
    {
        if (!RepairSafetySettings.Enabled)
        {
            return true;
        }

        var item = __instance?.Item;
        if (item == null || item.Removed)
        {
            return true;
        }

        if (__instance!.character is not { IsBot: true, Removed: false, IsDead: false } bot)
        {
            return true;
        }

        // If the bot is already actively repairing this item, they already passed CheckCharacterSuccess
        // for this repair attempt — finishing the bar cannot trigger OnFailure.
        if (AIObjectiveRepairItem.IsRepairing(bot, item))
        {
            return true;
        }

        var assessment = GetCachedOrEvaluateRepairRisk(bot, item);
        if (!assessment.ShouldBlock)
        {
            return true;
        }

        foreach (var repairable in item.Repairables)
        {
            if (repairable.CurrentFixer == bot)
            {
                repairable.StopRepairing(bot);
            }
        }

        __instance.Abandon = true;

        bool isOrder = __instance.objectiveManager?.HasOrder<AIObjectiveRepairItems>() == true;
        MaybeWarn(bot, item, assessment, speak: isOrder);
        return false;
    }

    private static RepairRiskAssessment GetCachedOrEvaluateRepairRisk(Character bot, Item item)
    {
        double now = Timing.TotalTimeUnpaused;
        var key = (bot.ID, item.ID);
        if (RiskCache.TryGetValue(key, out var cached) &&
            now < cached.ExpiresAt &&
            MathF.Abs(cached.Vitality - bot.Vitality) < 1f)
        {
            return cached.Assessment;
        }

        var assessment = EvaluateRepairRisk(bot, item);
        RiskCache[key] = new CachedRiskAssessment(assessment, now + RiskCacheTtlSeconds, bot.Vitality);
        return assessment;
    }

    internal static RepairRiskAssessment EvaluateRepairRisk(Character bot, Item item)
    {
        float currentVitality = bot.Vitality;
        float maxVitality = bot.MaxVitality;
        float minMarginPct = RepairSafetySettings.MinPostFailureHealthPercent;

        if (bot.GodMode || bot.CharacterHealth == null || bot.CharacterHealth.Unkillable)
        {
            return new RepairRiskAssessment(false, 1f, 0f, currentVitality, currentVitality, 0f);
        }

        float worstDegree = 1f;
        float worstFailLoss = 0f;
        bool anyRiskyRepairable = false;

        foreach (var repairable in item.Repairables)
        {
            // Already fixing it -> roll already succeeded, finishing is safe.
            if (repairable.CurrentFixer == bot)
            {
                continue;
            }

            // Mirror Repairable.CheckCharacterSuccess: unpowered electrical devices and shut-down reactors cannot shock.
            if (IsUnpoweredElectricalDevice(item, repairable))
            {
                continue;
            }

            float degree = repairable.RepairDegreeOfSuccess(bot, repairable.RequiredSkills);
            if (degree >= RepairSafetyConfig.GuaranteedSuccessDegree)
            {
                continue;
            }

            Item? bestTool = FindBestRepairTool(bot, repairable);
            if (bestTool?.Prefab.CannotRepairFail == true)
            {
                continue;
            }

            float failLoss = EstimateFailureVitalityLoss(bot, repairable, bestTool);
            if (failLoss <= 0f)
            {
                continue;
            }

            anyRiskyRepairable = true;
            if (degree < worstDegree)
            {
                worstDegree = degree;
            }
            if (failLoss > worstFailLoss)
            {
                worstFailLoss = failLoss;
            }
        }

        if (!anyRiskyRepairable)
        {
            return new RepairRiskAssessment(false, 1f, 0f, currentVitality, currentVitality, 0f);
        }

        bool shouldBlock = RepairRiskEvaluator.ShouldBlockRiskyRepair(
            currentVitality,
            maxVitality,
            worstDegree,
            worstFailLoss,
            minMarginPct,
            out float projectedVitality,
            out float safetyFloor);

        return new RepairRiskAssessment(
            shouldBlock,
            worstDegree,
            worstFailLoss,
            currentVitality,
            projectedVitality,
            safetyFloor);
    }

    private static bool IsUnpoweredElectricalDevice(Item item, Repairable repairable)
    {
        bool requiresElectrical = false;
        foreach (var skill in repairable.RequiredSkills)
        {
            if (skill != null && skill.Identifier == ElectricalSkillId)
            {
                requiresElectrical = true;
                break;
            }
        }

        if (!requiresElectrical)
        {
            return false;
        }

        var reactor = item.GetComponent<Reactor>();
        if (reactor != null)
        {
            return MathUtils.NearlyEqual(reactor.CurrPowerConsumption, 0f, 0.1f);
        }

        var powered = item.GetComponent<Powered>();
        if (powered != null && powered.Voltage < 0.1f)
        {
            return true;
        }

        return false;
    }

    private static Item? FindBestRepairTool(Character bot, Repairable repairable)
    {
        var inv = bot.Inventory;
        if (inv == null) { return null; }

        Item? best = null;
        // Prefer currently held tools (exact match to Repairable.GetBestRepairItem), fall back to inventory
        Item? right = inv.GetItemInLimbSlot(InvSlotType.RightHand);
        if (right != null && !right.Removed && MatchesRequiredRepairItem(repairable, right))
        {
            best = right;
        }

        Item? left = inv.GetItemInLimbSlot(InvSlotType.LeftHand);
        if (left != null && !left.Removed && left != right && MatchesRequiredRepairItem(repairable, left))
        {
            if (best == null || left.Quality > best.Quality)
            {
                best = left;
            }
        }

        if (best != null) { return best; }

        int leftHandSlot = inv.FindLimbSlot(InvSlotType.LeftHand);
        for (int i = 0; i < inv.Capacity; i++)
        {
            if (i == leftHandSlot) { continue; }
            var items = inv.GetItemsAt(i);
            if (items is IReadOnlyList<Item> slotItems)
            {
                for (int j = 0; j < slotItems.Count; j++)
                {
                    var invItem = slotItems[j];
                    if (invItem == null || invItem.Removed) { continue; }
                    if (MatchesRequiredRepairItem(repairable, invItem) && (best == null || invItem.Quality > best.Quality))
                    {
                        best = invItem;
                    }
                }
            }
            else
            {
                foreach (var invItem in items)
                {
                    if (invItem == null || invItem.Removed) { continue; }
                    if (MatchesRequiredRepairItem(repairable, invItem) && (best == null || invItem.Quality > best.Quality))
                    {
                        best = invItem;
                    }
                }
            }
        }

        return best;
    }

    private static bool MatchesRequiredRepairItem(Repairable repairable, Item candidate)
    {
        foreach (var kvp in repairable.RequiredItems)
        {
            foreach (var req in kvp.Value)
            {
                if (req.MatchesItem(candidate))
                {
                    return true;
                }
            }
        }
        return false;
    }

    private static float EstimateFailureVitalityLoss(Character bot, Repairable repairable, Item? repairTool)
    {
        float totalLoss = 0f;
        totalLoss += EstimateComponentOnFailureVitalityLoss(bot, repairable);

        var holdable = repairTool?.GetComponent<Holdable>();
        if (holdable != null)
        {
            totalLoss += EstimateComponentOnFailureVitalityLoss(bot, holdable);
        }

        return totalLoss;
    }

    private static float EstimateComponentOnFailureVitalityLoss(Character bot, ItemComponent component)
    {
        var health = bot.CharacterHealth;
        var limbs = bot.AnimController?.Limbs;
        if (health == null || limbs == null || limbs.Length == 0)
        {
            return 0f;
        }

        float totalVitalityLoss = 0f;
        var effects = component.GetStatusEffectsOfType(ActionType.OnFailure);
        foreach (var effect in effects)
        {
            if (effect == null || effect.Afflictions == null || effect.Afflictions.Count == 0)
            {
                continue;
            }

            bool targetsCharacter =
                effect.HasTargetType(StatusEffect.TargetType.Character) ||
                effect.HasTargetType(StatusEffect.TargetType.Limb) ||
                effect.HasTargetType(StatusEffect.TargetType.AllLimbs);

            if (!targetsCharacter)
            {
                continue;
            }

            foreach (var affliction in effect.Afflictions)
            {
                if (affliction?.Prefab == null || affliction.Prefab.IsBuff)
                {
                    continue;
                }

                float baseStrength = affliction.Strength;
                if (baseStrength <= 0f)
                {
                    continue;
                }

                if (affliction.MultiplyByMaxVitality)
                {
                    baseStrength *= bot.MaxVitality / 100f;
                }

                bool limbSpecific = affliction.Prefab.LimbSpecific;
                bool appliedNonLimbSpecific = false;

                foreach (var limb in limbs)
                {
                    if (limb == null || limb.Removed || limb.IsSevered)
                    {
                        continue;
                    }

                    if (effect.targetLimbs != null && !effect.targetLimbs.Contains(limb.type))
                    {
                        continue;
                    }

                    float limbMult = ComputeLimbDamageMultiplier(limb, affliction);
                    float resistance = health.GetResistance(affliction.Prefab, limb.type);
                    float addedStrength = RepairRiskEvaluator.ComputeEffectiveStrength(baseStrength, limbMult, resistance);

                    if (addedStrength > 0f)
                    {
                        Affliction? existing = limbSpecific
                            ? health.GetAffliction(affliction.Prefab.Identifier, limb)
                            : health.GetAffliction(affliction.Prefab.Identifier, allowLimbAfflictions: false);

                        float existingStrength = existing?.Strength ?? 0f;
                        float beforeLoss = ComputeVitalityDecrease(affliction.Prefab, health, existingStrength);
                        float afterLoss = ComputeVitalityDecrease(affliction.Prefab, health, existingStrength + addedStrength);

                        if (afterLoss > beforeLoss)
                        {
                            totalVitalityLoss += afterLoss - beforeLoss;
                        }
                    }

                    if (!limbSpecific)
                    {
                        appliedNonLimbSpecific = true;
                        break;
                    }
                }

                // Fallback for non-limb-specific afflictions if targetLimbs didn't match any limb
                if (!limbSpecific && !appliedNonLimbSpecific && effect.targetLimbs == null)
                {
                    float resistance = health.GetResistance(affliction.Prefab, LimbType.None);
                    float addedStrength = RepairRiskEvaluator.ComputeEffectiveStrength(baseStrength, 1f, resistance);
                    if (addedStrength > 0f)
                    {
                        var existing = health.GetAffliction(affliction.Prefab.Identifier, allowLimbAfflictions: false);
                        float existingStrength = existing?.Strength ?? 0f;
                        float beforeLoss = ComputeVitalityDecrease(affliction.Prefab, health, existingStrength);
                        float afterLoss = ComputeVitalityDecrease(affliction.Prefab, health, existingStrength + addedStrength);
                        if (afterLoss > beforeLoss)
                        {
                            totalVitalityLoss += afterLoss - beforeLoss;
                        }
                    }
                }
            }
        }

        return totalVitalityLoss;
    }

    private static float ComputeLimbDamageMultiplier(Limb limb, Affliction affliction)
    {
        float mult = 1f;

        if (limb.DamageModifiers != null)
        {
            foreach (var mod in limb.DamageModifiers)
            {
                if (mod.MatchesAffliction(affliction))
                {
                    if (mod.ProbabilityMultiplier <= 0f)
                    {
                        return 0f;
                    }
                    mult *= mod.DamageMultiplier;
                }
            }
        }

        if (limb.WearingItems != null)
        {
            foreach (var wearableSprite in limb.WearingItems)
            {
                var wearable = wearableSprite?.WearableComponent;
                if (wearable?.DamageModifiers == null) { continue; }

                foreach (var mod in wearable.DamageModifiers)
                {
                    if (mod.MatchesAffliction(affliction))
                    {
                        if (mod.ProbabilityMultiplier <= 0f)
                        {
                            return 0f;
                        }
                        mult *= mod.DamageMultiplier;
                    }
                }
            }
        }

        return mult;
    }

    private static float ComputeVitalityDecrease(AfflictionPrefab prefab, CharacterHealth health, float strength)
    {
        if (strength <= 0f || strength < prefab.ActivationThreshold)
        {
            return 0f;
        }

        float clamped = MathHelper.Clamp(strength, 0f, prefab.MaxStrength);
        var effect = prefab.GetActiveEffect(clamped);
        if (effect == null || effect.MaxStrength - effect.MinStrength <= 0f)
        {
            return 0f;
        }

        float decrease = MathHelper.Lerp(
            effect.MinVitalityDecrease,
            effect.MaxVitalityDecrease,
            effect.GetStrengthFactor(clamped));

        if (effect.MultiplyByMaxVitality)
        {
            decrease *= health.MaxVitality;
        }

        return Math.Max(0f, decrease);
    }

    private static void MaybeWarn(
        Character bot,
        Item item,
        RepairRiskAssessment assessment,
        bool speak)
    {
        if (!speak || !bot.IsOnPlayerTeam)
        {
            return;
        }

        // Speak at most ONCE per injury episode until the bot's vitality improves above the safe threshold.
        float requiredSafeVitality = assessment.SafetyFloor + assessment.EstimatedFailVitalityLoss;
        if (WarnedUntilVitalityExceeds.TryGetValue(bot.ID, out float existingThreshold))
        {
            if (bot.Vitality <= existingThreshold)
            {
                // Keep tracking the minimum safe threshold needed to clear the warning cleanly once healed.
                if (requiredSafeVitality < existingThreshold)
                {
                    WarnedUntilVitalityExceeds[bot.ID] = requiredSafeVitality;
                }
                return;
            }
        }

        WarnedUntilVitalityExceeds[bot.ID] = requiredSafeVitality;

        string msg = TextManager.GetWithVariable(
            "improvedbots.repairsafety.chat.toodangerous",
            "[itemname]",
            item.Name,
            FormatCapitals.Yes).Value;

        if (!string.IsNullOrWhiteSpace(msg))
        {
            bot.Speak(msg, null, 0f, SpeechIdTooDangerous, 30f);
        }
    }
}
