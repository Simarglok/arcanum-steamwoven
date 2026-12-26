// smoke zones: as src/Arcanum.World/AreaAiHost.cs
using Arcanum.Data.Combat;
using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Party;

namespace Arcanum.World;

// What follows an attack: the attack event, the immediate AI pass after a hit or a miss, and the notices of it.
public sealed partial class AreaAiHost
{
    /// <summary>
    /// The attack event of the hero's attack on the NPC <paramref name="victim"/> (0x4A9650, <see cref="HostilityRules.AttackEvent"/>):
    /// the session's who-hit-me-last and team writes, the reaction change toward the hero, the victim's turn and its reaction to the
    /// attack (fight or flee, <see cref="MoraleRules.ReactToAttack"/>) through the setter, and the witnesses of the noise
    /// (<see cref="HostilityRules.NoiseWitnesses{T}"/>, <see cref="HostilityRules.Witness"/>). ARC-WORLD-115: the attacker's and the
    /// victim's followers are told (<see cref="TellFollowers"/>).
    /// </summary>
    /// <remarks>ARC-COMBAT-1930 (VCG9): <paramref name="loudness"/> is the weapon's (<see cref="AwarenessRules.WeaponLoudness"/>), which sets the noise radius of the witnesses; a stray strike (accidental) raises no noise.</remarks>
    public void HeroAttacked(string victim, Loudness loudness = Loudness.Normal) => AttackEvent(Pc, victim, loudness: loudness);

    /// <summary>
    /// ARC-AI-1516 (EX14, VBG5): the attack event of the hero's missile that met <paramref name="victim"/> on its way, not the aimed target: the accidental
    /// bit is set (no noise; no who-hit-me-last write and no reaction to the attack between one faction; -10 in place of the lowered reaction toward the hero).
    /// </summary>
    public void HeroStrayAttacked(string victim) => AttackEvent(Pc, victim, AttackEventFlags.Accidental);

    /// <summary>
    /// ARC-COMBAT-2164 (EX15, 0x4B3170): the attack event of the hero's attack that does not fly when the line of fire struck <paramref name="blocker"/> in place of the aimed <paramref name="aimed"/> (null: the aimed target is no critter): the
    /// aimed target's, deliberate, in the Original setting, the blocker's with the accidental bit in Steamwoven (<see cref="HostilityRules.RangedBlockerNotice"/>).
    /// </summary>
    public void HeroBlockerAttacked(string? aimed, string blocker, Loudness loudness = Loudness.Normal) => BlockerAttackEvent(Pc, aimed, blocker, loudness);

    private void BlockerAttackEvent(string attacker, string? aimed, string blocker, Loudness loudness)
    {
        var (victim, flags) = HostilityRules.RangedBlockerNotice(_session.Rules.Combat, aimed, blocker);
        if (victim is not null) AttackEvent(attacker, victim, flags, loudness);
    }

    /// <summary>
    /// ARC-DEV-281 (B08, TA16): the AI notice of an aggressive spell (0x453EE0, 0x453F20): the attack event (0x4A9650, loudness 1, no
    /// flags) of <paramref name="attacker"/> (the hero as <c>pc</c>, an NPC by its entity) on <paramref name="victim"/>, whatever the
    /// distance between them (the chain tests none for the victim's own reaction; read in the executable on 2026-11-08). A caster or a
    /// victim this host does not hold ends at the attack event's own early exits.
    /// </summary>
    public void SpellAttacked(string? attacker, string victim)
    {
        if (attacker is not null) AttackEvent(attacker, victim);
    }

    /// <summary>
    /// ARC-DEV-292: the immediate AI pass of a struck NPC (0x4A84F0, called at once from the damage step 0x4B4390 at 0x4B52FC after a critter's damage, and from the ranged and melee miss paths 0x4B30F5 and 0x4B3948): one
    /// pass of <paramref name="victim"/> through the session (<see cref="GameSessionOwner.RunAiPass"/>) with no tick and no distance test, so the NPC reacts at the hit and not at its next tick (up to 5 s later). The original calls it
    /// for an NPC victim only (object type 16: no pass for the hero) that is not dead (hit points above 0, 0x45D8D0), after the attack event (0x4A9650, so the victim already has its focus) and after the life step (a hit reaction,
    /// a stun or a fall it started stops the pass at the gate's animation test). The caller says a hit or a miss landed and the damage step ran (a refused attack, a vetoed or prevented damage reach no pass). A victim this host does
    /// not run (an NPC of a window it has not seen), the hero and a dead NPC do nothing; a pass of the victim already running here is not started again (the original has no such guard; a project choice against endless recursion).
    /// Returns whether a pass ran.
    /// </summary>
    public bool Struck(string victim)
    {
        ArgumentNullException.ThrowIfNull(victim);
        if (victim == Pc || !TryNpc(victim, out _) || Life(victim) is null || _stepping.Contains(victim) || !_striking.Add(victim)) return false;
        try
        {
            PassesRun++;
            var result = _session.RunAiPass(_session.Version, victim, this);
            Trace(victim).Struck = $"{result.Failure} gate={result.Pass?.Gate?.Stop} performed={result.Pass?.Performed}";
            return result.Failure == GameSessionFailure.None;
        }
        finally { _striking.Remove(victim); }
    }

    /// <summary>
    /// ARC-DEV-303 (RS10): the hit effect (0x4B6930 → 0x459A30) of an attack that hit a PC or NPC: the victim's entangle asks its save again through the cast host
    /// (<see cref="SessionSpellCaster.CritterHit"/>). Only a hit that reached the victim counts (<see cref="HitReached"/>); a miss, a refused attack or a shot still in flight does nothing.
    /// </summary>
    public void HitEffect(string victim, SessionAttackResult? result, int? weapon = null)
    {
        // The cast host is asked only for a hit that reached the victim: its factory rebuilds a stale host (and clears the eye candy), which a miss must not do.
        if (AttackEndOf(result) is not null) AttackEnd(_scene.Spells?.Invoke(), victim == Pc ? SessionSpellCaster.Hero : victim, result, weapon);
    }

    /// <summary>
    /// ARC-RENDER-1794 (ledger ER5): the attack end of a weapon's attack on the PC or NPC <paramref name="victim"/> (the cast host's id, <see cref="SessionSpellCaster.Hero"/> for the hero): a hit that reached the victim
    /// (<see cref="HitReached"/>) runs the damage effect with the blood of the hit, or the hit effect when no slot is positive or the hit was critical (<see cref="SessionSpellCaster.AttackEnd"/>); a miss and a refused attack do nothing.
    /// ARC-RENDER-1990: <paramref name="weapon"/> is the prototype number of the attack's weapon (null: none or unnamed), whose own hit effect, when it plays, ends the attack end before either.
    /// </summary>
    public static void AttackEnd(SessionSpellCaster? caster, string victim, SessionAttackResult? result, int? weapon = null)
    {
        if (caster is null || AttackEndOf(result) is not { } end) return;
        caster.AttackEnd(victim, end.Damage, end.Critical, weapon, result!.Corpse);
    }

    /// <summary>
    /// ARC-RENDER-2011 (ledger RH9): the NPC's weapon's own effect of <paramref name="kind"/> (<see cref="WeaponHitEffectRules.Begin"/> at the attack's start, <see cref="WeaponHitEffectRules.Swing"/> in the strike) for <paramref name="weapon"/>, the prototype
    /// number it wielded when the attack began (read before the strike, which a critical may take it out of the hand; null: none, no effect), on the NPC itself, turned to <paramref name="toward"/>, the tile it attacks (an attacker faces its target;
    /// on one tile with it, the facing it has, <see cref="FacingOf(string)"/>). The cast host is asked only for an armed attacker, since its factory rebuilds a stale host.
    /// </summary>
    private void WeaponAttackEffect(string id, int kind, int? weapon, CellCoord? toward)
    {
        if (weapon is not { } prototype || _scene.Spells?.Invoke() is not { } caster) return;
        var facing = Tile(id) is { } here && toward is { } there && AreaCombatHost.Facing(here, there) is { } turned ? turned : FacingOf(id) ?? NeighborDirection.XPlus;
        caster.WeaponAttackEffect(id, kind, prototype, GridActorMath.Octant(facing));
    }

    /// <summary>ARC-RENDER-1990: the prototype number (<see cref="CombatObjectFields.Prototype"/>) of the weapon an NPC wields now, null when it wields none or its worn items are unknown.</summary>
    private int? WieldedPrototype(string id) =>
        _scene.Combat.Worn(_session, id)?.FirstOrDefault(item => item.Slot == EquipmentSlot.Weapon && item.Entity is not null) is { Entity: not null } weapon ? weapon.Fields.Object.Prototype : null;

    /// <summary>ARC-SCRIPT-2342 (AR2): what the NPC wears on its body-armour slot now, as get armor reads it (<see cref="AreaScriptWorld.NpcBodyArmor"/>): its use art, or none when nothing is worn there; null when the combat host cannot say.</summary>
    public AreaScriptWornArmor? WornBodyArmor(string id) =>
        _scene.Combat.Worn(_session, id) is { } worn ? new(worn.Where(item => item.Slot == EquipmentSlot.Armor && item.Entity is not null).Select(item => item.Fields.Item?.UseArtFragment).FirstOrDefault()) : null;

    /// <summary>ARC-SCRIPT-3528 (MSC3): what the NPC holds on the weapon location now, as get weapon type reads it (<see cref="AreaScriptWorld.NpcWeapon"/>); null when the combat host does not know its worn items.</summary>
    public AreaScriptWielded? WieldedWeapon(string id) => _scene.Combat.Worn(_session, id) is not { } worn ? null
        : worn.FirstOrDefault(item => item.Slot == EquipmentSlot.Weapon && item.Entity is not null) is { Entity: not null } weapon ? new(true, weapon.Fields.Item?.UseArtFragment)
        // An item on the location whose fields are not read yet is left out of the worn items: it is there, its use art unknown (a broken one was taken off, as the combat reads have it).
        : _scene.Combat.HoldsUnreadWornItem(_session, id, EquipmentSlot.Weapon) ? new(true, null) : new(false, null);

    /// <summary>ARC-RENDER-1794: what the attack end reads of an attack result: the damage step the victim took (null when the hit had none or the damage fell on the attacker) and the packet's critical flag; null when the attack
    /// is no hit that reached its victim (<see cref="HitReached"/>).</summary>
    public static (AttackDamage? Damage, bool Critical)? AttackEndOf(SessionAttackResult? result) =>
        HitReached(result) ? (result!.Resolution!.Damage is { Recipient: DamageRecipient.Target } damage ? damage : null, result.Resolution.Outcome == AttackOutcome.CriticalHit) : null;

    /// <summary>ARC-DEV-303: whether an attack result is a hit that reached its victim (<see cref="VictimReached"/> with the hit or critical-hit outcome): the attack end's hit flag (0x4B6930 tests it).</summary>
    public static bool HitReached(SessionAttackResult? result) =>
        Reached(result) && result!.Resolution!.Outcome is AttackOutcome.Hit or AttackOutcome.CriticalHit;

    /// <summary>
    /// ARC-DEV-292: whether an attack result is one that reached the victim's hit or miss path (<see cref="Struck"/>): the attack was resolved (not refused), no shot is still in flight (its strike is the damage step), the victim's
    /// taking-damage script did not cancel the victim's damage step, the session's steps did not fail, and the damage to the victim was not prevented (an invulnerable one or a wall ends the damage step before the pass). A miss
    /// has no damage and always reaches it. A critical miss strikes the attacker, not the victim (ledger BP3): its pass is <see cref="SelfHitReached"/>'s, and this answer for it only tells whether the attack was resolved.
    /// </summary>
    public static bool VictimReached(SessionAttackResult? result) => Reached(result) && !result!.Corpse;

    // ARC-MAGIC-5736 (PF17): a corpse has the attack end (0x4B6930) but no pass: the damage step left at its dead test before it.
    private static bool Reached(SessionAttackResult? result) =>
        result is { Disposition: not GameSessionDisposition.Rejected, Resolution: { Refusal: AttackRefusal.None } resolution } && result.Shots.Count == 0
        && (resolution.Damage is not { Recipient: DamageRecipient.Target } ? true : !result.Vetoed && result.StepFailure == GameSessionFailure.None && resolution.Damage.Prevented == DamagePrevention.None);

    /// <summary>
    /// ARC-MAGIC-042 (T-m1, TI6): the script action attack (36, 0x447D2F): the attack event (0x4A9650) of <paramref name="attacker"/> on <paramref name="victim"/> with flags 2 (no fan-out: the attacker's and the victim's followers
    /// are not told, a PC victim does not respond and no noise is raised) and loudness 1. The victim's own reaction follows as for any attack event: an NPC victim turns, records who hit it and reacts, a PC victim only loses its concealment. A side
    /// this host does not hold ends at the event's own early exits (<see cref="AttackEventStop.Missing"/>), and an attack on itself at <see cref="AttackEventStop.Self"/>. The attacker is the host's NPC (a created critter must be synced
    /// first, <see cref="SyncCreated"/>) or companion, or (ARC-SCRIPT-1679, 0x447D2F gives the event no type test) an object the scene describes (<see cref="AreaAiScene.ObjectFacts"/>: a trap, scenery, portal or container, which makes an NPC victim fight it,
    /// <see cref="AttackEventStop.ObjectAttacker"/>; a scene without the <c>ObjectFacts</c> hook, or an id it does not describe, such as an item, ends at <see cref="AttackEventStop.Missing"/>); returns the stop of the event's plan.
    /// </summary>
    public AttackEventStop ScriptAttack(string attacker, string victim)
    {
        ArgumentNullException.ThrowIfNull(attacker); ArgumentNullException.ThrowIfNull(victim);
        AttackEvent(attacker, victim, AttackEventFlags.NoFanOut);
        return Enum.TryParse<AttackEventStop>(Trace(victim).Event, out var stop) ? stop : AttackEventStop.None;
    }

    internal void AttackEvent(string attacker, string victim, AttackEventFlags flags = AttackEventFlags.None, Loudness loudness = Loudness.Normal)
    {
        var plan = HostilityRules.AttackEvent(this, attacker, victim, flags);
        Trace(victim).Event = $"{plan.Stop}";
        // ARC-WORLD-1162 (SWB18c, HS13): a sleeping victim is woken (the re-seat) whatever the exits after it say.
        // The facts of a seated sleeper say it is not drawn, so the plan above stopped at VictimGone: once the wake took the flag away the event is asked again, as the original's later tests read the cleared flags.
        if (plan.WakesVictim && WakeFromBed(victim)) { plan = HostilityRules.AttackEvent(this, attacker, victim, flags); Trace(victim).Event = $"{plan.Stop}"; }
        if (plan.Stop is AttackEventStop.Missing or AttackEventStop.VictimProtected or AttackEventStop.VictimDead or AttackEventStop.VictimGone
            or AttackEventStop.VictimDecoy or AttackEventStop.VictimWall or AttackEventStop.Self) return;
        // ARC-WORLD-115: the attacker's followers first, right after the early exits (0x4A9B80, side attacker, the victim the other).
        // ARC-AI-5476: both sides are told with the event's accidental bit (the calls 0x4A97D6 and 0x4A988C): the follower rule does nothing for a stray hit.
        var accidental = flags.HasFlag(AttackEventFlags.Accidental);
        if (plan.TellsAttackerFollowers) TellFollowers(attacker, victim, FollowerSide.Attacker, accidental);
        // ARC-AI-1517 (HS14, VBG6, 0x4A9650 → 0x45EE30): the victim's PC leader (or the victim), when concealed, and all its followers stop prowling, whoever attacks:
        // the hero and the followers in its follower list when the victim is the hero or a follower of it (a victim of no PC group holds no concealment here).
        // The clear's level-5 interrupts (0x45EE90) come before the responses below: the session tells them at the write (ARC-COMBAT-4101, ARC-COMBAT-4112).
        if (plan.LosesConcealment is not null) _session.EndConcealmentForAttackEvent(_session.Version, Combatant(victim)!);
        // ARC-MAGIC-1142 (HS14, 0x4A9650 at 0x4A983D): the NPC victim loses the kill-on-sight override (NPC flag 0x800) before the PC victim's response, whoever it was given by (a charm, the data).
        if (plan.ClearsKosOverride) ClearKosOverride(victim);
        // A PC victim responds to its attacker (0x4A9AD0, PcResponds). ARC-COMBAT-3609: the viewer starts the attack once it has applied the notices before this one (the hit's own) and asks again then
        // (HeroMayAttackBack).
        if (plan.PcVictimResponds && PcResponds(attacker, mayTakeTurn: true)) _notices.Add(new(AreaAiNoticeKind.HeroAttacksBack, attacker, Pc));
        // ARC-WORLD-115: then the victim's followers (side victim, the attacker the other), before the noise.
        if (plan.TellsVictimFollowers) TellFollowers(victim, attacker, FollowerSide.Victim, accidental);
        if (plan.RaisesNoise) Witnesses(attacker, victim, loudness);
        // ARC-TECHNOLOGY-1619 (VB2-2 gap d, 0x4A9650 → 0x4AABE0): an NPC victim of an object that is no critter (a trap's shooter) is asked into COMBAT_FOCUS on it, with no alert sound, and the event returns.
        if (plan.VictimFightsObject) { SetDanger(victim, DangerState.CombatFocus, attacker); return; }
        if (plan.Stop != AttackEventStop.None) return;
        _session.ApplyAttackEvent(_session.Version, new SessionAttackEventRequest { Attacker = Combatant(attacker)!, Victim = victim, Plan = plan });
        if (plan.TurnsVictim) StartTurn(victim, attacker);
        if (plan.Reaction is AttackReactionChange.Deliberate or AttackReactionChange.Accidental && attacker == Pc && ReactionFacts(victim) is { } facts && Row(victim) is { } row)
            _session.ReactToPcHit(_session.Version, victim, facts.Npc, facts.Pc, new(row.FollowerHitReaction, row.HostileReaction), deliberate: plan.Reaction == AttackReactionChange.Deliberate);
        if (plan.Reaction is AttackReactionChange.FollowerDeliberate or AttackReactionChange.FollowerAccidental && attacker == Pc)
            HitFollower(victim, plan.Reaction == AttackReactionChange.FollowerDeliberate);
        if (plan.ReactsToAttack) React(victim, attacker);
    }

    // ARC-AI-1585 (0x413DF0): the accidental-attack line range, messages 0x8FC..0x95F.
    private static readonly LoyaltyLines AccidentalAttackLines = new(2300, 2399);

    /// <summary>
    /// ARC-AI-1515 (attack event 0x4A9650, the follower branch of a PC attacker, VBG4): the hero hit its direct follower. A deliberate hit changes the
    /// reaction by AI parameter 9 (<see cref="GameSessionOwner.ReactToPcHit"/>, ARC-WORLD-021's profile: added in the Original setting, taken in Steamwoven; an accidental one
    /// changes nothing); then the follow check runs with the follower limit ignored (<see cref="GameSessionOwner.CheckFollowerAfterHit"/>, 0x4AD950): a refusal makes the
    /// follower leave and sets NPC flag 0x20 (JILTED) and it says the refusal line of its reason (ARC-AI-1585: through <see cref="FollowerSpeaks"/>; the range is also traced), and a follower that stays (the check passed, or the leave was refused) says the accidental-attack line (lines 2300-2399) one time in three
    /// (0x413DF0, through <see cref="FollowerSpeaks"/>) when it is active (0x45D790; the can-speak test 0x4AD800 with flag 1 is the speaker's: its tail skips the combat focus and the interrupt, <see cref="Arcanum.Simulation.Reaction.CanSpeakRules.Tail"/>). The leave is seen by
    /// <see cref="ObserveLeaves"/> at the next look. Without the check's facts (the scene gives none) only the reaction changes.
    /// </summary>
    [OriginalFunction(0x413DF0, OriginalFunctionScope.Partial)]
    internal void HitFollower(string victim, bool deliberate)
    {
        var changed = false;
        if (deliberate && ReactionFacts(victim) is { } facts && Row(victim) is { } row)
        {
            var hit = _session.ReactToPcHit(_session.Version, victim, facts.Npc, facts.Pc, new(row.FollowerHitReaction, row.HostileReaction), deliberate: true);
            changed = hit.Adjustment is { Delta: not 0 };
        }
        if (_scene.FollowFacts?.Invoke(victim) is not { } consent)
        {
            Trace(victim).FollowerHit = $"{(deliberate ? "deliberate" : "accidental")} reaction-changed={changed} follow check: no facts";
            return;
        }
        // ARC-WORLD-2543: the mind-control bits are the controller record's.
        var result = _session.CheckFollowerAfterHit(_session.Version, victim, WithMindControl(consent, victim));
        string outcome;
        if (result.Left && result.RefusalLines is { } lines)
        {
            var speaks = Active(victim);
            outcome = $"left jilted, {(speaks ? $"refusal lines {lines.First}-{lines.Last}" : "inactive: no refusal line")} ({result.Consent})";
            // ARC-AI-1585 (0x413A90): the refusal line of the reason is said (the viewer's line pick: its own draw of 0x413DF0's family, 0x418780).
            if (speaks) Speak(victim, lines);
        }
        else if (result.Disposition == GameSessionDisposition.Rejected) outcome = $"check refused ({result.Failure})";
        else
        {
            // The original draws on every stay (0x4CEF00) and tests the can-speak only after a hit of 1 (its line pick's own draw is not made: no line text is loaded).
            var rolled = result.Consent is not null && _session.AiRolls.Roll(AiRollPurpose.FollowerHitLine, 1, 3) == 1;
            var speaks = rolled && Active(victim);
            outcome = $"stays ({(result.Consent is { } reason ? reason.ToString() : "no check")}{(result.LeaveRefused ? ", leave refused" : "")})"
                + (speaks ? ", accidental-attack lines 2300-2399" : "");
            // ARC-AI-1585 (0x413DF0): the accidental-attack line, a random one of the lines 2300-2399.
            if (speaks) Speak(victim, AccidentalAttackLines);
        }
        Trace(victim).FollowerHit = $"{(deliberate ? "deliberate" : "accidental")} reaction-changed={changed} follow check: {outcome}";
        ObserveLeaves();
    }

    // The attack event's clear of NPC flag 0x800 on the victim (0x406D40 of field 0x118): the session's NPC flag layer takes it off the data's value; a victim without the bit writes nothing.
    private void ClearKosOverride(string victim)
    {
        if (Fields(victim)?.Npc is not { } fields) return;
        var data = (fields.Flags & KosOverrideNpc) != 0;
        _session.WriteObjectFlag(_session.Version, victim, SessionObjectFlagField.Npc, unchecked((int)KosOverrideNpc), false, data);
    }

    /// <summary>
    /// ARC-AI-1527 (0x4B6B90 → 0x4AE9E0, the end of one attack): the combat taunt of the PC's followers. <see cref="FollowerRules.TauntKindOf"/> asks the kind of the attack's facts; then
    /// <see cref="FollowerRules.Taunt"/> draws (half the time none) one of the PC's following followers, in the party's order (a follower this host does not resolve is a null entry, FO17), which says its line
    /// through <see cref="FollowerSpeaks"/>. Returns the comment chosen, or null. The facts' setting is the "combat taunts" option; the attacker is the hero.
    /// </summary>
    public FollowerComment? AttackEnded(TauntFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        if (FollowerRules.TauntKindOf(facts) is not { } kind) return null;
        var followers = _session.QueryParty().Followers.Where(f => f.Standing == CompanionStanding.Following).Select(f => Find(f.Entity)).ToArray();
        if (FollowerRules.Taunt(kind, followers, _session.AiRolls) is not { } comment) return null;
        Speak(comment.Speaker, comment.Lines);
        return comment;
    }

    /// <summary>
    /// ARC-AI-1527 (0x4AEAB0, from the damage step 0x4B4390): a critter that took <paramref name="hitPointsBefore"/> − <paramref name="hitPointsAfter"/> hit points of <paramref name="maximum"/> in a hit says its near-death
    /// line when it is a follower of the PC and its hit-point percent fell from 20 or more to below (<see cref="FollowerRules.NearDeathOfHit"/>, a killed critter says nothing: FO16). Returns the comment, or null.
    /// </summary>
    public FollowerComment? Hurt(string critter, int hitPointsBefore, int hitPointsAfter, int maximum, bool died)
    {
        ArgumentNullException.ThrowIfNull(critter);
        if (critter == Pc || !_session.QueryCompanion(critter).LedByPc) return null;
        if (FollowerRules.NearDeathOfHit(critter, true, hitPointsBefore, hitPointsAfter, maximum, died) is not { } comment) return null;
        Speak(comment.Speaker, comment.Lines);
        return comment;
    }

    /// <summary>
    /// ARC-DEV-193: the dialog reply step's hostile check (0x413130 → 0x45D8D0, 0x4AE120; ledger HR1–HR3): the speaker is alive (a critter this
    /// host does not know counts as not alive, as the original's null object does) and the AI turns kill-on-sight toward the hero now
    /// (<see cref="HostilityRules.KillOnSight"/>; the will-kos script is asked through <see cref="AllowsKillOnSight"/>).
    /// </summary>
    public bool HostileToHero(string npc)
    {
        ArgumentNullException.ThrowIfNull(npc);
        return Find(npc) is { Dead: false } && HostilityRules.KillOnSight(this, npc, Pc, _session.Rules.Combat) != Arcanum.Simulation.Ai.KillOnSight.No;
    }

    // The reaction to an attack (0x4AA620 with the should-flee of 0x4AB2A0): a weighed reaction asks the setter; a surrendered NPC that keeps its surrender to another source runs the flee goal
    // away from the new attacker (0x434980, ARC-AI-1521, VBG10); every NPC that is not dead then enters a running round (0x4B7E00).
    private void React(string npc, string attacker)
    {
        var reaction = MoraleRules.ReactToAttack(this, npc, attacker, _session.AiRolls, _session.Rules.Combat).Reaction;
        Trace(npc).Reaction = $"{reaction.Step} {reaction.Request}";
        switch (reaction)
        {
            case { Step: AttackReactionStep.Weigh, Request: { } state, Target: { } target }:
                SetDanger(npc, state, target);
                break;
            case { Step: AttackReactionStep.FleeGoal }:
                // The starter's own gate, level-3 interrupt and duplicate test are the table's (Started); its answer is not read by the reaction.
                // ARC-UI-2079: the surrendered NPC's fleeing line (0x413EA0, speaker the NPC, listener the new attacker) comes before the starter, as the callback 0x5F8488 does in the original.
                Bark(npc, FleeBarkLines, attacker);
                Started(npc, RunOf(npc), AiExecutorRules.StartFlee(this, npc, attacker, RunOf(npc)));
                break;
        }
        if (reaction.JoinsRound) JoinRound(npc);
    }
}
