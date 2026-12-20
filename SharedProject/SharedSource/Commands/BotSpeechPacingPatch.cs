using System;
using System.Collections.Generic;
using Barotrauma;
using Barotrauma.Networking;
using HarmonyLib;
using ImprovedBots.LootCorpses;
using ImprovedBots.MineResources;

namespace ImprovedBots.Commands;

/// <summary>
/// Spaces out consecutive AI chat messages from the same bot so back-to-back lines
/// are delivered with a natural pause rather than firing simultaneously, and suppresses
/// routine vanilla "I need diving gear / oxygen tank" chatter during ImprovedBots outside
/// mission prep (bots still report genuinely missing gear when they cannot find it).
/// </summary>
internal static class BotSpeechPacingPatch
{
    private const float MinGapSeconds = 2.2f;
    private const float MaxTotalDelaySeconds = 8.0f;

    private static readonly Identifier GetDivingGearDialogId = "getdivinggear".ToIdentifier();
    private static readonly Identifier GetOxygenTankDialogId = "getoxygentank".ToIdentifier();

    private static Harmony? _harmony;
    private static readonly object StateLock = new();
    private static readonly Dictionary<ushort, double> LastScheduledSpeakTime = new();

#pragma warning disable BHA0006
    private static readonly AccessTools.FieldRef<Character, List<AIChatMessage>>? ChatQueueRef =
        AccessTools.Field(typeof(Character), "aiChatMessageQueue") != null
            ? AccessTools.FieldRefAccess<Character, List<AIChatMessage>>("aiChatMessageQueue")
            : null;
#pragma warning restore BHA0006

    public static void Apply()
    {
        if (_harmony != null) { return; }

        _harmony = new Harmony("improvedbots.botspeech.pacing");

        var speakMethod = AccessTools.Method(
            typeof(Character),
            nameof(Character.Speak),
            new[]
            {
                typeof(string),
                typeof(ChatMessageType?),
                typeof(float),
                typeof(Identifier),
                typeof(float)
            });

        if (speakMethod != null)
        {
            _harmony.Patch(
                speakMethod,
                prefix: new HarmonyMethod(typeof(BotSpeechPacingPatch), nameof(SpeakPrefix)),
                postfix: new HarmonyMethod(typeof(BotSpeechPacingPatch), nameof(SpeakPostfix)));
        }

        Plugin.HookService.RegisterHook<PluginRoundEndedDelegate>(OnRoundEnded);
    }

    public static void Remove()
    {
        try
        {
            Plugin.HookService.DeregisterHook<PluginRoundEndedDelegate>(OnRoundEnded);
        }
        catch
        {
            // Ignore during shutdown.
        }

        _harmony?.UnpatchSelf();
        _harmony = null;

        lock (StateLock)
        {
            LastScheduledSpeakTime.Clear();
        }
    }

    private static void OnRoundEnded(GameSession _)
    {
        lock (StateLock)
        {
            LastScheduledSpeakTime.Clear();
        }
    }

    private static bool SpeakPrefix(Character __instance, Identifier identifier, out int __state)
    {
        __state = -1;
        if (__instance == null || __instance.IsPlayer || __instance.Removed)
        {
            return true;
        }

        // Suppress routine "I need diving gear!" / "I need an oxygen tank!" chatter while gearing up
        // for a Mine Resources or Loot Corpses mission; actual missing-gear alerts still speak normally.
        if ((identifier == GetDivingGearDialogId || identifier == GetOxygenTankDialogId) &&
            (MineResourcesCoordinator.IsBotMining(__instance) || LootCorpsesCoordinator.IsBotLooting(__instance)))
        {
            return false;
        }

        if (ChatQueueRef != null && ChatQueueRef(__instance) is List<AIChatMessage> queue)
        {
            __state = queue.Count;
        }
        return true;
    }

    private static void SpeakPostfix(Character __instance, int __state)
    {
        if (__state < 0 || __instance == null || __instance.IsPlayer || __instance.Removed || ChatQueueRef == null)
        {
            return;
        }

        if (ChatQueueRef(__instance) is not List<AIChatMessage> queue || queue.Count <= __state)
        {
            // Message was deduplicated or skipped by Character.Speak; leave timing untouched.
            return;
        }

        AIChatMessage added = queue[^1];
        double now = Timing.TotalTime;
        double desiredSendTime = now + Math.Max(0f, added.SendDelay);

        double prevScheduled = double.NegativeInfinity;
        for (int i = 0; i < queue.Count - 1; i++)
        {
            double t = now + Math.Max(0f, queue[i].SendDelay);
            if (t > prevScheduled)
            {
                prevScheduled = t;
            }
        }

        lock (StateLock)
        {
            if (LastScheduledSpeakTime.TryGetValue(__instance.ID, out double lastRecorded) &&
                lastRecorded > prevScheduled)
            {
                prevScheduled = lastRecorded;
            }

            if (prevScheduled > double.NegativeInfinity)
            {
                double minAllowedSendTime = prevScheduled + MinGapSeconds;
                if (desiredSendTime < minAllowedSendTime)
                {
                    float bumpedDelay = (float)(minAllowedSendTime - now);
                    added.SendDelay = Math.Clamp(bumpedDelay, Math.Max(0f, added.SendDelay), MaxTotalDelaySeconds);
                    desiredSendTime = now + added.SendDelay;
                }
            }

            LastScheduledSpeakTime[__instance.ID] = desiredSendTime;
        }
    }
}
