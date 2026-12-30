using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Simulation;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;

namespace Arcanum.World;

/// <summary>
/// Live actors over the T0 step evidence (ARC-WORLD-016): <see cref="Moved"/> are T0 records the T0 evidence no longer
/// speaks for (every companion's, wherever it stands: its live cell is in <see cref="Occupied"/> instead; since ARC-WORLD-065
/// also the objects the session destroyed or switched off, which the original's object lists skip),
/// <see cref="Occupied"/> the chart cells other live actors hold for the mover (committed cell and the other cell of a
/// started step). Immutable.
/// </summary>
public sealed class AreaOccupancy
{
    // Before None, whose constructor reads it.
    private static readonly IReadOnlySet<CellCoord> NoPieces = new HashSet<CellCoord>();
    public static AreaOccupancy None { get; } = new([], []);

    public AreaOccupancy(IEnumerable<AreaObjectKey> moved, IEnumerable<CellCoord> occupied)
    {
        ArgumentNullException.ThrowIfNull(moved);
        ArgumentNullException.ThrowIfNull(occupied);
        Moved = moved.ToHashSet(); Occupied = occupied.ToHashSet(); Pieces = NoPieces;
    }

    private AreaOccupancy(IReadOnlySet<AreaObjectKey> moved, IReadOnlySet<CellCoord> occupied, IReadOnlySet<CellCoord> pieces, bool windowsBlock) { Moved = moved; Occupied = occupied; Pieces = pieces; WindowsBlock = windowsBlock; }

    public IReadOnlySet<AreaObjectKey> Moved { get; }
    public IReadOnlySet<CellCoord> Occupied { get; }
    /// <summary>ARC-MAGIC-5460: the chart cells that blocking scenery the session created holds (<see cref="AreaCreatedPieces"/>). They block as an object of the map does, also a mover that passes living critters.</summary>
    public IReadOnlySet<CellCoord> Pieces { get; }
    /// <summary>The mover jumps no window: a window is a wall to it (<see cref="WindowJumpRules.MayJump"/>).</summary>
    public bool WindowsBlock { get; }
    public bool IsEmpty => Moved.Count == 0 && Occupied.Count == 0 && Pieces.Count == 0 && !WindowsBlock;

    // Asked at every step a planner assesses, so the changed overlay is built once.
    private AreaOccupancy? _windowsBlocked;

    /// <summary>This overlay for a mover that jumps no window (the same instance each time).</summary>
    public AreaOccupancy WithWindowsBlocked() => WindowsBlock ? this : _windowsBlocked ??= new(Moved, Occupied, Pieces, windowsBlock: true);

    /// <summary>ARC-MAGIC-5460: this overlay with exactly <paramref name="pieces"/> (chart cells) as its created blocking scenery; the same overlay when it holds that very set already or both are empty.</summary>
    public AreaOccupancy WithPieces(IReadOnlySet<CellCoord> pieces)
    {
        ArgumentNullException.ThrowIfNull(pieces);
        return ReferenceEquals(pieces, Pieces) || pieces.Count == 0 && Pieces.Count == 0 ? this : new(Moved, Occupied, pieces, WindowsBlock);
    }

    /// <summary>ARC-WORLD-065: this overlay with <paramref name="removed"/> T0 records moved too (objects the session destroyed or
    /// switched off); the same overlay when there are none.</summary>
    public AreaOccupancy WithRemoved(IReadOnlySet<AreaObjectKey> removed)
    {
        ArgumentNullException.ThrowIfNull(removed);
        return removed.Count == 0 || removed.IsSubsetOf(Moved) ? this : new(Moved.Concat(removed).ToHashSet(), Occupied, Pieces, WindowsBlock);
    }

    /// <summary>ARC-WORLD-1436: this overlay with <paramref name="cells"/> (chart cells) held too, the cells of NPCs the map data stores off that the session switched on (the
    /// T0 evidence lists no blocker for them); the same overlay when there are none.</summary>
    public AreaOccupancy WithHeld(IReadOnlyCollection<CellCoord> cells)
    {
        ArgumentNullException.ThrowIfNull(cells);
        return cells.Count == 0 || cells.All(Occupied.Contains) ? this : new(Moved, Occupied.Concat(cells).ToHashSet(), Pieces, WindowsBlock);
    }

    /// <summary>This overlay as if the creatures were not there, neither where the map data has them nor where they stand now (chart cells).</summary>
    public AreaOccupancy Without(IReadOnlyCollection<(AreaObjectKey Key, CellCoord Cell)> creatures)
    {
        ArgumentNullException.ThrowIfNull(creatures);
        return creatures.Count == 0 ? this : new(Moved.Concat(creatures.Select(creature => creature.Key)).ToHashSet(), Occupied.Except(creatures.Select(creature => creature.Cell)).ToHashSet(), Pieces, WindowsBlock);
    }
}

/// <summary>One directed step's verdict after the live overlay; <see cref="Overlaid"/> when it differs from the T0 assessment.</summary>
public readonly record struct AreaStepVerdict(CardinalTraversalCoverage Coverage, CardinalTraversalDisposition? Disposition, string ReasonCode, bool Overlaid);

/// <summary>
/// The overlay rule (project policy, parity NOT_VERIFIED). A live actor blocks like the living critter it is in the T0
/// object rules: on the destination and, for a diagonal step, on either shoulder. A moved T0 record no longer blocks
/// and its evidence gaps no longer count. The Data precedence is kept: terrain, then wall, then object blockers (T0
/// records, then live actors), then gaps; a step the T0 evidence refuses for terrain, a wall, the core edge or an
/// unavailable path branch is never changed. ARC-WORLD-4594: a T0 PC or NPC record the mover's dead test calls dead blocks no step
/// in either rule mode (the original's tile test 0x43FE00 skips a critter its dead test 0x45D8D0 calls dead, for every mode a path
/// request or a walk step passes, ledger LR12); the living-critter rule and every other blocker stay.
/// </summary>
public static class AreaOccupancyRules
{
    public const string DestinationActor = "DESTINATION_ACTOR_OCCUPIED", WindowBlocks = "WINDOW_NOT_JUMPED", ShoulderActor = "SHOULDER_ACTOR_OCCUPIED";

    /// <summary>The step's verdict after <paramref name="occupancy"/>; <paramref name="dead"/> (ARC-WORLD-4594) names the T0 PC and NPC
    /// records that are dead now, which then block nothing (null: none is).</summary>
    public static AreaStepVerdict Apply(AreaStepAssessment assessment, CellCoord from, NeighborDirection direction, AreaOccupancy? occupancy,
        Func<AreaObjectKey, bool>? dead = null, bool passesPieces = false)
    {
        ArgumentNullException.ThrowIfNull(assessment);
        return Overlay(assessment, from, direction, occupancy?.Moved, occupancy?.Occupied, passesPieces ? null : occupancy?.Pieces, passing: false, dead, occupancy?.WindowsBlock == true);
    }

    /// <summary>ARC-MAGIC-5460 (0x43FD70): whether a piece of <paramref name="pieces"/> refuses the step from <paramref name="from"/>: it stands on the cell stepped onto or, for a diagonal step, on either shoulder.
    /// The cell stepped off is not asked, so a body on a piece's cell can leave it.</summary>
    [OriginalFunction(0x43FD70, OriginalFunctionScope.Partial)]
    public static bool PieceHolds(IReadOnlySet<CellCoord>? pieces, CellCoord from, NeighborDirection direction) =>
        pieces is { Count: > 0 } && (pieces.Contains(RoutePlanner.Neighbor(from, direction)) || ShoulderHeld(pieces, from, direction));

    private static bool ShoulderHeld(IReadOnlySet<CellCoord> cells, CellCoord from, NeighborDirection direction)
    {
        var d = (int)direction;
        return (d & 1) == 0 && (cells.Contains(RoutePlanner.Neighbor(from, (NeighborDirection)((d + 7) % 8))) || cells.Contains(RoutePlanner.Neighbor(from, (NeighborDirection)(d + 1))));
    }

    // The overlay: the moved records, the held cells and, for a passing mover, the step's PC and NPC records moved too; a dead PC or
    // NPC record moved for every mover (ARC-WORLD-4594).
    // ARC-RENDER-3418: every step a path search looks at comes through here, so no set is copied for it.
    private static AreaStepVerdict Overlay(AreaStepAssessment assessment, CellCoord from, NeighborDirection direction,
        IReadOnlySet<AreaObjectKey>? moved, IReadOnlySet<CellCoord>? occupied, IReadOnlySet<CellCoord>? pieces, bool passing, Func<AreaObjectKey, bool>? dead, bool windowsBlock)
    {
        var raw = new AreaStepVerdict(assessment.Coverage, assessment.Disposition, assessment.ReasonCode, false);
        // A step the terrain or a wall refuses, or one off the core, keeps its own answer.
        if (windowsBlock && assessment.WindowJump is not null && assessment.Coverage != CardinalTraversalCoverage.Unsupported && assessment.ReasonCode is not ("DESTINATION_TERRAIN_BLOCKED" or "PATH_BRANCH_UNAVAILABLE"))
            return new(CardinalTraversalCoverage.Supported, CardinalTraversalDisposition.Blocked, WindowBlocks, true);
        var empty = (moved?.Count ?? 0) == 0 && (occupied?.Count ?? 0) == 0 && (pieces?.Count ?? 0) == 0 && !((passing || dead is not null) && AnyCritter(assessment));
        if (empty || assessment.Coverage == CardinalTraversalCoverage.Unsupported ||
            assessment.ReasonCode is "DESTINATION_TERRAIN_BLOCKED" or "WALL_EDGE_BLOCKED" or "PATH_BRANCH_UNAVAILABLE") return raw;
        AreaStepVerdict Verdict(CardinalTraversalCoverage coverage, CardinalTraversalDisposition? disposition, string reason) =>
            new(coverage, disposition, reason, coverage != raw.Coverage || disposition != raw.Disposition || reason != raw.ReasonCode);

        for (var index = 0; index < assessment.Objects.Count; index++)
        {
            var blocker = assessment.Objects[index];
            if (blocker.Disposition == CardinalTraversalDisposition.Blocked && !Moved(assessment, blocker.Key, moved, passing, dead))
                return Verdict(CardinalTraversalCoverage.Supported, CardinalTraversalDisposition.Blocked,
                    blocker.Role == AreaStepObjectRole.Destination ? "DESTINATION_OBJECT_BLOCKER" : "SHOULDER_OBJECT_BLOCKER");
        }
        // ARC-MAGIC-5460: a created piece is an object of the tile like a map object, so it answers with the same reasons.
        if (PieceHolds(pieces, from, direction))
            return Verdict(CardinalTraversalCoverage.Supported, CardinalTraversalDisposition.Blocked,
                pieces!.Contains(RoutePlanner.Neighbor(from, direction)) ? "DESTINATION_OBJECT_BLOCKER" : "SHOULDER_OBJECT_BLOCKER");
        if (occupied is { Count: > 0 })
        {
            if (occupied.Contains(RoutePlanner.Neighbor(from, direction)))
                return Verdict(CardinalTraversalCoverage.Supported, CardinalTraversalDisposition.Blocked, DestinationActor);
            if (ShoulderHeld(occupied, from, direction))
                return Verdict(CardinalTraversalCoverage.Supported, CardinalTraversalDisposition.Blocked, ShoulderActor);
        }
        for (var index = 0; index < assessment.Gaps.Count; index++)
            if (assessment.Gaps[index].Object is not { } key || !Moved(assessment, key, moved, passing, dead))
                return Verdict(CardinalTraversalCoverage.Unknown, null, "REQUIRED_EVIDENCE_UNAVAILABLE");
        return Verdict(CardinalTraversalCoverage.Supported, CardinalTraversalDisposition.Open,
            assessment.WindowJump is not null ? "WINDOW_JUMP" : "COMPLETE_NONBLOCKING_EVIDENCE");
    }

    private static bool Moved(AreaStepAssessment assessment, AreaObjectKey key, IReadOnlySet<AreaObjectKey>? moved, bool passing, Func<AreaObjectKey, bool>? dead)
    {
        if (moved?.Contains(key) == true) return true;
        if (!passing && dead is null) return false;
        for (var index = 0; index < assessment.Objects.Count; index++)
            if (assessment.Objects[index] is { ObjectType: PcType or NpcType } critter && critter.Key.Equals(key)) return passing || dead!(key);
        return false;
    }

    private static bool AnyCritter(AreaStepAssessment assessment)
    {
        for (var index = 0; index < assessment.Objects.Count; index++)
            if (assessment.Objects[index].ObjectType is PcType or NpcType) return true;
        return false;
    }

    public const int PcType = 15, NpcType = 16;

    /// <summary>
    /// ARC-WORLD-073/074: the overlay of a mover that passes living critters (a walk outside combat mode, the request's flag 0x10 and the
    /// traversal mode 4 of the original, ledger LR2 and DC5; the owner's decision of 2026-10-21 that outside combat NPCs do not block
    /// the way): the step's T0 PC and NPC records count as moved, and no live actor holds a cell; created pieces still block (ARC-MAGIC-5460); removed objects stay moved. The
    /// click route plans with it and the PC's steps are admitted with it.
    /// </summary>
    public static AreaOccupancy PassingCritters(AreaStepAssessment assessment, AreaOccupancy? occupancy)
    {
        ArgumentNullException.ThrowIfNull(assessment);
        var critters = assessment.Objects.Where(o => o.ObjectType is PcType or NpcType).Select(o => o.Key);
        var passing = new AreaOccupancy((occupancy?.Moved ?? (IEnumerable<AreaObjectKey>)[]).Concat(critters), []).WithPieces(occupancy?.Pieces ?? AreaOccupancy.None.Pieces);
        return occupancy?.WindowsBlock == true ? passing.WithWindowsBlocked() : passing;
    }

    /// <summary><see cref="Apply"/> for a mover that passes living critters, with the overlay of <see cref="PassingCritters"/>.</summary>
    public static AreaStepVerdict ApplyPassingCritters(AreaStepAssessment assessment, CellCoord from, NeighborDirection direction, AreaOccupancy? occupancy, bool passesPieces = false)
    {
        ArgumentNullException.ThrowIfNull(assessment);
        return Overlay(assessment, from, direction, occupancy?.Moved, occupied: null, passesPieces ? null : occupancy?.Pieces, passing: true, dead: null, occupancy?.WindowsBlock == true);
    }

    /// <summary>The route verdict of an overlaid step: only Supported Open is Open.</summary>
    public static RouteStepVerdict Route(AreaStepVerdict verdict) => verdict.Coverage switch
    {
        CardinalTraversalCoverage.Supported => verdict.Disposition == CardinalTraversalDisposition.Open ? RouteStepVerdict.Open : RouteStepVerdict.Blocked,
        CardinalTraversalCoverage.Unknown => RouteStepVerdict.Unknown,
        CardinalTraversalCoverage.Unsupported => RouteStepVerdict.Unsupported,
        _ => throw new InvalidOperationException("ROUTE_COVERAGE_INVALID")
    };
}
