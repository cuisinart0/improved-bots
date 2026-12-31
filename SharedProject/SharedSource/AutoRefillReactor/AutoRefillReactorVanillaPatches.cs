using Barotrauma;
using HarmonyLib;

namespace ImprovedBots.AutoRefillReactor;

/// <summary>
/// Harmony patches that immediately cancel active reactor refill objectives and release
/// reservations when a bot dies, is removed, or is fired from the crew.
/// </summary>
internal static class AutoRefillReactorVanillaPatches
{
    private static Harmony? _harmony;

    public static void Apply()
    {
        if (_harmony != null) { return; }

        _harmony = new Harmony("ImprovedBots.AutoRefillReactor.VanillaPatches");

        var removeCharInfo = AccessTools.Method(
            typeof(CrewManager),
            nameof(CrewManager.RemoveCharacterInfo),
            new[] { typeof(CharacterInfo) });
        if (removeCharInfo != null)
        {
            _harmony.Patch(removeCharInfo, postfix: new HarmonyMethod(typeof(AutoRefillReactorVanillaPatches), nameof(RemoveCharacterInfoPostfix)));
        }

        var killCharacter = AccessTools.Method(
            typeof(Character),
            nameof(Character.Kill),
            new[] { typeof(CauseOfDeathType), typeof(Affliction), typeof(bool), typeof(bool) });
        if (killCharacter != null)
        {
            _harmony.Patch(killCharacter, postfix: new HarmonyMethod(typeof(AutoRefillReactorVanillaPatches), nameof(CharacterKillPostfix)));
        }

        var removeCharacter = AccessTools.Method(typeof(Character), nameof(Character.Remove));
        if (removeCharacter != null)
        {
            _harmony.Patch(removeCharacter, prefix: new HarmonyMethod(typeof(AutoRefillReactorVanillaPatches), nameof(CharacterRemovePrefix)));
        }
    }

    public static void Remove()
    {
        _harmony?.UnpatchSelf();
        _harmony = null;
    }

    private static void RemoveCharacterInfoPostfix(CharacterInfo characterInfo)
    {
        if (characterInfo == null) { return; }
        AutoRefillReactorCoordinator.OnCharacterInfoRemoved(characterInfo);
    }

    private static void CharacterKillPostfix(Character __instance)
    {
        if (__instance != null && __instance.IsBot)
        {
            AutoRefillReactorCoordinator.OnBotDiedOrRemoved(__instance);
        }
    }

    private static void CharacterRemovePrefix(Character __instance)
    {
        if (__instance != null && __instance.IsBot)
        {
            AutoRefillReactorCoordinator.OnBotDiedOrRemoved(__instance);
        }
    }
}
