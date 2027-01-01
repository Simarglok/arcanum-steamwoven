// smoke zones: as src/Arcanum.World/Ai/AreaAiHost.cs
using System.Collections.Immutable;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.Simulation.Skills;
using Arcanum.Simulation.Goals;

namespace Arcanum.World;

// An NPC's walk: its planned routes, far walks, doors and blockers on the way, run fatigue and the tiles around it.
public sealed partial class AreaAiHost
{
    /// <summary>ARC-DEV-105 (MIG9 S5, 0x4AD4D0 then 0x43E770): the follower's goal run ends (the original's interrupt at priority 4), then it
    /// stands on the PC's cell, through the follower source (the companion group's jump); a follower the source does not hold stays put.</summary>
    public void MoveToLeader(string npc)
    {
        InterruptRuns(npc, FarPathLevel);
        // ARC-DEV-328 (B25, GR12): the move 0x43E770 ends in the notification 0x444270, so the leader's tile's script runs for the follower that landed on it (TG2, TG9).
        if (_scene.Shared.Followers is { } followers && _followers.ContainsKey(npc) && Tile(Pc) is { } pc && followers.Jump(npc, pc))
            _notices.Add(new(AreaAiNoticeKind.Entered, npc, null) { Cell = pc });
        // ARC-WORLD-2116 (0x4AD4D0 → 0x43E770): an NPC of the map whose chain of leaders reaches the hero through another leader is moved onto the hero's cell as well (the move is the chain's PC, not the immediate
        // leader); it is the mover's placement, the cell's script told through Place's notice. The hero's own cell is no refusal here (PlaceHeld's is for a placement that must not land on the hero): the original stacks
        // the follower on the PC (as a companion's jump does), and the shared-cell rules (ARC-AI-1315) step it apart.
        else if (_npcs.TryGetValue(npc, out var row) && Tile(Pc) is { } hero && Tile(npc) != hero) Place(npc, row, hero);
    }

    // ---- the executor's world (IAiGoalWorld) ----

    /// <summary>ARC-DEV-118: the evidence the planners and steps read: the loaded sectors' chart when the scene has one that holds a sector, else the scene's.</summary>
    private AreaStepSnapshot Steps => _scene.LoadedSteps?.Invoke() ?? _scene.Steps;

    /// <summary>ARC-DEV-118: whether a cell is a place the shown map holds: admitted by the scene's evidence or by a loaded sector's (a relocation is no walk,
    /// so it does not wait for its sector to load).</summary>
    private bool Admitted(AreaStepCell cell) => _scene.Steps.IsAdmitted(cell) || _scene.LoadedSteps?.Invoke()?.IsAdmitted(cell) == true;

    /// <summary>The most unloaded sectors one planned path touches (the cache holds 16: the arrival's 3 × 3 pre-cache and the view square already take most of them).</summary>
    public const int PathTouchLimit = 4;

    /// <summary>
    /// ARC-DEV-118 (MIG9 S5b, K1 §3.5, RL11), ARC-DEV-119 (S5c): a planner reads the tiles it plans over and the original's tile reads lock the sector of a tile
    /// whose sector is not loaded; the host touches the sectors a path goes through when the scene has a loaded-sector chart and the session holds the map's
    /// sector cache: the sectors on the straight line from the NPC to the goal, the corridor the planner's search reads first, the goal's last. At most
    /// <see cref="PathTouchLimit"/> unloaded ones, the nearest to the NPC first (a longer walk loads the next ones when its next plan asks); a loaded sector is left alone. The
    /// chart reads what entered the cache when its sync runs (<see cref="AreaAiScene.SectorsTouched"/>), so the next question sees the evidence. A deliberate
    /// difference (K1 §4): the cells the search explores beside the line are not touched one by one.
    /// </summary>
    private void TouchPath(CellCoord from, CellCoord goal)
    {
        if (_scene.LoadedSteps is null || goal.X < 0 || goal.Y < 0 || from.X < 0 || from.Y < 0) return;
        var map = new SessionMapId(_scene.RuntimeMap);
        if (_session.QuerySectors(map)?.Map is not { } extent) return;
        var cells = new List<CellCoord>();
        // The NPC's own sector is not part of the corridor: an NPC whose sector was evicted does not load it by planning (its fold is the cache's to run).
        var seen = new HashSet<ResidentSector> { ResidentSector.Of(from) };
        foreach (var cell in Corridor(from, goal))
        {
            var sector = ResidentSector.Of(cell);
            if (sector.X >= extent.SectorsX || sector.Y >= extent.SectorsY || !seen.Add(sector) || _session.QuerySectorLoaded(map, sector) != false) continue;
            cells.Add(cell);
            if (cells.Count == PathTouchLimit) break;
        }
        if (cells.Count == 0) return;
        _session.TouchSectors(_session.Version, map, cells);
        _scene.SectorsTouched?.Invoke();
    }

    // The cells of the straight line from one cell to another every 4 cells (a sector is 64), the end last.
    private static IEnumerable<CellCoord> Corridor(CellCoord from, CellCoord to)
    {
        long dx = to.X - from.X, dy = to.Y - from.Y;
        var n = Math.Max(Math.Abs(dx), Math.Abs(dy));
        for (long i = 0; i < n; i += 4) yield return new(checked((int)(from.X + Math.Round(dx * (double)i / n))), checked((int)(from.Y + Math.Round(dy * (double)i / n))));
        yield return to;
    }

    /// <summary>ARC-SCRIPT-1601: where an NPC of this host's map stands now (the cell its walker moved it to, else its own origin); null for an entity that is no NPC of this host.</summary>
    public CellCoord? NpcCell(string entity) => _npcs.TryGetValue(entity, out var npc) ? Movers.CellOf(entity, npc.Origin) : null;

    public CellCoord? Tile(string id)
    {
        if (id == Pc) return _scene.HeroCell();
        // ARC-AI-1309: an item an NPC's pickup goal walks to lies on a cell of the shown map (its own, or its junk pile's). ARC-TECHNOLOGY-1619: an object that is no critter (a trap's shooter) stands on its own tile.
        return _npcs.TryGetValue(id, out var npc) ? Movers.CellOf(id, npc.Origin) : CompanionCell(id) ?? LedOutCell(id) ?? PickupCell(id) ?? _scene.ObjectFacts(id)?.Cell;
    }

    // ARC-COMBAT-4136: where a hero follower outside the companion group stands: where the host walked it, else the row it was taken out with.
    private CellCoord? LedOutCell(string id) =>
        !_ledOut.Contains(id) ? null : Movers.Of(id)?.Cell ?? (_ledOutRows.TryGetValue(id, out var row) ? Movers.CellOf(id, row.Origin) : null);

    /// <summary>ARC-WORLD-1158: where a critter of this host's map lies now (its body's cell for the Decay Dead Bodies event); null for another map or a critter the host does not hold.</summary>
    public CellCoord? BodyCell(SessionMapId map, string entity) => map.RuntimeMap == _scene.RuntimeMap && entity != Pc ? Tile(entity) : null;

    public bool OverloadedRunsOn => _session.Rules.Navigation.OverloadedRunnerRunsOn;

    public AiMoverFacts Mover(string id)
    {
        var status = Status(id);
        var prowling = id != Pc && _session.IsConcealed(SessionCombatant.Critter(id));
        // ARC-AI-1653 (0x426E80): the goals' unconceal test reads the shown art (animation 5, the crouch), not the flag; the end nodes' standing art reads the flag (0x45EDE0).
        return new(Pc: id == Pc, KnockedDown: id != Pc && status is { IsDead: false, IsUnconscious: false } && ShownAnimation(id) == DyingAnimationRules.FallDown,
            Concealed: id != Pc && ShownAnimation(id) == AiExecutorRules.ConcealedAnimation, Prowling: prowling, Fatigue: status?.Fatigue ?? 0, MaxFatigue: status?.MaxFatigue ?? 0, CannotTurn: !Active(id),
            SpreadOut: id != Pc && _session.QueryCompanion(id).SpreadOut,
            // ARC-COMBAT-5726 (0x45F790): the session keeps the level and reads it again only when the NPC's list or stats changed. The hero's runs are the hero host's.
            Encumbrance: id == Pc ? 0 : _session.QueryNpcEncumbranceLevel(id),
            // ARC-AI-1711 (0x42EDC0, 0x4C60C0 with skill 6): a flagged critter runs only as a prowling master; no sheet reads as untrained.
            ProwlingTraining: prowling ? NpcSkill(id, Skill.Prowling)?.Training ?? SkillTraining.None : SkillTraining.None);
    }

    /// <summary>The step half of the range test (0x425840, ledger R6276-4): no wall on the first step toward the target and no blocked terrain under it (<see cref="AreaRouteSource.RangeStepClear"/>). A door that is the target itself never counts, or no lock could be picked from outside. The overlay is the walker's toward the
    /// target (ledger AP1: the target is made no-block for the test). The flight asks the same as every other goal, so <paramref name="ignoreTarget"/> changes nothing here.</summary>
    public bool FirstStepClear(string id, string toward, bool ignoreTarget) =>
        Tile(id) is { } from && Tile(toward) is { } to && new AreaRouteSource(Steps, _scene.Chart, OccupancyOnce(id, toward), PassagesFor(id), dead: DeadRecord)
            .RangeStepClear(ToChart(from), ToChart(to), _session.Rules.Navigation.RangeTestPassesLockedDoors || _scene.ObjectFacts(toward)?.Type == 1);

    /// <summary>The path of an NPC's walk. The attack's approach never asks for the request's flag 0x10, every other walk does (<see cref="PlansPastCritters"/>).</summary>
    public AiPath? PlanPath(string id, AiPathRequest request) => PlanPath(id, request, touch: true, asksPassing: request?.Kind != AiPathKind.Attack);

    /// <summary>ARC-AI-1313: the light level at a world cell for the dark wander (<see cref="AreaAiScene.CellLight"/>).</summary>
    public int CellLight(CellCoord cell) => _scene.CellLight(cell);

    // A facts question (AttackFacts) plans without touching: a touch can load a sector and run its fold, which a question must not do.
    private AiPath? PlanPath(string id, AiPathRequest request, bool touch, bool asksPassing)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (Tile(id) is not { } from) return null;
        // ARC-DEV-302 (GT149): the path request set-up (0x425BF0) refuses an entangled PC or NPC: no new path, though one it holds is walked on.
        if (Entangled(id)) return null;
        var goal = request.Tile ?? (request.Target is { } target ? Tile(target) : null);
        if (goal is not { } to) return null;
        if (touch) TouchPath(from, to);
        var passes = asksPassing && PlansPastCritters(id, request.Scripted);
        if (request.FacingFirst && OffCentreFacing(id) is { } facing) return PlanFacingFirst(id, request, from, to, facing, passes);
        var path = PlanFrom(id, request, from, to, passes, asksPassing);
        return request.Kind == AiPathKind.Escape && path is not null && _session.Rules.Navigation.OffCentreFlightStepsBack && OffCentreFacing(id) is { } faced ? StepsBack(path, from, faced) : path;
    }

    /// <summary>
    /// ARC-RENDER-5552 (ledger WO11, the original function of <see cref="AiExecutorRules.EscapeDestination"/>): the move away of a critter off its tile's centre under Original. When the first step is not along the facing, the step opposite the facing is put before the path, whose
    /// directions follow from there without the last one; that step is not tested here, a blocked one ends the run at its start. A first step along the facing leaves the plain path in both rule modes (ledger WO12).
    /// </summary>
    private static AiPath StepsBack(AiPath path, CellCoord from, NeighborDirection facing)
    {
        if (path.Steps.IsDefaultOrEmpty || path.Steps[0] == RoutePlanner.Neighbor(from, facing)) return path;
        // The stored path holds at most this many steps, and its length does not count the one put before it.
        var count = Math.Min(path.Steps.Length, AiExecutorRules.SegmentSteps);
        var steps = ImmutableArray.CreateBuilder<CellCoord>(count);
        steps.Add(RoutePlanner.Neighbor(from, (NeighborDirection)(((int)facing + 4) % 8)));
        for (var (i, at) = (0, from); i < count - 1; at = path.Steps[i++]) steps.Add(RoutePlanner.Neighbor(steps[^1], RoutePlanner.Toward(at, path.Steps[i])));
        return path with { Steps = steps.MoveToImmutable() };
    }

    // ARC-RENDER-5384 (ledger WO6): the planner of goals 3, 4 and 68 for a walker off its tile's centre (<see cref="FacingFirstRoute"/>).
    private AiPath? PlanFacingFirst(string id, AiPathRequest request, CellCoord from, CellCoord to, NeighborDirection facing, bool passes)
    {
        // A calm walk is not forced through the window ahead of it, nor one that could take a window into the fire ahead: it is planned from the tile it is on.
        if (KeepsFromWindows(id, request) && RoutePlanner.Neighbor(from, facing) is var first && (WindowBetween(from, first, id) || JumpsWindows(id) && Burns(id, first))) return PlanFrom(id, request, from, to, passes, asksPassing: true);
        AiPath? path = null;
        return FacingFirstRoute.Steps(from, to, facing, ahead => OnMap(ahead) && RouteSource(id, request, passes).Assess(ToChart(from), facing) == RouteStepVerdict.Open,
            ahead => (path = PlanFrom(id, request, ahead, to, passes, asksPassing: true))?.Steps) is { } steps ? path! with { Steps = steps } : null;
    }

    private AreaRouteSource RouteSource(string id, AiPathRequest request, bool passes, WindowPlan windows = default) =>
        new(Steps, _scene.Chart, OccupancyOnce(id, request.Target, windows.RoundWindows), PassagesFor(id), crittersPass: () => passes, dead: DeadRecord, knownTraps: () => KnownTrapCells(id), fires: () => _scene.Shared.Fires(id), refused: windows.RoundFires ? _scene.Shared.Fires(id) : null, light: () => _scene.Shared.WayLight(id));

    private AiPath? PlanFrom(string id, AiPathRequest request, CellCoord from, CellCoord to, bool passes, bool asksPassing)
    {
        // ARC-SCRIPT-4144 (Steamwoven): a walk with no way around the living critters is planned past them, as the original plans it.
        AiPath? Plan(WindowPlan windows, out bool metWindow)
        {
            var path = PlanRoute(id, request, from, to, passes, windows, out metWindow);
            if (path is null && !passes && asksPassing && !windows.RoundCritters && request.Kind is AiPathKind.Near or AiPathKind.ToTile && MayPassWithoutWayAround(id))
            {
                path = PlanRoute(id, request, from, to, passes: true, windows, out var metPast);
                metWindow |= metPast;
            }
            return path;
        }
        var keeps = KeepsFromWindows(id, request);
        var path = Plan(new(RoundWindows: keeps), out var metWindow);
        return keeps && JumpsWindows(id) ? ThroughWindowAfterAll(id, request, to, path, metWindow, windows => Plan(windows, out _)) : path;
    }

    private AiPath? PlanRoute(string id, AiPathRequest request, CellCoord from, CellCoord to, bool passes, WindowPlan windows, out bool metWindow)
    {
        var source = RouteSource(id, request, passes, windows);
        var path = PlanOver(source, id, request, from, to, passes, windows);
        metWindow = source.MetWindow;
        return path;
    }

    private AiPath? PlanOver(AreaRouteSource source, string id, AiPathRequest request, CellCoord from, CellCoord to, bool passes, WindowPlan windows)
    {
        RoutePlan plan;
        switch (request.Kind)
        {
            case AiPathKind.Attack: plan = AttackRoute(id, request.Target, source, from, to); break;
            case AiPathKind.Near when request.Range <= 0:
                // ARC-AI-1309: a walk onto the object's own tile (the pickup goal's approach, range 0): the route to the tile itself, where the approach below ends one step short of it (0x4280D0).
                plan = RoutePlanner.Plan(source, ToChart(from), ToChart(to), WalkLimits(id, request, from, to));
                break;
            case AiPathKind.Near:
                return NearRoute.Plan(source, ToChart(from), ToChart(to), new(request.Range, StepsAside(request.Target), request.NearOccupied, windows.OntoTarget), _session.Rules.Navigation.FollowRunEndsBesideLeader) is { } near
                    ? new([.. near.Select(ToWorld)]) : null;
            case AiPathKind.Escape when request.Straight: return source.Light is not null && _session.Rules.Navigation.HiddenWalkerHasNoStraightLine ? null : Straight(from, to);
            case AiPathKind.ToTile when request.StopsShort: plan = RoutePlanner.PlanApproach(source, ToChart(from), ToChart(to)); break;
            default: plan = RoutePlanner.Plan(source, ToChart(from), ToChart(to), WalkLimits(id, request, from, to)); break;
        }
        // ARC-SCRIPT-4165 (Steamwoven): a script's walk, or a walk to the NPC's own standpoint, beyond the request's reach goes along a corridor; Original plans nothing (ledger DOC4). Wanders and waypoints keep the original's reach.
        if (plan.Outcome != RouteOutcome.Found && request is { Kind: AiPathKind.ToTile, StopsShort: false } && id != Pc && !_session.Rules.Navigation.FarNpcWalkDoesNotStart
            && (request.Scripted || ToOwnStandpoint(id, to)) && FarWalk(source, id, from, to, passes, windows) is { } far) plan = far;
        return plan.Outcome == RouteOutcome.Found ? new([.. plan.Cells.Select(ToWorld)]) : null;
    }

    // The budget of a walk to a tile, a walk onto an object and an escape (ledger R7005-1): it counts from the walker's own tile, and the planners that put a step before the way of a walker off its tile's centre take one from it.
    private RouteLimits? WalkLimits(string id, AiPathRequest request, CellCoord from, CellCoord to)
    {
        if (!_session.Rules.Navigation.NpcLongWayRoundIsNoWay) return null;
        var budget = RouteLimits.WalkBudget(Tile(id) ?? from, to);
        return new RouteLimits().WithBudget((request.FacingFirst || request.Kind == AiPathKind.Escape) && OffCentreFacing(id) is not null ? budget - 1 : budget);
    }

    // What is no critter has its facts; an item lying on the ground has none and stays.
    private bool StepsAside(string? target) => target is not null && (_scene.ObjectFacts(target) is { } facts ? NearRoute.StepsAside(facts.Type) : PickupCell(target) is null);

    /// <summary>ARC-SCRIPT-4165: how long a far walk that found no corridor is not searched again for the same walker, start and target.</summary>
    public const long FarWalkRetryMs = 30_000;

    // ARC-SCRIPT-4165: the far searches that found nothing (not saved: a rebuilt or rebound host asks again), and whether one met a window its walk goes round (AreaRouteSource.MetWindow).
    private readonly Dictionary<(string Id, bool Passes, WindowPlan Windows), (CellCoord From, CellCoord To, IReadOnlySet<CellCoord>? Traps, IReadOnlySet<CellCoord>? Fires, bool Dark, long Until, bool MetWindow)> _noFarWalk = [];
    private IReadOnlySet<CellCoord>? _noFarWalkPieces;

    /// <summary>How many corridor searches the far walk made since the host was built.</summary>
    public int FarWalkSearches { get; private set; }

    private bool ToOwnStandpoint(string id, CellCoord to) =>
        RouteOf(id) is { } route && (Standpoint(id, route, day: true) == new RouteLocation((uint)to.X, (uint)to.Y) || Standpoint(id, route, day: false) == new RouteLocation((uint)to.X, (uint)to.Y));

    private RoutePlan? FarWalk(AreaRouteSource source, string id, CellCoord from, CellCoord to, bool passes, WindowPlan windows)
    {
        // A way round a fire is searched so from nearer too: else the walker would lose it there and turn back into the fire.
        if (!windows.RoundFires && Math.Max(Math.Abs(to.X - from.X), Math.Abs(to.Y - from.Y)) < OriginalPathRequest.DirectLimit) return null;
        // ARC-MAGIC-5460: a wall that came or went changes what a search finds.
        if (Pieces() is var pieces && !ReferenceEquals(pieces, _noFarWalkPieces)) { _noFarWalk.Clear(); _noFarWalkPieces = pieces; }
        // ARC-WORLD-5470: and so may a trap the walker came to know or that is gone, or a fire that began or ended (the search is bounded).
        var (traps, fires, dark) = (source.KnownTraps, source.Fires, source.Light is not null);
        if (_noFarWalk.TryGetValue((id, passes, windows), out var failed) && failed.From == from && failed.To == to && ReferenceEquals(failed.Traps, traps) && ReferenceEquals(failed.Fires, fires) && failed.Dark == dark && _nowMs < failed.Until)
        {
            if (failed.MetWindow) source.NoteWindow();
            return null;
        }
        FarWalkSearches++;
        var plan = RouteCorridor.FarWalk(source, ToChart(from), ToChart(to), nearToo: windows.RoundFires);
        if (plan is null) _noFarWalk[(id, passes, windows)] = (from, to, traps, fires, dark, _nowMs + FarWalkRetryMs, source.MetWindow);
        else _noFarWalk.Remove((id, passes, windows));
        return plan;
    }

    // A flight's escape line: the straight line of neighbour steps toward the tile, every step accepted, no search.
    private static AiPath? Straight(CellCoord from, CellCoord to)
    {
        var cells = new List<CellCoord>();
        var at = from;
        for (var i = 0; i < 100 && at != to; i++)
        {
            at = RoutePlanner.Neighbor(at, RoutePlanner.Toward(at, to));
            cells.Add(at);
        }
        return cells.Count == 0 ? null : new([.. cells]);
    }

    /// <inheritdoc />
    public IAiDoorWorld? Doors => _scene.Shared.DoorWorld();

    /// <inheritdoc />
    public string? ClosedDoorOn(string id, CellCoord next) => ClosedDoorOn(id, next, scripted: false);

    /// <inheritdoc />
    [OriginalFunction(0x440700, OriginalFunctionScope.Partial)]
    public string? ClosedDoorOn(string id, CellCoord next, bool scripted)
    {
        if (Tile(id) is not { } from) return null;
        var passes = PlansPastCritters(id, scripted);
        var door = ClosedDoorBetween(id, from, next, passes);
        // ARC-SCRIPT-4144: asked at every step, so the route question comes last: only for a door that a critter of the map data alone hides.
        if (door is null && !passes && MayPassWithoutWayAround(id) && ClosedDoorBetween(id, from, next, passesCritters: true) is { } past && NoWayAround(id, next)) door = past;
        return door;
    }

    /// <summary>ARC-DEV-209: the closed, idle door the open step from <paramref name="from"/> to the neighbour <paramref name="next"/> uses (its entity), or null: the step is not a
    /// neighbour step, is not open at T0, crosses no door or only doors that are open, or the first shut one has a run (<see cref="AreaDoorHost.FirstShut"/>).</summary>
    public string? ClosedDoorBetween(CellCoord from, CellCoord next) => ClosedDoorBetween(null, from, next, passesCritters: false);

    /// <summary>ARC-AI-4169: <see cref="ClosedDoorBetween(CellCoord, CellCoord)"/> as <paramref name="walker"/> asks the doors: with its live passages, so a locked door it passes is found.</summary>
    public string? ClosedDoorBetween(string walker, CellCoord from, CellCoord next) => ClosedDoorBetween(walker, from, next, passesCritters: false);

    private string? ClosedDoorBetween(string? walker, CellCoord from, CellCoord next, bool passesCritters)
    {
        if (_scene.Shared.DoorWorld() is null) return null;
        if (AiExecutorRules.Distance(from, next) != 1) return null;
        // ARC-AI-4169: with the walker's live passages the step through a door that is locked on the map but opens for this walker names it too.
        var (assessment, chart, direction) = DoorStep(from, next, walker is null ? null : PassagesFor(walker)?.Invoke());
        // ARC-AI-3997: a walker whose plan passes critters finds the door of a step that only a critter of the map data would otherwise close.
        var open = passesCritters
            ? AreaOccupancyRules.ApplyPassingCritters(assessment, chart, direction, MovedRecords()).Disposition == Arcanum.Data.Traversal.CardinalTraversalDisposition.Open
            : assessment.Disposition == Arcanum.Data.Traversal.CardinalTraversalDisposition.Open;
        return open ? _scene.Shared.ShutDoorOf(walker ?? "", assessment) : null;
    }

    private (AreaStepAssessment Step, CellCoord From, NeighborDirection Direction) DoorStep(CellCoord from, CellCoord next, IReadOnlyDictionary<Arcanum.Data.Area.AreaObjectKey, AreaPortalPassage>? passages)
    {
        var source = new AreaRouteSource(Steps, _scene.Chart, MovedRecords);
        var chart = ToChart(from);
        var direction = RoutePlanner.Toward(chart, ToChart(next));
        return (source.Snapshot.Assess(source.Snapshot.Request(source.Chart.ToWorld(chart), source.Chart.ToWorld(ToChart(next)), GridReplay.MapDirection(direction)), passages), chart, direction);
    }

    // The step goes, so its doors are only listed: no lock is asked again (an unlock script would run once more).
    private void OpenRestOnStep(string id, CellCoord from, CellCoord next)
    {
        if (id == Pc || _session.Rules.Navigation.OtherLeafStaysShut || _scene.Shared.DoorWorld() is null || AiExecutorRules.Distance(from, next) != 1) return;
        _scene.Shared.OpenRestOf(id, DoorStep(from, next, null).Step);
    }

    // ARC-COMBAT-5212 (0x427640 node 6, 0x4288A0 node 11, GT229).
    /// <summary>ARC-COMBAT-5212: the step from <paramref name="from"/> to the neighbour <paramref name="next"/> jumps a window piece (a cardinal step over a window wall piece, open at T0: a window's portal that
    /// the open attempt of node 11 does not refuse is part of it; a closed one is opened by <see cref="ClosedDoorBetween(string, CellCoord, CellCoord)"/> first).</summary>
    public bool WindowBetween(CellCoord from, CellCoord next) => WindowBetween(from, next, Pc);

    private bool WindowBetween(CellCoord from, CellCoord next, string walker)
    {
        if (AiExecutorRules.Distance(from, next) != 1) return false;
        var source = new AreaRouteSource(Steps, _scene.Chart, MovedRecords);
        var chart = ToChart(from);
        var direction = RoutePlanner.Toward(chart, ToChart(next));
        var assessment = source.Snapshot.Assess(source.Snapshot.Request(source.Chart.ToWorld(chart), source.Chart.ToWorld(ToChart(next)), GridReplay.MapDirection(direction)), PassagesFor(walker)?.Invoke());
        // Whoever stood on the far tile in the map data is no question here (StepBlocked asks who stands there now): one that walked away or died leaves the step a jump.
        return assessment.WindowJump is not null && AreaOccupancyRules.ApplyPassingCritters(assessment, chart, direction, MovedRecords(AreaOccupancy.None.Pieces)).Disposition == Arcanum.Data.Traversal.CardinalTraversalDisposition.Open;
    }

    public AiStepBlock StepBlocked(string id, CellCoord next, bool flight) => StepBlocked(id, next, flight, lastOfPath: true);

    /// <inheritdoc />
    public AiStepBlock StepBlocked(string id, CellCoord next, bool flight, bool lastOfPath) => StepBlocked(id, next, flight, lastOfPath, scripted: false);

    /// <summary>ARC-AI-3908 (ledger EX20, LR12): the step check of a walk step by its place in the stored path. A living critter on <paramref name="next"/> refuses it, except where the
    /// original's check tests none (a step that is not the path's last, no flight) and the switch <see cref="NavigationRuleProfile.MiddleStepPassesCritters"/> keeps that (Original):
    /// then neither the live critters nor a critter of the map data on the tile holds the step.</summary>
    [OriginalFunction(0x427110, OriginalFunctionScope.Partial)]
    public AiStepBlock StepBlocked(string id, CellCoord next, bool flight, bool lastOfPath, bool scripted)
    {
        if (Tile(id) is not { } from) return AiStepBlock.CannotStart;
        // ARC-DEV-302, ARC-AI-5882 (GT148): the step start refuses a paralysed or stoned mover, which ends its run. In Original it is the last thing asked (ledger R5882-4), so whatever else stops the step answers first.
        var held = Paralysed(id) || Stoned(id);
        if (held && !_session.Rules.Combat.HeldWalkerOpensDoor) return AiStepBlock.Held;
        var untested = !flight && !lastOfPath && PassesMiddleCritters(scripted);
        bool? stranded = null;
        bool Stranded() => stranded ??= !flight && NoWayAround(id, next);
        if (!untested && LivingCritterOn(next, id) && (lastOfPath || !Stranded())) return AiStepBlock.Occupied;
        var chart = ToChart(from);
        if (AiExecutorRules.Distance(from, next) != 1) return AiStepBlock.CannotStart;
        var direction = RoutePlanner.Toward(chart, ToChart(next));
        // ARC-AI-3997: a walker whose plan passes critters has the terrain test pass them too (a corner of a diagonal step; the cell stepped onto is LivingCritterOn's), or a route it plans is refused step by step.
        var passing = untested || PlansPastCritters(id, scripted);
        // ARC-MAGIC-5460 (0x427110): the original tests no object on a step planned already, a piece that came since is walked through (Original); Steamwoven has the walk planned again from here.
        var piece = !flight && PieceOnStep(from, next);
        if (piece && !_session.Rules.Navigation.PlannedStepPassesNewPieces) return AiStepBlock.Replan;
        var jumps = JumpsWindows(id);
        AreaOccupancy Tested() => MovedRecords(piece ? AreaOccupancy.None.Pieces : Pieces()) is var live && jumps ? live : live.WithWindowsBlocked();
        var open = new AreaRouteSource(Steps, _scene.Chart, Tested, PassagesFor(id), crittersPass: () => passing, dead: DeadRecord).Assess(chart, direction) == RouteStepVerdict.Open;
        // ARC-SCRIPT-4144: a stranded walk's terrain test passes the critters of the map data too, as the plan past them does; the route question is asked only where passing them would open the step.
        if (!open && !passing && MayPassWithoutWayAround(id) && new AreaRouteSource(Steps, _scene.Chart, Tested, PassagesFor(id), crittersPass: () => true).Assess(chart, direction) == RouteStepVerdict.Open)
            open = Stranded();
        // The original has no terrain test on a stored step, so what refuses the held walker there is its step start; only a flight tests the tile first (0x427110).
        if (held && !open && !flight) return AiStepBlock.Held;
        // ARC-MAGIC-1189 (TT10): on a step that can start, a trap the walker spots on the next tile blocks it, which ends the walk as a step that cannot start does (EX20);
        // a step that cannot start anyway rolls nothing, as the hero's step gate (asked for an open step only).
        // Ledger R6352-2: a jump looks for no trap in Original.
        if (open && !(_session.Rules.Combat.WindowJumpPassesTraps && WindowBetween(from, next, id)) && TrapSpottedOn(id, next)) return AiStepBlock.CannotStart;
        return open ? held ? AiStepBlock.Held : AiStepBlock.Clear : flight ? AiStepBlock.Occupied : AiStepBlock.CannotStart;
    }

    /// <summary>The step onto <paramref name="next"/>: a map NPC's mover takes the cell at once and slides its body there over the step's
    /// time; ARC-WORLD-115: a companion's own walk is told to step there (<see cref="IAreaAiFollowers.Step"/>), its cell changing as
    /// that walk goes.</summary>
    // ARC-WORLD-115: the step's terrain test with the T0 records the planner moves too (the moved NPCs' and the companions'; the ones
    // the session removed), no live cells (the destination's critter is LivingCritterOn's): a route through a companion's home cell or
    // a walked NPC's origin is then not refused step by step while its planner keeps planning it.
    private AreaOccupancy MovedRecords() => MovedRecords(Pieces());

    private AreaOccupancy MovedRecords(IReadOnlySet<CellCoord> pieces)
    {
        var occupancy = new AreaOccupancy(Movers.Moved.Concat(_followers.Values.Select(n => n.Row.Key))
            .Concat(_scene.Shared.Companions().Select(c => c.Key)), []).WithPieces(pieces);
        return _scene.Shared.Removed() is { Count: > 0 } removed ? occupancy.WithRemoved(removed) : occupancy;
    }

    /// <summary>
    /// ARC-COMBAT-5395 (0x430FC0), <see cref="IAiGoalWorld.CountRunStep"/>: the runner's own combat mode decides (in a round or not) and its critter flags give the period; every NPC and companion alike. The charge is the
    /// session's plain fatigue write, whose knock-out starts the fall and ends the walk.
    /// </summary>
    public int CountRunStep(string id, int count, bool replan)
    {
        if (id == Pc || !replan && _startedStep != id || !InCombatMode(id) || RawBuild(id) is not { } build) return count;
        (count, var charge) = RealTimeCombatRules.RunStep(count, RunChargePeriod(_session, id, Fields(id)?.Critter?.Flags ?? 0, Fields(id)?.Critter?.Flags2 ?? 0));
        if (charge) _session.ChargeCombatRun(_session.Version, build.Target);
        return count;
    }

    // Critter flags 0x80000000 (fatigue-limiting) and flags2 0x8 (fatigue-draining).
    private const uint FatigueLimitingCritter = 0x8000_0000, FatigueDrainingCritter2 = 0x8;

    /// <summary>ARC-COMBAT-5395 (0x430FC0): the run steps per fatigue damage of <paramref name="id"/>, its critter flags as the session left them over its data's (the hero's data is not held: none).</summary>
    internal static int RunChargePeriod(GameSessionOwner session, string id, uint dataFlags, uint dataFlags2)
    {
        var written = session.QueryObjectFlags(id);
        return RealTimeCombatRules.RunChargePeriod((unchecked((uint)written.Critter(unchecked((int)dataFlags))) & FatigueLimitingCritter) != 0,
            (unchecked((uint)written.Critter2(unchecked((int)dataFlags2))) & FatigueDrainingCritter2) != 0);
    }

    // The walker whose step <see cref="BeginStep"/> just began (null: none began).
    private string? _startedStep;

    /// <summary>
    /// ARC-AI-1315 (VA4, VAG4): the critters on the object's tile for the tile-sharer finder and the step apart (0x436720, 0x4364D0): the hero, the shown map's NPCs and the
    /// companions on it, dead ones included (<see cref="CrittersOn"/>), each with its life, its busy-run test (<see cref="GoalRunTable.BusyRun"/>) and a stand-in for the handle
    /// order: the original compares run-time pool handles (OM1), so the order of this list (the hero, the map's NPCs in the scene's order, then the companions) stands for it.
    /// A critter that holds its fidget run (goal 2, not carried) is busy by it (ARC-COMBAT-4061).
    /// </summary>
    public IReadOnlyList<AiTileCritter> TileCritters(string id)
    {
        if (Tile(id) is not { } cell) return [];
        var goals = _session.QueryGoals();
        var order = 0L;
        return CrittersOn(cell).Select(c => Sharer(c, goals, order++)).ToList();
    }

    private AiTileCritter Sharer(string id, GoalRunTable goals, long order) => new(id, id == Pc, !DeadCritter(id), goals.BusyRun(id) is not null, order);

    // ARC-AI-3976: the auto-animate bit (critter flags 2, 0x2) as the session left it (an elemental body writes it) over the data's; the hero's data holds none here.
    public bool AutoAnimates(string id) => AutoAnimates(id, unchecked((int)(Fields(id)?.Critter?.Flags2 ?? 0)));

    private bool AutoAnimates(string id, int data) => (unchecked((uint)_session.QueryObjectFlags(id).Critter2(data)) & AutoAnimates2) != 0;

    /// <summary>
    /// ARC-AI-1315: the please-move starter's start (0x4363E0 after its choice, gate and busy test): goal 68 on <paramref name="mover"/> with <paramref name="awayFrom"/> stored,
    /// through the table's generic start (the interrupt at the goal's own priority, the first step 5 ms later).
    /// </summary>
    public bool StartPleaseMove(string mover, string awayFrom)
    {
        var run = new GoalRun(mover, default, new GoalFrame(GoalType.PleaseMove, awayFrom));
        return Started(mover, RunOf(mover), new AiPerformResult(AiPerformKind.PleaseMove, run) { Started = true });
    }

    /// <summary>
    /// ARC-UI-2085 (the order handler's move order): the please-move starter asked with the hero first and the follower <paramref name="follower"/> second
    /// (<see cref="AiTileSharerRules.PleaseMove"/>: the follower, not a player character, moves away from the hero when the start gate with cost 0 passes and it is not busy). True when
    /// goal 68 started, which decides the order's line (the acknowledgement; else the refusal). False for a follower this host does not run.
    /// </summary>
    public bool AskToMove(string follower)
    {
        ArgumentNullException.ThrowIfNull(follower);
        if (!_followers.ContainsKey(follower) || follower == Pc) return false;
        var goals = _session.QueryGoals();
        return AiTileSharerRules.PleaseMove(this, Sharer(Pc, goals, 0), Sharer(follower, goals, 1));
    }

    /// <summary>
    /// ARC-SCRIPT-1135 (CF4): the dialog <c>so</c> action's goal start (0x436960 right after the flag, ledger OL8/CF4): the spread-out goal (69) on the follower <paramref name="npc"/> toward the hero, through the
    /// executor's starter (gate with cost 0) and the table's own start (level 3; the equal-run test is the starter's, ARC-SCRIPT-1423). The answer of the starter is never seen by the action. False: not a follower this host runs, one the hero
    /// does not lead (no leader: the original's null-leader case is not followed), or a start the gate or the table refused (the text is in the NPC's trace).
    /// </summary>
    public bool StartSpreadOut(string npc)
    {
        ArgumentNullException.ThrowIfNull(npc);
        // ARC-SCRIPT-1423: a map NPC the hero led after the host was built (join then spread out in one talk) is still in the host's own NPCs until the next regroup; it is led now, so it gets the goal.
        if (!(_followers.ContainsKey(npc) || _npcs.ContainsKey(npc)) || !_session.QueryCompanion(npc).LedByPc) return false;
        return Started(npc, RunOf(npc), AiExecutorRules.StartSpreadOut(this, npc, Pc));
    }

    // ARC-SCRIPT-2860 (UL3): the live passages as the walker walker asks them (its unlock-script runs name it).
    private Func<IReadOnlyDictionary<Arcanum.Data.Area.AreaObjectKey, AreaPortalPassage>?> PassagesFor(string walker)
    {
        var of = _scene.Shared.PassagesOf;
        return () => of(walker);
    }

    /// <summary>
    /// ARC-AI-1315: the blocked-step test of goal 68's tile choice (0x425760): the step from the object's tile to the neighbouring <paramref name="next"/> is clear when no living
    /// critter stands on it and the terrain, walls and objects let the step through (the route source's verdict, with the moved records and the other movers' cells as the planner
    /// sees them). No trap check and no random wait, which the walker's own step test (<see cref="StepBlocked"/>) adds.
    /// </summary>
    public bool StepClear(string id, CellCoord next)
    {
        if (Tile(id) is not { } from || AiExecutorRules.Distance(from, next) != 1) return false;
        if (LivingCritterOn(next, id)) return false;
        var chart = ToChart(from);
        var direction = RoutePlanner.Toward(chart, ToChart(next));
        return new AreaRouteSource(Steps, _scene.Chart, OccupancyOnce(id, null), PassagesFor(id), dead: DeadRecord).Assess(chart, direction) == RouteStepVerdict.Open;
    }

    /// <summary>The critters of the square of half-size <paramref name="halfSize"/> around the object, in the map's scan order.</summary>
    [OriginalFunction(0x4AE4E0, OriginalFunctionScope.Partial)]
    public IReadOnlyList<string> Square(string npc, int halfSize) => Tile(npc) is { } center ? SquareAt(center, halfSize) : [];

    /// <summary>The critters of the square of half-size <paramref name="halfSize"/> around a tile, in the map's scan order (the hero included), as the original's list 0x440B40 has them (<see cref="Listed"/>):
    /// a dead one is in it and one of a sector that is not loaded, one destroyed or switched off is not.</summary>
    public IReadOnlyList<string> SquareAt(CellCoord center, int halfSize)
    {
        bool Inside(CellCoord cell) => Math.Abs((long)cell.X - center.X) <= halfSize && Math.Abs((long)cell.Y - center.Y) <= halfSize;
        var critters = new List<AreaScanCritter>();
        if (Tile(Pc) is { } hero && Inside(hero) && Listed(Pc)) critters.Add(new(SessionCombatant.Hero, hero, 0, null));
        foreach (var other in _scene.Npcs.Concat(_followers.Values))
            if (Tile(other.Entity) is { } cell && Inside(cell) && !Unresolved(other.Entity) && Listed(other.Entity)) critters.Add(new(SessionCombatant.Critter(other.Entity), cell, 0, other.Row.Key));
        return AreaCombatScan.Order(critters).Select(c => Id(c.Combatant)).ToArray();
    }

    private bool Walks(string id) => _npcs.ContainsKey(id) || _followers.ContainsKey(id);

    // ARC-SCRIPT-4225: the one lookup of the entry points a script, a route step or the hero asks for an NPC by id. The original has one kind of NPC object, so a companion body is looked up like a map NPC
    // (one whose record no reachable map gives stays out, as in the rules).
    private bool Runs(string id) => Walks(id) && !Unresolved(id);

    // ARC-SCRIPT-4225: why this host may not move the NPC on its own, or null. Only a body the hero leads is the party's drive's; one it no longer leads (disbanded) is any NPC.
    private string? MoveRefusal(string id) => !Runs(id) ? "not an NPC of this host"
        : _followers.ContainsKey(id) && PcLeader(id) is not null ? "a follower walks by the party's drive" : null;

    // ARC-SCRIPT-4225: every NPC the host runs, each once: the map's own rows and the companion bodies.
    private IEnumerable<string> Bodies => _npcs.Keys.Concat(_followers.Keys.Where(id => !_npcs.ContainsKey(id) && !Unresolved(id)));

    /// <summary>ARC-AI-4169 (ledger LV4): whether the NPC's open attempt on the portal, from the tile it stands on, counts as leaving a building.</summary>
    public bool LeavingThrough(string npc, Arcanum.Data.Area.AreaObjectKey portal)
    {
        if (Tile(npc) is not { } tile) return false;
        var chart = _scene.Chart ?? AreaChart.Exterior;
        return Steps.LeavesThroughPortal(portal, chart.ToWorld(ToChart(tile)));
    }
}
