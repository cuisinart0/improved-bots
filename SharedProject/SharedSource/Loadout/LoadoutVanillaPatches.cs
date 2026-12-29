using System;
using System.Collections.Generic;
using System.Reflection;
using ImprovedBots.Core.Settings;
using ImprovedBots.Scheduling;
using Barotrauma;
#if CLIENT
using Barotrauma.Networking;
#endif
using HarmonyLib;

namespace ImprovedBots.Loadout;

/// <summary>
/// Harmony patches protecting loadout-desired items from vanilla cleanup/unequip logic,
/// cleaning up assignments when crew members are removed, and waking loadout scans on inventory changes.
/// </summary>
internal static class LoadoutVanillaPatches
{
    private static readonly InvSlotType[] BagSlotOnly = [InvSlotType.Bag];
    private static Harmony? _harmony;

#if CLIENT
    public static event Action? ClientDisconnected;
#endif

    public static void Apply()
    {
        if (_harmony != null) { return; }

        _harmony = new Harmony("ImprovedBots.Loadout.VanillaPatches");

        var isValidTarget = AccessTools.Method(
            typeof(AIObjectiveCleanupItems),
            nameof(AIObjectiveCleanupItems.IsValidTarget),
            new[] { typeof(Item), typeof(Character), typeof(bool), typeof(bool), typeof(bool), typeof(bool) });
        if (isValidTarget != null)
        {
            _harmony.Patch(isValidTarget, postfix: new HarmonyMethod(typeof(LoadoutVanillaPatches), nameof(IsValidCleanupTargetPostfix)));
        }

        // Patch KeepDivingGearOn and AllowAutomaticItemUnequipping on AIObjective and all overriding subclasses
        // across both Barotrauma and this plugin (so custom objectives also respect loadout gear).
        var aiObjectiveBase = typeof(AIObjective);
        var keepDivingMethod = new HarmonyMethod(typeof(LoadoutVanillaPatches), nameof(KeepDivingGearOnPostfix));
        var allowUnequipMethod = new HarmonyMethod(typeof(LoadoutVanillaPatches), nameof(AllowAutomaticUnequippingPostfix));

        var assembliesToPatch = new HashSet<Assembly>
        {
            aiObjectiveBase.Assembly,
            typeof(LoadoutVanillaPatches).Assembly
        };

        foreach (var assembly in assembliesToPatch)
        {
            foreach (var type in assembly.GetTypes())
            {
                if (!aiObjectiveBase.IsAssignableFrom(type) || type == typeof(LoadoutObjective)) { continue; }

                var keepGetter = type.GetProperty(nameof(AIObjective.KeepDivingGearOn),
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)?.GetGetMethod(true);
                if (keepGetter != null && !keepGetter.IsAbstract)
                {
                    _harmony.Patch(keepGetter, postfix: keepDivingMethod);
                }

                var unequipGetter = type.GetProperty(nameof(AIObjective.AllowAutomaticItemUnequipping),
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)?.GetGetMethod(true);
                if (unequipGetter != null && !unequipGetter.IsAbstract)
                {
                    _harmony.Patch(unequipGetter, postfix: allowUnequipMethod);
                }
            }
        }

        var removeCharInfo = AccessTools.Method(typeof(CrewManager), nameof(CrewManager.RemoveCharacterInfo), new[] { typeof(CharacterInfo) });
        if (removeCharInfo != null)
        {
            _harmony.Patch(removeCharInfo, postfix: new HarmonyMethod(typeof(LoadoutVanillaPatches), nameof(RemoveCharacterInfoPostfix)));
        }

        var killCharacter = AccessTools.Method(
            typeof(Character),
            nameof(Character.Kill),
            new[] { typeof(CauseOfDeathType), typeof(Affliction), typeof(bool), typeof(bool) });
        if (killCharacter != null)
        {
            _harmony.Patch(killCharacter, postfix: new HarmonyMethod(typeof(LoadoutVanillaPatches), nameof(CharacterKillPostfix)));
        }

        var removeCharacter = AccessTools.Method(typeof(Character), nameof(Character.Remove));
        if (removeCharacter != null)
        {
            _harmony.Patch(removeCharacter, prefix: new HarmonyMethod(typeof(LoadoutVanillaPatches), nameof(CharacterRemovePrefix)));
        }

        // Patch only CharacterInventory (not base Inventory) so container/machine/turret item moves
        // never invoke this postfix and CharacterInventory overrides never fire twice.
        var charPutItem = AccessTools.Method(
            typeof(CharacterInventory),
            "PutItem",
            new[] { typeof(Item), typeof(int), typeof(Character), typeof(bool), typeof(bool), typeof(bool) });
        if (charPutItem != null)
        {
            _harmony.Patch(charPutItem, postfix: new HarmonyMethod(typeof(LoadoutVanillaPatches), nameof(InventoryChangedPostfix)));
        }

        var charRemoveItem = AccessTools.Method(
            typeof(CharacterInventory),
            nameof(CharacterInventory.RemoveItem),
            new[] { typeof(Item), typeof(bool) });
        if (charRemoveItem != null)
        {
            _harmony.Patch(charRemoveItem, postfix: new HarmonyMethod(typeof(LoadoutVanillaPatches), nameof(InventoryChangedPostfix)));
        }

        // Also watch nested container inventories (e.g. toolbelt/backpack) so direct put/remove
        // operations that do not touch CharacterInventory still invalidate the bot's desired-item cache.
        var basePutItem = AccessTools.Method(
            typeof(Inventory),
            "PutItem",
            new[] { typeof(Item), typeof(int), typeof(Character), typeof(bool), typeof(bool), typeof(bool) });
        if (basePutItem != null)
        {
            _harmony.Patch(basePutItem, postfix: new HarmonyMethod(typeof(LoadoutVanillaPatches), nameof(NestedItemInventoryChangedPostfix)));
        }

        var itemInvRemoveItem = AccessTools.Method(
            typeof(ItemInventory),
            nameof(ItemInventory.RemoveItem),
            new[] { typeof(Item) });
        if (itemInvRemoveItem != null)
        {
            _harmony.Patch(itemInvRemoveItem, postfix: new HarmonyMethod(typeof(LoadoutVanillaPatches), nameof(NestedItemInventoryChangedPostfix)));
        }

        var takeItem = AccessTools.Method(
            typeof(AIController),
            nameof(AIController.TakeItem),
            new[]
            {
                typeof(Item),
                typeof(CharacterInventory),
                typeof(bool),
                typeof(bool),
                typeof(bool),
                typeof(bool),
                typeof(bool),
                typeof(IEnumerable<Identifier>)
            });
        if (takeItem != null)
        {
            _harmony.Patch(takeItem, prefix: new HarmonyMethod(typeof(LoadoutVanillaPatches), nameof(TakeItemPrefix)));
        }

#if CLIENT
        var clientQuit = AccessTools.Method(typeof(GameClient), nameof(GameClient.Quit));
        if (clientQuit != null)
        {
            _harmony.Patch(clientQuit, postfix: new HarmonyMethod(typeof(LoadoutVanillaPatches), nameof(ClientQuitPostfix)));
        }
#endif
    }

    public static void Remove()
    {
        _harmony?.UnpatchSelf();
        _harmony = null;
    }

    private static void IsValidCleanupTargetPostfix(Item item, Character character, ref bool __result)
    {
        if (!__result || item == null || character == null || !character.IsBot)
        {
            return;
        }

        bool reservedByOther = LoadoutCoordinator.Reservations.IsReservedByOther(
            item.ID,
            character.ID,
            Timing.TotalTimeUnpaused);
        if (reservedByOther)
        {
            __result = false;
            return;
        }

        if (!FeatureGateRules.ShouldRunLoadoutBehavior(LoadoutSettings.Enabled))
        {
            return;
        }

        if (LoadoutAssignments.Has(character) &&
            LoadoutCoordinator.IsItemProtectedByLoadout(character, item))
        {
            __result = false;
        }
    }

    private static void KeepDivingGearOnPostfix(AIObjective __instance, ref bool __result)
    {
        if (!FeatureGateRules.ShouldRunLoadoutBehavior(LoadoutSettings.Enabled) || __result) { return; }
        var character = __instance.character;
        if (character == null || !character.IsBot || !LoadoutAssignments.Has(character))
        {
            return;
        }

        if (LoadoutCoordinator.IsWearingLoadoutDivingGear(character))
        {
            __result = true;
        }
    }

    private static void AllowAutomaticUnequippingPostfix(AIObjective __instance, ref bool __result)
    {
        if (!FeatureGateRules.ShouldRunLoadoutBehavior(LoadoutSettings.Enabled) || !__result) { return; }
        var character = __instance.character;
        if (character == null || !character.IsBot || !LoadoutAssignments.Has(character))
        {
            return;
        }

        if (LoadoutCoordinator.IsHoldingLoadoutItem(character))
        {
            __result = false;
        }
    }

    private static void RemoveCharacterInfoPostfix(CharacterInfo characterInfo)
    {
        if (characterInfo == null) { return; }

        int key = LoadoutAssignments.GetCharacterKey(characterInfo);
        LoadoutAssignments.RemoveCharacter(key);
        LoadoutCoordinator.OnCharacterInfoRemoved(key);
#if SERVER
        LoadoutNetworking.BroadcastSyncAll();
#endif
    }

#if CLIENT
    private static void ClientQuitPostfix()
    {
        ClientDisconnected?.Invoke();
        LoadoutNetworking.ResetClientSession();
        LoadoutRegistry.ReloadFromDisk();
        LoadoutAssignments.ClearAll();
        LoadoutCoordinator.ClearDesiredCache();
    }
#endif

    private static void CharacterKillPostfix(Character __instance)
    {
        if (__instance != null && __instance.IsBot)
        {
            LoadoutCoordinator.OnBotDiedOrRemoved(__instance);
        }
    }

    private static void CharacterRemovePrefix(Character __instance)
    {
        if (__instance != null && __instance.IsBot)
        {
            LoadoutCoordinator.OnBotDiedOrRemoved(__instance);
        }
    }

    private static void InventoryChangedPostfix(CharacterInventory __instance)
    {
        if (!FeatureGateRules.ShouldRunLoadoutBehavior(LoadoutSettings.Enabled)) { return; }
        if (!UpdateScheduler.IsScopeActive(TaskScope.InRound | TaskScope.Authority)) { return; }
        if (__instance?.Owner is Character c &&
            !c.Removed && c.IsBot && LoadoutAssignments.Has(c))
        {
            LoadoutCoordinator.OnBotInventoryChanged(c);
        }
    }

    private static void NestedItemInventoryChangedPostfix(Inventory __instance)
    {
        if (__instance is not ItemInventory itemInv) { return; }
        if (!FeatureGateRules.ShouldRunLoadoutBehavior(LoadoutSettings.Enabled)) { return; }
        if (!UpdateScheduler.IsScopeActive(TaskScope.InRound | TaskScope.Authority)) { return; }
        if (itemInv.Owner is Item container &&
            container.GetRootInventoryOwner() is Character c &&
            !c.Removed && c.IsBot && LoadoutAssignments.Has(c))
        {
            LoadoutCoordinator.OnBotInventoryChanged(c);
        }
    }

    private static void TakeItemPrefix(
        AIController __instance,
        Item item,
        CharacterInventory targetInventory,
        bool equip,
        bool wear,
        bool dropOtherIfCannotMove)
    {
        if (!equip || !dropOtherIfCannotMove || item?.Prefab == null)
        {
            return;
        }

        if (wear && (LoadoutHelpers.GetPrefabAllowedSlots(item.Prefab) & InvSlotType.Bag) != InvSlotType.None)
        {
            return;
        }

        if (__instance?.Character is not Character bot ||
            !bot.IsBot ||
            bot.Removed ||
            bot.Inventory == null ||
            targetInventory != bot.Inventory)
        {
            return;
        }

        if (bot.Inventory.GetItemInLimbSlot(InvSlotType.Bag) != null)
        {
            return;
        }

        var right = bot.Inventory.GetItemInLimbSlot(InvSlotType.RightHand);
        TryStowBagEligibleHeld(bot, right, item);

        if (bot.Inventory.GetItemInLimbSlot(InvSlotType.Bag) == null)
        {
            var left = bot.Inventory.GetItemInLimbSlot(InvSlotType.LeftHand);
            if (left != right)
            {
                TryStowBagEligibleHeld(bot, left, item);
            }
        }
    }

    private static void TryStowBagEligibleHeld(Character bot, Item? held, Item incoming)
    {
        if (held == null || held == incoming || held.Removed || held.Prefab == null) { return; }

        bool isProtectedLoadoutItem =
            FeatureGateRules.ShouldRunLoadoutBehavior(LoadoutSettings.Enabled) &&
            LoadoutAssignments.Has(bot) &&
            LoadoutCoordinator.IsItemProtectedByLoadout(bot, held);

        if (!held.HasTag(Tags.Weapon) && !isProtectedLoadoutItem) { return; }

        var allowed = LoadoutHelpers.GetPrefabAllowedSlots(held.Prefab);
        if ((allowed & InvSlotType.Any) == InvSlotType.None &&
            (allowed & InvSlotType.Bag) != InvSlotType.None)
        {
            bot.Inventory.TryPutItem(held, bot, BagSlotOnly, createNetworkEvent: true);
        }
    }
}
