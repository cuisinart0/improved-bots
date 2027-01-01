#if DEBUG
using System.Diagnostics.CodeAnalysis;
using Barotrauma;
using Microsoft.Xna.Framework;

namespace ImprovedBots.Testing;

/// <summary>Per-scenario helpers: assertions, logging, spawning, and automatic cleanup.</summary>
internal sealed class GameTestContext(Action<string>? onInfo = null)
{
    private readonly List<string> _log = [];
    private readonly List<Action> _cleanups = [];
    private readonly Action<string>? _onInfo = onInfo;

    public IReadOnlyList<string> Log => _log;

    public void Info(string message)
    {
        _log.Add(message);
        _onInfo?.Invoke(message);
    }

    [SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "Exposed as instance helper for ergonomic ctx.Assert/ctx.Fail calls in scenarios.")]
    public void Assert(bool condition, string message)
    {
        if (!condition) { throw new GameTestFailureException(message); }
    }

    [SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "Exposed as instance helper for ergonomic ctx.Assert/ctx.Fail calls in scenarios.")]
    public GameTestFailureException Fail(string message) => new(message);

    /// <summary>Registers an action run after the scenario ends (pass or fail), in reverse order.</summary>
    public void OnCleanup(Action cleanup) => _cleanups.Add(cleanup);

    /// <summary>Fails unless a round is running and this side may spawn/remove entities.</summary>
    public void RequireRunningRound()
    {
        Assert(GameMain.GameSession?.IsRunning == true, "No round is running. Start one first (POST /quickstart).");
#if CLIENT
        Assert(GameMain.Client == null, "Scenario must run on the singleplayer client or the server, not a multiplayer client.");
#endif
        Assert(Entity.Spawner != null, "Entity.Spawner is not available.");
    }

    /// <summary>Fails unless this process is a connected multiplayer client in a running round.</summary>
    public void RequireMultiplayerClientRound()
    {
        Assert(GameMain.GameSession?.IsRunning == true, "No multiplayer round is running. Connect to a local dedicated server and start a round first.");
#if CLIENT
        Assert(GameMain.Client != null && !GameMain.IsSingleplayer, "Scenario must run on a connected multiplayer client.");
#else
        Assert(condition: false, "Scenario must run on a connected multiplayer client, not the dedicated server.");
#endif
    }

    /// <summary>
    /// Counts empty inventory slots by walking capacity. Barotrauma's
    /// <c>Inventory.EmptySlotCount</c> is inverted and counts occupied slots.
    /// </summary>
    public static int CountFreeSlots(Inventory inv)
    {
        int free = 0;
        for (int i = 0; i < inv.Capacity; i++)
        {
            if (!inv.GetItemsAt(i).Any()) { free++; }
        }
        return free;
    }

    /// <summary>First alive bot on the player crew team, or fails.</summary>
    public Character RequireBot()
    {
        var bot = Character.CharacterList.Find(c =>
            !c.Removed && !c.IsDead && c.IsBot && c.TeamID == CharacterTeamType.Team1);
        Assert(bot != null, "No alive crew bot found.");
        return bot!;
    }

    public ItemPrefab RequireItemPrefab(string identifier)
    {
        Assert(ItemPrefab.Prefabs.TryGet(identifier.ToIdentifier(), out var prefab) && prefab != null,
            $"Item prefab '{identifier}' not found.");
        return prefab!;
    }

    /// <summary>Queues an item spawn into an inventory. The item is removed on cleanup.</summary>
    public SpawnHandle<Item> SpawnItem(string identifier, Inventory inventory, int? quality = null, float? condition = null)
    {
        var prefab = RequireItemPrefab(identifier);
        var handle = new SpawnHandle<Item>();
        Entity.Spawner.AddItemToSpawnQueue(prefab, inventory, condition, quality, onSpawned: item => handle.Value = item);
        OnCleanup(() => RemoveIfSpawned(handle));
        Info($"Queued spawn of '{identifier}' into inventory of {inventory.Owner}.");
        return handle;
    }

    /// <summary>Queues an item spawn at a world position. The item is removed on cleanup.</summary>
    public SpawnHandle<Item> SpawnItem(string identifier, Vector2 worldPosition, int? quality = null, float? condition = null)
    {
        var prefab = RequireItemPrefab(identifier);
        var handle = new SpawnHandle<Item>();
        var hull = Hull.FindHull(worldPosition);
        Submarine? sub = hull?.Submarine;
        if (sub != null)
        {
            Entity.Spawner.AddItemToSpawnQueue(prefab, worldPosition - sub.Position, sub, condition, quality, onSpawned: item => handle.Value = item);
        }
        else
        {
            Entity.Spawner.AddItemToSpawnQueue(prefab, worldPosition, condition, quality, onSpawned: item => handle.Value = item);
        }
        OnCleanup(() => RemoveIfSpawned(handle));
        Info($"Queued spawn of '{identifier}' at {worldPosition}.");
        return handle;
    }

    /// <summary>
    /// Queues a temporary human crew bot at <paramref name="worldPos"/> on Team1,
    /// equips an <c>idcard</c> in its Card slot, clears <c>WaitTimer</c>, and registers cleanup.
    /// </summary>
    public Func<Character?> SpawnCrewBot(
        string name,
        Vector2 worldPos,
        Action<Character, CharacterInfo>? configure = null)
    {
        var idCardPrefab = RequireItemPrefab("idcard");
        var info = new CharacterInfo("human".ToIdentifier(), name);
        Character? spawned = null;
        var idCard = new SpawnHandle<Item>();

        Entity.Spawner.AddCharacterToSpawnQueue("human".ToIdentifier(), worldPos, info, c =>
        {
            if (c != null && !c.Removed)
            {
                c.TeamID = CharacterTeamType.Team1;
                configure?.Invoke(c, info);
                GameMain.GameSession?.CrewManager?.AddCharacterInfo(info);
                GameMain.GameSession?.CrewManager?.AddCharacter(c);

                Entity.Spawner.AddItemToSpawnQueue(idCardPrefab, c.Inventory, onSpawned: item =>
                {
                    idCard.Value = item;
                    int cardSlot = c.Inventory.FindLimbSlot(InvSlotType.Card);
                    if (cardSlot >= 0 && c.Inventory.GetItemAt(cardSlot) != item)
                    {
                        c.Inventory.TryPutItem(item, cardSlot, allowSwapping: false, allowCombine: false, user: c);
                    }
                });
                OnCleanup(() => RemoveIfSpawned(idCard));

                if (c.AIController is HumanAIController hai)
                {
                    hai.ObjectiveManager.WaitTimer = 0f;
                }
                spawned = c;
            }
        });

        OnCleanup(() => RemoveTempCrewBot(spawned, info));

        return () => spawned != null && !spawned.Removed &&
                     spawned.Submarine != null && spawned.CurrentHull != null &&
                     idCard.IsSpawned
            ? spawned
            : null;
    }

    /// <summary>
    /// Removes a temporary crew bot from CrewManager (including the crew list UI) and queues
    /// the character entity for immediate despawn. Safe if the bot was never spawned or already removed.
    /// </summary>
    private static void RemoveTempCrewBot(Character? spawned, CharacterInfo info)
    {
        if (spawned != null && !spawned.Removed)
        {
            // removeInfo: true drops characterInfos and the crew-list entry immediately
            // (RemoveCharacterInfo alone leaves the world entity and UI row until next round / kill anim).
            GameMain.GameSession?.CrewManager?.RemoveCharacter(spawned, removeInfo: true);
            Entity.Spawner?.AddEntityToRemoveQueue(spawned);
            return;
        }

        GameMain.GameSession?.CrewManager?.RemoveCharacterInfo(info);
    }

    private static void RemoveIfSpawned(SpawnHandle<Item> handle)
    {
        if (handle.Value is { Removed: false } item)
        {
            Entity.Spawner?.AddItemToRemoveQueue(item);
        }
    }

    internal List<string> RunCleanups()
    {
        var errors = new List<string>();
        for (int i = _cleanups.Count - 1; i >= 0; i--)
        {
            try
            {
                _cleanups[i]();
            }
            catch (Exception ex)
            {
                errors.Add($"Cleanup failed: {ex.Message}");
            }
        }
        _cleanups.Clear();

        // Flush spawn/remove queues so temp bots and items are gone before the next scenario starts.
        // Without this, Entity.Spawner only processes on the next GameSession update, leaving bots around.
        try
        {
            Entity.Spawner?.Update();
        }
        catch (Exception ex)
        {
            errors.Add($"Cleanup flush failed: {ex.Message}");
        }

        return errors;
    }
}

/// <summary>Filled in when a queued spawn completes.</summary>
internal sealed class SpawnHandle<T> where T : Entity
{
    public T? Value { get; internal set; }
    public bool IsSpawned => Value is { Removed: false };
}
#endif