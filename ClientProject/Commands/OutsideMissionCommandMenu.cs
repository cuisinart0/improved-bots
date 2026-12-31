using System.Globalization;
using ImprovedBots.Commands;
using Barotrauma;
using Microsoft.Xna.Framework;

namespace ImprovedBots.Client.Commands;

internal sealed class OutsideMissionCommandSpec
{
    public required Identifier Id { get; init; }
    public required string NameKey { get; init; }
    public required string DescriptionKey { get; init; }
    public required string ActiveDescriptionKey { get; init; }
    public required string FallbackName { get; init; }
    public required string FallbackActiveDescription { get; init; }
    public required Func<string, string> FallbackIdleDescription { get; init; }
    public required ExtendedCommandIcon Icon { get; init; }
    public required int Order { get; init; }
    public required Func<bool> IsFeatureEnabled { get; init; }
    public required Func<Character, bool> IsBotActive { get; init; }
    public required Func<float> GetRangeMeters { get; init; }
    public required Action<Character, Character?, bool> RequestToggle { get; init; }
}

/// <summary>
/// Registers toggleable outside-mission radial commands (e.g., Loot Corpses, Gather Resources)
/// with shared visibility, checked state, dynamic description, and dispatch behavior.
/// </summary>
internal static class OutsideMissionCommandMenu
{
    public static void Register(OutsideMissionCommandSpec spec)
    {
        ExtendedCommandRegistry.Register(new ExtendedCommand
        {
            Id = spec.Id,
            NameKey = spec.NameKey,
            DescriptionKey = spec.DescriptionKey,
            FallbackName = spec.FallbackName,
            Icon = spec.Icon,
            Color = ExtendedCommandDefaults.MenuColor,
            CheckedColor = Color.LightGreen,
            Order = spec.Order,
            RequireHearable = true,
            RequiresTargetBot = true,
            IsVisible = (bot, _) => spec.IsFeatureEnabled() && !bot.Removed && !bot.IsDead,
            IsChecked = (bot, _) => bot != null && spec.IsBotActive(bot),
            GetDynamicDescription = (targetBot, _) => BuildDescription(spec, targetBot),
            Execute = context =>
            {
                if (context.TargetBot == null || context.TargetBot.Removed || context.TargetBot.IsDead) { return; }
                bool cancel = spec.IsBotActive(context.TargetBot);
                spec.RequestToggle(context.TargetBot, context.Issuer, cancel);
            }
        });
    }

    public static void Unregister(Identifier id) =>
        ExtendedCommandRegistry.Unregister(id);

    private static string BuildDescription(OutsideMissionCommandSpec spec, Character? targetBot)
    {
        if (targetBot != null && spec.IsBotActive(targetBot))
        {
            return Localization.Get(spec.ActiveDescriptionKey, spec.FallbackActiveDescription);
        }

        string range = ((int)MathF.Round(spec.GetRangeMeters(), MidpointRounding.ToEven)).ToString(CultureInfo.InvariantCulture);
        string formatted = Localization.GetFormatted(
            spec.DescriptionKey,
            ("[range]", range)).Value;

        return string.IsNullOrWhiteSpace(formatted)
            ? spec.FallbackIdleDescription(range)
            : formatted;
    }
}