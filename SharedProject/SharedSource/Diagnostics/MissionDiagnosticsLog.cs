using System;
using System.Globalization;
using System.IO;
using System.Security;
using System.Text;
using Barotrauma;
using Microsoft.Xna.Framework;

namespace ImprovedBots.Diagnostics;

/// <summary>
/// Rolling diagnostic trace log for outside bot missions (Loot Corpses &amp; Mine Resources),
/// written to <c>%TEMP%/ImprovedBots/missions.log</c> (e.g. <c>/tmp/ImprovedBots/missions.log</c> on Linux).
/// </summary>
internal static class MissionDiagnosticsLog
{
    public const int MaxLogBytes = 256 * 1024;
    public const float HeartbeatIntervalSeconds = 1.5f;

    private static readonly object Sync = new();

    public static readonly string LogPath = Path.Combine(Path.GetTempPath(), "ImprovedBots", "missions.log");
    private static readonly string BackupLogPath = Path.Combine(Path.GetTempPath(), "ImprovedBots", "missions.prev.log");

    public static void Write(
        Character? bot,
        AIObjectiveManager? objectiveManager,
        string feature,
        string phase,
        string evt,
        string? details = null)
    {
        try
        {
            var sb = new StringBuilder(320);
            sb.Append(DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture));
            sb.Append(" [").Append(feature).Append("] ");

            if (bot != null)
            {
                sb.Append(bot.Name).Append("(#").Append(bot.ID).Append(") ");
            }
            else
            {
                sb.Append("bot=null ");
            }

            sb.Append("phase=").Append(phase);
            sb.Append(" event=").Append(evt);

            if (bot != null && !bot.Removed)
            {
                string room = bot.CurrentHull?.RoomName ?? "outside";
                Vector2 anchor = Submarine.MainSub?.WorldPosition ?? Vector2.Zero;
                Vector2 relPos = bot.WorldPosition - anchor;
                Vector2 vel = bot.AnimController?.Collider?.LinearVelocity ?? Vector2.Zero;

                float healthPct = bot.MaxVitality > 0f ? (bot.Vitality / bot.MaxVitality) * 100f : 0f;
                float bleed = bot.CharacterHealth?.GetAfflictionStrengthByIdentifier("bleeding".ToIdentifier()) ?? 0f;
                float suitO2 = GetWornDivingSuitOxygenPercent(bot);
                string hands = DescribeHands(bot);

                sb.Append("; room=").Append(room);
                sb.Append("; pos=(").Append(relPos.X.ToString("F0", CultureInfo.InvariantCulture))
                  .Append(',').Append(relPos.Y.ToString("F0", CultureInfo.InvariantCulture)).Append(')');
                sb.Append("; vel=(").Append(vel.X.ToString("F1", CultureInfo.InvariantCulture))
                  .Append(',').Append(vel.Y.ToString("F1", CultureInfo.InvariantCulture)).Append(')');
                sb.Append("; hp=").Append(healthPct.ToString("F0", CultureInfo.InvariantCulture)).Append('%');
                sb.Append("; bleed=").Append(bleed.ToString("F0", CultureInfo.InvariantCulture));
                sb.Append("; o2=").Append(bot.Oxygen.ToString("F0", CultureInfo.InvariantCulture));
                sb.Append("; suitO2=").Append(suitO2 >= 0f ? suitO2.ToString("F0", CultureInfo.InvariantCulture) + "%" : "none");
                sb.Append("; inWater=").Append(bot.AnimController?.InWater ?? false);
                sb.Append("; stun=").Append(bot.Stun.ToString("F1", CultureInfo.InvariantCulture));
                sb.Append("; hands=").Append(hands);

                if (bot.AIController is HumanAIController humanAi)
                {
                    var path = humanAi.PathSteering?.CurrentPath;
                    sb.Append("; pathNode=").Append(path?.CurrentNode != null ? path.CurrentNode.ID.ToString(CultureInfo.InvariantCulture) : "none");
                    if (path != null)
                    {
                        sb.Append("; pathUnreachable=").Append(path.Unreachable);
                        sb.Append("; pathFinished=").Append(path.Finished);
                    }
                }
            }

            if (objectiveManager != null)
            {
                sb.Append("; order=").Append(objectiveManager.CurrentOrder?.DebugTag ?? "none");
                sb.Append("; root=").Append(objectiveManager.CurrentObjective?.DebugTag ?? "none");
                sb.Append("; active=").Append(objectiveManager.GetActiveObjective()?.DebugTag ?? "none");
            }

            if (!string.IsNullOrEmpty(details))
            {
                sb.Append("; ").Append(details);
            }

            sb.AppendLine();
            AppendLine(sb.ToString());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
        {
            // Never disrupt gameplay if temp log directory is unavailable.
        }
        catch
        {
            // Swallow any diagnostic formatting edge case safely.
        }
    }

    private static float GetWornDivingSuitOxygenPercent(Character bot)
    {
        Item? suit = bot.Inventory?.FindEquippedItemByTag(Tags.HeavyDivingGear)
                     ?? bot.Inventory?.FindEquippedItemByTag(Tags.LightDivingGear);
        if (suit?.OwnInventory == null) { return -1f; }

        float best = 0f;
        foreach (Item contained in suit.OwnInventory.AllItems)
        {
            if (contained != null && !contained.Removed && contained.HasTag(Tags.OxygenSource))
            {
                if (contained.ConditionPercentage > best)
                {
                    best = contained.ConditionPercentage;
                }
            }
        }
        return best;
    }

    private static string DescribeHands(Character bot)
    {
        var inv = bot.Inventory;
        if (inv == null) { return "none"; }

        Item? right = inv.GetItemInLimbSlot(InvSlotType.RightHand);
        Item? left = inv.GetItemInLimbSlot(InvSlotType.LeftHand);

        if (right == null && left == null) { return "empty"; }
        if (right == left && right != null) { return right.Prefab.Identifier.Value + "(2H)"; }

        string r = right?.Prefab.Identifier.Value ?? "-";
        string l = left?.Prefab.Identifier.Value ?? "-";
        return $"{r}/{l}";
    }

    private static void AppendLine(string line)
    {
        int byteCount = Encoding.UTF8.GetByteCount(line);
        if (byteCount > MaxLogBytes) { return; }

        lock (Sync)
        {
            string? dir = Path.GetDirectoryName(LogPath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var info = new FileInfo(LogPath);
            if (info.Exists && info.Length + byteCount > MaxLogBytes)
            {
                try
                {
                    if (File.Exists(BackupLogPath))
                    {
                        File.Delete(BackupLogPath);
                    }
                    File.Move(LogPath, BackupLogPath);
                }
                catch
                {
                    File.WriteAllText(LogPath, line, Encoding.UTF8);
                    return;
                }
            }

            File.AppendAllText(LogPath, line, Encoding.UTF8);
        }
    }
}
