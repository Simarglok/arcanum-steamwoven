using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.World;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-147 (MIG13 S10c): the hero's stick is a held walk of the goal table. The original has no stick; its nearest input is the held left button, whose polled repeats (every 250 ms, GT106) walk the hero to the
// tile under the pointer through the same starter as the press and mark the run as a flight (0x400, a straight line, GT109, GT110). The stick asks the same (HeldStickWalk): a WalkRequest with Held to a tile ahead of the
// hero, or on the way round a small obstacle, and the table's walk (planned as a straight line, stepped by the stepper over the hero ports) is the hero's mover. The grid actor takes no stick intent any more.
// Releasing the stick ends the walk (a ReleaseWalkRequest, Steamwoven's decision: the original's release changes nothing, GT112), and so does an order of the player, after which the stick is silent for a while (StickSilence). A session with no hero host (the synthetic WORLD diagnostic) keeps the grid actor as the
// stick's mover.
public partial class TerrainViewerApp
{
    private HeldStickWalk? _stickWalk;
    private protected bool _stickHeld;
    private protected int _stickRequests;
    private ObjectMark? _stickHost;

    /// <summary>The stick walks the hero through the goal table: an AREA session with a hero host. The grid actor is the stick's mover only where there is none.</summary>
    private bool StickWalksOnTable => _worldActor.Session is AreaGridSession && HeroRunsHost() is not null;

    /// <summary>The stick requests the table's walk made (a smoke and the diagnostic line read it).</summary>
    internal int StickWalkRequests => _stickRequests;

    // Another act of his than a walk, a turn or the waiting of a standing body, or a talk.
    private bool HeroActs(AreaHeroRunsHost? host) => ConversationOpen || HeroLyingDown || _spellGoal is not null || host is { HasMainRun: true, WalkRun: null, TurnRun: null, FidgetRun: null };

    private bool EntryRuns(AreaGridSession grid, CellCoord from, CellCoord to) => AreaTrapsNow()?.StepEndsWalk(WorldCellOf(grid, to)) == true
        || _mapTransfers is { } maps && (grid.Chart.ToWorld(from), grid.Chart.ToWorld(to)) is var (left, entered) && (maps.EntryActs(left, entered) || AreaMapTransfers.CrossesSector(left, entered));

    /// <summary>One frame of the drawn body, after the grid's advance (<see cref="HeroGlide"/>).</summary>
    private void GlideHero()
    {
        var host = HeroRunsHost();
        var lead = _worldActor.Glide.LedBy(_pad.Glides, HeroInCombatMode || _areaSession?.QueryCombatRound() is not null, HeroActs(host), _stickHeld && _pad.StickPushed, HeroWalking);
        if (_worldActor.GlideFrame(lead, _stickWalk?.Course, WorldTime)) HeroAdapter.StepPaced(true);
    }

    private protected HeldStickGround StickGround()
    {
        var grid = (AreaGridSession)_worldActor.Session!;
        // A look, not a step: no door's unlock script runs for it.
        var source = RouteSourceFor(grid, () => _areaSession is { } session ? _areaPortals?.Seen(session) : null);
        return new(source, (from, way) => source.ShutDoorOn(from, way, step => _areaSession is { } session && _areaPortals?.CrossedClosed(session, step, open: true).Count > 0),
            way => _pad.StickPushed ? _pad.Doors.Before(grid, _areaDoors, way, source.Contains) : source.Contains);
    }

    /// <summary>
    /// One frame of the stick on the table: <paramref name="direction"/> is the stick's resolved direction (null: neutral, or a gate of the frame holds the hero). When the stick asks is <see cref="HeldStickWalk"/>'s.
    /// <paramref name="stick"/> is where it points on the screen, for the line he keeps (<see cref="StickCourse"/>). <paramref name="runs"/> is the gait the gamepad interface chose by the stick; null leaves it to the game's option.
    /// </summary>
    private void ApplyStickWalk(AreaGridSession grid, NeighborDirection? direction, Vec2 stick, bool? runs, SimulationTime time)
    {
        var walk = _stickWalk ??= new(StickGround);
        // A new hero host (a quick load, a carried session) is a new hold: the stick asks at once.
        var host = HeroRunsHost();
        if (!ReferenceEquals(_stickHost, ObjectMark.Of(host))) { _stickHost = ObjectMark.Of(host); walk.Forget(); _pad.Doors.Release(); }
        var inRound = _areaSession?.QueryCombatRound() is not null;
        walk.Course.Body = _pad.Glides && !HeroInCombatMode ? _worldActor.BodyFrom(StickDoorPush.StepCell(grid)) : null;
        var onCourse = _pad.KeepsCourse(walk, _worldActor, stick, inRound, ref direction);
        if (direction is not { } d)
        {
            _pad.Doors.Release();
            if (walk.Frame(new(null, _stickHeld, runs, default, false, false), 0).Action != HeroInputRules.HeldStickAction.Release) return;
            // (A knockdown clears _stickHeld itself after StopWorldRoute interrupted the table's runs, so it asks no release.)
            _stickHeld = false;
            var released = HeroRequests.Apply(new ReleaseWalkRequest());
            GD.Print($"ARC-DEV-147 stick released held walk={released.Outcome}");
            // With the option on he stops in the step, on the cell that counts, and not at its end.
            if (_pad.Glides && !HeroInCombatMode && !HeroActs(host) && host?.WalkRun is null && _worldActor.StopHere((from, to) => EntryRuns(grid, from, to)) is { } stopped) PublishWorldAdvance(grid, stopped);
            return;
        }
        // The stick takes over at once: what the hero was walking to or doing is replaced, as a click replaces it, and a mouse button still down repeats its press no more. Only the use of the door he is pushed at goes on.
        if (!_stickHeld) NoteLeftRelease();
        var uses = _pad.StickPushed && _pad.Doors.Uses(host);
        if (!uses) { CancelAreaUseApproach("the stick took over"); CancelInventoryApproach("the stick took over"); }
        CancelTalkApproach("the stick took over"); CancelAreaAttack("the stick took over");
        // The door he is pushed at comes first; where there is none the held walk looks for its way.
        var push = _pad.StickPushed && host is not null ? _pad.Doors.Follow(grid, _areaDoors, host, HeroRequests, d, time) : default;
        var now = (double)time.Value.Numerator / (double)time.Value.Denominator * 1000.0;
        var answer = push.Move == StickDoorMove.Stands ? walk.Stand(d, _stickHeld)
            : walk.Frame(new(d, _stickHeld, runs, StickDoorPush.StepCell(grid), host?.WalkRun is not null, inRound, push.Move == StickDoorMove.Through ? push.Way : null, onCourse), now);
        if (answer.Turned && !uses) CancelPortalApproach("the stick took over", keepArmed: true);
        if (answer.Action == HeroInputRules.HeldStickAction.Ask)
        {
            if (answer.Target is { } target)
            {
                var result = HeroRequests.Apply(new WalkRequest(target, Ctrl: false, Held: true, Runs: runs));
                _stickRequests++;
                if (answer.Turned) GD.Print($"ARC-DEV-147 stick held walk direction={d} target={target} run={result.Run} outcome={result.Outcome}");
            }
            else if (answer.Turned || host?.WalkRun is not null)
            {
                // No tile ahead (the map's edge): the walk asked for before, in the old direction or aside, must not go on.
                var ended = HeroRequests.Apply(new ReleaseWalkRequest());
                GD.Print($"ARC-DEV-147 stick held walk direction={d} has no tile ahead; the old walk ended={ended.Outcome}");
            }
        }
        _stickHeld = true;
    }
}
