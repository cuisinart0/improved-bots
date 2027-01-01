#if DEBUG
#if CLIENT
using Barotrauma;
#endif

namespace ImprovedBots.Testing;

/// <summary>Registry of in-game scenario tests. Features register their scenarios at plugin init.</summary>
internal static class GameTestRegistry
{
    private static readonly Dictionary<string, GameTest> Tests = new(StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyCollection<GameTest> All => [.. Tests.Values.OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase)];

    public static void Register(GameTest test) => Tests[test.Name] = test;

    public static bool TryGet(string name, out GameTest test) => Tests.TryGetValue(name, out test!);

    public static void Clear() => Tests.Clear();

    /// <summary>True when this process is a connected multiplayer client.</summary>
    public static bool IsMultiplayerClientSession =>
#if CLIENT
        GameMain.Client != null && !GameMain.IsSingleplayer;
#else
        false;
#endif

    /// <summary>Selects tests by exact names and/or name prefixes. No filters selects everything.</summary>
    public static List<GameTest> Select(IReadOnlyCollection<string> names, IReadOnlyCollection<string> prefixes, out List<string> unknownNames)
    {
        unknownNames = [];
        if (names.Count == 0 && prefixes.Count == 0)
        {
            return [.. All];
        }

        var selected = new List<GameTest>();
        foreach (var name in names)
        {
            if (TryGet(name, out var test)) { selected.Add(test); }
            else { unknownNames.Add(name); }
        }
        foreach (var test in All)
        {
            if (prefixes.Any(p => test.Name.StartsWith(p, StringComparison.OrdinalIgnoreCase)) && !selected.Contains(test))
            {
                selected.Add(test);
            }
        }
        return selected;
    }
}
#endif