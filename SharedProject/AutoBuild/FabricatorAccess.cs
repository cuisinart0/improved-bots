using System.Collections.Immutable;
using System.Globalization;
using System.Reflection;
using Barotrauma;
using Barotrauma.Items.Components;
using HarmonyLib;

namespace ImprovedBots.AutoBuild;

/// <summary>
/// Cached reflection wrapper for private <see cref="Fabricator"/> and <see cref="Turret"/> members.
/// </summary>
internal static class FabricatorAccess
{
    private static readonly FieldInfo? FabricationRecipesField = AccessTools.Field("Barotrauma.Items.Components.Fabricator:fabricationRecipes");
    private static readonly FieldInfo? FabricatedItemField = AccessTools.Field("Barotrauma.Items.Components.Fabricator:fabricatedItem");
    private static readonly FieldInfo? UserField = AccessTools.Field("Barotrauma.Items.Components.Fabricator:user");
    private static readonly FieldInfo? StateField = AccessTools.Field("Barotrauma.Items.Components.Fabricator:state");
    private static readonly FieldInfo? AmountRemainingField = AccessTools.Field("Barotrauma.Items.Components.Fabricator:amountRemaining");
    private static readonly FieldInfo? FabricationLimitsField = AccessTools.Field("Barotrauma.Items.Components.Fabricator:fabricationLimits");

    private static readonly MethodInfo? StartFabricatingMethod = AccessTools.Method(
        "Barotrauma.Items.Components.Fabricator:StartFabricating", [typeof(FabricationRecipe), typeof(Character), typeof(bool)]);

    private static readonly MethodInfo? CancelFabricatingMethod = AccessTools.Method(
        "Barotrauma.Items.Components.Fabricator:CancelFabricating", [typeof(Character)]);

    private static readonly MethodInfo? GetRequiredTimeMethod = AccessTools.Method(
        "Barotrauma.Items.Components.Fabricator:GetRequiredTime", [typeof(FabricationRecipe), typeof(Character)]);

    private static readonly Func<Fabricator, FabricationRecipe, Character, float>? GetRequiredTimeDelegate =
        CreateGetRequiredTimeDelegate();

    private static Func<Fabricator, FabricationRecipe, Character, float>? CreateGetRequiredTimeDelegate()
    {
        if (GetRequiredTimeMethod == null) { return null; }
        try
        {
            return (Func<Fabricator, FabricationRecipe, Character, float>)Delegate.CreateDelegate(
                typeof(Func<Fabricator, FabricationRecipe, Character, float>),
                GetRequiredTimeMethod);
        }
        catch
        {
            return null;
        }
    }

    private static readonly FieldInfo? TurretCurrentTargetField = AccessTools.Field("Barotrauma.Items.Components.Turret:currentTarget");
    private static readonly FieldInfo? TurretCurrentChargeTimeField = AccessTools.Field("Barotrauma.Items.Components.Turret:currentChargeTime");

    public static IReadOnlyDictionary<uint, FabricationRecipe> GetRecipes(Fabricator fabricator)
    {
        if (fabricator == null || FabricationRecipesField == null)
        {
            return ImmutableDictionary<uint, FabricationRecipe>.Empty;
        }
        return FabricationRecipesField.GetValue(fabricator) as IReadOnlyDictionary<uint, FabricationRecipe>
            ?? ImmutableDictionary<uint, FabricationRecipe>.Empty;
    }

    public static FabricationRecipe? GetFabricatedItem(Fabricator fabricator) =>
        fabricator == null || FabricatedItemField == null
            ? null
            : FabricatedItemField.GetValue(fabricator) as FabricationRecipe;

    public static Character? GetUser(Fabricator fabricator) =>
        fabricator == null || UserField == null
            ? null
            : UserField.GetValue(fabricator) as Character;

    public static bool IsPaused(Fabricator fabricator)
    {
        if (fabricator == null || StateField == null) { return false; }
        object? val = StateField.GetValue(fabricator);
        return val != null && Convert.ToInt32(val, CultureInfo.InvariantCulture) == 2; // FabricatorState.Paused == 2
    }

    public static bool IsLimitExhausted(Fabricator fabricator, uint recipeHash)
    {
        if (fabricator == null || FabricationLimitsField == null) { return false; }
        if (FabricationLimitsField.GetValue(fabricator) is Dictionary<uint, int> limits &&
            limits.TryGetValue(recipeHash, out int remaining))
        {
            return remaining <= 0;
        }
        return false;
    }

    public static float GetRequiredTime(Fabricator fabricator, FabricationRecipe recipe, Character user)
    {
        if (fabricator == null || recipe == null || user == null)
        {
            return recipe?.RequiredTime ?? 10f;
        }

        if (GetRequiredTimeDelegate != null)
        {
            try
            {
                float f = GetRequiredTimeDelegate(fabricator, recipe, user);
                return float.IsFinite(f) ? f : recipe.RequiredTime;
            }
            catch
            {
                return recipe.RequiredTime;
            }
        }

        if (GetRequiredTimeMethod == null)
        {
            return recipe.RequiredTime;
        }

        try
        {
            object? res = GetRequiredTimeMethod.Invoke(fabricator, [recipe, user]);
            return res is float f && float.IsFinite(f) ? f : recipe.RequiredTime;
        }
        catch
        {
            return recipe.RequiredTime;
        }
    }

    public static void StartFabricating(Fabricator fabricator, FabricationRecipe recipe, Character user)
    {
        if (fabricator == null || recipe == null || user == null || StartFabricatingMethod == null) { return; }
        fabricator.AmountToFabricate = 1;
        AmountRemainingField?.SetValue(fabricator, 1);
        StartFabricatingMethod.Invoke(fabricator, [recipe, user, true]);
    }

    public static void CancelFabricating(Fabricator fabricator, Character? user = null)
    {
        if (fabricator == null || CancelFabricatingMethod == null) { return; }
        CancelFabricatingMethod.Invoke(fabricator, [user]);
    }

    public static bool HasCurrentTarget(Turret turret)
    {
        if (turret == null || TurretCurrentTargetField == null) { return false; }
        object? target = TurretCurrentTargetField.GetValue(turret);
        if (target == null) { return false; }
        if (target is Entity entity) { return !entity.Removed; }
        return true;
    }

    public static bool IsTurretCharging(Turret turret)
    {
        if (turret == null || TurretCurrentChargeTimeField == null) { return false; }
        return TurretCurrentChargeTimeField.GetValue(turret) is float f && f > 0f;
    }
}