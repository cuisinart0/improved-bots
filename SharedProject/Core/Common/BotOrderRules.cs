namespace ImprovedBots.Core.Common;

/// <summary>
/// Pure multiplayer bot-order acceptance rules shared by server handlers.
/// </summary>
public static class BotOrderRules
{
    /// <summary>
    /// Accepts a live bot order when the sender may issue orders, the feature gate allows the
    /// command (cancel remains allowed after disable), the target is a friendly crew bot, and
    /// an issuer with a character can be heard by that bot. Managers without a character skip hear.
    /// </summary>
    public static bool ShouldAcceptBotOrder(
        bool canIssueOrder,
        bool featureEnabled,
        bool isCancel,
        bool targetIsFriendlyCrewBot,
        bool senderHasCharacter,
        bool senderCanBeHeardByTarget)
    {
        if (!canIssueOrder) { return false; }
        if (!ImprovedBots.Core.Settings.FeatureGateRules.ShouldAcceptMissionCommand(featureEnabled, isCancel))
        {
            return false;
        }

        if (!targetIsFriendlyCrewBot) { return false; }
        if (senderHasCharacter && !senderCanBeHeardByTarget) { return false; }
        return true;
    }

    /// <summary>
    /// Accepts a loot tag when the sender may issue orders, loot is enabled, and an issuer with a
    /// character can be heard by at least one allied character. Managers without a character skip hear.
    /// </summary>
    public static bool ShouldAcceptLootTag(
        bool canIssueOrder,
        bool featureEnabled,
        bool senderHasCharacter,
        bool senderCanBeHeardByAllies)
    {
        if (!canIssueOrder || !featureEnabled) { return false; }
        if (senderHasCharacter && !senderCanBeHeardByAllies) { return false; }
        return true;
    }
}