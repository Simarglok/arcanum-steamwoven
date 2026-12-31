namespace Arcanum.Simulation.Combat;

/// <summary>
/// The two combat rule settings of owner decision D8: <see cref="Steamwoven"/> (the original with the recorded D2
/// fixes, the default) and <see cref="Original"/> (the retail 1.0.7.4 behaviour, bugs included). Each switch is one
/// bug of the original game that the attack resolver or the turn-based round touches, confirmed in the original executable and recorded in
/// docs/research/npc-combat-ai-plan.md#anomaly-decisions. Where only the reconstruction read differently (A1, A3, A4,
/// A5, A8) there is no switch: both settings behave as the original there. The profile holds no state, so it may change between attacks.
/// </summary>
public sealed record CombatAnomalyProfile
{
    /// <summary>
    /// Stable setting name, <c>steamwoven</c> or <c>original</c>. It identifies only the two built-in settings; a
    /// profile changed with <c>with</c> is a custom mix and should get its own name.
    /// </summary>
    public required string Name { get; init; }

    /// <summary>A2: the bed's −30 invocation modifier is counted twice (−60).</summary>
    public bool InvocationModifierCountedTwice { get; init; }

    /// <summary>
    /// A6: AC-adjustment effects apply to the whole armour class and the effective AcAdjustment stat, which already
    /// carries them, is added on top (see <see cref="AttackRules.ArmorClass"/>).
    /// </summary>
    public bool ArmorClassEffectsCountedTwice { get; init; }

    /// <summary>
    /// A7: a critical self-hit rolls the critical-hit procedure twice (in the critical-miss branch and again when the
    /// damage is applied); the flags of both rolls add up.
    /// </summary>
    public bool CriticalSelfHitRolledTwice { get; init; }

    /// <summary>A10: the backstab damage bonus also applies when a critical miss turns the attack on the attacker.</summary>
    public bool BackstabDamageOnSelfHit { get; init; }

    /// <summary>
    /// A9: when the skip loop of the next subturn runs past the last participant, the new round's first subturn is started
    /// twice (its action points granted and, for an NPC, its heartbeat script and AI run twice).
    /// </summary>
    public bool FirstSubturnStartedTwice { get; init; }

    /// <summary>
    /// A11: the stalled-actor check keeps the previous actor's action points as the reference when the actor changes, so
    /// the new actor's second check compares its action points with another critter's (see <see cref="TurnBasedStall{TActor}"/>). The same switch keeps the original's global stalled flag: it stays set when
    /// another actor is checked and is spent on whoever is current when the turn event's handler runs; without it the flag belongs to the actor it was set for (ARC-DEV-136, goal-table.md GT23, GT24).
    /// </summary>
    public bool StallCheckKeepsPreviousActionPoints { get; init; }

    /// <summary>
    /// A12: when an overexertion knocks the local PC out, its subturn ends at once and the next participant's subturn
    /// starts, and the overexertion then sets the action points, now the next participant's, to 0.
    /// </summary>
    public bool OverexertionKnockoutClearsNextActionPoints { get; init; }

    /// <summary>
    /// AW13 and AW14 (owner decision 2026-10-20): a corner step of a line of fire sums both routes around the corner, so the corner
    /// tile's cover counts twice, and the last step also skips the side tiles' objects (see <see cref="LineOfFireRules.StepCost{TObject}"/>);
    /// on a sound line the corner tile's soundproofing counts twice (see <see cref="Ai.AwarenessRules.SoundStepCost{TObject}"/>).
    /// </summary>
    public bool CornerStepCountsBothRoutes { get; init; }

    /// <summary>
    /// CL4 (owner decision 2026-10-20): a surrender leaves combat mode and then writes back critter flags read before, so the
    /// combat-mode bit is set again while the rest of leaving combat mode (the target unlock) stays done. Read by the session's
    /// danger setter (<c>GameSessionOwner.SetDangerState</c>, ARC-WORLD-079), which applies <see cref="Ai.DangerTransition.LeavesCombatMode"/>.
    /// </summary>
    public bool SurrenderKeepsCombatModeFlag { get; init; }

    /// <summary>
    /// FO14 (owner decision 2026-10-21): the setter keeps the target lock when it applies a state other than COMBAT_FOCUS, so a
    /// locked NPC whose flight ended in NONE ignores every later fight request (see <see cref="Ai.DangerRules.Set"/>).
    /// </summary>
    public bool LockedNoneStateFights { get; init; }

    /// <summary>
    /// HS9 (owner decision 2026-10-20): upset attacking returns PARTY when the target's leader equals the leader argument also when
    /// both are null, so a leaderless NPC's scan never helps an ally against a PC or a leaderless NPC and a leaderless guard never
    /// turns on a leaderless aggressor (see <see cref="Ai.HostilityRules.Upset"/>, ARC-WORLD-080).
    /// </summary>
    public bool UpsetPartyMatchesMissingLeader { get; init; }

    /// <summary>
    /// R6772 (ARC-AI-6772, doubtful behaviour, owner rule 2026-12-27): an ally that flees or has surrendered calls the scanner against its
    /// danger source although that source never fought it, so a townsman who only ran from a fight sets the guards on the hero's companion.
    /// Off, the source must have fought the ally (see <see cref="Ai.HostilityRules.DangerUpdate"/>).
    /// </summary>
    public bool FrightenedBystanderCallsHelp { get; init; }

    /// <summary>
    /// AW16 (owner decision 2026-10-20): an NPC inside both alert squares of an attack is handled twice, repeating its attacked
    /// reaction and target-choice roll (see <see cref="Ai.HostilityRules.NoiseWitnesses{T}"/>, ARC-WORLD-080).
    /// </summary>
    public bool WitnessHandledTwice { get; init; }

    /// <summary>
    /// SP16 (owner decision 2026-10-20): in the danger update's enemy-list path the setter receives the pass record's target after
    /// the spell choice, which a summon or self-aimed spell replaced with the NPC itself (see <see cref="Ai.HostilityRules.FocusTarget"/>).
    /// </summary>
    public bool EnemyListFocusTakesSpellTarget { get; init; }

    /// <summary>
    /// FO7 (owner decision 2026-10-21): no leave clears the no-attack flag, so a follower told to stop and then dismissed, cursed,
    /// jilted or left by an expired wait never fights again until it rejoins (the session's party leaves, ARC-WORLD-080).
    /// </summary>
    public bool NoAttackSurvivesLeaving { get; init; }

    /// <summary>
    /// FO8 (owner decision 2026-10-21): the spell or item chosen for the danger update's target is kept when setter rule 4 refuses
    /// the fight (no-attack flag or the "NPC fighting" switch off; see <see cref="Ai.HostilityRules.KeepsChosenAction"/>).
    /// </summary>
    public bool NoAttackKeepsChosenAction { get; init; }

    /// <summary>
    /// MR3 (owner decision 2026-10-20): a leaderless NPC counts as a party of one in the flee test, its own followers ignored,
    /// while each of its followers counts the whole group (see <see cref="Ai.MoraleRules.Party"/>, ARC-WORLD-082).
    /// </summary>
    public bool NpcLeaderPartyCountsAlone { get; init; }

    /// <summary>
    /// MR7 (owner decision 2026-10-20): the "flee spell used" bit is cleared only by the flee-spell step, so a flight left before
    /// that step makes the next flight skip its flee spell or item once (see <see cref="Ai.DangerRules.Set"/>, ARC-WORLD-082).
    /// </summary>
    public bool StaleSpellFleeSkipsFleeSpell { get; init; }

    /// <summary>
    /// MR9 (owner decision 2026-10-20): perform fleeing starts the flee goal even when the setter refused the surrender
    /// (invulnerable, or a leader of extraordinary charisma; see <see cref="Ai.MoraleRules.StartsFleeGoal"/>, ARC-WORLD-082).
    /// </summary>
    public bool FleeGoalAfterRefusedSurrender { get; init; }

    /// <summary>
    /// CL5 (owner decision 2026-10-20): the gate's blindness, crippling and stun recoveries write back the critter flags read before
    /// the pass's combat scripts, undoing a change those scripts made (see <see cref="Ai.AiSchedulerRules.Gate"/>, ARC-WORLD-084).
    /// </summary>
    public bool GateRecoveryWritesStaleFlags { get; init; }

    /// <summary>
    /// EX9 (owner decision 2026-10-21; ARC-COMBAT-015): the ranged approach's callback (0x425590) stops at a clear shot only when the
    /// attack has become impossible, so an attacker walking to a target that stands still closes to the adjacent tile before it shoots.
    /// Steamwoven stops the approach at the first tile from which the attack goal's reach test passes
    /// (<see cref="LineOfFireRules.InReach{TObject}"/>: within the weapon's range and a clear shot).
    /// </summary>
    public bool RangedApproachSkipsClearShot { get; init; }

    /// <summary>
    /// EX6 (owner decision 2026-10-21; ARC-WORLD-086): a goal run that ends through an end step in a round charges an NPC the
    /// round's pending cost, the last action-point check's value, so a throw, an item use or an aborted action after a walk pays its
    /// last step again (see <see cref="Ai.AiExecutorRules.Step"/>). Steamwoven charges nothing at the end step.
    /// </summary>
    public bool EndStepRechargesPendingCost { get; init; }

    /// <summary>
    /// EX12 (owner decision 2026-10-21; ARC-WORLD-086): the move-away goal that the spread-out goal pushes sets NO_FLEE for good when
    /// its escape line bends after a partial straight line or fails, as a flight's does (see <see cref="Ai.AiExecutorRules.Step"/>).
    /// Steamwoven sets no NO_FLEE from a spread-out move-away; flights keep it.
    /// </summary>
    public bool SpreadOutSetsNoFlee { get; init; }

    /// <summary>
    /// ATB6 (ARC-COMBAT-3609; 0x4A9AD0, a gameplay bug of the original): only the attack event's no-fan-out bit stops the PC victim's response, so an idle hero with auto attack on attacks its own follower
    /// who hit it (a stray shot, an area spell), and again an own follower its returning boomerang was thrown at (ARC-COMBAT-3666, BR8). Steamwoven never attacks back at an own follower, whatever the hit (coordinator's decision for the owner, 2026-12-02).
    /// </summary>
    public bool HeroAttacksBackAtOwnFollowers { get; init; }

    /// <summary>
    /// ATB8 (ARC-COMBAT-3665; 0x4A9AD0 → 0x4B6E70, a gameplay bug of the original): a hero hit out of combat mode hands the turn of the round its entry starts to the attacker even when that is its own
    /// follower, which lies behind the hero in the order, so the hero gets no turn in that round. Steamwoven leaves the turn where the round's start put it for an own follower; a foreign
    /// attacker gets it in both settings (coordinator's decision for the owner, 2026-12-03).
    /// </summary>
    public bool OwnFollowerAttackTakesTurn { get; init; }

    /// <summary>
    /// A turn-based fight begins only with the first blow or shot of a foe that comes up in real time (0x4A9AD0, ATB7). Steamwoven begins it as soon as a foe that the hero or a living, conscious follower sees goes over to
    /// attack the party, before it walks or strikes, and gives that foe the first turn (owner decision 2026-12-29).
    /// </summary>
    public bool TurnBasedFightWaitsForBlow { get; init; }

    /// <summary>
    /// ATB16 (ARC-COMBAT-3833; 0x4B3F80 → 0x4B71E0, then 0x4B6E70 on the PC; a gameplay bug of the original): a hero entering turn-based combat mode takes the turn of the new round only after the round's start has
    /// given the head of the order a truncated subturn: an NPC there runs its heartbeat and one AI pass, the turn set to the PC then cuts what the interrupt at level 3 can end, before any node of a run the pass started
    /// (a cast's goal too), and what the heartbeat and the pass wrote stays. In Steamwoven the hero holds the new round from its first subturn and nobody acts before it (coordinator's decision for the owner, 2026-12-03). The reading is static,
    /// not run in the function oracle.
    /// </summary>
    public bool CombatEntryRunsHeadSubturn { get; init; }

    /// <summary>
    /// ATB27 (ARC-AI-3976; 0x435CE0, 0x4298D0 → 0x435E60, 0x436040, a gameplay bug of the original): an auto-animating critter (critter flags 2, 0x2) holds a looping fidget, a main run,
    /// so the wander starters refuse it and a wanderer carrying the bit practically never wanders (82 installed NPC rows carry both). Steamwoven lets it wander (coordinator's decision
    /// for the owner, 2026-12-04; one static reading, not run in the oracle). The fidget counts as busy for the tile-sharer rules in both settings.
    /// </summary>
    public bool AutoAnimatorNeverWanders { get; init; }

    /// <summary>
    /// ATB24 (ARC-COMBAT-3861; 0x4300D0 → 0x423470, a gameplay bug of the original): the timed random fidget plays the stun animation 23 on a critter under a Wine run; a hero attacked during that play enters
    /// combat mode, whose loop of the fidget keeps the animation, so the idle test refuses the attack-back until the run ends. Steamwoven counts that fidget as idle and the hero attacks back (coordinator's
    /// decision for the owner, 2026-12-03). Static reading, not run in the function oracle. ARC-COMBAT-3979: the live fidget run asks it; Steamwoven also plays that stun animation once and goes on with the stand animation instead of looping it in combat mode.
    /// </summary>
    public bool WineFidgetRefusesAttackBack { get; init; }

    /// <summary>ARC-COMBAT-3979 (TL30, ATB22): whether the timed random fidget's 4 s chain stays dead once it ends: an event that falls due in a round or behind the Esc menu does not add the next
    /// one, and a game started or loaded from inside a game never has it again. Steamwoven skips that event, adds the next one and arms the chain in every new or loaded game.</summary>
    public bool TimedFidgetChainNeverRestarts { get; init; }

    /// <summary>
    /// NB (ARC-COMBAT-3848; 0x4A9AD0 → 0x5F848C → 0x5678D0, a gameplay bug of the original): the dialog-end hook of a returned boomerang's response ignores the thrower and answers the local player, so an NPC's
    /// returning boomerang ends whatever dialog the player has open. Steamwoven leaves the dialog (an attacked or boomerang-throwing hero's own dialog still ends in both settings).
    /// </summary>
    public bool NpcBoomerangEndsDialog { get; init; }

    /// <summary>
    /// VCG12 (ARC-COMBAT-1933; ledger VC40, VC43; 0x42F6A0, a gameplay bug of the original, class proposed under the rule of 2026-10-28): when a flight's line restarts the original sets the destination to the tile under the
    /// projectile stepped by the first sample's pixel byte read as a rotation, from the next tick (<see cref="ProjectileRules.RestartDestination"/>), so a scattered throw, a missed shot's free flight and a returning
    /// boomerang may not end where they should. Steamwoven keeps the launch destination for the whole flight.
    /// </summary>
    public bool FlightRestartMovesDestination { get; init; }

    /// <summary>
    /// PF9 (ARC-COMBAT-2184; ledger PF9; 0x42F6A0, a gameplay bug of the original, class proposed under the rule of 2026-10-28): the flight tick tests the path flag once before its sub-step loop, so the tick in which a boomerang turns back
    /// still enters the tile it was leaving and finishes its sub-steps on the old line; the return line is built from the tile the tick ends on, one tile (or more) further out. Steamwoven builds the return line from the tile the boomerang turned on.
    /// </summary>
    public bool TurningTickKeepsStepping { get; init; }

    /// <summary>
    /// WG5 (ARC-AI-1313; ledger VA19, SWB21; classed a gameplay bug of the original, proposed to the owner under the rule of 2026-10-28): the standpoint step's wander start tests the sleeping bit it read at entry, so a wanderer that the
    /// step has just put to bed (NPC flag 0x200 clear, a bed on the standpoint tile) still starts its wander goal in the same step and walks off its bed while marked asleep. Steamwoven starts no wander for an NPC that is asleep after the bed look-up.
    /// </summary>
    public bool SeatedWandererWanders { get; init; }

    /// <summary>
    /// R6844-3 (doubtful behaviour, owner rule 2026-12-27): the first tick after a sector came back (0x4AD200) puts a leaderless NPC on its waypoint or standpoint unless its own combat mode is on, which an NPC enters with its
    /// first blow; so one that hunts the hero and has not struck yet vanishes from beside him when he comes back from another map. Steamwoven leaves an NPC with a living combat focus where it is, as one that has struck.
    /// </summary>
    public bool HunterGoesHome { get; init; }

    /// <summary>
    /// R6844-4 (doubtful behaviour, owner rule 2026-12-27): the same tick asks only whether the NPC is dead, so one that lies unconscious is put on its waypoint or standpoint too. Steamwoven leaves it where it fell.
    /// </summary>
    public bool UnconsciousGoesHome { get; init; }

    /// <summary>
    /// SP11 (owner decision 2026-10-20; ARC-WORLD-088): the AI list cache keeps, per critter, only the list requested when its slot
    /// was taken, frozen until an inventory change, an exhausted listed item, a reset or round-robin reuse, and builds every other list
    /// afresh (see <see cref="Ai.AiListCache.Request"/>). Steamwoven builds each list fresh on every request.
    /// </summary>
    public bool AiListCacheKeepsFirstList { get; init; }

    /// <summary>
    /// SP15 (owner decision 2026-10-20; ARC-WORLD-088): the grenade's friendly-fire scan asks for NPCs only, so a PC in the blast never
    /// stops a throw (see <see cref="Ai.AiGroundRules.Grenade"/>). Steamwoven scans PCs and NPCs with the same protect rule.
    /// </summary>
    public bool GrenadeIgnoresPcsInBlast { get; init; }

    /// <summary>
    /// SP17 (owner decision 2026-10-20; ARC-WORLD-088): the heal ladder's fatigue-recovery rung tests the healer's fatigue but is tried
    /// for every heal target, leader and followers included (see <see cref="Ai.AiSupportRules.Heal"/>). Steamwoven tries it only when
    /// the target is the healer.
    /// </summary>
    public bool HealFatigueRungForOthers { get; init; }

    /// <summary>
    /// P3 (owner decision 2026-10-20; ARC-WORLD-088): the AI redirect compares the spell target's intelligence, not each candidate's, with
    /// the component's <c>MinIQ:</c>, so it redirects every candidate or none (see <see cref="Ai.AiGroundRules.Redirect"/>). Steamwoven
    /// compares each candidate's.
    /// </summary>
    public bool RedirectTestsTargetIntelligence { get; init; }

    /// <summary>
    /// TT4 (ARC-COMBAT-023, under the owner's rule on gameplay bugs of 2026-10-28): the throw goal's charge (0x433270) exempts the local
    /// PC and nothing else of a throw charges it, so in a round the PC throws any number of items for no action points (see
    /// <see cref="TurnBasedRules.ThrowActionCost"/>). Steamwoven charges the PC the goal's 2, as every other thrower.
    /// </summary>
    public bool PcThrowCostsNothing { get; init; }

    /// <summary>
    /// EX15 (owner decision 2026-10-21; ARC-COMBAT-2164; original bug under the bug rule of PR #454): an attack that does not fly (melee, or a ranged weapon without missile art) whose line of fire a blocker stopped sends its attack
    /// event (0x4A9650) to the aimed target, before the ranged branch replaces the struck object (0x4B3170 at 0x4B33E9), so the aimed target is alerted, deliberately, and the blocker that took the hit gets none.
    /// Steamwoven notifies the blocker with the accidental bit (as a missile that meets something other than its target does, EX14) and not the aimed target. A shot that flies is not this switch's: its event comes at the strike.
    /// Read by <see cref="Ai.HostilityRules.RangedBlockerNotice"/>.
    /// </summary>
    public bool RangedBlockerHitNotifiesAimedTarget { get; init; }

    /// <summary>
    /// GR19 (ARC-DEV-078, owner's answer "GR19 A" of 2026-11-04): a load restarts a saved turn-based round: round 1 again, the order
    /// rebuilt from the critters around the hero, the saved actor's subturn with its saved action points (PS13, TL35; read by the
    /// session's <c>GameSessionOwner.ResumeLoadedCombatRound</c>). Steamwoven resumes the saved round exactly. Not a bug of the
    /// original but a visible difference behind the same switch; the original's failed load (the saved actor missing from the
    /// rebuilt order) is fixed in both settings.
    /// </summary>
    public bool RoundRebuiltOnLoad { get; init; }

    /// <summary>
    /// ARC-COMBAT-5606, ledger RT13 (0x432990): an attack ART whose action frame lies past its last frame never hits: the step ends the swing on the last frame before it can mark the hit, and nothing hits later, so the attacker (hero or
    /// NPC) pays its action points and does no damage. The one installed ART is the elf man's in chain mail with an axe (7 frames, action frame 7). Steamwoven hits on the last frame. A gameplay bug (owner rule 2026-10-28; coordinator 2026-12-25).
    /// </summary>
    public bool ActionFramePastLastNeverHits { get; init; }

    /// <summary>
    /// ARC-MAGIC-5714, ledger PF16 (0x4B2870, 0x4B2F60, 0x4B4390): a shot decided a hit compares only its target's location with the tile it leaves, so a critter switched off while the shot flies is struck in full, unseen, and one destroyed
    /// ends the shot on it with the weapon's hit scripts and no damage. Steamwoven strikes neither: the shot flies on as a miss. A gameplay bug (owner rule 2026-10-28).
    /// ARC-MAGIC-5736, ledger PF17: the same holds for a door, container, trap or scenery (one switched off by its break is damaged again), and a hit on a critter that died in the meantime runs its scripts and its sound; Steamwoven refuses that one.
    /// </summary>
    public bool ShotStrikesGoneTarget { get; init; }

    /// <summary>
    /// The damage step of a hit whose own scripts (7, 34, 26) killed, destroyed or transformed the struck object still runs that object's taking-damage script (23), since its dead and destroyed tests come after the call (ledger R6517-3,
    /// 0x4B4390), and a transform there makes one more critter (ledger R6633-1). Steamwoven asks a gone object nothing. Doubtful behaviour (owner rule 2026-12-27).
    /// </summary>
    public bool GoneTargetAsksDamageScript { get; init; }

    /// <summary>
    /// The original's attack ends at once when something stands in the line of an attacker already beside its target (a wall at a corner, a critter on the tile the line crosses): its path test counts no step onto the
    /// target, so none is left, and nothing in the AI notices, so the attacker stands there and starts the same attack at every pass (ledger R6288-1 and R6288-2, 0x4294F0 and 0x426560). Original keeps it; Steamwoven walks to the
    /// nearest free cell beside the target with a clear line and strikes. The owner's rule for original bugs of 2026-10-28. Read when an attack path is planned and when an approach has arrived.
    /// </summary>
    public bool BlockedAttackerStandsStill { get; init; }

    /// <summary>
    /// An order given with Shift whose target is out of reach begins no step, and in the original it still ends the hero's turn of a round: the approach plans again and again within one call of the goal
    /// runner until the runner's node guard ends the turn (ledger R6263, 0x423560, 0x423D10, 0x4B7C90). Original keeps it; in Steamwoven the order ends and the hero keeps the turn and its action points, for an
    /// order that could not begin should cost nothing. The owner's rule for doubtful behaviour of 2026-12-27.
    /// </summary>
    public bool RefusedApproachEndsTurn { get; init; }

    /// <summary>
    /// A follower ordered to attack an object, or joining the hero's attack on one (R5766-9), that never breaks (its material takes all the damage, a junk pile whose damage a break sets back to 0, an object its own script keeps) strikes it for ever in the original: only a busted,
    /// destroyed, switched-off or distant object ends the order (ledger R5766-3, 0x4AB990). Original keeps it; in Steamwoven the follower gives the order up at once after a break that left the object standing, or after
    /// <see cref="FollowerRules.FutileBlows"/> blows in a row that did no damage, and follows its leader again; the hero's further blows on that object do not call it back, a new order does. The owner's rule for doubtful behaviour of 2026-12-27.
    /// </summary>
    public bool OrderedAttackOnUnbreakableNeverEnds { get; init; }

    /// <summary>
    /// An order given with Shift that jumps a window is carried out one tile behind it when its target is in reach there, but when the window was the last step of the way the original ends the order inside the jump,
    /// without testing the reach (ledger R6303-4, 0x42F140): the hero jumps in and stands beside the target. Original keeps it; Steamwoven carries the order out, for the same order works from one tile farther away.
    /// The owner's rule for doubtful behaviour of 2026-12-27.
    /// </summary>
    /// <remarks>The same end meets every walk whose stored path (8 tiles at most) ends with the window, of the hero and of an NPC, with the use, talk or attack it was made for (ledger R6352-3): Original keeps it,
    /// Steamwoven walks on.</remarks>
    public bool WindowJumpEndsOrder { get; init; }

    /// <summary>
    /// The step through a window costs no action points in a round and does not count as a run step that tires (ledger R6352-1, 0x42F000): only the points for a step are asked for before a jump that follows a walked tile.
    /// Original keeps it; in Steamwoven the jump is paid like any other step, as the action-point preview shows it in both. The owner's rule for doubtful behaviour of 2026-12-27.
    /// </summary>
    public bool WindowJumpIsFree { get; init; }

    /// <summary>
    /// A trap on the tile behind a window is neither noticed before the jump nor set off by the landing (ledger R6352-2, 0x42F000 against 0x4305D0). Original keeps it; in Steamwoven the jumper meets the trap as after any
    /// step. The owner's rule for doubtful behaviour of 2026-12-27.
    /// </summary>
    public bool WindowJumpPassesTraps { get; init; }

    /// <summary>
    /// A paralysed or stoned NPC whose walk meets a closed door on its next step still opens it, and waits at a critter that stands on that step, before the refused step ends its walk (ledger R5882-4, 0x4270B0, 0x4272E0,
    /// 0x4284F0). Original keeps it; in Steamwoven the walk ends at once with the door closed, for who cannot move opens no door. The owner's rule for doubtful behaviour of 2026-12-27.
    /// </summary>
    public bool HeldWalkerOpensDoor { get; init; }

    /// <summary>Doubtful behaviour (ledger R6356-4): a projectile gets the wading flag of each tile it flies over (0x43E770, 0x444270), so an arrow, a thrown item or a spell missile
    /// drops 15 pixels with see-through lowest rows where its line crosses water and rises again behind it. Steamwoven: what flies does not wade.</summary>
    public bool ProjectileWades { get; init; }
    /// <summary>Doubtful behaviour (ledger R6709, R6731; 0x433A00, 0x433640, 0x433C80, 0x4341C0, 0x434400, 0x44E940, 0x423470, 0x4B3F80): the rules that ask what a critter does read its first run only, so the glow of a kept spell that began
    /// earlier hides it: a town route goes straight to its last waypoint, a click during the route drops it, an NPC's walk starts anew, a press on an attacker does not enter combat mode, an idle hero does not strike back and a held fidget outlives combat mode.
    /// Steamwoven asks the main run: a glow is nothing a critter does.</summary>
    public bool OverlayHidesRun { get; init; }

    /// <summary>
    /// Ledger BG6 (0x4B0490, 0x43D5A0, 0x45D670), doubtful behaviour: the backgrounds 66 to 68 move strength and willpower with the ground and the light, the current hit points and fatigue are the maximum less
    /// the damage at every read, and nothing asks why the maximum fell. So a badly wounded or tired hero is dead or faints by walking through a door or by a lamp going out. Under this switch the game keeps
    /// that. Steamwoven lets only damage do it: a hero the place alone takes to 0 keeps 1 (<see cref="LifeFacts.Elsewhere"/>).
    /// </summary>
    public bool PlaceChangeKills { get; init; }

    /// <summary>
    /// A conscious hero knocked down is asked for his get-up once, 200 ms after the fall, in a round and in real time (ledger R6878-1 to R6878-3, 0x42E590): when it is refused (a hero who cannot act; in a round another's subturn or action points he cannot pay)
    /// he stands at once, with no animation and for nothing. A stun that finds him in the fall asks for the same get-up and is lost with its refusal; one in the 200 ms after it interrupts the get-up, so he stands and is stunned (ledger R6881-1, R6881-2). Original keeps it; in Steamwoven the stun lasts, and he gets up as soon as he can act, in a round on his own subturn for 5 action points. The owner's rule for doubtful behaviour of 2026-12-27.
    /// </summary>
    public bool RefusedGetUpStands { get; init; }

    /// <summary>The original with every recorded D2 fix; the default setting.</summary>
    public static readonly CombatAnomalyProfile Steamwoven = new() { Name = "steamwoven" };

    /// <summary>The retail 1.0.7.4 behaviour: every switch keeps the original game's bug.</summary>
    public static readonly CombatAnomalyProfile Original = new()
    {
        Name = "original",
        PlaceChangeKills = true,
        InvocationModifierCountedTwice = true,
        ArmorClassEffectsCountedTwice = true,
        CriticalSelfHitRolledTwice = true,
        BackstabDamageOnSelfHit = true,
        FirstSubturnStartedTwice = true,
        StallCheckKeepsPreviousActionPoints = true,
        OverexertionKnockoutClearsNextActionPoints = true,
        CornerStepCountsBothRoutes = true,
        SurrenderKeepsCombatModeFlag = true,
        LockedNoneStateFights = true,
        UpsetPartyMatchesMissingLeader = true,
        FrightenedBystanderCallsHelp = true,
        WitnessHandledTwice = true,
        EnemyListFocusTakesSpellTarget = true,
        NoAttackSurvivesLeaving = true,
        NoAttackKeepsChosenAction = true,
        RangedApproachSkipsClearShot = true,
        NpcLeaderPartyCountsAlone = true,
        StaleSpellFleeSkipsFleeSpell = true,
        FleeGoalAfterRefusedSurrender = true,
        GateRecoveryWritesStaleFlags = true,
        EndStepRechargesPendingCost = true,
        SpreadOutSetsNoFlee = true,
        SeatedWandererWanders = true,
        HunterGoesHome = true,
        UnconsciousGoesHome = true,
        AiListCacheKeepsFirstList = true,
        GrenadeIgnoresPcsInBlast = true,
        HealFatigueRungForOthers = true,
        RedirectTestsTargetIntelligence = true,
        PcThrowCostsNothing = true,
        RoundRebuiltOnLoad = true,
        RangedBlockerHitNotifiesAimedTarget = true,
        HeroAttacksBackAtOwnFollowers = true,
        OwnFollowerAttackTakesTurn = true,
        TurnBasedFightWaitsForBlow = true,
        CombatEntryRunsHeadSubturn = true,
        WineFidgetRefusesAttackBack = true,
        TimedFidgetChainNeverRestarts = true,
        AutoAnimatorNeverWanders = true,
        NpcBoomerangEndsDialog = true,
        FlightRestartMovesDestination = true,
        TurningTickKeepsStepping = true,
        ActionFramePastLastNeverHits = true,
        ShotStrikesGoneTarget = true,
        GoneTargetAsksDamageScript = true,
        BlockedAttackerStandsStill = true,
        RefusedApproachEndsTurn = true,
        OrderedAttackOnUnbreakableNeverEnds = true,
        WindowJumpEndsOrder = true,
        WindowJumpIsFree = true,
        WindowJumpPassesTraps = true,
        HeldWalkerOpensDoor = true,
        ProjectileWades = true,
        OverlayHidesRun = true,
        RefusedGetUpStands = true,
    };

    /// <summary>Both settings, default first.</summary>
    public static IReadOnlyList<CombatAnomalyProfile> All { get; } = new[] { Steamwoven, Original };

    /// <summary>The setting with this name, or null when there is none.</summary>
    public static CombatAnomalyProfile? FromName(string? name) =>
        All.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.Ordinal));
}
