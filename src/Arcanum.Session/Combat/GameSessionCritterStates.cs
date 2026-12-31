using Arcanum.Simulation;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;

namespace Arcanum.Session;

public sealed partial class GameSessionOwner
{
    /// <summary>
    /// ARC-DEV-137 (MIG13 S6, GT28–GT34): the critter-state goals an NPC's life step starts on the table, the starters' work the original does inside the damage path, the fatigue setter, the recovery
    /// event and the kill (<see cref="CritterStateRules.Decide"/>). Called by <see cref="Life"/> after the step committed, for an NPC of the active map only (its runs belong to the table of this
    /// map). A death starts dying (whose node plays the dying animation and then the pool is the viewer's), a knock-down result or lost consciousness the knock-down, a stun result the stun
    /// (a failed start, an interrupt refused by a priority-5 run, drops the stunned bit again as the damage path does), a critter that comes round the get-up (its gate: in a round only the current
    /// participant). The first step of each is 5 animation milliseconds later (GS7), when the AI host's stepper plays it.
    /// </summary>
    private void StartCritterStates(SessionLifeTarget target, LifeOutcome outcome, LifeFacts facts)
    {
        // ARC-SCRIPT-3941, ARC-SCRIPT-3952: an NPC a script destroyed (its dying script's transform) starts no goal. The original starts a hit's states before the kill, whose destroy ends them (0x423FF0), and nothing after it.
        if (!target.IsHero && ScriptDestroyed(target.Entity!)) return;
        // A life step inside a spell run (spell damage, the busy window of the spell system) cannot start a goal: the table refuses while the spell-run rules hold it. The start waits
        // for the system's end (DrainCritterStarts), as the stun's call of the starter does not fail in the original.
        if (TableBusy())
        {
            // The hero's stun does not wait: the viewer's fallback clears the bit now (a later start would run on a stale hit, ARC-DEV-187).
            if (target.IsHero && outcome.Events.HasFlag(LifeEvents.Stunned)) { ClearStun(Version, target); return; }
            if (_pendingCritterStarts.Count < MaxPendingCritterStarts) _pendingCritterStarts.Add((target, outcome, facts, _actor.Map.RuntimeMap));
            return;
        }
        var entity = target.IsHero ? AiSchedulerRules.Pc : target.Entity!;
        var table = _goals;
        var before = LifeRules.Evaluate(outcome.Before, facts);
        var fall = table.RunsOf(entity).SelectMany(run => run.Frames).FirstOrDefault(f => f.Goal == GoalType.KnockDown);
        // A death asks whether the art shows the fall, which it does once the fall's goal has started it (a critter knocked down and killed between two steps still stands); a second knock-down needs no other fall in either case.
        var lying = before.IsDead || (fall is not null && outcome.Events.HasFlag(LifeEvents.Died) ? AiExecutorRules.FallStarted(fall) : fall is not null || before.IsUnconscious);
        var start = CritterStateRules.Decide(outcome, facts, lying);
        // The damage path drops the stunned bit again when the stun did not start (a knock-down result won, the start was refused): a stun result that starts no stun run leaves no bit behind.
        var stunDropped = outcome.Events.HasFlag(LifeEvents.Stunned) && start.Kind != CritterStateKind.Stun;
        if (start.Kind != CritterStateKind.None)
        {
            // The stepped run is only marked done by the start's interrupts (a run done before the start is the host's own and is not claimed here).
            var steppedBefore = _goalStepOpen is { } open && _goals.TryGet(open, out var openRun) && openRun.Owner == entity && !openRun.Done ? open : (GoalHandle?)null;
            var started = StartGoal(new GoalStartRequest(entity, start.Plan!, start.Frame!), new CritterStatePorts(this, entity, target.IsHero));
            // The runs the start's interrupts ended (a stun the knock-down ends, the walk a stun interrupts) are the session's own ends: the host runs their end nodes (the art reset, the stun's bit).
            Unclaimed(started.Ended);
            // The run being stepped (the NPC's own step changed its own life) is only marked done by the interrupt; its close reports the end, so the host must claim it.
            if (steppedBefore is { } stepped && _goals.TryGet(stepped, out var steppedNow) && steppedNow.Done) _goalMarkedBySession.Add(stepped);
            if (!started.Started && start.Kind == CritterStateKind.Stun) stunDropped = true;
        }
        if (stunDropped) ClearStun(Version, target);
    }

    // A created critter's destroy is its removal; a placed NPC of the active map holds the destroy as a map change.
    internal bool ScriptDestroyed(string entity) =>
        SessionCreatedObject.KindOf(entity) == SessionCreatedKind.Critter && _inventory.Objects.CreatedObject(entity) is null
        || PlacedDestroyed(entity);

    // ARC-WORLD-5877: found by identity: the record of a companion carried here is on its home map.
    private bool PlacedDestroyed(string entity) => QueryObjectChange(_actor.Map, MapChangeKey.ForEntity(entity, ObjectDestroyedProperty)) == 1;

    private readonly List<(SessionLifeTarget Target, LifeOutcome Outcome, LifeFacts Facts, int Map)> _pendingCritterStarts = [];
    private const int MaxPendingCritterStarts = 256;

    /// <summary>The critter-state starts a life step asked for while the spell system held the table: run now, in order (the end of the spell system, ARC-DEV-137).</summary>
    internal void DrainCritterStarts()
    {
        if (_pendingCritterStarts.Count == 0 || TableBusy()) return;
        var pending = _pendingCritterStarts.ToArray();
        _pendingCritterStarts.Clear();
        // A start that waited is dropped when its NPC is no longer on the active map (its runs belong to the table of that map).
        foreach (var (target, outcome, facts, map) in pending)
            if (map == _actor.Map.RuntimeMap) StartCritterStates(target, outcome, facts);
    }

    /// <summary>
    /// ARC-DEV-137 (GT27, 0x427000 called by the round's participant test 0x4B7580): a round that reaches an NPC which cannot act skips its turn, and a stunned one takes 3 off the
    /// countdown of its stun run; at 0 or below the run is interrupted at level 6 (its end node clears the stunned bit and stands the critter), and that turn is still skipped. Out of a round the
    /// animation's own plays count (<see cref="AiExecutorRules"/>' stun node). A run being stepped keeps its count (the call is refused then, as any frame replacement is).
    /// The original's finder (0x44E830) reads the critter's first run only, so there an effect that plays on it from a lower slot hides the stun and no skipped turn ever counts. That is a technical bug, fixed in both
    /// rule modes (ledger R6708-2): the stun is found wherever it stands among the runs.
    /// </summary>
    [OriginalFunction(0x427000, OriginalFunctionScope.Partial)]
    internal void CountStunnedTurn(string entity)
    {
        if (_goals.RunsOf(entity).FirstOrDefault(r => r.Bottom.Goal == GoalType.AnimateStunned) is not { } run) return;
        var count = run.Bottom.Count - AiExecutorRules.StunTurnCost;
        if (count > 0)
        {
            var frames = run.Frames.SetItem(0, run.Bottom with { Count = count });
            ReplaceGoalFrames(run.Handle, frames);
            return;
        }
        var change = InterruptGoal(run.Handle, GoalInterruptRules.MaxLevel);
        Unclaimed(change.Ended);
        MarkedBySession(change.Steps);
    }

    private sealed class CritterStatePorts(GameSessionOwner owner, string entity, bool hero) : IGoalStartPorts
    {
        public bool Loading => false;
        public bool IsDestroyed(string candidate) => false;

        // The get-up's gate (0x4348E0 with cost 0): outside a round it passes, in a round only the current participant does. The other starters have no gate here: the life rules already
        // applied the stun starter's (alive, conscious, not stunned or paralysed or stoned) and the knock-down's refusals are the caller's.
        public bool GatePasses(GoalStartRequest request) =>
            request.Frame.Goal != GoalType.GetUp || owner._combat.Round is not { } round || round.Actor == (hero ? SessionCombatant.Hero : SessionCombatant.Critter(entity));
    }

    /// <summary>
    /// ARC-DEV-301: where the session tells a cast host that a critter's life step ended or detached its spell runs (set by <see cref="SessionSpellCaster"/>; none: nobody is told). The runs themselves are the host's to act on
    /// (the run rules need its world, and the session refuses a run action while they act), so the step only says which ending it calls for: <see cref="SessionSpellRunActionKind.Demaintain"/> or
    /// <see cref="SessionSpellRunActionKind.ObjectGone"/>, with the critter's entity (the hero's is the player entity).
    /// </summary>
    internal Action<SessionSpellRunActionKind, string>? CritterRunEnd { get; set; }

    /// <summary>
    /// ARC-DEV-301 (exe read 2026-11-08): the two endings of a critter's runs that the original's life paths call. The fatigue setter (0x45D5A0) takes a critter that was not unconscious to unconscious and demaintains it (0x457450: the
    /// runs it is the source of, but those of technology or with item triggers and no maintenance period, end by event); this is the same transition that fires its going unconscious (<see cref="Arcanum.Simulation.Magic.ItemSpellTriggerRules.LifeStep"/>), so a knock-out
    /// by damage that leaves the fatigue at zero, a payment or a drain counts alike. The kill (0x45DA20, after its dying script allowed it) tells the runs the critter is gone (0x459740, <see cref="SpellRunSystem.ObjectGone"/>): the runs it is the parent of end by event, those it is the source of lose the source and the active
    /// runs that name it as their other object end. A critter that both goes unconscious and dies in one step does both, in that order.
    /// A raise that passed its refusals (0x4B58C0) tells the runs the same, whether the healing leaves the critter alive or not: what was laid on the body ends, the raising run (the one in the guard) goes on (ledger R6856-1).
    /// </summary>
    // ARC-DEV-312: the kill's ending (ObjectGone) is told only once the dying script allowed the death (killRuns); the fatigue setter's demaintain comes with the damage, before the script.
    private void TellCritterRunEnds(SessionLifeTarget target, LifeOutcome outcome, LifeFacts facts, bool killRuns = true, bool demaintain = true)
    {
        if (CritterRunEnd is not { } tell) return;
        var entity = target.IsHero ? SessionEventKinds.PlayerEntity : target.Entity!;
        if (demaintain && !LifeRules.IsUnconscious(outcome.Before, facts) && LifeRules.IsUnconscious(outcome.After, facts)) tell(SessionSpellRunActionKind.Demaintain, entity);
        if (killRuns && (outcome.Events & (LifeEvents.Died | LifeEvents.Resurrected)) != 0) tell(SessionSpellRunActionKind.ObjectGone, entity);
    }
}
