using System.Collections.Immutable;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.Simulation.Goals;

namespace Arcanum.Simulation.Ai;

/// <summary>
/// The NPC AI executor (stage A6, research ARC-RES-066; slice I7, ARC-WORLD-086, re-read in the retail 1.0.7.4 executable): perform's
/// dispatch of the pass's choice, the starters with their start gate, and the goal machine that carries an attack, a flight, a
/// back-off run and following out in real time and in a turn-based round, as drivers over an <see cref="IAiPerformWorld"/> and an
/// <see cref="IAiGoalWorld"/>. A run is an immutable <see cref="GoalRun"/> of the session's goal table (ARC-DEV-134, MIG13 S4): a starter proposes one
/// (its handle unallocated, <c>default</c>) and the host starts it in the table; the world runtime's stepper steps it after each <see cref="AiGoalStepResult.DelayMs"/>; the planners, the step walker, the attack animation and resolution, and the action-point
/// owner are the world's. The action goals (casting, item use, skills, throws and pickups) and their starters are slice I8b
/// (ARC-WORLD-089, <c>ExecutorActionGoals.cs</c>).
/// </summary>
public static partial class AiExecutorRules
{
    /// <summary>A run holds at most this many goals; a push beyond ends it.</summary>
    public const int MaxDepth = GoalRun.MaxFrames;

    /// <summary>ARC-DEV-134 (MIG13 S4): the 26 goals (ARC-DEV-137, S6, added the four critter-state goals: 30) whose nodes this executor interprets. The world runtime's stepper hands it a run whose current goal is one
    /// of them and ends any other run as an unknown goal (goal-table.md §3.4); the slices S6–S14 add the nodes of the others.</summary>
    public static ImmutableHashSet<GoalType> InterpretedGoals { get; } =
    [
        GoalType.RunToTile, GoalType.MoveNearTile, GoalType.AttemptMove, GoalType.MoveToPause, GoalType.MoveNear, GoalType.PickupItem, GoalType.AttemptPickup, GoalType.Attack,
        GoalType.AttemptAttack, GoalType.Follow, GoalType.Flee, GoalType.CastSpell, GoalType.AttemptSpell, GoalType.UseSkill, GoalType.AttemptSkill,
        GoalType.ThrowItem, GoalType.UseItem, GoalType.UseItemWithSkill, GoalType.MoveAway, GoalType.RunNear, GoalType.MeleeApproach, GoalType.AttemptPickLocks, GoalType.SpreadOut,
        GoalType.CombatApproach, GoalType.RangedApproach, GoalType.CastSpellWithAnimation, GoalType.AttemptSpellWithAnimation, GoalType.AttemptPickpocket,
        GoalType.AnimateStunned, GoalType.KnockDown, GoalType.GetUp, GoalType.Dying, GoalType.RunNearTile, GoalType.Animate, GoalType.AnimateKneelMagicHands, GoalType.AnimateReverse,
        GoalType.OpenDoor, GoalType.AttemptOpenDoor, GoalType.CloseDoor, GoalType.AttemptCloseDoor, GoalType.PleaseMove,
        GoalType.Wander, GoalType.WanderSeekDarkness,
        GoalType.Fidget,
    ];

    /// <summary>Whether the executor interprets <paramref name="goal"/>'s nodes (<see cref="InterpretedGoals"/>).</summary>
    public static bool Interprets(GoalType goal) => InterpretedGoals.Contains(goal);

    /// <summary>One step of a run runs at most this many nodes; the next ends the owner's subturn and kills the run.</summary>
    public const int MaxNodes = 100;

    /// <summary>A planned segment is walked for at most this many steps before the goal plans again (the path builder's cap).</summary>
    public const int SegmentSteps = OriginalPathRequest.ResultCap;

    /// <summary>The real-time pause before a goal without a path ends its run, in game milliseconds.</summary>
    public const int NoPathPauseMs = 1000;

    /// <summary>A walk goal whose next step is blocked waits 0..this many game milliseconds before it gives up.</summary>
    public const int BlockedStepWaitMs = 300;

    /// <summary>A follower standing within its range re-checks after this many game milliseconds.</summary>
    public const int FollowRecheckMs = 100;

    /// <summary>The cost a cast, a skill and a non-magical item use pay; a blocked step, a flight's end and a follower's in-range
    /// re-check pay <see cref="SmallCharge"/>.</summary>
    public const int SmallCharge = 2;

    /// <summary>A step begins running only below this encumbrance level ("significant"); the flight and the run near walk at it.</summary>
    public const int RunRefusedEncumbrance = 4;

    /// <summary>The item-use, skill and attack starters turn running on for an NPC whose current fatigue is above this.</summary>
    public const int RunFatigue = 8;

    /// <summary>The start gate lets an NPC start an action it cannot pay while its fatigue is above this percent of its maximum.</summary>
    public const int GateFatiguePercent = 35;

    /// <summary>The flight's range: it walks on while its source is within this many tiles.</summary>
    public const int FleeRange = 9;

    /// <summary>A follower stops within this many tiles of its leader (<see cref="SpreadOutFollowRange"/> spread out).</summary>
    public const int FollowRange = 2;

    public const int SpreadOutFollowRange = 5;

    /// <summary>The follower walks while within its range plus this, and runs beyond.</summary>
    public const int FollowWalkMargin = 2;

    /// <summary>The follow starter starts no goal while the leader is within this many tiles (<see cref="SpreadOutStartRange"/>
    /// spread out).</summary>
    public const int FollowStartRange = 4;

    public const int SpreadOutStartRange = 7;

    /// <summary>The spread-out goal moves away from a leader closer than this (<see cref="SpreadOutAwayNoFlag"/> without the NPC flag).</summary>
    public const int SpreadOutAway = 3;

    /// <summary>ARC-SCRIPT-1423 (0x436960): an equal spread-out run whose top goal is 8 or 61 is restarted when the leader is this many tiles away or farther (Chebyshev, 0x4B96F0).</summary>
    public const int EqualRunRestartRange = 8;

    public const int SpreadOutAwayNoFlag = 1;

    // ---- pure tests ----

    /// <summary>
    /// The start gate (0x4348E0) with the action's <paramref name="cost"/>: the object must be active; outside a round it passes;
    /// in a round only the critter whose turn it is passes, a PC (or any non-NPC) always, an NPC when the cost is at most its action
    /// points left or its current fatigue is above 35 % of maximum (<see cref="TurnBasedRules.NpcMayStartAction"/>).
    /// </summary>
    [OriginalFunction(0x4348E0, OriginalFunctionScope.Full)]
    public static bool StartGate(IAiPerformWorld world, string id, int cost)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(id);
        if (cost < 0) throw new ArgumentOutOfRangeException(nameof(cost));
        if (!world.Active(id)) return false;
        if (!world.InRound) return true;
        if (world.RoundActor != id) return false;
        var mover = world.Mover(id);
        return mover.Pc || TurnBasedRules.NpcMayStartAction(world.ActionPoints(id), cost, mover.Fatigue, mover.MaxFatigue);
    }

    /// <summary>
    /// ARC-WORLD-099: the goal stepper's last call for the owner of a run it freed as done (0x423B95–0x423BA0: outside a round, or in
    /// one while the current participant has action points left) and 0x4B4320 with the tests of the fidget's start (0x435BD0). An NPC
    /// or the hero (TH9, GS28; its data carries no auto-animate bit, an elemental body writes it, ARC-AI-3976) that is in combat mode outside a round (<paramref name="combatMode"/>) or auto-animates (critter flags 2, 0x2:
    /// <paramref name="autoAnimates"/>) starts its fidget animation (goal 2, priority 1) when the start gate with cost 0 lets it, it runs
    /// no animation (<paramref name="animating"/>: no run, no fidget) and its current art allows one (<paramref name="artAllows"/>, the
    /// world's art test 0x503E20). True: the fidget starts. In a round it does not in practice: the owner whose subturn it is either
    /// started a run in its subturn hook or ended its subturn there, and the gate refuses every other critter.
    /// </summary>
    [OriginalFunction(0x4B4320, OriginalFunctionScope.Partial)]
    public static bool FidgetAfterRun(IAiPerformWorld world, string id, bool combatMode, bool autoAnimates, bool animating, bool artAllows)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(id);
        if (world.InRound && (world.RoundActor is not { } actor || world.ActionPoints(actor) <= 0)) return false;
        if (!(!world.InRound && combatMode) && !autoAnimates) return false;
        return StartGate(world, id, 0) && !animating && artAllows;
    }

    /// <summary>
    /// The attack-possible test (0x4294F0): the attacker active and not in Body of Air (unless elemental), the target neither
    /// destroyed, off nor dead, and when the line of fire reports a blocker other than the target, a path to the target exists.
    /// The line's cost is ignored here.
    /// </summary>
    [OriginalFunction(0x4294F0, OriginalFunctionScope.Partial)]
    public static bool AttackPossible(AiAttackFacts facts) =>
        !facts.AttackerInactive && !(facts.BodyOfAir && !facts.Elemental) && !facts.TargetGone && !facts.TargetDead
        && !(facts.ForeignBlocker && facts.NoPathToTarget);

    /// <summary>The reach test (0x429960, <see cref="LineOfFireRules.InReach{TObject}"/>): the distance at most the weapon's range (at
    /// least 1) and a clear line.</summary>
    public static bool InReach(AiReachFacts reach) => reach.Distance >= 0 && reach.Distance <= Math.Max(reach.WeaponRange, 1) && reach.ClearLine;

    /// <summary>
    /// Whether the ranged approach stops at the current tile (its callback 0x425590, after the target-moved test). Original (EX9,
    /// <see cref="CombatAnomalyProfile.RangedApproachSkipsClearShot"/>): only when the attack has become impossible while the line
    /// is clear and a weapon is wielded, so it walks on to the tile next to a target that stands still. Steamwoven: at the first
    /// tile from which <see cref="InReach"/> passes.
    /// </summary>
    [OriginalFunction(0x425590, OriginalFunctionScope.Partial)]
    public static bool RangedApproachStops(AiAttackFacts facts, AiReachFacts reach, CombatAnomalyProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return profile.RangedApproachSkipsClearShot ? !AttackPossible(facts) && reach.ClearLine && reach.Weapon : InReach(reach);
    }

    /// <summary>
    /// The escape line's destination (0x426A80, its first part): the direction from the source's tile to the NPC's
    /// (<see cref="LineOfFireRules.Rotation"/>, one of eight; 5 on the same tile) and the tile <c>range + 1</c> steps from the
    /// source in that direction, on the line through the NPC beyond it. The map's bounds are the planner's.
    /// </summary>
    [OriginalFunction(0x426A80, OriginalFunctionScope.Partial)]
    public static CellCoord EscapeDestination(CellCoord source, CellCoord npc, int range)
    {
        if (range < 0) throw new ArgumentOutOfRangeException(nameof(range));
        var rotation = LineOfFireRules.Rotation(source, npc);
        var tile = source;
        for (var i = 0; i <= range; i++) tile = OriginalPathRequest.Neighbor(tile, rotation);
        return tile;
    }

    /// <summary>The Chebyshev distance between two tiles.</summary>
    public static int Distance(CellCoord a, CellCoord b) => checked((int)Math.Max(Math.Abs((long)a.X - b.X), Math.Abs((long)a.Y - b.Y)));

    // ---- perform and the starters ----

    /// <summary>
    /// Perform (0x4AC180), the pass's last step, for <paramref name="npc"/> with the pass record's <paramref name="target"/>,
    /// <paramref name="choice"/> (the action, spell, skill and item the support rules wrote; null: action 0) and alerted
    /// <paramref name="sound"/>, the object's current run <paramref name="current"/> (null: none). In a round nothing unless it is
    /// the NPC's turn; BACKING_OFF → the back-off run; a cast → the magic domain's cast and its casting goal (<see cref="StartCast"/>),
    /// an item → the item-use starter (<see cref="StartUseItem"/>), a skill → the skill starter (<see cref="StartUseSkill"/>), each with
    /// the choice's target (the pass record's, which the chooser wrote; <paramref name="target"/> when the choice has none); otherwise by the danger state: NONE → non-combat perform (0x4AC380), COMBAT_FOCUS → combat perform (0x4AC6E0:
    /// back-off start and the back-off in the same pass, else the grenade step and its throw, else the attack starter), FLEE → perform fleeing and the flee goal,
    /// SURRENDER → perform surrender.
    /// </summary>
    [OriginalFunction(0x4AC180, OriginalFunctionScope.Partial)]
    public static AiPerformResult Perform(IAiPerformWorld world, string npc, string? target, AiPassChoice? choice, int? sound, GoalRun? current)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(npc);
        if (world.InRound && world.RoundActor != npc) return new(AiPerformKind.NotActor, current);
        if ((world.DangerBits(npc) & DangerFlags.BackingOff) != 0) return BackOff(world, npc, target, current);
        // The chooser writes the pass record's target with its choice (SP6): the action's target is the choice's.
        var actionTarget = choice?.Target ?? target;
        switch (choice?.Action ?? AiPassAction.None)
        {
            case AiPassAction.Cast: return StartCast(world, npc, choice!, actionTarget, current);
            case AiPassAction.UseItem: return StartUseItem(world, npc, actionTarget, choice!.Item, current);
            case AiPassAction.UseSkill: return StartUseSkill(world, npc, actionTarget, choice!.Skill, choice.Item, current);
        }
        switch (world.ReadDanger(npc))
        {
            case DangerState.None:
                world.LeaveCombatMode(npc);
                if (world.Leader(npc) is not { } leader) { world.RunRoutine(npc); return new(AiPerformKind.Routine, current); }
                if (world.Waiting(npc)) return new(AiPerformKind.Waiting, current);
                var follow = StartFollow(world, npc, leader, current);
                world.LoyaltyCheck(npc, follow.Started);
                return follow with { Kind = AiPerformKind.Follow };
            case DangerState.CombatFocus:
                // The back-off starts and runs in the same perform (0x4AC6E0 calls 0x4AC7B0 at once): the pass is the back-off's, with no grenade and no attack.
                if (world.StartBackOff(npc, target)) return BackOff(world, npc, target, current);
                // The grenade step (0x4AC910) answers "thrown" once it called the throw starter, whatever the starter did.
                if (target is not null && world.Grenade(npc, target) is { Throws: true, Grenade: { } grenade })
                    return StartThrow(world, npc, grenade, world.Tile(target), current) with { Kind = AiPerformKind.Grenade };
                return StartAttack(world, npc, target, sound, current);
            case DangerState.Flee:
                var fleeing = world.PerformFleeing(npc);
                if (!fleeing.StartsFleeGoal) return new(AiPerformKind.Flee, current);
                return StartFlee(world, npc, fleeing.Source, current) with { Kind = AiPerformKind.Flee };
            default:
                world.PerformSurrender(npc);
                return new(AiPerformKind.Surrender, current);
        }
    }

    // The back-off (0x4AC7B0): reached or no "away" tile clears the bit (MR15); otherwise the run to the tile (0x433C80, which asks
    // no start gate), running unless encumbered.
    private static AiPerformResult BackOff(IAiPerformWorld world, string npc, string? target, GoalRun? current)
    {
        var step = world.BackOff(npc, target);
        if (step.Step == BackOffRunStep.Runs && world.AwayTile(npc, target, step.Range) is { } tile)
        {
            var run = new GoalRun(npc, default, new GoalFrame(GoalType.RunToTile, tile: tile), Gait(world, npc, GoalRunFlags.Running));
            return new(AiPerformKind.BackOffRun, run) { Started = true };
        }
        if (step.Step != BackOffRunStep.NotBackingOff) world.EndBackOff(npc);
        return new(AiPerformKind.BackOffEnded, current);
    }

    /// <summary>
    /// The attack starter (0x434B00) of <paramref name="attacker"/> on <paramref name="target"/>: an attack on oneself is refused; a
    /// "default throws" weapon that can be unwielded is taken off (0x466E00) and the throw starter runs with it at the target's tile
    /// (<see cref="StartThrow"/>, whose answer is the starter's) instead; then the start gate with the weapon's
    /// attack cost, Body of Air without the elemental flag, an attack on the same target already queued, an interrupt of the
    /// lower-priority animations that fails and a boomerang in flight refuse (asking the critters sharing the tile to step apart);
    /// a run whose attack is already swinging counts as queued too. An attack run approaching another target restarts as an attack
    /// on the new target (inference: the original updates the running goal). The goal stores the
    /// target and the alerted sound; running is on for an NPC with current fatigue above 8.
    /// </summary>
    [OriginalFunction(0x434B00, OriginalFunctionScope.Partial)]
    public static AiPerformResult StartAttack(IAiPerformWorld world, string attacker, string? target, int? sound, GoalRun? current)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(attacker);
        if (target is null) return new(AiPerformKind.Attack, current, AiStartRefusal.NoObject);
        if (target == attacker) return new(AiPerformKind.Attack, current, AiStartRefusal.Self);
        if (world.ThrowableWeapon(attacker) is { } weapon)
        {
            world.Unwield(attacker, weapon);
            return StartThrow(world, attacker, weapon, world.Tile(target), current) with { Kind = AiPerformKind.ThrowWeapon };
        }
        if (!StartGate(world, attacker, world.AttackCost(attacker))) return new(AiPerformKind.Attack, current, AiStartRefusal.Gate);
        var facts = world.AttackFacts(attacker, target);
        var refusal = facts.BodyOfAir && !facts.Elemental ? AiStartRefusal.BodyOfAir : AiStartRefusal.None;
        // ARC-DEV-136 (GT3): the equal-goal test reads every run of the attacker, not only its first.
        var queued = refusal == AiStartRefusal.None ? QueuedRuns(world, attacker, current).FirstOrDefault(r => r.Bottom.Goal is GoalType.Attack or GoalType.AttemptAttack) : null;
        if (queued is not null)
        {
            // An attack on the same target, or a swing already going, is kept; an approach toward another target restarts as an
            // attack on the new one (inference: the original updates the running attack goal).
            if (queued.Bottom.Target == target || queued.Bottom.Goal == GoalType.AttemptAttack) refusal = AiStartRefusal.AlreadyQueued;
            else return new(AiPerformKind.Attack, queued.WithFrames([new GoalFrame(GoalType.Attack, target, sound: sound)])) { Started = true };
        }
        // ARC-AI-1315 (VA4, VAG4): before its interrupt the attacker asks the tile-sharer finder (0x436720): another living, not busy NPC on its tile is asked to move (goal 68,
        // 0x4363E0) and no attack starts, with no step apart after it.
        if (refusal == AiStartRefusal.None && AiTileSharerRules.AskBlocker(world, attacker)) return new(AiPerformKind.Attack, current, AiStartRefusal.TileSharer);
        if (refusal == AiStartRefusal.None && !world.InterruptLowerAnimations(attacker)) refusal = AiStartRefusal.Interrupt;
        if (refusal == AiStartRefusal.None && world.BoomerangInFlight(attacker)) refusal = AiStartRefusal.BoomerangInFlight;
        if (refusal != AiStartRefusal.None)
        {
            AiTileSharerRules.StepApart(world, attacker);
            return new(AiPerformKind.Attack, current, refusal);
        }
        var mover = world.Mover(attacker);
        var flags = !mover.Pc && mover.Fatigue > RunFatigue && LoadPermitsRun(mover) ? GoalRunFlags.Running : GoalRunFlags.None;
        return new(AiPerformKind.Attack, new GoalRun(attacker, default, new GoalFrame(GoalType.Attack, target, sound: sound), flags)) { Started = true };
    }

    /// <summary>The flee starter (0x434980) of <paramref name="npc"/> away from <paramref name="source"/>: the start gate with cost 0,
    /// the source stored, then run flag 0x400 (0x436CB0), which every later path request of the flight carries.</summary>
    [OriginalFunction(0x434980, OriginalFunctionScope.Partial)]
    public static AiPerformResult StartFlee(IAiPerformWorld world, string npc, string? source, GoalRun? current)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(npc);
        if (source is null) return new(AiPerformKind.Flee, current, AiStartRefusal.NoObject);
        if (!StartGate(world, npc, 0)) return new(AiPerformKind.Flee, current, AiStartRefusal.Gate);
        return new(AiPerformKind.Flee, new GoalRun(npc, default, new GoalFrame(GoalType.Flee, source), GoalRunFlags.Flight)) { Started = true };
    }

    /// <summary>
    /// The follow starter (0x4346A0) of <paramref name="npc"/> toward <paramref name="leader"/>: only for an NPC; no new goal while
    /// the leader is within 4 tiles (7 with "spread out"); an existing follow, walk-near or run-near run is kept; otherwise the
    /// start gate with cost 0 and the lower-priority animations' interrupt, then goal 24 without running. With the leader near and with an equal run kept it asks the step apart
    /// (<see cref="AiTileSharerRules.StepApart"/>, ARC-AI-1351) before it answers: critters stacked on the follower's tile separate.
    /// </summary>
    [OriginalFunction(0x4346A0, OriginalFunctionScope.Partial)]
    public static AiPerformResult StartFollow(IAiPerformWorld world, string npc, string leader, GoalRun? current)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(npc);
        ArgumentNullException.ThrowIfNull(leader);
        var mover = world.Mover(npc);
        if (mover.Pc) return new(AiPerformKind.Follow, current, AiStartRefusal.NotNpc);
        if (world.Tile(npc) is not { } at || world.Tile(leader) is not { } there) return new(AiPerformKind.Follow, current, AiStartRefusal.NoObject);
        if (Distance(at, there) <= (mover.SpreadOut ? SpreadOutStartRange : FollowStartRange)) return StepApartRefusal(world, npc, current, AiStartRefusal.LeaderNear);
        if (QueuedRuns(world, npc, current).Any(r => r.Bottom.Goal is GoalType.Follow or GoalType.MoveNear or GoalType.RunNear)) return StepApartRefusal(world, npc, current, AiStartRefusal.AlreadyQueued);
        if (!StartGate(world, npc, 0)) return new(AiPerformKind.Follow, current, AiStartRefusal.Gate);
        if (!world.InterruptLowerAnimations(npc)) return new(AiPerformKind.Follow, current, AiStartRefusal.Interrupt);
        return new(AiPerformKind.Follow, new GoalRun(npc, default, new GoalFrame(GoalType.Follow, leader))) { Started = true };
    }

    // ARC-AI-1351 (TS9, C10, VB1-1): the follow starter calls the step apart (0x4364D0, the follower as source) on its in-range branch and when an equal run is kept; it starts nothing itself.
    private static AiPerformResult StepApartRefusal(IAiPerformWorld world, string npc, GoalRun? current, AiStartRefusal refusal)
    {
        // The original asks after the start gate (0x4348E0, cost 0): a gate refusal calls nothing.
        if (StartGate(world, npc, 0)) AiTileSharerRules.StepApart(world, npc);
        return new(AiPerformKind.Follow, current, refusal);
    }

    /// <summary>The spread-out goal's starter (0x436960) of <paramref name="npc"/> toward <paramref name="leader"/>: the start gate with
    /// cost 0, the equal-goal test, and goal 69 without the flight's flag. The order that sets the NPC flag "spread out" and calls it is slice I9's.
    /// ARC-SCRIPT-1423 (ledger VB1-4): an equal run (bottom goal 69 or an alias, 56 or 8, toward the same leader, any of the NPC's runs) is kept and nothing starts when its current top goal
    /// is 56 or is not 8/61, and when it is 8/61 while the leader is under <see cref="EqualRunRestartRange"/> tiles away; with the leader that far or farther the starter goes on as with no
    /// equal run (the level-3 interrupt ends the old run, the new one starts). The original reads field 0x118 there and discards it.</summary>
    [OriginalFunction(0x436960, OriginalFunctionScope.Partial)]
    public static AiPerformResult StartSpreadOut(IAiPerformWorld world, string npc, string leader)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(npc);
        ArgumentNullException.ThrowIfNull(leader);
        if (!StartGate(world, npc, 0)) return new(AiPerformKind.Follow, null, AiStartRefusal.Gate);
        var frame = new GoalFrame(GoalType.SpreadOut, leader);
        if (QueuedRuns(world, npc, null).FirstOrDefault(r => GoalDescriptors.IsSameActivity(frame.Goal, r.Bottom.Goal)
                && string.Equals(r.Bottom.Target, frame.Target, StringComparison.Ordinal) && string.Equals(r.Bottom.Item, frame.Item, StringComparison.Ordinal)) is { } equal)
        {
            var restart = equal.Top.Goal is GoalType.MoveNear or GoalType.MeleeApproach
                && world.Tile(npc) is { } at && world.Tile(leader) is { } there && Distance(at, there) >= EqualRunRestartRange;
            if (!restart) return new(AiPerformKind.Follow, null, AiStartRefusal.AlreadyQueued);
        }
        return new(AiPerformKind.Follow, new GoalRun(npc, default, frame)) { Started = true };
    }

    // ARC-DEV-136 (MIG13 S5b, GT3): the runs the starters' duplicate and alias tests read. The original's equal-goal test (0x44E710) walks every run of the object; a world that keeps no shared
    // table (the default RunsOf) answers none and the run the starter was handed, the object's first, stands for all.
    private static IReadOnlyList<GoalRun> QueuedRuns(IAiGoalWorld world, string npc, GoalRun? current) =>
        world.RunsOf(npc) is { Count: > 0 } all ? all : current is null ? [] : [current];

    private static GoalRunFlags Gait(IAiGoalWorld world, string id, GoalRunFlags flags) =>
        !RunPermitted(world.Mover(id)) ? flags & ~GoalRunFlags.Running : flags;

    // Whether the object may run (the gait function's run test with the encumbrance refusal): a critter whose concealment flag is set runs only with the prowling training master
    // (an apprentice or untrained one sneaks, an expert walks); an unflagged one, and the PC (whose stealth gait the viewer owns), run unless the encumbrance level is
    // RunRefusedEncumbrance (ARC-AI-1711, ledger VBG19).
    // ARC-RENDER-2539 (the gait function 0x42EDC0): whether the step is the stealth walk (animation 3): the concealment flag is set and the prowling training (skill 6) is below expert;
    // a run wanted is ignored then, an expert walks. The PC's stealth gait is the viewer's (as for RunPermitted).
    public static bool Sneaks(AiMoverFacts mover) => !mover.Pc && mover.Prowling && mover.ProwlingTraining < SkillTraining.Expert;

    public static bool RunPermitted(AiMoverFacts mover) => LoadPermitsRun(mover) && GaitPermitsRun(mover);

    /// <summary>ARC-COMBAT-5726 (0x42B940, 0x434400, 0x436AB0; ledger WE9): whether the load lets a critter, the PC or an NPC, begin to run: an encumbrance level below <see cref="RunRefusedEncumbrance"/>. A refusal refuses no goal, it goes on as a walk.</summary>
    [OriginalFunction(0x42B940, OriginalFunctionScope.Partial)]
    [OriginalFunction(0x436AB0, OriginalFunctionScope.Partial)]
    public static bool LoadPermitsRun(AiMoverFacts mover) => mover.Encumbrance < RunRefusedEncumbrance;

    /// <summary>ARC-COMBAT-5726: whether a run with the run flag goes on running: the concealment's test, and the load's unless <paramref name="overloadedRunsOn"/> (the Original setting: nothing in the original clears the run flag for the load,
    /// so an NPC that becomes overloaded on the way runs until the run ends).</summary>
    public static bool KeepsRunning(AiMoverFacts mover, bool overloadedRunsOn) => GaitPermitsRun(mover) && (overloadedRunsOn || LoadPermitsRun(mover));

    private static bool GaitPermitsRun(AiMoverFacts mover) => mover.Pc || !mover.Prowling || mover.ProwlingTraining >= SkillTraining.Master;

    // ---- the goal machine ----

    private enum Move { Next, Push, Pop, PopTwo, Replace, Restart, Wait, End, Kill, Refused, RouteStopped }

    // The walk goals' blocked-step exit (the original's node 10).
    private const int BlockedNode = 10;
    // The walk's node after a window jump that was the last step of its stored path: the original's goal 14 ends the run there (0x42F140); no node of the original's walk goals has the number.
    private const int JumpedNode = 14;

    private readonly record struct Transition(Move Move, int Node = 0, GoalFrame? Frame = null, int Delay = 0,
        AiExecutorReason Reason = AiExecutorReason.None, GoalFrame? Top = null, GoalRunFlags? Flags = null, GoalPathFlags? PathFlags = null);

    private static Transition Next(int node, int delay = 0) => new(Move.Next, node, Delay: delay);
    private static Transition End(AiExecutorReason reason) => new(Move.End, Reason: reason);

    /// <summary>
    /// One step of a run (the stepper 0x423560): nodes of the top goal run until one waits (a positive delay, a restart or the
    /// blocked step's random wait, <see cref="AiRollPurpose.BlockedStepWait"/>) or the run ends. A node names the next node, pushes a goal (with a copy of the parent's data; a push beyond 8 goals ends the run),
    /// pops back (the parent restarts at its first node in the same step; popping the bottom goal finishes the run), replaces
    /// itself, restarts its goal (the step ends), chooses the end step or kills the run. At the end step, in a round, an owner
    /// other than the local PC is charged the round's pending cost in the Original setting (EX6,
    /// <see cref="CombatAnomalyProfile.EndStepRechargesPendingCost"/>); Steamwoven charges nothing there. The 101st node of a step
    /// ends the owner's subturn and kills the run. <paramref name="carried"/> is the reason the run's previous step reported (a reason holds until a node reports
    /// another; ARC-DEV-134: the table's run keeps no overlay reason, so the caller carries it).
    /// </summary>
    [OriginalFunction(0x423560, OriginalFunctionScope.Partial)]
    public static AiGoalStepResult Step(GoalRun run, IAiGoalWorld world, IAiRollSource rolls, CombatAnomalyProfile profile, AiExecutorReason carried = AiExecutorReason.None)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(rolls);
        ArgumentNullException.ThrowIfNull(profile);
        var frames = run.Frames.ToBuilder();
        var flags = run.Flags;
        var pathFlags = run.PathFlags;
        var reason = carried;
        for (var nodes = 1; ; nodes++)
        {
            if (nodes > MaxNodes)
            {
                if (world.InRound && world.RoundActor == run.Owner) world.EndSubturn(run.Owner);
                return new(null, 0, AiRunEnd.NodeLimit, nodes - 1, reason);
            }
            var top = frames[^1];
            var t = Node(run.Owner, top, frames, flags, pathFlags, world, rolls, profile);
            if (t.Reason != AiExecutorReason.None) reason = t.Reason;
            if (t.Flags is { } f) flags = f;
            if (t.PathFlags is { } pf) pathFlags = pf;
            if (t.Top is { } changed) frames[^1] = top = changed;
            switch (t.Move)
            {
                case Move.Next:
                    frames[^1] = top with { Node = t.Node };
                    break;
                case Move.Push:
                    if (frames.Count >= MaxDepth) return new(null, 0, AiRunEnd.Overflow, nodes, reason);
                    frames[^1] = top with { Node = 1 };
                    frames.Add(t.Frame!);
                    break;
                case Move.Pop:
                case Move.PopTwo:
                    var pops = t.Move == Move.Pop ? 1 : 2;
                    for (var i = 0; i < pops && frames.Count > 0; i++)
                    {
                        // The pop runs the popped goal's end node (0x423D10): the cast's attempt goals end their magic run (0x429CD0).
                        EndNode(run.Owner, frames[^1], world);
                        frames.RemoveAt(frames.Count - 1);
                    }
                    if (frames.Count == 0) return new(null, 0, AiRunEnd.Finished, nodes, reason);
                    frames[^1] = frames[^1] with { Node = 1 };
                    break;
                case Move.Replace:
                    // ARC-RENDER-5384 (0x423560): the replaced goal's end node runs, but for the swap of the attack goals; only its write of the pixel offsets is modelled.
                    if (top.Goal is not (GoalType.Attack or GoalType.AttemptAttack) && CentresAtEnd(top.Goal)) world.CentreOnTile(run.Owner);
                    frames[^1] = t.Frame!;
                    break;
                case Move.Restart:
                case Move.Wait:
                    frames[^1] = top with { Node = t.Move == Move.Restart ? 1 : t.Node };
                    return new(run.WithFrames(frames.ToImmutable()) with { Flags = flags, PathFlags = pathFlags }, Math.Max(t.Delay, 0), AiRunEnd.Running, nodes, reason);
                case Move.End:
                    if (profile.EndStepRechargesPendingCost && world.PendingCost > 0 && !world.Mover(run.Owner).Pc) Consume(world, run.Owner, world.PendingCost);
                    // Then the end node of every goal of the run (0x4239F9), the top first.
                    for (var i = frames.Count - 1; i >= 0; i--) EndNode(run.Owner, frames[i], world);
                    return new(null, 0, AiRunEnd.EndStep, nodes, reason);
                default:
                    return new(null, 0, AiRunEnd.Killed, nodes, reason);
            }
            if (t.Delay > 0) return new(run.WithFrames(frames.ToImmutable()) with { Flags = flags, PathFlags = pathFlags }, t.Delay, AiRunEnd.Running, nodes, reason);
        }
    }

    private static Transition Node(string owner, GoalFrame top, ImmutableArray<GoalFrame>.Builder frames, GoalRunFlags flags, GoalPathFlags pathFlags,
        IAiGoalWorld world, IAiRollSource rolls, CombatAnomalyProfile profile) => top.Goal switch
    {
        GoalType.Attack => AttackNode(owner, top, world, profile),
        GoalType.AttemptAttack => AttemptAttackNode(owner, top, world),
        GoalType.CombatApproach => CombatApproachNode(owner, top, flags, world, profile),
        GoalType.MeleeApproach or GoalType.RangedApproach or GoalType.AttemptMove => WalkNode(owner, top, frames, flags, pathFlags, world, rolls, profile),
        GoalType.Flee => FleeNode(owner, top, flags, world),
        GoalType.MoveAway => MoveAwayNode(owner, top, frames, flags, world, profile),
        GoalType.RunToTile or GoalType.MoveNearTile or GoalType.RunNearTile => RunToTileNode(owner, top, flags, world),
        GoalType.PleaseMove => PleaseMoveNode(owner, top, flags, world, rolls),
        GoalType.Follow or GoalType.SpreadOut => FollowNode(owner, top, world),
        GoalType.MoveNear or GoalType.RunNear => MoveNearNode(owner, top, flags, world),
        GoalType.CastSpell or GoalType.CastSpellWithAnimation => CastNode(owner, top, world),
        GoalType.AttemptSpell or GoalType.AttemptSpellWithAnimation => AttemptSpellNode(owner, top, world),
        GoalType.UseSkill => UseSkillNode(owner, top, flags, world),
        GoalType.AttemptSkill => AttemptSkillNode(owner, top, world),
        GoalType.AttemptPickpocket => AttemptPickpocketNode(owner, top, world),
        GoalType.AttemptPickLocks => AttemptPickLocksNode(owner, top, world),
        GoalType.ThrowItem => ThrowItemNode(owner, top, world),
        GoalType.UseItem => UseItemNode(owner, top, world),
        GoalType.UseItemWithSkill => UseItemWithSkillNode(owner, top, world),
        GoalType.PickupItem => PickupNode(owner, top, world),
        GoalType.AttemptPickup => AttemptPickupNode(owner, top, world),
        GoalType.AnimateStunned => StunNode(owner, top, world),
        GoalType.KnockDown => KnockDownNode(owner, top, world),
        GoalType.GetUp => GetUpNode(owner, top, world),
        GoalType.Dying => DyingNode(owner, top, world),
        GoalType.Animate => AnimateNode(owner, top, world),
        GoalType.AnimateKneelMagicHands => KneelNode(owner, top, world),
        GoalType.AnimateReverse => ReverseNode(owner, top, world),
        GoalType.Wander or GoalType.WanderSeekDarkness => WanderNode(owner, top, world, rolls),
        GoalType.Fidget => FidgetNode(owner, top, world, profile),
        // ARC-DEV-209 (GT49): the opener goals a walker pushes at a closed door (the same nodes as the hero's, over the door ports).
        GoalType.OpenDoor or GoalType.AttemptOpenDoor or GoalType.CloseDoor or GoalType.AttemptCloseDoor => OpenerNode(owner, top, world),
        _ => PauseNode(top),
    };

    // ---- the wander goals (65, 66; ARC-AI-1313, nodes 0x425930 and 0x425D60) ----

    /// <summary>ARC-AI-1313: the delay of both exits of the wander goal's one node (the descriptors' node records: false restarts the goal after 300 ms, true replaces it by the walk after 300 ms).</summary>
    public const int WanderRetryMs = 300;

    /// <summary>
    /// ARC-AI-1313 (0x425930, 0x425D60, F1, one reader): the one node of the wander goals. The frame holds the tether tile (the standpoint) and the radius (4). The node draws a tile within the radius of the tether
    /// (two draws of −radius..radius, x then y), for goal 66 refuses it unless it is **not lighter** than the tile the NPC stands on (the light read at both tiles; refused: no plan, restart after 300 ms), plans a path to it and
    /// accepts it when a path exists and is **at most the radius** steps long: the goal then becomes the walk to that tile (goal 7, <see cref="Move.Replace"/>) after 300 ms. A tile with no path or a longer one is tried
    /// again with request flag 1 in the original (the path may end on an occupied tile); that second request is not made here, the node asks once (the walk it starts, goal 7, plans both requests). When the draw fails the goal restarts after 300 ms, and a
    /// non-PC's subturn ends first in a round (0x4B7C90). The wander never ends by itself: a walk that reaches its tile ends the run, and the standpoint step starts the next wander at the NPC's next tick.
    /// </summary>
    [OriginalFunction(0x425930, OriginalFunctionScope.Partial)]
    [OriginalFunction(0x425D60, OriginalFunctionScope.Partial)]
    private static Transition WanderNode(string owner, GoalFrame goal, IAiGoalWorld world, IAiRollSource rolls)
    {
        if (goal.Tile is not { } tether || world.Tile(owner) is not { } at) return End(AiExecutorReason.ObjectGone);
        var radius = goal.Range;
        var x = tether.X + rolls.Roll(AiRollPurpose.WanderOffset, -radius, radius);
        var y = tether.Y + rolls.Roll(AiRollPurpose.WanderOffset, -radius, radius);
        var destination = new CellCoord(x, y);
        // The dark wander keeps to tiles that are not lighter than the NPC's own (0x4D9240 at both, "not lighter" is at most).
        if (goal.Goal == GoalType.WanderSeekDarkness && world.CellLight(destination) > world.CellLight(at))
            return new(Move.Restart, Delay: WanderRetryMs, Reason: AiExecutorReason.WanderRetry);
        var request = new AiPathRequest(AiPathKind.ToTile, null, destination, 0, false, false);
        var path = Plan(world, owner, request);
        // ARC-AI-1444 (WG3): the second try, request flag 1 (the tile's gate skipped, the route one step short), follows both a missing path and one longer than the radius.
        if (path is null || path.Steps.Length > radius) path = Plan(world, owner, request with { StopsShort = true });
        if (path is not null && path.Steps.Length <= radius)
            return new(Move.Replace, Frame: new GoalFrame(GoalType.MoveNearTile, tile: destination, range: radius), Delay: WanderRetryMs, Reason: AiExecutorReason.WanderWalk);
        if (world.InRound && world.RoundActor == owner && !world.Mover(owner).Pc) world.EndSubturn(owner);
        return new(Move.Restart, Delay: WanderRetryMs, Reason: AiExecutorReason.WanderRetry);
    }

    // ---- the opener goals a walker pushes (11, 12, 49, 50; ARC-DEV-209, GT39–GT41, GT49) ----

    /// <summary>The restart delay of the walker's push of goal 11 at a closed door (GT49 node 8: 50 ms).</summary>
    public const int DoorPushDelayMs = 50;

    private static Transition OpenerNode(string owner, GoalFrame goal, IAiGoalWorld world)
    {
        if (world.Doors is not { } doors) return new(Move.Kill);
        // The use node of goal 12 (node 6, 0x428A10) charges the opener 2 action points (free outside a round and for an opener that is not the current participant, which the world's charge decides).
        if (goal.Goal == GoalType.AttemptOpenDoor && goal.Node == 6) ChargeSmall(world, owner);
        return DoorNode(owner, goal, doors);
    }

    // ---- the attack (goals 18, 19, 79) ----

    private static Transition AttackNode(string owner, GoalFrame goal, IAiGoalWorld world, CombatAnomalyProfile profile)
    {
        var target = goal.Target;
        switch (goal.Node)
        {
            case 1:
                // 0x429450 fails → pop (AG2: no end step, so no EX6 charge; popping the bottom goal finishes the run).
                return target is not null && world.Tile(target) is not null && !world.DeadCritter(target) ? Next(2) : new(Move.Pop, Reason: AiExecutorReason.AttackTargetGone);
            case 2:
                if (AttackPossible(world.AttackFacts(owner, target!))) return Next(3);
                if (world.InRound && world.RoundActor == owner) world.EndSubturn(owner);
                return End(AiExecutorReason.AttackImpossible);
            case 3:
            case 4:
                return Readiness(owner, goal, world) is { } ready ? ready : Next(goal.Node + 1);
            case 5:
                return InReach(world.Reach(owner, target!))
                    ? new(Move.Replace, Frame: new GoalFrame(GoalType.AttemptAttack, target, range: goal.Range, sound: goal.Sound), Reason: AiExecutorReason.AttackInReach)
                    : Next(6);
            case 6:
                return new(Move.Next, 7, Top: goal with { Range = 1 });
            case 7:
                return AttackArrived(world, owner, target!, goal.Range, profile)
                    ? Next(8)
                    : new(Move.Push, Frame: Child(GoalType.CombatApproach, goal), Reason: AiExecutorReason.AttackApproach);
            default:
                return NoWay(owner, world, AiExecutorReason.AttackBlocked, endsSubturn: false);
        }
    }

    // The approach's arrival test (0x425130, ledger AP1): within the range and a clear step toward the target. Steamwoven asks whether the target can be struck from here instead
    // (CombatAnomalyProfile.BlockedAttackerStandsStill): a clear step past a blocked line is no arrival, and an open line past an object that stops the step is one.
    private static bool AttackArrived(IAiGoalWorld world, string owner, string target, int range, CombatAnomalyProfile profile) =>
        Within(world, owner, target, range) && (profile.BlockedAttackerStandsStill ? world.FirstStepClear(owner, target, false) : InReach(world.Reach(owner, target)));

    // Knocked down → get up (goal 63); concealed (not a PC) → unconceal (goal 54). Each is a subgoal after which the goal restarts.
    private static Transition? Readiness(string owner, GoalFrame goal, IAiGoalWorld world)
    {
        var mover = world.Mover(owner);
        // ARC-DEV-137 (MIG13 S6): a critter lying conscious gets up through the real get-up goal (GT30), pushed above the goal, which restarts when the get-up ends.
        if (goal.Node == 3 && mover.KnockedDown) return new(Move.Push, Frame: GetUpFrame());
        if (goal.Node == 4 && mover.Concealed && !mover.Pc) return new(Move.Restart, Delay: world.Unconceal(owner));
        return null;
    }

    private static Transition AttemptAttackNode(string owner, GoalFrame goal, IAiGoalWorld world)
    {
        var target = goal.Target!;
        switch (goal.Node)
        {
            case 1:
                if (world.Tile(target) is null || !InReach(world.Reach(owner, target))) return End(AiExecutorReason.AttackBlocked);
                var cost = world.AttackCost(owner);
                if (!Check(world, owner, cost)) return new(Move.Kill, Reason: AiExecutorReason.Unpaid);
                Consume(world, owner, cost);
                var swing = world.BeginAttack(owner, target);
                if (swing.Failed) return End(AiExecutorReason.AttackNoArt);
                // ARC-COMBAT-5606 (RT13): an action frame past the last frame: the paid swing plays to its end and the hit step is never reached.
                if (swing.NoHit) return Next(3, Math.Max(swing.WholeMs, 1));
                return Next(2, Math.Max(swing.ActionFrameMs, 1)) with { Top = goal with { RestMs = Math.Max(swing.RestMs, 0) } };
            case 2:
                // The action frame: in reach → the hit step; out of reach → no hit, the action points are spent.
                var hit = world.Tile(target) is not null && InReach(world.Reach(owner, target));
                if (hit) world.Hit(owner, target);
                if (hit && world.FireOnTiming(owner) is { } next) return new(Move.Next, 4, Delay: next.TestMs, Reason: AiExecutorReason.AttackHit);
                return new(Move.Next, 3, Delay: Math.Max(goal.RestMs, 1), Reason: hit ? AiExecutorReason.AttackHit : AiExecutorReason.AttackOutOfReach);
            case 4:
                return FireOnNode(goal, world.FireOnTiming(owner), () =>
                {
                    if (!RealTimeCombatRules.FiresOn(world.InRound, world.SuppliedToFireOn(owner), world.BacksOff(owner), AttackPossible(world.AttackFacts(owner, target)))) return false;
                    world.FireOn(owner, target);
                    return true;
                });
            default:
                // The repeat test (0x429760) lets only a PC in combat mode with auto-attack go on; an NPC's goal ends after one attack.
                return new(Move.Pop);
        }
    }

    private static Transition CombatApproachNode(string owner, GoalFrame goal, GoalRunFlags flags, IAiGoalWorld world, CombatAnomalyProfile profile)
    {
        var target = goal.Target!;
        switch (goal.Node)
        {
            case 1:
                return AttackArrived(world, owner, target, goal.Range, profile) ? new(Move.Pop) : Next(3);
            case 3:
            case 4:
                return Readiness(owner, goal, world) is { } ready ? ready : Next(goal.Node + 1);
            default:
                var path = Plan(world, owner, new(AiPathKind.Attack, target, null, goal.Range, false, Running(world, owner, flags)));
                if (path is null) return NoPath(owner, world, AiExecutorReason.AttackNoPath);
                if (goal.Sound is { } sound) world.PlaySound(owner, sound);
                var walk = GoalType.MeleeApproach;
                if (world.Reach(owner, target).WeaponRange > 1) walk = GoalType.RangedApproach;
                return new(Move.Push, Frame: Child(walk, goal) with { Sound = null, Path = path.Steps, PlannedTargetTile = world.Tile(target) },
                    Top: goal with { Sound = null });
        }
    }

    // ---- the walk goals (5, 61, 80) ----

    [OriginalFunction(0x425430, OriginalFunctionScope.Partial)]
    private static Transition WalkNode(string owner, GoalFrame goal, ImmutableArray<GoalFrame>.Builder frames, GoalRunFlags flags, GoalPathFlags pathFlags,
        IAiGoalWorld world, IAiRollSource rolls, CombatAnomalyProfile profile)
    {
        var target = goal.Target;
        if (goal.Node == BlockedNode)
        {
            // Node 10: 2 action points; the plain walk and the ranged approach end the run, the melee approach re-plans (EX20).
            ChargeSmall(world, owner);
            return goal.Goal == GoalType.MeleeApproach ? new(Move.Pop, Reason: AiExecutorReason.StepBlocked) : End(AiExecutorReason.StepBlocked);
        }
        // Ledger R6352-3: the whole run ends with every goal in it, whatever it was made for.
        if (goal.Node == JumpedNode) return End(AiExecutorReason.WindowEndsRun);
        // The slip comes at the centre of the walked tile, before the end of the path, a retarget and the points of the next tile. The fall's start has interrupted this run already; a run it could not interrupt ends here.
        if (goal.PathIndex > 0 && world.SlipsOnArrival(owner)) return new(Move.Kill, Reason: AiExecutorReason.Slipped);
        // ARC-WORLD-4162 (0x425430, goal 5 node 5; the hero's step node shares it): a retarget in place (GS14) set the run's replan flag; the step under way has ended (the walk reaches this node
        // only between steps), so the walk charges one step's cost (0x430FC0, in a round for the critter whose turn it is; a refusal kills the run as an unpaid step does), clears the flag,
        // drops the rest of the segment and pops to the plan goal (3, 4, 7, 55), which plans again from the tile the walker stands on. No wait. The charge is read in F1 only (ledger RW1).
        if (goal.Goal == GoalType.AttemptMove && (pathFlags & GoalPathFlags.Replan) != 0)
        {
            if (!CountRetarget(owner, goal, frames, flags, world, handOver: true)) return new(Move.Kill);
            var replanCost = TurnBasedRules.StepCost(Running(world, owner, flags), world.Mover(owner).Fatigue);
            if (!Check(world, owner, replanCost)) return new(Move.Kill, Reason: AiExecutorReason.Unpaid);
            Consume(world, owner, replanCost);
            return new(Move.Pop, PathFlags: pathFlags & ~GoalPathFlags.Replan);
        }
        // ARC-COMBAT-5395: the approaches' own retarget (0x4254C0, 0x425590) counts a run step too; goal 61 hands the count to its parent, goal 80 pops that parent as well, so its count is lost.
        if (goal.Goal == GoalType.MeleeApproach && target is not null && world.Tile(target) != goal.PlannedTargetTile)
            return CountRetarget(owner, goal, frames, flags, world, handOver: true) ? new(Move.Pop) : new(Move.Kill);
        if (goal.Goal == GoalType.RangedApproach && target is not null)
        {
            if (world.Tile(target) != goal.PlannedTargetTile) return CountRetarget(owner, goal, frames, flags, world, handOver: false) ? new(Move.PopTwo) : new(Move.Kill);
            var reach = world.Reach(owner, target);
            if (RangedApproachStops(world.AttackFacts(owner, target), reach, profile))
            {
                // The callback writes the weapon's range into the goals' range and stops the approach.
                for (var i = 0; i < frames.Count; i++) frames[i] = frames[i] with { Range = Math.Max(reach.WeaponRange, 1) };
                return new(Move.PopTwo, Top: frames[^1]);
            }
        }
        if (goal.PathIndex >= goal.Path.Length) return new(Move.Pop);
        var next = goal.Path[goal.PathIndex];
        // A walk that begins while the body still ends another step begins at that step's centre (ledger R7009-1). A way planned from the tile the body has left since is planned again.
        if (goal.PathIndex == 0)
        {
            if (world.FirstStepWait(owner, next) is not { } wait) return new(Move.Kill, Reason: AiExecutorReason.Slipped);
            if (wait > 0) return new(Move.Wait, goal.Node, Delay: wait);
            if (world.Tile(owner) is { } stands && Distance(stands, next) > 1) return new(Move.Pop);
        }
        var flight = (flags & GoalRunFlags.Flight) != 0;
        // ARC-AI-3908 (ledger EX20, LR12): the original tests the tile of a living critter only on the stored path's last step (0x427110), unless run flag 0x400 (flight) is set.
        var lastOfPath = goal.PathIndex == goal.Path.Length - 1;
        // ARC-SCRIPT-4159: whose walk this is stands on the run's bottom goal.
        var scripted = (frames[0].Flags & GoalFrameFlags.ScriptWalk) != 0;
        switch (world.StepBlocked(owner, next, flight, lastOfPath, scripted))
        {
            case AiStepBlock.Occupied:
                // The step's wait, which ends the step even when it draws 0 (the run goes on in the next frame). A critter on the step is tested before the door (0x4270B0, GT49 nodes 4 to 6 precede node 7).
                var wait = rolls.Roll(AiRollPurpose.BlockedStepWait, 0, BlockedStepWaitMs);
                return new(Move.Wait, BlockedNode, Delay: wait, Reason: AiExecutorReason.StepBlocked);
            case AiStepBlock.CannotStart:
                // No wait drawn; the step still ends here (inference: the next frame goes on at node 10), so a melee walk that keeps
                // re-planning onto a step that cannot start does not spin within one step.
                return new(Move.Wait, BlockedNode, Reason: AiExecutorReason.StepBlocked);
            // Ledger R5882-4: the door node comes before the refused step start, so in Original the held walker opens the door and is refused when it comes back. A window has a node of its own before the door's: no opener there.
            case AiStepBlock.Held when profile.HeldWalkerOpensDoor && !world.WindowOn(owner, next) && world.ClosedDoorOn(owner, next, scripted) is { } shut:
                return new(Move.Push, Frame: OpenDoorFrame(shut), Delay: DoorPushDelayMs, Reason: AiExecutorReason.DoorPush);
            case AiStepBlock.Held:
                // The refused step start leads to node 10, which charges its 2 action points and ends the run of goals 5 and 80; no wait is drawn and nothing of the walk is left when the hold ends (GT148, GT213; ARC-AI-5882).
                if (goal.Goal != GoalType.MeleeApproach) return new(Move.Wait, BlockedNode, Reason: AiExecutorReason.StepBlocked);
                // Goal 61's node 10 pops to the goal that planned it (8 or 79), which plans and pushes the same walk again in the same runner call until the node guard ends the owner's subturn and kills the run. The guard's
                // outcome is taken at once: the repeated plans of the same path change nothing else.
                if (world.InRound && world.RoundActor == owner) world.EndSubturn(owner);
                return new(Move.Kill, Reason: AiExecutorReason.StepHeld);
            case AiStepBlock.Replan:
                // ARC-MAGIC-5460 (Steamwoven): back to the goal that planned the segment, as at the segment's end; its plan sees the piece, and when there is no way the walk ends there as any without a path.
                return new(Move.Pop, Reason: AiExecutorReason.StepBlocked);
            case AiStepBlock.Clear:
                break;
            default:
                throw new InvalidOperationException("The world answered an undefined step block.");
        }
        // GT49 nodes 7 and 8, at the start of each tile step: a closed idle door on the step is opened by the walker's push of goal 11 (the same goals 11 → 12 → 70 as the hero's use), the walk
        // resuming at node 1 when 12 pops; the push comes back after 50 ms.
        if (world.ClosedDoorOn(owner, next, scripted) is { } door) return new(Move.Push, Frame: OpenDoorFrame(door), Delay: DoorPushDelayMs, Reason: AiExecutorReason.DoorPush);
        var mover = world.Mover(owner);
        // ARC-COMBAT-5395 (0x42EDC0, 0x430FC0): a runner out of fatigue walks and its run loses the run flag, so it walks on after it recovers.
        if (mover.Fatigue < 1) flags &= ~GoalRunFlags.Running;
        var running = Running(world, owner, flags);
        var cost = TurnBasedRules.StepCost(running, mover.Fatigue);
        // Ledger R6352-1: the jump is not paid in Original. The points of a step are asked for at the centre of a walked tile, whatever comes next; a jump that begins the path asks nothing.
        var jump = world.WindowOn(owner, next);
        var free = jump && profile.WindowJumpIsFree;
        if (!(free && goal.PathIndex == 0) && !Check(world, owner, cost)) return new(Move.Kill, Reason: AiExecutorReason.Unpaid);
        // ARC-COMBAT-5628 (0x4B8040, GT230): the current participant's walk covers its tiles at once: one jump over the stored path in Original.
        var at = world.Tile(owner) ?? next;
        // A window (node 6, 0x427640) comes before the walk of a turn at once, so it is jumped as on any walk; in Original a later tile of the row is not asked.
        var fast = !jump && world.FastWalk(owner);
        if (fast && world.FastWalkIsOneJump) return NpcJump(owner, goal, at, frames, flags, world);
        if (!free) Consume(world, owner, cost);
        if (fast)
        {
            // ARC-COMBAT-5628 (Steamwoven): an ordinary step taken at once. The segment's end leaves the stepper once, so a long row stays under its node guard; a tile with a script runs it first, since it may end the walk.
            if (!world.JumpTo(owner, at, next)) return End(AiExecutorReason.StepBlocked);
            var counted = running ? world.CountRunStep(owner, goal.RunSteps, replan: false) : goal.RunSteps;
            var met = world.StepMeetsTrap(owner, next);
            return new(Move.Next, 1, Delay: lastOfPath || met || world.EntryActs(owner, next) || world.Mover(owner).CannotTurn ? 1 : 0,
                Top: goal with { PathIndex = met ? goal.Path.Length : goal.PathIndex + 1, RunSteps = counted }, Flags: flags);
        }
        var ms = lastOfPath || flight ? world.BeginStep(owner, next, running) : world.BeginCritterUntestedStep(owner, next, running, scripted);
        var count = running && !free ? world.CountRunStep(owner, goal.RunSteps, replan: false) : goal.RunSteps;
        // Ledger R6352-3: a jump that is the path's last step ends the run.
        if (jump && lastOfPath && profile.WindowJumpEndsOrder)
        {
            if (!profile.WindowJumpPassesTraps) world.StepMeetsTrap(owner, next);
            return new(Move.Next, JumpedNode, Delay: Math.Max(ms, 1), Top: goal with { PathIndex = goal.PathIndex + 1, RunSteps = count }, Flags: flags);
        }
        // ARC-WORLD-1469 (TT9): a trap object on the tile the step started onto is met at once; a spotted or fired trap ends the walk on that tile (the original's path index := its length).
        var trapped = !(jump && profile.WindowJumpPassesTraps) && world.StepMeetsTrap(owner, next);
        return new(Move.Next, 1, Delay: Math.Max(ms, 1), Top: goal with { PathIndex = trapped ? goal.Path.Length : goal.PathIndex + 1, RunSteps = count }, Flags: flags);
    }

    // ARC-COMBAT-5395: a retarget's extra run step. The nodes 0x425430 (goal 5) and 0x4254C0 (goal 61) write the count into the parent frame, so the new path goes on from it. False when the charge knocked the runner
    // out: its runs are over, so no node goes on.
    [OriginalFunction(0x4254C0, OriginalFunctionScope.Partial)]
    private static bool CountRetarget(string owner, GoalFrame goal, ImmutableArray<GoalFrame>.Builder frames, GoalRunFlags flags, IAiGoalWorld world, bool handOver)
    {
        var count = goal.RunSteps;
        if (Running(world, owner, flags) && world.Mover(owner).Fatigue >= 1)
        {
            var held = world.Mover(owner).CannotTurn; // a held walker's run ends at its step start (ARC-AI-5882): no charge ended it here
            count = world.CountRunStep(owner, count, replan: true);
            if (!held && world.Mover(owner).CannotTurn) return false;
        }
        if (handOver && frames.Count > 1) frames[^2] = frames[^2] with { RunSteps = count };
        return true;
    }

    // ---- the flight (goals 25, 52) ----

    private static Transition FleeNode(string owner, GoalFrame goal, GoalRunFlags flags, IAiGoalWorld world)
    {
        switch (goal.Node)
        {
            case 1:
                var running = RunPermitted(world.Mover(owner)) || Running(world, owner, flags);
                return new(Move.Next, 2, Flags: running ? flags | GoalRunFlags.Running : flags & ~GoalRunFlags.Running);
            case 2:
                return new(Move.Next, 3, Top: goal with { Range = FleeRange });
            default:
                if (Within(world, owner, goal.Target, goal.Range) && world.FirstStepClear(owner, goal.Target!, true))
                    return new(Move.Push, Frame: Child(GoalType.MoveAway, goal), Reason: AiExecutorReason.FleeEscapeLine);
                ChargeSmall(world, owner);
                return End(AiExecutorReason.FleeSafe);
        }
    }

    private static Transition MoveAwayNode(string owner, GoalFrame goal, ImmutableArray<GoalFrame>.Builder frames, GoalRunFlags flags,
        IAiGoalWorld world, CombatAnomalyProfile profile)
    {
        var source = goal.Target;
        // The spread-out order's move-away has no flight flag; Steamwoven sets no NO_FLEE from it (EX12).
        var spreadOut = frames.Count > 1 && frames[^2].Goal == GoalType.SpreadOut;
        var marks = !spreadOut || profile.SpreadOutSetsNoFlee;
        switch (goal.Node)
        {
            case 1:
            case 2:
                return Readiness(owner, goal with { Node = goal.Node + 2 }, world) is { } ready ? ready : Next(goal.Node + 1);
            case 3:
                return Within(world, owner, source, goal.Range) && world.FirstStepClear(owner, source!, true) ? Next(5) : new(Move.Pop);
            case 5:
                var flight = (flags & GoalRunFlags.Flight) != 0;
                if (source is not null && !world.Gone(source) && !world.Mover(owner).Entangled
                    && world.Tile(source) is { } from && world.Tile(owner) is { } at)
                {
                    var path = Plan(world, owner, new(AiPathKind.Escape, source, EscapeDestination(from, at, goal.Range), goal.Range, flight, Running(world, owner, flags)));
                    if (path is not null)
                    {
                        if (path.StraightStoppedShort && marks) world.SetNoFlee(owner);
                        return new(Move.Push, Frame: Child(GoalType.AttemptMove, goal) with { Path = path.Steps },
                            Reason: spreadOut ? AiExecutorReason.SpreadOutAway : AiExecutorReason.FleeEscapeLine);
                    }
                }
                if (world.InRound && world.RoundActor == owner && !world.Mover(owner).Pc) world.EndSubturn(owner);
                if (world.Mover(owner).CannotTurn) return End(AiExecutorReason.FleeCornered);
                if (source is not null) world.Face(owner, source);
                if (marks) world.SetNoFlee(owner);
                return End(AiExecutorReason.FleeCornered);
            default:
                return Next(5);
        }
    }

    // ---- the run to a tile (goal 4) and the walk to a tile (goal 7, ARC-DEV-170, GT124) ----
    // Goal 55 (ARC-DEV-231, the script run to, GT161: inferred to have the nodes of goal 7, as goal 7 has those of goal 3). Goal 7 has the nodes of goal 3 (exact arrival, plan, walk the segment, plan again); its planner 0x427730 also lets the path end on an occupied destination, which the step
    // check then waits out. Its run has no running flag unless a retarget kept a run's: a plain walk.

    [OriginalFunction(0x427730, OriginalFunctionScope.Partial)]
    private static Transition RunToTileNode(string owner, GoalFrame goal, GoalRunFlags flags, IAiGoalWorld world)
    {
        if (goal.Tile is not { } tile || world.Tile(owner) is not { } at) return End(AiExecutorReason.ObjectGone);
        if (at == tile) return new(Move.Pop, Reason: AiExecutorReason.RunToTile);
        var request = new AiPathRequest(AiPathKind.ToTile, null, tile, 0, false, Running(world, owner, flags)) { Scripted = (goal.Flags & GoalFrameFlags.ScriptWalk) != 0, FacingFirst = goal.Goal is GoalType.RunToTile or GoalType.PleaseMove };
        var path = Plan(world, owner, request);
        // ARC-SCRIPT-4159, ARC-WORLD-4161 (0x427730): a walk to a held tile goes up to it, whoever started it. Only goals 7 and 55 plan twice; a run of goal 4 a script retargeted keeps its own planner.
        if (path is null && goal.Goal is GoalType.MoveNearTile or GoalType.RunNearTile) path = Plan(world, owner, request with { StopsShort = true });
        if (path is null) return NoPath(owner, world, AiExecutorReason.NoPath);
        return new(Move.Push, Frame: Child(GoalType.AttemptMove, goal) with { Path = path.Steps }, Reason: AiExecutorReason.RunToTile);
    }

    /// <summary>
    /// Goal 68, the order to step aside (ARC-AI-1315, descriptor 0x5ADDD0, ledger VAG4): node 1 (0x424E00) chooses the tile once (<see cref="AiTileSharerRules.StepTile"/>; none clear
    /// pops the goal), then nodes 2 to 8 are the run to a tile's (goals 3 and 4: arrival test 0x424D90, get up, unconceal, plan 0x426040, push 5 walk, the pause when no path):
    /// <see cref="RunToTileNode"/>. The delay code -3 after node 1 is a global whose value is whatever the last writer left (a projectile tick's 35 ms, else none); no wait is
    /// modelled (A).
    /// </summary>
    private static Transition PleaseMoveNode(string owner, GoalFrame goal, GoalRunFlags flags, IAiGoalWorld world, IAiRollSource rolls)
    {
        if (goal.Tile is null)
        {
            if (AiTileSharerRules.StepTile(world, owner, rolls) is not { } tile) return new(Move.Pop, Reason: AiExecutorReason.PleaseMoveNoTile);
            goal = goal with { Tile = tile };
        }
        return RunToTileNode(owner, goal, flags, world) with { Top = goal };
    }

    // ---- following (goals 24, 69, 8, 56) ----

    private static Transition FollowNode(string owner, GoalFrame goal, IAiGoalWorld world)
    {
        var leader = goal.Target;
        if (leader is null || world.Tile(leader) is not { } there || world.Tile(owner) is not { } at || world.Gone(leader))
            return End(AiExecutorReason.ObjectGone);
        var spread = world.Mover(owner).SpreadOut;
        var range = spread ? SpreadOutFollowRange : FollowRange;
        var distance = Distance(at, there);
        if (goal.Goal == GoalType.SpreadOut && distance < (spread ? SpreadOutAway : SpreadOutAwayNoFlag))
            return new(Move.Push, Frame: Child(GoalType.MoveAway, goal) with { Range = range }, Top: goal with { Range = range },
                Reason: AiExecutorReason.SpreadOutAway);
        if (distance <= range && world.FirstStepClear(owner, leader, false))
        {
            ChargeSmall(world, owner);
            return new(Move.Restart, Delay: FollowRecheckMs, Top: goal with { Range = range }, Reason: AiExecutorReason.FollowInRange);
        }
        var walk = distance <= range + FollowWalkMargin;
        var near = new GoalFrame(walk ? GoalType.MoveNear : GoalType.RunNear, leader, range: range);
        var reason = walk ? AiExecutorReason.FollowWalk : AiExecutorReason.FollowRun;
        // ARC-AI-5715 (goal table 0x5B03D0, node 4 of goals 24 and 69): both become the walk or run near, so nothing of them is left under it and its arrival ends the run.
        return new(Move.Replace, Frame: near, Reason: reason);
    }

    private static Transition MoveNearNode(string owner, GoalFrame goal, GoalRunFlags flags, IAiGoalWorld world)
    {
        var leader = goal.Target;
        if (leader is null || world.Tile(leader) is not { } there || world.Tile(owner) is not { } at) return End(AiExecutorReason.ObjectGone);
        if (Distance(at, there) <= goal.Range && world.FirstStepClear(owner, leader, false)) return new(Move.Pop, Reason: AiExecutorReason.FollowInRange);
        // The run near runs unless encumbered; the walk near keeps the run's gait (an item-use run an NPC above 8 fatigue started
        // runs, AG16; a follower's walks).
        var runNear = goal.Goal == GoalType.RunNear;
        var running = runNear && RunPermitted(world.Mover(owner)) || Running(world, owner, flags);
        var gait = runNear ? running ? flags | GoalRunFlags.Running : flags & ~GoalRunFlags.Running : flags;
        var path = Plan(world, owner, new(AiPathKind.Near, leader, null, goal.Range, false, running) { NearOccupied = (flags & GoalRunFlags.NearOccupied) != 0 });
        if (path is null) return NoPath(owner, world, AiExecutorReason.NoPath);
        // ARC-AI-5715 (goal table 0x5B03D0): the run near walks with goal 5, which asks nothing of the leader before its segment ends and ends the whole run at a blocked step; the walk near walks with goal 61, which
        // plans again at the next step when the leader moved and after a blocked step.
        var walk = runNear ? Child(GoalType.AttemptMove, goal) with { Path = path.Steps } : Child(GoalType.MeleeApproach, goal) with { Path = path.Steps, PlannedTargetTile = there };
        return new(Move.Push, Frame: walk, Flags: gait,
            Reason: running ? AiExecutorReason.FollowRun : AiExecutorReason.FollowWalk);
    }

    // ---- the pause (goal 6) and the common ends ----

    private static Transition PauseNode(GoalFrame goal) => goal.Node == 1 ? Next(2, NoPathPauseMs) : new(Move.End);

    // A planner found no path (the common node 0x4246D0): in real time the pause goal, whose only node ends the run after a
    // second; in a round the run ends at once and the planner's failure ends a non-PC's subturn (0x4B7C90).
    private static Transition NoPath(string owner, IAiGoalWorld world, AiExecutorReason reason) => NoWay(owner, world, reason, endsSubturn: true);

    private static Transition NoWay(string owner, IAiGoalWorld world, AiExecutorReason reason, bool endsSubturn)
    {
        if (!world.InRound) return new(Move.Push, Frame: new GoalFrame(GoalType.MoveToPause), Reason: reason);
        if (endsSubturn && world.RoundActor == owner && !world.Mover(owner).Pc) world.EndSubturn(owner);
        return End(reason);
    }

    private static AiPath? Plan(IAiGoalWorld world, string owner, AiPathRequest request)
    {
        var path = world.PlanPath(owner, request);
        if (path is null || path.Steps.IsDefaultOrEmpty) return null;
        return path.Steps.Length > SegmentSteps ? path with { Steps = path.Steps[..SegmentSteps] } : path;
    }

    private static GoalFrame Child(GoalType goal, GoalFrame parent) =>
        new(goal, parent.Target, parent.Tile, parent.Range, parent.Sound) { Item = parent.Item, Skill = parent.Skill, SpellRun = parent.SpellRun, RunSteps = parent.RunSteps };

    private static bool Within(IAiGoalWorld world, string owner, string? target, int range) =>
        target is not null && world.Tile(target) is { } there && world.Tile(owner) is { } at && Distance(at, there) <= range;

    private static bool Running(IAiGoalWorld world, string owner, GoalRunFlags flags) =>
        (flags & GoalRunFlags.Running) != 0 && KeepsRunning(world.Mover(owner), world.OverloadedRunsOn);

    // ---- action points ----

    // The action-point check (0x4B7790): outside a round and for another critter it passes; for the actor it writes the pending
    // cost and passes when the action points cover it, or for the local PC with action points left and fatigue above 1.
    private static bool Check(IAiGoalWorld world, string owner, int cost)
    {
        if (!world.InRound || world.RoundActor != owner) return true;
        world.PendingCost = cost;
        var mover = world.Mover(owner);
        return TurnBasedRules.CanAfford(world.ActionPoints(owner), cost, mover.Pc, mover.Fatigue);
    }

    // The consume (0x4B7CD0) acts only for the critter whose turn it is in a round.
    private static void Consume(IAiGoalWorld world, string owner, int cost)
    {
        if (world.InRound && world.RoundActor == owner) world.Consume(owner, cost);
    }

    // 0x433270: 2 action points for any object but the local PC.
    private static void ChargeSmall(IAiGoalWorld world, string owner)
    {
        if (!world.Mover(owner).Pc) Consume(world, owner, SmallCharge);
    }
}
