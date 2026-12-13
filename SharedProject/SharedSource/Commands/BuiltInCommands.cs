using Barotrauma;

namespace ImprovedBots.Commands;

/// <summary>
/// Registers built-in commands for the extended bot command menu.
/// </summary>
internal static class BuiltInCommands
{
#if DEBUG
    public static readonly Identifier SayHelloId = "improvedbots.sayhello".ToIdentifier();
#endif

    public static void RegisterAll()
    {
#if DEBUG
        ExtendedCommandRegistry.Register(new ExtendedCommand
        {
            Id = SayHelloId,
            NameKey = "improvedbots.command.sayhello",
            DescriptionKey = "improvedbots.command.sayhello.description",
            FallbackName = "Say hello",
            Icon = ExtendedCommandDefaults.SayHelloIcon,
            Color = ExtendedCommandDefaults.MenuColor,
            Order = 0,
            RequireHearable = true,
            IsVisible = (bot, _) => !bot.Removed && !bot.IsDead,
            Execute = ExecuteSayHello
        });
#endif
    }

#if DEBUG
    private static void ExecuteSayHello(ExtendedCommandContext context)
    {
        if (context.TargetBot == null || context.TargetBot.Removed || context.TargetBot.IsDead) { return; }

        var greeting = Localization.Get("improvedbots.command.sayhello.message", "Hello!");
        context.TargetBot.Speak(greeting, identifier: SayHelloId);
    }
#endif
}
