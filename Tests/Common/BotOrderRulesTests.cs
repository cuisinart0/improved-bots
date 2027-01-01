using ImprovedBots.Core.Common;

namespace ImprovedBots.Tests.Common;

public sealed class BotOrderRulesTests
{
    [Fact]
    public void ShouldAcceptBotOrder_RejectsMissingPermission()
    {
        BotOrderRules.ShouldAcceptBotOrder(
            canIssueOrder: false,
            featureEnabled: true,
            isCancel: false,
            targetIsFriendlyCrewBot: true,
            senderHasCharacter: true,
            senderCanBeHeardByTarget: true).Should().BeFalse();
    }

    [Fact]
    public void ShouldAcceptBotOrder_RejectsStartWhenFeatureOff()
    {
        BotOrderRules.ShouldAcceptBotOrder(
            canIssueOrder: true,
            featureEnabled: false,
            isCancel: false,
            targetIsFriendlyCrewBot: true,
            senderHasCharacter: true,
            senderCanBeHeardByTarget: true).Should().BeFalse();
    }

    [Fact]
    public void ShouldAcceptBotOrder_AcceptsCancelWhenFeatureOff()
    {
        BotOrderRules.ShouldAcceptBotOrder(
            canIssueOrder: true,
            featureEnabled: false,
            isCancel: true,
            targetIsFriendlyCrewBot: true,
            senderHasCharacter: true,
            senderCanBeHeardByTarget: true).Should().BeTrue();
    }

    [Fact]
    public void ShouldAcceptBotOrder_RejectsNonFriendlyCrewBot()
    {
        BotOrderRules.ShouldAcceptBotOrder(
            canIssueOrder: true,
            featureEnabled: true,
            isCancel: false,
            targetIsFriendlyCrewBot: false,
            senderHasCharacter: true,
            senderCanBeHeardByTarget: true).Should().BeFalse();
    }

    [Fact]
    public void ShouldAcceptBotOrder_RejectsUnhearableIssuerWithCharacter()
    {
        BotOrderRules.ShouldAcceptBotOrder(
            canIssueOrder: true,
            featureEnabled: true,
            isCancel: false,
            targetIsFriendlyCrewBot: true,
            senderHasCharacter: true,
            senderCanBeHeardByTarget: false).Should().BeFalse();
    }

    [Fact]
    public void ShouldAcceptBotOrder_AllowsManagerWithoutCharacter()
    {
        BotOrderRules.ShouldAcceptBotOrder(
            canIssueOrder: true,
            featureEnabled: true,
            isCancel: false,
            targetIsFriendlyCrewBot: true,
            senderHasCharacter: false,
            senderCanBeHeardByTarget: false).Should().BeTrue();
    }

    [Fact]
    public void ShouldAcceptLootTag_RejectsUnhearableIssuerWithCharacter()
    {
        BotOrderRules.ShouldAcceptLootTag(
            canIssueOrder: true,
            featureEnabled: true,
            senderHasCharacter: true,
            senderCanBeHeardByAllies: false).Should().BeFalse();
    }

    [Fact]
    public void ShouldAcceptLootTag_AllowsManagerWithoutCharacter()
    {
        BotOrderRules.ShouldAcceptLootTag(
            canIssueOrder: true,
            featureEnabled: true,
            senderHasCharacter: false,
            senderCanBeHeardByAllies: false).Should().BeTrue();
    }

    [Fact]
    public void ShouldAcceptLootTag_RejectsDisabledFeature()
    {
        BotOrderRules.ShouldAcceptLootTag(
            canIssueOrder: true,
            featureEnabled: false,
            senderHasCharacter: true,
            senderCanBeHeardByAllies: true).Should().BeFalse();
    }
}