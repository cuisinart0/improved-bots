using System;
using System.Collections.Generic;
using Barotrauma;
using Barotrauma.Plugins;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace ImprovedBots.Settings;

/// <summary>
/// Shared retrieve-or-create helpers for Barotrauma Mod Settings entries with consistent
/// permission checks (<see cref="BotPermissions.CanManageBots"/>) and optional parent-toggle UI gating.
/// </summary>
public static class SettingsRegistration
{
    public static BooleanSetting RegisterBool(
        ISettingsService service,
        Identifier id,
        bool defaultValue,
        string labelKey,
        string tooltipKey,
        SettingSyncMode syncMode = SettingSyncMode.ServerAuthority,
        bool showInUi = true,
        Func<bool>? uiEnabledGate = null)
    {
        var setting = service.RetrieveSetting<BooleanSetting>(id);
        if (setting == null)
        {
            setting = new BooleanSetting(
                id,
                defaultValue,
                TextManager.Get(labelKey))
            {
                ShowInUI = showInUi,
                ToolTip = TextManager.Get(tooltipKey),
                SyncMode = syncMode
            };

            if (syncMode == SettingSyncMode.ServerAuthority && uiEnabledGate == null)
            {
                setting.IsAllowedToSet = static (_, client) => client == null || BotPermissions.CanManageBots(client);
            }

            service.RegisterSetting(setting);
        }

        if (syncMode == SettingSyncMode.ServerAuthority && uiEnabledGate != null)
        {
            setting.IsAllowedToSet = (_, client) =>
                (client == null || BotPermissions.CanManageBots(client)) && uiEnabledGate();
        }

        return setting;
    }

    public static FloatSetting RegisterFloat(
        ISettingsService service,
        Identifier id,
        float defaultValue,
        string labelKey,
        string tooltipKey,
        float min,
        float max,
        float step,
        Func<float, string> labelFunc,
        SettingSyncMode syncMode = SettingSyncMode.ServerAuthority,
        bool showInUi = true,
        Func<bool>? uiEnabledGate = null)
    {
        var setting = service.RetrieveSetting<FloatSetting>(id);
        if (setting == null)
        {
            setting = new FloatSetting(
                id,
                defaultValue,
                TextManager.Get(labelKey))
            {
                ShowInUI = showInUi,
                ToolTip = TextManager.Get(tooltipKey),
                Range = new Vector2(min, max),
                StepValue = step,
                UseSlider = true,
                LabelFunc = labelFunc,
                SyncMode = syncMode
            };

            if (syncMode == SettingSyncMode.ServerAuthority && uiEnabledGate == null)
            {
                setting.IsAllowedToSet = static (_, client) => client == null || BotPermissions.CanManageBots(client);
            }

            service.RegisterSetting(setting);
        }

        if (syncMode == SettingSyncMode.ServerAuthority && uiEnabledGate != null)
        {
            setting.IsAllowedToSet = (_, client) =>
                (client == null || BotPermissions.CanManageBots(client)) && uiEnabledGate();
        }

        return setting;
    }

    public static KeyBindSetting RegisterKeyBind(
        ISettingsService service,
        Identifier id,
        Keys defaultKey,
        string labelKey,
        string tooltipKey)
    {
        var setting = service.RetrieveSetting<KeyBindSetting>(id);
        if (setting != null) { return setting; }

        setting = new KeyBindSetting(
            id,
            defaultKey,
            TextManager.Get(labelKey))
        {
            ShowInUI = true,
            ToolTip = TextManager.Get(tooltipKey)
        };

        service.RegisterSetting(setting);
        return setting;
    }

    public static ExcludedItemsSetting RegisterExcludedItems(
        ISettingsService service,
        Identifier id,
        string labelKey,
        string tooltipKey,
        Func<List<ItemPrefab>> eligiblePrefabs,
        string titleKey,
        string hintKey,
        string groupLabelKey)
    {
        var setting = service.RetrieveSetting<ExcludedItemsSetting>(id);
        if (setting != null) { return setting; }

        setting = new ExcludedItemsSetting(
            id,
            TextManager.Get(labelKey),
            eligiblePrefabs,
            TextManager.Get(titleKey),
            TextManager.Get(hintKey),
            TextManager.Get(groupLabelKey))
        {
            ShowInUI = true,
            ToolTip = TextManager.Get(tooltipKey)
        };

        service.RegisterSetting(setting);
        return setting;
    }
}
