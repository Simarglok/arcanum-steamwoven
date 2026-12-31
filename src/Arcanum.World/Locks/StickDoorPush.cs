using Arcanum.Data.Traversal;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;

namespace Arcanum.World;

/// <summary>What a stick that is pushed at a door does with the hero.</summary>
public enum StickDoorMove
{
    /// <summary>No door is in the way: the stick walks the hero as ever.</summary>
    Walks,
    /// <summary>The door ahead is open and the stick is pushed aslant at it: the hero goes the one step through it (<see cref="StickDoorStep.Way"/>).</summary>
    Through,
    /// <summary>The door ahead is shut: the hero stands before it, whether it is about to open or stays shut.</summary>
    Stands,
}

/// <param name="Way">The direction of the door's edge from the hero's cell.</param>
/// <param name="Changed">The answer is another one than in the frame before, so the stick asks at once.</param>
public readonly record struct StickDoorStep(StickDoorMove Move, NeighborDirection Way, bool Changed);

/// <summary>
/// The gamepad's stick at a door: a shut door the hero is pushed at is opened by the hero's own door goal 11 (<see cref="OpenDoorRequest"/>), the goal the original's walk pushes at a closed door on its next step (0x4284F0), so the
/// lock, the door's scripts, its trap, the action points and the sound are those of any use of a door.
/// A door stands on the edge of a tile, so the four slanting directions of the stick meet it at a corner, where the wall beside it shuts the step: such a push counts for the door on the hero's own tile edge and leads him through.
/// Each push tries a door once: one that stays shut (locked, held, a trap noticed now, a script) is left alone until the stick is let go or the hero is pushed elsewhere. A door whose trap he knows is not tried, and a window is no door.
/// </summary>
public sealed class StickDoorPush
{
    /// <summary>How long the stick has to be pushed at the door, in milliseconds: the time after which the original takes a held button for held (<see cref="HeroInputRules.HeldRepeatMs"/>).</summary>
    public const int PushMs = HeroInputRules.HeldRepeatMs;

    private readonly AreaStepScratch _scratch = AreaStepScratch.Create();
    private readonly List<AreaPortal> _met = [];
    private NeighborDirection? _direction;
    private SimulationTime _since;
    private string? _door;
    private bool _tried;
    private (StickDoorMove Move, NeighborDirection Way)? _last;

    /// <summary>The stick was let go, or another host of the hero took over: the next push is a new one.</summary>
    public void Release() => (_direction, _door, _tried, _last) = (null, null, false, null);

    /// <summary>The hero is using the door he is pushed at: the stick does not take that use from him.</summary>
    public bool Uses(AreaHeroRunsHost? hero) => _door is { } door && hero?.UseTarget == door;

    /// <summary>The cell the hero stands on, or the one his step under way enters: a step that began is not cancelled.</summary>
    public static CellCoord StepCell(AreaGridSession grid)
    {
        ArgumentNullException.ThrowIfNull(grid);
        var state = grid.State;
        return state.Segment is { } segment ? state.Phase == MovementPhase.Returning ? segment.From : segment.To : state.CommittedCell;
    }

    /// <summary>The milliseconds between two times of the world.</summary>
    public static double ElapsedMs(SimulationTime from, SimulationTime to)
    {
        var elapsed = to.Value - from.Value;
        return (double)elapsed.Numerator / (double)elapsed.Denominator * 1000.0;
    }

    /// <summary>One frame of a stick held toward <paramref name="direction"/>.</summary>
    public StickDoorStep Follow(AreaGridSession grid, AreaDoorHost? doors, AreaHeroRunsHost hero, HeroRequestHost requests, NeighborDirection direction, SimulationTime now)
    {
        ArgumentNullException.ThrowIfNull(grid); ArgumentNullException.ThrowIfNull(hero); ArgumentNullException.ThrowIfNull(requests);
        var at = StepCell(grid);
        var met = doors is null ? null : Ahead(grid, doors, at, direction);
        var door = met?.Door.Entity;
        // A push goes on when the stick only slips to a neighbouring direction at the same door. A slanting push counts from the door on, a straight one from where the stick was turned.
        if (_direction != direction && (door is null || door != _door) || ElapsedMs(_since, now) < 0 || door is not null && door != _door && !Straight(direction)) _since = now;
        _direction = direction;
        if (door != _door) (_door, _tried) = (door, false);
        if (met is not { } push) return Answer(StickDoorMove.Walks, direction);
        if (doors!.DoorOpen(push.Door.Entity))
        {
            _tried = false;
            return Answer(push.Way == direction ? StickDoorMove.Walks : StickDoorMove.Through, push.Way);
        }
        // Only the walk that ends before the door goes on. One asked for in another direction, or while the door stood open, would open the door by its own goal, for a tap as well and also one whose trap he knows.
        if (hero.WalkDestination is { } goal && goal != HeroAdapter.WorldTile(grid, at)) requests.Apply(new ReleaseWalkRequest());
        if (grid.State.Phase == MovementPhase.Settled && !doors.DoorBusy(push.Door.Entity)) Push(push.Door, RoutePlanner.Neighbor(at, push.Way), doors, hero, requests, now);
        return Answer(StickDoorMove.Stands, push.Way);
    }

    /// <summary>The cells straight ahead a held walk may ask for: none beyond a shut door, which is opened from the cell before it.</summary>
    public Func<CellCoord, bool> Before(AreaGridSession grid, AreaDoorHost? doors, NeighborDirection direction, Func<CellCoord, bool> contains)
    {
        ArgumentNullException.ThrowIfNull(grid); ArgumentNullException.ThrowIfNull(contains);
        var from = StepCell(grid);
        return next =>
        {
            if (!contains(next) || doors is not null && Ahead(grid, doors, from, direction) is { } met && !doors.DoorOpen(met.Door.Entity)) return false;
            from = next;
            return true;
        };
    }

    private void Push(AreaPortal door, CellCoord beyond, AreaDoorHost doors, AreaHeroRunsHost hero, HeroRequestHost requests, SimulationTime now)
    {
        // He looks at the door also when it stays shut, so the button of the pad means it.
        requests.Apply(new FaceRequest(beyond));
        if (_tried || hero.TurnRun is not null || !HeroInputRules.HeldRepeatDue(ElapsedMs(_since, now)) || doors.HeroKnowsTrap?.Invoke(door) == true) return;
        _tried = requests.Apply(new OpenDoorRequest(door.Entity)).Outcome == HeroRequestOutcome.Done;
    }

    private StickDoorStep Answer(StickDoorMove move, NeighborDirection way)
    {
        var changed = _last is { } last && last != (move, way) && (last.Move != StickDoorMove.Walks || move != StickDoorMove.Walks);
        _last = (move, way);
        return new(move, way, changed);
    }

    private static bool Straight(NeighborDirection direction) => ((int)direction & 1) == 1;

    // The door a push from the cell means and the edge it stands on. The step is read as the map's data has it: the doors' own states are asked of their host, so no unlock script runs for a look.
    private (AreaPortal Door, NeighborDirection Way)? Ahead(AreaGridSession grid, AreaDoorHost doors, CellCoord at, NeighborDirection direction)
    {
        var shut = Look(grid, doors, at, direction);
        if (Straight(direction)) return _met.Count == 0 ? null : (Shut(doors) ?? _met[0], direction);
        var wayside = Shut(doors);
        if (!shut && wayside is null) return null;
        (AreaPortal, NeighborDirection)? own = null;
        foreach (var turn in (ReadOnlySpan<int>)[7, 1])
        {
            var way = (NeighborDirection)(((int)direction + turn) % 8);
            if (Look(grid, doors, at, way) || _met.Count == 0) continue;
            if (Shut(doors) is not { } closed) return (_met[0], way);
            own ??= (closed, way);
        }
        // A wide way whose shut door is on the next tile: only where no wall shuts the step anyway.
        return own ?? (shut ? null : (wayside!, direction));
    }

    private AreaPortal? Shut(AreaDoorHost doors) => _met.Find(door => !doors.DoorOpen(door.Entity));

    // Reads the doors the step crosses; true when a wall shuts it.
    private bool Look(AreaGridSession grid, AreaDoorHost doors, CellCoord at, NeighborDirection direction)
    {
        _met.Clear();
        var step = grid.Snapshot.Assess(grid.Chart.ToWorld(at), grid.Chart.ToWorld(RoutePlanner.Neighbor(at, direction)), GridReplay.MapDirection(direction), null, _scratch);
        foreach (var key in step.Portals) if (doors.StandingDoor(key) is { } door) _met.Add(door);
        return step.WallBlocker is { } wall && doors.StandingDoor(wall) is null;
    }
}
