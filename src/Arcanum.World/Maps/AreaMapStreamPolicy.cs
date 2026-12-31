using Arcanum.Data.Area;
using Arcanum.Data.Traversal;

namespace Arcanum.World;

/// <summary>What the stream policy decides at a frame (<see cref="AreaMapStreamPolicy.Decide"/>): the sector whose window to load, or none, and whether a failed sector is forgotten.</summary>
public readonly record struct AreaStreamDecision(AreaSectorCoordinate? Begin, bool ClearFailed);

/// <summary>
/// ARC-DEV-4445 (viewer rules S2b): the window-move decisions of a streamed main map, kept out of the viewer so the viewer's per-frame pass and the headless walk
/// of the quest kit decide alike (ARC-RENDER-024, ARC-WORLD-042). A window of 3x3 core sectors moves once the actor stands <see cref="StreamMargin"/> cells beyond
/// the centre sector; a sector whose window failed is tried again once the actor has stood in the centre sector again; a loaded window the actor has walked
/// off meanwhile is given up; the route goal a move hands on is the far goal when the walk heads for its nearest cell, else the cell it heads for. The original
/// keeps no fixed window (docs/research/main-map-streaming.md): this is project policy, parity NOT_VERIFIED. The load, the held-state test (a panel, combat
/// mode, a pending transfer) and the publication stay with the viewer.
/// </summary>
public static class AreaMapStreamPolicy
{
    /// <summary>Cells beyond the centre sector's edge (either axis) the actor stands before the window moves.</summary>
    public const int StreamMargin = 16;

    /// <summary>How many cells the tile lies beyond the sector's square (the larger of the two axes; 0 inside it).</summary>
    public static long Beyond(AreaSectorCoordinate sector, AreaStepCell cell) =>
        Math.Max(Math.Max(sector.OriginX - cell.X, cell.X - (sector.OriginX + 63)), Math.Max(Math.Max(sector.OriginY - cell.Y, cell.Y - (sector.OriginY + 63)), 0));

    /// <summary>The frame's decision for the actor at <paramref name="cell"/> under a window centred on <paramref name="centre"/>, <paramref name="failedAt"/> the sector whose
    /// window failed to load last (null: none).</summary>
    public static AreaStreamDecision Decide(AreaSectorCoordinate centre, AreaSectorCoordinate? failedAt, AreaStepCell cell)
    {
        var sector = new AreaSectorCoordinate(cell.X >> 6, cell.Y >> 6);
        if (sector == centre) return new(null, true);
        if (sector == failedAt || Beyond(centre, cell) < StreamMargin) return default;
        return new(sector, false);
    }

    /// <summary>Whether the loaded window holds the actor's cell now (it stays in the chart and the step snapshot admits it); false gives the move up, as the actor is never
    /// put back on the cell the move began at.</summary>
    public static bool Admits(AreaChart chart, AreaStepSnapshot steps, AreaStepCell actor) =>
        chart.Contains(chart.ToChart(actor)) && steps.IsAdmitted(actor);

    /// <summary>The route goal a window move hands on: the far goal while the walk heads for its nearest cell, else the cell the walk heads for while it is following; null
    /// when the walk has ended (an arrived walk that is not on its way to a far goal).</summary>
    public static AreaStepCell? HandOnGoal((AreaStepCell Goal, AreaStepCell Toward)? far, AreaStepCell heading, bool following)
    {
        if (far is { } held && held.Toward == heading) return held.Goal;
        return following ? heading : null;
    }
}

/// <summary>
/// ARC-DEV-4446 (viewer rules S2c): the streamed main map's window state, kept out of the viewer so the viewer and the quest kit's walk keep it alike: the centre sector of the shown window (null for a map
/// shown whole), the sector whose window failed, the far route goal and the moves published. A load of another map drops the state; a window move keeps the far goal until the arrival resumes it.
/// </summary>
public sealed class AreaMapWindow
{
    public AreaSectorCoordinate? Centre { get; private set; }

    /// <summary>The sector whose window failed to load last; forgotten once the actor stands in the centre sector again, or a move is published.</summary>
    public AreaSectorCoordinate? FailedAt { get; private set; }

    /// <summary>A route goal beyond the shown window and the cell of it the walk heads for (ARC-WORLD-042).</summary>
    public (AreaStepCell Goal, AreaStepCell Toward)? FarGoal { get; set; }

    public int Moves { get; private set; }

    private int? _map;

    /// <summary>A load of <paramref name="map"/> is published: its window centre, or null for a whole map. A whole map and another map drop the failed sector, the far goal and the moves.</summary>
    public void Show(AreaSectorCoordinate? centre, int map)
    {
        Centre = centre;
        if (centre is null || _map != map) { FailedAt = null; FarGoal = null; Moves = 0; }
        _map = map;
    }

    /// <summary>The sector whose window is to be loaded now for the actor at <paramref name="cell"/> (<see cref="AreaMapStreamPolicy.Decide"/>), or null; standing in the centre forgets a failed sector.</summary>
    public AreaSectorCoordinate? Due(AreaStepCell cell)
    {
        if (Centre is not { } centre) return null;
        var decision = AreaMapStreamPolicy.Decide(centre, FailedAt, cell);
        if (decision.ClearFailed) FailedAt = null;
        return decision.Begin;
    }

    public void Failed(AreaSectorCoordinate sector) => FailedAt = sector;

    /// <summary>A window move is published.</summary>
    public void Published()
    {
        Moves++; FailedAt = null;
    }

    /// <summary>The arguments of the load of the window around <paramref name="sector"/>: the shown ones, with the sector and the actor's cell as the arrival.</summary>
    public static TerrainViewerArguments Load(TerrainViewerArguments shown, AreaSectorCoordinate sector, AreaStepCell actor) =>
        shown with { AreaMapSector = sector, AreaMapArrival = new(actor.X, actor.Y) };
}
