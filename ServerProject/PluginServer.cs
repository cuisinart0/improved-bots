using Barotrauma;
using Barotrauma.Plugins;
using Microsoft.Xna.Framework;

namespace ImprovedBots;

public partial class Plugin
{
    public static partial void InitProjectSpecific()
    {
        DebugConsole.NewMessage("[ImprovedBots] Server initialized.", Color.Cyan);
    }

    public static partial void DisposeProjectSpecific()
    {
    }
}