using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.World;

namespace Arcanum.Presentation.Scenario;

/// <summary>
/// ARC-SCRIPT-4321: the scenario kit's live side of the one hero adapter (<see cref="HeroAdapter"/>, Arcanum.World, which the viewer uses too): the hero's body in the kit (the route follower and the grid actor, driven
/// once a frame as the viewer's world frame drives them), the cells of the speakers and their approach cells. It decides nothing: the requests, the runs, the feet and the turn are the shared adapter's. Where the kit differs
/// from the viewer is listed in docs/workflow/quest-scenarios.md.
/// </summary>
public sealed class QuestHeroLive : IHeroLive, IHeroPorts
{
    private readonly GameSessionOwner _session;
    private readonly DiagnosticGridActor _actor;
    private readonly Func<string, CellCoord?> _cellOf;
    private readonly Func<AreaObjectKey, bool> _critterDead;
    private readonly GridInputQueue _input = new();
    private readonly Action<GridAdvance> _advanced;
    private RouteFollower? _route;
    private int _frame, _framesPerSecond = 20;
    private readonly Func<AreaItemAimHost?>? _itemAim;
    private readonly IReadOnlyDictionary<string, CellCoord>? _targetCells;
    private readonly Action<string, string>? _lockpickAsked;
    private readonly Func<string, AreaInventoryTarget?>? _inventoryTarget;

    internal QuestHeroLive(GameSessionOwner session, DiagnosticGridActor actor, Func<string, CellCoord?> cellOf, Func<AreaObjectKey, bool> critterDead, Action<GridAdvance> advanced,
        Func<AreaItemAimHost?>? itemAim = null, IReadOnlyDictionary<string, CellCoord>? targetCells = null, Action<string, string>? lockpickAsked = null,
        Func<string, AreaInventoryTarget?>? inventoryTarget = null)
    {
        _inventoryTarget = inventoryTarget; _itemAim = itemAim; _targetCells = targetCells; _lockpickAsked = lockpickAsked;
        _session = session; _actor = actor; _cellOf = cellOf; _critterDead = critterDead; _advanced = advanced;
        Adapter = new HeroAdapter(this);
        Requests = new HeroRequestHost(Adapter);
        Runs = new AreaHeroRunsHost(session, Adapter);
    }

    /// <summary>The shared hero adapter over this body.</summary>
    public HeroAdapter Adapter { get; }

    /// <summary>The hero request boundary the viewer applies its clicks through.</summary>
    public HeroRequestHost Requests { get; }

    /// <summary>The hero's runs on the goal table.</summary>
    public AreaHeroRunsHost Runs { get; }

    /// <summary>The speakers whose talk was asked for at a frame's safe point (the goal's dialog node, <see cref="OpenDialog"/>): the scenario opens them as the viewer's ProcessTalkAfterRoute does.</summary>
    public List<string> TalkAsked { get; } = [];

    /// <summary>ARC-DEV-4516: the hero's knockdown once a scenario asked for it (<see cref="QuestWorld.StartKnockdown"/>); without it the hero never lies.</summary>
    internal AreaHeroKnockdownHost? Knockdown { get; set; }
    /// <summary>ARC-DEV-4421: the hero's casting goals once the scenario asked for spells; without them the hero has no casting goal.</summary>
    internal AreaHeroCastGoals? Casts { get; set; }
    public AiCastGoalStart HeroStartCast(int run) => Casts?.StartCast(run) ?? AiCastGoalStart.Refused;
    public AiCastSwing HeroBeginCast(int run) => Casts?.BeginCast(run) ?? new(false);
    public bool HeroCastActionFrame(int run) => Casts?.ActionFrame(run) == true;
    public bool HeroReleaseCast(int run) => Casts?.ReleaseCast(run) == true;
    public void HeroCastEnds(int run, HeroCastEnd how) => Casts?.Ends(run, how);
    public void HeroCastInterrupted(int run, string why) => Casts?.Interrupted(run, why);

    /// <summary>The AI host's nodes that play the hero's stun (null without an AI host).</summary>
    internal Func<GoalRun, SessionGoalStepAnswer?>? HeroStun { get; set; }

    /// <summary>ARC-DEV-4551: the things the use goal asked for at a frame's safe point (<see cref="UseObject"/>), which the scenario opens as the viewer's ProcessUsePending does.</summary>
    public List<string> UseAsked { get; } = [];

    private AreaGridSession Grid => (AreaGridSession)_actor.Session!;
    private SimulationTime NowTime => SimulationTime.At(_frame, _framesPerSecond);

    private static CellCoord Chart(AreaGridSession grid, CellCoord world) => grid.Chart.ToChart(new AreaStepCell(world.X, world.Y));

    /// <summary>In combat mode, and so in a round, the hero's walk goes round living critters, as the viewer's RouteSourceFor plans it.</summary>
    internal bool InCombatMode => _session.QueryHero() is not null && _session.QueryCombatMode(SessionCombatant.Hero);

    private AreaRouteSource Source(AreaGridSession grid) => new(grid.Snapshot, grid.Chart, grid.Occupancy, () => grid.Portals?.Invoke(), () => !InCombatMode, _critterDead, grid.KnownTraps, grid.Fires, light: grid.Light);

    private RouteFollower Route()
    {
        if (_route is not null) return _route;
        var grid = Grid;
        return _route = new RouteFollower(Source(grid), corridorLimits: new RouteCorridorLimits(), corridorAllowed: () => _session.Rules.Navigation.FarClickDoesNotMove != true, straightRetry: true,
            segmentEndCritterEndsWalk: () => _session.Rules.Navigation.SegmentEndCritterEndsWalk == true, replanOnDenial: true,
            refusedStepEndsWalk: () => _session.Rules.Navigation.RefusedStepEndsWalk == true && Runs.Approaching != true) { NoStraightWhenHidden = () => !StickHeld && _session.Rules.Navigation.HiddenWalkerHasNoStraightLine, Held = () => StepsHeld, WaitsBefore = (cell, way) => Adapter.WaitsAtDoor(cell, way), EndsWalk = (cell, _) => Adapter.RouteEnds(cell), NewPieceOn = (from, direction) => AreaOccupancyRules.PieceHolds(grid.Occupancy?.Invoke()?.Pieces, from, direction) };
    }

    /// <summary>The time of a frame before it is spent, for the table's steps and the requests in it, as the viewer's clock tells them.</summary>
    internal void At(int frame, int perSecond) => (_frame, _framesPerSecond) = (frame, perSecond);

    /// <summary>One frame of the hero's body, as the viewer's world frame spends it: the route drives the grid actor to the frame's time, and the committed cell is written as the hero's location.</summary>
    /// <param name="perSecond">How many of these frames a second has; one scenario keeps to one number.</param>
    public void Frame(int frame, int perSecond = 20)
    {
        At(frame, perSecond);
        Knockdown?.Tick(); // as the viewer's ProcessHeroKnockdown, before the hero's input
        var grid = Grid;
        Adapter.ProcessTurn();
        _input.Observe(grid, NowTime, ActorIntent.Neutral);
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


    private void WriteLocation(AreaGridSession grid)
    {
        var world = grid.Chart.ToWorld(grid.State.CommittedCell);
        var placement = new ActorPlacement(_session.QueryActor().Map, new(checked((int)world.X), checked((int)world.Y)), _actor.StandingDirection);
        if (_session.QueryActor() != placement) _session.PlaceActor(_session.Version, placement);
    }

    // ---- IHeroLive ----

    public GameSessionOwner? Session => _session;
    AreaHeroRunsHost? IHeroLive.Runs => Runs;
    AreaGridSession? IHeroLive.Grid => Grid;
    public int ActorFacing => _actor.State.Facing;
    public int StepFacing(int rotation) => _actor.StepFacing(rotation);
    // ARC-COMBAT-5524: the fast walk, as the viewer's ViewerHeroLive (the kit's traps are the scenario's, and it has no camera); the world sets the ports with the round.
    public bool FastTurnBased { get; set; }
    public bool StepAtOnce(CellCoord cell)
    {
        if (NoticesTrap(cell) || _actor.StepAtOnce(cell) is not { } stepped) return false;
        WriteLocation(Grid);
        _advanced(stepped);
        Round?.Invoke()?.ObserveRunSteps(stepped);
        return true;
    }
    internal Func<bool>? EntryActs { get; set; }
    public bool EnteredTileWaits => EntryActs?.Invoke() == true;
    /// <summary>The chart cells on which the hero notices a trap (a scenario's set-up).</summary>
    public HashSet<CellCoord> NoticedTraps { get; } = [];
    public bool NoticesTrap(CellCoord cell) => NoticedTraps.Contains(cell);
    /// <summary>The trap object's entity on a world cell, as the scenario sets it up.</summary>
    internal Func<CellCoord, string?>? KnownTrapOn { get; set; }
    public bool TrapHoldsBack(CellCoord next, Func<string, bool> noticed) => KnownTrapOn?.Invoke(next) is { } trap && noticed(trap);
    public void NextTurnDecides() => Round?.Invoke()?.StepNextTurn();
    public void EndHeroTurn() => Round?.Invoke()?.EndTurnOfRefusedOrder();
    public IAreaHeroPush? Push { get; internal set; }
    public GaitTiming? GaitTiming => _actor.AreaGaitTiming;
    public void SetTurnedFacing(int octant, NeighborDirection from) => _actor.TurnedFacing = (octant, from);
    public SimulationTime Now => NowTime;
    public MovementGait StepGait { get; private set; } = MovementGait.Walk; // a walk unless the scenario chose another (the viewer asks its gait rules)
    /// <summary>The hero steps at <paramref name="gait"/> from its next step on, at the pace of the human body the viewer's hero has (ARC-AI-5879; without this call every step has the grid's fixed duration).</summary>
    public void UseGait(MovementGait gait)
    {
        StepGait = gait;
        _actor.AreaGaitTiming = Grid.Timing = Arcanum.World.GaitTiming.HumanFixed;
        _actor.AreaGait = Grid.Gait = () => StepGait;
    }
    public void NoteGait(bool run, bool held) => NoteWalkGait(run);
    public bool Repace(MovementGait gait) => _actor.Repace(gait, NowTime);
    public void NoteWalkGait(bool running) { if (GaitFollowsWalk) StepGait = running ? MovementGait.Run : MovementGait.Walk; }
    /// <summary>The body steps at the gait of each walk, as the client's does without prowling, a load or fatigue; else at the gait the scenario chose.</summary>
    public bool GaitFollowsWalk { get; set; }
    public RouteFollower? RouteOf(AreaGridSession grid) => Route();
    public RouteFollower? FollowedRoute => _route;
    public bool RouteFollowing => _route is { Status: RouteFollowStatus.Following };
    public AreaRouteSource RouteSource(AreaGridSession grid) => Source(grid);
    public void StopRoute(string reason) { if (Route().Status == RouteFollowStatus.Following) Route().Stop(NowTime, reason); }
    public void StopRouteOnly(string reason) => StopRoute(reason);
    public (AreaStepCell Goal, AreaStepCell Toward)? FarGoal { get; set; }
    public bool Acting => Knockdown?.LyingDown != true && _session.QueryHeroLife() is not { Status.IsActive: false };
    public bool OnlyHeld => AreaSpellHolds.HeroOnlyHeld(_session, Knockdown?.LyingDown == true);
    public bool Lying => Knockdown?.LyingDown == true;
    public bool AreaMode => true;
    public bool Entangled => AreaSpellHolds.Hero(_session).Entangled;
    public bool StepsHeld => AreaSpellHolds.HeroStepsHeld(_session);
    public bool StickHeld { get; set; }
    public bool Attacking => false;
    public bool SpellGoal => false;
    /// <summary>ARC-DEV-4726: the round host once a scenario asked for it; it holds whether the last step was unpaid.</summary>
    internal Func<AreaHeroCombatHost?>? Round { get; set; }
    private bool _stepUnpaid;
    public bool StepUnpaid
    {
        get => Round?.Invoke()?.StepUnpaid ?? _stepUnpaid;
        set { if (Round?.Invoke() is { } round) round.StepUnpaid = value; else _stepUnpaid = value; }
    }
    public bool ChargeReplanStep(CellCoord at, bool running) => Round?.Invoke()?.ChargeReplanStep(at, running) ?? true;
    public void StartRunSegment(int count) => Round?.Invoke()?.StartRunSegment(count);
    public int RunSteps => Round?.Invoke()?.RunSteps ?? 0;
    /// <summary>The input settings the scenario plays with.</summary>
    public HeroInputOptions Input { get; set; }
    public HeroInputOptions Options() => Input;
    public void Log(string line) { }
    public void CancelApproaches(string why) { }
    public void CancelOrdinary(string why) { }
    public HeroClickFacts ClickFacts(string target, bool alt, bool shift)
    {
        // ARC-COMBAT-1943: the hero's Body of Air and polymorph spell flags go with every click's facts.
        var (air, polymorphed) = AreaSpellHolds.HeroForms(_session);
        return SpellFreeClickFacts(target, alt, shift) with { HeroBodyOfAir = air, HeroPolymorphed = polymorphed };
    }

    private HeroClickFacts SpellFreeClickFacts(string target, bool alt, bool shift) =>
        // ARC-DEV-4761: the hero's attack goal names its target "atk:".
        target.StartsWith("atk:", StringComparison.Ordinal) && AttackGoal?.Invoke() is { } attack ? AreaHeroClickFacts.Attack(true, attack, alt, shift) :
        DoorOf(target) is not null ? new(true, false, false, false, false, HeroClickTarget.Portal, Alt: alt, Shift: shift) :
        _inventoryTarget?.Invoke(target) is { } found ? AreaHeroClickFacts.Inventory(true, false, found, SpokenWithDead, alt, shift)
        : _cellOf(target) is null ? new(true, false, false, false, false, HeroClickTarget.Other, Alt: alt, Shift: shift)
        : AreaHeroClickFacts.Speaker(true, false, !SilentDead(target), _session.QueryNpcDead(target), alt, shift);
    // ARC-DEV-4422: the dead-speaker facts of a click, set by the world (a live NPC without them).
    internal Func<string, bool> SpokenWithDead { get; set; } = _ => false;
    internal Func<string, bool> SilentDead { get; set; } = _ => false;
    public IHeroPorts Ports => this;

    // ---- IHeroPorts: the knockdown and the stun (ARC-DEV-4516), as the viewer's ViewerHeroPorts ----

    public void HeroStunEnds() => Knockdown?.StunEnds();
    public SessionGoalStepAnswer? StepHeroStun(GoalRun run) => HeroStun?.Invoke(run);

    // ARC-DEV-4743: the hero's fidget nodes and idle restarts over the AI host, as the viewer's ViewerHeroPorts; null until the world asks for fidgets (StartFidget).
    internal Func<AreaAiHost?>? Fidgets { get; set; }
    public SessionGoalStepAnswer? StepHeroFidget(GoalRun run) => Fidgets?.Invoke()?.StepHeroFidget(run);
    public void HeroFidgetEnds() => Fidgets?.Invoke()?.ClearHeroArt();
    void IHeroPorts.IdleRestart(GoalHandle ending) => Fidgets?.Invoke()?.IdleRestart(AiSchedulerRules.Pc, ending);
    bool IHeroLive.IdleRestart() => Fidgets?.Invoke()?.RestartHeroIdle() ?? false;
    public void HeroFalls(bool on) => Knockdown?.ForceDown(on);
    public bool HeroFellDown => Knockdown?.FellDown == true;
    public bool HeroStandsUp => Knockdown?.StandsUp != false;
    public HeroOrderRise HeroRisesForOrder() => Knockdown?.RisesForOrder() ?? HeroOrderRise.Stands;
    public bool HeroLosesStun() => Knockdown?.LosesStun() == true;
    public bool HeroStateMayWait(bool getUp) => Knockdown?.MayWait(getUp) == true;

    /// <summary>The targets of the uses, loots and pickups that a Shift click ended out of reach (the viewer's status line says so).</summary>
    public List<string> NoWalkEnds { get; } = [];
    void IHeroPorts.HeroClickNoWalkEnds(GoalType goal, string target) { NoWalkEnds.Add(target); if (goal == GoalType.UseItem) _itemAim?.Invoke()?.NotReached(behindWindow: false); }
    void IHeroPorts.HeroClickWindowEnds(GoalType goal, string target) { if (goal == GoalType.UseItem) _itemAim?.Invoke()?.NotReached(behindWindow: true); }

    void IHeroPorts.HeroClickHeldEnds(GoalType goal, string target) { if (goal == GoalType.UseItem) _itemAim?.Invoke()?.NotReachedHeld(); }

    // ---- IHeroPorts: the doors and windows on a step, as the viewer's ports; null until the world's AI host stands ----
    internal Func<(AreaDoorHost Doors, AreaAiHost? Ai)?>? Openings { get; set; }
    IAiDoorWorld? IHeroPorts.Doors => Openings?.Invoke()?.Doors;
    // A door or window of the shown map, named by its session entity, as the viewer's ports and click facts know it.
    private AreaPortal? DoorOf(string target) => Openings?.Invoke()?.Doors.PortalOf(target);
    bool IHeroPorts.WindowOn(CellCoord from, CellCoord next) => Openings?.Invoke()?.Ai?.WindowBetween(from, next) == true || AttackPorts?.WindowOn(from, next) == true;

    // ---- IHeroPorts: the throw goal 37 (ARC-DEV-4552); null until the world asks for a throw ----
    internal Arcanum.Simulation.Ai.AiAttackSwing? ThrowSwing { get; set; }
    /// <summary>What a throw that starts replaces (the viewer's <c>DropWorkForThrow</c>).</summary>
    internal Action? ThrowDrops { get; set; }
    public int? ThrowStarts(string item) { ThrowDrops?.Invoke(); return null; }
    internal Func<string, CellCoord, bool>? ThrowAction { get; set; }
    Arcanum.Simulation.Ai.AiAttackSwing? IHeroPorts.HeroBeginThrow(string item, CellCoord tile) => ThrowSwing;
    bool IHeroPorts.HeroThrowItem(string item, CellCoord tile) => ThrowAction?.Invoke(item, tile) ?? false;
    internal Action<string>? ThrowEnds { get; set; }
    void IHeroPorts.HeroThrowEnds(string item, Arcanum.Simulation.Ai.AiExecutorReason reason) => ThrowEnds?.Invoke(item);

    // ---- IHeroPorts: the attack goals 18 and 19 (ARC-DEV-4761); null until the world asks for an attack ----
    internal Func<AreaHeroAttackGoal?>? AttackGoal { get; set; }
    internal IHeroPorts? AttackPorts { get; set; }
    AiHeroAttackTarget? IHeroPorts.AttackTarget(string target) => AttackPorts?.AttackTarget(target);
    bool IHeroPorts.AttackPossible(string target) => AttackPorts?.AttackPossible(target) ?? false;
    bool IHeroPorts.InAttackReach(string target) => AttackPorts?.InAttackReach(target) ?? false;
    CellCoord? IHeroPorts.AttackApproachTile(string target) => AttackPorts?.AttackApproachTile(target);
    bool IHeroPorts.AttackWalkInReach(string target, CellCoord cell) => AttackPorts?.AttackWalkInReach(target, cell) ?? false;
    Arcanum.Simulation.Ai.AiAttackSwing? IHeroPorts.HeroBeginAttack(string target) => AttackPorts?.HeroBeginAttack(target);
    void IHeroPorts.HeroFaceAttack(string target) => AttackPorts?.HeroFaceAttack(target);
    void IHeroPorts.HeroAttackHit(string target) => AttackPorts?.HeroAttackHit(target);
    Arcanum.Simulation.Combat.AttackFireOn? IHeroPorts.HeroFireOnTiming(string target) => AttackPorts?.HeroFireOnTiming(target);
    bool IHeroPorts.HeroFiresOn(string target) => AttackPorts?.HeroFiresOn(target) ?? false;
    bool IHeroPorts.HeroAttackRepeats(string target) => AttackPorts?.HeroAttackRepeats(target) ?? false;
    void IHeroPorts.AttackEnds(string target, AiExecutorReason reason) => AttackPorts?.AttackEnds(target, reason);

    // ---- IHeroPorts: the speakers ----

    // ARC-DEV-4455: a container the lock pick goal names (its "inv:" string, registered by the scenario) is a target with the container's use range; an object the item cursor picked is the item host's.
    public AiHeroTarget? ObjectTarget(string target) =>
        DoorOf(target) is { } door ? Openings?.Invoke()?.Doors.DoorValid(target) == true ? new(new(checked((int)door.Cell.X), checked((int)door.Cell.Y)), Portal: true) : null
        : _inventoryTarget?.Invoke(target) is { Row: { WorldX: { } x, WorldY: { } y } } found ? AreaInventoryApproach.Target(Adapter, Grid, found.Kind, x, y)
        : _cellOf(target) is { } cell ? new(cell)
        : _targetCells is { } cells && cells.TryGetValue(target, out var container) ? new(container, UseRange: AiExecutorRules.HeroContainerUseRange)
        : _itemAim?.Invoke()?.ObjectTarget(target);

    public CellCoord? ApproachTile(string target, int range)
    {
        if (DoorOf(target) is { } door) return Adapter.ReachCell(Grid, door.Cell.X, door.Cell.Y, range, portal: true) is { } beside ? HeroAdapter.WorldTile(Grid, beside) : null;
        if (_inventoryTarget?.Invoke(target) is { Row: { WorldX: { } x, WorldY: { } y } } found) return AreaInventoryApproach.ApproachTile(Adapter, Grid, found.Kind, x, y, range);
        if (_targetCells is { } cells && cells.TryGetValue(target, out var container))
            return Adapter.ReachCell(Grid, container.X, container.Y, range) is { } near ? HeroAdapter.WorldTile(Grid, near) : null;
        if (_cellOf(target) is { } at)
            return Adapter.ReachCell(Grid, at.X, at.Y, AiExecutorRules.HeroTalkApproachRange) is { } cell ? HeroAdapter.WorldTile(Grid, cell) : null;
        return _itemAim?.Invoke()?.Approach(target, range);
    }

    public void OpenDialog(string target) => TalkAsked.Add(target);
    public void UseObject(string target) => UseAsked.Add(target);

    // ---- IHeroPorts: the item use goals 39 and 41 and the lock pick goal 67 ----

    public CellCoord? ItemTileApproach(CellCoord tile, int range) => _itemAim?.Invoke()?.TileApproach(tile, range);
    public void HeroUseItem(string item, string target) => _itemAim?.Invoke()?.AskUse(item, target);
    public void HeroUseItemOnTile(string item, CellCoord tile) => _itemAim?.Invoke()?.AskUseOnTile(item, tile);
    public void HeroPickLock(string target, string item) => _lockpickAsked?.Invoke(target, item);
}
