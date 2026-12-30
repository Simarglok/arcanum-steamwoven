using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-147 (MIG13 S10c): the hero's stick is a held walk of the goal table. The original has no stick; its nearest input is the held left button, whose polled repeats (every 250 ms, GT106) walk the hero to the
// tile under the pointer through the same starter as the press and mark the run as a flight (0x400, a straight line, GT109, GT110). The stick asks the same: its direction picks a tile straight ahead of the hero
// (HeroInputRules.HeldWalkTarget), a WalkRequest with Held asks for it when the stick is pressed, when it turns and every 250 ms while it is held, and the table's walk (planned as a straight line, stepped by the
// stepper over the hero ports) is the hero's mover. The grid actor takes no stick intent any more. Releasing the stick ends the walk (a ReleaseWalkRequest, Steamwoven's decision: the original's release changes
// nothing, GT112). A session with no hero host (the synthetic WORLD diagnostic) keeps the grid actor as the stick's mover.
public partial class TerrainViewerApp
{
    // The direction, the gait and the world time of the stick's last request (null while no stick is held).
    private (NeighborDirection Direction, bool? Runs, SimulationTime At)? _stickAsked;
    private protected int _stickRequests;
    private ObjectMark? _stickHost;

    /// <summary>The stick walks the hero through the goal table: an AREA session with a hero host. The grid actor is the stick's mover only where there is none.</summary>
    private bool StickWalksOnTable => _worldActor.Session is AreaGridSession && HeroRunsHost() is not null;

    /// <summary>The stick requests the table's walk made (a smoke and the diagnostic line read it).</summary>
    internal int StickWalkRequests => _stickRequests;

    /// <summary>
    /// One frame of the stick on the table: <paramref name="direction"/> is the stick's resolved direction (null: neutral, or a gate of the frame holds the hero). A release ends the held walk; a stick held asks for the
    /// walk when it is pressed, when it turns, and once more than <see cref="HeroInputRules.HeldRepeatMs"/> ms have passed since its last request (GT106).
    /// <paramref name="runs"/> is the gait the gamepad interface chose by the stick, which is asked for at once when it changes; null leaves it to the game's option.
    /// </summary>
    private void ApplyStickWalk(AreaGridSession grid, NeighborDirection? direction, bool? runs, SimulationTime time)
    {
        // A new hero host (a quick load, a carried session) is a new hold: the stick asks at once.
        var host = HeroRunsHost();
        if (!ReferenceEquals(_stickHost, ObjectMark.Of(host))) { _stickHost = ObjectMark.Of(host); _stickAsked = null; _pad.Doors.Release(); }
        double? elapsed = _stickAsked is { } last ? StickDoorPush.ElapsedMs(last.At, time) : null;
        var action = HeroInputRules.HeldStick(direction, _stickHeld, _stickAsked?.Direction, elapsed, gaitChanged: _stickAsked?.Runs != runs);
        if (direction is not { } d)
        {
            _pad.Doors.Release();
            if (action != HeroInputRules.HeldStickAction.Release) return;
            // (A knockdown clears _stickHeld itself after StopWorldRoute interrupted the table's runs, so it asks no release.)
            _stickHeld = false; _stickAsked = null;
            var released = HeroRequests.Apply(new ReleaseWalkRequest());
            GD.Print($"ARC-DEV-147 stick released held walk={released.Outcome}");
            return;
        }
        // The stick takes over at once: what the hero was walking to or doing is replaced, as a click replaces it. Only the use of the door he is pushed at goes on.
        var uses = _pad.StickPushed && _pad.Doors.Uses(host);
        if (!uses) CancelAreaUseApproach("the stick took over");
        CancelTalkApproach("the stick took over"); CancelInventoryApproach("the stick took over"); CancelAreaAttack("the stick took over");
        var turned = !_stickHeld || _stickAsked?.Direction != d;
        if (turned && !uses) CancelPortalApproach("the stick took over", keepArmed: true);
        var push = _pad.StickPushed && host is not null ? _pad.Doors.Follow(grid, _areaDoors, host, HeroRequests, d, time) : default;
        if (push.Move == StickDoorMove.Stands)
        {
            // The walk of the old direction ends, the one that brings him to the door does not.
            if (turned) HeroRequests.Apply(new ReleaseWalkRequest());
            _stickAsked = (d, runs, time);
        }
        else if (action == HeroInputRules.HeldStickAction.Ask || push.Changed)
        {
            _stickAsked = (d, runs, time);
            Func<CellCoord, bool> contains = RouteSourceFor(grid).Contains;
            var (at, reach) = (StickDoorPush.StepCell(grid), _pad.StickPushed ? _pad.Doors.Before(grid, _areaDoors, d, contains) : contains);
            if ((push.Move == StickDoorMove.Through ? RoutePlanner.Neighbor(at, push.Way) : HeroInputRules.HeldWalkTarget(at, d, reach)) is { } target)
            {
                var result = HeroRequests.Apply(new WalkRequest(target, Ctrl: false, Held: true, Runs: runs));
                _stickRequests++;
                if (turned) GD.Print($"ARC-DEV-147 stick held walk direction={d} target={target} run={result.Run} outcome={result.Outcome}");
            }
            else if (turned)
            {
                // The stick turned toward the map's edge (no tile ahead): the walk it asked for before must not go on in the old direction.
                var ended = HeroRequests.Apply(new ReleaseWalkRequest());
                GD.Print($"ARC-DEV-147 stick held walk direction={d} has no tile ahead; the old walk ended={ended.Outcome}");
            }
        }
        _stickHeld = true;
    }
}
