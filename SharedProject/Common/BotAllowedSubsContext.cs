using Barotrauma;

namespace ImprovedBots.Common;

/// <summary>
/// Cached home submarine and allowed player-sub set for one bot.
/// </summary>
public sealed class BotAllowedSubsContext
{
    public Submarine? HomeSub { get; private set; }
    public HashSet<Submarine> Allowed { get; } = [];

    public Submarine? Refresh(Character bot)
    {
        HomeSub = BotLootAndReturnHelpers.ResolveHomeSub(bot, Allowed);
        return HomeSub;
    }

    public bool IsOnAllowedSub(Character bot) =>
        bot.CurrentHull != null && bot.IsOnAllowedSub(Allowed);
}