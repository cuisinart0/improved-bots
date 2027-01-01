using Barotrauma;

namespace ImprovedBots.Common;

/// <summary>
/// Lightweight wrapper around a living friendly crew bot with HumanAIController access.
/// </summary>
public readonly struct CrewBot
{
    public Character Character { get; }
    public HumanAIController HumanAI { get; }

    private CrewBot(Character character, HumanAIController humanAI)
    {
        Character = character;
        HumanAI = humanAI;
    }

    public ushort Id => Character.ID;
    public CharacterInventory? Inventory => Character.Inventory;
    public bool IsOutside => Character.IsOutside();
    public bool IsIncapacitated => CrewHelpers.IsIncapacitated(Character);

    public static bool TryFrom(
        Character? character,
        out CrewBot bot,
        CharacterTeamType team = CharacterTeamType.Team1)
    {
        if (character != null &&
            CrewHelpers.IsLivingFriendlyBot(character, team) &&
            character.TryGetHumanAI(out HumanAIController humanAI))
        {
            bot = new CrewBot(character, humanAI);
            return true;
        }

        bot = default;
        return false;
    }
}