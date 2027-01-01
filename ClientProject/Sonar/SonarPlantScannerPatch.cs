using System.Linq.Expressions;
using System.Reflection;
using Barotrauma;
using Barotrauma.Items.Components;
using HarmonyLib;
using ImprovedBots.Common.Items;
using ImprovedBots.MineResources;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace ImprovedBots.Client.Sonar;

/// <summary>
/// Displays harvestable wild plants on sonar with a green-tinted mineral marker
/// whenever the sonar's Mineral Scanner upgrade is active.
/// </summary>
internal static class SonarPlantScannerPatch
{
    private sealed class PlantCluster(Vector2 center, List<Item> resources)
    {
        public readonly Vector2 Center = center;
        public readonly List<Item> Resources = resources;
        public readonly object MarkerKey = new();
    }

    private sealed class SonarAccessors
    {
        public readonly Func<ItemComponent, bool> IsEligibleActiveMineralSonar;
        public readonly Func<ItemComponent, Vector2> GetTransducerPos;
        public readonly Func<ItemComponent, Vector2, Vector2, bool> CheckResourceMarkerVisibility;
        public readonly Action<ItemComponent, SpriteBatch, string, Identifier, object, Vector2, Vector2, float, Vector2, float, bool> DrawMarker;
        public readonly Func<ItemComponent, Vector2> GetDisplayOffset;
        public readonly Func<ItemComponent, float> GetDisplayScale;
        public readonly Func<ItemComponent, float> GetDisplayRadius;
        public readonly Func<ItemComponent, bool> GetDetectSubmarineWalls;
        public readonly Func<ItemComponent, Vector2> GetCenter;
        public readonly Func<ItemComponent, List<(Vector2 pos, float strength)>> GetDisruptedDirections;
        public readonly Func<ItemComponent, Dictionary<Identifier, Tuple<Sprite, Color>>> GetTargetIcons;

        private SonarAccessors(
            Func<ItemComponent, bool> isEligibleActiveMineralSonar,
            Func<ItemComponent, Vector2> getTransducerPos,
            Func<ItemComponent, Vector2, Vector2, bool> checkResourceMarkerVisibility,
            Action<ItemComponent, SpriteBatch, string, Identifier, object, Vector2, Vector2, float, Vector2, float, bool> drawMarker,
            Func<ItemComponent, Vector2> getDisplayOffset,
            Func<ItemComponent, float> getDisplayScale,
            Func<ItemComponent, float> getDisplayRadius,
            Func<ItemComponent, bool> getDetectSubmarineWalls,
            Func<ItemComponent, Vector2> getCenter,
            Func<ItemComponent, List<(Vector2 pos, float strength)>> getDisruptedDirections,
            Func<ItemComponent, Dictionary<Identifier, Tuple<Sprite, Color>>> getTargetIcons)
        {
            IsEligibleActiveMineralSonar = isEligibleActiveMineralSonar;
            GetTransducerPos = getTransducerPos;
            CheckResourceMarkerVisibility = checkResourceMarkerVisibility;
            DrawMarker = drawMarker;
            GetDisplayOffset = getDisplayOffset;
            GetDisplayScale = getDisplayScale;
            GetDisplayRadius = getDisplayRadius;
            GetDetectSubmarineWalls = getDetectSubmarineWalls;
            GetCenter = getCenter;
            GetDisruptedDirections = getDisruptedDirections;
            GetTargetIcons = getTargetIcons;
        }

        public static SonarAccessors? TryCreate(Type? sonarType)
        {
            if (sonarType == null) { return null; }

            try
            {
                var pComp = Expression.Parameter(typeof(ItemComponent), "c");
                var typed = Expression.Convert(pComp, sonarType);

                PropertyInfo? hasMineralScanner = AccessTools.Property(sonarType, "HasMineralScanner");
                PropertyInfo? useMineralScanner = AccessTools.Property(sonarType, "UseMineralScanner");
                PropertyInfo? currentMode = AccessTools.Property(sonarType, "CurrentMode");
                PropertyInfo? hasPower = AccessTools.Property(sonarType, "HasPower");
                PropertyInfo? detectSubWalls = AccessTools.Property(sonarType, "DetectSubmarineWalls");
                PropertyInfo? displayOffset = AccessTools.Property(sonarType, "DisplayOffset");
                PropertyInfo? displayScale = AccessTools.Property(sonarType, "DisplayScale");
                PropertyInfo? displayRadius = AccessTools.Property(sonarType, "DisplayRadius");
                PropertyInfo? itemProp = AccessTools.Property("Barotrauma.Items.Components.ItemComponent:Item");
                PropertyInfo? currentHullProp = AccessTools.Property("Barotrauma.Item:CurrentHull");

                MethodInfo? getTransducerPos = AccessTools.Method(sonarType, "GetTransducerPos");
                MethodInfo? checkVisibility = AccessTools.Method(
                    sonarType,
                    "CheckResourceMarkerVisibility",
                    [typeof(Vector2), typeof(Vector2)]);
                MethodInfo? drawMarker = AccessTools.Method(
                    sonarType,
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

                FieldInfo? centerField = AccessTools.Field(sonarType, "center");
                FieldInfo? disruptedField = AccessTools.Field(sonarType, "disruptedDirections");
                FieldInfo? targetIconsField = AccessTools.Field(sonarType, "targetIcons");

                if (hasMineralScanner == null || useMineralScanner == null || currentMode == null ||
                    hasPower == null || detectSubWalls == null || displayOffset == null ||
                    displayScale == null || displayRadius == null || itemProp == null ||
                    currentHullProp == null || getTransducerPos == null || checkVisibility == null ||
                    drawMarker == null || centerField == null || disruptedField == null ||
                    targetIconsField == null)
                {
                    return null;
                }

                Type modeEnumType = currentMode.PropertyType;
                object activeModeValue = Enum.Parse(modeEnumType, "Active");

                var eligibleExpr = Expression.AndAlso(
                    Expression.Property(typed, hasMineralScanner),
                    Expression.AndAlso(
                        Expression.Property(typed, useMineralScanner),
                        Expression.AndAlso(
                            Expression.Equal(
                                Expression.Property(typed, currentMode),
                                Expression.Constant(activeModeValue, modeEnumType)),
                            Expression.AndAlso(
                                Expression.Property(typed, hasPower),
                                Expression.OrElse(
                                    Expression.Equal(
                                        Expression.Property(Expression.Property(pComp, itemProp), currentHullProp),
                                        Expression.Constant(null, typeof(Hull))),
                                    Expression.Not(Expression.Property(typed, detectSubWalls)))))));

                var isEligibleFn = Expression.Lambda<Func<ItemComponent, bool>>(eligibleExpr, pComp).Compile();
                var getTransducerFn = Expression.Lambda<Func<ItemComponent, Vector2>>(
                    Expression.Call(typed, getTransducerPos), pComp).Compile();

                var pPos1 = Expression.Parameter(typeof(Vector2), "pos1");
                var pPos2 = Expression.Parameter(typeof(Vector2), "pos2");
                var checkVisFn = Expression.Lambda<Func<ItemComponent, Vector2, Vector2, bool>>(
                    Expression.Call(typed, checkVisibility, pPos1, pPos2),
                    pComp, pPos1, pPos2).Compile();

                var pSb = Expression.Parameter(typeof(SpriteBatch), "sb");
                var pLabel = Expression.Parameter(typeof(string), "label");
                var pIconId = Expression.Parameter(typeof(Identifier), "iconId");
                var pTargetId = Expression.Parameter(typeof(object), "targetId");
                var pWorldPos = Expression.Parameter(typeof(Vector2), "worldPos");
                var pTransPos = Expression.Parameter(typeof(Vector2), "transPos");
                var pScale = Expression.Parameter(typeof(float), "scale");
                var pCenter = Expression.Parameter(typeof(Vector2), "center");
                var pRadius = Expression.Parameter(typeof(float), "radius");
                var pHoverOnly = Expression.Parameter(typeof(bool), "hoverOnly");

                var drawMarkerFn = Expression.Lambda<Action<ItemComponent, SpriteBatch, string, Identifier, object, Vector2, Vector2, float, Vector2, float, bool>>(
                    Expression.Call(typed, drawMarker, pSb, pLabel, pIconId, pTargetId, pWorldPos, pTransPos, pScale, pCenter, pRadius, pHoverOnly),
                    pComp, pSb, pLabel, pIconId, pTargetId, pWorldPos, pTransPos, pScale, pCenter, pRadius, pHoverOnly).Compile();

                var getDisplayOffsetFn = Expression.Lambda<Func<ItemComponent, Vector2>>(
                    Expression.Property(typed, displayOffset), pComp).Compile();
                var getDisplayScaleFn = Expression.Lambda<Func<ItemComponent, float>>(
                    Expression.Property(typed, displayScale), pComp).Compile();
                var getDisplayRadiusFn = Expression.Lambda<Func<ItemComponent, float>>(
                    Expression.Property(typed, displayRadius), pComp).Compile();
                var getDetectSubWallsFn = Expression.Lambda<Func<ItemComponent, bool>>(
                    Expression.Property(typed, detectSubWalls), pComp).Compile();
                var getCenterFn = Expression.Lambda<Func<ItemComponent, Vector2>>(
                    Expression.Field(typed, centerField), pComp).Compile();
                var getDisruptedFn = Expression.Lambda<Func<ItemComponent, List<(Vector2 pos, float strength)>>>(
                    Expression.Field(typed, disruptedField), pComp).Compile();
                var getTargetIconsFn = Expression.Lambda<Func<ItemComponent, Dictionary<Identifier, Tuple<Sprite, Color>>>>(
                    Expression.Field(typed, targetIconsField), pComp).Compile();

                return new SonarAccessors(
                    isEligibleFn,
                    getTransducerFn,
                    checkVisFn,
                    drawMarkerFn,
                    getDisplayOffsetFn,
                    getDisplayScaleFn,
                    getDisplayRadiusFn,
                    getDetectSubWallsFn,
                    getCenterFn,
                    getDisruptedFn,
                    getTargetIconsFn);
            }
            catch
            {
                return null;
            }
        }
    }

    private static readonly Identifier MineralIconId = "mineral".ToIdentifier();
    private static readonly Identifier PlantIconId = "improvedbots_plant".ToIdentifier();
    private static readonly Color PlantMarkerColor = new(115, 235, 130, 255);

    private static readonly Type? SonarType = AccessTools.TypeByName("Barotrauma.Items.Components.Sonar");
    private static readonly SonarAccessors? Accessors = SonarAccessors.TryCreate(SonarType);

    private static readonly List<PlantCluster> PlantClusters = [];
    private static Level? _cachedLevel;
    private static Harmony? _harmony;
    private static bool _roundEndHookRegistered;

    public static void Apply()
    {
        if (_harmony != null) { return; }

        _harmony = new Harmony("improvedbots.sonar.plantscanner");

        if (SonarType != null && Accessors != null)
        {
            var drawSonarMethod = AccessTools.Method(
                SonarType,
                "DrawSonar",
                [typeof(SpriteBatch), typeof(Rectangle)]);
            if (drawSonarMethod != null)
            {
                _harmony.Patch(
                    drawSonarMethod,
                    postfix: new HarmonyMethod(typeof(SonarPlantScannerPatch), nameof(DrawSonarPostfix)));
            }
        }

        var clientQuitMethod = AccessTools.Method("Barotrauma.Networking.GameClient:Quit");
        if (clientQuitMethod != null)
        {
            _harmony.Patch(
                clientQuitMethod,
                postfix: new HarmonyMethod(typeof(SonarPlantScannerPatch), nameof(ClientQuitPostfix)));
        }

        var clientDisconnectMethod = AccessTools.Method("Barotrauma.Networking.GameClient:OnClientPeerDisconnect");
        if (clientDisconnectMethod != null)
        {
            _harmony.Patch(
                clientDisconnectMethod,
                postfix: new HarmonyMethod(typeof(SonarPlantScannerPatch), nameof(ClientQuitPostfix)));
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
        _cachedLevel = null;
        PlantClusters.Clear();
    }

    private static void EnsurePlantClusters(Level level)
    {
        if (ReferenceEquals(_cachedLevel, level)) { return; }

        _cachedLevel = level;
        PlantClusters.Clear();

        var pathPoints = level.PathPoints;
        if (pathPoints != null)
        {
            for (int p = 0; p < pathPoints.Count; p++)
            {
                var clusters = pathPoints[p].ClusterLocations;
                if (clusters == null) { continue; }

                for (int c = 0; c < clusters.Count; c++)
                {
                    TryAddCluster(clusters[c].Resources);
                }
            }
        }

        var abyssResources = level.AbyssResources;
        if (abyssResources != null)
        {
            for (int c = 0; c < abyssResources.Count; c++)
            {
                TryAddCluster(abyssResources[c].Resources);
            }
        }
    }

    private static void TryAddCluster(List<Item>? resources)
    {
        if (resources == null || resources.Count == 0) { return; }

        Vector2 sum = Vector2.Zero;
        int count = 0;
        bool hasHarvestablePlant = false;

        for (int i = 0; i < resources.Count; i++)
        {
            Item r = resources[i];
            if (r == null || r.Removed) { continue; }

            sum += r.WorldPosition;
            count++;

            if (!hasHarvestablePlant &&
                r.HasTag(MineableResource.PlantTag) &&
                MineableResource.GetHandPickablePlant(r) != null)
            {
                hasHarvestablePlant = true;
            }
        }

        if (hasHarvestablePlant && count > 0)
        {
            PlantClusters.Add(new PlantCluster(sum / count, resources));
        }
    }

    private static void DrawSonarPostfix(ItemComponent __instance, SpriteBatch spriteBatch)
    {
        if (!MineResourcesSettings.ShowPlantsOnSonar ||
            __instance == null ||
            Accessors == null ||
            !Accessors.IsEligibleActiveMineralSonar(__instance))
        {
            return;
        }

        Level? level = Level.Loaded;
        if (level == null || level.Generating) { return; }

        EnsurePlantClusters(level);
        if (PlantClusters.Count == 0) { return; }

        var targetIcons = Accessors.GetTargetIcons(__instance);
        if (targetIcons != null &&
            !targetIcons.ContainsKey(PlantIconId) &&
            targetIcons.TryGetValue(MineralIconId, out var mineralIcon) &&
            mineralIcon?.Item1 != null)
        {
            targetIcons[PlantIconId] = new Tuple<Sprite, Color>(mineralIcon.Item1, PlantMarkerColor);
        }

        Vector2 transducerCenter = Accessors.GetTransducerPos(__instance);
        if (__instance.Item.Submarine != null && !Accessors.GetDetectSubmarineWalls(__instance))
        {
            transducerCenter += Accessors.GetDisplayOffset(__instance);
        }

        Vector2 centerVal = Accessors.GetCenter(__instance);
        List<(Vector2 pos, float strength)>? disrupted = Accessors.GetDisruptedDirections(__instance);
        float radius = Accessors.GetDisplayRadius(__instance) * 0.95f;
        float scale = Accessors.GetDisplayScale(__instance);

        for (int c = 0; c < PlantClusters.Count; c++)
        {
            PlantCluster cluster = PlantClusters[c];
            Item? firstPlant = null;

            for (int r = 0; r < cluster.Resources.Count; r++)
            {
                Item item = cluster.Resources[r];
                if (item == null ||
                    item.Removed ||
                    item.ParentInventory != null ||
                    item.Submarine != null ||
                    !item.HasTag(MineableResource.PlantTag) ||
                    MineableResource.GetHandPickablePlant(item) == null)
                {
                    continue;
                }

                firstPlant = item;
                break;
            }

            if (firstPlant == null) { continue; }

            if (!Accessors.CheckResourceMarkerVisibility(__instance, cluster.Center, transducerCenter))
            {
                continue;
            }

            if (disrupted != null && disrupted.Count > 0)
            {
                Vector2 diff = cluster.Center - transducerCenter;
                float lenSq = diff.LengthSquared();
                if (lenSq > 0.0001f)
                {
                    Vector2 dir = diff / MathF.Sqrt(lenSq);
                    bool isDisrupted = false;
                    for (int d = 0; d < disrupted.Count; d++)
                    {
                        if (Vector2.Dot(dir, disrupted[d].pos) > 1.0f - disrupted[d].strength)
                        {
                            isDisrupted = true;
                            break;
                        }
                    }
                    if (isDisrupted) { continue; }
                }
            }

            Accessors.DrawMarker(
                __instance,
                spriteBatch,
                firstPlant.Name,
                PlantIconId,
                cluster.MarkerKey,
                cluster.Center,
                transducerCenter,
                scale,
                centerVal,
                radius,
                true);
        }
    }
}