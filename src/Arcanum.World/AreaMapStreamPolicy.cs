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
