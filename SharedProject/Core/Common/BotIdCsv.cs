using System.Globalization;

namespace ImprovedBots.Core.Common;

/// <summary>
/// Pure CSV codec for synchronizing active bot entity IDs and optional returning/outside flags
/// (<c>:R</c>, <c>:O</c>) between server and clients.
/// </summary>
public static class BotIdCsv
{
    public const string ReturningSuffix = ":R";
    public const string OutsideSuffix = ":O";

    public static string FormatIds(IEnumerable<ushort>? botIds)
    {
        if (botIds == null) { return string.Empty; }
        return string.Join(
',',
            botIds
                .Where(id => id != 0)
                .Distinct()
                .Order()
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

    public static string FormatStates(IReadOnlyCollection<(ushort BotId, bool IsReturning)>? states) =>
        FormatStates(states?.Select(s => (s.BotId, s.IsReturning, IsOutside: false)).ToList());

    public static string FormatStates(IReadOnlyCollection<(ushort BotId, bool IsReturning, bool IsOutside)>? states)
    {
        if (states == null || states.Count == 0) { return string.Empty; }
        return string.Join(
',',
            states.Select(s =>
            {
                string id = s.BotId.ToString(CultureInfo.InvariantCulture);
                if (s.IsReturning) { id += ReturningSuffix; }
                if (s.IsOutside) { id += OutsideSuffix; }
                return id;
            }));
    }

    public static void ParseStates(string? csv, HashSet<ushort> activeBots, HashSet<ushort> returningBots) =>
        ParseStates(csv, activeBots, returningBots, outsideBots: null);

    public static void ParseStates(
        string? csv,
        HashSet<ushort> activeBots,
        HashSet<ushort> returningBots,
        HashSet<ushort>? outsideBots)
    {
        activeBots.Clear();
        returningBots.Clear();
        outsideBots?.Clear();
        if (string.IsNullOrWhiteSpace(csv)) { return; }

        foreach (string part in csv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string idPart = part;
            bool isOutside = false;
            bool isReturning = false;
            if (idPart.EndsWith(OutsideSuffix, StringComparison.Ordinal))
            {
                isOutside = true;
                idPart = idPart[..^OutsideSuffix.Length];
            }

            if (idPart.EndsWith(ReturningSuffix, StringComparison.Ordinal))
            {
                isReturning = true;
                idPart = idPart[..^ReturningSuffix.Length];
            }

            if (ushort.TryParse(idPart, NumberStyles.Integer, CultureInfo.InvariantCulture, out ushort id) && id != 0)
            {
                activeBots.Add(id);
                if (isReturning)
                {
                    returningBots.Add(id);
                }

                if (isOutside)
                {
                    outsideBots?.Add(id);
                }
            }
        }
    }
}