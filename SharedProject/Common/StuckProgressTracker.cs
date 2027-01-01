using Barotrauma;
using Microsoft.Xna.Framework;

namespace ImprovedBots.Common;

/// <summary>
/// Tracks whether a bot has moved far enough within a timeout window.
/// </summary>
public struct StuckProgressTracker
{
    public Vector2 LastPosition { readonly get; set; }
    public float Timer { readonly get; set; }

    public void Reset(Character character)
    {
        LastPosition = character.WorldPosition;
        Timer = 0f;
    }

    public bool IsStuck(Character character, float deltaTime, float timeoutSeconds, float progressThreshold)
    {
        if (!character.WorldPosition.IsWithinRadius(LastPosition, progressThreshold))
        {
            LastPosition = character.WorldPosition;
            Timer = 0f;
            return false;
        }

        Timer += deltaTime;
        return Timer >= timeoutSeconds;
    }
}