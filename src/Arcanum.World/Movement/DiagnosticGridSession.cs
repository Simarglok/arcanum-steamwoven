using Arcanum.Data.Traversal;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;

namespace Arcanum.World;

/// <summary>One complete advance's full immutable Data evidence, correlated to runtime-generated keys.</summary>
public sealed record GridStepEvidence(AdmissionKey Key, CardinalTraversalAssessment Assessment);
/// <summary>One complete advance's whole-core Data evidence, correlated to runtime-generated keys. <see cref="Live"/> is the
/// verdict the step was admitted with when the live actor overlay changed the T0 assessment (ARC-WORLD-016).</summary>
public sealed record AreaGridStepEvidence(AdmissionKey Key, AreaStepAssessment Assessment)
{
    public AreaStepVerdict? Live { get; init; }
    /// <summary>ARC-COMBAT-004: the gait the step was admitted with (a window jump vaults whatever this says).</summary>
    public MovementGait Gait { get; init; }
}
public sealed record GridAdvance(MovementResult Movement, IReadOnlyList<GridStepEvidence> Evidence)
{
    public IReadOnlyList<AreaGridStepEvidence> AreaEvidence { get; init; } = Array.Empty<AreaGridStepEvidence>();
    /// <summary>The chart cell the actor slipped on at the end of a step (<see cref="AreaGridSession.Slips"/>): it stands there and took no further step; null when it did not.</summary>
    public CellCoord? SlippedOn { get; init; }
}

/// <summary>An authoritative grid session the viewer actor can drive, independent of its Data profile.</summary>
public interface IGridSession
{
    MovementState State { get; }
    StepDuration Duration { get; }
    GridAdvance? LastAdvance { get; }
    long EvidenceEpoch { get; }
    GridAdvance Advance(SimulationTime target, ReadOnlySpan<InputBatch> batches, Action<MovementState, MovementResult>? validatePresentation = null);
}

/// <summary>
/// Bounded viewer admission adapter. Every trial uses the authoritative runtime,
/// the same previous state and the same complete request. No integration math,
/// speculative later permits, I/O or mutable permission cache participates.
/// </summary>
public sealed class DiagnosticGridSession : IGridSession
{
    // Explicit diagnostic speed, unrelated to ART cadence or recovered original speed.
    public static StepDuration LiveDuration => StepDuration.Of(1, 2);
    public CardinalTraversalSnapshot Snapshot { get; }
    public MovementState State { get; private set; }
    public StepDuration Duration { get; }
    public GridAdvance? LastAdvance { get; private set; }
    public long EvidenceEpoch => Snapshot.EvidenceEpoch;

    public DiagnosticGridSession(CardinalTraversalSnapshot snapshot, SimulationTime initialTime,
        StepDuration? duration = null, MovementLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        Snapshot = snapshot;
        Duration = duration ?? LiveDuration;
        if (!Duration.IsValid) throw new ArgumentException("GRID_DURATION_INVALID");
        var context = snapshot.Assess(Request(new(6, 1), new(7, 1), NeighborDirection.XPlus)).StepEvidence.ContextFingerprint;
        var binding = new ActorBinding("SECTOR_1452_1290_LOCAL_CENTERS", "HUMAN_FIXED_DIAGNOSTIC",
            context, "ISOLATED_PC_HUMAN_FIXED_V1", "KIND15_ART2_FLAGS0_GROUND_NONPOLYMORPH_REGISTRY0",
            snapshot.ProfileId, snapshot.InputIdentity.SelectedEvidenceSha256, snapshot.EvidenceEpoch);
        State = MovementState.CreateSettled(binding, new(6, 1), initialTime, NeighborDirection.XPlus, limits);
    }

    private CardinalTraversalRequest Request(CellCoord from, CellCoord to, NeighborDirection direction) => new(
        Snapshot.ProfileId, Snapshot.InputIdentity, Snapshot.EvidenceEpoch,
        Snapshot.InputIdentity.Sector.SectorX, Snapshot.InputIdentity.Sector.SectorY,
        new(from.X, from.Y), new(to.X, to.Y), MapDirection(direction), Snapshot.DeclaredContext);

    private static CardinalTraversalDirection MapDirection(NeighborDirection direction) => GridReplay.MapDirection(direction);

    /// <summary>The exact production assessment movement admission uses for this directed step (pure, no state).</summary>
    public CardinalTraversalAssessment Assess(CellCoord from, CellCoord to, NeighborDirection direction) => Snapshot.Assess(Request(from, to, direction));

    /// <summary>Selection is preflighted before either state or evidence is published.</summary>
    public GridAdvance Advance(SimulationTime target, ReadOnlySpan<InputBatch> batches,
        Action<MovementState, MovementResult>? validatePresentation = null)
    {
        var (result, evidence) = GridReplay.Run(State, target, batches, key =>
        {
            var assessment = Assess(key.From, key.To, key.Direction);
            return (GridReplay.Permit(key, assessment.Coverage, assessment.Disposition, assessment.ReasonCode,
                assessment.StepEvidence.SelectedEvidenceSha256, Duration), new GridStepEvidence(key, assessment));
        }, validatePresentation);
        if (result.Movement.Status != MovementStatus.Completed) return result;
        result = result with { Evidence = evidence };
        State = result.Movement.State!; LastAdvance = result;
        return result;
    }
}

/// <summary>One map's chart: the world cell at chart cell (0,0), the default start cell and the actor binding
/// name. The exterior keeps the retained base-sector origin (92928,82560); another map uses the origin of its
/// first core sector, so chart pixels stay small and chart cells stay inside the placement range.</summary>
public sealed record AreaChart(long OriginX, long OriginY, CellCoord Spawn, string BindingName)
{
    public static AreaChart Exterior { get; } = new(AreaScenePlan.CameraOriginX, AreaScenePlan.CameraOriginY, new(6, 1), "CRASH_SITE_CORE_BASE_CHART_CENTERS");
    /// <summary>The chart cells (both axes) the actor may stand on: the nine core sectors around the base sector
    /// by default; a whole map (ARC-RENDER-017) charts all of its sectors from 0.</summary>
    public int MinimumCell { get; init; } = AreaGridSession.MinimumChartCell;
    public int MaximumCell { get; init; } = AreaGridSession.MaximumChartCell;
    public bool Contains(CellCoord cell) => cell.X >= MinimumCell && cell.X <= MaximumCell && cell.Y >= MinimumCell && cell.Y <= MaximumCell;
    public const string ExteriorProfile = "arc-data-009-complete-file-effective-source-v1";

    /// <summary>The exterior chart for the exterior profile; otherwise the first core sector's origin with the given start.</summary>
    public static AreaChart For(Arcanum.Data.Area.AreaSnapshot snapshot, CellCoord? spawn = null)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (snapshot.Profile == ExteriorProfile) return Exterior;
        var core = snapshot.Sectors.Where(s => s.Scope == Arcanum.Data.Area.AreaScope.Core && s.Present).OrderBy(s => s.Coordinate.Y).ThenBy(s => s.Coordinate.X).FirstOrDefault()
            ?? throw new InvalidOperationException("AREA_CHART_CORE_REQUIRED");
        return new(core.Coordinate.OriginX, core.Coordinate.OriginY, spawn ?? new(0, 0), $"MAP_{snapshot.RuntimeMap}_CORE_CHART_CENTERS");
    }
    public AreaStepCell ToWorld(CellCoord cell) => new(checked(OriginX + cell.X), checked(OriginY + cell.Y));
    public CellCoord ToChart(AreaStepCell cell) => new(checked((int)(cell.X - OriginX)), checked((int)(cell.Y - OriginY)));
}

/// <summary>Whole-core T0 admission adapter. Cells are relative to the map's chart origin (the exterior keeps
/// (92928,82560), so negative coordinates address the western/northern core sectors).</summary>
public sealed class AreaGridSession : IGridSession
{
    public const long ChartOriginX = AreaScenePlan.CameraOriginX, ChartOriginY = AreaScenePlan.CameraOriginY;
    /// <summary>The location-to-screen origin (0x4B8680) of the AREA chart (ARC-RENDER-011). The source places cell (x,y) at
    /// <c>40(y-x-1)</c> and an object at that point plus its offset and <c>+40,+20</c>; the AREA plan projects terrain
    /// and bodies from <c>40(y-x)</c>, 40 px to the right. The actor placement, which restates 0x4B8680,
    /// takes this origin so the actor stands on the same diamond centre as every AREA body.</summary>
    public const long LocationOriginX = 40, LocationOriginY = 0;
    /// <summary>Chart-relative cell range of the nine core sectors around the base sector (the default <see cref="AreaChart"/> range).</summary>
    public const int MinimumChartCell = -64, MaximumChartCell = 127;
    public static CellCoord Spawn => new(6, 1);
    public AreaStepSnapshot Snapshot { get; }
    public MovementState State { get; private set; }
    public StepDuration Duration { get; }
    public GridAdvance? LastAdvance { get; private set; }
    public long EvidenceEpoch => Snapshot.EvidenceEpoch;
    public AreaChart Chart { get; }
    /// <summary>ARC-WORLD-016: the live actors this session's steps are admitted against (read at every assessment); null is T0 alone.</summary>
    public Func<AreaOccupancy?>? Occupancy { get; set; }
    /// <summary>Who stands on the ground in place of the actor's own <see cref="Occupancy"/> while a plan of its ways is asked for and not walked (<see cref="PadTurn.AsSeen"/>): the hero's body answers every question with it. Null: who does stand there.</summary>
    internal AreaOccupancy? PlannedOver { get; set; }
    /// <summary>ARC-WORLD-074: the mover passes living critters (the PC outside combat mode; the owner's decision of 2026-10-21 that
    /// outside combat NPCs do not block the way): its steps are admitted with <see cref="AreaOccupancyRules.ApplyPassingCritters"/>,
    /// so neither T0 PCs and NPCs nor the live actors of <see cref="Occupancy"/> refuse them. Read once per advance; null or false keeps
    /// the ordinary overlay.</summary>
    public Func<bool>? CrittersPass { get; set; }
    /// <summary>ARC-WORLD-3897: asked for each step's admission; yes admits that one step past living critters, as <see cref="CrittersPass"/> does for all of them (the PC's
    /// middle walk step in combat under the Original rule mode, ledger LR12). Null or false changes nothing.</summary>
    public Func<CellCoord, CellCoord, bool>? StepPassesCritters { get; set; }
    /// <summary>ARC-MAGIC-5460: asked for the admission of a step a created piece holds; yes admits it past the pieces (a step planned before the piece came, under the Original rule mode, ledger CPB2). Null or
    /// false: the piece refuses it.</summary>
    public Func<CellCoord, CellCoord, bool>? StepPassesPieces { get; set; }
    /// <summary>ARC-WORLD-4594: whether a T0 PC or NPC record is dead now (read for each step a critter record blocks); a dead one blocks no
    /// step, in both rule modes, as in the original's tile test (<see cref="AreaOccupancyRules.Apply"/>). Null: nobody reads as dead.</summary>
    public Func<Arcanum.Data.Area.AreaObjectKey, bool>? Dead { get; set; }
    /// <summary>ARC-WORLD-5470: the chart cells whose trap this session's actor knows, for the routes planned for it (<see cref="AreaRouteSource.KnownTraps"/>); no step reads it. Null: none.</summary>
    public Func<IReadOnlySet<CellCoord>?>? KnownTraps { get; set; }
    /// <summary>The burning chart cells this session's actor keeps out of, for the routes planned for it (<see cref="AreaRouteSource.Fires"/>); no step reads it. Null: none.</summary>
    public Func<IReadOnlySet<CellCoord>?>? Fires { get; set; }
    /// <summary>The light of the chart's cells while this session's actor keeps to the dark, for the routes planned for it (<see cref="AreaRouteSource.Light"/>). Null, or a null answer: it does not.</summary>
    public Func<Func<CellCoord, int>?>? Light { get; set; }
    /// <summary>ARC-WORLD-051: the runtime passage of the map's doors and windows (read at every assessment); null keeps
    /// their T0 rules.</summary>
    public Func<IReadOnlyDictionary<Arcanum.Data.Area.AreaObjectKey, AreaPortalPassage>?>? Portals { get; set; }
    /// <summary>ARC-WORLD-020: per-gait step durations. Null keeps the fixed <see cref="Duration"/> for every step. ARC-UI-039: set again
    /// when the hero's body changes; a step already admitted keeps its duration.</summary>
    public GaitTiming? Timing { get; set; }
    /// <summary>ARC-WORLD-5468: the timing of the body the actor is drawn with now, read when a step is assessed and kept in <see cref="Timing"/>, so the drawing reads the step under way with the timing it was
    /// admitted at; null (or a null answer) leaves <see cref="Timing"/> as it is.</summary>
    public Func<GaitTiming?>? BodyTiming { get; set; }
    /// <summary>The time one step of <paramref name="gait"/> takes this actor now (no window jump); null without a timing.</summary>
    public StepDuration? StepTime(MovementGait gait, NeighborDirection direction) => (BodyTiming?.Invoke() ?? Timing)?.Paced(Pace?.Invoke() ?? GaitPace.Base).For(gait, direction);
    /// <summary>ARC-WORLD-5458: the pace of the actor (its Speed), read when a step is admitted; null is the middle rate. The step under way keeps its duration.</summary>
    public Func<GaitPace>? Pace { get; set; }
    /// <summary>ARC-WORLD-020: the gait a step starts with, read when it is admitted; null walks.</summary>
    public Func<MovementGait>? Gait { get; set; }
    /// <summary>ARC-COMBAT-020: asked once when an open step starts, with the gait it starts with (the original charges a step's
    /// action points when it starts, 0x430FC0); a reason refuses the step (its live verdict is blocked with that reason), null lets it
    /// go. Null: every open step goes.</summary>
    public Func<AdmissionKey, MovementGait, string?>? StepCharge { get; set; }
    /// <summary>Asked once as a walked step reaches the centre of its chart cell, before a next step begins: whether the actor slips there. One that slips takes no next step in this advance, and the advance tells the cell
    /// (<see cref="GridAdvance.SlippedOn"/>). A window jump, a step taken at once and a relocation ask nothing. Null: nobody slips.</summary>
    public Func<CellCoord, bool>? Slips { get; set; }
    // The cell of the walked step under way, until its centre has asked.
    private CellCoord? _arriving;
    /// <summary>The reason of the step an actor does not take because it slipped.</summary>
    public const string SlippedReason = "WALKER_SLIPPED";
    public const string PcActorId = "HUMAN_FIXED_DIAGNOSTIC", PcCapabilities = "ISOLATED_PC_HUMAN_FIXED_V1";

    public AreaGridSession(AreaStepSnapshot snapshot, SimulationTime initialTime, StepDuration? duration = null, MovementLimits? limits = null,
        AreaChart? chart = null, CellCoord? start = null, NeighborDirection facing = NeighborDirection.XPlus,
        string actorId = PcActorId, string capabilities = PcCapabilities)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        Snapshot = snapshot; Chart = chart ?? AreaChart.Exterior;
        Duration = duration ?? DiagnosticGridSession.LiveDuration;
        if (!Duration.IsValid) throw new ArgumentException("GRID_DURATION_INVALID");
        var origin = start ?? Chart.Spawn;
        if (!Chart.Contains(origin) || !snapshot.IsAdmitted(Chart.ToWorld(origin)))
            throw new ArgumentException("GRID_SPAWN_NOT_ADMITTED");
        // The context fingerprint is the declared context, the same for every request of this snapshot.
        var probe = new CellCoord(origin.X + 1, origin.Y);
        var context = Snapshot.Assess(Snapshot.Request(Chart.ToWorld(origin), Chart.ToWorld(probe), CardinalTraversalDirection.XPlus)).ContextFingerprint;
        var binding = new ActorBinding(Chart.BindingName, actorId,
            context, capabilities, "KIND15_ART2_FLAGS0_GROUND_NONPOLYMORPH_REGISTRY0",
            snapshot.ProfileId, snapshot.EvidenceSha256, snapshot.EvidenceEpoch);
        State = MovementState.CreateSettled(binding, origin, initialTime, facing, limits);
    }

    /// <summary>The exterior chart's world cell. Use <see cref="AreaChart.ToWorld"/> for another map.</summary>
    public static AreaStepCell Cell(CellCoord cell) => new(ChartOriginX + cell.X, ChartOriginY + cell.Y);

    /// <summary>The exact production assessment movement admission uses for this directed step (pure, no state).</summary>
    public AreaStepAssessment Assess(CellCoord from, CellCoord to, NeighborDirection direction)
        => Snapshot.Assess(Snapshot.Request(Chart.ToWorld(from), Chart.ToWorld(to), GridReplay.MapDirection(direction)), Portals?.Invoke());

    /// <summary>Whether the step crosses a window, which the actor jumps.</summary>
    public bool JumpsWindow(CellCoord from, CellCoord to, NeighborDirection direction) => Assess(from, to, direction).WindowJump is not null;

    /// <summary>Whether a window jump is under way.</summary>
    public bool Jumping => State.Phase != MovementPhase.Settled && State.Segment?.Assessment.Provenance.Contains(GaitTiming.VaultProvenance) == true;

    /// <summary>
    /// The step under way goes on at <paramref name="gait"/>: a walk becomes a run or a run a walk, for the rest of its tile (<see cref="MovementRuntime.Repace"/>). The step stays the one that was admitted: nobody is asked again (the
    /// step charge, the traps, the occupants). It ends after <paramref name="now"/>, the time the host works at. False, and nothing changes: no step under way, a step of that gait, a stealth walk, a window jump, no timing.
    /// </summary>
    public bool Repace(MovementGait gait, SimulationTime now)
    {
        if (gait is not (MovementGait.Walk or MovementGait.Run) || Timing is not { } timing || State.Segment is not { } segment) return false;
        var (code, other) = (GaitTiming.Provenance(gait), GaitTiming.Provenance(gait == MovementGait.Run ? MovementGait.Walk : MovementGait.Run));
        if (!segment.Assessment.Provenance.Contains(other)) return false;
        if (MovementRuntime.Repace(State, timing.Paced(Pace?.Invoke() ?? GaitPace.Base).For(gait, segment.Direction),
                [.. segment.Assessment.Provenance.Select(known => known == other ? code : known)], now) is not { } paced) return false;
        State = paced;
        return true;
    }

    /// <summary>The step that has just begun goes on from <paramref name="part"/> of its way further on, because the body stood so far off its tile's middle; what was asked when it began stays. False as for <see cref="Repace"/>.</summary>
    public bool GoAhead(double part, SimulationTime now)
    {
        if (State.Segment is not { } segment || MovementRuntime.Repace(State, segment.Duration, segment.Assessment.Provenance, now, (int)(part * MovementRuntime.PaceParts)) is not { } ahead) return false;
        State = ahead;
        return true;
    }

    /// <summary>
    /// The step under way ends here and now: the actor is settled on the cell that counts, the one it leaves before the half of the way and the one it enters from there on; its centre asks as on arrival
    /// whether the actor slips. Null, and nothing changes: no step under way, or one that is finished: a window jump, and before the half of the way a step onto a cell where its begin has already run something.
    /// </summary>
    /// <param name="acts">Whether the entry of the second cell from the first runs something (a trap, a script, a jump point, another sector): the hosts run it when the step begins, so a step given up would run it again.</param>
    public GridAdvance? StopHere(Func<CellCoord, CellCoord, bool>? acts = null)
    {
        if (State.Phase == MovementPhase.Settled || Jumping || State is { Phase: MovementPhase.OutboundBeforeEntry, Segment: { } step } && acts?.Invoke(step.From, step.To) == true) return null;
        var (cell, arriving) = (State.CommittedCell, _arriving);
        if (!Relocate(cell)) return null;
        var slipped = arriving == cell && Slips?.Invoke(cell) == true;
        return LastAdvance = new GridAdvance(MovementRuntime.AdvanceTo(State, new(State.Time, [], [])), []) { SlippedOn = slipped ? cell : null };
    }

    /// <summary>
    /// ARC-DEV-287 (MIG13 tail T6): puts the actor on <paramref name="cell"/> at once, settled, with its facing, time, binding and limits kept: the hero a knockback pushed (goal 43 moves a player character through the ordinary
    /// move 0x43E770, which writes the location and the pixel offsets only, no step and no facing, goal-table.md Tail T6). A step under way is dropped and the intent is neutral (the walk's end nodes stop the route); the
    /// counters of the new state start again, as for a new session. False, and nothing changes, when the chart does not hold the cell or the terrain evidence does not admit it.
    /// </summary>
    /// <remarks>ARC-COMBAT-5524: <paramref name="facing"/> is the facing the actor takes (a jump); null keeps its own (a push).</remarks>
    public bool Relocate(CellCoord cell, NeighborDirection? facing = null)
    {
        if (!Chart.Contains(cell) || !Snapshot.IsAdmitted(Chart.ToWorld(cell))) return false;
        State = MovementState.CreateSettled(State.Binding, cell, State.Time, facing ?? State.Facing, State.Limits);
        LastAdvance = null; _arriving = null;
        return true;
    }

    /// <summary>The settled actor takes a next step from the very time it reached its centre: an advance closes its end for further input, this opens it again. Nothing else of the actor changes but the counters, which start again as for a new session.</summary>
    public void Reopen()
    {
        if (State is { Phase: MovementPhase.Settled, IsClosed: true }) State = MovementState.CreateSettled(State.Binding, State.CommittedCell, State.Time, State.Facing, State.Limits);
    }

    /// <summary>
    /// ARC-COMBAT-5524 (Steamwoven's fast walk): the settled actor takes the step to the adjacent <paramref name="to"/> at once: the same admission as a timed step (terrain, occupants, the step charge with its trap check), then it
    /// stands on the cell facing that way, no time passed. The answer holds the step's evidence, as an advance that started it would, for the host's notices; null when the actor is not settled, the cells are not neighbours or the
    /// step is refused.
    /// </summary>
    public GridAdvance? StepAtOnce(CellCoord to)
    {
        var from = State.CommittedCell;
        if (State.Phase != MovementPhase.Settled || from == to || Math.Max(Math.Abs((long)to.X - from.X), Math.Abs((long)to.Y - from.Y)) != 1) return null;
        var direction = RoutePlanner.Toward(from, to);
        var key = new AdmissionKey(State.Binding, from, to, direction, State.Time, 1, 1, new InputKey(State.Time, 0));
        var gait = Gait?.Invoke() ?? MovementGait.Walk;
        var (assessment, live) = Verdict(from, to, direction, Occupancy?.Invoke(), CrittersPass?.Invoke() == true);
        if (live.Disposition != CardinalTraversalDisposition.Open || StepCharge?.Invoke(key, gait) is not null || !Relocate(to, direction)) return null;
        var evidence = new AreaGridStepEvidence(key, assessment) { Live = live.Overlaid ? live : null, Gait = gait };
        var movement = MovementRuntime.AdvanceTo(State, new(State.Time, [], []));
        return LastAdvance = new GridAdvance(movement, []) { AreaEvidence = [evidence] };
    }

    /// <summary>ARC-COMBAT-5524: whether the step between the adjacent cells is open now to the terrain, the portals and the living occupants (no charge, nothing changes).</summary>
    public bool StepOpen(CellCoord from, CellCoord to) => Verdict(from, to, RoutePlanner.Toward(from, to), Occupancy?.Invoke(), pass: false).Live.Disposition == CardinalTraversalDisposition.Open;

    private (AreaStepAssessment Assessment, AreaStepVerdict Live) Verdict(CellCoord from, CellCoord to, NeighborDirection direction, AreaOccupancy? occupancy, bool pass)
    {
        var assessment = Assess(from, to, direction);
        var pieces = AreaOccupancyRules.PieceHolds(occupancy?.Pieces, from, direction) && StepPassesPieces?.Invoke(from, to) == true;
        return (assessment, pass || StepPassesCritters?.Invoke(from, to) == true ? AreaOccupancyRules.ApplyPassingCritters(assessment, from, direction, occupancy, pieces)
            : AreaOccupancyRules.Apply(assessment, from, direction, occupancy, Dead, pieces));
    }

    public GridAdvance Advance(SimulationTime target, ReadOnlySpan<InputBatch> batches,
        Action<MovementState, MovementResult>? validatePresentation = null)
    {
        var occupancy = Occupancy?.Invoke();
        var pass = CrittersPass?.Invoke() == true;
        CellCoord? slipped = null;
        void AskCentre(CellCoord centre)
        {
            if (_arriving == centre && Slips?.Invoke(centre) == true) slipped = centre;
            _arriving = null;
        }
        var (result, evidence) = GridReplay.Run(State, target, batches, key =>
        {
            AskCentre(key.From);
            var (assessment, live) = Verdict(key.From, key.To, key.Direction, occupancy, pass);
            var gait = Gait?.Invoke() ?? MovementGait.Walk;
            if (live.Disposition == CardinalTraversalDisposition.Open && (slipped is null ? StepCharge?.Invoke(key, gait) : SlippedReason) is { } refusal)
                live = new AreaStepVerdict(live.Coverage, CardinalTraversalDisposition.Blocked, refusal, true);
            if (live.Disposition == CardinalTraversalDisposition.Open && assessment.WindowJump is null) _arriving = key.To;
            if (BodyTiming?.Invoke() is { } own) Timing = own;
            // ARC-WORLD-021: an Open window jump is the vault (its own time and ART), whatever the gait.
            var vault = Timing?.Vault is { } vaultTime && assessment.WindowJump is not null ? vaultTime : (StepDuration?)null;
            var duration = vault ?? Timing?.Paced(Pace?.Invoke() ?? GaitPace.Base).For(gait, key.Direction) ?? Duration;
            return (GridReplay.Permit(key, live.Coverage, live.Disposition, live.ReasonCode, assessment.EvidenceSha256, duration,
                    Timing is null ? null : vault is not null ? GaitTiming.VaultProvenance : GaitTiming.Provenance(gait), vault is null ? null : Timing!.VaultEntry),
                new AreaGridStepEvidence(key, assessment) { Live = live.Overlaid ? live : null, Gait = gait });
        }, validatePresentation);
        if (result.Movement.Status != MovementStatus.Completed) return result;
        State = result.Movement.State!;
        if (State.Phase == MovementPhase.Settled) AskCentre(State.CommittedCell);
        result = new GridAdvance(result.Movement, Array.Empty<GridStepEvidence>()) { AreaEvidence = evidence, SlippedOn = slipped };
        LastAdvance = result;
        return result;
    }
}

/// <summary>
/// Shared replay: every trial uses the authoritative runtime, the same previous state and the same complete
/// request. No integration math, speculative later permits, I/O or mutable permission cache participates.
/// </summary>
internal static class GridReplay
{
    internal static (GridAdvance Result, IReadOnlyList<T> Evidence) Run<T>(MovementState previous, SimulationTime target,
        ReadOnlySpan<InputBatch> batches, Func<AdmissionKey, (StepAssessmentTiming Permit, T Evidence)> assess,
        Action<MovementState, MovementResult>? validatePresentation)
    {
        var ownedBatches = batches.ToArray();
        var permits = new List<StepAssessmentTiming>();
        var evidence = new List<(AdmissionKey Key, T Evidence)>();
        while (true)
        {
            var trial = MovementRuntime.AdvanceTo(previous, new(target, ownedBatches, permits.ToArray()));
            if (trial.Status != MovementStatus.Completed) return (new(trial, Array.Empty<GridStepEvidence>()), Array.Empty<T>());
            var missing = trial.Events.FirstOrDefault(e => e.Kind == MovementEventKind.StepRejected && e.Reason == "MissingAssessment");
            if (missing is null)
            {
                if (trial.UnusedAssessments.Count != 0 || trial.ConsumedAssessmentKeys.Count != evidence.Count)
                    throw new InvalidOperationException("GRID_REPLAY_PREFIX_INVALID");
                validatePresentation?.Invoke(trial.State!, trial);
                return (new(trial, Array.Empty<GridStepEvidence>()), Array.AsReadOnly(evidence.Select(e => e.Evidence).ToArray()));
            }
            // Leave the entire request atomic on host replay capacity exhaustion.
            // A deliberately over-limit assessment request exercises the runtime's
            // own capacity rejection without committing the missing trial.
            if (permits.Count >= previous.Limits.MaxAssessments || permits.Count >= previous.Limits.MaxOpportunities)
                // The runtime would otherwise stop after one missing opportunity;
                // the adapter must not accept that as a completed bridge advance.
                throw new GridReplayCapacityException(previous.Limits.MaxAssessments, previous.Limits.MaxOpportunities);
            var key = missing.Key;
            if (evidence.Any(e => e.Key == key)) throw new InvalidOperationException("GRID_REPLAY_DUPLICATE_KEY");
            var (permit, record) = assess(key);
            evidence.Add((key, record));
            permits.Add(permit);
        }
    }

    // Full components, ALL records and gaps remain in evidence. Bounded Simulation
    // codes reference that exact-key record, never truncate it.
    internal static StepAssessmentTiming Permit(AdmissionKey key, CardinalTraversalCoverage coverage, CardinalTraversalDisposition? disposition,
        string reason, string evidenceSha256, StepDuration duration, string? gait = null, StepDuration? entry = null)
    {
        var mappedCoverage = coverage switch
        {
            CardinalTraversalCoverage.Supported => AssessmentCoverage.Supported,
            CardinalTraversalCoverage.Unknown => AssessmentCoverage.Unknown,
            CardinalTraversalCoverage.Unsupported => AssessmentCoverage.Unsupported,
            _ => throw new InvalidOperationException("GRID_COVERAGE_INVALID")
        };
        AssessmentDisposition? mappedDisposition = disposition switch
        {
            CardinalTraversalDisposition.Open => AssessmentDisposition.Open,
            CardinalTraversalDisposition.Blocked => AssessmentDisposition.Blocked,
            null => null,
            _ => throw new InvalidOperationException("GRID_DISPOSITION_INVALID")
        };
        return new(key, mappedCoverage, mappedDisposition, mappedDisposition == AssessmentDisposition.Open ? duration : null,
            [reason], gait is null ? ["GRID_FULL_DATA_RECORD", evidenceSha256] : ["GRID_FULL_DATA_RECORD", evidenceSha256, gait], mappedDisposition == AssessmentDisposition.Open ? entry : null);
    }

    // Deliberate semantic mapping, not an enum cast or compass/ART alias.
    internal static CardinalTraversalDirection MapDirection(NeighborDirection direction) => direction switch
    {
        NeighborDirection.XMinusYMinus => CardinalTraversalDirection.XMinusYMinus,
        NeighborDirection.XMinus => CardinalTraversalDirection.XMinus,
        NeighborDirection.XMinusYPlus => CardinalTraversalDirection.XMinusYPlus,
        NeighborDirection.YPlus => CardinalTraversalDirection.YPlus,
        NeighborDirection.XPlusYPlus => CardinalTraversalDirection.XPlusYPlus,
        NeighborDirection.XPlus => CardinalTraversalDirection.XPlus,
        NeighborDirection.XPlusYMinus => CardinalTraversalDirection.XPlusYMinus,
        NeighborDirection.YMinus => CardinalTraversalDirection.YMinus,
        _ => throw new ArgumentOutOfRangeException(nameof(direction))
    };
}

public sealed class GridReplayCapacityException(int assessmentLimit, int opportunityLimit)
    : Exception("GRID_REPLAY_CAPACITY_EXCEEDED")
{
    public int AssessmentLimit { get; } = assessmentLimit;
    public int OpportunityLimit { get; } = opportunityLimit;
}
