using System.Linq.Expressions;
using System.Reflection;
using Barotrauma;
using Barotrauma.Items.Components;
using HarmonyLib;
using ImprovedBots.Core.Sonar;
using ImprovedBots.MineResources;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace ImprovedBots.Client.Sonar;

/// <summary>
/// Enriches mineral-scanner hover labels on both ship-built and handheld sonars
/// with the deconstructed mineral outputs of the hovered ore.
/// </summary>
internal static class SonarOreMineralPatch
{
    private static readonly Identifier MineralIconId = "mineral".ToIdentifier();

    private static readonly Type? SonarType = AccessTools.TypeByName("Barotrauma.Items.Components.Sonar");
    private static readonly Func<ItemComponent, List<(Vector2 center, List<Item> resources)>?>? GetMineralClusters =
        TryCreateMineralClustersAccessor(SonarType);

    private static readonly Dictionary<Identifier, string> OreLabelCache = [];
    private static LanguageIdentifier _cachedLanguage;
    private static Harmony? _harmony;
    private static bool _roundEndHookRegistered;

    private static Func<ItemComponent, List<(Vector2 center, List<Item> resources)>?>? TryCreateMineralClustersAccessor(Type? sonarType)
    {
        if (sonarType == null) { return null; }

        try
        {
            PropertyInfo? mineralClustersProp = AccessTools.Property(sonarType, "MineralClusters");
            if (mineralClustersProp == null) { return null; }

            var pComp = Expression.Parameter(typeof(ItemComponent), "c");
            var typed = Expression.Convert(pComp, sonarType);
            return Expression.Lambda<Func<ItemComponent, List<(Vector2 center, List<Item> resources)>?>>(
                Expression.Property(typed, mineralClustersProp),
                pComp).Compile();
        }
        catch
        {
            return null;
        }
    }

    public static void Apply()
    {
        if (_harmony != null) { return; }

        _harmony = new Harmony("improvedbots.sonar.oreminerals");

        if (SonarType != null && GetMineralClusters != null)
        {
            MethodInfo? drawMarkerMethod = AccessTools.Method(
                SonarType,
                "DrawMarker",
                [
                    typeof(SpriteBatch),
                    typeof(string),
                    typeof(Identifier),
                    typeof(object),
                    typeof(Vector2),
                    typeof(Vector2),
                    typeof(float),
                    typeof(Vector2),
                    typeof(float),
                    typeof(bool)
                ]);
            if (drawMarkerMethod != null)
            {
                _harmony.Patch(
                    drawMarkerMethod,
                    prefix: new HarmonyMethod(typeof(SonarOreMineralPatch), nameof(DrawMarkerPrefix)));
            }
        }

        MethodInfo? clientQuitMethod = AccessTools.Method("Barotrauma.Networking.GameClient:Quit");
        if (clientQuitMethod != null)
        {
            _harmony.Patch(
                clientQuitMethod,
                postfix: new HarmonyMethod(typeof(SonarOreMineralPatch), nameof(ClientQuitPostfix)));
        }

        MethodInfo? clientDisconnectMethod = AccessTools.Method("Barotrauma.Networking.GameClient:OnClientPeerDisconnect");
        if (clientDisconnectMethod != null)
        {
            _harmony.Patch(
                clientDisconnectMethod,
                postfix: new HarmonyMethod(typeof(SonarOreMineralPatch), nameof(ClientQuitPostfix)));
        }

        if (!_roundEndHookRegistered)
        {
            Plugin.HookService.RegisterHook<PluginRoundEndedDelegate>(OnRoundEnded);
            _roundEndHookRegistered = true;
        }
    }

    public static void Remove()
    {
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

        ClearCache();
        _harmony?.UnpatchSelf();
        _harmony = null;
    }

    private static void OnRoundEnded(GameSession _) => ClearCache();

    private static void ClientQuitPostfix() => ClearCache();

    private static void ClearCache()
    {
        OreLabelCache.Clear();
    }

    private static void DrawMarkerPrefix(
        ItemComponent __instance,
        ref string label,
        Identifier iconIdentifier,
        Vector2 worldPosition,
        bool onlyShowTextOnMouseOver)
    {
        if (!MineResourcesSettings.ShowOreMineralsOnSonar ||
            !onlyShowTextOnMouseOver ||
            iconIdentifier != MineralIconId ||
            __instance == null ||
            GetMineralClusters == null)
        {
            return;
        }

        LanguageIdentifier currentLanguage = GameSettings.CurrentConfig.Language;
        if (currentLanguage != _cachedLanguage)
        {
            OreLabelCache.Clear();
            _cachedLanguage = currentLanguage;
        }

        List<(Vector2 center, List<Item> resources)>? clusters = GetMineralClusters(__instance);
        if (clusters == null || clusters.Count == 0) { return; }

        Item? matchedItem = null;
        for (int i = 0; i < clusters.Count; i++)
        {
            if (clusters[i].center != worldPosition) { continue; }

            List<Item>? resources = clusters[i].resources;
            if (resources == null) { continue; }

            Item? firstAttached = null;
            for (int r = 0; r < resources.Count; r++)
            {
                Item candidate = resources[r];
                if (candidate == null || candidate.Removed) { continue; }

                if (candidate.GetComponent<Holdable>() is { Attached: true })
                {
                    firstAttached = candidate;
                    break;
                }
            }

            if (firstAttached?.Prefab == null) { continue; }

            matchedItem = firstAttached;
            if (firstAttached.Name == label)
            {
                break;
            }
        }

        if (matchedItem?.Prefab == null) { return; }

        Identifier oreId = matchedItem.Prefab.Identifier;
        if (!OreLabelCache.TryGetValue(oreId, out string? formattedLabel))
        {
            var deconstructItems = matchedItem.Prefab.DeconstructItems;
            var outputs = new List<OreMineralOutput>(deconstructItems.Length);
            for (int i = 0; i < deconstructItems.Length; i++)
            {
                DeconstructItem d = deconstructItems[i];
                if (d.ItemIdentifier.IsEmpty || d.Amount <= 0 || d.RequiredOtherItem is { Length: > 0 })
                {
                    continue;
                }

                string displayName = ItemPrefab.Prefabs.TryGet(d.ItemIdentifier, out ItemPrefab? outPrefab) &&
                                     !string.IsNullOrEmpty(outPrefab.Name?.Value)
                    ? outPrefab.Name.Value
                    : d.ItemIdentifier.Value;

                outputs.Add(new OreMineralOutput(d.ItemIdentifier.Value, displayName, d.Amount));
            }

            formattedLabel = OreMineralFormatter.FormatOreLabel(matchedItem.Name, outputs);
            OreLabelCache[oreId] = formattedLabel;
        }

        label = formattedLabel;
    }
}