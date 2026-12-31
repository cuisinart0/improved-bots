using Barotrauma;

namespace ImprovedBots.Commands;

/// <summary>
/// Central extensible registry for bot commands shown in the extended command menu.
/// Other ImprovedBots features register their commands here during initialization.
/// </summary>
public static class ExtendedCommandRegistry
{
    private static readonly object SyncRoot = new();
    private static readonly Dictionary<Identifier, ExtendedCommand> CommandsById = [];

    public static void Register(ExtendedCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.Id.IsEmpty)
        {
            throw new ArgumentException("ExtendedCommand.Id cannot be empty.", nameof(command));
        }

        lock (SyncRoot)
        {
            CommandsById[command.Id] = command;
        }
    }

    public static bool Unregister(Identifier id)
    {
        lock (SyncRoot)
        {
            return CommandsById.Remove(id);
        }
    }

    public static bool TryGetCommand(Identifier id, out ExtendedCommand? command)
    {
        lock (SyncRoot)
        {
            return CommandsById.TryGetValue(id, out command);
        }
    }

    public static IReadOnlyList<ExtendedCommand> GetVisibleCommands(Character targetBot, Character? issuer)
    {
        List<ExtendedCommand> snapshot;
        lock (SyncRoot)
        {
            snapshot = [.. CommandsById.Values];
        }

        return [.. snapshot
            .Where(c => c.IsVisible == null || c.IsVisible(targetBot, issuer))
            .OrderBy(c => c.Order)
            .ThenBy(c => c.Id.Value, StringComparer.OrdinalIgnoreCase)];
    }

    public static IReadOnlyList<ExtendedCommand> GetVisibleCommandsForAnyBot(IEnumerable<Character> bots, Character? issuer)
    {
        var botList = bots as IReadOnlyList<Character> ?? [.. bots];
        if (botList.Count == 0) { return []; }

        List<ExtendedCommand> snapshot;
        lock (SyncRoot)
        {
            snapshot = [.. CommandsById.Values];
        }

        return [.. snapshot
            .Where(c => c.IsVisible == null || botList.Any(b => c.IsVisible(b, issuer)))
            .OrderBy(c => c.Order)
            .ThenBy(c => c.Id.Value, StringComparer.OrdinalIgnoreCase)];
    }

    public static IReadOnlyList<ExtendedCommand> GetBotIndependentCommands(Character? issuer)
    {
        List<ExtendedCommand> snapshot;
        lock (SyncRoot)
        {
            snapshot = [.. CommandsById.Values];
        }

        return [.. snapshot
            .Where(c => !c.RequiresTargetBot && (c.IsVisible == null || c.IsVisible(null!, issuer)))
            .OrderBy(c => c.Order)
            .ThenBy(c => c.Id.Value, StringComparer.OrdinalIgnoreCase)];
    }

    public static void Clear()
    {
        lock (SyncRoot)
        {
            CommandsById.Clear();
        }
    }
}