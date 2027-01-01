using ImprovedBots.LootCorpses;
using Barotrauma;
using Microsoft.Xna.Framework;

namespace ImprovedBots.Common;

/// <summary>
/// Lightweight wrapper around a dead character that is eligible for corpse looting.
/// </summary>
public readonly struct LootableCorpse
{
    public Character Character { get; }

    private LootableCorpse(Character character)
    {
        Character = character;
    }

    public static bool IsMatch(Character? corpse, Character bot) =>
        corpse != null && LootCorpsesHelpers.IsEligibleCorpseCharacter(corpse, bot);

    public static bool TryFrom(Character? corpse, Character bot, out LootableCorpse lootable)
    {
        if (corpse != null && IsMatch(corpse, bot))
        {
            lootable = new LootableCorpse(corpse);
            return true;
        }

        lootable = default;
        return false;
    }

    public float LootReach => LootCorpsesHelpers.GetCorpseLootReach(Character);

    public bool IsWithinReach(Character bot, float reach) =>
        LootCorpsesHelpers.IsWithinCorpseLootReach(bot, Character, reach);

    public ISpatialEntity FindApproachEntity(Character bot) =>
        LootCorpsesHelpers.FindBestApproachEntity(bot, Character);

    public Vector2 WorldPosition => Character.WorldPosition;
}