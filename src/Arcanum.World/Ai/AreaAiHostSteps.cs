// smoke zones: as src/Arcanum.World/Ai/AreaAiHost.cs
using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Clock;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;

namespace Arcanum.World;

// One step of a walk: what holds or passes it, and its start.
public sealed partial class AreaAiHost
{
    /// <summary>ARC-DEV-124: the steps a run began while a round ran and the round's actor was another participant (a diagnostic: the executor pays a step with the
    /// round's action points, so a step off its turn is a defect; the ai-turn-based smoke requires none).</summary>
    public int OffTurnSteps { get; private set; }

    // ARC-MAGIC-5460: the created pieces' cells on this host's chart (the same set while the scene gives the same one).
    private (IReadOnlySet<CellCoord> World, AreaChart Chart, IReadOnlySet<CellCoord> Cells)? _pieces;

    private IReadOnlySet<CellCoord> Pieces()
    {
        if (_scene.Shared.Pieces() is not { Count: > 0 } world) return AreaOccupancy.None.Pieces;
        if (_pieces is { } known && ReferenceEquals(known.World, world) && known.Chart == _scene.Chart) return known.Cells;
        var cells = world.Select(ToChart).ToHashSet();
        _pieces = (world, _scene.Chart, cells);
        return cells;
    }

    // ARC-WORLD-5470 (0x4BBFE0): the trap cells the walker's plans go round: the PC's side's for the hero and an NPC with a PC at the top of its chain, else a free NPC's.
    private IReadOnlySet<CellCoord>? KnownTrapCells(string id) => _scene.Shared.KnownTraps().For(id == Pc || PcLeader(id) == Pc);

    // ARC-MAGIC-5460 (0x427110, ledger CPB2): a piece on a step the walk planned before the piece came. A flight tests every step in both modes.
    private bool PieceOnStep(CellCoord from, CellCoord next) =>
        Pieces() is { Count: > 0 } pieces && AiExecutorRules.Distance(from, next) == 1 && AreaOccupancyRules.PieceHolds(pieces, ToChart(from), RoutePlanner.Toward(ToChart(from), ToChart(next)));

    // ARC-SCRIPT-4159: a script's walk takes the original's side of both NPC walk switches (owner decision 2026-12-05).
    private bool PassesMiddleCritters(bool scripted) => scripted || _session.Rules.Navigation.MiddleStepPassesCritters;

    // ARC-AI-3997 (0x425BF0, 0x4B3D50; ledger LR14): the mover's own combat mode decides, not the hero's and not a round; the switch NpcPlanPassesCritters keeps it (Original).
    [OriginalFunction(0x425BF0, OriginalFunctionScope.Partial)]
    private bool PlansPastCritters(string id, bool scripted) =>
        id != Pc && (scripted || _session.Rules.Navigation.NpcPlanPassesCritters) && !_session.QueryCombatMode(SessionCombatant.Critter(id));

    // ARC-SCRIPT-4144: the Steamwoven NPC that plans around living critters out of combat mode; the PC, a follower (its steps are the group's walk) and a mover in combat mode never fall back.
    private bool MayPassWithoutWayAround(string id) =>
        id != Pc && !_followers.ContainsKey(id) && !_session.Rules.Navigation.NpcPlanPassesCritters && !_session.QueryCombatMode(SessionCombatant.Critter(id));

    // ARC-SCRIPT-4144 (Steamwoven): true when the walk of the NPC whose stored path holds the step onto <paramref name="next"/> has no route to that path's end around the living critters: it was planned past them
    // (PlanPath's fall back) and its steps pass them. Asked only for a step something holds, and nothing is kept: a way that opens makes the next held step wait and plan around again.
    private bool NoWayAround(string id, CellCoord next)
    {
        if (!MayPassWithoutWayAround(id) || Tile(id) is not { } from) return false;
        foreach (var run in RunsOf(id))
        {
            var path = run.Top.Path;
            if (path.IsDefaultOrEmpty || !path.Contains(next)) continue;
            var end = path[^1];
            var request = new AiPathRequest(AiPathKind.ToTile, null, end, 0, false, false);
            // A path planned through a window is asked for a way through one too: with the windows barred none would ever be found.
            var ahead = path.IndexOf(next);
            var window = WindowBetween(from, next, id) || Enumerable.Range(ahead + 1, path.Length - ahead - 1).Any(i => WindowBetween(path[i - 1], path[i], id));
            var keeps = KeepsFromWindows(id, request);
            var plan = new WindowPlan(RoundWindows: !window && keeps);
            if (PlanRoute(id, request, from, end, passes: false, plan, out _) is not { } around) return true;
            // And a path without fire for one without fire: the way through the fire it was planned round is no way.
            return keeps && JumpsWindows(id) && around.Steps.Any(cell => Burns(id, cell)) && !path.Skip(ahead).Any(cell => Burns(id, cell))
                && PlanRoute(id, request, from, end, passes: false, plan with { RoundFires = true }, out _) is null;
        }
        return false;
    }

    // A dead map NPC's record does not refuse a goal a passing plan walks to (DC2), nor, ARC-WORLD-4594, any planned or tested step.
    // ARC-WORLD-4594: asked for every critter record a step's evidence blocks on, inside the planner's search, so the record's entity comes from a map
    // built once per NPC list (not a scan of it) and the dead test is MoverDead's (a missing life is alive).
    private bool DeadRecord(Arcanum.Data.Area.AreaObjectKey key) => RecordEntities().TryGetValue(key, out var entity) && MoverDead(entity);

    private (IReadOnlyList<AreaAiNpc> Npcs, int Count, Dictionary<Arcanum.Data.Area.AreaObjectKey, string> Map)? _recordEntities;

    private Dictionary<Arcanum.Data.Area.AreaObjectKey, string> RecordEntities()
    {
        var npcs = _scene.Npcs;
        if (_recordEntities is { } known && ReferenceEquals(known.Npcs, npcs) && known.Count == npcs.Count) return known.Map;
        var map = new Dictionary<Arcanum.Data.Area.AreaObjectKey, string>();
        foreach (var npc in npcs) map.TryAdd(npc.Row.Key, npc.Entity);
        _recordEntities = (npcs, npcs.Count, map);
        return map;
    }

    public int BeginStep(string id, CellCoord next, bool running) => BeginStep(id, next, running, passesCritters: false);

    /// <inheritdoc />
    public int BeginCritterUntestedStep(string id, CellCoord next, bool running) => BeginCritterUntestedStep(id, next, running, scripted: false);

    /// <inheritdoc />
    public int BeginCritterUntestedStep(string id, CellCoord next, bool running, bool scripted) => BeginStep(id, next, running, PassesMiddleCritters(scripted));

    private int BeginStep(string id, CellCoord next, bool running, bool passesCritters)
    {
        _startedStep = null;
        if (!TryNpc(id, out var npc) || Tile(id) is not { } from) return 1;
        if (InRound && RoundActor != id) OffTurnSteps++;
        // ARC-RENDER-2539 (0x42EDC0): a flagged critter below prowling expert steps the stealth walk, a run wanted ignored (the goals' RunPermitted already refuses it).
        var sneaking = id != Pc && _session.IsConcealed(SessionCombatant.Critter(id)) && AiExecutorRules.Sneaks(Mover(id));
        if (sneaking) running = false;
        var gait = running ? MovementGait.Run : sneaking ? MovementGait.Sneak : MovementGait.Walk;
        var direction = AreaCombatHost.Facing(from, next) ?? NeighborDirection.XPlus;
        // ARC-WORLD-5458: a follower's own grid asks the same pace when it admits the step.
        // ARC-WORLD-5468: and the same body's timing (the group's TimingOf).
        var timing = (_scene.Shared.Timing is null ? null : _scene.Shared.BodyTiming(id, npc.Row) ?? _scene.Shared.Timing)?.Paced(Build(id) is { } build ? WalkPaces.Npc(_session, build) : GaitPace.Base);
        var duration = timing?.For(gait, direction) ?? DiagnosticGridSession.LiveDuration;
        // A window is jumped in the vault's own time, whatever the gait.
        var jumps = timing is { Vault: not null, VaultEntry: not null } && WindowBetween(from, next, id);
        if (jumps) { duration = timing!.Vault!.Value; if (!_followers.ContainsKey(id)) _jumpers.Add(id); }
        var ms = (int)Int128.Clamp(duration.Value.Numerator * 1000 / duration.Value.Denominator, 1, 10_000);
        // ARC-MAGIC-5460: a follower's step StepBlocked let onto a new piece (Original) is given to its walk as it is, since a goal it plans itself onto a piece is refused.
        if (_followers.ContainsKey(id)) { if (_scene.Shared.Followers!.Step(id, next, running, sneaking, passesCritters || PieceOnStep(from, next))) _startedStep = id; else Trace(id).Step = $"walk refused the step to {next.X},{next.Y}"; }
        else { ms = Movers.Step(id, npc.Row.Key, npc.Origin, next, _nowMs, ms, running, sneaking: sneaking, mapOffset: npc.MapOffset, frameMs: jumps ? timing!.VaultFrameMs : timing?.FrameMs(gait) ?? 0,
            shiftMs: jumps ? (int)(timing!.VaultEntry!.Value.Value.Numerator * 1000 / timing.VaultEntry.Value.Value.Denominator) : null); RecordPlace(id); NoteEntered(id, next); _startedStep = id; }
        if (_startedStep == id) { NoteArrival(id, next, walked: !WindowBetween(from, next, id)); OpenRestOnStep(id, from, next); }
        // The step's own animation replaces the crouch (0x42E9B0; ledger R6340-1): a follow goal walks without an unconceal, and the walk's end node crouches a flagged critter again.
        if (_startedStep == id && ShownAnimation(id) == AiExecutorRules.ConcealedAnimation) ShowArt(id, 0, 0);
        _notices.Add(new(AreaAiNoticeKind.Step, id, null));
        return ms;
    }

    /// <summary>
    /// A companion's walk run comes to the centre of its tile only with the body: 0 when the run may go on from there, else the milliseconds it waits. The frame steps the goals before it drives the companions, so the body is walked to the
    /// end of its step here (<see cref="IAreaAiFollowers.EndStep"/>); it may slip there, which ends the run.
    /// </summary>
    private long BodyBehind(GoalRun run, FrameClocks clocks)
    {
        if (!_followers.ContainsKey(run.Owner) || run.Top is not { Goal: GoalType.AttemptMove or GoalType.MeleeApproach or GoalType.RangedApproach, PathIndex: > 0 } || _scene.Shared.Followers is not { } bodies) return 0;
        // What its step still takes past now (it was given while another step was under way) is waited for.
        if (BodyLate(bodies, run.Owner, clocks.WorldMs) is > 0 and var late) return late;
        if (bodies.EndStep(run.Owner)) return 0;
        return Math.Max(bodies.StepRest(run.Owner), NextFrameDelay(clocks));
    }

    // The milliseconds past now that the body's step under way still takes: the body stands at the time of the frame before the last one.
    private long BodyLate(IAreaAiFollowers bodies, string id, long worldMs) =>
        bodies.StepRest(id) - _frameLengthMs - (_lastFrameMs >= 0 ? Math.Max(worldMs - _lastFrameMs, 0) : 0);

    /// <inheritdoc />
    /// <remarks>Only a companion's body may be behind (ledger R7009-1). One already on its way to <paramref name="next"/> has begun that step, and the walk of a turn at once moves it from wherever it is.</remarks>
    public int? FirstStepWait(string id, CellCoord next)
    {
        if (!_followers.ContainsKey(id) || _scene.Shared.Followers is not { } bodies || bodies.StepEnd(id) is not { } end || end == next || FastWalk(id) && !WindowOn(id, next)) return 0;
        // The walk that began the step is over: the body takes no further step of it while this one waits.
        bodies.EndWalk(id);
        if (BodyLate(bodies, id, _nowMs) is > 0 and var late) return (int)Math.Min(late, int.MaxValue);
        if (!bodies.EndStep(id)) return 1;
        return _ending is { } run && Ended(run) ? null : 0;
    }
}
