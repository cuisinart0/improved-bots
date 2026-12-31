using System;
using System.Collections.Generic;
using Barotrauma;
#if CLIENT
using Barotrauma.Networking;
#endif
using HarmonyLib;

namespace ImprovedBots.Common;

/// <summary>
/// Centralized Harmony hook hub for Barotrauma lifecycle events and shared AI predicates
/// (cleanup protection, outside safety suppression, and bot objective order notifications).
/// Patches each Barotrauma method once so individual features subscribe instead of stacking detours.
/// </summary>
public static class VanillaBotHooks
{
    private static readonly AccessTools.FieldRef<AIObjectiveManager, Character>? ObjectiveManagerCharacterRef =
        AccessTools.FieldRefAccess<AIObjectiveManager, Character>("character");

    private static readonly List<Func<Item, Character, bool>> CleanupProtectors = new();
    private static readonly List<Func<Character, bool>> OutsideSafetySuppressors = new();

    private static Harmony? _harmony;

    public static event Action<Character>? CharacterKilled;
    public static event Action<Character>? CharacterRemoved;
    public static event Action<Character>? BotDiedOrRemoved;
    public static event Action<CharacterInfo>? CharacterInfoRemoved;
    public static event Action<Character, Order>? BotObjectiveOrderSet;
#if CLIENT
    public static event Action? ClientQuit;
#endif

    public static void RegisterCleanupProtector(Func<Item, Character, bool> predicate)
    {
        if (predicate == null || CleanupProtectors.Contains(predicate)) { return; }
        CleanupProtectors.Add(predicate);
    }

    public static void UnregisterCleanupProtector(Func<Item, Character, bool> predicate)
    {
        if (predicate == null) { return; }
        CleanupProtectors.Remove(predicate);
    }

    public static void RegisterOutsideSafetySuppressor(Func<Character, bool> predicate)
    {
        if (predicate == null || OutsideSafetySuppressors.Contains(predicate)) { return; }
        OutsideSafetySuppressors.Add(predicate);
    }

    public static void UnregisterOutsideSafetySuppressor(Func<Character, bool> predicate)
    {
        if (predicate == null) { return; }
        OutsideSafetySuppressors.Remove(predicate);
    }

    public static void Apply()
    {
        if (_harmony != null) { return; }

        _harmony = new Harmony("ImprovedBots.VanillaBotHooks");

        var killCharacter = AccessTools.Method(
            typeof(Character),
            nameof(Character.Kill),
            new[] { typeof(CauseOfDeathType), typeof(Affliction), typeof(bool), typeof(bool) });
        if (killCharacter != null)
        {
            _harmony.Patch(killCharacter, postfix: new HarmonyMethod(typeof(VanillaBotHooks), nameof(CharacterKillPostfix)));
        }

        var removeCharacter = AccessTools.Method(typeof(Character), nameof(Character.Remove));
        if (removeCharacter != null)
        {
            _harmony.Patch(removeCharacter, prefix: new HarmonyMethod(typeof(VanillaBotHooks), nameof(CharacterRemovePrefix)));
        }

        var removeCharInfo = AccessTools.Method(
            typeof(CrewManager),
            nameof(CrewManager.RemoveCharacterInfo),
            new[] { typeof(CharacterInfo) });
        if (removeCharInfo != null)
        {
            _harmony.Patch(removeCharInfo, postfix: new HarmonyMethod(typeof(VanillaBotHooks), nameof(RemoveCharacterInfoPostfix)));
        }

#if CLIENT
        var clientQuit = AccessTools.Method(typeof(GameClient), nameof(GameClient.Quit));
        if (clientQuit != null)
        {
            _harmony.Patch(clientQuit, postfix: new HarmonyMethod(typeof(VanillaBotHooks), nameof(ClientQuitPostfix)));
        }
#endif

        var isValidTarget = AccessTools.Method(
            typeof(AIObjectiveCleanupItems),
            nameof(AIObjectiveCleanupItems.IsValidTarget),
            new[] { typeof(Item), typeof(Character), typeof(bool), typeof(bool), typeof(bool), typeof(bool) });
        if (isValidTarget != null)
        {
            _harmony.Patch(isValidTarget, postfix: new HarmonyMethod(typeof(VanillaBotHooks), nameof(IsValidCleanupTargetPostfix)));
        }

        var findSafetyGetPriority = AccessTools.Method(typeof(AIObjectiveFindSafety), "GetPriority");
        if (findSafetyGetPriority != null)
        {
            _harmony.Patch(findSafetyGetPriority, postfix: new HarmonyMethod(typeof(VanillaBotHooks), nameof(FindSafetyGetPriorityPostfix)));
        }

        var setOrder = AccessTools.Method(
            typeof(AIObjectiveManager),
            nameof(AIObjectiveManager.SetOrder),
            new[] { typeof(Order), typeof(bool) });
        if (setOrder != null)
        {
            _harmony.Patch(setOrder, postfix: new HarmonyMethod(typeof(VanillaBotHooks), nameof(SetOrderPostfix)));
        }
    }

    public static void Remove()
    {
        _harmony?.UnpatchSelf();
        _harmony = null;

        CleanupProtectors.Clear();
        OutsideSafetySuppressors.Clear();
        CharacterKilled = null;
        CharacterRemoved = null;
        BotDiedOrRemoved = null;
        CharacterInfoRemoved = null;
        BotObjectiveOrderSet = null;
#if CLIENT
        ClientQuit = null;
#endif
    }

    private static void CharacterKillPostfix(Character __instance)
    {
        if (__instance == null) { return; }
        CharacterKilled?.Invoke(__instance);
        if (__instance.IsBot)
        {
            BotDiedOrRemoved?.Invoke(__instance);
        }
    }

    private static void CharacterRemovePrefix(Character __instance)
    {
        if (__instance == null) { return; }
        CharacterRemoved?.Invoke(__instance);
        if (__instance.IsBot)
        {
            BotDiedOrRemoved?.Invoke(__instance);
        }
    }

    private static void RemoveCharacterInfoPostfix(CharacterInfo characterInfo)
    {
        if (characterInfo == null) { return; }
        CharacterInfoRemoved?.Invoke(characterInfo);
    }

#if CLIENT
    private static void ClientQuitPostfix()
    {
        ClientQuit?.Invoke();
    }
#endif

    private static void IsValidCleanupTargetPostfix(Item item, Character character, ref bool __result)
    {
        if (!__result || item == null || character == null || !character.IsBot) { return; }

        for (int i = 0; i < CleanupProtectors.Count; i++)
        {
            if (CleanupProtectors[i](item, character))
            {
                __result = false;
                return;
            }
        }
    }

    private static void FindSafetyGetPriorityPostfix(AIObjectiveFindSafety __instance, ref float __result)
    {
        if (__result <= 0f || __instance?.character == null) { return; }

        var character = __instance.character;
        if (character.CurrentHull != null || !character.IsBot) { return; }

        for (int i = 0; i < OutsideSafetySuppressors.Count; i++)
        {
            if (!OutsideSafetySuppressors[i](character)) { continue; }

            bool hasProperProtection = (!character.IsLowInOxygen && character.IsImmuneToPressure) ||
                                       HumanAIController.HasDivingSuit(character);
            if (hasProperProtection)
            {
                __result = 0f;
            }
            return;
        }
    }

    private static void SetOrderPostfix(AIObjectiveManager __instance, Order order)
    {
        if (order == null || __instance == null || ObjectiveManagerCharacterRef == null) { return; }

        var character = ObjectiveManagerCharacterRef(__instance);
        if (character == null || !character.IsBot) { return; }

        BotObjectiveOrderSet?.Invoke(character, order);
    }
}
