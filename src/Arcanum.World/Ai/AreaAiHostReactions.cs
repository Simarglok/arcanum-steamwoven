// smoke zones: as src/Arcanum.World/Ai/AreaAiHost.cs
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Reaction;
using Arcanum.Simulation.Goals;

namespace Arcanum.World;

// How NPCs react to spells, scripts, crimes and kills, and what they think of another critter.
public sealed partial class AreaAiHost
{
    /// <summary>
    /// ARC-AI-1513 (ledger VB2-7): set no-flee (0x4AF1D0) as the move-away goal's nodes ask it: the session first stops the fleeing (FLEE to NONE through the setter) and sets NO_FLEE in one revision; an NPC that was
    /// in FLEE has its flee runs ended (the interrupt of 0x4AF170, which the original runs in the FLEE state only). Not run for the hero or an NPC the session does not know.
    /// </summary>
    public void SetNoFlee(string id)
    {
        if (id == Pc) return;
        var fleeing = _session.QueryDanger(id).State == DangerState.Flee;
        var result = _session.SetNoFlee(_session.Version, id, SetterFacts(id));
        if (fleeing && result.Failure == GameSessionFailure.None) InterruptFleeRuns(id);
    }

    /// <summary>ARC-AI-1513: the flee-goal interrupt of stop fleeing (0x44E4D0, goal 25) for the start of mind control, which has set no-flee through the session: every run of the NPC whose bottom or top goal is flee ends. False: the NPC is not run here.</summary>
    public bool SpellEndFleeGoals(string npc)
    {
        if (npc == Pc || !TryNpc(npc, out _)) return false;
        InterruptFleeRuns(npc);
        return true;
    }

    // The flee runs end at level 6. While the spell system holds the table (the start of mind control runs inside a spell run) the session refuses the interrupt: the NPC waits and its runs end when the table frees,
    // at the next step of this host (DrainFleeInterrupts).
    private readonly HashSet<string> _fleeInterruptsPending = [];

    private void InterruptFleeRuns(string npc)
    {
        _fleeInterruptsPending.Remove(npc);
        foreach (var run in RunsOf(npc).Where(r => !AiExecutorRules.IsOverlayRunGoal(r.Bottom.Goal) && (r.Bottom.Goal == GoalType.Flee || r.Frames[^1].Goal == GoalType.Flee)).ToArray())
        {
            var change = _session.InterruptGoal(run.Handle, GoalInterruptRules.MaxLevel);
            if (change.Failure == SessionGoalFailure.PassInProgress) _fleeInterruptsPending.Add(npc);
            else EndNodes(change.Steps);
        }
    }

    private void DrainFleeInterrupts()
    {
        if (_fleeInterruptsPending.Count == 0) return;
        foreach (var npc in _fleeInterruptsPending.ToArray()) InterruptFleeRuns(npc);
    }

    // ARC-MAGIC-035: the interrupt of the helpers 0x44E050 and 0x44E4D0 ends only the runs that test true, not every run of the NPC (an eye candy or a burning run beside it is left): each at the level, with its end nodes.
    private bool InterruptRunsWhere(string npc, int level, Func<GoalRun, bool> test)
    {
        var ended = false;
        foreach (var run in RunsOf(npc).Where(r => !AiExecutorRules.IsOverlayRunGoal(r.Bottom.Goal) && test(r)).ToArray())
        {
            var change = _session.InterruptGoal(run.Handle, level);
            EndNodes(change.Steps);
            ended |= change.Succeeded;
        }
        return ended;
    }

    // ---- the social flags of a spell (ARC-MAGIC-035, MA-4: the steps 0x454A10 calls; ledger SO1 to SO8) ----

    /// <summary>
    /// ARC-MAGIC-035: the reaction change of an NPC this host runs toward the hero (0x4C0DE0: <see cref="GameSessionOwner.AdjustReaction"/> with the NPC's and the hero's facts). False: the NPC is not run
    /// here, no facts are known, or the session refused (the cast host logs it).
    /// </summary>
    public bool SpellReaction(string npc, int delta)
    {
        if (npc == Pc || !TryNpc(npc, out _) || ReactionFacts(npc) is not { } facts) return false;
        var result = _session.AdjustReaction(_session.Version, npc, facts.Npc, facts.Pc, delta);
        Trace(npc).Setter = $"spell reaction {delta} {result.Disposition} {result.Failure}";
        return result.Failure == GameSessionFailure.None;
    }

    /// <summary>What one guard witness did (<see cref="AreaAiHost.GuardWitnesses"/>): who, whether its reaction was lowered and whether the attack event ran on it.</summary>
    public sealed record GuardWitnessReport(string Witness, bool ReactionLowered, bool Attacked, bool Shouted);

    /// <summary>
    /// ARC-AI-2084 (ledger GW1-GW8, the guard witness rule): the NPCs near an object that guard it or are guards see or hear an act of the hero (or of an NPC a player character leads) on it. The callers are the damage step of an attack
    /// on a portal, container or scenery (loud; <see cref="GuardWitnessMode.Done"/> when it broke, else <see cref="GuardWitnessMode.Attempt"/>), the pick-locks skill (silent; done when it opened the lock, attempt when it failed; only for a locked
    /// object) and a spell that clears a lock flag (loud, done). <paramref name="guarded"/> is the object's entity id (the script's extra object), <paramref name="objectType"/> its type (1 portal, 2 container, 3 scenery, any other returns), <paramref name="notifyNpc"/>
    /// the portal's or container's notify NPC (0 returns) and <paramref name="at"/> its tile. Each NPC in the square of half-size 10 around it, in scan order, qualifies when its name number equals the notify NPC (-1 for scenery) or it is a guard,
    /// and it is neither dead nor mind-controlled; it must see the actor, else hear it at <paramref name="loudness"/>; its catching-thief script (<see cref="AreaAiScene.GuardCatchingThief"/>) must run the default. The effects are
    /// <see cref="GuardWitnessRules.Plan"/>'s: the attack event of the actor on the witness, or (an awake witness of an attempt) its reaction -20 toward the hero, the attack event when its effective reaction is then at most AI parameter 10, and
    /// its line 4000-4099 (the active test, a callback) with the <b>actor</b> as listener. No hero-only gate. NOT READY: the viewer picks the line's gender pair from the hero's, not the actor's; the reaction's clamp is the session's.
    /// </summary>
    /// <remarks>The rule is 0x4AEE50 (<see cref="GuardWitnessRules"/> holds its marked, map-free part).</remarks>
    public IReadOnlyList<GuardWitnessReport> GuardWitnesses(string actor, string guarded, int objectType, int notifyNpc, CellCoord at, GuardWitnessMode mode, Loudness loudness)
    {
        ArgumentNullException.ThrowIfNull(actor); ArgumentNullException.ThrowIfNull(guarded);
        if (GuardWitnessRules.Key(objectType, notifyNpc) is not { } key || actor != Pc && PcLeader(actor) is null) return [];
        var reports = new List<GuardWitnessReport>();
        foreach (var witness in SquareAt(at, GuardWitnessRules.Radius).Distinct())
        {
            if (witness == Pc || !TryNpc(witness, out var npc) || Find(witness) is not { } facts
                || !GuardWitnessRules.Qualifies(key, AreaUseScriptHost.NameOf(_session, npc.Row), facts.Guard, facts.Dead, facts.MindControlled)) continue;
            if (!(See(witness, actor).Perceived || Hear(witness, actor, loudness).Perceived)) continue;
            if (!_scene.GuardCatchingThief(witness, actor, guarded)) continue;
            var plan = GuardWitnessRules.Plan(mode, facts.Asleep);
            var lowered = plan.ReactionDelta != 0 && SpellReaction(witness, plan.ReactionDelta);
            var attacks = plan.AttackEvent
                || plan.ChecksReaction && StandardReaction(witness) is { } reaction && Row(witness) is { } row && reaction <= row.HostileReaction;
            if (attacks) AttackEvent(actor, witness, loudness: loudness);
            if (plan.Shouts) Bark(witness, GuardWitnessRules.ShoutLines, actor);
            Trace(witness).Setter = $"guard witness of {guarded} mode={mode} lowered={lowered} attacked={attacks}";
            reports.Add(new(witness, lowered, attacks, plan.Shouts));
        }
        return reports;
    }

    /// <summary>
    /// ARC-SCRIPT-1163 (E5-a, ledger NS2): a script's set reaction (30, <paramref name="set"/>: the delta from the NPC's standard reaction to <paramref name="value"/>) or adjust reaction (31, the delta <paramref name="value"/>) of an NPC this host runs toward the hero, through the
    /// reaction change (0x4C0DE0, <see cref="GameSessionOwner.AdjustReaction"/> / <see cref="GameSessionOwner.SetReaction"/>) with the NPC's and the hero's facts. Answers what happened for the viewer's trace.
    /// </summary>
    public string ScriptReaction(string npc, int value, bool set)
    {
        if (npc == Pc || !TryNpc(npc, out _)) return "not an NPC of the shown map";
        if (ReactionFacts(npc) is not { } facts) return "no reaction facts";
        var result = set ? _session.SetReaction(_session.Version, npc, facts.Npc, facts.Pc, value) : _session.AdjustReaction(_session.Version, npc, facts.Npc, facts.Pc, value);
        var what = $"{(set ? "set" : "adjust")} reaction {value} {result.Disposition} {result.Failure}";
        Trace(npc).Setter = what;
        return what;
    }

    /// <summary>
    /// ARC-MAGIC-035: peace (0x4AA300) of an NPC with the side of <paramref name="with"/> (an animal's charm): the session's peace (focus and last attacker cleared, the danger state NONE, the followers' lists), then the host's
    /// part of it. ARC-AI-1522 (ledger VB2-3): the head is the leader of <paramref name="with"/> (the hero for a follower of the hero), else <paramref name="with"/> itself; the NPC's attack run (goal 18 or 19) whose target is the head
    /// or anyone led by it is interrupted at level 5 (0x44E050), and for a head with followers (the hero's party) each follower's attack run at the NPC itself is interrupted at level 5 too (0x44E0E0, after the follower forgot the NPC).
    /// False: the NPC is not run here or the session refused.
    /// </summary>
    public bool SpellPeace(string npc, string with)
    {
        if (npc == Pc || !TryNpc(npc, out _) || Combatant(with) is not { } other) return false;
        var result = _session.MakePeace(_session.Version, new SessionPeaceRequest { Entity = npc, Other = other, Facts = OrderFacts(npc) });
        Trace(npc).Setter = $"spell peace {with} {result.Disposition} {result.Failure}";
        if (result.Failure != GameSessionFailure.None) return false;
        // 0x4AA300 and its interrupt 0x44E050 both read the chain's player character (0x45DDA0).
        var head = PcLeader(with) ?? with;
        InterruptRunsWhere(npc, 5, r => r.Bottom is { Goal: GoalType.Attack or GoalType.AttemptAttack, Target: { } at } && (at == head || PcLeader(at) == head));
        if (result.Steps.Count > 0)
            foreach (var follower in result.Steps[0].Followers)
                InterruptRunsWhere(follower, 5, r => r.Bottom is { Goal: GoalType.Attack or GoalType.AttemptAttack, Target: { } at } && at == npc);
        return true;
    }

    /// <summary>ARC-MAGIC-035: flee (0x4AF130): the danger setter asked for FLEE from <paramref name="from"/>, with the NPC's own facts. False: the NPC is not run here or the setter refused.</summary>
    public bool SpellFlee(string npc, string from)
    {
        if (npc == Pc || !TryNpc(npc, out _)) return false;
        var result = SetDanger(npc, DangerState.Flee, from);
        return result.Failure == GameSessionFailure.None;
    }

    /// <summary>
    /// ARC-MAGIC-035: stop fleeing (0x4AF170): an NPC in FLEE goes to NONE through the setter, then every run of the NPC whose bottom or top goal is flee (25) is ended at level 6
    /// (the helper 0x44E4D0; an eye candy or a burning run is left). Both steps are the FLEE state's only (<see cref="MoraleRules.StopFleeing"/>, issue #1595): an NPC in another state keeps its flee runs.
    /// False: the NPC is not run here or the session refused.
    /// </summary>
    public bool SpellStopFleeing(string npc)
    {
        if (npc == Pc || !TryNpc(npc, out _)) return false;
        // The state is read before the setter: 0x4AF170 does everything inside its FLEE branch.
        var stop = MoraleRules.StopFleeing(new HostilityCritter { Id = npc, Kind = HostilityKind.Npc }, _session.QueryDanger(npc).State);
        var result = _session.StopFleeing(_session.Version, npc, SetterFacts(npc));
        // The flee goals end whatever the setter did (0x4AF170 calls 0x44E4D0 after it), so a refused setter does not keep them: only the runs whose bottom or top goal is 25 end, at level 6.
        if (stop.InterruptsFleeGoals) InterruptFleeRuns(npc);
        return result.Failure == GameSessionFailure.None;
    }

    /// <summary>
    /// ARC-AI-1134 (ledger DY3, DY7): the kill notification (0x4AA1B0) of an NPC whose death the session processed (<see cref="GameSessionOwner.KillNotice"/>, after the combat focus := killer):
    /// <see cref="MoraleRules.KillNotification"/> over this host's world (the victim stops fleeing; for a PC killer, the live NPCs of the victim's faction in the 7 × 7 square centred on the killer whose combat focus is the killer start backing off) applied in one
    /// revision, then, when the victim was in FLEE, every run of the victim whose bottom or top goal is flee ends at level 6 (the stop-fleeing helper's interrupt, as <see cref="SpellStopFleeing"/>). False: the victim is not run here, or the world
    /// no longer knows it, or the session refused the plan.
    /// </summary>
    public bool NoticeKill(string victim, string? killer)
    {
        if (victim == Pc || !TryNpc(victim, out _)) return false;
        // A fall the kill cut is the death's from now on, so a raise before the next look at the art stands the NPC up.
        _ = ArtOf(victim);
        ReleaseBed(victim);
        if (Find(victim) is null) return false;
        var plan = MoraleRules.KillNotification(this, victim, killer);
        var result = _session.ApplyKillNotification(_session.Version, new SessionKillNotificationRequest
        {
            Victim = SessionCombatant.Critter(victim), Plan = plan, VictimFacts = SetterFacts(victim),
        });
        // Only a victim that was in FLEE loses its flee runs (the plan read the state before the session applied it).
        if (plan.VictimStopsFleeing.InterruptsFleeGoals) InterruptFleeRuns(victim);
        return result.Failure == GameSessionFailure.None;
    }

    /// <summary>One faction (0x45D110) as far as this host knows: the hero and every critter whose chain of leaders reaches it; two NPCs under the same player character, one the other's leader,
    /// or two followers of one leader (ARC-WORLD-1840: NPC leaders too); else one non-zero faction. ARC-AI-5461: the hero and an NPC also when a reputation the hero
    /// holds now grants the NPC's faction (0x4C21E0); two NPCs never ask it, the hero's companions included.</summary>
    public bool FactionSame(string a, string b)
    {
        if (a == b) return a != Pc;
        if (a == Pc || b == Pc)
        {
            var other = a == Pc ? b : a;
            return PcLeader(other) == Pc || Faction(other) is { } granted && _session.HeroGrantedFaction(granted);
        }
        if (PcLeader(a) is { } pa && pa == PcLeader(b)) return true;
        var la = Leader(a);
        var lb = Leader(b);
        if (la == b || lb == a || la is not null && la == lb) return true;
        return Faction(a) is { } fa && fa != 0 && fa == Faction(b);
    }

    /// <summary>ARC-UI-109 (ledger OH11): the standard effective reaction (0x4C0CC0) of one NPC toward the hero, as the hovered critter's window
    /// shows it; null for an NPC this host holds no reaction facts of.</summary>
    public int? StandardReaction(string npc) =>
        ReactionFacts(npc) is { } facts ? _session.QueryReaction(npc, facts.Npc, facts.Pc).View?.Effective : null;

    /// <summary>ARC-UI-109 (ledger OH11): how well the hero hides from one NPC, as the hovered critter's window reads it while the hero is
    /// concealed (0x553F70): the sight check of the NPC toward the hero (0x4AF260), else the smaller of its excess and the hearing check with
    /// the silent loudness (0x4AF470); 0 means seen. A sleeping NPC that would see the hero counts as 1. The excess is the checks' own
    /// (<see cref="AwarenessRules.NotPerceived"/> for an NPC that cannot perceive).</summary>
    public int SneakExcess(string npc) => HoverSneakExcess(See(npc, Pc).Excess, () => Hear(npc, Pc, Loudness.Silent).Excess, ObserverFound(npc)?.Asleep == true);

    /// <summary>The window's combination of the two checks (<see cref="SneakExcess"/>), which reads the hearing check only when the sight check
    /// fails.</summary>
    public static int HoverSneakExcess(int sight, Func<int> hearing, bool asleep)
    {
        ArgumentNullException.ThrowIfNull(hearing);
        var excess = sight == 0 ? 0 : Math.Min(hearing(), sight);
        return asleep && excess == 0 ? 1 : excess;
    }

    public int HostilityReaction(string npc, string pc)
    {
        if (ReactionFacts(npc) is not { } facts) return 0;
        var query = _session.QueryReaction(npc, facts.Npc, facts.Pc, ReactionQuery.Hostility);
        return query.View?.Effective ?? 0;
    }

    /// <summary>ARC-AI-2821 (0x4AE120, ledger TQ14): the will-KOS script (point 22) of the NPC with the candidate as the triggerer; its "skip default" vetoes the kill-on-sight (<see cref="AreaAiScene.WillKos"/>). Every kill-on-sight evaluation asks it: target finding, the dialog start and the dialog reply step.</summary>
    public bool AllowsKillOnSight(string npc, string candidate) => _scene.WillKos(npc, candidate);

    private (ReactionNpcFacts Npc, ReactionPcFacts Pc)? ReactionFacts(string npc)
    {
        if (Fields(npc) is not { Npc: { } fields } stored || Build(npc) is null || AreaReactionFacts.Npc(_session, npc, stored) is not { } facts) return null;
        // ARC-AI-5475 (0x4C1500 → 0x4C1AC0): the reputation effects tied to the NPC's origin and faction, read as the dialog reads them.
        var (origin, faction) = AreaConversationHost.ScopeNow(_session, new SessionMapId(_scene.RuntimeMap), npc, (fields.Origin, fields.Faction));
        if (_session.QueryHeroReactionFacts(origin, faction) is not { } pc) return null;
        return (facts, pc);
    }
}
