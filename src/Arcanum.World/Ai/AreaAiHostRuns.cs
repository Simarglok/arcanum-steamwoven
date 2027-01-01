// smoke zones: as src/Arcanum.World/Ai/AreaAiHost.cs
using System.Collections.Immutable;
using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Clock;
using Arcanum.Simulation.Goals;

namespace Arcanum.World;

// The goal runs of the NPCs: starting, stepping by the frame, interrupting and ending them, and the perform stage that starts them.
public sealed partial class AreaAiHost
{
    /// <summary>The NPC's main run now (<see cref="GoalRunTable.MainRunOf"/>), or null: an overlay in a lower slot, a spell's eye candy or a spread out (69), does not hide the attack, cast or walk beside it
    /// (GS4's first-run shadowing is the table's).</summary>
    public GoalRun? RunOf(string npc) => _session.QueryGoals().MainRunOf(npc);

    /// <summary>ARC-DEV-136 (MIG13 S5b, GT3): every run of the NPC in the session's table, in slot order: the runs the executor's equal-goal and alias tests read (the original's 0x44E710 walks every run;
    /// the host starts no overlay yet, so this is the one run it makes).</summary>
    public IReadOnlyList<GoalRun> RunsOf(string npc) => _session.QueryGoals().RunsOf(npc);

    // The runs of the table that are not done (a run marked done during its own step is ending).
    private IEnumerable<GoalRun> LiveRuns() => _session.QueryGoals().Runs.Where(r => !r.Done);

    // The owners of the live runs, in slot order, each once.
    // ARC-DEV-138 (MIG13 S7): a door's run (70, 71, 72) is the door host's, not an NPC's: a follower joining or a map's AI turned off retires the NPCs' runs and leaves the doors' alone.
    // ARC-DEV-146 (MIG13 S10b): nor are the hero's runs (its walk is the hero host's): turning the AI off leaves the hero walking.
    private string[] RunOwners() => [.. LiveRuns().Where(r => r.Owner != Pc && !AiExecutorRules.IsObjectRunGoal(r.Bottom.Goal)).Select(r => r.Owner).Distinct(StringComparer.Ordinal)];

    /// <summary>ARC-DEV-138 (MIG13 S7): where the end nodes of a door's run go when this host drains one the session ended by itself (a map's close): the door host's. The doors are not this host's
    /// (they run with the AI off too), but the session's ends are drained by one consumer.</summary>
    public Action<GoalRunEnd>? DoorEnds { get; set; }

    /// <summary>ARC-DEV-139 (MIG13 S8): where the end nodes of a spell missile's run go when this host drains one the session ended by itself (an interrupt, a map's close): the missile host's. A missile is a created
    /// object that owns its run (GT52), not an NPC's, and its host runs with the AI off too.</summary>
    public Action<GoalRunEnd>? MissileEnds { get; set; }

    /// <summary>ARC-DEV-140 (MIG13 S8b): where the end nodes of a projectile's run go when this host drains one the session ended by itself (a map's close): the projectile host's. A projectile is a created object that owns its
    /// run (GT55), not an NPC's, and its host runs with the AI off too.</summary>
    public Action<GoalRunEnd>? ProjectileEnds { get; set; }

    /// <summary>ARC-DEV-141 (MIG13 S8c): where the end of a knockback's run goes when this host drains one the session ended by itself (an interrupt, a map's close): the knockback host's. The run is the pushed NPC's own,
    /// but its goals have no end nodes (GT60) and its host steps it.</summary>
    public Action<GoalRunEnd>? KnockbackEnds { get; set; }

    /// <summary>ARC-DEV-146 (MIG13 S10b): where the end nodes of the hero's walk or turn run go when this host drains one the session ended by itself (a round's start sweep, a map's close): the hero host's, which stops the route.
    /// The hero's runs are not this host's; the session's ends are drained by one consumer.</summary>
    public Action<GoalRunEnd>? HeroEnds { get; set; }

    /// <summary>ARC-DEV-141: the end nodes of a run the table ended from outside (a start's interrupt, a sweep) that a host other than this one caused, run as this host's own ends are.</summary>
    public void RunEndNodes(GoalRunEnd end) => EndNodes(end);

    /// <summary>
    /// ARC-DEV-302 (GT146, GT147, 0x44E4D0 with the author −1): an ObjFlag component set entangled or paralysed on <paramref name="npc"/>: its runs whose bottom goal is 3 (the walk) or whose
    /// current goal is 61 (the melee approach) are interrupted at level 6, each with its end nodes. No goal starts and no turn ends. Answers how many runs ended (0 for an NPC this host does not run).
    /// </summary>
    public int InterruptForHold(string npc)
    {
        ArgumentNullException.ThrowIfNull(npc);
        if (!_npcs.ContainsKey(npc) && !_followers.ContainsKey(npc)) return 0;
        var ended = 0;
        foreach (var run in HoldInterrupt.Runs(_session.QueryGoals(), npc))
        {
            var change = _session.InterruptGoal(run.Handle, GoalInterruptRules.MaxLevel);
            EndNodes(change.Steps);
            if (change.Succeeded) ended++;
        }
        if (ended > 0) BreakJump(npc);
        return ended;
    }

    /// <summary>ARC-DEV-138: the world tiles of the living NPCs and companions this host runs (the hero's is the viewer's), for a door's pending close: a critter on the door's own tile keeps it open.</summary>
    public IEnumerable<CellCoord> LiveCritterTiles()
    {
        foreach (var id in _npcs.Keys.Concat(_followers.Keys).ToArray())
            if (!Gone(id) && !DeadCritter(id) && Tile(id) is { } tile) yield return tile;
    }

    /// <summary>What the overlay shows of an NPC: its last pass, perform, run step and reason.</summary>
    public AreaAiTrace? TraceOf(string npc) => _traces.GetValueOrDefault(npc);

    /// <summary>ARC-DEV-124: the world milliseconds of the last frame or goal step (<see cref="Frame"/>, <see cref="StepGoal"/>), the clock the movers' steps and the attack
    /// plays are timed on; the viewer reads it to draw them, so a pause that stops the frames stops their drawing too.</summary>
    public long NowMs => _nowMs;

    /// <summary>The goal steps the host took since the last call (the frame participant's count), and clears it.</summary>
    public int TakeSteps() { var steps = _steps; _steps = 0; return steps; }

    /// <summary>
    /// ARC-DEV-134 (MIG13 S4): the host's part of a frame, once per frame after the frame step's passes and goal steps (<see cref="AreaAiFrameParticipant"/>, not while
    /// paused): the movers' moves that ended by <paramref name="nowMs"/> settle, the companions' leaves are seen and the round is observed after the last step (a step that
    /// began a round or passed the subturn on interrupts runs as the original's round start and turn set do). The runs no longer step here: each is a session run
    /// whose <c>goal.step</c> fires at its deadline on the animation clock and is stepped by <see cref="StepGoal"/>.
    /// </summary>
    public void Frame(long nowMs)
    {
        if (_lastFrameMs >= 0 && nowMs > _lastFrameMs) _frameLengthMs = Math.Clamp(nowMs - _lastFrameMs, 1, 250);
        _lastFrameMs = Math.Max(_lastFrameMs, nowMs);
        _steppedThisFrame.Clear();
        _nowMs = Math.Max(_nowMs, nowMs);
        ClaimSessionEnds();
        DrainFleeInterrupts();
        BreakHeldJumps();
        SettleMovers();
        ObserveLeaves();
        RestartFollowerTicks();
        LookForFoes();
        ObserveRound();
        GoalStepClosed();
        ObserveHeroMode();
        ObserveInserts();
        RestoreCastClips();
    }

    // ARC-RENDER-5144: whether the NPC's walk goes on past the cell it stands on (asked only for one that carries a pixel offset): a live run whose path holds that cell before its end.
    // Every frame is asked: a door the walk meets pushes a goal without a path over it, and the walk goes on after it.
    private bool WalksOn(AreaAiMover mover)
    {
        foreach (var run in RunsOf(mover.Entity))
            if (!run.Done)
                foreach (var frame in run.Frames)
                    if (frame.Path is { IsDefaultOrEmpty: false } path && path[^1] != mover.Cell && path.Contains(mover.Cell)) return true;
        return false;
    }

    // ARC-DEV-134: the runs the session ended by itself (a map's close, a departure, a lost step, a refused step close: GameSessionOwner.DrainGoalEnds) are run
    // through the host's end nodes, as the former host's own drop of them did (ARC-WORLD-102: no NPC's magic run outlives its goal). The hero's runs are not the host's.
    private void ClaimSessionEnds()
    {
        foreach (var end in _session.DrainGoalEnds()) EndNodes(end);
    }

    // ARC-DEV-135 (MIG13 S5, GS24): the end nodes of every run the table ended from outside the stepper (a start's interrupts, an interrupt, a sweep, a kill, the session's own ends),
    // top down. No subturn hook, no idle restart and no AP charge follow them: those are the stepper's own end (StepHooks). A run only marked done, the one being stepped, runs
    // them at once as well (its step's close frees it); a reset's end runs none (GS16). The hero's runs are not the host's.
    private void EndNodes(IEnumerable<GoalInterruptStep> steps)
    {
        foreach (var step in steps)
        {
            if (step.Ended is { } end) EndNodes(end);
            else if (step.Outcome == GoalInterruptOutcome.MarkedDone && _session.QueryGoals().TryGet(step.Handle, out var marked) && marked.Owner != Pc && !AiExecutorRules.IsObjectRunGoal(marked.Bottom.Goal)) EndDroppedRun(marked);
        }
    }

    private void EndNodes(GoalRunEnd end)
    {
        if (AiExecutorRules.IsDoorRunGoal(end.Run.Bottom.Goal)) { DoorEnds?.Invoke(end); return; }
        if (AiExecutorRules.IsMissileRunGoal(end.Run.Bottom.Goal)) { MissileEnds?.Invoke(end); return; }
        if (AiExecutorRules.IsProjectileRunGoal(end.Run.Bottom.Goal)) { ProjectileEnds?.Invoke(end); return; }
        if (AiExecutorRules.IsKnockbackRunGoal(end.Run.Bottom.Goal)) { KnockbackEnds?.Invoke(end); return; }
        // ARC-DEV-142: a scenery's loop has no modelled end node (the ambient sound is not played), and its owner is no NPC. ARC-DEV-143: nor has an overlay (an eye candy or the hover), whose owner is any object.
        if (AiExecutorRules.IsSceneryRunGoal(end.Run.Bottom.Goal) || AiExecutorRules.IsOverlayRunGoal(end.Run.Bottom.Goal)) return;
        // ARC-DEV-146: the hero's walk (goal 3 or 4 of the owner pc) and turn (53) have the hero host's end nodes (the route stops, the facing snaps); the hero has no other run on the table yet.
        if (end.Run.Owner == Pc) { if (AreaHeroRunsHost.IsHeroRun(end.Run)) HeroEnds?.Invoke(end); return; }
        if (end.Kind != GoalEndKind.Reset) EndDroppedRun(end.Run, end.Kind == GoalEndKind.Killed);
        // ARC-COMBAT-3979: a reset runs no end node; the frame a cut fidget showed is not left standing.
        else if (end.Run.Bottom.Goal == GoalType.Fidget && _arts.TryGetValue(end.Run.Owner, out var cut) && cut.Animation == TimedFidgetRules.StandAnimation && _arts.Remove(end.Run.Owner)) ArtRevision++;
    }

    /// <summary>
    /// ARC-DEV-134 (MIG13 S4, goal-table.md §3.2): one step of a session run whose <c>goal.step</c> came due (<see cref="IGoalStepHost"/>), at the clocks of its deadline.
    /// Before it the movers settle, the leaves are seen and the round is observed (a step that began a round or passed the subturn interrupts runs, this one too: then it
    /// ends without stepping, its end nodes run by the interrupt). A run of a map NPC whose sector the session's cache has evicted waits a frame (the NPC is not alive there,
    /// RL16) and goes on when the sector loads; a map without a cache holds none back (ARC-DEV-119). A run steps at most once a frame (the former pump's cadence: a
    /// delay shorter than the frame, 0 among them, is the next frame), so one that comes due again within its frame waits for the next. Otherwise the world runtime's stepper steps it
    /// (<see cref="GoalStepper.Step"/>) over this host's node ports and end hooks, and its answer goes back to the session: the next frame delay in real milliseconds
    /// (the session queues it ×8 on the animation clock from now, TL40), or the end.
    /// </summary>
    public SessionGoalStepAnswer StepGoal(GoalRun run, FrameClocks clocks)
    {
        ArgumentNullException.ThrowIfNull(run);
        _nowMs = Math.Max(_nowMs, clocks.WorldMs);
        ClaimSessionEnds();
        SettleMovers();
        ObserveLeaves();
        ObserveRound();
        if (Ended(run.Handle)) return SessionGoalStepAnswer.End;
        if (!_followers.ContainsKey(run.Owner) && !SectorLoaded(run.Owner)) return SessionGoalStepAnswer.After(NextFrameDelay(clocks));
        // Stepped in this frame already: it waits for the next one. The guard holds only while the host's frame runs (its participant is bound, as in the viewer).
        if (_lastFrameMs >= 0 && _steppedThisFrame.Contains(run.Handle)) return SessionGoalStepAnswer.After(NextFrameDelay(clocks));
        if (BodyBehind(run, clocks) is > 0 and var behind) return SessionGoalStepAnswer.After(behind);
        if (Ended(run.Handle)) return SessionGoalStepAnswer.End;
        _steppedThisFrame.Add(run.Handle);
        var npc = run.Owner;
        GoalStepperResult stepped;
        _ending = run.Handle;
        var outermost = _stepping.Add(npc);
        var owed = false;
        try { stepped = GoalStepper.Step(run, this, _session.AiRolls, _session.Rules.Combat, new StepHooks(this), TraceOf(npc)?.Reason ?? AiExecutorReason.None); }
        finally { _ending = null; if (outermost) { _stepping.Remove(npc); owed = _pendingSelfPass == npc; if (owed) _pendingSelfPass = null; } }
        // ARC-COMBAT-4970: the pass a critical miss owes the stepping NPC itself runs now that its step is over (the recursion guard would swallow it inside); the slot is emptied even when the step threw, and Struck itself ends for an NPC that died or left.
        if (owed) Struck(npc);
        _steps++;
        var step = stepped.Step;
        Trace(npc).Step = step is null ? $"{stepped.End}" : $"{step.End} {step.Reason} nodes={step.Nodes} delay={step.DelayMs}";
        if (step is not null) Trace(npc).Reason = step.Reason;
        // A node that ended the run from outside (an interrupt or a drop of its owner) ran its end nodes: the session's close ends the marked run.
        return Ended(run.Handle) ? SessionGoalStepAnswer.End : stepped.Answer;
    }

    // A wait of one frame: to just past this frame's expected end (the last frame's end plus its length), or a whole frame's length when this frame already ran
    // longer, so a waiting run does not wake within its frame (each wake is a sub-step of the frame step's budget).
    private long NextFrameDelay(FrameClocks clocks)
    {
        var remaining = _lastFrameMs + _frameLengthMs + 1 - clocks.WorldMs;
        return _lastFrameMs >= 0 && remaining >= 1 ? remaining : _frameLengthMs;
    }

    // Whether the run is gone or marked done in the table (an interrupt during its step).
    private bool Ended(GoalHandle handle) => !_session.QueryGoals().TryGet(handle, out var now) || now.Done;

    // The stepper's end hooks (IGoalStepHooks), this host's: the end nodes of a dropped run, the queued casts an end step leaves, the fidget after a done run.
    private sealed class StepHooks(AreaAiHost host) : IGoalStepHooks
    {
        public void EndDropped(GoalRun run) => host.EndDroppedRun(run, killed: true);

        // ARC-WORLD-104: the end step runs the end node of every goal (QC5); a queued goal 26's (0x42B090) frees nothing (MG43).
        public void EndStepped(GoalRun run) => host.FreeQueuedCasts(run);

        // ARC-WORLD-099: the stepper's end of a done run (TH4): the fidget's call (0x4B4320), after the owner's subturn hook. The round actor's hook is the round
        // host's next frame (FidgetAfterHook); anyone else's hook does nothing.
        public void Restart(GoalRun run)
        {
            if (host.InRound && host.RoundActor == run.Owner) host._fidgetAfterHook = run.Owner;
            else host.Fidget(run.Owner);
        }
    }

    /// <summary>The perform stage: <see cref="AiExecutorRules.Perform"/> with the danger source as the pass's target; a started run
    /// replaces the NPC's (the old one's end nodes run, <see cref="AiExecutorRules.EndRun"/>) and steps at the next pump.
    /// ARC-WORLD-115: a companion's follow goal (the non-combat perform's, 0x4346A0) is its own walk's, which follows the hero while
    /// the host does not hold it (<see cref="Holds"/>), so a follow the perform starts for one is not run here.</summary>
    public void Perform(string npc)
    {
        if (PerformCore(npc) is AiPerformKind.Routine or AiPerformKind.Follow) RollAnyItemPickup(npc);
    }

    // The perform and the application of its result; the kind it performed, or null when nothing was (a created critter gone).
    // ARC-AI-4024 (0x4AC5C7): the non-combat perform's tail roll runs after the routine's or the follow's start has been applied, as the original's tail follows its starters.
    private AiPerformKind? PerformCore(string npc)
    {
        // ARC-SCRIPT-3941: the enter-combat or exit-combat script the pass's danger update ran may have destroyed a created critter (a transform, a destroy), so nothing is performed for it.
        if (CreatedGone(npc))
        {
            _passChoices.Remove(npc); _passSounds.Remove(npc);
            return null;
        }
        ObserveLeaves();
        if (FoeBeginsFight(npc))
        {
            _passChoices.Remove(npc);
            // The approach of its own turn is another pass, whose setter makes no new fighter: the alerted bark of this one sounds as the fight begins.
            if (_passSounds.Remove(npc, out var heard)) PlaySound(npc, heard);
            return null;
        }
        var danger = _session.QueryDanger(npc);
        var target = danger.Source is { } source ? Id(source) : null;
        var current = RunOf(npc);
        // ARC-WORLD-102: the pass record's choice from this pass's danger update (none: the action type 0).
        _passChoices.Remove(npc, out var choice);
        // ARC-RENDER-1126: the alerted sound of this pass's setter call goes into the attack goal (the approach node plays it once).
        int? alerted = _passSounds.Remove(npc, out var bark) ? bark : null;
        var result = AiExecutorRules.Perform(this, npc, target, choice, alerted, current);
        // ARC-COMBAT-5628: the party's walk stands still in a round, so there the follow goal 24 is a run of the follower's own turn, as every goal of the original's is.
        if (_followers.ContainsKey(npc) && result.Kind == AiPerformKind.Follow && !InRound)
        {
            // A run left from the fight (a flight, a back-off) is interrupted as the follow starter's own interrupt would (level 3, the table's rule: a spell attempt, priority 4,
            // goes on), so the walk is no longer held by it. ARC-DEV-135: it was a drop at the highest level.
            // ARC-AI-1523 (VBG12, 0x4346A0): the original interrupts only on its start path; with the leader near or an equal run kept (LeaderNear, AlreadyQueued) the run stays,
            // so a companion's please-move (68) goes on.
            Trace(npc).Perform = $"{result.Kind} by its own walk";
            if (current is not null && result.Refusal is not (AiStartRefusal.LeaderNear or AiStartRefusal.AlreadyQueued)) InterruptRuns(npc, GoalInterruptRules.OrdinaryActions);
            return result.Kind;
        }
        // ARC-AI-1512: the back-off's run starter (0x433C80) changes the destination of a run to a tile the NPC already has instead of starting another one.
        if (result is { Kind: AiPerformKind.BackOffRun, Run.Bottom.Tile: { } away } && RetargetRunToTile(npc, result.Run.Bottom, result.Run.Flags, away)) return result.Kind;
        Started(npc, current, result);
        return result.Kind;
    }

    // 0x433C80 on an object whose first run (in Steamwoven the main run, CombatAnomalyProfile.OverlayHidesRun) already walks or runs to a tile (0x44E830 with goal 4 and its aliases): the movement gate, then the same destination is kept and a new one
    // overwrites the run's destination in place (GS14). False: no such run, the caller starts one.
    private bool RetargetRunToTile(string npc, GoalFrame frame, GoalRunFlags flags, CellCoord destination)
    {
        if (_session.QueryGoals().RunRunningGoal(npc, GoalType.RunToTile, _session.Rules.Combat.OverlayHidesRun) is not { } running) return false;
        if (!StartGatePasses(new GoalStartRequest(npc, GoalStarters.Run, frame, flags))) { Trace(npc).Perform = "BackOffRun gate refused"; return true; }
        var retarget = _session.RetargetGoal(running.Handle, destination);
        // The found run is marked running whether or not the destination changed (0x433C80 sets flag 0x40 on it before the same-tile test). ARC-COMBAT-5726: its load test is dead code; Steamwoven tests the load.
        if (retarget.Failure == SessionGoalFailure.None && (OverloadedRunsOn || AiExecutorRules.LoadPermitsRun(Mover(npc)))) _session.TurnOnRunFlags(running.Handle, GoalRunFlags.Running);
        Trace(npc).Perform = $"BackOffRun retarget {retarget.Outcome?.ToString() ?? retarget.Failure.ToString()}";
        return true;
    }

    /// <summary>
    /// ARC-WORLD-115: whether the host holds the companion <paramref name="entity"/>, so its own walk follows nothing: while it has a
    /// goal run here, or its danger state is not NONE (a follower follows only in state NONE, the non-combat perform, A6). Else
    /// false (a map NPC or an unknown one too).
    /// </summary>
    public bool Holds(string entity) =>
        _followers.ContainsKey(entity) && (RunsBeyondFidget(entity) || _session.QueryDanger(entity).State != DangerState.None);

    /// <summary>ARC-WORLD-115: the companions the host runs (ARC-WORLD-119: free ones too).</summary>
    public IReadOnlyCollection<string> RunCompanions => _followers.Keys;

    // True when the run is in the table now (a started run the table took).
    private bool Started(string npc, GoalRun? current, AiPerformResult result)
    {
        Trace(npc).Perform = $"{result.Kind}{(result.Refusal == AiStartRefusal.None ? "" : " " + result.Refusal)}{(result.Started ? " started" : "")}";
        if (!result.Started || result.Run is not { } run || ReferenceEquals(current, run)) return false;
        // ARC-DEV-135 (MIG13 S5): the proposed run starts in the session's table with its starter's own plan (GS12, GS13): the table interrupts the NPC's runs at the starter's
        // level by the rule (the executor's starters that interrupt in their own body, the attack, throw and follow, did so already, so what is left is the runs the rule kept, a
        // no-interrupt overlay among them, and the attack retarget's, which asks no port), refuses a duplicate and a refused interrupt, and the end nodes of every run the start
        // ended run here (the replaced run's among them). The first step comes 5 ms of animation time after the start (GS7), at the next pass (a start inside the AI tick's pass waits for it).
        var started = _session.StartGoal(new GoalStartRequest(npc, StarterPlan(run.Bottom.Goal), run.Bottom, run.Flags), _startPorts ??= new StartPorts(this));
        foreach (var end in started.Ended) EndNodes(end);
        if (started.Started) { Trace(npc).Reason = AiExecutorReason.None; return true; }
        // A start the table refused (an interrupt a priority-4 or -5 goal refuses, a duplicate, no free slot, a full queue) leaves the NPC with the runs the rule kept: the proposed
        // run's end nodes free what its starter took (a cast's magic run).
        // Only the proposed run's end nodes run: the kept run's attack animation (a priority-4 goal's run can have one) is not the proposed run's.
        Trace(npc).Perform += $" not in the table: {started.Failure} {started.Outcome}";
        // ARC-RENDER-5384: the original runs no end node of a run that never started, so its pixel offsets stay (the flag keeps only that write out).
        AiExecutorRules.EndRun(run, this, killed: true);
        FreeUnbegunCasts(run, queuedOnly: false);
        // ARC-AI-1315 (TS4): the attack starter's own run start failing (0x44D520) ends in the step apart as its other refusals do.
        if (run.Bottom.Goal == GoalType.Attack) AiTileSharerRules.StepApart(this, npc);
        return false;
    }

    // The interrupt plan of the starter that builds a run with this bottom goal (GS12, GS13): level 3 for the walks, runs, follow, attack, throw and spread out (with the
    // duplicate refusal for the follow, attack and throw starters; spread out tests an equal run in its executor starter); every other start interrupts at its goal's own priority (the cast, skill, item, pickup and flee goals are 3).
    internal static GoalStartPlan StarterPlan(GoalType goal) => goal switch
    {
        GoalType.MoveToTile => GoalStarters.Walk,
        GoalType.RunToTile => GoalStarters.Run,
        GoalType.Follow => GoalStarters.Follow,
        GoalType.Attack => GoalStarters.Attack,
        GoalType.ThrowItem => GoalStarters.Throw,
        GoalType.SpreadOut => GoalStarters.SpreadOut,
        _ => GoalStarters.Generic,
    };

    // The table's start ports for the host's starts. ARC-DEV-136 (MIG13 S5b, TL41, GS15): the gated starters (the walks and runs through the movement gate 0x4339A0; follow, attack, throw and
    // spread out through the shared start gate 0x4348E0) refuse a critter that is not the current participant of a round, whoever asks (the executor's starters run the same test with the
    // action-point rule before they get here, so the table's gate is the second line); nothing loads and a destroyed NPC is not performed for. The other starts (the hit reactions, dying,
    // the casts, the goals scripts or the combat code push) pass the gate: the table gives them the 1 ms first frame instead (`GameSessionOwner.RoundFirstGoalStepDelayMs`).
    private StartPorts? _startPorts;

    private sealed class StartPorts(AreaAiHost host) : IGoalStartPorts
    {
        public bool GatePasses(GoalStartRequest request) => host.StartGatePasses(request);
        public bool Loading => false;
        public bool IsDestroyed(string owner) => false;
    }

    // The table's start gate (0x4339A0, 0x4348E0 for the gated starters, TL41): outside a round every starter passes that needs no movement gate; in one only the current participant.
    // The fidget start (0x435BD0), the get-up starter (0x42E590) and the wander starters (0x435E60, 0x436040) go through the same gates (TL41) though their plan is the generic one.
    [OriginalFunction(0x4339A0, OriginalFunctionScope.Partial)]
    internal bool StartGatePasses(GoalStartRequest request) =>
        (!MovementGated(request) || Active(request.Owner)) && (!(Gated(request.Plan.Kind) || request.Frame.Goal is GoalType.Fidget or GoalType.GetUp or GoalType.Wander or GoalType.WanderSeekDarkness or GoalType.MoveNearTile or GoalType.RunNearTile) || !InRound || RoundActor == request.Owner);

    // The starters of the walks and runs to a tile go through the movement gate 0x4339A0, which asks that the object can act (0x45D790): a held NPC starts no walk that its first step would end (ARC-AI-5882).
    private static bool MovementGated(GoalStartRequest request) =>
        request.Frame.Goal is GoalType.MoveToTile or GoalType.RunToTile or GoalType.MoveNearTile or GoalType.RunNearTile;

    internal static bool Gated(GoalStarterKind kind) =>
        kind is GoalStarterKind.Walk or GoalStarterKind.Run or GoalStarterKind.Follow or GoalStarterKind.Attack or GoalStarterKind.Throw or GoalStarterKind.SpreadOut;

    /// <summary>ARC-WORLD-105 smoke seam: perform with <paramref name="choice"/> as the pass record's choice, as a danger update that
    /// chose it would (the native ai-cast smoke's missile spell).</summary>
    public void PerformChoice(string npc, AiPassChoice choice)
    {
        ArgumentNullException.ThrowIfNull(choice);
        _passChoices[npc] = choice;
        Perform(npc);
    }

    // An NPC that joined the hero since the host was built is the companions' (it counts as gone here); ARC-WORLD-115: a companion the
    // host runs is its own.
    // ARC-COMBAT-4136: a hero follower outside the companion group (the scene's LedOut) is a live critter of the map, as in the original, so another NPC's run reads it as it is.
    public SessionLifeTarget? AiLifeTarget(string entity) =>
        !_followers.ContainsKey(entity) && !_ledOut.Contains(entity) && WorldAssembly.Leads(_session, entity) ? null : RawBuild(entity)?.Target;

    // ARC-DEV-135 (MIG13 S5): an interrupt of every run of the NPC at a level (0x424070, GS17; the first refusal stops the walk) with the end nodes of each run it ended. True: it
    // freed a run (or marked the stepped one done); Succeeded is the original's answer (no run, a no-interrupt goal left running and a run that ended all succeed; a refusal, or the
    // spell-run rules holding the table, do not).
    // ARC-DEV-2074: Refused is a run's own refusal (the session asked the table and the table said no); a session failure (an entity that is none, a table the spell-run rules hold) is no run's refusal.
    private (bool Freed, bool Succeeded, bool Refused) InterruptOwner(string npc, int level)
    {
        var change = _session.InterruptGoals(npc, level);
        EndNodes(change.Steps);
        var succeeded = change.Failure == SessionGoalFailure.None && change.Succeeded;
        if (!succeeded) Trace(npc).Step = $"interrupt {level} refused: {change.Failure} {string.Join(",", change.Steps.Select(s => s.Outcome))}";
        return (change.Steps.Any(s => s.Outcome is GoalInterruptOutcome.Ended or GoalInterruptOutcome.MarkedDone), succeeded, change.Failure == SessionGoalFailure.None && !change.Succeeded);
    }

    private bool InterruptRuns(string npc, int level) => InterruptOwner(npc, level).Freed;

    /// <summary>ARC-UI-2030: the interrupt the can-speak test 0x4AD800 makes at flag 0 on a talk start (0x424070, level 2, the NPC's runs, the first refusal stops the walk). False only when a run refused it (the test answers 3).
    /// ARC-DEV-2074: a session failure of the call (an invalid entity, a table the spell-run rules hold) is the session's own wait, no run's refusal, so it answers true and the talk goes on without the interrupt.</summary>
    public bool InterruptForTalk(string npc) => !InterruptOwner(npc, TalkInterruptLevel).Refused;

    /// <summary>Whether a run of the NPC would refuse <see cref="InterruptForTalk"/> now: the same rule over the session's table, whose changed copy is dropped, so nothing ends.</summary>
    public bool RefusesTalkInterrupt(string npc) => !_session.QueryGoals().InterruptOwner(npc, TalkInterruptLevel).Succeeded;

    /// <summary>The level of the can-speak test's interrupt (0x4AD800: <c>0x424070(NPC, 2, 0, 0)</c>).</summary>
    public const int TalkInterruptLevel = 2;

    /// <summary>The interrupt the opening character sheet makes on the critter it shows (the end of 0x5597C0: 0x424070 at level 4). A follower's walk after its leader or to an ordered tile is the group's, no run
    /// of the table, and ends with it, except beside a run the rule kept that walks the follower itself (a spread out), as at a round's start.</summary>
    public void InterruptForSheet(string npc)
    {
        InterruptOwner(npc, SheetInterruptLevel);
        // The path alone is asked, not whether steps are left: the last step may be given and not yet begun.
        if (!RunsOf(npc).Any(run => !run.Done && run.Frames.Any(frame => !frame.Path.IsDefaultOrEmpty))) _scene.Shared.Followers?.EndWalk(npc);
    }

    /// <summary>The level of the sheet's interrupt.</summary>
    public const int SheetInterruptLevel = 4;

    // A drop of the NPC's own runs at the highest level, which every goal yields to (GS18): the host's own end of a run. The overlay runs beside them (an eye candy, the hover) go on, as they outlive the original's
    // same-map teleport and streaming (ledger ES11, ARC-WORLD-6395); a change of map ends or carries them in the session (ES10).
    private void DropRun(string npc) => InterruptRunsWhere(npc, GoalInterruptRules.MaxLevel, _ => true);

    // A run the host drops without stepping it to its end: its end nodes (AiExecutorRules.EndRun). ARC-WORLD-102: a casting goal 26 or
    // 82 dropped before its attempt goal has only the animation reset as its end node (0x42B090), which frees nothing, so its magic run
    // would keep its slot, never begun, as MG43's queued cast does; as there (owner decision 2026-10-28, both modes) the NPC's run that
    // still waits for its BEGIN is freed, unpaid.
    private void EndDroppedRun(GoalRun run, bool killed = false)
    {
        // ARC-RENDER-038: a dropped run's attack animation or action clip is not drawn on.
        _attackPlays.Remove(run.Owner); _actionPlays.Remove(run.Owner);
        AiExecutorRules.EndRun(run, this, killed || (run.Flags & GoalRunFlags.Killed) != 0);
        FreeUnbegunCasts(run, queuedOnly: false);
    }

    // A goal's magic run is the NPC's own: a queued run cancelled meanwhile (QC6) may have lent its slot to another caster's run.
    private bool OwnRun(string id, int run) => _session.QuerySpellRuns()[run]?.Parent?.Id == id;

    /// <summary>ARC-DEV-170 (B06): the routine of a leaderless NPC (the non-combat perform's branch, 0x4AC583): the unforced waypoint step, the unforced standpoint step when it answered 0
    /// (WS11), each starting the walk goal to the waypoint or the standpoint; when both answered 0, an auto-animator's fidget start (0x435CE0, ARC-COMBAT-4061) and then, whether or not a
    /// fidget started, the step apart (0x4364D0, ARC-AI-1351). The tail 1 in 100 pickup of any item (0x4A8F90 with mask 0x7FE0) is not in this routine: the perform makes it after the routine, <see cref="RollAnyItemPickup"/> (ARC-AI-4024, IV92).</summary>
    public void RunRoutine(string npc)
    {
        if (RunRouteStep(npc, NpcRouteRules.UnforcedWaypoints, waypoints: true)) return;
        if (!RunRouteStep(npc, facts => NpcRouteRules.UnforcedStandpoint(facts, () => _session.AiRolls.Roll(AiRollPurpose.StandpointHourRoll, 1, NpcRouteRules.HourRollSides) == 1), waypoints: false))
        {
            HoldAutoAnimatorFidget(npc);
            AiTileSharerRules.StepApart(this, npc);
        }
    }

    // The starters' interrupt (0x424070 at level 3, GS13): the end nodes of the runs it ended run now, and a refusal (a run whose current goal has priority 4 or 5) refuses the start.
    public bool InterruptLowerAnimations(string id) => InterruptOwner(id, GoalInterruptRules.OrdinaryActions).Succeeded;
}
