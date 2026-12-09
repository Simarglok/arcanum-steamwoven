using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.World;

namespace Arcanum.TerrainViewer.Core.Scenario;

/// <summary>
/// ARC-SCRIPT-4149: the headless twin of the viewer's hero adapter. The viewer implements <see cref="IHeroActions"/> (ViewerHeroActions) and <see cref="IAreaHeroRunsViewer"/> (ViewerHeroRuns) over its own
/// route, actor, speakers and doors; this twin supplies the same things (the hero's feet: the route follower and the grid actor; the cells of the speakers; the approach cells) and decides nothing: every
/// decision stays in <see cref="HeroRequestHost"/> and <see cref="AreaHeroRunsHost"/>, the hosts the viewer builds. Where it differs from the viewer (and may drift from it) is listed in
/// docs/workflow/quest-scenarios.md; ARC-SCRIPT-4292 retires it by moving the viewer's adapter into Arcanum.World.
/// </summary>
public sealed class QuestHero : IHeroActions, IAreaHeroRunsViewer
{
    private readonly GameSessionOwner _session;
    private readonly DiagnosticGridActor _actor;
    private readonly Func<string, CellCoord?> _cellOf;
    private readonly Func<AreaAiHost?> _ai;
    private readonly Action<GridAdvance> _advanced;
    private readonly GridInputQueue _input = new();
    private RouteFollower? _route;
    private (int Facing, CellCoord Cell)? _turned;
    private int _frame;

    internal QuestHero(GameSessionOwner session, DiagnosticGridActor actor, Func<string, CellCoord?> cellOf, Func<AreaAiHost?> ai, Action<GridAdvance> advanced)
    {
        _session = session; _actor = actor; _cellOf = cellOf; _ai = ai; _advanced = advanced;
        Requests = new HeroRequestHost(this);
        Runs = new AreaHeroRunsHost(session, this);
    }

    /// <summary>The hero request boundary the viewer applies its clicks through.</summary>
    public HeroRequestHost Requests { get; }

    /// <summary>The hero's runs on the goal table.</summary>
    public AreaHeroRunsHost Runs { get; }

    /// <summary>The speakers whose talk was asked for at a frame's safe point (the goal's dialog node, <see cref="OpenDialog"/>): the scenario opens them as the viewer's ProcessTalkAfterRoute does.</summary>
    public List<string> TalkAsked { get; } = [];

    private AreaGridSession Grid => (AreaGridSession)_actor.Session!;
    private SimulationTime Now => SimulationTime.At(_frame, 20);

    private static CellCoord WorldTile(AreaGridSession grid, CellCoord chartTile)
    {
        var world = grid.Chart.ToWorld(chartTile);
        return new(checked((int)world.X), checked((int)world.Y));
    }

    private static CellCoord Chart(AreaGridSession grid, CellCoord world) => grid.Chart.ToChart(new AreaStepCell(world.X, world.Y));

    private AreaRouteSource Source(AreaGridSession grid) => new(grid.Snapshot, grid.Chart, grid.Occupancy, () => grid.Portals?.Invoke(), () => true);

    private RouteFollower Route()
    {
        if (_route is not null) return _route;
        var grid = Grid;
        return _route = new RouteFollower(Source(grid), corridorLimits: new RouteCorridorLimits(), corridorAllowed: () => _session.Rules.Navigation.FarClickDoesNotMove != true, straightRetry: true,
            segmentEndCritterEndsWalk: () => _session.Rules.Navigation.SegmentEndCritterEndsWalk == true, replanOnDenial: true,
            refusedStepEndsWalk: () => _session.Rules.Navigation.RefusedStepEndsWalk == true && Runs.Approaching != true);
    }

    /// <summary>One frame of the hero's body, as the viewer's world frame spends it: the route drives the grid actor to the frame's time, and the committed cell is written as the hero's location.</summary>
    public void Frame(int frame)
    {
        _frame = frame;
        var grid = Grid;
        _input.Observe(grid, Now, ActorIntent.Neutral);
        if (_input.CompleteFrontier is not { } frontier) return;
        var batches = _input.CompleteThrough(frontier);
        var route = Route();
        GridAdvance Run(SimulationTime until, ReadOnlySpan<InputBatch> input)
        {
            var advance = _actor.Advance(until, input);
            if (advance.Movement.Status != MovementStatus.Completed) throw new InvalidOperationException($"QUEST_GRID_{advance.Movement.Status}_{advance.Movement.Failure?.Kind}");
            WriteLocation(grid);
            _advanced(advance);
            return advance;
        }
        if (batches.Length > 0 || (route.Status == RouteFollowStatus.Following && _input.HasPending)) route.Observe(Run(frontier, batches).Movement);
        else
        {
            var drive = route.Drive(grid.State, frontier, (until, input) => Run(until, input.ToArray()).Movement);
            if (!drive.Completed) throw new InvalidOperationException("QUEST_GRID_" + drive.FailureCode);
        }
        _input.PublishedThrough(frontier);
    }

    /// <summary>Stands the hero on the world cell <paramref name="cell"/> at once, as the viewer's smokes place it (AreaSmokePlace): the scenario's set-up, no request of the player. The hero's runs end.</summary>
    public bool Place(CellCoord cell)
    {
        Runs.Interrupt(GoalInterruptRules.OrdinaryActions, "scenario placement");
        StopRoute("scenario placement");
        if (!_actor.Relocate(Chart(Grid, cell))) return false;
        WriteLocation(Grid);
        return true;
    }

    private void StopRoute(string reason) { if (Route().Status == RouteFollowStatus.Following) Route().Stop(Now, reason); }

    private void WriteLocation(AreaGridSession grid)
    {
        var world = grid.Chart.ToWorld(grid.State.CommittedCell);
        var placement = new ActorPlacement(_session.QueryActor().Map, new(checked((int)world.X), checked((int)world.Y)), grid.State.Facing);
        if (_session.QueryActor() != placement) _session.PlaceActor(_session.Version, placement);
    }

    // ---- IHeroActions (the viewer's ViewerHeroActions) ----

    public HeroFacts Facts()
    {
        var grid = Grid;
        var round = _session.QueryCombatRound();
        var priority = Math.Max(Route() is { Status: RouteFollowStatus.Following } ? 2 : 0, Runs.HighestPriority);
        return new(grid.State.CommittedCell, _actor.State.Facing, true, priority, false, round?.Actor.IsHero == true, Runs.FidgetRun is not null);
    }

    public HeroInputOptions Options() => new(false, false);

    public bool SetWalkTarget(CellCoord tile, bool run, bool held)
    {
        var result = Runs.Walk(WorldTile(Grid, tile), run, held);
        if (result == HeroWalkRunResult.Refused) return false;
        if (result != HeroWalkRunResult.Unchanged && Route() is { Status: RouteFollowStatus.Following, Given: false }) StopRoute("a ground click replaced it");
        return result != HeroWalkRunResult.Unchanged;
    }

    public void InterruptOrdinary(string why)
    {
        Runs.Interrupt(GoalInterruptRules.OrdinaryActions, "ROUTE_STOPPED_BY_RIGHT_RELEASE");
        StopRoute("ROUTE_STOPPED_BY_RIGHT_RELEASE");
    }

    public void StartTurn(int rotation) { }

    public bool EndHeldWalk() => Runs.EndHeldWalk("ROUTE_STOPPED_BY_STICK");

    public HeroClickFacts ClickFacts(string target, bool alt, bool shift) => new(true, false, false, false, false, _cellOf(target) is null ? HeroClickTarget.Other : HeroClickTarget.Critter, Alt: alt, Shift: shift);

    public bool StartTalk(string target, bool run, bool noWalk)
    {
        if (!Runs.MayTalk) return false;
        StopRoute("ROUTE_REPLACED_BY_TALK");
        return Runs.Talk(target, run, noWalk);
    }

    // ---- IAreaHeroRunsViewer (the viewer's ViewerHeroRuns) ----

    public bool MayStart()
    {
        var round = _session.QueryCombatRound();
        return round is null || round.Actor.IsHero;
    }

    public bool Walking(CellCoord destination) =>
        Route() is { Target: { } target } route && route.Status is RouteFollowStatus.Following or RouteFollowStatus.Arrived && WorldTile(Grid, target) == destination;

    public void HeroStunEnds() { }
    public void HeroFalls(bool on) { }
    public bool HeroStateMayWait(bool getUp) => false;
    public void HeroDyingEnded() { }
    public bool HeroFellDown => false;
    public bool HeroStandsUp => true;

    public void StopWalking(CellCoord destination, string why)
    {
        if (Walking(destination) || Route() is { Given: true, Status: RouteFollowStatus.Following }) StopRoute(why);
    }

    public CellCoord? HeroTile
    {
        get
        {
            var state = Grid.State;
            var cell = state.Segment is { } segment ? state.Phase == MovementPhase.Returning ? segment.From : segment.To : state.CommittedCell;
            return WorldTile(Grid, cell);
        }
    }

    public int HeroEncumbrance => _session.QueryHeroCarry()?.Level ?? 0;
    public bool HeroDown => false;
    public bool HeroSettled => Grid.State.Phase == MovementPhase.Settled;
    public bool InRound => _session.QueryCombatRound() is not null;

    public AiHeroPlan PlanWalk(CellCoord destination, bool running, bool straight)
    {
        if (HeroTile is not { } here) return new(AiHeroPlanOutcome.NoPath);
        var result = Route().PlanWalk(Chart(Grid, here), Chart(Grid, destination), straight);
        if (result.Far) return new(AiHeroPlanOutcome.Far);
        if (result.Plan.Outcome != RouteOutcome.Found) return new(AiHeroPlanOutcome.NoPath);
        return new(AiHeroPlanOutcome.Found, [.. result.Plan.Cells.Select(cell => WorldTile(Grid, cell))], result.Straight);
    }

    public AiStepBlock StepBlocked(CellCoord from, CellCoord next, bool lastOfSegment)
    {
        if (!lastOfSegment || _session.Rules.Navigation.SegmentEndCritterEndsWalk != true) return AiStepBlock.Clear;
        var chartFrom = Chart(Grid, from); var chartNext = Chart(Grid, next);
        if (AiExecutorRules.Distance(chartFrom, chartNext) != 1) return AiStepBlock.CannotStart;
        return Source(Grid).StepEntersCritter(chartFrom, RoutePlanner.Toward(chartFrom, chartNext)) ? AiStepBlock.Occupied : AiStepBlock.Clear;
    }

    public int BeginStep(CellCoord from, CellCoord next, bool running) => Give(from, next, passesCritters: false);

    public int BeginCritterUntestedStep(CellCoord from, CellCoord next, bool running) => Give(from, next, _session.Rules.Navigation.MiddleStepPassesCritters == true);

    private int Give(CellCoord from, CellCoord next, bool passesCritters)
    {
        var route = Route();
        if (route is { Status: RouteFollowStatus.Following, Given: false }) return 0;
        var chartFrom = Chart(Grid, from); var chartNext = Chart(Grid, next);
        if (!route.GiveStep(chartFrom, chartNext, Now, passesCritters)) return 0;
        var duration = _actor.AreaGaitTiming?.For(MovementGait.Walk, RoutePlanner.Toward(chartFrom, chartNext)) ?? DiagnosticGridSession.LiveDuration;
        return (int)Int128.Clamp(duration.Value.Numerator * 1000 / duration.Value.Denominator, 1, 10_000);
    }

    public bool StepPending(CellCoord from, CellCoord to)
    {
        var cell = Chart(Grid, to);
        if (Route().GivenStepPending(Chart(Grid, from), cell)) return true;
        return Route() is { Status: RouteFollowStatus.Following, Target: { } target } && target == cell;
    }

    public bool FollowRoute(CellCoord destination)
    {
        Route().SetTarget(Chart(Grid, destination), Now);
        return Route().Status == RouteFollowStatus.Following;
    }

    // A turn in place shows the art's rotation until the hero leaves the cell it turned on (the viewer's drawn facing).
    public int HeroFacing => _turned is { } turned && turned.Cell == Grid.State.CommittedCell ? turned.Facing : _actor.State.Facing;
    public bool TurnHolds => Grid.State.Phase == MovementPhase.Settled;
    public void ShowFacing(int rotation) => _turned = (rotation, Grid.State.CommittedCell);
    public void SnapFacing(int rotation) => _turned = (rotation, Grid.State.CommittedCell);

    public AiHeroTarget? ObjectTarget(string target) => _cellOf(target) is { } cell ? new(cell) : null;

    public CellCoord? ApproachTile(string target, int range)
    {
        if (_cellOf(target) is not { } at) return null;
        var grid = Grid; var chart = grid.Chart; var actor = grid.State.CommittedCell;
        var center = chart.ToChart(new(at.X, at.Y));
        var candidates = AreaRouteApproachPlanner.Candidates(center, actor, AiExecutorRules.HeroTalkApproachRange)
            .Where(cell => chart.Contains(cell) && grid.Snapshot.IsAdmitted(chart.ToWorld(cell)));
        return AreaRouteApproachPlanner.Select(Source(grid), actor, candidates, allowCorridor: _session.Rules.Navigation.FarClickDoesNotMove != true)?.Cell is { } cell2
            ? WorldTile(grid, cell2) : null;
    }

    public void OpenDialog(string target) => TalkAsked.Add(target);
}
