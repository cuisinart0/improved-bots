using System;
using System.Collections.Generic;
using System.Linq;
using Barotrauma;
using Barotrauma.Items.Components;
using ImprovedBots.AutoBuild;
using ImprovedBots.Core.AutoDeconstruct;
using ImprovedBots.Scheduling;

namespace ImprovedBots.AutoDeconstruct;

/// <summary>
/// Periodically scans for empty ammo boxes, empty item delivery crates, and store-delivered crates
/// (even when non-empty) aboard the crew's submarine and marks them in <see cref="Item.DeconstructItems"/>
/// for deconstruction when enabled in settings.
/// </summary>
public static class AutoDeconstructCoordinator
{
    public static readonly Identifier AmmoBoxTag = "ammobox".ToIdentifier();

    private static readonly object StateLock = new();
    private static readonly HashSet<ushort> AutoMarkedItemIds = new();
    private static readonly HashSet<ushort> StoreDeliveryCrateIds = new();
    private static readonly HashSet<Submarine> AllowedSubsBuffer = new();
    private static readonly List<Item> CandidatesBuffer = new();
    private static readonly HashSet<ushort> SeenIdsBuffer = new();
    private static readonly HashSet<ushort> CandidateIdsBuffer = new();
    private static readonly List<ushort> ScratchIdBuffer = new();

    private static IDisposable? _scheduledTask;
    private static bool _initialized;

    public static void Init()
    {
        if (_initialized) { return; }
        _initialized = true;

        _scheduledTask = UpdateScheduler.Register(new ScheduledTask
        {
            Id = "AutoDeconstructCoordinator",
            Interval = AutoDeconstructConfig.ScanIntervalSeconds,
            Scope = TaskScope.InRound | TaskScope.Authority,
            Run = _ => Tick()
        });

        Plugin.HookService.RegisterHook<PluginRoundEndedDelegate>(OnRoundEnded);
    }

    public static void Dispose()
    {
        if (!_initialized) { return; }
        _initialized = false;

        _scheduledTask?.Dispose();
        _scheduledTask = null;

        try
        {
            Plugin.HookService.DeregisterHook<PluginRoundEndedDelegate>(OnRoundEnded);
        }
        catch
        {
            // Ignore during shutdown.
        }

        ClearAll();
    }

    private static void OnRoundEnded(GameSession _)
    {
        ClearAll();
    }

    private static void ClearAll()
    {
        lock (StateLock)
        {
            UnmarkAllAutoMarkedItemsLocked();
            StoreDeliveryCrateIds.Clear();
        }
    }

    private static void Tick()
    {
#if CLIENT
        if (!GameMain.IsSingleplayer) { return; }
#endif

        if (Level.Loaded == null || Submarine.MainSub == null)
        {
            ClearAll();
            return;
        }

        bool deconstructAmmo = AutoDeconstructSettings.DeconstructEmptyAmmoBoxes;
        bool deconstructCrates = AutoDeconstructSettings.DeconstructDeliveryCrates;

        lock (StateLock)
        {
            PruneStateLocked();

            if (!deconstructAmmo && !deconstructCrates)
            {
                UnmarkAllAutoMarkedItemsLocked();
                return;
            }

            FillAllowedSubs(AllowedSubsBuffer);
            if (AllowedSubsBuffer.Count == 0) { return; }

            ItemIndex.EnsureFresh(AutoDeconstructConfig.ScanIntervalSeconds * 0.75);
            CollectEligibleItems(AllowedSubsBuffer, deconstructAmmo, deconstructCrates, CandidatesBuffer);

            // Unmark any item we previously marked that is no longer eligible (e.g. refilled, filled, or setting disabled).
            if (AutoMarkedItemIds.Count > 0)
            {
                CandidateIdsBuffer.Clear();
                for (int i = 0; i < CandidatesBuffer.Count; i++)
                {
                    CandidateIdsBuffer.Add(CandidatesBuffer[i].ID);
                }

                ScratchIdBuffer.Clear();
                foreach (ushort id in AutoMarkedItemIds)
                {
                    if (!CandidateIdsBuffer.Contains(id))
                    {
                        ScratchIdBuffer.Add(id);
                    }
                }

                for (int i = 0; i < ScratchIdBuffer.Count; i++)
                {
                    ushort id = ScratchIdBuffer[i];
                    AutoMarkedItemIds.Remove(id);
                    if (Entity.FindEntityByID(id) is Item item && !item.Removed)
                    {
                        Item.DeconstructItems.Remove(item);
                    }
                }
            }

            if (CandidatesBuffer.Count == 0) { return; }

            // Mark eligible items so vanilla cleanup/deconstruct orders handle them (and won't put them back on shelves).
            for (int i = 0; i < CandidatesBuffer.Count; i++)
            {
                var item = CandidatesBuffer[i];
                if (Item.DeconstructItems.Add(item))
                {
                    AutoMarkedItemIds.Add(item.ID);
                }
            }
        }
    }

    private static void PruneStateLocked()
    {
        if (AutoMarkedItemIds.Count > 0)
        {
            ScratchIdBuffer.Clear();
            foreach (ushort id in AutoMarkedItemIds)
            {
                if (Entity.FindEntityByID(id) is not Item it || it.Removed)
                {
                    ScratchIdBuffer.Add(id);
                }
            }
            for (int i = 0; i < ScratchIdBuffer.Count; i++)
            {
                AutoMarkedItemIds.Remove(ScratchIdBuffer[i]);
            }
        }

        if (StoreDeliveryCrateIds.Count > 0)
        {
            ScratchIdBuffer.Clear();
            foreach (ushort id in StoreDeliveryCrateIds)
            {
                if (Entity.FindEntityByID(id) is not Item it ||
                    it.Removed ||
                    (it.GetRootInventoryOwner() is Character owner && !owner.IsBot))
                {
                    ScratchIdBuffer.Add(id);
                }
            }
            for (int i = 0; i < ScratchIdBuffer.Count; i++)
            {
                StoreDeliveryCrateIds.Remove(ScratchIdBuffer[i]);
            }
        }
    }

    private static void UnmarkAllAutoMarkedItemsLocked()
    {
        if (AutoMarkedItemIds.Count == 0) { return; }

        foreach (ushort id in AutoMarkedItemIds)
        {
            if (Entity.FindEntityByID(id) is Item item && !item.Removed)
            {
                Item.DeconstructItems.Remove(item);
            }
        }
        AutoMarkedItemIds.Clear();
    }

    private static void FillAllowedSubs(HashSet<Submarine> destination)
    {
        destination.Clear();
        var mainSub = Submarine.MainSub;
        if (mainSub == null) { return; }

        destination.Add(mainSub);
        foreach (var connected in mainSub.GetConnectedSubs())
        {
            if (connected != null && connected.TeamID == mainSub.TeamID)
            {
                destination.Add(connected);
            }
        }
    }

    private static void CollectEligibleItems(
        HashSet<Submarine> allowedSubs,
        bool deconstructAmmo,
        bool deconstructCrates,
        List<Item> results)
    {
        results.Clear();
        SeenIdsBuffer.Clear();
        var seenIds = SeenIdsBuffer;
        double now = Timing.TotalTimeUnpaused;
        var spentRecycleProtector = deconstructAmmo
            ? AutoBuildCoordinator.CreateSpentRecycleProtector(allowedSubs)
            : null;

        if (deconstructAmmo)
        {
            var ammoBoxes = ItemIndex.FindByTag(AmmoBoxTag);
            for (int i = 0; i < ammoBoxes.Count; i++)
            {
                var indexed = ammoBoxes[i];
                if (!allowedSubs.Contains(indexed.Submarine)) { continue; }
                var item = indexed.Item;
                if (!seenIds.Add(item.ID)) { continue; }
                if (IsEmptyAmmoBox(item) &&
                    IsCommonDeconstructEligible(item, now) &&
                    (spentRecycleProtector == null || !spentRecycleProtector(item)))
                {
                    results.Add(item);
                }
            }
        }

        if (deconstructCrates)
        {
            var crates = ItemIndex.FindByTag(Tags.Crate);
            for (int i = 0; i < crates.Count; i++)
            {
                var indexed = crates[i];
                if (!allowedSubs.Contains(indexed.Submarine)) { continue; }
                var item = indexed.Item;
                if (!seenIds.Add(item.ID)) { continue; }
                if (IsDeliveryCrate(item) && IsCommonDeconstructEligible(item, now))
                {
                    if (item.CampaignInteractionType == CampaignMode.InteractionType.Cargo)
                    {
                        StoreDeliveryCrateIds.Add(item.ID);
                    }
                    results.Add(item);
                }
            }
        }
    }

    private static bool IsEmptyAmmoBox(Item item) =>
        item.HasTag(AmmoBoxTag) &&
        item.Condition <= 0f &&
        !AutoDeconstructSettings.IsAmmoBoxExcluded(item.Prefab);

    private static bool IsDeliveryCrate(Item item)
    {
        if (!item.HasTag(Tags.Crate) ||
            !item.HasTag(Tags.AllowCleanup) ||
            item.HasTag(Tags.CargoMissionItem) ||
            AutoDeconstructSettings.IsCrateExcluded(item.Prefab))
        {
            return false;
        }

        if (item.CampaignInteractionType == CampaignMode.InteractionType.Cargo ||
            StoreDeliveryCrateIds.Contains(item.ID))
        {
            return true;
        }

        return item.OwnInventory == null || item.OwnInventory.IsEmpty();
    }

    private static bool IsCommonDeconstructEligible(Item item, double now)
    {
        if (item.Removed || !item.AllowDeconstruct) { return false; }
        if (AutoBuildCoordinator.IsItemReservedByAnyJob(item.ID, now)) { return false; }
        if (item.OrderedToBeIgnored || item.NonInteractable || item.NonPlayerTeamInteractable || item.IsHidden) { return false; }

        if (item.Prefab.DeconstructItems.Any() &&
            item.Prefab.DeconstructItems.All(d => d.RequiredOtherItem.Length > 0))
        {
            return false;
        }

        // Do not target items already sitting inside a deconstructor or fabricator.
        if (item.Container != null &&
            (item.Container.GetComponent<Deconstructor>() != null ||
             item.Container.GetComponent<Fabricator>() != null))
        {
            return false;
        }

            // Do not mark items held by a player or character, but keep already auto-marked items marked while a bot carries them to a deconstructor.
            if (item.GetRootInventoryOwner() is Character owner &&
                (!owner.IsBot || !AutoMarkedItemIds.Contains(item.ID)))
            {
                return false;
            }

        if (item.CurrentHull != null && item.CurrentHull.FireSources.Count > 0)
        {
            return false;
        }

        return true;
    }
}
