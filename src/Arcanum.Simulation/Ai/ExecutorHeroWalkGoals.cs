using System.Collections.Immutable;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;

namespace Arcanum.Simulation.Ai;

/// <summary>What a plan of the hero's walk answered (<see cref="IAiHeroWalkWorld.PlanWalk"/>).</summary>
public enum AiHeroPlanOutcome
{
    /// <summary>A path was planned.</summary>
    Found,
    /// <summary>The planner found no path (and, for the PC, its one straight-line retry found none either).</summary>
    NoPath,
    /// <summary>The destination is beyond the local planner's reach and the host follows a corridor to it (a Steamwoven walk the original does not have): the host's route follower takes the whole goal.</summary>
    Far,
    /// <summary>ARC-WORLD-5698 (ledger WO6): a path was planned whose first step the step start refuses at once: the run ends without the no-path wait.</summary>
    StepRefused,
}

/// <summary>A plan of the hero's walk: the cells the path enters in order (at most one segment is walked before the goal plans again); <see cref="Straight"/> marks the PC's straight-line retry (ledger LR4: the run's flag 0x400, every later plan is the straight line).</summary>
public sealed record AiHeroPlan(AiHeroPlanOutcome Outcome, ImmutableArray<CellCoord> Steps = default, bool Straight = false);

/// <summary>
/// ARC-DEV-149 (MIG13 S10b-2b, docs/architecture/goal-table.md S10b-2b): what the hero's walk goals need of the world. The hero is the owner <c>pc</c>, so every member answers for it: its tile (the cell it
/// stands on or is stepping to), the planner and the step ports, the turn the walk pushes. The action points of a step stay the grid's own step charge (a refused charge refuses the step, and a refused step ends the run for a PC).
/// </summary>
public interface IAiHeroWalkWorld
{
    /// <summary>The cell the hero stands on, or the cell its step under way enters (a step that began is not cancelled); null when it has none on the map.</summary>
    CellCoord? Tile();
    /// <summary>ARC-RENDER-5593 (WO7): the end node of a goal writes the hero's pixel offset 0, 0.</summary>
    void CentreOnTile() { }
    /// <summary>ARC-WORLD-5698 (ledger WO3): a step ended on <paramref name="at"/> and a retarget drops the rest of its path, whose next cell is <paramref name="next"/>: the pixel offset is written 0, 0 when the path turned there.</summary>
    void CentreAtTurn(CellCoord at, CellCoord next) { }
    /// <summary>The hero's encumbrance level (the run is refused from <see cref="AiExecutorRules.RunRefusedEncumbrance"/>).</summary>
    int Encumbrance { get; }
    /// <summary>ARC-WORLD-5393: a run that has the run flag runs whatever the load (the Original setting, <c>NavigationRuleProfile.OverloadedRunnerRunsOn</c>); by default the load is tested at each step.</summary>
    bool OverloadedRunsOn => false;
    /// <summary>ARC-WORLD-5393 (0x42EDC0): the hero's fatigue is 0 or less: the step that starts so walks and takes the run flag off the run.</summary>
    bool OutOfFatigue => false;
    /// <summary>The gait of the walk's next step, the run flag as the table reads it: the body follows it, on the hero's own walk and on the way to the target of any other goal.</summary>
    void WalkGait(bool running) { }
    /// <summary>The hero is down (falling, unconscious, getting up, dead): it takes no step (the hero's own hosts get it up).</summary>
    bool Down { get; }
    /// <summary>ARC-DEV-302 (GT148): the hero is not able to act only because a hold (paralysis, stone) is on it: a walk is not ended as for a hero that is down, but at its step start (<see cref="StepsHeld"/>).</summary>
    bool HeldOnly => false;
    /// <summary>A hold refuses the hero's step start: paralysis and stone, and entanglement where the rule mode says so (<c>NavigationRuleProfile.EntangledPcKeepsMoving</c>).</summary>
    bool StepsHeld => false;
    /// <summary>A turn-based round runs (the no-path wait ends the run at once).</summary>
    bool InRound { get; }
    /// <summary>The planner 0x426040 for the walk to <paramref name="destination"/> (the walk's budget, LR2, and the PC's straight-line retry, LR4; <paramref name="straight"/> plans the straight line at once).</summary>
    AiHeroPlan PlanWalk(CellCoord destination, bool running, bool straight);
    /// <summary>ARC-WORLD-5698 (ledger WO6): <see cref="PlanWalk"/> for the hero's own walk (goals 3 and 4 at the bottom of the run): off its tile's centre the first step is the tile along its facing. An approach's walk
    /// has no such rule.</summary>
    AiHeroPlan PlanOwnWalk(CellCoord destination, bool running, bool straight) => PlanWalk(destination, running, straight);
    /// <summary>Whether the step <paramref name="from"/> → <paramref name="next"/> is blocked (the Original setting's critter test before a segment's last step, LR5, <paramref name="lastOfSegment"/>); the terrain and the round's action points are the grid's own refusal.</summary>
    AiStepBlock StepBlocked(CellCoord from, CellCoord next, bool lastOfSegment);
    /// <summary>Starts the step <paramref name="from"/> → <paramref name="next"/> on the hero's body: the game milliseconds it takes (at least 1), or 0 when the body cannot take it (the step ends the run).</summary>
    int BeginStep(CellCoord from, CellCoord next, bool running);

    /// <summary>ARC-WORLD-3897 (ledger LR12): <see cref="BeginStep(CellCoord, CellCoord, bool)"/> for a step of a hero's walk on which the original's step check tests no living critter:
    /// not the segment's last and not of a straight-line run (flag 0x400), whichever goal pushed the walk (its goals 5, 61 and 80 hold the same nodes). Whether the movement then passes one is the host's rule switch; by default the step is given as any other.</summary>
    int BeginCritterUntestedStep(CellCoord from, CellCoord next, bool running) => BeginStep(from, next, running);
    /// <summary>ARC-MAGIC-5460 (0x427110): <see cref="BeginStep"/> for a step of a straight-line run (flag 0x400), whose every step the original tests; by default the step is given as any other.</summary>
    int BeginTestedStep(CellCoord from, CellCoord next, bool running) => BeginStep(from, next, running);
    /// <summary>
    /// ARC-DEV-163: the step <paramref name="from"/> → <paramref name="to"/> that <see cref="BeginStep"/> gave is queued on the hero's body and has not begun: the body takes it at the exact end of the step under way (or at its next advance
    /// when it stands), and the table's call can come before that (in a frame the table ticks first and the body advances after, so the body is up to a frame behind the table's due time). False once the body took it, refused it or lost it.
    /// </summary>
    bool StepPending(CellCoord from, CellCoord to);
    /// <summary>ARC-WORLD-3899 (ledger LR13): the last step given was refused because the round's action points did not pay it: the original ends the whole run then, so an approach does not plan again.</summary>
    bool StepUnpaid => false;
    /// <summary>ARC-WORLD-4965 (goal 5 node 5, ledger RW1): the step cost a retargeted walk pays on the replan flag at the cell <paramref name="at"/> the hero stands on (in a round for the hero whose turn
    /// it is: 2 action points, 1 running with fatigue, <c>TurnBasedRules.StepCost</c>); false when the round refuses it (the run is over).</summary>
    bool ChargeReplanStep(CellCoord at, bool running) => true;
    /// <summary>ARC-COMBAT-5395 (0x430FC0): a planned segment (or the hand-over to the route follower) starts: the host counts the run steps the body takes in combat mode on from <paramref name="count"/>.</summary>
    void StartRunSegment(int count) { }
    /// <summary>ARC-COMBAT-5395: the run steps counted in the segment under way, the retarget's own (<see cref="ChargeReplanStep"/>) included.</summary>
    int RunSteps => 0;
    /// <summary>Hands the walk to <paramref name="destination"/> to the host's route follower (a far goal): false when it refuses it.</summary>
    bool FollowRoute(CellCoord destination);
    /// <summary>The route follower still follows <paramref name="destination"/> (or the far goal handed on across a window move).</summary>
    bool RouteFollowing(CellCoord destination);
    /// <summary>Takes the walk to <paramref name="destination"/> back from the route follower: the step under way still ends at its tile's centre.</summary>
    void StopRoute(CellCoord destination) { }
    /// <summary>The hero has to turn to <paramref name="rotation"/> before the walk's first step (it stands settled and faces another way).</summary>
    bool NeedsTurn(int rotation);
    /// <summary>One step of goal 53 pushed by the walk toward <paramref name="rotation"/> (node 0x42C440): the milliseconds until the next step, or 0 when the turn is over (done, or the hero no longer stands).</summary>
    int TurnStep(int rotation);

    // ---- ARC-COMBAT-5524: the fast walk of a round (0x42E9B0 when 0x4B8040 answers true, GT230) ----

    /// <summary>ARC-COMBAT-5524: the hero's steps are taken at once (<see cref="Combat.TurnBasedRules.FastTurn"/>: its own turn with the fast turn-based option on).</summary>
    bool FastWalk => false;
    /// <summary>ARC-COMBAT-5524: the fast walk is the original's one jump over the stored path (<c>NavigationRuleProfile.FastWalkIsOneJump</c>); otherwise it takes one ordinary step after another at once.</summary>
    bool FastWalkIsOneJump => false;
    /// <summary>ARC-COMBAT-5524: the action points the hero has left in the round.</summary>
    int ActionPoints => 0;
    /// <summary>ARC-COMBAT-5524 (Steamwoven): takes the step <paramref name="from"/> → <paramref name="next"/> at once: tested, paid and noticed as an ordinary step, with no time and no animation; false when it is refused or
    /// something on the tile ended the walk. <paramref name="untested"/> and <paramref name="straight"/> are those of <see cref="BeginCritterUntestedStep"/> and <see cref="BeginTestedStep"/>.</summary>
    bool StepAtOnce(CellCoord from, CellCoord next, bool running, bool untested, bool straight) => false;
    /// <summary>ARC-COMBAT-5524: the tile a step taken at once entered has a script or a jump point that has not run yet: the walk waits for it, since it may end the walk.</summary>
    bool EnteredTileWaits => false;
    /// <summary>ARC-COMBAT-5524 (0x425760): the tile block, wall, portal and critter test of one step of a straight-line run's jump.</summary>
    bool StepOpen(CellCoord from, CellCoord next) => true;
    /// <summary>ARC-COMBAT-5524 (0x4BBFE0, 0x4BBE40): the hero notices an unknown trap on <paramref name="next"/> before it enters the tile.</summary>
    bool NoticesTrap(CellCoord next) => false;
    /// <summary>ARC-COMBAT-5524 (ledger AP5): the hero's attack on <paramref name="target"/> takes the ranged path, whose walk is goal 80, not 61.</summary>
    bool AttackRanged(string target) => false;
    /// <summary>ARC-COMBAT-5524 (0x4B7690): the next participant's turn, which a failed payment started, takes its first decision now, with the hero still on its old tile.</summary>
    void NextTurnDecides() { }
    /// <summary>The step start of an approach by goal 61 refused the hero's no-walk order (no-walk flag): the original's node guard ends the hero's turn of a round here (ledger R6263), before the run ends. The host applies the
    /// rule mode (<see cref="Combat.CombatAnomalyProfile.RefusedApproachEndsTurn"/>).</summary>
    void NoWalkApproachRefused() { }
    /// <summary>A window that is the last step of the run's stored path ends the run and its order: nothing is used or struck behind it (ledger R6303-4 and R6352-3, <see cref="Combat.CombatAnomalyProfile.WindowJumpEndsOrder"/>).</summary>
    bool WindowJumpEndsOrder => false;
    /// <summary>ARC-COMBAT-5524 (0x43E770): the jump's one relocation to <paramref name="to"/>, facing as the step from <paramref name="before"/> into it.</summary>
    void JumpTo(CellCoord before, CellCoord to) { }

    // ---- ARC-DEV-169 (MIG13 S11a): the hero's talk (goals 21 and 8) ----

    /// <summary>The target of a talk goal: its cell and whether node 1 refuses it; null when it is gone (destroyed, off, or no longer on the map).</summary>
    AiHeroTarget? ObjectTarget(string target) => null;
    /// <summary>The cell the hero walks to so as to stand next to <paramref name="target"/> (the host's approach cell: reachable, within the range 1 of goal 8); null when there is none.</summary>
    CellCoord? ApproachTile(string target, int range) => null;
    /// <summary>The first step from the hero toward <paramref name="target"/>, which is within the range, meets no wall and the target's tile no blocked terrain (0x425840, the second half of the range test 0x425130).
    /// The host's approach cell (<see cref="ApproachTile"/>) passes the same test, or the walk would end where the use does not begin.</summary>
    bool StepTowardClear(string target) => true;
    /// <summary>ARC-WORLD-3987 (GT125): the use node's first call, the 2 action points of the action-point consume for the use of <paramref name="target"/> (only in a round, only on the hero's turn; too few: the PC takes 2 fatigue and the use goes on). False: the run ends unpaid. A loot pays in its own act, so the port answers true for it.</summary>
    bool ChargeUse(string target) => true;
    /// <summary>ARC-DEV-174: the act of the use goals 38 and 81 (node 4, 0x428A10): the use of <paramref name="target"/> is asked for (the object's use script, a map exit, the loot window), whatever the script answers.</summary>
    void UseObject(string target) { }
    /// <summary>ARC-DEV-176 (MIG13 S11d): the door ports the opener goals 11, 12, 49 and 50 run over (the hero opens and closes doors as any opener); null without a door host (no door goals run).</summary>
    IAiDoorWorld? Doors => null;
    /// <summary>ARC-COMBAT-5060: the closed, idle door the step <paramref name="from"/> → <paramref name="next"/> crosses (its entity), or null; the door ports (<see cref="Doors"/>) open it.</summary>
    string? ClosedDoorOn(CellCoord from, CellCoord next) => null;
    /// <summary>The closed, idle door before which the route follower stands and waits on its way to <paramref name="destination"/>; null while it walks or waits for nothing.</summary>
    string? ClosedDoorOnRoute(CellCoord destination) => null;
    /// <summary>A hero who cannot move (paralysis, stone) still opens the door on his next step (<see cref="Combat.CombatAnomalyProfile.HeldWalkerOpensDoor"/>).</summary>
    bool HeldWalkerOpensDoor => false;
    // ARC-COMBAT-5212 (0x427640 node 6, 0x4288A0 node 11, GT229).
    /// <summary>ARC-COMBAT-5212: the step <paramref name="from"/> → <paramref name="next"/> jumps a window (an open cardinal step over a window piece without a portal); a no-walk run jumps it (goal 14) before its step start refuses.</summary>
    bool WindowOn(CellCoord from, CellCoord next) => false;
    /// <summary>ARC-DEV-176: the hero stands settled (no step under way): a door's use waits for it, so a door never closes under the hero's step.</summary>
    bool HeroSettled => true;
    /// <summary>ARC-DEV-175: the act of goal 16 (node 1, 0x42A9B0): the picker takes <paramref name="target"/> (an item on the ground, or one in a junk pile) into its inventory, or is refused (weight, room, a script).</summary>
    void PickUpObject(string target) { }
    /// <summary>Node 0x42AF00's call to the interface (0x57CC70): the dialog opens with <paramref name="target"/> (the script's dialog point, the refusals of the can-speak test, the window).</summary>
    void OpenDialog(string target) { }

    // ---- ARC-DEV-181 (MIG13 S12a): the hero's attack (goals 18 and 19) ----

    /// <summary>The target of an attack goal: its cell and whether it is dead, destroyed or broken (node 1, 0x429450); null when it is gone (not on the map any more).</summary>
    AiHeroAttackTarget? AttackTarget(string target) => null;
    /// <summary>The attack is possible (node 2, 0x4294A0): the hero has a weapon it can attack with and no boomerang of its own is away. False ends the run; the host says why on the status line.</summary>
    bool AttackPossible(string target) => false;
    /// <summary>The reach test (0x429960): the target within the weapon's range from the hero's cell with a clear shot.</summary>
    bool InAttackReach(string target) => false;
    /// <summary>The cell the hero walks to so as to attack <paramref name="target"/>: the host's approach cell (reachable, one step short of the target); null when there is none.</summary>
    CellCoord? AttackApproachTile(string target) => null;
    /// <summary>The walk of an attack goal has come to a cell from which the reach test passes, and Steamwoven stops it there (the ranged approach, EX9); the walk pops.</summary>
    bool AttackWalkInReach(string target) => false;
    /// <summary>The attack's start (0x432700): the turn, the animation and the weapon's action points; null when the attack cannot start (unpaid, no art for the body): the run is killed.</summary>
    AiAttackSwing? HeroBeginAttack(string target) => null;
    /// <summary>The attempt attack's turn (node 3 of goal 19): the settled hero faces the target at once and goes on facing it.</summary>
    void HeroFaceAttack(string target) { }
    /// <summary>The hit step at the action frame (0x42A630): the viewer's resolution tests the reach again, hits through the session or lets the swing go by.</summary>
    void HeroAttackHit(string target) { }
    /// <summary>How the hero's playing swing fires on after its hit; null when its weapon does not, or the swing was ended (<see cref="IAiGoalWorld.FireOnTiming"/>).</summary>
    AttackFireOn? HeroFireOnTiming(string target) => null;
    /// <summary>The test of a swing that may fire on (ledger R6797-1): true after the swing went back and the hero turned to where the target stands now.</summary>
    bool HeroFiresOn(string target) => false;
    /// <summary>The repeat test (0x429760) after the swing: true when the hero attacks the target again.</summary>
    bool HeroAttackRepeats(string target) => false;
    /// <summary>An attack goal ends the run with <paramref name="reason"/> (the viewer clears the attack and says why).</summary>
    void AttackEnds(string target, AiExecutorReason reason) { }

    // ---- ARC-DEV-182 (MIG13 S12b): the hero's throw of the held item (goal 37) ----

    /// <summary>The throw's start (the art 14, the turn to the tile, the action points): the swing's timing; null when the throw cannot begin (the hero's body has no throw ART, the points are unpaid): the run ends and the item stays.</summary>
    AiAttackSwing? HeroBeginThrow(string item, CellCoord tile) => null;
    /// <summary>The throw at the action frame (0x42AB90 → 0x4B3C00): false when the item is no longer the hero's or the session refuses.</summary>
    bool HeroThrowItem(string item, CellCoord tile) => false;
    /// <summary>The goal ends (thrown, or refused with <paramref name="reason"/>): the viewer clears the swing's pose.</summary>
    void HeroThrowEnds(string item, AiExecutorReason reason) { }

    // ---- ARC-DEV-183 (MIG13 S12c): the hero's casting goals 26 and 27 over the viewer's cast host ----

    /// <summary>The casting goal's start for the magic run <paramref name="run"/> (0x429B50 → 0x429BC0: the action points of a round, the pre-animation check, the target) and the turn toward the target it computed.</summary>
    AiCastGoalStart HeroStartCast(int run) => AiCastGoalStart.Refused;
    /// <summary>The facing turn (0x42C850): false when the hero cannot turn.</summary>
    bool HeroFaceCast(int run) => true;
    /// <summary>The play's start (0x429F00): the target re-check and the hero's cast eye candy, whose release frame and last frame time the goal; no play means the release at once.</summary>
    AiCastSwing HeroBeginCast(int run) => new(false);
    /// <summary>The play's action frame (0x429C40): a spell with a missile art launches it, any other is released; false when nothing was released.</summary>
    bool HeroCastActionFrame(int run) => false;
    /// <summary>The release without a play (0x429C80): false when the target re-check refused it.</summary>
    bool HeroReleaseCast(int run) => false;
    /// <summary>The casting goal ended (the end node 0x429CD0): the cast host frees what the release left and decides on the queued casts.</summary>
    void HeroCastEnds(int run, HeroCastEnd how) { }

    // ---- ARC-DEV-184 (MIG13 S12d): the hero's pick pocket, goals 33 → 86 ----

    /// <summary>The turn toward the skill's target (0x42C0F0): false when the hero cannot turn.</summary>
    bool HeroFaceSkill(string target) => true;
    /// <summary>The pick pocket attempt on the victim named <paramref name="target"/> with <paramref name="item"/> (a steal, or a plant): the viewer makes it at its next safe point (the 4 action points, the check, the victim's reaction).</summary>
    void HeroPickPocket(string target, string item, bool plant) { }
    /// <summary>What follows the pick pocket attempt: null while the viewer has not made it yet; 0 when nothing plays (it succeeded, it was refused, the body has no skill ART); else the skill clip started and lasts this many milliseconds.</summary>
    int? HeroPickPocketClip(string target) => 0;
    /// <summary>ARC-DEV-185 (S12e): the lock pick attempt on the portal named <paramref name="target"/> with the lockpicks <paramref name="item"/>: the viewer makes it at its next safe point.</summary>
    void HeroPickLock(string target, string item) { }

    // ---- ARC-DEV-365 (T-g): the hero's item use goals 39 (on an object) and 41 (on a tile) ----

    /// <summary>The cell the hero walks to so as to stand next to <paramref name="tile"/> (goal 41's approach, range <paramref name="range"/>); null when there is none.</summary>
    CellCoord? ItemTileApproach(CellCoord tile, int range) => null;
    /// <summary>The last node of goal 39 (0x428CD0): the use of <paramref name="item"/> on <paramref name="target"/> (0x462CC0), run when the item is still the hero's; the viewer applies it at the frame's next safe point.</summary>
    void HeroUseItem(string item, string target) { }
    /// <summary>The last node of goal 41 (0x429040): the use of <paramref name="item"/> on <paramref name="tile"/> (0x462FC0).</summary>
    void HeroUseItemOnTile(string item, CellCoord tile) { }
}

public static partial class AiExecutorRules
{
    /// <summary>The wait of a goal that follows the host's route (a far goal) or that waits for the body to begin a step it was given (<see cref="IAiHeroWalkWorld.StepPending"/>), in game milliseconds: a frame.</summary>
    public const int HeroRoutePollMs = 16;

    /// <summary>ARC-WORLD-3899 (ledger LR13): how often a goal 8 approach of a use, loot, pickup, talk or item use plans again after refused steps with no step entered between; the next refusal ends the run. The original has
    /// no counter (a refusal that stays ends its run at the stepper's node guard, a critter's refusal waits for ever): this is the stated bound.
    /// ARC-WORLD-3992: a stop of the route follower that did not move the hero counts the same, for goal 8 under any parent and for goal 41's walk.</summary>
    public const int HeroApproachReplanMax = 8;

    /// <summary>ARC-WORLD-3899: the game milliseconds before such an approach plans again (ARC-WORLD-3992: after a route follower's stop too), the middle of the original's random 0..300 ms wait after a critter's refusal (EX20); no draw is made.</summary>
    public const int HeroApproachReplanWaitMs = 150;

    /// <summary>The goals the hero's walk stepper interprets: the walk to a tile (3), the run to a tile (4), the walk step goal (5), the pause (6) and the rotate (53) the walk pushes, and (ARC-DEV-169) the talk (21) and the approach to an object (8).</summary>
    public static bool IsHeroWalkGoal(GoalType goal) => goal is GoalType.MoveToTile or GoalType.RunToTile or GoalType.AttemptMove or GoalType.JumpWindow or GoalType.MoveToPause or GoalType.Rotate or GoalType.Talk or GoalType.MoveNear or GoalType.Attack or GoalType.AttemptAttack or GoalType.ThrowItem or GoalType.CastSpell or GoalType.AttemptSpell or GoalType.UseSkill or GoalType.AttemptPickpocket or GoalType.AttemptPickLocks or GoalType.UseItem or GoalType.UseItemOnTile or GoalType.UseObject or GoalType.UseContainer or GoalType.PickupItem or GoalType.AttemptPickup or GoalType.OpenDoor or GoalType.AttemptOpenDoor or GoalType.CloseDoor or GoalType.AttemptCloseDoor;

    /// <summary>
    /// One step of the hero's walk run (the stepper 0x423560 over the walk nodes read in ARC-DEV-148): the nodes run until one waits or the run ends. Goal 3 (goal 4 has the extra first node that sets the run flag when
    /// the encumbrance is below 4, so its numbers are one higher): 1 the exact arrival test (pop), 2 the get-up (the hero's own host's; a hero that is down ends the run), 3 the unconceal (not modelled), 4 a held plan
    /// pushes goal 5 and a needed one (the replan flag, or no plan) goes on to 5 the plan (0x426040: the replan flag cleared), 6 the turn goal 53 toward the path's first rotation (pushed when the hero faces another
    /// way, and node 4 then pushes goal 5 when the turn pops), the no-path outcome the wait goal 6 (1000 ms outside a round, then the run ends; in a round the run ends at once). Goal 5 takes the planned segment one step
    /// at a time: the hero must stand where the last step ended (a refused step leaves it behind: the run ends, no re-route), a retarget (the replan flag) or the segment's end pops, a blocked step ends the run, the step starts on the
    /// hero's body and the next comes after its time; the end node of goal 5 sets the replan flag, so goal 3 plans again after each segment. The action points of a step are the grid's (nothing is charged here).
    /// A Steamwoven far goal (<see cref="AiHeroPlanOutcome.Far"/>) is handed to the host's route follower and the goal waits while it follows (<see cref="GoalFrameFlags.RouteFollow"/>).
    /// </summary>
    public static AiGoalStepResult StepHeroWalk(GoalRun run, IAiHeroWalkWorld world)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(world);
        var frames = run.Frames.ToBuilder();
        var state = new HeroWalkState(run.Flags, run.PathFlags)
        {
            Approach = IsApproachRun(run),
            Talk = run.Bottom.Goal == GoalType.Talk,
            OwnWalk = run.Bottom.Goal is GoalType.MoveToTile or GoalType.RunToTile,
        };
        var reason = AiExecutorReason.None;
        // ARC-RENDER-5593 (WO4, WO7): the end node of every goal that ends, by a pop, a replacement or the run's end step.
        void Ends(int from) { for (var i = from; i < frames.Count; i++) if (CentresAtEnd(frames[i].Goal)) { world.CentreOnTile(); return; } }
        for (var nodes = 1; ; nodes++)
        {
            if (nodes > MaxNodes) return new(null, 0, AiRunEnd.NodeLimit, nodes - 1, reason);
            var top = frames[^1];
            var near = ReplanningApproach(frames);
            state.GoalEightWalk = near >= 0;
            state.Near = near >= 0 ? frames[near] : null;
            // ARC-WORLD-3899 (ARC-WORLD-3992: under goal 33 and goal 41 too): a step the approach has entered starts the count of refusals and stops over.
            var counted = top.Goal == GoalType.AttemptMove ? RepeatingApproach(frames, frames.Count - 3) : -1;
            if (counted >= 0 && frames[counted].Count > 0 && EnteredStep(top, world)) frames[counted] = frames[counted] with { Count = 0 };
            var t = HeroWalkNode(top, state, world);
            if (t.Reason != AiExecutorReason.None) reason = t.Reason;
            if (t.Top is { } changed) frames[^1] = top = changed;
            switch (t.Move)
            {
                case Move.Next:
                    frames[^1] = top with { Node = t.Node };
                    break;
                case Move.Push:
                    // A town route may fill the frames with its walks (the original writes past its stack): the door goal then takes the place of the step goal, and the walk plans again when it pops.
                    if (frames.Count == MaxDepth && top.Goal == GoalType.AttemptMove && t.Frame!.Goal == GoalType.OpenDoor)
                    {
                        state.PathFlags |= GoalPathFlags.Replan;
                        frames[^1] = t.Frame;
                        break;
                    }
                    if (frames.Count >= MaxDepth) return new(null, 0, AiRunEnd.Overflow, nodes, reason);
                    frames[^1] = top with { Node = 1 };
                    frames.Add(t.Frame!);
                    break;
                case Move.Pop:
                    // The end node of goal 5: it sets "needs plan", so the walk plans again after each segment.
                    if (top.Goal == GoalType.AttemptMove) state.PathFlags |= GoalPathFlags.Replan;
                    Ends(frames.Count - 1);
                    frames.RemoveAt(frames.Count - 1);
                    if (frames.Count == 0) return new(null, 0, AiRunEnd.Finished, nodes, reason);
                    // Goal 14's frame is a copy of the walk's: its pop keeps the path (0x42F140, code 0x31000000) and hands the walk the steps it took.
                    if (top.Goal == GoalType.JumpWindow) frames[^1] = frames[^1] with { PathIndex = top.PathIndex };
                    // ARC-COMBAT-5395 (0x425430): a retarget hands its count of run steps to the parent.
                    frames[^1] = frames[^1] with { Node = 1, RunSteps = state.HandedRunSteps ?? frames[^1].RunSteps };
                    state.HandedRunSteps = null;
                    break;
                case Move.PopTwo:
                    // ARC-DEV-181: the walk of an attack ends (a refused step) and the attack goal under it decides again (it plans another approach, at most three).
                    Ends(Math.Max(frames.Count - 2, 0));
                    frames.RemoveAt(frames.Count - 1);
                    if (frames.Count > 0) frames.RemoveAt(frames.Count - 1);
                    if (frames.Count == 0) return new(null, 0, AiRunEnd.Finished, nodes, reason);
                    frames[^1] = frames[^1] with { Node = 1 };
                    break;
                case Move.Refused:
                    // ARC-WORLD-3899 (ledger LR13): goal 61 pops to goal 8, which runs again from its first node and plans from where the hero is; the bound ends the run.
                    if (near < 0 || (uint)frames[near].Count >= HeroApproachReplanMax) { Ends(0); return new(null, 0, AiRunEnd.EndStep, nodes, reason); }
                    Ends(near + 1);
                    frames[near] = frames[near] with { Node = 1, Count = frames[near].Count + 1 };
                    frames.RemoveRange(near + 1, frames.Count - near - 1);
                    break;
                case Move.RouteStopped:
                    // ARC-WORLD-3992: the followed route is over (arrived or stopped) and the walk pops. A frame under it that pushes the walk again would hand a far goal over for ever: stops that did not move the hero
                    // are counted in that frame (shared with the refused steps above), the end of a route that moved the hero starts the count over.
                    var again = RepeatingApproach(frames, frames.Count - 2);
                    var moved = top.PlannedTargetTile is { } handed && world.Tile() != handed;
                    if (again >= 0 && !moved)
                    {
                        if ((uint)frames[again].Count >= HeroApproachReplanMax) { Ends(0); return new(null, 0, AiRunEnd.EndStep, nodes, AiExecutorReason.StepBlocked); }
                        t = t with { Delay = HeroApproachReplanWaitMs };
                    }
                    Ends(frames.Count - 1);
                    frames.RemoveAt(frames.Count - 1);
                    if (frames.Count == 0) return new(null, 0, AiRunEnd.Finished, nodes, reason);
                    frames[^1] = frames[^1] with { Node = 1, Count = again < 0 ? frames[^1].Count : moved ? 0 : frames[^1].Count + 1 };
                    break;
                case Move.Replace:
                    // ARC-DEV-176 (the original's step word 0x70000000 + N): the goal is replaced in its frame (goal 38 becomes 11 or 49, goal 11 becomes 12). The swap of the attack goals runs no end node (WO7).
                    if (top.Goal is not (GoalType.Attack or GoalType.AttemptAttack)) Ends(frames.Count - 1);
                    frames[^1] = t.Frame!;
                    break;
                case Move.Wait:
                    frames[^1] = top with { Node = t.Node };
                    return new(run.WithFrames(frames.ToImmutable()) with { Flags = state.Flags, PathFlags = state.PathFlags }, Math.Max(t.Delay, 0), AiRunEnd.Running, nodes, reason);
                case Move.Restart:
                    frames[^1] = top with { Node = 1 };
                    return new(run.WithFrames(frames.ToImmutable()) with { Flags = state.Flags, PathFlags = state.PathFlags }, Math.Max(t.Delay, 0), AiRunEnd.Running, nodes, reason);
                case Move.End:
                    if (IsDoorGoal(top.Goal))
                    {
                        reason = AiExecutorReason.DoorStaysShut;
                        // The follower that waits before the door has no walk any more.
                        foreach (var frame in frames) if ((frame.Flags & GoalFrameFlags.RouteFollow) != 0 && frame.Tile is { } followed) world.StopRoute(followed);
                    }
                    Ends(0);
                    return new(null, 0, AiRunEnd.EndStep, nodes, reason);
                default:
                    return new(null, 0, AiRunEnd.Killed, nodes, reason);
            }
            if (t.Delay > 0) return new(run.WithFrames(frames.ToImmutable()) with { Flags = state.Flags, PathFlags = state.PathFlags }, t.Delay, AiRunEnd.Running, nodes, reason);
        }
    }

    // The run's flags the nodes change within one step (the run flags and the path flags, +0xC and +0xC00).
    private sealed class HeroWalkState(GoalRunFlags flags, GoalPathFlags pathFlags)
    {
        public GoalRunFlags Flags = flags;
        public GoalPathFlags PathFlags = pathFlags;
        /// <summary>The walk is the approach of a use (38), loot (81), pickup (15) or item use (39) run, but not of a healing kit on somebody else, a skill's walk (goals 33 and 5) in the original (the original's goals 8 and 61); the hero's own walk goals 3 and 4 and the walks of other goals (attack, cast, skills) are not covered (not read).</summary>
        public bool Approach;
        /// <summary>The run is a talk, whose walk is goal 61 in the original too; its no-walk order ends at a node of its own.</summary>
        public bool Talk;
        /// <summary>The frame of the goal 8 under which the walk step on top runs (<see cref="ReplanningApproach"/>), null under any other goal.</summary>
        public GoalFrame? Near;
        /// <summary>ARC-WORLD-5393: the run is the hero's own walk (goal 3 or 4 at the bottom), which plans its first step along the facing (<see cref="IAiHeroWalkWorld.PlanOwnWalk"/>).</summary>
        public bool OwnWalk;
        /// <summary>ARC-WORLD-3899: the current goal is the walk step of a goal 8 approach (<see cref="ReplanningApproach"/>).</summary>
        public bool GoalEightWalk;
        /// <summary>ARC-COMBAT-5395: the count of run steps a retargeted goal 5 hands to its parent as it pops.</summary>
        public int? HandedRunSteps;
    }

    // ARC-WORLD-3899 (ledger LR13): the frame of the goal 8 under which the walk step on top runs, for the parents whose original pushes goal 8 (38, 81, 15, 21, 39), whose walk is goal 61; -1 otherwise
    // (goals 33 and 41 push the ordinary walk goals, where a refused step ends the run; attack and cast approaches have their own handling). Steamwoven's goal 8 holds goal 3 and its goal 5.
    private static int ReplanningApproach(IReadOnlyList<GoalFrame> frames)
    {
        var near = frames.Count - 3;
        return near >= 1 && frames[^1].Goal == GoalType.AttemptMove && frames[near].Goal == GoalType.MoveNear
            && frames[near - 1].Goal is GoalType.UseObject or GoalType.UseContainer or GoalType.PickupItem or GoalType.Talk or GoalType.UseItem ? near : -1;
    }

    // ARC-WORLD-3992: <paramref name="under"/> when the frame there, which holds a walk, pushes that walk again once it pops short of its aim: goal 8 (under any parent, goal 33 included) and goal 41; -1 otherwise
    // (the hero's own walk pops for good, and the host caps an attack's approaches).
    private static int RepeatingApproach(IReadOnlyList<GoalFrame> frames, int under) =>
        under >= 0 && frames[under].Goal is GoalType.MoveNear or GoalType.UseItemOnTile ? under : -1;

    private static bool EnteredStep(GoalFrame step, IAiHeroWalkWorld world) =>
        step.PathIndex > 0 && step.PathIndex <= step.Path.Length && step.Path[step.PathIndex - 1] == world.Tile();

    private static Transition HeroWalkNode(GoalFrame goal, HeroWalkState state, IAiHeroWalkWorld world) => goal.Goal switch
    {
        GoalType.MoveToTile or GoalType.RunToTile => HeroTileNode(goal, state, world),
        GoalType.AttemptMove => HeroStepNode(goal, state, world),
        GoalType.JumpWindow => HeroJumpNode(goal, state, world),
        GoalType.MoveToPause => PauseNode(goal),
        GoalType.Rotate => world.TurnStep(goal.Rotation) is > 0 and var wait ? new(Move.Restart, Delay: wait) : new(Move.Pop),
        GoalType.Talk => HeroTalkNode(goal, state, world),
        GoalType.UseObject or GoalType.UseContainer => HeroUseNode(goal, world),
        GoalType.PickupItem => HeroPickupNode(goal, world),
        GoalType.AttemptPickup => HeroAttemptPickupNode(goal, world),
        GoalType.MoveNear => HeroMoveNearNode(goal, state, world),
        GoalType.Attack => HeroAttackNode(goal, world),
        GoalType.AttemptAttack => HeroAttemptAttackNode(goal, world),
        GoalType.ThrowItem => HeroThrowNode(goal, world),
        GoalType.UseItem => HeroUseItemNode(goal, world),
        GoalType.UseItemOnTile => HeroUseItemOnTileNode(goal, world),
        GoalType.CastSpell => HeroCastNode(goal, world),
        GoalType.UseSkill => HeroUseSkillNode(goal, world),
        GoalType.AttemptPickpocket => HeroAttemptPickpocketNode(goal, world),
        GoalType.AttemptPickLocks => HeroAttemptPickLocksNode(goal, world),
        GoalType.AttemptSpell => HeroAttemptSpellNode(goal, world),
        // The opener goals over the door ports (the same nodes as an NPC opener's, S7).
        GoalType.OpenDoor or GoalType.AttemptOpenDoor or GoalType.CloseDoor or GoalType.AttemptCloseDoor => world.Doors is { } doors ? DoorNode(AiSchedulerRules.Pc, goal, doors) : new(Move.Kill),
        _ => new(Move.Kill),
    };

    private static bool HeroRunning(HeroWalkState state, IAiHeroWalkWorld world) =>
        (state.Flags & GoalRunFlags.Running) != 0 && (world.OverloadedRunsOn || world.Encumbrance < RunRefusedEncumbrance);

    // ARC-WORLD-5393: the gait of the step about to start (0x42EDC0): a runner out of fatigue walks and loses the run flag, so a later retarget by a walk click does not run again; the body takes
    // the same gait as the table (0x42EDC0 reads the run's flag, whatever its goal). (The original keeps the flag of a concealed hero below prowling master here; that hero does not run either way.)
    private static bool StepRunning(HeroWalkState state, IAiHeroWalkWorld world)
    {
        if (world.OutOfFatigue) state.Flags &= ~GoalRunFlags.Running;
        var running = HeroRunning(state, world);
        world.WalkGait(running);
        return running;
    }

    // Goals 3 and 4: the walk to a tile.
    private static Transition HeroTileNode(GoalFrame goal, HeroWalkState state, IAiHeroWalkWorld world)
    {
        var destination = goal.Tile;
        var node = goal.Node;
        // Goal 4's extra first node: the run flag is set when the encumbrance is below 4 (the gait of the whole run).
        if (goal.Goal == GoalType.RunToTile)
        {
            if (node == 1)
            {
                if (world.Encumbrance < RunRefusedEncumbrance) state.Flags |= GoalRunFlags.Running;
                return Next(2);
            }
            node--;
        }
        if (destination is not { } tile || world.Tile() is not { } at) return End(AiExecutorReason.ObjectGone);
        // Steamwoven: a far goal the host's route follower walks; the goal waits while it follows, and plans again after a retarget.
        if ((goal.Flags & GoalFrameFlags.RouteFollow) != 0)
        {
            if ((state.PathFlags & GoalPathFlags.Replan) != 0)
            {
                // ARC-WORLD-5041: a far walk has no goal 5 on its stack, so its retarget pays the original's one step cost (0x425430 node 5) here, through the same charge; a load's replan pays nothing.
                if ((state.PathFlags & GoalPathFlags.LoadReplan) == 0 && !world.ChargeReplanStep(at, HeroRunning(state, world))) return Unpaid(world);
                var handed = (state.PathFlags & GoalPathFlags.LoadReplan) == 0 ? world.RunSteps : goal.RunSteps;
                return new(Move.Next, 1, Top: goal with { Flags = goal.Flags & ~GoalFrameFlags.RouteFollow, RunSteps = handed });
            }
            if ((state.Flags & GoalRunFlags.NoWalk) != 0) return FarWalkRefused(goal, tile, state, world);
            if (at != tile && HoldEndsWalk(state, world)) return HeldFarWalk(goal, tile, state, world);
            StepRunning(state, world); // the follower's steps take the run's gait too (ARC-WORLD-5393)
            // The follower's last step ends and it reports the arrival before the walk is over: until then the feet are the follower's, and the walk behind it (the next waypoint) would get no step.
            if (at == tile && !world.Down && world.RouteFollowing(tile)) return new(Move.Restart, Delay: HeroRoutePollMs);
            if (at == tile || !world.RouteFollowing(tile)) return new(Move.RouteStopped, Reason: AiExecutorReason.RunToTile);
            // The door nodes of goal 5 for the follower's step: it waits before the door and goes on when the door goal pops.
            if (world.Doors is not null && world.ClosedDoorOnRoute(tile) is { } ahead) return new(Move.Push, Frame: OpenDoorFrame(ahead), Delay: DoorPushDelayMs, Reason: AiExecutorReason.DoorPush);
            return new(Move.Restart, Delay: HeroRoutePollMs);
        }
        switch (node)
        {
            // 1: the exact arrival test.
            case 1:
                // ARC-DEV-181: the walk of an attack goal (its frame names the target) stops at the first cell from which the shot is clear.
                return at == tile || goal.Target is { } stop && world.AttackWalkInReach(stop) ? new(Move.Pop, Reason: AiExecutorReason.RunToTile) : Next(goal.Goal == GoalType.RunToTile ? 3 : 2);
            // 2: the get-up (the hero's own host gets it up); a hero that is down walks nowhere.
            case 2:
                return world.Down && !world.HeldOnly ? End(AiExecutorReason.ObjectGone) : Next(goal.Goal == GoalType.RunToTile ? 4 : 3);
            // 3: the unconceal: nothing is pushed (a concealed hero's sneak does not stop a walk here).
            case 3:
                return Next(goal.Goal == GoalType.RunToTile ? 5 : 4);
            // 4: a plan the run holds (no replan flag) goes on to goal 5; a needed one is planned (5).
            case 4:
                if ((state.PathFlags & GoalPathFlags.Replan) != 0 || goal.Path.IsDefaultOrEmpty) return Next(goal.Goal == GoalType.RunToTile ? 6 : 5);
                world.StartRunSegment(goal.RunSteps);
                return new(Move.Push, Frame: new GoalFrame(GoalType.AttemptMove, goal.Target, tile) { Path = goal.Path, PathIndex = 0, RunSteps = goal.RunSteps }, Reason: AiExecutorReason.RunToTile);
            // 5: the plan.
            case 5:
                // ARC-COMBAT-5524: a fast walk plans from where the hero stands (a retarget during a window's vault, the option switched on during a step).
                if (world.FastWalk && !world.HeroSettled) return new(Move.Restart, Delay: HeroRoutePollMs);
                var running = HeroRunning(state, world);
                var straight = (state.Flags & GoalRunFlags.Flight) != 0;
                var plan = state.OwnWalk ? world.PlanOwnWalk(tile, running, straight) : world.PlanWalk(tile, running, straight);
                // The route follower may take its first step before this goal is asked again, so the body gets the gait first.
                if (plan.Outcome == AiHeroPlanOutcome.Far) StepRunning(state, world);
                switch (plan.Outcome)
                {
                    case AiHeroPlanOutcome.Found when !plan.Steps.IsDefaultOrEmpty:
                        state.PathFlags &= ~(GoalPathFlags.Replan | GoalPathFlags.LoadReplan);
                        if (plan.Straight) state.Flags |= GoalRunFlags.Flight;
                        var steps = plan.Steps.Length > SegmentSteps ? plan.Steps[..SegmentSteps] : plan.Steps;
                        return new(Move.Next, goal.Goal == GoalType.RunToTile ? 7 : 6, Top: goal with { Path = steps, PathIndex = 0 });
                    // ARC-COMBAT-2736 (0x427990, 0x42E9B0): the original's planner runs before the no-walk test and has no far outcome (it plans or fails), and the step start then refuses at once, so a run with run flag 0x100 (a Shift click)
                    // never walks; Steamwoven's route follower is a walk too, so no far goal is handed to it (ARC-COMBAT-6305: the hero's own walk and an attack's included): the run ends as a refused step does.
                    case AiHeroPlanOutcome.Far when (state.Flags & GoalRunFlags.NoWalk) != 0:
                        state.PathFlags &= ~(GoalPathFlags.Replan | GoalPathFlags.LoadReplan);
                        return NoWalkRefused(goal, state, world);
                    case AiHeroPlanOutcome.Far when world.FollowRoute(tile):
                        world.StartRunSegment(goal.RunSteps);
                        state.PathFlags &= ~(GoalPathFlags.Replan | GoalPathFlags.LoadReplan);
                        return new(Move.Restart, Delay: HeroRoutePollMs, Top: goal with { Flags = goal.Flags | GoalFrameFlags.RouteFollow, PlannedTargetTile = at });
                    // ARC-WORLD-5698 (ledger WO6): the forced first step meets a living critter: the plan stands and its step is refused.
                    case AiHeroPlanOutcome.StepRefused:
                        state.PathFlags &= ~(GoalPathFlags.Replan | GoalPathFlags.LoadReplan);
                        return End(AiExecutorReason.StepBlocked);
                    default:
                        // The common no-path node: the pause goal 6 in real time (a second, then the run ends), the end at once in a round.
                        state.PathFlags &= ~(GoalPathFlags.Replan | GoalPathFlags.LoadReplan);
                        return world.InRound ? End(AiExecutorReason.NoPath) : new(Move.Push, Frame: new GoalFrame(GoalType.MoveToPause), Reason: AiExecutorReason.NoPath);
                }
            // 6: the turn toward the path's first rotation (a hero that faces it already, or is not standing, does not turn); goal 5 follows (node 4).
            default:
                // ARC-COMBAT-2736 (0x42E9B0): the approach goal 61's step start answers false for run flag 0x100 before it writes the facing, so a no-walk approach (a Shift click out of reach) turns nowhere before its run ends (the hero's own goal 3 pushes the turn goal 53 first).
                if (!(state.Approach && (state.Flags & GoalRunFlags.NoWalk) != 0) && !goal.Path.IsDefaultOrEmpty && LineOfFireRules.Rotation(at, goal.Path[0]) is var rotation && world.NeedsTurn(rotation))
                    return new(Move.Push, Frame: new GoalFrame(GoalType.Rotate) { Rotation = rotation });
                return Next(goal.Goal == GoalType.RunToTile ? 5 : 4);
        }
    }

    // Run flag 0x100 (a Shift click in a round) on a walk the route follower walks (Steamwoven; Original has no far walk). As on a near walk (GT148, ledger R6263-3) the tile under way is walked to its end; there an attack tests its
    // range again, a walk on its destination arrives, and any other ends as a refused step does. The follower's next step is not known here, so a closed door or a window on it is left alone.
    private static Transition FarWalkRefused(GoalFrame goal, CellCoord destination, HeroWalkState state, IAiHeroWalkWorld world)
    {
        if (world.RouteFollowing(destination)) world.StopRoute(destination);
        if (!world.HeroSettled && !world.Down) return new(Move.Restart, Delay: HeroRoutePollMs);
        return world.Tile() == destination || goal.Target is { } target && world.AttackWalkInReach(target)
            ? new(Move.RouteStopped, Reason: AiExecutorReason.RunToTile)
            : NoWalkRefused(goal, state, world);
    }

    // The one question whether a hold ends the walk now (ledger R6267): asked before each step, near or far, in both rule modes by the owner's decision of 2026-12-31; the original asks before a planned path's first step alone. A walk with run flag 0x100 is refused for that flag first.
    private static bool HoldEndsWalk(HeroWalkState state, IAiHeroWalkWorld world) => world.StepsHeld && (state.Flags & GoalRunFlags.NoWalk) == 0;

    // The tile under way is walked to its end: the held body lies nowhere, so it settles.
    private static bool HeldStepUnderWay(IAiHeroWalkWorld world) => !world.HeroSettled && (!world.Down || world.HeldOnly);

    // The refused step start of a held hero (0x42E9B0, node 10 0x433270): the whole run ends, whatever lies under the walk, and nothing of it is left when the hold ends (GT213). A walk the original does with goal 61 runs into
    // the node guard, as one with run flag 0x100 does.
    private static Transition HeldRefused(GoalFrame goal, HeroWalkState state, IAiHeroWalkWorld world)
    {
        if (HeldStepUnderWay(world)) return new(goal.Goal == GoalType.JumpWindow ? Move.Wait : Move.Restart, goal.Node, Delay: HeroRoutePollMs);
        // The body still has the step it was given and did not begin: it would take it when the hold ends.
        if (goal.PathIndex > 0 && goal.PathIndex <= goal.Path.Length && world.Tile() != goal.Path[goal.PathIndex - 1]) world.StopRoute(goal.Path[goal.PathIndex - 1]);
        if (state.Talk || ByGoal61(goal, state, world)) world.NoWalkApproachRefused();
        return End(AiExecutorReason.StepHeld);
    }

    // The same for a walk of the route follower, which gives a held body no step; it keeps the route until the tile under way ends, so a hold that is over by then costs nothing. An attack that reaches from here tests its range.
    private static Transition HeldFarWalk(GoalFrame goal, CellCoord destination, HeroWalkState state, IAiHeroWalkWorld world)
    {
        if (HeldStepUnderWay(world)) return new(Move.Restart, Delay: HeroRoutePollMs);
        if (world.RouteFollowing(destination)) world.StopRoute(destination);
        return goal.Target is { } target && world.AttackWalkInReach(target) ? new(Move.RouteStopped, Reason: AiExecutorReason.RunToTile) : HeldRefused(goal, state, world);
    }

    // ARC-WORLD-5698 (ledger WO4): the run stopped for want of action points runs its end nodes, which write the pixel offset 0, 0.
    private static Transition Unpaid(IAiHeroWalkWorld world)
    {
        world.CentreOnTile();
        return new(Move.Kill, Reason: AiExecutorReason.Unpaid);
    }

    // Goal 5: the step walk over the planned segment.
    private static Transition HeroStepNode(GoalFrame goal, HeroWalkState state, IAiHeroWalkWorld world)
    {
        if (world.Down && !world.HeldOnly || world.Tile() is not { } at) return End(AiExecutorReason.ObjectGone);
        var index = goal.PathIndex;
        // A retarget (the replan flag): back to goal 3, which plans again from where the hero is (a step the retarget dropped before it began leaves the hero behind, which is no refusal).
        // ARC-WORLD-4965 (0x425430 node 5, as the NPC walk's WalkNode, ledger RW1): the node first charges one step's cost; a refusal kills the run as an unpaid step does.
        // A load's replan (GoalPathFlags.LoadReplan) is no retarget: the original saved no flag, so a load charges nothing.
        if ((state.PathFlags & GoalPathFlags.Replan) != 0)
        {
            if ((state.PathFlags & GoalPathFlags.LoadReplan) != 0) return new(Move.Pop);
            // ARC-WORLD-5698 (ledger WO3): the step that ended here ended the path, or the old path turned here: the new plan starts from the centre. Straight on the offset stays and the plan forces one more step along the facing.
            if (index > 0 && goal.Path[index - 1] == at)
            {
                if (index >= goal.Path.Length) world.CentreOnTile(); else world.CentreAtTurn(at, goal.Path[index]);
            }
            if (!world.ChargeReplanStep(at, HeroRunning(state, world))) return Unpaid(world);
            state.HandedRunSteps = world.RunSteps;
            return new(Move.Pop);
        }
        var from = index == 0 ? at : goal.Path[index - 1];
        var next = index < goal.Path.Length ? goal.Path[index] : from;
        var straightRun = (state.Flags & GoalRunFlags.Flight) != 0;
        // The last step must have entered its cell (its refusal leaves the hero behind: a refused step ends the walk of a PC, nothing re-routes it).
        // A step the body only queued (it begins at the end of the step under way) is no refusal: the goal looks again in a frame (ARC-DEV-163).
        if (index > 0 && index <= goal.Path.Length && goal.Path[index - 1] != at)
        {
            // A held body does not begin the step it was given.
            if (HoldEndsWalk(state, world)) return HeldRefused(goal, state, world);
            if (world.StepPending(at, goal.Path[index - 1])) return new(Move.Restart, Delay: HeroRoutePollMs);
            // ARC-MAGIC-5460: a created piece that came between the step's order and its start refused it.
            if (!world.StepUnpaid && !straightRun && world.StepBlocked(at, goal.Path[index - 1], lastOfSegment: false) == AiStepBlock.Replan) return ReplanWalk(state);
            return BlockedWalk(goal, state, world.StepUnpaid);
        }
        // ARC-COMBAT-5524: a step the hero still plays (a window's vault, an option changed under way) ends before the fast walk goes on, and the script of a tile it entered runs first.
        if (world.FastWalk && (!world.HeroSettled || world.EnteredTileWaits)) return new(Move.Restart, Delay: HeroRoutePollMs);
        // The segment's end: back to goal 3, which plans again. ARC-WORLD-5698 (ledger WO3): the end of the path writes the pixel offset 0, 0, so that plan starts from the tile's centre.
        if (index >= goal.Path.Length)
        {
            world.CentreOnTile();
            return new(Move.Pop);
        }
        // ARC-DEV-181: an attack's walk ends at the first cell it commits to from which the reach test passes (the step under way has ended: the hero stands on the cell).
        if (index > 0 && goal.Target is { } stop && world.AttackWalkInReach(stop)) return new(Move.Pop);
        // ARC-COMBAT-5212 (0x427640 node 6 and 0x4288A0 node 11, F1): the window node runs before the door nodes and before node 9, so a no-walk run jumps the window on its step (goal 14 over a copy of the walk's
        // frame) and ends at the step start after it. The normal walk is untouched: its window is the body's vault step.
        // A held hero jumps no window: the step start refuses him below.
        if ((state.Flags & GoalRunFlags.NoWalk) != 0 && !world.StepsHeld && world.WindowOn(from, next))
            return new(Move.Push, Frame: goal with { Goal = GoalType.JumpWindow, Node = 1 }, Reason: AiExecutorReason.WindowPush);
        // ARC-COMBAT-5060 (0x42E9B0 nodes 7 and 8, F1): the door nodes run before the 0x100 test of node 9, so a no-walk run (a Shift approach out of reach) opens the closed door on its next step (goal 11, delay 50) and
        // ends at the step start once the door goal pops.
        if ((state.Flags & GoalRunFlags.NoWalk) != 0 && world.Doors is not null && world.ClosedDoorOn(from, next) is { } door)
            return new(Move.Push, Frame: OpenDoorFrame(door), Delay: DoorPushDelayMs, Reason: AiExecutorReason.DoorPush);
        // ARC-COMBAT-2736 (GT148): an approach's step start refuses run flag 0x100 before anything else, so a held or blocked first step ends the same way (the status line hears of it).
        // The refusal pops goal 61 to goal 8, which tests its range first (0x425130, ledger R6303-2): a target in reach by now, behind a jumped window, is acted on.
        if (state.Approach && (state.Flags & GoalRunFlags.NoWalk) != 0)
            return state.Near is { } near && NearReached(near, world) == true ? new(Move.PopTwo, Reason: AiExecutorReason.FollowInRange) : NoWalkRefused(goal, state, world);
        if (HoldEndsWalk(state, world))
        {
            // Ledger R5882-4: the door nodes ask for no hold; in Steamwoven who cannot move opens no door.
            return world.HeldWalkerOpensDoor && world.HeroSettled && world.Doors is not null && world.ClosedDoorOn(from, next) is { } reached
                ? new(Move.Push, Frame: OpenDoorFrame(reached), Delay: DoorPushDelayMs, Reason: AiExecutorReason.DoorPush)
                : HeldRefused(goal, state, world);
        }
        // ARC-COMBAT-2633 (0x42E9B0): the step start tests run flag 0x100 before the hold (a door or window on the step is handled before both).
        if (world.StepsHeld) return NoWalkRefused(goal, state, world);
        var block = world.StepBlocked(from, next, lastOfSegment: index == goal.Path.Length - 1);
        // ARC-COMBAT-5524: a window is vaulted as on any walk (node 6, 0x427640), in Original the row's first tile alone.
        var fast = world.FastWalk && (state.Flags & GoalRunFlags.NoWalk) == 0 && !world.WindowOn(from, next);
        if (fast && world.FastWalkIsOneJump)
        {
            // Nodes 7 and 8 (0x4272E0, 0x4284F0) run once, before the jump: the first tile's closed door is opened, a later one is not asked.
            if (world.Doors is not null && world.ClosedDoorOn(from, next) is { } shut) return new(Move.Push, Frame: OpenDoorFrame(shut), Delay: DoorPushDelayMs, Reason: AiExecutorReason.DoorPush);
            return HeroJump(goal, from, state, world);
        }
        // ARC-MAGIC-5460 (Steamwoven): a created piece on the planned step has the walk planned again; a straight-line run's step is given and the body refuses it.
        if (block == AiStepBlock.Replan && !straightRun) return ReplanWalk(state);
        if (block is not (AiStepBlock.Clear or AiStepBlock.Replan)) return BlockedWalk(goal, state);
        // ARC-COMBAT-2561 (GT148, GT213): the step start 0x42E9B0 answers false at once while run flag 0x100 (no-walk, a Shift click) is set, and a refusal ends the whole run (a click that added the flag to a walk run in a round stops it at its next step).
        if ((state.Flags & GoalRunFlags.NoWalk) != 0) return NoWalkRefused(goal, state, world);
        // Nodes 7 and 8 (0x4272E0, 0x4284F0, GT49): a closed idle door on the step is opened by the hero's own door goal, whose refusal ends the run; when it pops the walk goes on through the opening door. The body is a
        // frame behind the table, so the goal waits until he stands before the door.
        if (block == AiStepBlock.Clear && world.Doors is not null && world.ClosedDoorOn(from, next) is { } closed)
            return world.HeroSettled ? new(Move.Push, Frame: OpenDoorFrame(closed), Delay: DoorPushDelayMs, Reason: AiExecutorReason.DoorPush) : new(Move.Restart, Delay: HeroRoutePollMs);
        // Ledger R6352-3 (0x42F140): a window that is the path's last step is jumped by goal 14, which ends the whole run in Original. Any other window is the body's vault step.
        if (index == goal.Path.Length - 1 && world.WindowJumpEndsOrder && world.WindowOn(from, next))
            return new(Move.Push, Frame: goal with { Goal = GoalType.JumpWindow, Node = 1 }, Reason: AiExecutorReason.WindowPush);
        // ARC-WORLD-3897, ARC-WORLD-3899, ARC-WORLD-3991 (ledger LR12): every walk of the hero's table. The original walks it with goals 5, 61 or 80 (own walk, skill and tile use: 5; goal 8's approaches: 61; attack: 61 or 80), which hold the same step nodes; a cast has no walk (EX13).
        var untested = index < goal.Path.Length - 1 && !straightRun;
        // ARC-COMBAT-5524: no action points are left after a tile of the row: it ends there (the round's own completion passes the turn).
        if (fast && index > 0 && world.ActionPoints <= 0) return BlockedWalk(goal, state, unpaid: true);
        var running = StepRunning(state, world);
        if (fast)
        {
            if (!world.StepAtOnce(from, next, running, untested, straightRun)) return BlockedWalk(goal, state, world.StepUnpaid);
            // The segment's end leaves the stepper once, so a long row stays under its node guard.
            var pause = world.EnteredTileWaits ? HeroRoutePollMs : index == goal.Path.Length - 1 ? 1 : 0;
            return new(Move.Next, 1, Delay: pause, Top: goal with { PathIndex = index + 1 });
        }
        var ms = straightRun ? world.BeginTestedStep(from, next, running) : untested ? world.BeginCritterUntestedStep(from, next, running) : world.BeginStep(from, next, running);
        if (ms <= 0) return BlockedWalk(goal, state);
        return new(Move.Next, 1, Delay: Math.Max(ms, 1), Top: goal with { PathIndex = index + 1 });
    }

    // ARC-COMBAT-5524 (0x42E9B0 with 0x4B8040, GT230): the original's row over the stored path (at most SegmentSteps tiles) in one call. For each tile: points left, the step's payment (0x430FC0), then the tests of the tile
    // (0x427110), so a refused tile is paid; a living critter is asked on the path's last tile alone, walls and portals on a straight-line run alone. The hero is relocated once, and nothing of the tiles between happens.
    // A failed payment lets the next participant decide before the relocation. Fixed in both modes: a row of no tile turns nowhere, and a hero the payment knocks out ends the row where it stands.
    private static Transition HeroJump(GoalFrame goal, CellCoord start, HeroWalkState state, IAiHeroWalkWorld world)
    {
        var straight = (state.Flags & GoalRunFlags.Flight) != 0;
        var (before, at, _, paid) = CoverRow(goal.Path, goal.PathIndex, start, () => world.ActionPoints, () => world.ChargeReplanStep(start, StepRunning(state, world)), () => world.Down,
            (from, next, last) => straight && (world.ClosedDoorOn(from, next) is not null || world.WindowOn(from, next) || !world.StepOpen(from, next))
                || last && world.StepBlocked(from, next, lastOfSegment: true) == AiStepBlock.Occupied || world.NoticesTrap(next));
        if (!paid) world.NextTurnDecides();
        if (at != start) world.JumpTo(before, at);
        // The node answers false: goal 5 ends its run, goal 61 goes back to goal 8 (a melee attack's to goal 18), which tests the range again; goal 80, a ranged attack's walk, ends the run (AP5).
        if (goal.Target is { } target && world.AttackRanged(target))
        {
            world.AttackEnds(target, AiExecutorReason.StepBlocked); // no notice: the original says nothing
            return End(AiExecutorReason.StepBlocked);
        }
        return BlockedWalk(goal, state, unpaid: !paid || world.Down || world.ActionPoints <= 0) with { Delay = 1 };
    }

    // Goal 14 (ARC-COMBAT-5212, 0x42D7D0 node 5 begins the vault, 0x42F000/0x42F140 nodes 8 and 9 shift the tile and advance the path, F1): the frame is a copy of the walk's, so it carries its path. Node 1 begins the
    // window step (the body's vault: the route follower gives it the vault's time), a refused begin ends the run (node 10); node 2 waits until the hero stands on the far tile. When the path goes on, node 9 has armed the next
    // step (it passes no 0x100 test), so that one tile is walked (node 3); at its centre the walk goes on by its own nodes (ledger R6303-1): the path's end arrives, a window or a closed door on the next step is
    // taken, and the step start refuses. A window that was the path's last step ends the whole run inside goal 14 in Original; in Steamwoven the walk arrives there as at any other end (R6303-4).
    private static Transition HeroJumpNode(GoalFrame goal, HeroWalkState state, IAiHeroWalkWorld world)
    {
        if (world.Down && !world.HeldOnly || world.Tile() is not { } at) return End(AiExecutorReason.ObjectGone);
        var index = goal.PathIndex;
        if (goal.Node == 1)
        {
            if (index >= goal.Path.Length) return End(AiExecutorReason.NoWalkStep);
            // The hold ends the jump as it ends a step, in both rule modes (the owner's decision, ledger R6267): here, while the body has not begun it, and before the armed tile.
            if (world.StepsHeld) return HeldRefused(goal, state, world);
            // Node 11 (0x4284F0): a window's closed, idle portal is opened first (goal 11, delay 50); goal 14 starts again from its first node when the door goal pops.
            if (world.Doors is not null && world.ClosedDoorOn(index == 0 ? at : goal.Path[index - 1], goal.Path[index]) is { } portal)
                return new(Move.Push, Frame: OpenDoorFrame(portal), Delay: DoorPushDelayMs, Reason: AiExecutorReason.DoorPush);
            var ms = world.BeginStep(index == 0 ? at : goal.Path[index - 1], goal.Path[index], StepRunning(state, world));
            if (ms <= 0) return world.StepUnpaid ? Unpaid(world) : End(AiExecutorReason.StepBlocked);
            return new(Move.Next, 2, Delay: Math.Max(ms, 1), Top: goal with { PathIndex = index + 1 });
        }
        // Nodes 2 and 3: the begun step has to end (the body holds a step it only queued).
        // A step the body only queued (it begins at the end of the step under way) is waited for; one it dropped ends the run, as the walk's own step node ends it.
        if (index > 0 && index <= goal.Path.Length && goal.Path[index - 1] != at)
        {
            if (world.StepsHeld) return HeldRefused(goal, state, world);
            if (world.StepPending(at, goal.Path[index - 1])) return new(Move.Wait, goal.Node, Delay: HeroRoutePollMs);
            // The armed tile is blocked (node 2 of the walk, 0x4270B0): goal 61 pops as at a refusal (R6303-1), so the walk looks at that step again from the far side of the window; the other walks end.
            if (world.StepUnpaid && goal.Node == 2) return Unpaid(world);
            return goal.Node == 3 && !world.StepUnpaid && ByGoal61(goal, state, world) ? new(Move.Pop, Top: goal with { PathIndex = index - 1 }) : End(AiExecutorReason.StepBlocked);
        }
        if (goal.Node == 2 && index < goal.Path.Length)
        {
            if (world.StepsHeld) return HeldRefused(goal, state, world);
            var ms = world.BeginStep(at, goal.Path[index], StepRunning(state, world));
            return ms <= 0 ? End(AiExecutorReason.NoWalkStep) : new(Move.Next, 3, Delay: Math.Max(ms, 1), Top: goal with { PathIndex = index + 1 });
        }
        // The run goes on or ends once the tile under way ends: the table's delay may be shorter than the vault.
        if (!world.HeroSettled && !world.Down) return new(Move.Wait, goal.Node, Delay: HeroRoutePollMs);
        return goal.Node == 2 && world.WindowJumpEndsOrder ? End((state.Flags & GoalRunFlags.NoWalk) != 0 ? AiExecutorReason.NoWalkStep : AiExecutorReason.WindowEndsRun) : new(Move.Pop);
    }

    // The step start's refusal of run flag 0x100. A walk by goal 61 (the approach of a use, loot or pickup, a melee attack's walk) runs into the original's node guard, which ends the hero's turn of a round and kills the
    // run (ledger R6263); goal 5 (the hero's own walk, a skill's) and goal 80 (a ranged attack's) end the run alone. The guard's outcome is taken at once: the repeated plans change nothing else.
    private static Transition NoWalkRefused(GoalFrame goal, HeroWalkState state, IAiHeroWalkWorld world)
    {
        if (ByGoal61(goal, state, world)) world.NoWalkApproachRefused();
        return End(AiExecutorReason.NoWalkStep);
    }

    private static bool IsApproachRun(GoalRun run) => run.Bottom.Goal is GoalType.UseObject or GoalType.UseContainer or GoalType.PickupItem || run.Bottom is { Goal: GoalType.UseItem, Skill: null };

    /// <summary>The run walks now with what is goal 61 in the original: the way of a use, loot, pickup, talk or item use, and of a melee attack (<paramref name="ranged"/>: the attack's way is goal 80).</summary>
    public static bool HeroWalksByGoal61(GoalRun run, bool ranged)
    {
        ArgumentNullException.ThrowIfNull(run);
        return (run.Top.Goal == GoalType.AttemptMove || (run.Top.Flags & GoalFrameFlags.RouteFollow) != 0)
            && (IsApproachRun(run) || run.Bottom.Goal == GoalType.Talk || run.Top.Target is not null && !ranged);
    }

    // The original walks this step with goal 61, whose refusal pops to a range test; its goals 5 and 80 end the run.
    private static bool ByGoal61(GoalFrame goal, HeroWalkState state, IAiHeroWalkWorld world) => state.Approach || goal.Target is { } target && !world.AttackRanged(target);

    // A walk that cannot go on: a goal 8 approach plans again (ARC-WORLD-3899), any other run ends (a walk's refused step re-routes nothing); an attack's walk (its frame names the target) ends alone, so the
    // attack goal plans another approach, which its cap bounds (ARC-DEV-181).
    // ARC-MAGIC-5460: back to the goal that planned the segment, which plans again from where the hero stands.
    private static Transition ReplanWalk(HeroWalkState state)
    {
        state.PathFlags |= GoalPathFlags.Replan;
        return new(Move.Pop, Reason: AiExecutorReason.StepBlocked);
    }

    private static Transition BlockedWalk(GoalFrame goal, HeroWalkState state, bool unpaid = false) =>
        state.GoalEightWalk && !unpaid ? new(Move.Refused, Delay: HeroApproachReplanWaitMs, Reason: AiExecutorReason.StepBlocked)
        : goal.Target is null ? End(AiExecutorReason.StepBlocked) : new(Move.PopTwo, Reason: AiExecutorReason.StepBlocked);
}
