// smoke zones: as src/Arcanum.World/AreaAiHost.cs
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;

namespace Arcanum.World;

// When an NPC acts: its AI ticks, the subturns of a turn-based round and what it does between runs.
public sealed partial class AreaAiHost
{
    /// <summary>The subturn start whose subturn hook the round host ran last (<see cref="AreaTurnBased.Step(GameSessionOwner, ISessionCombatWorld, bool, AreaAiHost?, int, bool)"/>),
    /// -1 before any; a host built during a round asks the NPC whose subturn it is again.</summary>
    public long HookedSubturn { get; set; } = -1;

    /// <summary>The round's events of the host's own session calls since the last call, in order.</summary>
    public IReadOnlyList<SessionCombatEvent> DrainRoundEvents()
    {
        var drained = _roundEvents.ToArray();
        _roundEvents.Clear();
        return drained;
    }

    /// <summary>
    /// ARC-WORLD-095: follows the session's turn-based round. A round that began since the last call interrupts every run (the round's
    /// start 0x4B71E0: the session's sweep of the table, 0x424310, then each participant's runs, 0x424070, both at level 3); a subturn that started since then interrupts the runs
    /// of the critter of the previous turn set when that is an NPC (the turn set 0x4B6E70, 0x424070 at level 3). ARC-DEV-135 (MIG13 S5): the table applies the rule
    /// (0x44E2C0: level 3 ends the runs whose current goal has priority 3 or less, walks, attacks and flights; an attempted cast's 4 goes on, a no-interrupt overlay is left, a
    /// priority-5 goal refuses) and the end nodes of every run it ended run here. ARC-DEV-136 (MIG13 S5b, TL39, TH10): the round start's interrupts come before the animation system's callback
    /// is registered and the round flag set, so they call nothing (<see cref="GameSessionOwner.SuppressRoundCallback"/>); a turn set's interrupt that frees the last significant goal calls the
    /// callback itself (the table does, <see cref="GameSessionOwner.AnimationsDone"/>), with the new participant and its action points, before its hook. Called by the pump before each step and
    /// after the last, and by the round host.
    /// </summary>
    public void ObserveRound()
    {
        if (_session.QueryCombatRound() is not { } round) { _roundSeen = false; return; }
        if (!_roundSeen)
        {
            using (_session.SuppressRoundCallback())
            {
                // ARC-COMBAT-3833: an entry made from inside a spell run (its attack notice) finds the table busy: the round's start is followed at the next observation.
                var swept = _session.SweepGoalsForRoundStart();
                if (swept.Failure == SessionGoalFailure.PassInProgress) return;
                _roundSeen = true;
                EndNodes(swept.Steps);
                foreach (var participant in round.Participants)
                    if (Id(participant) is { } who && who != Pc) InterruptRuns(who, GoalInterruptRules.OrdinaryActions);
            }
        }
        var starts = _session.QueryCombatSubturnStarts();
        if (starts == _subturnsSeen) return;
        _subturnsSeen = starts;
        var previous = _turnSetActor;
        _turnSetActor = Id(round.Actor);
        // The previous critter's runs end; their frees call the callback (the stall detector sees the new participant before its hook, TH10, and the event is asked for).
        // A check that passes the turn on (an actor seen again with unchanged action points) is the next observation's turn set.
        if (previous is not null && previous != Pc) InterruptRuns(previous, GoalInterruptRules.OrdinaryActions);
    }

    /// <summary>
    /// ARC-COMBAT-3833 (Original setting, 0x4B71E0's first subturn): the round the hero's entry began is followed (its start's interrupts), and an NPC at its head gets its subturn hook, the heartbeat and
    /// one AI pass, without the subturn's end.
    /// </summary>
    void ISessionCombatEntry.PlayHeadSubturn()
    {
        ObserveRound();
        if (_session.QueryCombatRound() is not { } round || round.Actor.IsHero) return;
        var npc = round.Actor.Entity!;
        HookedSubturn = _session.QueryCombatSubturnStarts();
        var hook = _session.RunAiEntrySubturnHook(_session.Version, round.Actor, this);
        var failed = hook.Failure != GameSessionFailure.None ? hook.Failure : hook.WriteFailure;
        Trace(npc).Reaction += failed == GameSessionFailure.None ? " truncated subturn" : $" truncated subturn: {failed}";
    }

    /// <summary>ARC-COMBAT-3833: the PC's turn set after the head's truncated subturn is followed at once, so the head's runs are cut before any step of theirs.</summary>
    void ISessionCombatEntry.CutHeadSubturn() => ObserveRound();

    /// <summary>The notices since the last call, in order.</summary>
    public IReadOnlyList<AreaAiNotice> DrainNotices()
    {
        var drained = _notices.ToArray();
        _notices.Clear();
        return drained;
    }

    /// <summary>ARC-SCRIPT-3613: true while a notice of a mover placed on a cell waits (its tile script has not run).</summary>
    public bool HasEnteredNotices => _notices.Any(n => n.Kind == AreaAiNoticeKind.Entered);

    /// <summary>ARC-SCRIPT-3613: the notices of movers placed on a cell, taken out in order; the other notices stay for the frame. A save takes them, as no save holds them.</summary>
    public IReadOnlyList<AreaAiNotice> TakeEnteredNotices()
    {
        var entered = _notices.Where(n => n.Kind == AreaAiNoticeKind.Entered).ToArray();
        _notices.RemoveAll(n => n.Kind == AreaAiNoticeKind.Entered);
        return entered;
    }

    // ---- the viewer's calls ----

    /// <summary>
    /// Schedules a delayed AI tick (0x4AD6E0, as for a loaded NPC) for every NPC of the map that has none pending and is not dead in
    /// the session; refused schedules are counted. Called when the map's AI starts and after a load. ARC-DEV-105 (MIG9 S5, RL16, RL17): a map
    /// that has a sector cache starts no heartbeat chain for a map NPC whose sector is not loaded (a chain starts only at creation, resurrection,
    /// the fold and its own reschedule; opening a map starts none, and the fold's first ticks came before this call); the companions here are
    /// created with the map's host, so they get theirs whatever their sector.
    /// </summary>
    public int ScheduleTicks()
    {
        var refused = 0;
        foreach (var npc in _scene.Npcs.Concat(_followers.Values))
        {
            if (_session.QueryAiTick(npc.Entity) is not null || Life(npc.Entity) is null) continue;
            if (!_followers.ContainsKey(npc.Entity) && !SectorLoaded(npc.Entity)) continue;
            var result = _session.ScheduleAiTick(_session.Version, new SessionAiTickRequest
            {
                Entity = npc.Entity, Start = SessionAiTickStart.Delayed, DistanceToPc = DistanceToPc(npc.Entity),
            });
            if (result.Disposition == GameSessionDisposition.Rejected) refused++;
        }
        return refused;
    }

    /// <summary>
    /// ARC-WORLD-099: the subturn ends among <paramref name="events"/> (a round call's): an NPC's end runs its end-combat script (point 16,
    /// 0x4B7630: the NPC as attachee and triggerer; the PC's end calls the interface's callback instead). The scene's combat script (<see cref="AreaAiScene.CombatScript"/>) runs it; the trace counts it too. The host passes the events of its own round calls (the
    /// executor's consumes and subturn ends, a turn set's completion check); the round host those of its calls.
    /// </summary>
    public void SubturnsEnded(IEnumerable<SessionCombatEvent> events)
    {
        ArgumentNullException.ThrowIfNull(events);
        foreach (var ended in events)
            if (ended is { Kind: SessionCombatEventKind.SubturnEnded, Combatant: { IsHero: false } critter } && Id(critter) is var npc)
            {
                RunScript(AiScriptPoint.EndCombat, npc, npc);
                Trace(npc).EndCombatScripts++;
            }
    }

    /// <summary>ARC-WORLD-099: the fidget call of the round actor's done run, which the stepper makes after the subturn hook the round host
    /// ran for <paramref name="npc"/> since (<see cref="AreaTurnBased.Step(GameSessionOwner, ISessionCombatWorld, bool, AreaAiHost?, int, bool)"/>);
    /// nothing when its run's end left none pending.</summary>
    public void FidgetAfterHook(string npc)
    {
        if (_fidgetAfterHook != npc) return;
        _fidgetAfterHook = null;
        Fidget(npc);
    }

    // The fidget after a done run (0x4B4320): a PC or NPC in combat mode outside a round, or auto-animating, without another run. While the done run's step is still open its slot is taken, so
    // the start waits for the close (GoalStepClosed).
    private void Fidget(string npc)
    {
        // ARC-DEV-272 (TH9, GS28): the hero fidgets too, in combat mode outside a round (or while an elemental body's write auto-animates it).
        var critter = npc == Pc ? null : Fields(npc)?.Critter;
        if (npc != Pc && critter is null) return;
        var combatMode = _session.QueryCombatMode(npc == Pc ? SessionCombatant.Hero : SessionCombatant.Critter(npc));
        // ARC-DEV-134: the run being ended is still in the table until its step closes; it is not the NPC's animation any more.
        var animating = LiveRuns().Any(r => r.Owner == npc && r.Handle != _ending && !AiExecutorRules.IsOverlayRunGoal(r.Bottom.Goal));
        if (!AiExecutorRules.FidgetAfterRun(this, npc, combatMode, AutoAnimates(npc), animating, artAllows: true)) return;
        if (_ending is { } open && _session.QueryGoals().TryGet(open, out var ending) && ending.Owner == npc) _fidgetsDue.Add(npc);
        else HoldFidget(npc);
    }

    /// <summary>
    /// ARC-DEV-272: the idle restart (0x4B4320) after a run the stepper freed as done and no AI-host step ended: a hero's run (<see cref="AreaHeroRunsHost"/>) or the push of a knocked-back NPC (<see cref="AreaKnockbackHost"/>).
    /// The run being freed (<paramref name="ending"/>) is still in the table, so it is not the owner's animation; the same fidget as after an NPC's own run (a notice).
    /// </summary>
    public void IdleRestart(string owner, GoalHandle ending)
    {
        var before = _ending;
        _ending = ending;
        try { Fidget(owner); }
        finally { _ending = before; }
    }

    // The round entry (0x4B7E00): with a round running, an NPC not in its list is appended and the list re-sorted with the hero's party last (the session's AddCombatant);
    // with no round, or when it is listed already, nothing changes. The round's current participant and its action points stay as they were.
    private void JoinRound(string npc)
    {
        if (npc == Pc || _session.QueryCombatRound() is null) return;
        var joined = _session.AddCombatant(_session.Version, SessionCombatant.Critter(npc));
        if (joined.Disposition == GameSessionDisposition.Changed) Trace(npc).Reaction += " joined the round";
    }

    /// <summary>ARC-DEV-105 (MIG9 S5, 0x4AD4D0): the follower catch-up's tests as the original reads them: a PC leader, its distance, the NPC flag
    /// WAITING_HERE (field 0x118, 0x8; ours also a waiting standing), the critter flag paralysed (field 0xDA, 0x40) and active (0x45D790).
    /// ARC-WORLD-1840, ARC-WORLD-2116: the original reads the chain's player character (0x45DDA0), so a follower of a companion (or of any NPC the hero's chain reaches) catches up too, and its distance is the one to that PC.
    /// A waiting leader does not hold it back: the waiting leader keeps its leader handle and the catch-up tests nothing of the immediate leader.</summary>
    public AiCatchUpFacts CatchUp(string npc) => new(PcLeader(npc) == Pc, DistanceToPc(npc),
        (Fields(npc)?.Npc is { } fields && (fields.Flags & WaitingHereNpc) != 0) || Waiting(npc),
        Paralysed(npc), Active(npc));

    /// <summary>
    /// ARC-AI-5401 (VH7, 0x433440): the rotate starter for an NPC the host walks, asked by the attack event (the victim), the target scan (a perceived concealed PC) and the speech display (the speaker): the four gates of
    /// <see cref="HeroInputRules.RotateStart"/>, then the turn. The turn is the host's instant one (<see cref="FaceNpc"/>) where the original runs goal 53, 45 degrees every 30 ms. False when a gate refused, the target
    /// has no cell or the host does not walk the object; a companion's own walk may still keep its facing after a true (a step under way, or it already faces the target).
    /// </summary>
    private bool StartTurn(string id, string toward)
    {
        if (!TryNpc(id, out var npc) || Tile(toward) is not { } there || Tile(id) is not { } here || AreaCombatHost.Facing(here, there) is not { } target) return false;
        // The mover holds the facing; an NPC that never moved and a companion (its walk holds it) have none here, and the turn to the facing they have changes nothing.
        var facing = _followers.ContainsKey(id) || Movers.Of(id) is not { } mover ? -1 : (int)mover.Facing;
        if (HeroInputRules.RotateStart(new(true, facing, (int)target, CanTurn(id), InRound, RoundActor == id, HasMainRun(id))) != RotateStartVerdict.Start) return false;
        FaceNpc(npc, there);
        return true;
    }

    // ARC-AI-5401: the critter can act (0x45D790) as the rotate starter asks it: active, and no stun flag the data or a spell wrote (Active reads the stun condition only).
    private bool CanTurn(string id) => Active(id) && !Stunned(id);

    // ARC-AI-5401: a main run (0x423300; a held fidget is one, an overlay is not), or a step the body still slides through after its run ended. A companion's step by the party's drive is refused by its own walk (AreaCompanionGroup.FaceTo).
    private bool HasMainRun(string id) => _session.QueryGoals().MainRunOf(id) is not null || Movers.Of(id)?.Stepping(_nowMs) == true;

    public bool InRound => _session.QueryCombatRound() is not null;
    public string? RoundActor => _session.QueryCombatRound() is { } round ? Id(round.Actor) : null;
    public int ActionPoints(string id) => _session.QueryCombatRound() is { } round && Id(round.Actor) == id ? round.ActionPoints : 0;
    /// <summary>The round's pending cost (0x5FC244): what the last action-point check of this subturn wrote, 0 once a subturn started
    /// since (the subturn start's check of cost 0, 0x4B75D0, ARC-WORLD-095), whichever call began it.</summary>
    public int PendingCost
    {
        get => _pendingAt == _session.QueryCombatSubturnStarts() ? _pendingCost : 0;
        set { _pendingCost = value; _pendingAt = _session.QueryCombatSubturnStarts(); }
    }
    public void Consume(string id, int cost)
    {
        if (Combatant(id) is { } combatant) RoundCall(_session.ConsumeActionPoints(_session.Version, combatant, cost, _round));
    }
    public void EndSubturn(string id)
    {
        if (Combatant(id) is { } combatant) RoundCall(_session.EndCombatTurn(_session.Version, combatant, _round));
    }

    private void RoundCall(SessionCombatResult result)
    {
        _roundEvents.AddRange(result.Events);
        SubturnsEnded(result.Events);
    }

    // ---- perform's world (IAiPerformWorld) ----

    /// <summary>Active (0x45D790): not dead, unconscious, stunned, paralysed or stoned.</summary>
    public bool Active(string id)
    {
        if (Status(id) is not { } status || status.IsDead || status.IsUnconscious) return false;
        if (id == Pc) return status.IsActive;
        return Build(id) is { } build && !build.Facts.Traits.HasFlag(LifeTraits.Stoned) && !build.Facts.Traits.HasFlag(LifeTraits.Paralyzed)
            && !Stoned(id) && !Paralysed(id) && !(LifeState(id)?.Conditions.HasFlag(LifeConditions.Stunned) ?? false);
    }
}
