using System.Globalization;
using System.Runtime.CompilerServices;
using Barotrauma;

namespace ImprovedBots.Common;

/// <summary>
/// Shared crew identifier caching and basic bot eligibility / incapacitation checks.
/// </summary>
public static class CrewHelpers
{
    private static readonly ConditionalWeakTable<CharacterInfo, string> CrewKeyCache = new();

    /// <summary>
    /// Returns a stable integer key for <paramref name="info"/> that survives crew member renames.
    /// </summary>
    public static int GetCharacterKey(CharacterInfo info) => info.GetIdentifierUsingOriginalName();

    /// <summary>
    /// Returns a cached invariant-string crew key for <paramref name="info"/> that survives renames.
    /// </summary>
    public static string? GetCrewKey(CharacterInfo? info) =>
        info == null
            ? null
            : CrewKeyCache.GetValue(
                info,
                static ci => ci.GetIdentifierUsingOriginalName().ToString(CultureInfo.InvariantCulture));

    public static string? GetCrewKey(Character? character) => GetCrewKey(character?.Info);

    public static bool IsLivingFriendlyBot(Character? c, CharacterTeamType team = CharacterTeamType.Team1)
    {
        if (c == null || c.Removed || !c.IsBot || c.IsPlayer || c.IsDead) { return false; }
        if (c.TeamID != team || c.IsEscorted) { return false; }
        if (c.AIController is not HumanAIController) { return false; }
#if CLIENT
        if (Character.Controlled == c) { return false; }
#endif
        return true;
    }

    public static bool IsIncapacitated(Character c) =>
        c.IsUnconscious || c.Stun > 0f || c.IsRagdolled || c.IsHandcuffed;
}
