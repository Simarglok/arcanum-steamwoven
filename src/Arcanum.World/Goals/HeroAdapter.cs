using System.Collections.Immutable;
using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;

namespace Arcanum.World;

/// <summary>
/// ARC-SCRIPT-4321 (slice 2 of ARC-SCRIPT-4292): what the one hero adapter (<see cref="HeroAdapter"/>) reads of the world it stands in, and the few things only that world can do. The viewer implements it over its application
/// object (the route, the grid actor, the settings, the doors, the targets), the scenario kit over its own actor. Nothing here decides a rule: every decision stays in <see cref="HeroRequestHost"/>, <see cref="AreaHeroRunsHost"/> and the
/// goal table; the body only starts what they start and takes the steps they give.
/// </summary>
public interface IHeroLive
{
    // ---- the session and the body ----

    /// <summary>The shown session (rules, life, round); null without one (the synthetic fixtures).</summary>
    GameSessionOwner? Session { get; }
    /// <summary>The hero's runs host of the shown session; null without a session. A new session gives up the old host's runs first.</summary>
    AreaHeroRunsHost? Runs { get; }
    /// <summary>The hero's grid session (null before a map is open).</summary>
    AreaGridSession? Grid { get; }
    /// <summary>The rotation 0..7 the hero's art shows now (a turn in place counts).</summary>
    int ActorFacing { get; }
    /// <summary>The rotation the hero's art shows on a step of <paramref name="rotation"/>: another one while a stick's course keeps his facing.</summary>
    int StepFacing(int rotation) => rotation;
    /// <summary>ARC-COMBAT-5427: the player's "fast turn-based" setting (off in a host without one).</summary>
    bool FastTurnBased => false;
    /// <summary>ARC-COMBAT-5524: the body takes the step to the adjacent chart cell <paramref name="cell"/> at once and the live side notices it as any step the hero started (location, run steps, tile entry, trap, door); false when the
    /// step is refused.</summary>
    bool StepAtOnce(CellCoord cell) => false;
    /// <summary>ARC-COMBAT-5524: a tile the hero entered has a script or a jump point that waits for the frame's map-transfer step.</summary>
    bool EnteredTileWaits => false;
    /// <summary>ARC-COMBAT-5524: the hero notices an unknown trap on the chart cell <paramref name="cell"/> (the walk's trap check, which stops the walk).</summary>
    bool NoticesTrap(CellCoord cell) => false;
    /// <summary>Whether a trap object that <paramref name="noticed"/> names keeps the hero off the world cell <paramref name="next"/> (<see cref="AreaTraps.HoldsHeroBack"/>).</summary>
    bool TrapHoldsBack(CellCoord next, Func<string, bool> noticed) => false;
    /// <summary>ARC-COMBAT-5524: the round's next participant decides now (<see cref="AreaHeroCombatHost.StepNextTurn"/>).</summary>
    void NextTurnDecides() { }
    /// <summary>The hero's turn of a round ends now (<see cref="AreaHeroCombatHost.EndTurnOfRefusedOrder"/>).</summary>
    void EndHeroTurn() { }
    /// <summary>ARC-COMBAT-5524: the hero's body for the one relocation of a jump (<see cref="IAreaHeroPush.Jump"/>); null without one.</summary>
    IAreaHeroPush? Push => null;
    /// <summary>The step timings of the hero's body (null: the grid's live duration).</summary>
    GaitTiming? GaitTiming { get; }
    /// <summary>The art shows <paramref name="octant"/> while the settled hero keeps the movement facing <paramref name="from"/> (a turn in place), and the viewer draws it.</summary>
    void SetTurnedFacing(int octant, NeighborDirection from);
    /// <summary>The simulation time the route and the steps are given at.</summary>
    SimulationTime Now { get; }
    /// <summary>The gait the next step takes (the sneak, the run and the fatigue rules are the viewer's).</summary>
    MovementGait StepGait { get; }
    /// <summary>The gait a walk request chose (the run flag of the click, the held stick): the viewer notes it.</summary>
    void NoteGait(bool run, bool held);
    /// <summary>ARC-WORLD-5393: the gait a walk of the table gives its next step, whatever the walk is for (no new move: the run steps go on counting).</summary>
    void NoteWalkGait(bool running) { }

    /// <summary>The body's step under way goes on at <paramref name="gait"/>; false when it was no walk or run of the other gait.</summary>
    bool Repace(MovementGait gait) => false;

    // ---- the route (the feet) ----

    /// <summary>The route follower of the hero's grid (made on first use); null when the shown mode has no route.</summary>
    RouteFollower? RouteOf(AreaGridSession grid);
    /// <summary>The route the hero follows now, as far as it belongs to the hero's grid; null when it has none.</summary>
    RouteFollower? FollowedRoute { get; }
    /// <summary>A route follows a goal (whatever its session).</summary>
    bool RouteFollowing { get; }
    /// <summary>The same live occupancy, portals, critter rule and death state for the route and the approach picking.</summary>
    AreaRouteSource RouteSource(AreaGridSession grid);
    /// <summary>Stops the hero's route and whatever else another action replaces (the viewer's world route stop).</summary>
    void StopRoute(string reason);
    /// <summary>The raw route stop: the table's own (the run's end node).</summary>
    void StopRouteOnly(string reason);
    /// <summary>The far goal handed on across window moves (goal, the cell the route toward it went to); null when none. A click replaces it.</summary>
    (AreaStepCell Goal, AreaStepCell Toward)? FarGoal { get; set; }

    // ---- the hero's state ----

    /// <summary>The hero can act: it lives and is not lying down (a session without a hero acts).</summary>
    bool Acting { get; }
    /// <summary>A hold (paralysis, stone) alone keeps the hero from acting.</summary>
    bool OnlyHeld { get; }
    /// <summary>The hero lies down (falling, unconscious, getting up, dead).</summary>
    bool Lying { get; }
    /// <summary>The area mode is shown, so a round can gate the hero's actions.</summary>
    bool AreaMode { get; }
    /// <summary>The hero is entangled.</summary>
    bool Entangled { get; }
    /// <summary>A hold refuses the hero's step start (paralysis, stone, and entangled in Steamwoven).</summary>
    bool StepsHeld { get; }
    /// <summary>The stick is held (a held walk repeats); an order of the player ends that (<see cref="StickSilence"/>).</summary>
    bool StickHeld { get; set; }
    /// <summary>The viewer's attack goes on (it holds a pending turn back).</summary>
    bool Attacking { get; }
    /// <summary>A spell goal runs (its priority 4 shows in the hero's facts).</summary>
    bool SpellGoal { get; }
    /// <summary>The last step given was refused by the round's action points.</summary>
    bool StepUnpaid { get; set; }
    /// <summary>ARC-WORLD-4965: the replan charge of a retargeted walk (<see cref="AreaHeroCombatHost.ChargeReplanStep"/>); true outside a round and for a live without one.</summary>
    bool ChargeReplanStep(CellCoord at, bool running) => true;
    /// <summary>ARC-COMBAT-5395: a planned segment of the hero's walk starts its run counter (<see cref="AreaHeroCombatHost.StartRunSegment"/>).</summary>
    void StartRunSegment(int count) { }
    /// <summary>ARC-COMBAT-5395: the run steps counted in the segment (<see cref="AreaHeroCombatHost.RunSteps"/>).</summary>
    int RunSteps => 0;
    /// <summary>The click's settings (always run, num lock, auto attack).</summary>
    HeroInputOptions Options();
    /// <summary>One line of the run's log (the viewer prints it).</summary>
    void Log(string line);

    // ---- what a click or an interrupt cancels beside the runs ----

    /// <summary>A ground click replaced the approaches (use, talk, inventory).</summary>
    void CancelApproaches(string why);
    /// <summary>The right release's cancels beside the table's interrupt: the approaches, the portal's (kept armed), the far goal, the attack.</summary>
    void CancelOrdinary(string why);

    // ---- the viewer's own classes of object ----

    /// <summary>The idle restart (0x4B4320) after the right release's interrupt.</summary>
    bool IdleRestart() => false;
    /// <summary>The facts of an object click on <paramref name="target"/> (doors, attack, use keys, inventory targets, speakers).</summary>
    HeroClickFacts ClickFacts(string target, bool alt, bool shift);
    /// <summary>The Alt click's immediate action (a loose item or a body within one tile).</summary>
    HeroImmediateResult ImmediateAction(string target) => HeroImmediateResult.None;
    /// <summary>The press is the session's first throw the viewer has seen; the lifted count of <paramref name="item"/> rides in the frame (null: none). Asked once the request took the throw and the gate passed: what the throw replaces is dropped here.</summary>
    int? ThrowStarts(string item) => null;
    /// <summary>The entity a pick pocket victim is named by in the table.</summary>
    string PickPocketTarget(string victim) => victim;
    /// <summary>The runs' other ports: the attack, the cast, the targets, the doors and the hero's body states, which only the viewer knows.</summary>
    IHeroPorts Ports { get; }
}

/// <summary>
/// ARC-SCRIPT-4321: the hero runs' ports that only the live side knows (the body states of a fall, a stun and a fidget, the targets and their approach cells, the dialog and use asks, the doors, the attack, the throw, the cast,
/// the skills and the item use). <see cref="HeroAdapter"/> forwards the <see cref="IAreaHeroRunsViewer"/> members of the same names to it; the defaults are those of a world without them.
/// </summary>
public interface IHeroPorts
{
    void HeroStunEnds() { }
    SessionGoalStepAnswer? StepHeroStun(GoalRun run) => null;
    SessionGoalStepAnswer? StepHeroFidget(GoalRun run) => null;
    void HeroFidgetEnds() { }
    void HeroFalls(bool on) { }
    bool HeroFellDown => false;
    bool HeroStandsUp => true;
    /// <summary>An order's run waits for a hero that gets up from a cut fall.</summary>
    HeroOrderRise HeroRisesForOrder() => HeroOrderRise.Stands;
    /// <summary>A stun is lost on a conscious hero in his fall, who stands up.</summary>
    bool HeroLosesStun() => false;
    bool HeroStateMayWait(bool getUp) => false;
    void HeroDyingEnded() { }
    void IdleRestart(GoalHandle ending) { }
    AiHeroTarget? ObjectTarget(string target) => null;
    CellCoord? ApproachTile(string target, int range) => null;
    void OpenDialog(string target) { }
    bool ChargeUse(string target) => true;
    void UseObject(string target) { }
    void PickUpObject(string target) { }
    /// <summary>The target's own rule for a use from the hero's cell; null when it has none (<see cref="HeroAdapter.StepTowardClear"/> then tests the step).</summary>
    bool? UsableFromHere(string target) => null;
    IAiDoorWorld? Doors => null;
    /// <summary>ARC-COMBAT-5212: <see cref="IAiHeroWalkWorld.WindowOn"/>.</summary>
    bool WindowOn(CellCoord from, CellCoord next) => false;
    AiHeroAttackTarget? AttackTarget(string target) => null;
    bool AttackPossible(string target) => false;
    bool InAttackReach(string target) => false;
    CellCoord? AttackApproachTile(string target) => null;
    bool AttackWalkInReach(string target, CellCoord cell) => false;
    AiAttackSwing? HeroBeginAttack(string target) => null;
    /// <summary>The attempt attack's turn (node 3 of goal 19): the settled hero faces the target at once and goes on facing it.</summary>
    void HeroFaceAttack(string target) { }
    void HeroAttackHit(string target) { }
    AttackFireOn? HeroFireOnTiming(string target) => null;
    bool HeroFiresOn(string target) => false;
    bool HeroAttackRepeats(string target) => false;
    void AttackEnds(string target, AiExecutorReason reason) { }
    void HeroClickNoWalkEnds(GoalType goal, string target) { }
    /// <summary>A use, loot or pickup ended behind the window the hero jumped (Original, ledger R6352-3): the status line must not keep saying it started.</summary>
    void HeroClickWindowEnds(GoalType goal, string target) { }
    /// <inheritdoc cref="IAreaHeroRunsViewer.HeroClickHeldEnds"/>
    void HeroClickHeldEnds(GoalType goal, string target) { }
    AiAttackSwing? HeroBeginThrow(string item, CellCoord tile) => null;
    bool HeroThrowItem(string item, CellCoord tile) => false;
    void HeroThrowEnds(string item, AiExecutorReason reason) { }
    AiCastGoalStart HeroStartCast(int run) => AiCastGoalStart.Refused;
    bool HeroFaceCast(int run) => true;
    AiCastSwing HeroBeginCast(int run) => new(false);
    bool HeroCastActionFrame(int run) => false;
    bool HeroReleaseCast(int run) => false;
    void HeroCastEnds(int run, HeroCastEnd how) { }
    void HeroCastInterrupted(int run, string why) { }
    bool HeroFaceSkill(string target) => true;
    void HeroPickPocket(string target, string item, bool plant) { }
    int? HeroPickPocketClip(string target) => 0;
    void HeroPickLock(string target, string item) { }
    CellCoord? ItemTileApproach(CellCoord tile, int range) => null;
    void HeroUseItem(string item, string target) { }
    void HeroUseItemOnTile(string item, CellCoord tile) { }
}

/// <summary>
/// ARC-SCRIPT-4321: the hero adapter written once. It implements <see cref="IHeroActions"/> (the request boundary's port) and <see cref="IAreaHeroRunsViewer"/> (the hero runs' port) over <see cref="IHeroLive"/>: the feet
/// (the route follower given the table's steps, the plan, the step block, the facing turn) and the starts of the hero's goals are here, shared by the viewer and the scenario kit; the attack, cast, target and door ports are the live
/// side's (<see cref="IHeroLive.Ports"/>).
/// </summary>
public sealed class HeroAdapter : IHeroActions, IAreaHeroRunsViewer
{
    private readonly IHeroLive _live;
    private readonly HeroStride _stride = new();
    private ObjectMark? _strideSession;
    private (ObjectMark Session, CellCoord Cell)? _turnAt;
    // A turn asked for while the hero is still finishing a step: it begins once the hero stands (the route stops at the next centre).
    private int? _turnPending;
    private ObjectMark? _turnSession;
    // The session whose turns the body has seen (started or adopted); a turn run of another session found with no turn begun is one a load restored (ARC-DEV-290).
    private ObjectMark? _turnOwner;
    // ARC-COMBAT-4100: a facing written over a fidget run while the hero was still finishing a step: written when it stands, as long as that run is still held.
    private (ObjectMark Session, GoalHandle Fidget, int Rotation)? _facingWrite;

    public HeroAdapter(IHeroLive live) => _live = live ?? throw new ArgumentNullException(nameof(live));

    /// <summary>How many turns (goal 53) the body began, and the target of the last (the smokes read them).</summary>
    public int TurnStarts { get; private set; }
    public int TurnTarget { get; private set; }

    private AreaHeroRunsHost? Runs => _live.Runs;
    private AreaGridSession? Grid => _live.Grid;
    private IHeroPorts Ports => _live.Ports;

    /// <summary>The hero's goal 53 (the turn toward a tile) is a run of the table or waits for the hero to stand.</summary>
    public bool Turning => _turnPending is not null || Runs?.TurnRun is not null;

    public static CellCoord WorldTile(AreaGridSession grid, CellCoord chartTile)
    {
        var world = grid.Chart.ToWorld(chartTile);
        return new(checked((int)world.X), checked((int)world.Y));
    }

    private static CellCoord Chart(AreaGridSession grid, CellCoord world) => grid.Chart.ToChart(new AreaStepCell(world.X, world.Y));

    // ARC-WORLD-4588: goal 38 takes its range once, then it and MoveNear test the distance and the use rule from the hero's cell.
    // A nearby exit behind a blocked step needs the exact stand tile. Once usable, the current
    // tile satisfies even that zero range. The goal keeps the clicked key and RequestUse checks
    // the real step again. With no safe route leave the ordinary refusal in place.
    public static AiHeroTarget ExitTarget(AreaMapTransfers transfers, Arcanum.Data.Area.AreaObjectKey key,
        AreaGridSession grid, AreaRouteSource source, bool allowCorridor)
    {
        var row = transfers.Object(key);
        var target = new AreaStepCell(row.WorldX!.Value, row.WorldY!.Value);
        var actor = grid.State.CommittedCell;
        AreaUseOutcome Check(CellCoord cell) => AreaUseRule.Check(transfers.Map, key, target, grid.Chart.ToWorld(cell)).Outcome;
        var outcome = Check(actor);
        if (outcome == AreaUseOutcome.Accepted) return new(WorldTile(grid, actor), UseRange: AreaUseRule.UseRange);
        if (outcome == AreaUseOutcome.StepBlocked &&
            ApproachCell(grid, source, allowCorridor, target.X, target.Y, AreaUseRule.UseRange,
                cell => Check(cell) == AreaUseOutcome.Accepted) is { } stand)
            return new(WorldTile(grid, stand), UseRange: 0);
        return new(new(checked((int)target.X), checked((int)target.Y)), UseRange: AreaUseRule.UseRange);
    }

    /// <summary>A reachable, minimum-cost cell within <paramref name="range"/> of a world cell, shared by walk-to-use, pickup/loot and the other object approaches (ARC-SCRIPT-4321: written once for the viewer and the kit).</summary>
    public static CellCoord? ApproachCell(AreaGridSession session, AreaRouteSource source, bool allowCorridor, long worldX, long worldY, int range, Func<CellCoord, bool>? accept = null)
    {
        var steps = session.Snapshot; var chart = session.Chart; var actor = session.State.CommittedCell;
        var center = chart.ToChart(new(worldX, worldY));
        var candidates = AreaRouteApproachPlanner.Candidates(center, actor, range)
            .Where(cell => chart.Contains(cell) && steps.IsAdmitted(chart.ToWorld(cell)) && accept?.Invoke(cell) != false);
        return AreaRouteApproachPlanner.Select(source, actor, candidates, allowCorridor: allowCorridor)?.Cell;
    }

    /// <summary>The approach cell the objects' approaches pick for the world cell (x, y), with the session's far-click rule.</summary>
    public CellCoord? ApproachCell(AreaGridSession grid, long x, long y, int range, Func<CellCoord, bool>? accept = null) =>
        ApproachCell(grid, _live.RouteSource(grid), _live.Session?.Rules.Navigation.FarClickDoesNotMove != true, x, y, range, accept);

    /// <summary>The cell the hero walks to for a use or an approach of the target at the world cell (x, y): the approach cell from which the range test's step passes (0x425840, ledger R6350), so that the hero goes round to a target behind
    /// a wall. When no such cell is reached, any approach cell: the hero walks up to the target as in the original (the second plan of 0x427990, ledger R6276-2) and its order ends there, or a talk begins on the next click.</summary>
    public CellCoord? ReachCell(AreaGridSession grid, long x, long y, int range, bool portal = false)
    {
        var source = _live.RouteSource(grid); var target = grid.Chart.ToChart(new(x, y));
        return ApproachCell(grid, x, y, range, cell => ReachStepClear(source, cell, target, portal)) ?? ApproachCell(grid, x, y, range);
    }

    // The step half of the range test, as AreaAiHost.FirstStepClear asks it for an NPC (ledger R6350): a wall, beside the target too, and in Original blocked terrain under the target. A door that is the target itself never counts; the first step meets it only from the neighbouring tile.
    private bool ReachStepClear(AreaRouteSource source, CellCoord from, CellCoord target, bool portal)
    {
        var rules = _live.Session?.Rules.Navigation;
        return source.RangeStepClear(from, target, rules?.RangeTestPassesLockedDoors == true || portal && AiExecutorRules.Distance(from, target) <= 1, rules?.HeroRangeTestRefusesBlockedGround == true);
    }

    // ---- the turn (goal 53) ----

    /// <summary>
    /// A turn asked for while the hero finishes a step begins when it stands (the rotate starter, 0x433440, then starts goal 53 on the table). ARC-DEV-148: the goal's steps (30 ms per 45 degrees, GT102) are the table's,
    /// drawn through <see cref="ShowFacing"/>; a hero that moves again, falls or changes map ends the goal (<see cref="TurnHolds"/>), and a walk draws its own facing. Called once a frame.
    /// </summary>
    public void ProcessTurn()
    {
        ProcessFacingWrite();
        if (_turnPending is not { } target) return;
        if (Grid is not { } grid || _live.Lying) { _turnPending = null; _turnAt = null; return; }
        if (!ReferenceEquals(_turnSession, ObjectMark.Of(grid)) || _live.StickHeld || _live.Attacking || _live.RouteFollowing) { _turnPending = null; return; }
        if (grid.State.Phase != MovementPhase.Settled) return;
        _turnPending = null;
        // The rotate goal is a run of the table (0x433440 starts goal 53 through 0x44D4E0): a run of the hero that refuses it (a spell attempt) leaves the hero as it is; without a session there is no run.
        if (Runs is not { } runs || !runs.Turn(target)) return;
        TurnStarts++; TurnTarget = target;
        _turnAt = (ObjectMark.Of(grid), grid.State.CommittedCell); _turnOwner = ObjectMark.Of(_live.Session);
        _live.Log($"ARC-DEV-145 hero-turn goal=53 from={_live.ActorFacing} to={target}");
    }

    private void ProcessFacingWrite()
    {
        if (_facingWrite is not { } write) return;
        if (Grid is not { } grid || !ReferenceEquals(write.Session, ObjectMark.Of(grid)) || _live.Lying || Runs?.FidgetRun?.Handle != write.Fidget) { _facingWrite = null; return; }
        if (grid.State.Phase != MovementPhase.Settled) return;
        _facingWrite = null;
        ShowFacing(write.Rotation);
        _live.Log($"ARC-COMBAT-4100 hero-facing written rotation={write.Rotation} drawn={_live.ActorFacing}");
    }

    /// <summary>Goal 53 goes on while the hero stands settled where the turn began and can act. ARC-DEV-290: a turn a load restored begins where the loaded hero stands (the first step of a session the body has
    /// begun no turn in adopts it, whatever the replaced session left marked); a turn the body gave up (a right release) is not adopted again.</summary>
    public bool TurnHolds
    {
        get
        {
            // (A turn of the replaced session may still be marked: its run was given up with the disposed session, whose end node never ran.)
            if (_live.Session is { } session && !ReferenceEquals(_turnOwner, ObjectMark.Of(session)) && Grid is { } settled && settled.State.Phase == MovementPhase.Settled && !_live.Lying)
            {
                _turnOwner = ObjectMark.Of(session); _turnAt = (ObjectMark.Of(settled), settled.State.CommittedCell);
                _live.Log($"ARC-DEV-290 hero-turn adopted at={settled.State.CommittedCell}");
            }
            return !_live.Lying && Grid is { } grid && _turnAt is { } at && ReferenceEquals(at.Session, ObjectMark.Of(grid)) && at.Cell == grid.State.CommittedCell && grid.State.Phase == MovementPhase.Settled;
        }
    }

    /// <summary>Goal 53's step: the settled hero's art shows <paramref name="rotation"/> (a turn in place, drawn at once).</summary>
    public void ShowFacing(int rotation)
    {
        if (Grid is not { } grid || grid.State.Phase != MovementPhase.Settled) return;
        _live.SetTurnedFacing(rotation, grid.State.Facing);
    }

    /// <summary>Goal 53's end node (0x42C650): a facing still different from the target snaps to it, drawn at once; a hero that does not stand settled draws its own.</summary>
    public void SnapFacing(int rotation)
    {
        var turned = _turnAt;
        _turnPending = null;
        _turnAt = null;
        // Only the hero the turn began with snaps: a run given up with a replaced session (a quick load, a map change) must not turn the hero that stands there now.
        if (Grid is not { } grid || turned is not { } at || !ReferenceEquals(at.Session, ObjectMark.Of(grid)) || at.Cell != grid.State.CommittedCell
            || grid.State.Phase != MovementPhase.Settled || _live.ActorFacing == rotation) return;
        _live.SetTurnedFacing(rotation, grid.State.Facing);
    }

    // ---- IHeroActions ----

    public HeroFacts Facts()
    {
        var session = _live.Session;
        // Chart cells: the pick and the route use the same chart as the hero's committed cell (the world cell is a translation of it).
        CellCoord? cell = Grid is { } grid ? grid.State.CommittedCell : null;
        var active = session is not null && _live.Acting;
        var round = session?.QueryCombatRound();
        var inRound = _live.AreaMode && round is not null;
        // The hero's walk is a run of the table, whose goal has priority 2; a route that follows without a run (an approach, a far goal on the way) counts as before.
        var held = _live.SpellGoal ? 4 : _live.RouteFollowing || Turning ? 2 : 0;
        var priority = Math.Max(held, Runs?.HighestPriority ?? 0);
        return new(cell, _live.ActorFacing, active, priority, held > 0 || Runs?.HasMainRun == true, inRound, inRound && round!.Actor.IsHero, Runs?.FidgetRun is not null);
    }

    public HeroInputOptions Options() => _live.Options();

    public HeroClickFacts ClickFacts(string target, bool alt, bool shift) => _live.ClickFacts(target, alt, shift);

    public HeroImmediateResult ImmediateAction(string target) => _live.ImmediateAction(target);

    // A movement gate that refuses leaves the walk under way alone; otherwise the route the hero followed (an approach of its own, a far goal) gives way as for any other action, and the table interrupts the runs.
    private bool Begin(string route, Func<AreaHeroRunsHost, bool> start, bool gate = true, bool farGoal = true)
    {
        // ARC-COMBAT-2560: a gate refusal never reads a refused interrupt left by an earlier start.
        if (Runs is { } earlier) earlier.LastStartInterruptRefused = false;
        if (Runs is not { } host || gate && !host.MayTalk) return false;
        if (route.Length > 0) _live.StopRoute(route);
        if (farGoal) _live.FarGoal = null;
        return start(host);
    }

    public bool StartTalk(string target, bool run, bool noWalk) => Begin("ROUTE_REPLACED_BY_TALK", host => host.Talk(target, run, noWalk));

    public bool StartPickup(string target, bool run, bool noWalk) => Begin("ROUTE_REPLACED_BY_PICKUP", host => host.Pickup(target, run, noWalk));

    public bool StartAttack(string target, bool run) => Begin("ROUTE_REPLACED_BY_ATTACK", host => host.Attack(target, run));

    public bool StartAttemptAttack(string target) => Begin("ROUTE_REPLACED_BY_ATTACK", host => host.AttemptAttack(target));

    // The object the hero's throw was pressed on, which the original holds as the goal's target. It is not saved: a throw run a load restored throws at the location.
    private (ObjectMark Session, GoalHandle Run, AreaObjectKey Pressed)? _thrownAt;

    private AreaObjectKey? ThrownAt => _thrownAt is { } at && _live.Session is { } session && ReferenceEquals(at.Session, ObjectMark.Of(session)) && Runs?.ThrowRun?.Handle == at.Run ? at.Pressed : null;

    public bool StartThrow(string item, CellCoord tile, AreaObjectKey? pressed)
    {
        if (!Begin("", host => host.Throw(item, tile, _live.ThrowStarts(item)), farGoal: false)) return false;
        _thrownAt = pressed is { } key && _live.Session is { } session && Runs?.ThrowRun is { } run ? (ObjectMark.Of(session)!, run.Handle, key) : null;
        return true;
    }

    public bool StartLockpick(string portal, string item, bool run) => Begin("ROUTE_REPLACED_BY_SKILL", host => host.PickLock(portal, item, run), gate: false, farGoal: false);

    public bool StartUseItem(string item, string target, bool run, bool noWalk, bool skill) => Begin("ROUTE_REPLACED_BY_ITEM_USE", host => host.UseItem(item, target, run, noWalk, skill));

    public bool StartUseItemOnTile(string item, CellCoord tile, bool run) => Begin("ROUTE_REPLACED_BY_ITEM_USE", host => host.UseItemOnTile(item, tile, run));

    public bool StartPickPocket(string victim, string item, bool plant, bool run) =>
        Begin("ROUTE_REPLACED_BY_SKILL", host => host.PickPocket(_live.PickPocketTarget(victim), item, plant, run), gate: false, farGoal: false);

    public bool StartCast(int run, string? target) => Begin("", host => host.Cast(run, target), gate: false, farGoal: false);

    public bool StartUse(string target, bool container, bool run, bool noWalk) => Begin("ROUTE_REPLACED_BY_USE", host => host.Use(target, container, run, noWalk));

    public bool StartOpenDoor(string door) => Begin("ROUTE_REPLACED_BY_USE", host => host.OpenDoor(door));

    // ARC-COMBAT-1949 (VC62): the start branch's reads of the hero's runs, the repeated attack queued beneath the main run and the click's flags on the existing main run.
    public HeroStartContext StartContext(HeroClickGoal goal, string? target, string? item = null, AreaObjectKey? pressed = null)
    {
        var context = Runs?.StartContext(goal, target, item) ?? default;
        // 0x44E710 compares the target as well: a throw pressed on an object equals neither one at a tile nor one at another object.
        return item is not null && context.EqualGoalQueued ? context with { EqualGoalQueued = ThrownAt == pressed } : context;
    }
    public bool QueueGoal(HeroClickGoal goal, string target) => Runs?.QueueGoal(goal, target) == true;
    public void ApplyClickFlags(bool shift, bool nearOccupied) => Runs?.ApplyClickFlags(shift, nearOccupied);

    public bool StartInterruptRefused => Runs?.LastStartInterruptRefused ?? false;

    /// <summary>The traps noticed while a button is held, which its repeats leave alone.</summary>
    public HeldPressTraps HeldTraps { get; } = new();

    public void Ordered(bool repeat) => HeldTraps.Ordered(repeat);

    /// <summary>The gamepad's stick after an order of the player.</summary>
    public StickSilence Stick { get; } = new();

    public void EndSteering()
    {
        // A hero who cannot act is given no order, and his stun is no run of the stick; an attempt at a spell lets nothing take its place.
        if (_live.Session is not null && !_live.Acting || Runs?.HighestPriority > 3) return;
        // A repeat of a held mouse button is the same order still: a turn of the stick counts from where it was at the press.
        if (HeldTraps.Repeats && Stick.Silent) return;
        Stick.Order(_live.StickHeld);
        if (!_live.StickHeld) return;
        // What the stick made of him, a walk or the use of a door, ends as a run. The order is not a retarget of that walk, which would keep the straight way and the gait of the stick, and a round does not turn it away.
        Runs?.Interrupt(GoalInterruptRules.OrdinaryActions, "ROUTE_STOPPED_BY_STICK");
        _live.StickHeld = false;
    }

    /// <summary>Whether a repeat of a held press leaves the thing alone because its trap was noticed during the hold.</summary>
    public bool HeldPressStops(string entity) => _live.Session?.Rules.Navigation.HeldPressSpringsNoticedTrap != true && HeldTraps.Noticed(entity);

    /// <summary>Whether the hero leaves this door shut on his way: a repeat of the held button gave the order (a walk, or the way to a talk, a use, a search or an attack) and the trap of the door was noticed during the hold. A run that is
    /// the use of the door itself is nobody's way.</summary>
    public bool HeldWalkStopsAt(AreaPortal door)
    {
        ArgumentNullException.ThrowIfNull(door);
        return HeldTraps.Repeats && HeldPressStops(door.Entity) && (Ports.Doors as AreaDoorHost)?.HeroKnowsTrap?.Invoke(door) == true
            && _live.Session?.QueryGoals().MainRunOf(AreaHeroRunsHost.Hero) is { Bottom.Goal: not (GoalType.OpenDoor or GoalType.AttemptOpenDoor) };
    }

    /// <summary>Whether the hero's walk ends before the world cell <paramref name="next"/>: a repeat of the held button gave the order and the trap on that cell was noticed during the hold. The cells beside it stop nothing, so the button
    /// leads him on as soon as it points another way.</summary>
    public bool HeldWalkStopsBefore(CellCoord next) => HeldTraps.Repeats && _live.TrapHoldsBack(next, HeldPressStops);

    public bool SetWalkTarget(CellCoord tile, bool run, bool held, bool slows)
    {
        if (Grid is not { } grid || _live.RouteOf(grid) is not { } route) return false;
        // The walk starter on the table first (GT14: the movement gate, then retarget in place or a new run after the level-3 interrupt); a refusal is no walk.
        HeroWalkRunResult? result = Runs is { } runs ? runs.Walk(WorldTile(grid, tile), run, held, slows) : null;
        if (result == HeroWalkRunResult.Refused) return false;
        _live.CancelApproaches("a ground click replaced it");
        _live.FarGoal = null; // a click replaces a far goal handed on across window moves (ARC-WORLD-042)
        if (result is null)
        {
            // No session, so no table (the synthetic fixtures): the route follower walks the goal itself, as before the table walked the hero.
            var accepted = route.SetTarget(tile, _live.Now);
            _live.NoteGait(run, held);
            return accepted;
        }
        // ARC-DEV-149 (S10b-2b): the table plans the walk and gives the route one step at a time; what the route followed before (an approach, a far goal) does not go on.
        // (A given step of the walk itself stays: a retarget replans at the next table step, and the step under way is never cancelled.)
        if (result != HeroWalkRunResult.Unchanged && route is { Status: RouteFollowStatus.Following, Given: false }) _live.StopRouteOnly("a ground click replaced it");
        // ARC-WORLD-5393: the body takes the gait of the run, not of the click: a walk click on a running hero runs on (0x433640), a run click on a walking one runs (0x433C80); only the gamepad's stick slows a run.
        _live.NoteGait(Runs!.WalkRunning, held);
        return result != HeroWalkRunResult.Unchanged;
    }

    /// <summary>
    /// The gait the stick chose holds from now on, not from the next tile: the step under way goes on at it, and the table's walk, which waited for the end of the step, waits for its new end. The same for a step that is given and has
    /// not begun: it begins at the new gait, so the wait counted by the old one is wrong. Not in a round, whose steps are paid by their gait.
    /// </summary>
    public void PaceStep()
    {
        if (!InRound) StepPaced(_live.Repace(_live.StepGait));
    }

    /// <summary>The table's walk waits for the end the step under way has now, which changed when <paramref name="paced"/>, or for that of the given step that has not begun.</summary>
    public void StepPaced(bool paced)
    {
        if (InRound || Grid is not { } grid || _live.RouteOf(grid) is not { } route || HeroTile is not { } tile) return;
        var gait = _live.StepGait;
        var (end, at) = (grid.State.Segment?.EndTime ?? _live.Now, Chart(grid, tile));
        if (route is { Given: true, Target: { } next } && route.GivenStepPending(at, next))
        {
            var way = RoutePlanner.Toward(at, next);
            if (WindowOn(tile, WorldTile(grid, next)) || grid.StepTime(gait, way) is not { } step) return;
            (end, at) = (new(end.Value + step.Value), next);
        }
        else if (!paced) return;
        var rest = end.Value - _live.Now.Value;
        Runs?.StepEndsIn(WorldTile(grid, at), (int)Int128.Clamp(rest.Numerator * 1000 / rest.Denominator, 1, 10_000));
    }

    public void InterruptOrdinary(string why)
    {
        // The table's level-3 interrupt of the hero's runs (GS17): the walk run ends and its end node stops the route; a route with no run (an approach) stops below.
        Runs?.Interrupt(GoalInterruptRules.OrdinaryActions, "ROUTE_STOPPED_BY_RIGHT_RELEASE");
        _live.StopRoute("ROUTE_STOPPED_BY_RIGHT_RELEASE");
        _live.CancelOrdinary(why);
        _turnPending = null; _turnAt = null;
    }

    // ARC-DEV-147: the stick was released; the held walk ends where the hero is (the level-3 interrupt of its walk run: the end node stops the route, the step under way finishes).
    public bool EndHeldWalk() => Runs?.EndHeldWalk("ROUTE_STOPPED_BY_STICK") ?? false;

    public bool IdleRestart() => _live.IdleRestart();

    public void WriteFacing(int rotation)
    {
        if (Grid is not { } grid || Runs?.FidgetRun is not { } fidget) return;
        _facingWrite = (ObjectMark.Of(grid), fidget.Handle, rotation);
        ProcessFacingWrite();
    }

    public void StartTurn(int rotation)
    {
        if (Grid is not { } grid) return;
        _turnPending = rotation; _turnSession = ObjectMark.Of(grid);
    }

    // ---- IAreaHeroRunsViewer: the feet ----

    // The movement gate (0x4339A0): the hero can act and, in a round, holds the turn.
    public bool MayStart()
    {
        if (_live.Session is not { } session) return false;
        var round = session.QueryCombatRound();
        return _live.Acting && (!(_live.AreaMode && round is not null) || round!.Actor.IsHero);
    }

    // The route is the walk's feet: it follows the run's destination (a goal of the window the walk moved on to counts when the far goal was handed on to it; a route that arrived at the cell
    // toward a far goal while the next window loads is still that walk, the hand-off resumes it).
    public bool Walking(CellCoord destination)
    {
        if (_live.FollowedRoute is not { Target: { } target } route || route.Status is not (RouteFollowStatus.Following or RouteFollowStatus.Arrived) || Grid is not { } grid) return false;
        var at = WorldTile(grid, target);
        var far = _live.FarGoal is { } handed && handed.Goal == new AreaStepCell(destination.X, destination.Y) && handed.Toward == new AreaStepCell(at.X, at.Y);
        if (route.Status == RouteFollowStatus.Arrived) return far;
        return at == destination || far;
    }

    public void StopWalking(CellCoord destination, string why)
    {
        if (Walking(destination) || _live.FollowedRoute is { Given: true, Status: RouteFollowStatus.Following }) _live.StopRouteOnly(why);
    }

    public void StopFarWalk(CellCoord destination, string why)
    {
        StopWalking(destination, why);
        _live.FarGoal = null;
    }

    // The cell the hero stands on, or the cell its step under way enters (the follower's step is never cancelled, so the table plans from where the body will be).
    public CellCoord? HeroTile
    {
        get
        {
            if (Grid is not { } grid) return null;
            var state = grid.State;
            var cell = state.Segment is { } segment ? state.Phase == MovementPhase.Returning ? segment.From : segment.To : state.CommittedCell;
            return WorldTile(grid, cell);
        }
    }

    public int HeroEncumbrance => _live.Session?.QueryHeroCarry()?.Level ?? 0;

    public bool HeroOutOfFatigue => _live.Session?.QueryHeroLife()?.Status.Fatigue is <= 0;

    public void WalkGait(bool running) => _live.NoteWalkGait(running);

    public bool HeroDown => _live.Session is null || !_live.Acting;

    // ARC-DEV-302 (GT148): a hero that cannot act only because a hold (paralysis, stone) is on it: its walk ends at the next step start, not as for a hero that fell.
    public bool HeroHeldOnly => _live.Session is not null && _live.OnlyHeld;

    public bool HeroStepsHeld => _live.StepsHeld;

    public bool HeroSettled => Grid is { } grid && grid.State.Phase == MovementPhase.Settled && !_live.Lying;

    public bool InRound => _live.AreaMode && _live.Session?.QueryCombatRound() is not null;

    public AiHeroPlan PlanWalk(CellCoord destination, bool running, bool straight)
    {
        if (Grid is not { } grid || _live.RouteOf(grid) is not { } route || HeroTile is not { } here) return new(AiHeroPlanOutcome.NoPath);
        // ARC-DEV-302 (GT149): the path request set-up refuses an entangled PC (both settings): a new walk ends at the no-path node.
        if (_live.Entangled) return new(AiHeroPlanOutcome.NoPath);
        var result = route.PlanWalk(Chart(grid, here), Chart(grid, destination), straight);
        if (result.Far)
        {
            // ARC-COMBAT-5524: a fast walk takes a far goal segment by segment too: the follower plans the corridor's next one, and the table takes it.
            if (Runs?.FastWalking != true) return new(AiHeroPlanOutcome.Far);
            _live.FarGoal = null;
            route.SetTarget(Chart(grid, destination), _live.Now);
            _ = route.Next(grid.State, _live.Now);
            var cells = ImmutableArray.CreateBuilder<CellCoord>();
            var at = Chart(grid, here);
            foreach (var direction in route.RemainingSegment) cells.Add(WorldTile(grid, at = RoutePlanner.Neighbor(at, direction)));
            route.Stop(_live.Now, "ROUTE_FAST_WALK");
            return cells.Count == 0 ? new(AiHeroPlanOutcome.NoPath) : new(AiHeroPlanOutcome.Found, cells.ToImmutable());
        }
        if (result.Plan.Outcome != RouteOutcome.Found) return new(AiHeroPlanOutcome.NoPath);
        return new(AiHeroPlanOutcome.Found, [.. result.Plan.Cells.Select(cell => WorldTile(grid, cell))], result.Straight);
    }

    /// <summary>
    /// ARC-WORLD-5698 (ledger WO6): the plan of the hero's own walk. Off its tile's centre (a push cut half way) the first step is forced onto the tile along its facing (<see cref="FacingFirstRoute"/>). The first try
    /// refuses a living critter there; the second, a straight line (run flag 0x400, path flags 0x78), plans past it and the step start then refuses that step. Terrain, a wall, a blocking object, the map's edge and the walk's own goal there
    /// refuse both. In Original a retarget on a straight way is off the centre too (<c>NavigationRuleProfile.RetargetWalksOneMoreTile</c>). Original loses the click so (<c>NavigationRuleProfile.OffCentreWalkLosesClick</c>); Steamwoven plans the ordinary route then, as it does toward a goal only a corridor reaches.
    /// </summary>
    public AiHeroPlan PlanOwnWalk(CellCoord destination, bool running, bool straight)
    {
        if (Grid is not { } grid || _live.RouteOf(grid) is not { } route || HeroTile is not { } here || _live.Entangled || !ForcesFirstStep) return PlanWalk(destination, running, straight);
        var (from, to, facing) = (Chart(grid, here), Chart(grid, destination), (NeighborDirection)_live.ActorFacing);
        var (open, critter) = _live.RouteSource(grid).StepPastCritters(from, facing);
        var line = false;
        if ((!critter || LosesClick) && FacingFirstRoute.Steps(from, to, facing, _ => open, ahead =>
            {
                var plan = route.PlanWalk(ahead, to, straight || critter);
                line = plan.Straight;
                return !plan.Far && plan.Plan.Outcome == RouteOutcome.Found ? [.. plan.Plan.Cells] : null;
            }) is { } steps)
            return critter ? new(AiHeroPlanOutcome.StepRefused) : new(AiHeroPlanOutcome.Found, [.. steps.Select(cell => WorldTile(grid, cell))], line);
        return LosesClick ? new(AiHeroPlanOutcome.NoPath) : PlanWalk(destination, running, straight);
    }

    /// <summary>The hero's own walk begins with a tile along his facing (<see cref="PlanOwnWalk"/>), whatever the way. Not the walk of a held stick outside a round: that tile may be the very thing he turns aside from, and the refusal
    /// would hold him for a second.</summary>
    internal bool ForcesFirstStep => (!_live.StickHeld || InRound) && HeroTile is { } here && (_live.Push?.OffCentre == true || KeepsStride(here));

    // A retarget on a straight way finds the rest of the original's stride at the centre, so its plan begins with one more tile straight on too (ledger R5747-1).
    private bool KeepsStride(CellCoord here) => _live.Session?.Rules.Navigation.RetargetWalksOneMoreTile == true && ReferenceEquals(_strideSession, ObjectMark.Of(_live.Session)) && _stride.RestOn(here) != (0, 0);

    private bool LosesClick => _live.Session?.Rules.Navigation.OffCentreWalkLosesClick == true;

    // The grid refuses what the terrain, the occupants and the round's action points refuse; the Original setting also ends a walk before a segment's last step onto a living critter (LR5).
    public AiStepBlock StepBlocked(CellCoord from, CellCoord next, bool lastOfSegment)
    {
        // No step is given, so he does not stir at the held button's repeats; a jump that passes the trap by meets none.
        if (HeldWalkStopsBefore(next) && !(_live.Session?.Rules.Combat.WindowJumpPassesTraps == true && WindowOn(from, next))) return AiStepBlock.CannotStart;
        // ARC-MAGIC-5460 (ledger CPB2): a created piece that came onto the planned step; Original walks on through it (the grid's StepPassesPieces).
        if (Grid is { } body && _live.Session?.Rules.Navigation.PlannedStepPassesNewPieces != true && AiExecutorRules.Distance(from, next) == 1 && body.Occupancy?.Invoke()?.Pieces is { Count: > 0 } pieces
            && AreaOccupancyRules.PieceHolds(pieces, Chart(body, from), RoutePlanner.Toward(Chart(body, from), Chart(body, next)))) return AiStepBlock.Replan;
        if (!lastOfSegment || Grid is not { } grid || _live.Session?.Rules.Navigation.SegmentEndCritterEndsWalk != true) return AiStepBlock.Clear;
        var chartFrom = Chart(grid, from);
        var chartNext = Chart(grid, next);
        if (AiExecutorRules.Distance(chartFrom, chartNext) != 1) return AiStepBlock.CannotStart;
        return _live.RouteSource(grid).StepEntersCritter(chartFrom, RoutePlanner.Toward(chartFrom, chartNext)) ? AiStepBlock.Occupied : AiStepBlock.Clear;
    }

    public int BeginStep(CellCoord from, CellCoord next, bool running) => GiveStep(from, next, passesCritters: false);

    // ARC-WORLD-3897 (ledger LR12): the Original setting admits this step past living critters (outside combat mode every step passes them already).
    public int BeginCritterUntestedStep(CellCoord from, CellCoord next, bool running) =>
        GiveStep(from, next, _live.Session?.Rules.Navigation.MiddleStepPassesCritters == true);

    // ARC-MAGIC-5460: a straight-line run's step is tested whole in both settings.
    public int BeginTestedStep(CellCoord from, CellCoord next, bool running) => GiveStep(from, next, passesCritters: false, tested: true);

    private int GiveStep(CellCoord from, CellCoord next, bool passesCritters, bool tested = false)
    {
        if (Grid is not { } grid || _live.RouteOf(grid) is not { } route) return 0;
        // A route that follows a goal of its own (an approach to an object that replaced the walk) is not the walk's feet: no step is given over it.
        if (route is { Status: RouteFollowStatus.Following, Given: false }) return 0;
        var chartFrom = Chart(grid, from);
        var chartNext = Chart(grid, next);
        _live.StepUnpaid = false;
        if (!route.GiveStep(chartFrom, chartNext, _live.Now, passesCritters, tested)) return 0;
        _strideSession = ObjectMark.Of(_live.Session);
        _stride.Step(from, next, WindowOn(from, next) ? null : _live.GaitTiming?.Stride(_live.StepGait).Frames);
        var duration = _live.GaitTiming?.Paced(grid.Pace?.Invoke() ?? GaitPace.Base).For(_live.StepGait, RoutePlanner.Toward(chartFrom, chartNext)) ?? DiagnosticGridSession.LiveDuration;
        return (int)Int128.Clamp(duration.Value.Numerator * 1000 / duration.Value.Denominator, 1, 10_000);
    }

    // ARC-COMBAT-5524: the follower holds the step while the body admits it, so the grid's own questions (a middle step past critters, a planned step past pieces) have the ordinary step's answers. A route that something on the
    // tile stopped (a trap, a round) ended the walk.
    public bool StepAtOnce(CellCoord from, CellCoord next, bool untested, bool straight)
    {
        if (GiveStep(from, next, untested && _live.Session?.Rules.Navigation.MiddleStepPassesCritters == true, straight) <= 0 || Grid is not { } grid || _live.RouteOf(grid) is not { } route) return false;
        var stepped = _live.StepAtOnce(Chart(grid, next)) && route is { Status: RouteFollowStatus.Following, Given: true };
        if (route.Given) route.Stop(_live.Now, "ROUTE_FAST_WALK");
        return stepped;
    }

    public bool EnteredTileWaits => _live.EnteredTileWaits;
    public bool NoticesTrap(CellCoord next) => Grid is { } grid && _live.NoticesTrap(Chart(grid, next));
    public void NextTurnDecides() => _live.NextTurnDecides();
    public void EndHeroTurn() => _live.EndHeroTurn();
    public bool JumpTo(CellCoord before, CellCoord to) => Grid is { } grid && _live.Push?.Jump(to, RoutePlanner.Toward(Chart(grid, before), Chart(grid, to))) == true;
    public bool StepOpen(CellCoord from, CellCoord next) => Grid is { } grid && grid.StepOpen(Chart(grid, from), Chart(grid, next));

    // ARC-DEV-163: the follower holds the given step until the body's step under way ends (it issues the step at that exact end, in the advance that crosses it); the table's next call waits for it.
    public bool StepPending(CellCoord from, CellCoord to)
    {
        if (Grid is not { } grid || _live.RouteOf(grid) is not { } route) return false;
        var cell = Chart(grid, to);
        if (route.GivenStepPending(Chart(grid, from), cell)) return true;
        // ARC-DEV-181: the follower replanned the given step around a companion standing in it (ARC-WORLD-016): it now follows a route of its own to the very cell, which is the step still on its way, not a refusal.
        return route is { Status: RouteFollowStatus.Following, Target: { } target } && target == cell;
    }

    public bool StepUnpaid => _live.StepUnpaid;

    // ARC-COMBAT-5524: the table's cell is a world tile, the live side's the chart's: unconverted, the charge wrote the hero's location one chart origin away, and a round begun inside it scanned from there.
    public bool ChargeReplanStep(CellCoord at, bool running) => Grid is not { } grid || _live.ChargeReplanStep(Chart(grid, at), running);
    public void StartRunSegment(int count) => _live.StartRunSegment(count);
    public int RunSteps => _live.RunSteps;

    // A far goal beyond the planner's reach: the route follower (its corridor) walks the whole goal, as before the table walked the hero.
    public bool FollowRoute(CellCoord destination)
    {
        if (Grid is not { } grid || _live.RouteOf(grid) is not { } route) return false;
        _live.FarGoal = null;
        route.SetTarget(Chart(grid, destination), _live.Now);
        return route.Status == RouteFollowStatus.Following;
    }

    // ARC-DEV-148: goal 53 is stepped by the table (30 ms a 45-degree step, GT102); the body holds the art's rotation and the live side draws it.
    public int HeroFacing => _live.ActorFacing;
    public int StepFacing(int rotation) => _live.StepFacing(rotation);
    public bool FastTurnBased => _live.FastTurnBased;

    // ---- IAreaHeroRunsViewer: the live side's ports ----

    public void HeroStunEnds() => Ports.HeroStunEnds();
    public SessionGoalStepAnswer? StepHeroStun(GoalRun run) => Ports.StepHeroStun(run);
    public SessionGoalStepAnswer? StepHeroFidget(GoalRun run) => Ports.StepHeroFidget(run);
    public void HeroFidgetEnds() => Ports.HeroFidgetEnds();
    public void HeroBreaksJump() => _live.Push?.BreakJump();
    public void HeroCentres() { _stride.Centre(); _live.Push?.Centre(); }
    public void HeroCentresAtTurn(CellCoord at, CellCoord next) { if (Arcanum.Simulation.Combat.LineOfFireRules.Rotation(at, next) != _live.ActorFacing) { _stride.Turn(); _live.Push?.Centre(); } }
    public void HeroFalls(bool on) => Ports.HeroFalls(on);
    public bool HeroFellDown => Ports.HeroFellDown;
    public bool HeroStandsUp => Ports.HeroStandsUp;
    public HeroOrderRise HeroRisesForOrder() => Ports.HeroRisesForOrder();
    public bool HeroLosesStun() => Ports.HeroLosesStun();
    public bool HeroStateMayWait(bool getUp) => Ports.HeroStateMayWait(getUp);
    public void HeroDyingEnded() => Ports.HeroDyingEnded();
    public void IdleRestart(GoalHandle ending) => Ports.IdleRestart(ending);
    public AiHeroTarget? ObjectTarget(string target) => Ports.ObjectTarget(target);
    public CellCoord? ApproachTile(string target, int range) => Ports.ApproachTile(target, range);
    public void OpenDialog(string target) => Ports.OpenDialog(target);
    public bool ChargeUse(string target) => Ports.ChargeUse(target);
    public void UseObject(string target) => Ports.UseObject(target);
    public void PickUpObject(string target) => Ports.PickUpObject(target);
    public bool StepTowardClear(string target)
    {
        if (Ports.UsableFromHere(target) is { } usable) return usable;
        if (Grid is not { } grid || Ports.ObjectTarget(target) is not { } known) return false;
        return StepClear(grid, grid.State.CommittedCell, known.Tile, known.Portal);
    }
    /// <summary>The step half of the range test from the chart cell <paramref name="from"/> toward the world tile <paramref name="target"/>.</summary>
    public bool StepClear(AreaGridSession grid, CellCoord from, CellCoord target, bool portal) => ReachStepClear(_live.RouteSource(grid), from, Chart(grid, target), portal);
    /// <summary>The goal a click builds on <paramref name="target"/> would act from the hero's cell, without a step (<see cref="AiExecutorRules.HeroActsFrom"/>).</summary>
    public bool ActsFromHere(HeroClickGoal goal, string target) => Grid is { } grid && Ports.ObjectTarget(target) is { } there && goal switch
    {
        HeroClickGoal.Talk => GoalType.Talk, HeroClickGoal.Pickup => GoalType.PickupItem, HeroClickGoal.UseObject => GoalType.UseObject, HeroClickGoal.UseContainer => GoalType.UseContainer, _ => (GoalType?)null,
    } is { } built && AiExecutorRules.HeroActsFrom(built, WorldTile(grid, grid.State.CommittedCell), there, () => StepTowardClear(target));
    public IAiDoorWorld? Doors => Ports.Doors;
    // By the hero's own route source, so a lock he opened or a creature he walks past hides no door.
    public string? ClosedDoorOn(CellCoord from, CellCoord next) => Grid is { } grid ? ClosedDoorOn(_live.RouteSource(grid), Chart(grid, from), Chart(grid, next)) : null;

    /// <summary>The same between two cells of the chart, on the ground of <paramref name="source"/>.</summary>
    public string? ClosedDoorOn(AreaRouteSource source, CellCoord from, CellCoord next) =>
        (Ports.Doors as AreaDoorHost)?.ShutOn(source, from, next, _live.Session?.Rules.Navigation.MiddleStepPassesCritters == true);

    /// <summary>Whether the route of the hero waits before a step for his door goal (<see cref="RouteFollower.WaitsBefore"/>): only while a run of his asks at the doors.</summary>
    public bool WaitsAtDoor(CellCoord cell, NeighborDirection way) =>
        Runs?.FollowsRoute == true && Grid is { } grid && ClosedDoorOn(_live.RouteSource(grid), cell, RoutePlanner.Neighbor(cell, way)) is not null;

    /// <summary>What ends the far walk of the hero on <paramref name="cell"/> (<see cref="RouteFollower.EndsWalk"/>): a clear shot at what he walks to attack, as it ends a walk of the table's own steps.</summary>
    public string? RouteEnds(CellCoord cell) => Runs?.RouteTarget is { } target && Ports.AttackWalkInReach(target, cell) ? "ROUTE_CLEAR_SHOT" : null;

    public string? ClosedDoorOnRoute(CellCoord destination)
    {
        if (Grid is not { } grid || !Walking(destination) || _live.FollowedRoute is not { } route) return null;
        return grid.State.Phase == MovementPhase.Settled && route.WaitingStep is { } step && step.From == grid.State.CommittedCell ? ClosedDoorOn(WorldTile(grid, step.From), WorldTile(grid, step.To)) : null;
    }

    public bool HeldWalkerOpensDoor => _live.Session?.Rules.Combat.HeldWalkerOpensDoor == true;
    public bool WindowOn(CellCoord from, CellCoord next) => Ports.WindowOn(from, next);
    public AiHeroAttackTarget? AttackTarget(string target) => Ports.AttackTarget(target);
    public bool AttackPossible(string target) => Ports.AttackPossible(target);
    public bool InAttackReach(string target) => Ports.InAttackReach(target);
    public CellCoord? AttackApproachTile(string target) => Ports.AttackApproachTile(target);
    public bool AttackWalkInReach(string target) => Grid is { } grid && Ports.AttackWalkInReach(target, grid.State.CommittedCell);
    public AiAttackSwing? HeroBeginAttack(string target) => Ports.HeroBeginAttack(target);
    public void HeroFaceAttack(string target) => Ports.HeroFaceAttack(target);
    public void HeroAttackHit(string target) => Ports.HeroAttackHit(target);
    public AttackFireOn? HeroFireOnTiming(string target) => Ports.HeroFireOnTiming(target);
    public bool HeroFiresOn(string target) => Ports.HeroFiresOn(target);
    public bool HeroAttackRepeats(string target) => Ports.HeroAttackRepeats(target);
    public void AttackEnds(string target, AiExecutorReason reason) => Ports.AttackEnds(target, reason);
    public void HeroClickNoWalkEnds(GoalType goal, string target) => Ports.HeroClickNoWalkEnds(goal, target);
    public void HeroClickWindowEnds(GoalType goal, string target) => Ports.HeroClickWindowEnds(goal, target);
    public void HeroClickHeldEnds(GoalType goal, string target) => Ports.HeroClickHeldEnds(goal, target);
    public AiAttackSwing? HeroBeginThrow(string item, CellCoord tile) => Ports.HeroBeginThrow(item, tile);
    public bool HeroThrowItem(string item, CellCoord tile) => Ports.HeroThrowItem(item, tile);
    public void HeroThrowEnds(string item, AiExecutorReason reason) => Ports.HeroThrowEnds(item, reason);
    public AiCastGoalStart HeroStartCast(int run) => Ports.HeroStartCast(run);
    public bool HeroFaceCast(int run) => Ports.HeroFaceCast(run);
    public AiCastSwing HeroBeginCast(int run) => Ports.HeroBeginCast(run);
    public bool HeroCastActionFrame(int run) => Ports.HeroCastActionFrame(run);
    public bool HeroReleaseCast(int run) => Ports.HeroReleaseCast(run);
    public void HeroCastEnds(int run, HeroCastEnd how) => Ports.HeroCastEnds(run, how);
    public void HeroCastInterrupted(int run, string why) => Ports.HeroCastInterrupted(run, why);
    public bool HeroFaceSkill(string target) => Ports.HeroFaceSkill(target);
    public void HeroPickPocket(string target, string item, bool plant) => Ports.HeroPickPocket(target, item, plant);
    public int? HeroPickPocketClip(string target) => Ports.HeroPickPocketClip(target);
    public void HeroPickLock(string target, string item) => Ports.HeroPickLock(target, item);
    public CellCoord? ItemTileApproach(CellCoord tile, int range) => Ports.ItemTileApproach(tile, range);
    public void HeroUseItem(string item, string target) => Ports.HeroUseItem(item, target);
    public void HeroUseItemOnTile(string item, CellCoord tile) => Ports.HeroUseItemOnTile(item, tile);
}
