using Arcanum.Data.Traversal;
using Arcanum.Simulation.Movement;
using Arcanum.World;

namespace Arcanum.Presentation;

/// <summary>What the hero's pushed step needs of its host: the hero's grid actor and the host's side of a location change.</summary>
public interface IAreaHeroPushLive
{
    DiagnosticGridActor Actor { get; }
    /// <summary>A change of place that waits holds the hero's place.</summary>
    bool TransferPending { get; }
    /// <summary>Writes the hero's location (the session's actor) for the chart cell the grid now stands on.</summary>
    void WriteLocation(AreaGridSession grid, CellCoord chart);
    /// <summary>Queues the tile's entry (jump point and tile script) for the frame's map-transfer step; nothing without transfers.</summary>
    void Entered(MapEntry entry);
    /// <summary>The view is not centred on a pushed hero (the viewer holds its camera until the next step).</summary>
    void Moved();
}

/// <summary>
/// ARC-DEV-287 (MIG13 tail T6): the hero pushed by a knockback (goal 43, goal-table.md Tail T6), shared by the viewer and the headless quest kit. The original moves a player character through the ordinary move 0x43E770 and the location
/// change 0x444270: the location is written tile by tile, the tile's jump point and tile script run (a trap does not: it is inside the walk step), the facing and the sneak are untouched, the walk ends and the view is not centred on the hero.
/// </summary>
public sealed class AreaHeroPush(IAreaHeroPushLive live) : IAreaHeroPush
{
    public int Rotation => live.Actor.State.Facing;

    /// <summary>Relocates the hero onto the world tile <paramref name="tile"/> (a pushed step). False when the hero is not on a grid here, a change of place waits or the grid refuses the tile.</summary>
    public bool Slide(CellCoord tile) => Move(tile, null, keepOffset: true);

    /// <summary>ARC-RENDER-5593 (<see cref="IAreaHeroPush.LeaveOffCentre"/>).</summary>
    public void LeaveOffCentre((int X, int Y) offset) => live.Actor.LeaveOffCentre(offset);

    /// <summary>ARC-WORLD-5698 (<see cref="IAreaHeroPush.OffCentre"/>).</summary>
    public bool OffCentre => live.Actor.Rest != (0, 0);

    /// <summary>ARC-RENDER-5593 (<see cref="IAreaHeroPush.Centre"/>).</summary>
    public void Centre() => live.Actor.Centre();

    /// <summary>ARC-COMBAT-5524: the fast walk's one relocation, by the same ordinary move 0x43E770 (<see cref="IAreaHeroPush.Jump"/>).</summary>
    public bool Jump(CellCoord tile, NeighborDirection facing) => Move(tile, facing, keepOffset: false);

    /// <summary>Only the step ends: the tile it is on was entered by the jump itself (<see cref="IAreaHeroPush.BreakJump"/>).</summary>
    public bool BreakJump() => live.Actor.Session is AreaGridSession { Jumping: true } grid && live.Actor.Relocate(grid.State.CommittedCell);

    private bool Move(CellCoord tile, NeighborDirection? facing, bool keepOffset)
    {
        if (live.Actor.Session is not AreaGridSession grid) return false;
        var arrival = new AreaStepCell(tile.X, tile.Y);
        var chart = grid.Chart.ToChart(arrival);
        var left = grid.Chart.ToWorld(grid.State.CommittedCell);
        // A change of place that waits holds the hero's place (WriteHeroLocation): the push ends where the hero stands.
        if (live.TransferPending || !live.Actor.Relocate(chart, facing, keepOffset)) return false;
        live.WriteLocation(grid, chart);
        // 0x444270 runs the jump point and the tile script of every tile the move enters (a map change among them); the walk step's trap run (0x430CA4) is not part of a push.
        live.Entered(new(left, arrival));
        live.Moved();
        return true;
    }
}
