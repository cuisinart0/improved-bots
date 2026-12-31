using System;
using System.Collections.Generic;
using System.Text;

namespace ImprovedBots.Core.Sonar;

public readonly record struct OreMineralOutput(string Key, string DisplayName, int Amount);

public static class OreMineralFormatter
{
    public static string FormatMinerals(IReadOnlyList<OreMineralOutput>? outputs)
    {
        if (outputs == null || outputs.Count == 0) { return string.Empty; }

        var order = new List<string>();
        var totals = new Dictionary<string, (string DisplayName, int Amount)>(StringComparer.OrdinalIgnoreCase);

        for (int i = 0; i < outputs.Count; i++)
        {
            OreMineralOutput entry = outputs[i];
            if (string.IsNullOrWhiteSpace(entry.Key) ||
                string.IsNullOrWhiteSpace(entry.DisplayName) ||
                entry.Amount <= 0)
            {
                continue;
            }

            if (totals.TryGetValue(entry.Key, out var existing))
            {
                totals[entry.Key] = (existing.DisplayName, existing.Amount + entry.Amount);
            }
            else
            {
                order.Add(entry.Key);
                totals[entry.Key] = (entry.DisplayName, entry.Amount);
            }
        }

        if (order.Count == 0) { return string.Empty; }

        var sb = new StringBuilder();
        for (int i = 0; i < order.Count; i++)
        {
            if (i > 0)
            {
                sb.Append(", ");
            }

            var (displayName, amount) = totals[order[i]];
            sb.Append(displayName);
            if (amount > 1)
            {
                sb.Append(" x");
                sb.Append(amount);
            }
        }

        return sb.ToString();
    }

    public static string FormatOreLabel(string oreName, IReadOnlyList<OreMineralOutput>? outputs)
    {
        string minerals = FormatMinerals(outputs);
        if (string.IsNullOrWhiteSpace(oreName) || string.IsNullOrEmpty(minerals))
        {
            return oreName;
        }

        return $"{oreName}\n({minerals})";
    }
}
