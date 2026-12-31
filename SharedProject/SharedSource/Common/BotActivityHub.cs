using System;
using System.Collections.Generic;
using Barotrauma;

namespace ImprovedBots.Common;

[Flags]
public enum BotActivityCategory
{
    None = 0,
    /// <summary>One-shot outside missions (e.g., Mine Resources, Loot Corpses).</summary>
    OutsideExcursion = 1 << 0,
    /// <summary>Persistent looting while actively executing a loot run.</summary>
    ActiveLooting = 1 << 1,
    OutsideMission = OutsideExcursion | ActiveLooting,
    /// <summary>Loadout "Gear up" order.</summary>
    GearUp = 1 << 2,
    /// <summary>Active Auto-Build fabrication/deconstruction job.</summary>
    AutoBuild = 1 << 3,
    /// <summary>Active Auto-Refill Reactor job.</summary>
    AutoRefillReactor = 1 << 4,
    /// <summary>Away Team roster membership.</summary>
    AwayTeamMember = 1 << 5,
    SubmarineTask = AutoBuild | AutoRefillReactor,
    All = OutsideMission | GearUp | SubmarineTask | AwayTeamMember
}

public sealed class BotActivityRegistration
{
    public required string Id { get; init; }
    public required BotActivityCategory Category { get; init; }
    public required Func<Character, bool> IsActive { get; init; }
    public Action<Character>? Cancel { get; init; }
    public Action<Character>? Recall { get; init; }
}

/// <summary>
/// Central registry for cross-feature bot activity queries, yielding, and cancellation.
/// Features register once during <c>Init()</c> instead of importing and polling sibling coordinators.
/// </summary>
public static class BotActivityHub
{
    private static readonly List<BotActivityRegistration> Registrations = new();

    public static void Register(BotActivityRegistration registration)
    {
        if (registration == null || string.IsNullOrEmpty(registration.Id)) { return; }

        for (int i = 0; i < Registrations.Count; i++)
        {
            if (string.Equals(Registrations[i].Id, registration.Id, StringComparison.Ordinal))
            {
                Registrations[i] = registration;
                return;
            }
        }

        Registrations.Add(registration);
    }

    public static void Unregister(string id)
    {
        if (string.IsNullOrEmpty(id)) { return; }

        for (int i = Registrations.Count - 1; i >= 0; i--)
        {
            if (string.Equals(Registrations[i].Id, id, StringComparison.Ordinal))
            {
                Registrations.RemoveAt(i);
            }
        }
    }

    public static void Clear() => Registrations.Clear();

    public static bool HasAny(Character? bot, BotActivityCategory categories, string? excludeId = null)
    {
        if (bot == null || bot.Removed || categories == BotActivityCategory.None) { return false; }

        for (int i = 0; i < Registrations.Count; i++)
        {
            var reg = Registrations[i];
            if ((reg.Category & categories) == BotActivityCategory.None) { continue; }
            if (excludeId != null && string.Equals(reg.Id, excludeId, StringComparison.Ordinal)) { continue; }
            if (reg.IsActive(bot))
            {
                return true;
            }
        }

        return false;
    }

    public static void Cancel(Character? bot, BotActivityCategory categories, string? excludeId = null)
    {
        if (bot == null || bot.Removed || categories == BotActivityCategory.None) { return; }

        for (int i = 0; i < Registrations.Count; i++)
        {
            var reg = Registrations[i];
            if ((reg.Category & categories) == BotActivityCategory.None) { continue; }
            if (excludeId != null && string.Equals(reg.Id, excludeId, StringComparison.Ordinal)) { continue; }
            if (reg.Cancel != null && reg.IsActive(bot))
            {
                reg.Cancel(bot);
            }
        }
    }

    public static void Recall(Character? bot, BotActivityCategory categories, string? excludeId = null)
    {
        if (bot == null || bot.Removed || categories == BotActivityCategory.None) { return; }

        for (int i = 0; i < Registrations.Count; i++)
        {
            var reg = Registrations[i];
            if ((reg.Category & categories) == BotActivityCategory.None) { continue; }
            if (excludeId != null && string.Equals(reg.Id, excludeId, StringComparison.Ordinal)) { continue; }
            var action = reg.Recall ?? reg.Cancel;
            if (action != null && reg.IsActive(bot))
            {
                action(bot);
            }
        }
    }
}
