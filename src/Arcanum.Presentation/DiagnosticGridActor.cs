using Arcanum.Data.Traversal;
using Arcanum.Presentation.Animation;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using GamepadLab.Core;

namespace Arcanum.Presentation;

/// <summary>Transactional presentation of one owned authoritative grid session.</summary>
public sealed class DiagnosticGridActor
{
    private AnimationTimeline _timeline = Timeline(ActorDiagnosticProfile.HumanFixedArea, ActorDiagnosticAction.Idle);
    public IGridSession? Session { get; private set; }
    /// <summary>The bounded single-sector WORLD session, when that profile is configured.</summary>
    public DiagnosticGridSession? CardinalSession => Session as DiagnosticGridSession;
    // ARC-WORLD-020: the human with its run resource (the WORLD diagnostic never selects Run; facing tables are shared).
    // ARC-UI-039: the AREA hero's own body replaces it (<see cref="UseProfile"/>).
    public ActorDiagnosticProfile Profile { get; private set; } = ActorDiagnosticProfile.HumanFixedArea;
    /// <summary>ARC-UI-039: draws the actor with another profile of the same actions (the hero's body) and steps it with that body's
    /// gait timing, in the AREA session now and in every one this actor configures. The current action's clock restarts from frame 0
    /// on the new ART, whose frame count may differ.</summary>
    public void UseProfile(ActorDiagnosticProfile profile, GaitTiming timing)
    {
        ArgumentNullException.ThrowIfNull(profile); ArgumentNullException.ThrowIfNull(timing);
        if (profile.Run is null || profile.Vault is null || profile.Attack is null) throw new ArgumentException("ACTOR_PROFILE_ACTIONS", nameof(profile));
        AreaGaitTiming = timing;
        if (Session is AreaGridSession { Timing: not null } area) area.Timing = timing;
        if (ReferenceEquals(profile, Profile)) return;
        Profile = profile; AttackPose = null; DownPose = null;
        _timeline = Timeline(Session is { } session ? RenderState(session.State).Action : ActorDiagnosticAction.Idle, Session?.State.Segment?.Assessment);
    }
    public int CurrentFrame => Pose is { } pose ? pose.Frame : _timeline.CurrentFrame;
    public bool IsPlaying => _timeline.IsPlaying;
    public DiagnosticActorState State => Session is { } session ? Render(session.State)
        : new(new(6, 1), 5, ActorDiagnosticAction.Idle);
    /// <summary>ARC-COMBAT-005: the attack pose the host draws while the settled actor attacks in place (the profile's
    /// <see cref="ActorDiagnosticAction.Attack"/>, and since ARC-RENDER-039 its <see cref="ActorDiagnosticAction.LowAttack"/> or
    /// <see cref="ActorDiagnosticAction.Throw"/>, facing octant and frame); null otherwise. A moving actor is drawn by its movement
    /// whatever the pose says.</summary>
    public (ActorDiagnosticAction Action, int Octant, int Frame)? AttackPose { get; set; }
    /// <summary>ARC-COMBAT-021: the pose the host draws while the settled hero falls, lies unconscious or gets up (the profile's
    /// <see cref="ActorDiagnosticAction.FallDown"/> or <see cref="ActorDiagnosticAction.GetUp"/>, facing octant and frame); it wins over
    /// <see cref="AttackPose"/>. Null otherwise.</summary>
    public (ActorDiagnosticAction Action, int Octant, int Frame)? DownPose { get; set; }
    /// <summary>The frame of the crouch a settled concealed hero is drawn in, facing where it stands (<see cref="AreaHeroCrouch"/>), under every other pose; a body without the ART stands. Null when it does not crouch.</summary>
    public AreaCrouchFrame? Crouch { get; set; }
    private readonly AreaHeroCrouch _crouch = new();

    /// <summary>One frame of the world, after the poses are known: writes <see cref="Crouch"/> from the hero's concealment. True when it changed.</summary>
    public bool ObserveCrouch(Arcanum.Session.GameSessionOwnerIdentity? owner, bool concealed)
    {
        var before = Crouch;
        Crouch = _crouch.Observe(owner, concealed, DownPose is not null || AttackPose is not null || Session is { State.Phase: not MovementPhase.Settled });
        return Crouch != before;
    }
    private (ActorDiagnosticAction Action, int Octant, int Frame)? Pose => Session?.State.Phase != MovementPhase.Settled ? null
        : DownPose ?? AttackPose ?? (Crouch is { } crouch && Profile.Crouch is { } art
            ? (ActorDiagnosticAction.Crouch, StandingFacing, crouch == AreaCrouchFrame.Last ? art.FramesPerGroup - 1 : 0) : null);
    /// <summary>ARC-MAGIC-018: the octant a settled actor was turned to in place (the casting goal's facing turn, 0x42C850) and the
    /// movement facing it was turned from; drawn while the actor stays settled with that facing, dropped when it moves. Null otherwise.</summary>
    public (int Octant, NeighborDirection From)? TurnedFacing { get; set; }
    // StepsLeft: once the stick is let go, the steps that may still begin with the facing; null while it is kept.
    private (NeighborDirection Facing, int? StepsLeft)? _kept;
    /// <summary>The facing a stick's course keeps on its steps, which change between two directions (<see cref="StickCourse.Facing"/>), told in every frame; null: each step is faced. Once it is null the step under way, the one already given after it, and the stand that follows still keep it; where no step was given yet, that one may be the first of the next order.</summary>
    public void KeepFacing(NeighborDirection? facing) => _kept = facing is { } f ? (f, null) : Session?.State.Phase is null or MovementPhase.Settled ? null : _kept is { } kept ? (kept.Facing, kept.StepsLeft ?? 1) : null;
    /// <summary>The rotation a step of <paramref name="rotation"/> that begins now is drawn with: the kept one, when the step goes at most 45 degrees beside it.</summary>
    public int StepFacing(int rotation) => _kept is { StepsLeft: null } kept ? Kept(kept.Facing, rotation) : rotation;
    private int StepShown(MovementState state) => _kept is { } kept && state.Phase != MovementPhase.Settled ? Kept(kept.Facing, (int)state.Facing) : Octant(state.Facing);
    private static int Kept(NeighborDirection facing, int step) => ((step - (int)facing + 8) % 8) is 0 or 1 or 7 ? (int)facing : step;
    /// <summary>ARC-COMBAT-4100: the octant the actor stands facing with no host pose: <see cref="TurnedFacing"/> while it holds, else the movement's. A pose that keeps the standing
    /// facing (the fidget, the stun) reads this, so a facing written under it is drawn.</summary>
    public int StandingFacing => Session?.State is { } state ? (TurnedFacing is { } turned && state.Phase == MovementPhase.Settled && state.Facing == turned.From
        ? turned.Octant : StepShown(state)) : State.Facing;
    /// <summary><see cref="StandingFacing"/> as the rules' direction: what a location, a save or a change of place writes. The original keeps one rotation, that of the critter's current art, whatever turned it.</summary>
    public NeighborDirection StandingDirection => (NeighborDirection)StandingFacing;
    /// <summary>Turns the settled actor to <paramref name="octant"/> where it stands; it keeps that facing, under any pose and after it, until it moves or is turned again. A moving actor faces its step.</summary>
    public void TurnInPlace(int octant)
    {
        if (Session?.State is { Phase: MovementPhase.Settled } state) TurnedFacing = (octant, state.Facing);
    }
    /// <summary>The turn of an act (attack, throw, skill) toward the cell <paramref name="toward"/> of the actor's grid: at once, the actor's own tile giving direction 5. Neither the act's end nor its interrupt turns
    /// the actor back (ledger R6782).</summary>
    public void TurnToward(CellCoord toward)
    {
        if (Session?.State is { } state) TurnInPlace(Arcanum.Simulation.Combat.LineOfFireRules.Rotation(state.CommittedCell, toward));
    }
    // ARC-RENDER-2539: a stealth-walk step of a body without the stealth ART is drawn with the walk ART (MA1 pair 3 to 1); its plan and frames are keyed by the Walk action,
    // while the step's timeline keeps the stealth rate (the raw action).
    private ActorDiagnosticAction Draw(ActorDiagnosticAction action) => action == ActorDiagnosticAction.Sneak && Profile.Sneak is null ? ActorDiagnosticAction.Walk : action;
    private ActorDiagnosticPlacementInput Drawn(ActorDiagnosticPlacementInput placement) => placement with { Action = Draw(placement.Action) };
    private DiagnosticActorState Render(MovementState state) { var raw = RenderRaw(state); return raw with { Action = Draw(raw.Action) }; }
    private DiagnosticActorState RenderRaw(MovementState state) => Pose is { } pose && state.Phase == MovementPhase.Settled
        ? RenderState(state) with { Facing = pose.Octant, Action = pose.Action }
        : TurnedFacing is { } turned && state.Phase == MovementPhase.Settled && state.Facing == turned.From
            ? RenderState(state) with { Facing = turned.Octant }
            : RenderState(state) with { Facing = StepShown(state) };
    /// <summary>ARC-RENDER-5593 (0x42FA50, ledger WO9): the pixel offset the hero stands at inside its tile (object fields 3 and 4 of any critter): what a knockback cut half way left. As a companion's
    /// (<see cref="AreaCompanion.Rest"/>) it is carried whole over the straight steps of the next walk and dropped at its first turn, by an action's end node or by a relocation. The drawn placement has it, the camera's
    /// anchor does not (the original centres the view by the tile, 0x4B8CE0).</summary>
    public (int X, int Y) Rest { get; private set; }
    private NeighborDirection? _restWalk;

    /// <summary>ARC-RENDER-5593: the pixel offset with the direction of the walk that carries it, for the host that gives the same hero a new grid (a window move of the main map).</summary>
    public ((int X, int Y) Offset, NeighborDirection? Walk) OffCentreStand { get => (Rest, _restWalk); set => (Rest, _restWalk) = value; }

    /// <summary>ARC-RENDER-5593: writes the pixel offset 0, 0.</summary>
    public void Centre() { Rest = (0, 0); _restWalk = null; }

    /// <summary>ARC-RENDER-5593: a push of the actor was cut half way: <paramref name="offset"/> is added to its pixel offset.</summary>
    public void LeaveOffCentre((int X, int Y) offset) { Rest = (Rest.X + offset.X, Rest.Y + offset.Y); _restWalk = null; }

    /// <summary>How far the hero's body is drawn off the place the grid has it at, for the gamepad's stick. The three readers of the picture add it (<see cref="Placement()"/>, <see cref="DrawnOffset"/>, <see cref="FootAnchor"/>), no rule does.</summary>
    public HeroGlide Glide { get; private set; } = new();
    /// <summary>The next grid is the same hero on another window of the map: his body keeps its <see cref="Glide"/>.</summary>
    public bool KeepsGlide { get; set; }
    private void NewGlide() { if (KeepsGlide) Glide.NewGround(); else Glide = new(); }
    private (CellCoord Cell, double Time, GlideSides Sides)? _sides;

    /// <summary>One frame of the drawn body, after the grid's advance. True when the step that has just begun goes on from where the body stood, so that it ends sooner.</summary>
    public bool GlideFrame(HeroGlideLead lead, StickCourse? course, SimulationTime now)
    {
        if (Session is not AreaGridSession area) return false;
        if (lead != HeroGlideLead.Led && Glide.Idle) { Glide.NewGround(); return false; }
        var ahead = false;
        if (lead == HeroGlideLead.Led && Glide.AboutToStart && area.State is { Phase: MovementPhase.OutboundBeforeEntry, Segment: { } begun })
        {
            var (way, body, before) = (StickCourse.OnScreen(begun.Direction), Glide.Offset, At(area.State));
            var part = (body.X * way.X + body.Y * way.Y) / (way.X * way.X + way.Y * way.Y);
            if (part > .02 && area.GoAhead(part, now)) { ahead = true; Glide.Shift(At(area.State) - before); }
        }
        var state = area.State;
        var (cell, other) = (state.CommittedCell, state.Segment is { } step ? state.CommittedCell == step.To ? step.From : step.To : state.CommittedCell);
        var (at, time) = (At(state), Seconds(state.Time.Value));
        // What stands beside him may change where he stands, so it is looked at again ten times a second.
        if (_sides is not { } known || known.Cell != cell || time - known.Time is < 0 or >= .1) _sides = known = (cell, time, Sides(area, cell));
        Glide.Frame(new(lead, at, cell, other, known.Sides, other == cell || lead != HeroGlideLead.Led ? known.Sides : Sides(area, other), course, time));
        return ahead;
    }

    private static Vec2 At(MovementState state) => DiagnosticActorMotion.Project(new(Seconds(state.Anchor.U), Seconds(state.Anchor.V)));

    private static GlideSides Sides(AreaGridSession area, CellCoord cell) => GlideSides.Of(way =>
    {
        var to = Arcanum.Simulation.Navigation.RoutePlanner.Neighbor(cell, way);
        return area.Chart.Contains(to) && area.Snapshot.IsAdmitted(area.Chart.ToWorld(to)) && area.StepOpen(cell, to) && !area.JumpsWindow(cell, to, way);
    });

    /// <summary>Where the body stands off the middle of <paramref name="cell"/>, in points of the screen.</summary>
    public Vec2 BodyFrom(CellCoord cell) => Session is AreaGridSession { State: var state } ? At(state) + Glide.Offset - DiagnosticActorMotion.Project(new(cell.X, cell.Y)) : default;

    /// <summary>The AREA actor's step under way ends where it is (<see cref="AreaGridSession.StopHere"/>); the body stays where it is drawn and faces as it went. Null when the gamepad's stick did not lead him, when nothing was under way
    /// and when the step is finished.</summary>
    public GridAdvance? StopHere(Func<CellCoord, CellCoord, bool> acts)
    {
        if (!Glide.LeftByStick || Session is not AreaGridSession area) return null;
        var (before, facing) = (At(area.State), StandingFacing);
        if (area.StopHere(acts) is not { } stopped) return null;
        Glide.Shift(At(area.State) - before);
        TurnInPlace(facing);
        _timeline = Timeline(ActorDiagnosticAction.Idle);
        return stopped;
    }

    /// <summary>A drawn placement as the rules read it: without the <see cref="Glide"/>.</summary>
    public ActorDiagnosticPlacementInput WithoutGlide(ActorDiagnosticPlacementInput placement)
    {
        if (Glide.Offset == default || Session is not AreaGridSession { State: var state }) return placement;
        var (x, y) = DiagnosticActorMotion.PixelOffsets(new(Seconds(state.Anchor.U), Seconds(state.Anchor.V)), state.CommittedCell.X, state.CommittedCell.Y);
        return placement with { MapX = state.CommittedCell.X, MapY = state.CommittedCell.Y, InstanceOffsetX = x + Rest.X, InstanceOffsetY = y + Rest.Y };
    }

    // WO3: a step in another direction than the walk's last one starts from the tile's centre. The walk's end is the end node of its run (AreaHeroRunsHost), since the grid can settle between two steps of a walk.
    private void ObserveWalk(MovementResult movement)
    {
        if (Rest == (0, 0)) return;
        foreach (var item in movement.Events)
        {
            if (item.Kind != MovementEventKind.StepStarted) continue;
            if (_restWalk is { } before && before != item.Key.Direction) { Centre(); return; }
            _restWalk = item.Key.Direction;
        }
    }
    public void Configure(CardinalTraversalSnapshot snapshot, SimulationTime time, StepDuration? duration = null, MovementLimits? limits = null)
    {
        var session = new DiagnosticGridSession(snapshot, time, duration, limits);
        Session = session; AttackPose = null; DownPose = null; TurnedFacing = null; Centre(); NewGlide(); _timeline = Timeline(ActorDiagnosticAction.Idle);
    }
    /// <summary>ARC-WORLD-016: the live actor overlay every AREA session this actor configures admits its steps against.</summary>
    public Func<AreaOccupancy?>? AreaOccupancy { get; set => field = value is null ? null : () => (Session as AreaGridSession)?.PlannedOver ?? value(); }
    /// <summary>ARC-WORLD-5470: the trap cells the actor knows, for the routes over every AREA session it configures (<see cref="AreaGridSession.KnownTraps"/>).</summary>
    public Func<IReadOnlySet<CellCoord>?>? AreaKnownTraps { get; set; }
    /// <summary>The burning cells the actor keeps out of, for the routes over every AREA session it configures (<see cref="AreaGridSession.Fires"/>).</summary>
    public Func<IReadOnlySet<CellCoord>?>? AreaFires { get; set; }
    /// <summary>The light of the cells while the actor keeps to the dark, for the routes over every AREA session it configures (<see cref="AreaGridSession.Light"/>).</summary>
    public Func<Func<CellCoord, int>?>? AreaLight { get; set; }
    /// <summary>ARC-WORLD-074: whether every AREA session this actor configures passes living critters (<see cref="AreaGridSession.CrittersPass"/>).</summary>
    public Func<bool>? AreaCrittersPass { get; set; }
    /// <summary>ARC-WORLD-3897: the single steps every AREA session this actor configures passes living critters on (<see cref="AreaGridSession.StepPassesCritters"/>).</summary>
    public Func<CellCoord, CellCoord, bool>? AreaStepPassesCritters { get; set; }
    /// <summary>ARC-MAGIC-5460: the single steps every AREA session this actor configures passes created pieces on (<see cref="AreaGridSession.StepPassesPieces"/>).</summary>
    public Func<CellCoord, CellCoord, bool>? AreaStepPassesPieces { get; set; }
    /// <summary>ARC-WORLD-4594: the dead test of the T0 PC and NPC records every AREA session this actor configures admits past (<see cref="AreaGridSession.Dead"/>).</summary>
    public Func<Arcanum.Data.Area.AreaObjectKey, bool>? AreaDead { get; set; }
    /// <summary>ARC-WORLD-020: the gait timing and the current gait every AREA session this actor configures uses
    /// when no explicit step duration is given; null timing, or an explicit duration, keeps the fixed duration.</summary>
    public GaitTiming? AreaGaitTiming { get; set; }
    public Func<MovementGait>? AreaGait { get; set; }
    /// <summary>ARC-WORLD-5458: the pace (the hero's Speed) every AREA session this actor configures steps at (<see cref="AreaGridSession.Pace"/>).</summary>
    public Func<GaitPace>? AreaPace { get; set; }
    /// <summary>ARC-COMBAT-020: the step charge every AREA session this actor configures asks (<see cref="AreaGridSession.StepCharge"/>).</summary>
    public Func<AdmissionKey, MovementGait, string?>? AreaStepCharge { get; set; }
    /// <summary>Whether the actor slips at the centre of a chart cell, for every AREA session this actor configures (<see cref="AreaGridSession.Slips"/>).</summary>
    public Func<CellCoord, bool>? AreaSlips { get; set; }
    public void Configure(AreaStepSnapshot snapshot, SimulationTime time, StepDuration? duration = null, MovementLimits? limits = null,
        AreaChart? chart = null, CellCoord? start = null, NeighborDirection facing = NeighborDirection.XPlus)
    {
        var session = new AreaGridSession(snapshot, time, duration, limits, chart, start, facing) { Occupancy = AreaOccupancy, KnownTraps = AreaKnownTraps, Fires = AreaFires, Light = AreaLight, CrittersPass = AreaCrittersPass, StepPassesCritters = AreaStepPassesCritters, StepPassesPieces = AreaStepPassesPieces, Dead = AreaDead, Timing = duration is null ? AreaGaitTiming : null, Gait = AreaGait, Pace = AreaPace, StepCharge = AreaStepCharge, Slips = AreaSlips };
        Session = session; AttackPose = null; DownPose = null; TurnedFacing = null; Centre(); NewGlide(); _timeline = Timeline(ActorDiagnosticAction.Idle);
    }
    public void DisposeSession() { Session = null; AttackPose = null; DownPose = null; TurnedFacing = null; Centre(); NewGlide(); _timeline = Timeline(ActorDiagnosticAction.Idle); }

    /// <summary>ARC-DEV-287: puts an AREA actor on <paramref name="cell"/> at once (<see cref="AreaGridSession.Relocate"/>: a pushed hero) and restarts its drawn action on idle, since a step under way was dropped without an
    /// action-change event; a pose (fall, attack) and a turn in place stay (the advance drops the turn once the cell is not the one it was made on). False when the session is not an AREA grid or refuses the cell.</summary>
    /// <param name="keepOffset">ARC-RENDER-5593: a push's step keeps the pixel offset (WO9); any other relocation writes 0, 0 (WO4).</param>
    public bool Relocate(CellCoord cell, NeighborDirection? facing = null, bool keepOffset = false)
    {
        if (Session is not AreaGridSession area || !area.Relocate(cell, facing)) return false;
        if (facing is not null) TurnedFacing = null;
        if (!keepOffset) Centre();
        if (keepOffset) Glide.NewGround(); else Glide = new();
        _timeline = Timeline(ActorDiagnosticAction.Idle);
        return true;
    }

    /// <summary>ARC-COMBAT-5524: the AREA actor takes a step at once (<see cref="AreaGridSession.StepAtOnce"/>): it stands on the cell, facing the step, with no step drawn. Null when it is refused.</summary>
    public GridAdvance? StepAtOnce(CellCoord cell)
    {
        if (Session is not AreaGridSession area || area.StepAtOnce(cell) is not { } stepped) return null;
        TurnedFacing = null; Centre(); Glide = new();
        _timeline = Timeline(ActorDiagnosticAction.Idle);
        return stepped;
    }

    /// <summary>The AREA actor's step under way goes on at another gait (<see cref="AreaGridSession.Repace"/>). It is drawn with that gait's ART from the same part of the stride on. False when nothing changed.</summary>
    public bool Repace(MovementGait gait, SimulationTime now)
    {
        if (Session is not AreaGridSession area || !area.Repace(gait, now)) return false;
        var timeline = Timeline(RenderState(area.State).Action, area.State.Segment!.Assessment);
        timeline.GoOnFrom(_timeline);
        _timeline = timeline;
        return true;
    }

    public GridAdvance Advance(SimulationTime time, ReadOnlySpan<InputBatch> batches,
        Action<ActorDiagnosticPlacementInput>? validateSelection = null)
    {
        var session = Session ?? throw new InvalidOperationException("GRID_SESSION_UNAVAILABLE");
        var trial = _timeline.Snapshot();
        var previous = session.State;
        var result = session.Advance(time, batches, (state, movement) =>
        {
            var cursor = previous.Time;
            var moving = previous.Action;
            var stepping = StepAction(previous.Segment?.Assessment);
            var action = Action(moving, stepping);
            foreach (var item in movement.Events)
            {
                trial.Advance(Seconds(item.Time.Value - cursor.Value));
                cursor = item.Time;
                if (item.Kind == MovementEventKind.ActionChanged) moving = item.NewAction!.Value;
                // ARC-WORLD-020: each step's permit names its gait; a run step draws the run ART.
                if (item.Kind == MovementEventKind.StepStarted) stepping = StepAction(item.Assessment);
                var next = Action(moving, stepping);
                // A vault plays once per window step, so a vault right after a vault restarts it too.
                if (next != action || (item.Kind == MovementEventKind.StepStarted && next == ActorDiagnosticAction.Vault)) { action = next; trial = Timeline(action, item.Assessment ?? previous.Segment?.Assessment); }
                // ARC-WORLD-5458: a step at another Speed goes on from the frame shown, at its own pause.
                else if (item.Kind == MovementEventKind.StepStarted && FrameMs(action, item.Assessment) is { } pause) trial.SetFrameMilliseconds(pause);
                // Facing changes select another physical row at the same frame.
                // The action clock stays continuous for Walk->Walk, Run->Run and turns.
            }
            trial.Advance(Seconds(state.Time.Value - cursor.Value));
            validateSelection?.Invoke(Drawn(Placement(session, state, trial.CurrentFrame)));
        });
        if (result.Movement.Status == MovementStatus.Completed) _timeline = trial;
        ObserveWalk(result.Movement);
        // ARC-MAGIC-018: a turn in place lasts until the actor moves.
        if (session.State.Phase != MovementPhase.Settled || session.State.CommittedCell != previous.CommittedCell) TurnedFacing = null;
        // Later steps than that are not the stick's any more and are faced; he stands as he went.
        if (_kept is { StepsLeft: { } left } ending && result.Movement.Events.Count(item => item.Kind == MovementEventKind.StepStarted) is > 0 and var begun) _kept = begun > left ? null : (ending.Facing, left - begun);
        if (_kept is { } kept && session.State.Phase == MovementPhase.Settled && (previous.Phase != MovementPhase.Settled || session.State.CommittedCell != previous.CommittedCell)) TurnedFacing = (Kept(kept.Facing, (int)session.State.Facing), session.State.Facing);
        return result;
    }
    public ActorDiagnosticPlacementInput Placement() => Session is AreaGridSession area
        ? OffCentre(DiagnosticActorMotion.ToPlacement(Render(area.State), CurrentFrame, area.Chart.MinimumCell, area.Chart.MaximumCell, (area.State.CommittedCell.X, area.State.CommittedCell.Y))
            with { CameraOriginX = AreaGridSession.LocationOriginX, CameraOriginY = AreaGridSession.LocationOriginY })
        : Drawn(Placement(Session!, Session!.State, CurrentFrame));
    private ActorDiagnosticPlacementInput OffCentre(ActorDiagnosticPlacementInput placement)
    {
        if (Rest == (0, 0) && Glide.Offset == default) return placement;
        var (x, y) = DrawnOffset(Session!.State);
        return placement with { InstanceOffsetX = x, InstanceOffsetY = y };
    }
    /// <summary>ARC-UI-5699: the pixel offsets of <see cref="Placement()"/> on the area chart alone (the rest of the step, <see cref="Rest"/> and <see cref="Glide"/>), without building the placement: the floating text asks them every frame.</summary>
    public (int X, int Y) DrawnOffset(MovementState state)
    {
        var at = DiagnosticActorMotion.Unproject(Glide.Offset);
        var (x, y) = DiagnosticActorMotion.PixelOffsets(new(Seconds(state.Anchor.U) + at.X, Seconds(state.Anchor.V) + at.Y), state.CommittedCell.X, state.CommittedCell.Y);
        return (x + Rest.X, y + Rest.Y);
    }
    /// <summary>The continuous foot point the camera follows: the projected position plus the drawn anchor offset,
    /// <c>(40,20)</c> on the AREA chart (the diamond centre, ARC-RENDER-011) and <c>(0,20)</c> in WORLD.</summary>
    public Vec2 FootAnchor => DiagnosticActorMotion.Project(State.Position) + Glide.Offset
        + (Session is AreaGridSession ? new Vec2(AreaGridSession.LocationOriginX, 20) : new Vec2(0, 20));
    // The area profile places the actor anywhere in the admitted core chart, from the chart's location origin;
    // WORLD keeps one sector and its retained origin.
    private static ActorDiagnosticPlacementInput Placement(IGridSession session, MovementState state, int frame) => session is AreaGridSession area
        ? DiagnosticActorMotion.ToPlacement(RenderState(state), frame, area.Chart.MinimumCell, area.Chart.MaximumCell, (state.CommittedCell.X, state.CommittedCell.Y))
            with { CameraOriginX = AreaGridSession.LocationOriginX, CameraOriginY = AreaGridSession.LocationOriginY }
        : Placement(state, frame);
    public static double Seconds(ExactScalar value) => GridActorMath.Seconds(value);
    public static DiagnosticActorState RenderState(MovementState state) => new(
        new(Seconds(state.Anchor.U), Seconds(state.Anchor.V)), Octant(state.Facing), Action(state.Action, StepAction(state.Segment?.Assessment)));
    // The drawn action of a moving step from its permit's gait code (ARC-WORLD-020 run, ARC-WORLD-021 vault, ARC-RENDER-2539 stealth walk).
    private static ActorDiagnosticAction StepAction(StepAssessmentTiming? permit) =>
        permit?.Provenance.Contains(GaitTiming.VaultProvenance) == true ? ActorDiagnosticAction.Vault
        : permit?.Provenance.Contains(GaitTiming.RunProvenance) == true ? ActorDiagnosticAction.Run
        : permit?.Provenance.Contains(GaitTiming.SneakProvenance) == true ? ActorDiagnosticAction.Sneak : ActorDiagnosticAction.Walk;
    private static ActorDiagnosticAction Action(MovementAction action, ActorDiagnosticAction stepping) => action switch
    {
        MovementAction.Idle => ActorDiagnosticAction.Idle,
        MovementAction.Walk => stepping,
        _ => throw new ArgumentOutOfRangeException(nameof(action))
    };
    public static int Octant(NeighborDirection facing) => GridActorMath.Octant(facing);
    public static ActorDiagnosticPlacementInput Placement(MovementState state, int frame) =>
        DiagnosticActorMotion.ToPlacement(RenderState(state), frame); // pure geometry ONLY
    // ARC-UI-039, ARC-WORLD-5458: a walk, run or stealth walk plays at the pause the step was admitted at (the actor's Speed), so its frames and its slide stay in step.
    private AnimationTimeline Timeline(ActorDiagnosticAction action, StepAssessmentTiming? step = null) => Timeline(Profile, action, FrameMs(action, step));
    private double? FrameMs(ActorDiagnosticAction action, StepAssessmentTiming? step) =>
        action is ActorDiagnosticAction.Walk or ActorDiagnosticAction.Run or ActorDiagnosticAction.Sneak && AreaGaitTiming is { } timing
            ? step is not null && Session is AreaGridSession { Timing: not null } ? timing.FrameMs(step)
                : timing.FrameMs(action switch { ActorDiagnosticAction.Run => MovementGait.Run, ActorDiagnosticAction.Sneak => MovementGait.Sneak, _ => MovementGait.Walk })
            : null;
    private static AnimationTimeline Timeline(ActorDiagnosticProfile profile, ActorDiagnosticAction action, double? frameMs = null)
    {
        var resource = profile.Resource(action);
        var timeline = new AnimationTimeline(resource.FramesPerGroup, resource.RawFramesPerSecond);
        if (frameMs is { } pause) timeline.SetFrameMilliseconds(pause);
        // The vault plays once over its step (it stops on the last frame); walk and run cycles loop.
        timeline.SetMode(action == ActorDiagnosticAction.Vault ? PlaybackMode.Once : PlaybackMode.Loop);
        if (action is ActorDiagnosticAction.Walk or ActorDiagnosticAction.Run or ActorDiagnosticAction.Sneak or ActorDiagnosticAction.Vault) timeline.Play();
        return timeline;
    }

    /// <summary>
    /// WORLD policy: quantize the aggregate in screen space, after the reducer's
    /// deadzone and once-only actor inversion. Retain components at >= half the
    /// largest magnitude, inclusive ties. Translate all eight screen sectors to
    /// projected adjacent map centers; never reroute a denied Data request.
    /// Sensitivity affects magnitude, not duration. Opposing keys net neutral;
    /// their separate activity bit still governs safety and camera Follow.
    /// </summary>
    public static NeighborDirection? Resolve(Vec2 reduced, bool invertActorX = false, bool invertActorY = false)
    {
        if (!double.IsFinite(reduced.X) || !double.IsFinite(reduced.Y)) throw new ArgumentException("GRID_INPUT_NONFINITE");
        reduced = new(invertActorX ? -reduced.X : reduced.X, invertActorY ? -reduced.Y : reduced.Y);
        var largest = Math.Max(Math.Abs(reduced.X), Math.Abs(reduced.Y));
        if (largest == 0) return null;
        var x = Math.Abs(reduced.X) >= largest * .5 ? Math.Sign(reduced.X) : 0;
        var y = Math.Abs(reduced.Y) >= largest * .5 ? Math.Sign(reduced.Y) : 0;
        return (x, y) switch
        {
            (0,-1) => NeighborDirection.XMinusYMinus, (1,-1) => NeighborDirection.XMinus,
            (1,0) => NeighborDirection.XMinusYPlus, (1,1) => NeighborDirection.YPlus,
            (0,1) => NeighborDirection.XPlusYPlus, (-1,1) => NeighborDirection.XPlus,
            (-1,0) => NeighborDirection.XPlusYMinus, (-1,-1) => NeighborDirection.YMinus,
            _ => throw new InvalidOperationException("GRID_INPUT_RESOLUTION_INVALID")
        };
    }
}
