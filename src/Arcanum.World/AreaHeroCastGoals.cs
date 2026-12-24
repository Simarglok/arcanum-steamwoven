using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Magic;

namespace Arcanum.World;

/// <summary>A casting goal playing or queued: its run, spell and target (ARC-MAGIC-018: the object, null for a tile, and the tile its missile flies to), when it started (on the frames'
/// clock), its eye candy (ARC-MAGIC-017: it times the release frame and the end) and whether its release frame fired.</summary>
public sealed class HeroCastGoal(SessionSpellCaster caster, int run, int spell, string? targetObject, SpellLocation targetTile)
{
    public SessionSpellCaster Caster { get; } = caster;
    public int Run { get; } = run;
    public int Spell { get; } = spell;
    public string? TargetObject { get; } = targetObject;
    public SpellLocation TargetTile { get; } = targetTile;
    public string Target => TargetObject ?? $"tile {TargetTile.X},{TargetTile.Y}";
    public long? StartMs { get; set; }
    public CastEyeCandyAnimation? Animation { get; set; }
    public bool Released { get; set; }
    public long? ReleasedMs { get; set; }
    // ARC-MAGIC-019: the target failed the re-check before the cast eye candy was added (0x429F00): the goal ends through the end step.
    public bool TargetFailedAtStart { get; set; }
    /// <summary>ARC-WORLD-108: the release's refused re-check freed the run (MG41): the goal's end frees nothing.</summary>
    public bool FreedAtRelease { get; set; }
    /// <summary>ARC-DEV-183: the play never reaches its action frame (EC7): the action frame releases nothing.</summary>
    public bool NoRelease { get; set; }
    /// <summary>ARC-DEV-183: a queued cast whose table run starts at the next safe point (its start is not made yet).</summary>
    public bool Queued { get; set; }
    /// <summary>ARC-DEV-183: the goal's start (node 1 of goal 26) passed; a goal cut before it frees its run unpaid.</summary>
    public bool Started { get; set; }
    /// <summary>ARC-DEV-183: the waits the table was given (release at, end at, from the goal's start): the smoke's timing record.</summary>
    public long PlannedReleaseMs { get; set; }
    public long PlannedEndMs { get; set; }
    /// <summary>ARC-DEV-318: the play's start found cast eye candy that plays (goal 27 went on to its action frame); without it the goal ends through the end step and drops the queue.</summary>
    public bool Played { get; set; }
    /// <summary>ARC-MAGIC-5564: the player's own click cast it (the pane, a hotkey, an item), not a script; an adopted run's caster is not known, so it is not named.</summary>
    public bool ByPlayer { get; init; }
    /// <summary>ARC-DEV-318: the holder was rebuilt from a restored run (its play was not timed here: no self-test timing).</summary>
    public bool Restored { get; init; }
}

/// <summary>What the hero's casting goals ask of the host: the viewer's and the headless quest kit's (ARC-DEV-4421).</summary>
public interface IHeroCastLive
{
    GameSessionOwner? Session { get; }
    AreaHeroRunsHost? Runs { get; }
    /// <summary>The cast host over the shown map, for adopting a restored run; <paramref name="wait"/>: a cold load's spell data is waited for.</summary>
    SessionSpellCaster? CasterNow(bool wait);
    /// <summary>The round's world the goal's start charges its action points in (never asked outside a round).</summary>
    ISessionCombatWorld CombatWorld { get; }
    long NowMs { get; }
    /// <summary>The spell's missile art (0x458B70), null when it has none: the cast then releases.</summary>
    uint? MissileArt(int spell);
    /// <summary>The cast eye candy added on the hero at <paramref name="now"/> and a second animation of the same clips from 0 ms for the dry run that gives the table its waits.</summary>
    (CastEyeCandyAnimation Shown, CastEyeCandyAnimation Probe) StartEyeCandy(int run, int spell, long now);
    /// <summary>ARC-MAGIC-5457 (0x429F00, ledger ES1): the play's start asks for the cast eye candy's sound on the hero (not a restored goal's).</summary>
    void PlayCastSound(int spell);
    /// <summary>The missile launch from the hero's tile (false: not launched, the run not taken).</summary>
    bool LaunchMissile(SessionSpellCaster caster, HeroCastGoal goal, uint art, long now);
    void PlaySecondaryEyeCandy(int spell, int run);
    void RemoveCastEyeCandy(int run);
    /// <summary>The casting goal 26 asked for on the table (the hero request boundary).</summary>
    bool StartGoalRun(int run, string? target);
    /// <summary>Before a new casting goal starts: a loaded round's rule, the walk and the attack it replaces.</summary>
    void BeforeCastGoal();
    void Turn(SpellFacing? facing);
    /// <summary>The cast host's new log entries, with the line that leads them.</summary>
    void FlushLog(string? lead);
    /// <summary>ARC-MAGIC-5564: a cast of the player was refused at its goal's start for too few action points: the host posts <see cref="AreaSpellCasting.ActionPointRefusal"/>.</summary>
    void ShortOfActionPoints();
    string SpellName(int spell);
    /// <summary>The casting status line.</summary>
    void Notice(string text);
    void Refresh();
    /// <summary>A diagnostic line.</summary>
    void Trace(string line) { }
    /// <summary>A goal that played its cast eye candy popped: its planned waits (the smoke's timing record).</summary>
    void Popped(HeroCastGoal goal) { }
}

/// <summary>
/// ARC-DEV-4421 (viewer rules slice S5): the hero's casting goal and its queue, moved from the viewer's <c>TerrainViewerSpellCast.cs</c> so the headless quest kit casts through the same code (MIG13 S12c/S9c,
/// ARC-MAGIC-019 SU13). The goal is a run of the table (goals 26 and 27); these are its ports' decisions.
/// </summary>
public sealed class AreaHeroCastGoals(IHeroCastLive live)
{
    private readonly List<HeroCastGoal> _queue = [];
    // Why the last start was refused (for the refusal's message).
    private SpellCastGoalOutcome _startOutcome;
    private bool _startShort;
    // ARC-DEV-318: the session whose hero casts this host has seen start; a restored session's casting run is adopted once, a live run whose holder was cleared never is.
    private GameSessionOwner? _owner;

    /// <summary>The playing goal, or null.</summary>
    public HeroCastGoal? Playing { get; private set; }
    /// <summary>ARC-MAGIC-019: the casts queued beneath the playing goal, first cast first (the original inserts each at the bottom of the caster's goal stack, 0x44D9B0).</summary>
    public IReadOnlyList<HeroCastGoal> Queue => _queue;
    public int QueuedStarts { get; private set; }
    public int TargetFailedAtStart { get; private set; }

    /// <summary>This host has seen the session's casts from now on: a restored cast not adopted yet is adopted first.</summary>
    public void SeeSession()
    {
        Adopt();
        _owner = live.Session;
    }

    /// <summary>A started run of the cast host takes its casting goal: queued beneath the playing one, or started on the table. <paramref name="byPlayer"/>: the player's click cast it, not a script.</summary>
    public void Cast(SessionSpellCaster caster, int run, int spell, string? target, SpellLocation tile, bool byPlayer)
    {
        // ARC-MAGIC-019 (SU13): while a goal plays the new cast's goal is queued beneath it, or refused (its run freed, silently).
        if (Playing is { } playing)
        {
            var depth = _queue.Count;
            var queued = ReferenceEquals(playing.Caster, caster) ? caster.Queue(run, depth) : SpellCastQueueOutcome.NoRun;
            // ARC-DEV-318: the queued goal goes beneath the playing one in the table (0x44D9B0); a stack the table refuses has no goal to play the run, which is freed unpaid as a dropped queue's.
            var table = queued == SpellCastQueueOutcome.Queued ? live.Runs?.QueueCast(run, target) ?? SessionGoalFailure.NoRun : SessionGoalFailure.None;
            live.Trace($"ARC-MAGIC-019 cast-queue run={run} spell={spell} depth={depth} outcome={queued} table={table}");
            if (table != SessionGoalFailure.None)
            {
                caster.DropQueued(run);
                live.Notice("the cast could not be queued: " + table);
            }
            else if (queued == SpellCastQueueOutcome.Queued)
            {
                // An entry whose run was freed meanwhile (cancelled by a run that began, QC6) lost its slot to this one.
                _queue.RemoveAll(q => q.Run == run);
                _queue.Add(new(caster, run, spell, target, tile) { ByPlayer = byPlayer });
                live.Notice($"{live.SpellName(spell)} queued ({_queue.Count} waiting)");
            }
            else
            {
                if (queued == SpellCastQueueOutcome.NoRun) caster.Act(new(SessionSpellRunActionKind.Free, run));
                live.Notice(live.Session?.QueryCombatRound() is not null ? "no cast is queued in a turn-based round" : "the cast queue is full");
            }
            live.FlushLog(null);
            live.Refresh();
            return;
        }
        // ARC-COMBAT-020: in a turn-based round the casting goal's start charges its 4 action points (GR19: a loaded round's rule first). ARC-DEV-183: the start is node 1 of goal 26 on the table (StartCast).
        live.BeforeCastGoal();
        Playing = new(caster, run, spell, target, tile) { ByPlayer = byPlayer };
        live.Notice($"casting {live.SpellName(spell)}");
        StartRun(Playing);
        live.Refresh();
    }

    /// <summary>The casting run of a goal: goal 26 starts on the table; false (and the run freed unpaid) when the request was refused.</summary>
    private bool StartRun(HeroCastGoal goal)
    {
        if (live.Runs is not null && live.StartGoalRun(goal.Run, goal.TargetObject)) return true;
        Playing = null;
        Refuse(goal.Caster, goal.Run, SpellCastGoalOutcome.NoRun);
        return false;
    }

    /// <summary>The hero's cast is stopped (a cancel, a lost hero): its table run is killed, which ends the goal through its end node.</summary>
    public void Stop(string why)
    {
        // Runs is the live side's current runs host (the viewer builds or rebinds it on read); only a goal of the shown session gets here.
        try { live.Runs?.EndCast(why); }
        catch (ObjectDisposedException) { /* a replaced session */ }
        if (Playing is { } goal && ReferenceEquals(goal.Caster.Owner, live.Session)) End(goal, why);
    }

    /// <summary>A playing goal ends through its own host while its session is the shown one (a map change frees its run, 0x429CD0); a goal of a replaced session (a quick load) is only dropped.</summary>
    public void Cancel(string why)
    {
        if (Playing is { } goal && ReferenceEquals(goal.Caster.Owner, live.Session)) Stop(why);
        else if (Playing is { } dropped) live.RemoveCastEyeCandy(dropped.Run);
        Playing = null;
        DropQueue(_queue.Count > 0 ? _queue[0].Caster : null, why);
    }

    /// <summary>Per frame: the goal's guards and the cast eye candy's frames (ARC-DEV-183: the release and the end are the table's).</summary>
    public void Tick()
    {
        // ARC-DEV-318: a restored session's casting run gets its holder back.
        if (Playing is null) Adopt();
        if (Playing is not { } goal || live.Session is not { } owner) return;
        if (!goal.Released && owner.QueryHeroLife() is not { Status.IsActive: true }) { Stop("the hero cannot act"); return; }
        // The run is gone (a round's start sweep, an interrupt, the goal's own end): the cast host ends the goal.
        if (live.Runs is { CastRun: null }) { End(goal, "the cast was interrupted"); return; }
        // The overlay's frames follow the clock.
        if (goal.Animation is { Immediate: false } play) play.Advance(live.NowMs, () => true);
    }

    // ---- the casting goals' ports (ARC-DEV-183) ----

    // ARC-DEV-318: the goal of the run, adopted from a restored run when the host has none (by the nodes' ports, which only the shown session's stepper calls; not by an interrupt, which may be
    // a dropped session's, whose run number a restored run of the same save shares). A holder of a replaced session (a quick load) is dropped first.
    private HeroCastGoal? GoalOf(int run, bool adopt = true)
    {
        if (Playing is { } stale && !ReferenceEquals(stale.Caster.Owner, live.Session)) Cancel("the session was replaced");
        return Playing is { } goal ? goal.Run == run ? goal : null : adopt ? Adopt(run) : null;
    }

    /// <summary>
    /// ARC-DEV-318 (MIG14 S9c): a restored session's hero casting run gets its holder back once: the playing goal from the run's top (its spell and tile from the spell run, its target from the frame) and the queue from the
    /// goals 26 beneath it, first cast first. A goal 27 between its play's start and its action frame replays the cast eye candy from its first frame (the overlay is not saved) and asks it again whether the play releases;
    /// one after its action frame is released (its run freed or begun meanwhile ends nothing more). Null when there is nothing to adopt or no cast host can be built.
    /// </summary>
    private HeroCastGoal? Adopt(int? run = null)
    {
        if (Playing is not null || live.Session is not { } owner || ReferenceEquals(_owner, owner)) return null;
        GoalRun? held;
        try { held = live.Runs?.CastRun; }
        catch (ObjectDisposedException) { return null; } // a replaced session
        if (held is not { Top.SpellRun: { } top } || run is { } asked && asked != top) return null;
        if (live.CasterNow(wait: run is not null) is not { } caster) return null;
        _owner = owner;
        var runs = owner.QuerySpellRuns();
        HeroCastGoal Holder(GoalFrame frame)
        {
            var id = frame.SpellRun!.Value;
            return new(caster, id, runs[id]?.Spell ?? -1, frame.Target, runs[id]?.TargetTile ?? default) { Restored = true };
        }
        var goal = Holder(held.Top);
        var now = live.NowMs;
        if (held.Top.Goal == GoalType.AttemptSpell)
        {
            goal.Started = true; goal.StartMs = now;
            goal.Played = held.Top.Node >= 2;
            if (held.Top.Node == 2 && goal.Spell >= 0)
            {
                var (animation, probe) = live.StartEyeCandy(top, goal.Spell, now);
                goal.Animation = animation;
                animation.PaceAfterRelease = probe.PaceAfterRelease = live.MissileArt(goal.Spell) is not null;
                // A play whose art the body lacks now is not asked: the action frame releases, as a play with a release frame does.
                if (!probe.Immediate) goal.NoRelease = !probe.Advance(long.MaxValue, () => true).Any(step => step.Kind == EyeCandyStepKind.Release);
            }
            // After the action frame the run was released or launched (or freed by its re-check, MG41): the goal's end frees nothing, whoever holds the slot now.
            else if (held.Top.Node >= 3) { goal.Released = true; goal.ReleasedMs = now; goal.FreedAtRelease = true; }
        }
        _queue.Clear();
        for (var i = held.Frames.Length - 2; i >= 0; i--) _queue.Add(Holder(held.Frames[i]));
        Playing = goal;
        // A goal adopted after its release may name a run already freed (an instant spell): its spell is not known (−1) and is not named.
        live.Notice((goal.Spell >= 0 ? $"casting {live.SpellName(goal.Spell)}" : "casting") + (_queue.Count > 0 ? $" ({_queue.Count} queued)" : ""));
        live.Trace($"ARC-DEV-318 cast-adopt run={top} spell={goal.Spell} goal={(int)held.Top.Goal} node={held.Top.Node} released={goal.Released} no-release={goal.NoRelease} queued={_queue.Count}");
        live.Refresh();
        return goal;
    }

    /// <summary>The casting goal's start (0x429B50 → 0x429BC0): the action points of a round and the pre-animation check through the cast host; the turn it computed is applied here.</summary>
    public AiCastGoalStart StartCast(int run)
    {
        if (GoalOf(run) is not { } goal) return AiCastGoalStart.Refused;
        var start = goal.Caster.StartGoal(run, live.CombatWorld);
        _startOutcome = start.Outcome;
        // The outcome also stands for a rejected charge (a stale session, say); only a refused one is too few points.
        _startShort = start is { Outcome: SpellCastGoalOutcome.NoActionPoints, ActionPoints: { Charge: SessionActionPointUse.Refused } };
        goal.Started = start.Outcome == SpellCastGoalOutcome.Started;
        if (start.Outcome != SpellCastGoalOutcome.Started) return start.Outcome == SpellCastGoalOutcome.TargetGone ? AiCastGoalStart.TargetGone : AiCastGoalStart.Refused;
        if (goal.Queued) { QueuedStarts++; live.Trace($"ARC-MAGIC-019 queued-start run={run} spell={goal.Spell} outcome={start.Outcome} waiting={_queue.Count}"); }
        // ARC-MAGIC-018: goal 26 turns the caster toward its target (0x42C850).
        live.Turn(start.Facing);
        live.Notice($"casting {live.SpellName(goal.Spell)}" + (_queue.Count > 0 ? $" ({_queue.Count} queued)" : ""));
        live.Trace($"ARC-MAGIC-015 goal-start run={run} spell={goal.Spell} ap={start.ActionPoints?.Charge.ToString() ?? "no round"}");
        live.Refresh();
        return AiCastGoalStart.Started;
    }

    /// <summary>The play's start (0x429F00): the target re-check, then the hero's cast eye candy, whose release frame and last frame time the goal (a dry run of the same animation gives the table its waits).</summary>
    public AiCastSwing BeginCast(int run)
    {
        if (GoalOf(run) is not { } goal || live.Session is not { } owner) return new(false);
        var now = live.NowMs;
        goal.StartMs = now;
        // ARC-MAGIC-019: before the cast eye candy is added the target is checked again (0x429F00 → 0x456A90); a failure releases at once (nothing begins, MG41) and the goal ends through the end step.
        if (owner.QuerySpellRuns()[run] is { } awaiting && !goal.Caster.TargetStillValid(awaiting)) { goal.TargetFailedAtStart = true; TargetFailedAtStart++; return new(false); }
        live.PlayCastSound(goal.Spell);
        var (animation, probe) = live.StartEyeCandy(run, goal.Spell, now);
        goal.Animation = animation;
        if (animation.Immediate) return new(false);
        // ARC-MAGIC-018: a release that launches a missile restarts the goal one pace later (0x4246E0, SM1).
        animation.PaceAfterRelease = probe.PaceAfterRelease = live.MissileArt(goal.Spell) is not null;
        long? release = null;
        long end = probe.StartMs;
        foreach (var step in probe.Advance(long.MaxValue, () => true))
        {
            if (step.Kind == EyeCandyStepKind.Release) release ??= step.AtMs;
            end = Math.Max(end, step.AtMs);
        }
        if (release is null) goal.NoRelease = true;
        goal.Played = true;
        var swing = release is { } at
            ? new AiCastSwing(true, (int)Math.Clamp(at - probe.StartMs, 1, int.MaxValue), (int)Math.Clamp(end - at, 0, int.MaxValue))
            : new AiCastSwing(true, (int)Math.Clamp(end - probe.StartMs, 1, int.MaxValue));
        goal.PlannedReleaseMs = swing.ActionFrameMs; goal.PlannedEndMs = swing.ActionFrameMs + swing.RestMs;
        return swing;
    }

    /// <summary>The play's action frame (0x42CAA0 → 0x429C40): the missile launches or the run is released; a play that never reaches its action frame releases nothing.</summary>
    public bool ActionFrame(int run) => GoalOf(run) is { NoRelease: false } goal && Release(goal, fromGate: true);

    /// <summary>The release without a play (0x429C80).</summary>
    public bool ReleaseCast(int run) => GoalOf(run) is { } goal && Release(goal, fromGate: false);

    /// <summary>The goal ended on its own (the end node 0x429CD0): the run is freed as it was, and the queue decided.</summary>
    public void Ends(int run, HeroCastEnd how)
    {
        if (GoalOf(run) is not { } goal) return;
        switch (how)
        {
            case HeroCastEnd.Refused:
                Playing = null;
                Refuse(goal.Caster, run, _startOutcome);
                if (goal.ByPlayer && _startShort) live.ShortOfActionPoints();
                DropQueue(goal.Caster, "a cast was refused at its start");
                live.Refresh();
                return;
            case HeroCastEnd.Popped when goal is { Restored: false, Animation: { Immediate: false } }:
                live.Popped(goal);
                break;
        }
        End(goal, null, endStep: how == HeroCastEnd.EndStep);
    }

    /// <summary>A cast run ended by an interrupt or a kill: the cast host frees the run and drops the queue.</summary>
    public void Interrupted(int run, string why)
    {
        if (GoalOf(run, adopt: false) is { } goal) End(goal, why);
    }

    /// <summary>The release frame (0x429C80): the target re-check and BEGIN; when it passes, the secondary cast entry's eye candy on the
    /// hero (0x456E00, 6·spell + 4). ARC-MAGIC-018: a spell whose projectile eye candy has art launches its missile instead
    /// (0x429C40), which releases when it arrives.</summary>
    private bool Release(HeroCastGoal goal, bool fromGate)
    {
        var now = live.NowMs;
        var caster = goal.Caster;
        goal.Released = true; goal.ReleasedMs = now;
        if (fromGate && live.MissileArt(goal.Spell) is { } missile)
        {
            var launched = live.LaunchMissile(caster, goal, missile, now);
            // The launch's true step restarts goal 27 one pace later (0x4246E0, delay −2).
            if (launched && goal.Animation is { } playing) playing.PaceAfterRelease = true;
            return launched;
        }
        var released = caster.Release(goal.Run);
        live.Trace($"ARC-MAGIC-015 cast-release run={goal.Run} spell={goal.Spell} begun={released?.Disposition.ToString() ?? "re-check failed"}"
            + $" failure={released?.Failure} at={now - (goal.StartMs ?? now)}ms");
        if (released is not null) live.PlaySecondaryEyeCandy(goal.Spell, goal.Run);
        // MG41 (fixed in both settings): a refused re-check freed the run, so the goal's end must not touch its slot, which another
        // cast may take before the end (a queued hero cast, an NPC's cast through the same host).
        else if (live.Session?.QuerySpellRuns()[goal.Run] is null) goal.FreedAtRelease = true;
        live.FlushLog(released is null ? "the target is no longer valid" : null);
        return released is not null;
    }

    private void End(HeroCastGoal goal, string? why, bool endStep = false)
    {
        var caster = goal.Caster;
        Playing = null;
        // The end node removes the cast eye candy (0x429CD0, 0x431A40).
        live.RemoveCastEyeCandy(goal.Run);
        var ended = goal.FreedAtRelease ? null : caster.EndGoal(goal.Run, refused: !goal.Started);
        live.Trace($"ARC-MAGIC-015 cast-end run={goal.Run} spell={goal.Spell} released={goal.Released} freed={ended?.Disposition.ToString() ?? "nothing"}"
            + (why is null ? "" : " why=" + why));
        live.FlushLog(why);
        // ARC-MAGIC-019: a goal that played its cast eye candy to the end pops (the overlay's removal answers true, 0x431A40), so the
        // next queued cast's goal starts; without cast eye candy, or after a target that failed before it, the goal ends through the
        // end step (0x90000000), and a goal cut short interrupts the caster's whole stack (0x44E2C0): both drop the queue.
        if (why is not null) DropQueue(caster, why);
        else if (goal.TargetFailedAtStart) DropQueue(caster, "the target failed before the cast eye candy (end step)");
        else if (endStep || !goal.Played) DropQueue(caster, "the cast had no eye candy (end step)");
        else StartQueued(caster);
        live.Refresh();
    }

    /// <summary>The first queued cast's goal starts (0x423D10's pop restarts it at its first node). A start refused there ends
    /// through the goal's end and the end step, which ends the caster's stack and drops the casts queued behind it. ARC-DEV-318: the queued goal is the frame
    /// beneath the popping one on the table, which steps it next; this makes it the playing goal.</summary>
    private void StartQueued(SessionSpellCaster caster)
    {
        if (_queue.Count == 0) return;
        // A caster lost meanwhile (knocked out by the release, say) kills its whole stack (0x44E2C0): no queued goal starts.
        if (live.Session?.QueryHeroLife() is not { Status.IsActive: true }) { DropQueue(caster, "the hero cannot act"); return; }
        var next = _queue[0];
        _queue.RemoveAt(0);
        if (!ReferenceEquals(next.Caster, caster)) { DropQueue(caster, "the cast host changed"); return; }
        next.Queued = true;
        Playing = next;
    }

    /// <summary>The casts queued behind a stack that ended or was interrupted never play (their runs: MG43).</summary>
    private void DropQueue(SessionSpellCaster? caster, string why)
    {
        if (_queue.Count == 0) return;
        foreach (var queued in _queue)
        {
            // A queued cast of a replaced session (a quick load) is only dropped with it.
            var freed = caster is not null && ReferenceEquals(queued.Caster, caster) && ReferenceEquals(caster.Owner, live.Session) ? caster.DropQueued(queued.Run) : null;
            live.Trace($"ARC-MAGIC-019 queued-drop run={queued.Run} spell={queued.Spell} freed={freed?.Disposition.ToString() ?? "nothing"} why={why}");
        }
        _queue.Clear();
        live.FlushLog("queued casts dropped: " + why);
    }

    /// <summary>A goal refused at its start ends through its end (0x429CD0, MG39).</summary>
    private void Refuse(SessionSpellCaster caster, int run, SpellCastGoalOutcome outcome)
    {
        var ended = caster.EndGoal(run, refused: true);
        live.Trace($"ARC-MAGIC-015 goal-refused run={run} outcome={outcome} freed={ended?.Disposition}");
        live.FlushLog(outcome switch
        {
            SpellCastGoalOutcome.NoActionPoints => "not enough action points",
            SpellCastGoalOutcome.CannotAfford => "the hero cannot afford the spell",
            SpellCastGoalOutcome.TargetGone => "the target is gone",
            SpellCastGoalOutcome.CannotTurn => "the hero cannot turn to the target",
            _ => "the cast did not start",
        });
    }
}
