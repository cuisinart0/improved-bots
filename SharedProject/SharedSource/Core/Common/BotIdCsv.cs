using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace ImprovedBots.Core.Common;

/// <summary>
/// Pure CSV codec for synchronizing active bot entity IDs and optional returning flags (<c>:R</c>)
/// between server and clients.
/// </summary>
public static class BotIdCsv
{
    public const string ReturningSuffix = ":R";

    public static string FormatIds(IEnumerable<ushort>? botIds)
    {
        if (botIds == null) { return string.Empty; }
        return string.Join(
            ",",
            botIds
                .Where(id => id != 0)
                .Distinct()
                .OrderBy(id => id)
                .Select(id => id.ToString(CultureInfo.InvariantCulture)));
    }

    public static List<ushort> ParseIds(string? csv)
    {
        var ids = new List<ushort>();
        if (string.IsNullOrWhiteSpace(csv)) { return ids; }

        foreach (string part in csv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (ushort.TryParse(part, NumberStyles.Integer, CultureInfo.InvariantCulture, out ushort id) && id != 0)
            {
                ids.Add(id);
            }
        }
        return ids;
    }

    public static string FormatStates(IReadOnlyCollection<(ushort BotId, bool IsReturning)>? states)
    {
        if (states == null || states.Count == 0) { return string.Empty; }
        return string.Join(
            ",",
            states.Select(s => s.IsReturning
                ? $"{s.BotId.ToString(CultureInfo.InvariantCulture)}{ReturningSuffix}"
                : s.BotId.ToString(CultureInfo.InvariantCulture)));
    }

    public static void ParseStates(string? csv, HashSet<ushort> activeBots, HashSet<ushort> returningBots)
    {
        activeBots.Clear();
        returningBots.Clear();
        if (string.IsNullOrWhiteSpace(csv)) { return; }

        foreach (string part in csv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            bool isReturning = part.EndsWith(ReturningSuffix, StringComparison.Ordinal);
            string idPart = isReturning ? part[..^ReturningSuffix.Length] : part;
            if (ushort.TryParse(idPart, NumberStyles.Integer, CultureInfo.InvariantCulture, out ushort id))
            {
                activeBots.Add(id);
                if (isReturning)
                {
                    returningBots.Add(id);
                }
            }
        }
    }
}
