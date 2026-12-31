using System;
using System.Collections.Generic;
using ImprovedBots.Core.AutoBuild;
using Barotrauma;
using Barotrauma.Items.Components;

namespace ImprovedBots.AutoBuild;

public enum AutoBuildJobPhase
{
    GatheringIngredients,
    ClearingMachine,
    StartingFabricator,
    WaitingForFabricator,
    CollectingOutput,
    StoringOutput,
    DeconstructingItem,
    Completed,
    Cancelled
}

/// <summary>
/// Stateful runtime job owned by <see cref="AutoBuildCoordinator"/> tracking an in-flight
/// Build, QualityReplace, or DeconstructExcess operation across bot interruptions and fabricator completion.
/// </summary>
public sealed class AutoBuildJob
{
    public Guid Id { get; } = Guid.NewGuid();
    public AutoBuildActionKind Kind { get; init; }
    public string PrefabId { get; init; } = string.Empty;
    public uint RecipeHash { get; init; }
    public string? SourceEntryKey { get; init; }
    public ushort MachineItemId { get; set; }
    public ushort? AssignedBotId { get; set; }
    public ushort? PreferredCollectorBotId { get; set; }
    public AutoBuildJobPhase Phase { get; set; }

    public List<ushort> ReservedIngredientIds { get; } = new();
    public List<ushort> ProducedItemIds { get; } = new();
    public HashSet<string>? ExcludedIngredientIds { get; init; }

    public ushort? TargetOldItemId { get; set; }
    public int TargetOldItemQuality { get; set; }
    public bool QualityReplaceFailed { get; set; }
    public ushort? TargetDeconstructItemId { get; set; }
    public bool TargetDeconstructIsSpent { get; set; }

    public int BotCapabilitySignature { get; set; }
    public int BatchOutputAmount { get; set; } = 1;
    public double PowerLostSince { get; set; }
    public double? FabricationFinishedAt { get; set; }
    public bool FabricationStarted { get; set; }

    /// <summary>
    /// Unpaused time when the assigned bot first became temporarily ineligible mid-job
    /// (stun / left sub / etc.). Cleared when they regain eligibility. Used with the
    /// configurable best-bot grace so we do not immediately cancel and fall back.
    /// </summary>
    public double? AssignedBotIneligibleSince { get; set; }

    public Fabricator? HookedFabricator { get; set; }
    public Action<Item, Character>? OnItemFabricatedHandler { get; set; }

    /// <summary>
    /// True once a fabrication job (<see cref="AutoBuildActionKind.Build"/> or
    /// <see cref="AutoBuildActionKind.QualityReplace"/>) has moved past crafting into
    /// output collection, storage, or post-craft deconstruction.
    /// <see cref="AutoBuildActionKind.DeconstructExcess"/> jobs have no fabrication step
    /// and are never post-fabrication.
    /// </summary>
    public bool IsPostFabrication =>
        Kind != AutoBuildActionKind.DeconstructExcess &&
        (Phase is AutoBuildJobPhase.CollectingOutput or AutoBuildJobPhase.StoringOutput or AutoBuildJobPhase.DeconstructingItem ||
         ProducedItemIds.Count > 0);
}
