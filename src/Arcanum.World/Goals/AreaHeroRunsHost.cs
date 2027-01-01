using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Clock;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

/// <summary>What the hero's runs host needs of the viewer's body: the movement gate and the route the viewer's feet walk (all tiles are world cells).</summary>
public interface IAreaHeroRunsViewer
{
    /// <summary>The movement gate 0x4339A0: the hero can act and, in a round, holds the turn. A walk is not started (nor retargeted) otherwise.</summary>
    bool MayStart();
    /// <summary>The hero's route follows the world tile <paramref name="destination"/> now (a far goal the route follower walks, ARC-DEV-149).</summary>
    bool Walking(CellCoord destination);
    /// <summary>ARC-RENDER-5593 (WO7): an end node of the hero's run writes its pixel offset 0, 0.</summary>
    void HeroCentres() { }
    /// <summary>The hero's window jump under way is broken off (<see cref="IAreaHeroPush.BreakJump"/>).</summary>
    void HeroBreaksJump() { }
    /// <summary>ARC-WORLD-5698: <see cref="IAiHeroWalkWorld.CentreAtTurn"/>.</summary>
    void HeroCentresAtTurn(CellCoord at, CellCoord next) { }
    /// <summary>ARC-DEV-187: the stun goal's end node: the hero's stunned bit is cleared (idempotent).</summary>
    void HeroStunEnds();
    /// <summary>ARC-COMBAT-1741: one step of the hero's stun run over the stun nodes (the AI host's ports, which read the hero body's stunned ART); null when the viewer has none (the stun then ends at its first step).</summary>
    SessionGoalStepAnswer? StepHeroStun(GoalRun run) => null;
    /// <summary>ARC-COMBAT-3979: one step of the hero's timed random fidget (goal 2) over the AI host's nodes; null without a host, which ends the run.</summary>
    SessionGoalStepAnswer? StepHeroFidget(GoalRun run) => null;
    /// <summary>ARC-COMBAT-3979: the hero's fidget ended (finished or cut short): it shows its standing art again.</summary>
    void HeroFidgetEnds() { }
    /// <summary>ARC-DEV-189: the knock-down goal's start step (<paramref name="on"/>) forces the hero down (a knock-down result leaves it conscious: the life state alone does not show the fall), its end (false) releases it.</summary>
    void HeroFalls(bool on);
    /// <summary>ARC-DEV-189: the viewer can go on playing the fall or (<paramref name="getUp"/>) the get-up, so the run may keep waiting for it.</summary>
    bool HeroStateMayWait(bool getUp);
    /// <summary>ARC-MAGIC-3592: the hero's dying goal reached its end (0x42FF40): the dying item event of a dead hero's worn items.</summary>
    void HeroDyingEnded();
    /// <summary>ARC-DEV-189: the fall has played to its last frame and the hero lies (or is not lying any more).</summary>
    bool HeroFellDown { get; }
    /// <summary>ARC-DEV-189: the hero stands on its feet (the get-up has played, or nothing lies).</summary>
    bool HeroStandsUp { get; }
    /// <summary>The hero lies in a fall its sheet cut: the order's run waits while it gets up (<see cref="AreaHeroKnockdownHost.RisesForOrder"/>).</summary>
    HeroOrderRise HeroRisesForOrder() => HeroOrderRise.Stands;
    /// <summary>A stun's step found a conscious hero in his fall and he stood up: the stun is lost (<see cref="AreaHeroKnockdownHost.LosesStun"/>).</summary>
    bool HeroLosesStun() => false;
    /// <summary>The walk's end node: stops the route that follows <paramref name="destination"/> or the step the walk gave it (nothing when it follows another goal or none).</summary>
    void StopWalking(CellCoord destination, string why);
    /// <summary><see cref="StopWalking"/> for a far walk stopped under way (<see cref="IAiHeroWalkWorld.StopRoute"/>): no window move hands the far goal on afterwards.</summary>
    void StopFarWalk(CellCoord destination, string why) => StopWalking(destination, why);
    /// <summary>ARC-DEV-272: the idle restart (0x4B4320) after a run of the hero the stepper freed: <paramref name="ending"/> is the run being freed, still in the table.</summary>
    void IdleRestart(GoalHandle ending) { }
    /// <summary>ARC-DEV-149: the world tile the hero stands on or its step under way enters; null when it has none on the map.</summary>
    CellCoord? HeroTile { get; }
    /// <summary>ARC-DEV-149: the hero's encumbrance level.</summary>
    int HeroEncumbrance { get; }
    /// <summary>ARC-WORLD-5393: <see cref="IAiHeroWalkWorld.OutOfFatigue"/>.</summary>
    bool HeroOutOfFatigue => false;
    /// <summary>ARC-WORLD-5393: <see cref="IAiHeroWalkWorld.WalkGait"/>.</summary>
    void WalkGait(bool running) { }
    /// <summary>ARC-DEV-149: the hero is down (falling, unconscious, getting up, dead) and takes no step.</summary>
    bool HeroDown { get; }
    /// <summary>ARC-DEV-302 (GT148): the hero cannot act only because a hold (paralysis, stone) is on it: a walk ends once the tile under way does, not in its middle (the other goals read <see cref="HeroDown"/>).</summary>
    bool HeroHeldOnly => false;
    /// <inheritdoc cref="IAiHeroWalkWorld.StepsHeld"/>
    bool HeroStepsHeld => false;
    /// <summary>ARC-DEV-149: the hero stands settled on its cell and can act (goal 53's turn plays only then).</summary>
    bool HeroSettled { get; }
    /// <summary>ARC-DEV-149: a turn-based round runs with the hero in combat mode.</summary>
    bool InRound { get; }
    /// <summary>ARC-DEV-149: the planner for the walk to <paramref name="destination"/> (node 0x426040): the walk's budget, the PC's straight-line retry, or a far goal the route follower takes.</summary>
    AiHeroPlan PlanWalk(CellCoord destination, bool running, bool straight);
    /// <summary>ARC-WORLD-5698: <see cref="IAiHeroWalkWorld.PlanOwnWalk"/>.</summary>
    AiHeroPlan PlanOwnWalk(CellCoord destination, bool running, bool straight) => PlanWalk(destination, running, straight);
    /// <summary>ARC-DEV-149: whether the step <paramref name="from"/> → <paramref name="next"/> is blocked beyond the grid's own refusal (the Original setting's critter test before a segment's last step).</summary>
    AiStepBlock StepBlocked(CellCoord from, CellCoord next, bool lastOfSegment);
    /// <summary>ARC-DEV-149: the walk's step on the hero's body (the route follower issues it at the exact step end): the milliseconds it takes, or 0 when it cannot be taken.</summary>
    int BeginStep(CellCoord from, CellCoord next, bool running);
    /// <summary>ARC-WORLD-3899: the last step given was refused by the round's action points (<see cref="IAiHeroWalkWorld.StepUnpaid"/>).</summary>
    bool StepUnpaid => false;
    /// <summary>ARC-WORLD-4965: <see cref="IAiHeroWalkWorld.ChargeReplanStep"/>.</summary>
    bool ChargeReplanStep(CellCoord at, bool running) => true;
    /// <summary>ARC-COMBAT-5395: <see cref="IAiHeroWalkWorld.StartRunSegment"/>.</summary>
    void StartRunSegment(int count) { }
    /// <summary>ARC-COMBAT-5395: <see cref="IAiHeroWalkWorld.RunSteps"/>.</summary>
    int RunSteps => 0;
    /// <summary>ARC-WORLD-3897: <see cref="BeginStep"/> for a step the original's check tests no living critter on (<see cref="IAiHeroWalkWorld.BeginCritterUntestedStep"/>); the Original rule switch gives it to pass them.</summary>
    int BeginCritterUntestedStep(CellCoord from, CellCoord next, bool running) => BeginStep(from, next, running);
    /// <summary>ARC-MAGIC-5460: <see cref="BeginStep"/> for a step of a straight-line run (<see cref="IAiHeroWalkWorld.BeginTestedStep"/>).</summary>
    int BeginTestedStep(CellCoord from, CellCoord next, bool running) => BeginStep(from, next, running);
    /// <summary>ARC-DEV-163: the step <paramref name="from"/> → <paramref name="to"/> the walk gave is queued on the hero's body and has not begun (the route follower issues it at the exact end of the step under way); false once taken, refused or lost.</summary>
    bool StepPending(CellCoord from, CellCoord to);
    /// <summary>ARC-DEV-149: hands the whole walk to the route follower (a far goal beyond the planner's reach); false when it refuses.</summary>
    bool FollowRoute(CellCoord destination);
    /// <summary>The rotation 0..7 the hero's art shows now (a turn in place counts).</summary>
    int HeroFacing { get; }
    /// <summary>The rotation he faces on a step of <paramref name="rotation"/>: another one while a stick's course keeps his facing (<see cref="StickCourse.Facing"/>).</summary>
    int StepFacing(int rotation) => rotation;
    /// <summary>ARC-DEV-148: the hero still stands where its turn began (settled on that cell, able to act): goal 53's step goes on; a hero that walked, fell or changed map ends the turn.</summary>
    bool TurnHolds { get; }
    /// <summary>ARC-COMBAT-5427: the player's "fast turn-based" setting (0x5FC228), read at every question; it acts only in a round (<see cref="Arcanum.Simulation.Combat.TurnBasedRules.FastTurn"/>).</summary>
    bool FastTurnBased => false;
    /// <summary>ARC-COMBAT-5524: <see cref="IAiHeroWalkWorld.StepAtOnce"/>.</summary>
    bool StepAtOnce(CellCoord from, CellCoord next, bool untested, bool straight) => false;
    /// <summary>ARC-COMBAT-5524: <see cref="IAiHeroWalkWorld.EnteredTileWaits"/>.</summary>
    bool EnteredTileWaits => false;
    /// <summary>ARC-COMBAT-5524: <see cref="IAiHeroWalkWorld.StepOpen"/>.</summary>
    bool StepOpen(CellCoord from, CellCoord next) => true;
    /// <summary>ARC-COMBAT-5524: <see cref="IAiHeroWalkWorld.NoticesTrap"/>.</summary>
    bool NoticesTrap(CellCoord next) => false;
    /// <summary>ARC-COMBAT-5524: <see cref="IAiHeroWalkWorld.NextTurnDecides"/>.</summary>
    void NextTurnDecides() { }
    /// <summary>The hero's turn of a round ends now, its run still under way (<see cref="AreaHeroCombatHost.EndTurnOfRefusedOrder"/>); nothing outside its turn.</summary>
    void EndHeroTurn() { }
    /// <summary>ARC-COMBAT-5524: <see cref="IAiHeroWalkWorld.JumpTo"/>; false when the body stays where it is (a change of place waits, the tile is not the body's).</summary>
    bool JumpTo(CellCoord before, CellCoord to) => false;
    /// <summary>ARC-DEV-148: goal 53's step (0x42C440) sets the art's rotation: the viewer draws it (a settled hero turned in place).</summary>
    void ShowFacing(int rotation);
    /// <summary>The rotate goal's end node (0x42C650): the art's rotation snaps to <paramref name="rotation"/>, the goal's target, when it differs.</summary>
    void SnapFacing(int rotation);

    // ---- ARC-DEV-169 (MIG13 S11a): the hero's talk ----

    /// <summary>The talk target <paramref name="target"/> (a session entity string the viewer gave the goal): its world cell and whether node 1 refuses it; null when it is gone.</summary>
    AiHeroTarget? ObjectTarget(string target) => null;
    /// <summary>The world cell next to <paramref name="target"/> the hero walks to (goal 8's plan); null when there is none.</summary>
    CellCoord? ApproachTile(string target, int range) => null;
    /// <summary>Node 0x42AF00's call to the interface: the dialog with <paramref name="target"/> is asked for (the viewer opens it at the frame's next safe point under its own guards).</summary>
    void OpenDialog(string target) { }
    /// <summary>ARC-WORLD-3987 (GT125): the use node's first call, the 2 action points of the action-point consume for the use of <paramref name="target"/> (only in a round, only on the hero's turn; too few: the PC takes 2 fatigue and the use goes on). False: the run ends unpaid. A loot pays in its own act, so the port answers true for it.</summary>
    bool ChargeUse(string target) => true;
    /// <summary>ARC-DEV-174: the act of the use goals 38 and 81 (node 0x428A10): the use of <paramref name="target"/> is asked for (the viewer applies it at the frame's next safe point under its own guards).</summary>
    void UseObject(string target) { }
    /// <summary>ARC-DEV-175: the act of goal 16 (node 0x42A9B0): the hero takes <paramref name="target"/> into its inventory (the viewer applies it at the frame's next safe point under its own guards).</summary>
    void PickUpObject(string target) { }
    /// <summary>ARC-DEV-176: the door ports the opener goals 11, 12, 49 and 50 of the hero's use of a door run over; null without a door host.</summary>
    IAiDoorWorld? Doors => null;
    /// <summary><see cref="IAiHeroWalkWorld.StepTowardClear"/>.</summary>
    bool StepTowardClear(string target) => true;
    /// <summary>ARC-COMBAT-5060: the closed, idle door the hero's step crosses (<see cref="IAiHeroWalkWorld.ClosedDoorOn"/>).</summary>
    string? ClosedDoorOn(CellCoord from, CellCoord next) => null;
    /// <inheritdoc cref="IAiHeroWalkWorld.ClosedDoorOnRoute"/>
    string? ClosedDoorOnRoute(CellCoord destination) => null;
    /// <inheritdoc cref="IAiHeroWalkWorld.HeldWalkerOpensDoor"/>
    bool HeldWalkerOpensDoor => false;
    /// <summary>ARC-COMBAT-5212: <see cref="IAiHeroWalkWorld.WindowOn"/>.</summary>
    bool WindowOn(CellCoord from, CellCoord next) => false;

    // ---- ARC-DEV-181 (MIG13 S12a): the hero's attack (goals 18 and 19) ----

    /// <summary>The attack target <paramref name="target"/> (the string the viewer gave the goal): its world cell and whether it is dead or broken; null when it is gone.</summary>
    AiHeroAttackTarget? AttackTarget(string target) => null;
    /// <summary>The attack is possible (a weapon the hero can attack with, no boomerang away); the viewer says why not on the status line.</summary>
    bool AttackPossible(string target) => false;
    /// <summary>The reach test (0x429960) from the hero's cell.</summary>
    bool InAttackReach(string target) => false;
    /// <summary>The world cell the hero walks to so as to attack; null when there is none.</summary>
    CellCoord? AttackApproachTile(string target) => null;
    /// <summary>The attack's walk may stop here: Steamwoven's ranged-approach stop at the first cell with a clear shot (EX9).</summary>
    bool AttackWalkInReach(string target) => false;
    /// <summary>The attack's start: the turn, the animation, the action points; null when it cannot start.</summary>
    AiAttackSwing? HeroBeginAttack(string target) => null;
    /// <summary>The attempt attack's turn (node 3 of goal 19): the settled hero faces the target at once and goes on facing it.</summary>
    void HeroFaceAttack(string target) { }
    /// <summary>The hit step at the action frame.</summary>
    void HeroAttackHit(string target) { }
    /// <summary>How the hero's playing swing fires on after its hit; null when it does not.</summary>
    AttackFireOn? HeroFireOnTiming(string target) => null;
    /// <summary>The test of a swing that may fire on; true after it went back and the hero turned.</summary>
    bool HeroFiresOn(string target) => false;
    /// <summary>The repeat test after the swing: the hero attacks again.</summary>
    bool HeroAttackRepeats(string target) => false;
    /// <summary>An attack goal ends the run (the viewer clears the attack).</summary>
    void AttackEnds(string target, AiExecutorReason reason) { }
    /// <summary>A Shift click's use (38, 81), pickup (15) or item use (39) run ended at its first step because the target was out of reach (no-walk flag 0x100, GT148/GT213): the viewer's status line says so (the original says nothing).</summary>
    void HeroClickNoWalkEnds(GoalType goal, string target) { }
    /// <summary>A use, loot, pickup or item use ended behind the window the hero jumped (Original, ledger R6352-3): the status line must not keep saying it started.</summary>
    void HeroClickWindowEnds(GoalType goal, string target) { }
    /// <summary>A use, loot, pickup or item use ended on its way because the hero cannot move (a hold).</summary>
    void HeroClickHeldEnds(GoalType goal, string target) { }
    /// <summary>ARC-DEV-182: the throw's start (the art 14, the action points); null when it cannot start.</summary>
    AiAttackSwing? HeroBeginThrow(string item, CellCoord tile) => null;
    /// <summary>ARC-DEV-182: the throw at the action frame.</summary>
    bool HeroThrowItem(string item, CellCoord tile) => false;
    /// <summary>ARC-DEV-182: the throw run ended (thrown, refused or interrupted): the swing's pose is cleared.</summary>
    void HeroThrowEnds(string item, AiExecutorReason reason) { }
    AiCastGoalStart HeroStartCast(int run) => AiCastGoalStart.Refused;
    bool HeroFaceCast(int run) => true;
    AiCastSwing HeroBeginCast(int run) => new(false);
    bool HeroCastActionFrame(int run) => false;
    bool HeroReleaseCast(int run) => false;
    void HeroCastEnds(int run, HeroCastEnd how) { }
    /// <summary>ARC-DEV-183: a cast run was ended by an interrupt or a kill (not by its own end): the cast host frees the run and drops the queue.</summary>
    void HeroCastInterrupted(int run, string why) { }
    bool HeroFaceSkill(string target) => true;
    void HeroPickPocket(string target, string item, bool plant) { }
    /// <summary>The length of the clip a pick pocket attempt starts (null: not made yet, 0: none).</summary>
    int? HeroPickPocketClip(string target) => 0;
    void HeroPickLock(string target, string item) { }
    /// <summary>ARC-DEV-365: the cell next to a tile that goal 41 walks to; null when there is none.</summary>
    CellCoord? ItemTileApproach(CellCoord tile, int range) => null;
    /// <summary>ARC-DEV-365: the last node of goal 39: the item use on the object.</summary>
    void HeroUseItem(string item, string target) { }
    /// <summary>ARC-DEV-365: the last node of goal 41: the item use on the tile.</summary>
    void HeroUseItemOnTile(string item, CellCoord tile) { }
}

/// <summary>What a request for a walk run did.</summary>
public enum HeroWalkRunResult
{
    /// <summary>A new run of goal 3 or 4 was started (the interrupts of the walk starter ended what they ended).</summary>
    Started,
    /// <summary>The running walk now goes to the new destination: the same run, its path flag "replan" set (GS14).</summary>
    Retargeted,
    /// <summary>The running walk already goes to that destination: nothing changed.</summary>
    Unchanged,
    /// <summary>The movement gate or a run's refusal stopped the walk (the hero is not the round's participant, a casting run holds the table), or the table could not take it.</summary>
    Refused,
}

/// <summary>What <see cref="AreaHeroRunsHost.AppendWalk"/> did with one further waypoint of a route.</summary>
public enum HeroWalkAppendResult
{
    /// <summary>A goal-3 walk to the waypoint was put at the bottom of the hero's walk run: it plays after the walks above it.</summary>
    Appended,
    /// <summary>The run's bottom walk already goes to that tile: nothing changed (0x433A00).</summary>
    Same,
    /// <summary>The hero has no walk run to append to (the first waypoint's start was refused or its walk is over): the caller starts a fresh walk.</summary>
    NoRun,
    /// <summary>The run holds seven walks. A run has eight places and the walk under way needs one for its step or for a door on the way; the original writes a ninth goal over the run's own tail and the next slot (never
    /// reproduced): the waypoint is dropped.</summary>
    StackFull,
    /// <summary>The movement gate or the table refused.</summary>
    Refused,
}

/// <summary>
/// ARC-DEV-146 (MIG13 S10b, docs/architecture/goal-table.md §3.5, GT14): the hero's runs on the shown map's goal table, owner <c>pc</c> (<see cref="AiSchedulerRules.Pc"/>). The tile click is
/// goal 3 (move to tile) or, by the always-run rule, goal 4 (run to tile): <see cref="Walk"/> is the walk starter 0x433640 / the run starter 0x433C80 (the movement gate, then a run that walks already gets its
/// destination overwritten in place and its replan flag set, GS14; otherwise a new run starts after the level-3 interrupt of the hero's runs, GS12). The run is the <b>hero's walk as the table knows it</b>:
/// its lifetime, destination, priority 2 and interrupts are the table's (a right release, a round's start sweep, a map's close end it through the table's rules, and its end node stops the route), while
/// ARC-DEV-149 (S10b-2b): the table's walk nodes plan the path and take its steps one table step at a time over the hero ports (<see cref="IAiHeroWalkWorld"/>); the viewer's route follower is only the feet of a given step (and walks a far goal beyond the planner's reach whole). ARC-DEV-148 (S10b-2a): goal 53 is stepped here (<see cref="StepTurn"/>), the viewer only draws the art's rotation.
/// The run is stepped inside the frame step (<see cref="IGoalStepHost"/>); a far goal's run lives while the route follows its destination.
/// </summary>
public sealed class AreaHeroRunsHost : IGoalStepHost
{
    /// <summary>The hero's owner string on the table.</summary>
    public const string Hero = AiSchedulerRules.Pc;

    /// <summary>ARC-COMBAT-2560: whether the last start through this host was refused by its level-3 interrupt (0x424070: a run whose top goal has priority 4 or 5), as against the gate, a duplicate or a full table; the click's start tail tells them apart (0x54F6C2 against 0x54F76B).</summary>
    public bool LastStartInterruptRefused { get; set; }

    private SessionGoalStartResult StartHeroGoal(GoalStartRequest request, IGoalStartPorts ports)
    {
        // ARC-WORLD-5393 (0x436AB0 after an object click's start, 0x42B940 in a fresh goal 4): a run begins with the run flag only below encumbrance 4, in both settings.
        if (_viewer.HeroEncumbrance >= AiExecutorRules.RunRefusedEncumbrance) request = request with { Flags = request.Flags & ~GoalRunFlags.Running };
        var started = _session.StartGoal(request, ports);
        LastStartInterruptRefused = started.Outcome == GoalStartOutcome.Interrupt;
        return started;
    }

    /// <summary>The hero slipped (ledger R6971-2): his runs are interrupted at level 5 and the knock-down goal starts, unless he falls, gets up or dies already. True when it started.</summary>
    public bool FallFromSlip()
    {
        if (DownRun is not null) return false;
        var started = StartHeroGoal(new GoalStartRequest(Hero, GoalStarters.KnockDown, AiExecutorRules.KnockDownFrame()), new UngatedPorts());
        foreach (var end in started.Ended) EndNodes(end, AreaGridSession.SlippedReason);
        return started.Started;
    }

    /// <summary>ARC-DEV-189: the milliseconds between the steps of a knock-down or a get-up run waiting for the viewer's animation.</summary>
    public const int DownStepMs = 50;

    private readonly GameSessionOwner _session;
    private readonly IAreaHeroRunsViewer _viewer;
    private readonly StartPorts _ports;
    private readonly WalkPorts _walkPorts;
    private bool _requesting;

    /// <summary>ARC-DEV-287: where the end of a knockback run of the hero goes (the knockback host's end nodes).</summary>
    public Action<GoalRunEnd>? KnockbackEnds { get; init; }

    public AreaHeroRunsHost(GameSessionOwner session, IAreaHeroRunsViewer viewer)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _viewer = viewer ?? throw new ArgumentNullException(nameof(viewer));
        _ports = new(this);
        _walkPorts = new(this);
    }

    /// <summary>The session this host's runs belong to.</summary>
    public GameSessionOwner Session => _session;

    /// <summary>The runs this host stepped (a test and the diagnostic line read it).</summary>
    public int Steps { get; private set; }

    /// <summary>The runs that ended because the route no longer followed their destination, or the turn no longer played.</summary>
    public int RouteEnds { get; private set; }

    /// <summary>Whether <paramref name="run"/> is a walk of the hero this host steps: the bottom goal 3 or 4 of the owner <c>pc</c>.</summary>
    public static bool IsHeroWalk(GoalRun run) => run.Owner == Hero && run.Bottom.Goal is GoalType.MoveToTile or GoalType.RunToTile;

    /// <summary>Whether <paramref name="run"/> is a turn of the hero this host steps: the bottom goal 53 (rotate) of the owner <c>pc</c>.</summary>
    public static bool IsHeroTurn(GoalRun run) => run.Owner == Hero && run.Bottom.Goal == GoalType.Rotate;

    /// <summary>Whether <paramref name="run"/> is a run of the hero this host steps: its walk (3, 4) or its turn (53).</summary>
    public static bool IsHeroRun(GoalRun run) => IsHeroWalk(run) || IsHeroTurn(run) || IsHeroTalk(run) || IsHeroUse(run) || IsHeroPickup(run) || IsHeroAttack(run) || IsHeroThrow(run) || IsHeroCast(run) || IsHeroSkill(run) || IsHeroItemUse(run) || IsHeroStun(run) || IsHeroDown(run) || IsHeroFidget(run);

    /// <summary>ARC-DEV-187 (MIG13 S13a): the hero's stun run (goal 57): the session starts it from a life step that stunned the hero, which interrupts the hero's other runs (levels 4 then 1).</summary>
    public static bool IsHeroStun(GoalRun run) => run.Owner == Hero && run.Bottom.Goal == GoalType.AnimateStunned;

    /// <summary>ARC-COMBAT-3979: the hero's timed random fidget run (goal 2).</summary>
    public static bool IsHeroFidget(GoalRun run) => run.Owner == Hero && run.Bottom.Goal == GoalType.Fidget;

    /// <summary>ARC-DEV-189 (MIG13 S13c): the hero's knock-down (goal 62), get-up (63) or dying (31) run: the session starts them from a life step, they interrupt the hero's other runs (knock-down 5 then 3, dying at 5), and the
    /// viewer's fall and get-up animation (<see cref="AreaHeroKnockdown"/>) is their feet.</summary>
    public static bool IsHeroDown(GoalRun run) => run.Owner == Hero && run.Bottom.Goal is GoalType.KnockDown or GoalType.GetUp or GoalType.Dying;

    /// <summary>ARC-DEV-189: the hero's knock-down, get-up or dying run on the table, or null.</summary>
    public GoalRun? DownRun => _session.QueryGoals().RunsOf(Hero).FirstOrDefault(IsHeroDown);

    /// <summary>ARC-DEV-187: the hero's stun run on the table, or null.</summary>
    public GoalRun? StunRun => _session.QueryGoals().RunsOf(Hero).FirstOrDefault(IsHeroStun);

    /// <summary>ARC-DEV-169: whether <paramref name="run"/> is a talk of the hero this host steps: the bottom goal 21 (talk) of the owner <c>pc</c>.</summary>
    public static bool IsHeroTalk(GoalRun run) => run.Owner == Hero && run.Bottom.Goal == GoalType.Talk;

    /// <summary>ARC-DEV-174: whether <paramref name="run"/> is a use of the hero this host steps: the bottom goal 38 (use object) or 81 (use container) of the owner <c>pc</c>, or (ARC-DEV-176) the door goal 38 turned into at its node 6 (11, 12, 49, 50).</summary>
    public static bool IsHeroUse(GoalRun run) => run.Owner == Hero && run.Bottom.Goal is GoalType.UseObject or GoalType.UseContainer or GoalType.OpenDoor or GoalType.AttemptOpenDoor or GoalType.CloseDoor or GoalType.AttemptCloseDoor;

    /// <summary>ARC-DEV-365: whether <paramref name="run"/> is an item use of the hero this host steps: the bottom goal 39 (on an object) or 41 (on a tile) of the owner <c>pc</c>.</summary>
    public static bool IsHeroItemUse(GoalRun run) => run.Owner == Hero && run.Bottom.Goal is GoalType.UseItem or GoalType.UseItemOnTile;

    /// <summary>ARC-DEV-365: the hero's item use run (goal 39 or 41), or null.</summary>
    public GoalRun? ItemUseRun => _session.QueryGoals().RunsOf(Hero).FirstOrDefault(IsHeroItemUse);

    /// <summary>ARC-DEV-175: whether <paramref name="run"/> is a pickup of the hero this host steps: the bottom goal 15 (pick up an item) of the owner <c>pc</c>.</summary>
    public static bool IsHeroPickup(GoalRun run) => run.Owner == Hero && run.Bottom.Goal == GoalType.PickupItem;

    /// <summary>ARC-WORLD-3694: whether <paramref name="run"/> walks as an approach (a use, pickup, talk or attack run), whose walk the original plans again after a refused step
    /// (goal 61 pops to its parent, ledger LR11 and AP5), unlike the walk to a clicked tile.</summary>
    public static bool IsHeroApproach(GoalRun run) => IsHeroUse(run) || IsHeroPickup(run) || IsHeroTalk(run) || IsHeroAttack(run);

    /// <summary>ARC-WORLD-3694: the hero has an approach run on the table now.</summary>
    public bool Approaching => _session.QueryGoals().RunsOf(Hero).Any(IsHeroApproach);

    /// <summary>ARC-DEV-182: the hero's throw run (goal 37).</summary>
    public static bool IsHeroThrow(GoalRun run) => run.Owner == Hero && run.Bottom.Goal == GoalType.ThrowItem;

    /// <summary>ARC-DEV-184: the hero's skill run (goal 33, or goal 86 once it replaced it, and what they pushed: the approach 8, the walk 3).</summary>
    public static bool IsHeroSkill(GoalRun run) => run.Owner == Hero && run.Bottom.Goal is GoalType.UseSkill or GoalType.AttemptPickpocket or GoalType.AttemptPickLocks;

    /// <summary>ARC-DEV-184: the hero's skill run on the table, or null.</summary>
    public GoalRun? SkillRun => _session.QueryGoals().RunsOf(Hero).FirstOrDefault(IsHeroSkill);

    /// <summary>ARC-DEV-183: the hero's casting run (goal 26, or goal 27 once it replaced it); ARC-DEV-318: with the casts queued beneath the playing one (goals 26 that never started), so its bottom is the last queued cast and its top the playing one.</summary>
    public static bool IsHeroCast(GoalRun run) => run.Owner == Hero && run.Bottom.Goal is GoalType.CastSpell or GoalType.AttemptSpell;

    /// <summary>ARC-DEV-183: the hero's casting run on the table, or null.</summary>
    public GoalRun? CastRun => _session.QueryGoals().RunsOf(Hero).FirstOrDefault(IsHeroCast);

    /// <summary>ARC-DEV-182: the hero's throw run on the table, or null.</summary>
    public GoalRun? ThrowRun => _session.QueryGoals().RunsOf(Hero).FirstOrDefault(IsHeroThrow);

    /// <summary>ARC-DEV-181: the hero's attack run (goal 18, or goal 19 once the target is in reach).</summary>
    public static bool IsHeroAttack(GoalRun run) => run.Owner == Hero && run.Bottom.Goal is GoalType.Attack or GoalType.AttemptAttack;

    /// <summary>ARC-DEV-181: how the last attack run the table stepped ended (the stepper's end and the node's reason), for the status line and the log.</summary>
    public string? LastAttackEnd { get; private set; }

    /// <summary>ARC-DEV-181: the hero's attack run on the table, or null.</summary>
    public GoalRun? AttackRun => _session.QueryGoals().RunsOf(Hero).FirstOrDefault(IsHeroAttack);

    /// <summary>ARC-DEV-181: the target string of the hero's attack run, or null.</summary>
    public string? AttackTarget => AttackRun?.Bottom.Target;

    /// <summary>ARC-DEV-181: the hero's walk to its attack target is on (the attack run holds a walk goal above it).</summary>
    public bool AttackWalking => AttackRun is { } run && run.Frames.Any(f => f.Goal is GoalType.MoveToTile or GoalType.RunToTile);

    /// <summary>ARC-DEV-175: the hero's pickup run on the table now (goal 15 and what it pushed: the approach 8, the walk 3, the attempt 16), or null.</summary>
    public GoalRun? PickupRun => _session.QueryGoals().RunsOf(Hero).FirstOrDefault(IsHeroPickup);

    /// <summary>ARC-DEV-174: the hero's use run on the table now (goal 38 or 81 and what it pushed: the approach 8, the walk 3), or null.</summary>
    public GoalRun? UseRun => _session.QueryGoals().RunsOf(Hero).FirstOrDefault(IsHeroUse);

    /// <summary>ARC-DEV-174: the target of the hero's use run, or null without one.</summary>
    public string? UseTarget => UseRun?.Bottom.Target;

    /// <summary>ARC-DEV-169: the hero's talk run on the table now (goal 21 and what it pushed: the approach 8, the walk 3), or null.</summary>
    public GoalRun? TalkRun => _session.QueryGoals().RunsOf(Hero).FirstOrDefault(IsHeroTalk);

    /// <summary>ARC-DEV-169: the target of the hero's talk run, or null without one.</summary>
    public string? TalkTarget => TalkRun?.Bottom.Target;

    /// <summary>ARC-COMBAT-4100: the hero's fidget run (goal 2) when it is its main run (0x44E830 of the first run), or null.</summary>
    public GoalRun? FidgetRun => _session.QueryGoals().MainRunOf(Hero) is { Bottom.Goal: GoalType.Fidget } held ? held : null;

    /// <summary>The hero's turn run on the table now, or null.</summary>
    public GoalRun? TurnRun => _session.QueryGoals().RunsOf(Hero).FirstOrDefault(IsHeroTurn);

    /// <summary>The hero's walk run on the table now, or null.</summary>
    public GoalRun? WalkRun => _session.QueryGoals().RunsOf(Hero).FirstOrDefault(IsHeroWalk);

    /// <summary>A run of the hero walks by the route follower (a far goal), so the table is asked at every door on the way.</summary>
    public bool FollowsRoute => RouteFrame is not null;

    /// <summary>What the walk by the route follower goes to, when its goal names it (an attack's walk does), or null.</summary>
    public string? RouteTarget => RouteFrame?.Target;

    private GoalFrame? RouteFrame => _session.QueryGoals().RunsOf(Hero).SelectMany(run => run.Frames).FirstOrDefault(frame => (frame.Flags & GoalFrameFlags.RouteFollow) != 0);

    /// <summary>ARC-WORLD-4875 (0x4305D0, run flag 0x80000): whether the hero's walk run is a town-map route travel, whose view follow the run carries (a save keeps it).</summary>
    public bool TravelFollowing => TravelFollows(_session);

    /// <summary>ARC-WORLD-4875: the same answer read from a session's table, without a host (a loaded session has none yet).</summary>
    public static bool TravelFollows(GameSessionOwner session) =>
        session.QueryGoals().RunsOf(Hero).FirstOrDefault(IsHeroWalk) is { } run && (run.Flags & GoalRunFlags.TravelFollow) != 0;

    /// <summary>ARC-WORLD-4875: marks the hero's walk run as a town-map route travel (run flag 0x80000). False without a walk run.</summary>
    public bool MarkTravelFollow() =>
        WalkRun is { } run && (_session.TurnOnRunFlags(run.Handle, GoalRunFlags.TravelFollow) == SessionGoalFailure.None);

    /// <summary>ARC-WORLD-5393: whether the hero's walk run runs: its run flag and, unless an overloaded runner runs on (Original), the load. The body's gait after a walk click is this, not the click's.</summary>
    public bool WalkRunning => WalkRun is { } run && (run.Flags & GoalRunFlags.Running) != 0 && MayTurnRunning;

    /// <summary>ARC-WORLD-5393: whether the hero's main run has the run flag (an object click on a run in progress leaves the flag it has).</summary>
    public bool MainRunFlagged => _session.QueryGoals().MainRunOf(Hero) is { } run && (run.Flags & GoalRunFlags.Running) != 0;

    /// <summary>ARC-WORLD-5393: the body's step skips the load test: only under Original, and only while the hero's main run has the run flag. A run that started overloaded has none, so its body walks whatever gait an
    /// earlier walk left on it.</summary>
    public bool OverloadedRunRunsOn => _session.Rules.Navigation.OverloadedRunnerRunsOn && MainRunFlagged;

    // A found run may be made (or kept) a running one: always in the original, whose load test there is dead code (VG6, WM122); Steamwoven tests the load.
    private bool MayTurnRunning => _session.Rules.Navigation.OverloadedRunnerRunsOn || _viewer.HeroEncumbrance < AiExecutorRules.RunRefusedEncumbrance;

    /// <summary>The destination the hero's walk run goes to, or null without one.</summary>
    public CellCoord? WalkDestination => WalkRun?.Bottom.Tile;

    /// <summary>
    /// The highest priority of what the hero's runs do now (0 without one): what a right release's interrupt asks of them (0x424070 through 0x44E2C0, which reads each run's current goal). A run whose current goal
    /// is a no-interrupt one is left running by every interrupt below level 6 and refuses none, so it counts for nothing (ARC-COMBAT-6690). A walk run whose route no longer follows its destination is ending (its step ends it
    /// within a frame) and counts for nothing (a turn run counts while it is on the table), so a request in that frame does not meet a run that is already gone in effect.
    /// </summary>
    public int HighestPriority => _session.QueryGoals().RunsOf(Hero).Where(Doing).Select(r => GoalDescriptors.Of(r.Top.Goal) is { NoInterrupt: false } goal ? goal.Priority : 0).DefaultIfEmpty(0).Max();

    /// <summary>Whether the hero has a main run (0x423300, <see cref="GoalRunTable.MainRunOf"/>: the bottom goal decides), the same ending walk left out as in <see cref="HighestPriority"/>. An eye candy playing on the hero is an overlay and none.</summary>
    public bool HasMainRun => _session.QueryGoals().RunsOf(Hero).Any(r => GoalDescriptors.Of(r.Bottom.Goal) is not { NoInterrupt: true } && Doing(r));

    // A walk run the table steps counts while it is on the table; one that hands its goal to the route follower (a far goal) counts while the route follows it (ARC-DEV-149).
    // A far walk a Shift click stopped (run flag 0x100) has no route any more and counts until its last tile ends, as a near walk does.
    // ARC-DEV-311: a town route holds several walk goals; the goal the route follower holds is the one that carries the flag, whichever frame it is.
    private bool Doing(GoalRun run) => !IsHeroWalk(run) || run.Frames.FirstOrDefault(f => (f.Flags & GoalFrameFlags.RouteFollow) != 0) is not { } far || (run.Flags & GoalRunFlags.NoWalk) != 0 || far.Tile is { } destination && _viewer.Walking(destination);

    /// <summary>
    /// The walk starter for a tile click (0x433640, or the run starter 0x433C80 when the always-run rule makes the hero a runner), GT14: the movement gate first; then a run of the hero that walks
    /// (goals 3, 4 and their aliases, <see cref="GoalRunTable.RunRunningGoal"/>; Steamwoven looks past the glow of a kept spell, <c>CombatAnomalyProfile.OverlayHidesRun</c>) is retargeted in place, and a run click turns its run flag on, also on the run's own tile, while a walk click leaves the flag as it is (ARC-WORLD-5393, VG4, VG6);
    /// otherwise a new run starts after the level-3 interrupt of every run of the hero (a refusal of a
    /// priority-4 or -5 run stops the start). The ends of the runs the start interrupted need no route stop: the caller sets the route's goal itself.
    /// <paramref name="held"/> (ARC-DEV-147, S10c, GT109/GT111): the walk is a repeat of a held input. The run it found or started is marked as a flight (0x400, the original's mark of its held-button repeats), whether it was
    /// retargeted, kept (a repeat on the run's own tile re-marks it) or newly started, and the planner then plans every segment of the run as a straight line. The original's first press of a held button marks nothing;
    /// the stick has no first press that picks a tile, so its first request is already marked (Steamwoven's decision). The mark is the hero's walk run's only: the original's stale-handle slip (a refused starter
    /// marks the last run any start or find touched, GT109) is not modelled.
    /// <paramref name="slows"/>: the walk under way loses its run flag, the walk of a stick that chose to walk (<see cref="WalkRequest.Runs"/>). The original has no such request.
    /// </summary>
    [OriginalFunction(0x433C80, OriginalFunctionScope.Partial)]
    public HeroWalkRunResult Walk(CellCoord destination, bool run, bool held = false, bool slows = false)
    {
        if (!_viewer.MayStart()) return HeroWalkRunResult.Refused;
        var goal = run ? GoalType.RunToTile : GoalType.MoveToTile;
        if (_session.QueryGoals().RunRunningGoal(Hero, goal, _session.Rules.Combat.OverlayHidesRun) is { } running)
        {
            // The retarget in place: the run keeps its handle, its flags and its frames; only the bottom destination, the replan flag and (a run click) the run flag change.
            var retarget = _session.RetargetGoal(running.Handle, destination);
            var retargeted = retarget.Outcome switch
            {
                GoalRetargetOutcome.Retargeted => HeroWalkRunResult.Retargeted,
                GoalRetargetOutcome.Unchanged => HeroWalkRunResult.Unchanged,
                _ => HeroWalkRunResult.Refused,
            };
            // ARC-WORLD-5393 (0x433DEA): the found run runs from now on, the same tile included; a walk click (0x433640) touches no flag.
            if (run && retargeted != HeroWalkRunResult.Refused && MayTurnRunning) _session.TurnOnRunFlags(running.Handle, GoalRunFlags.Running);
            if (slows && retargeted != HeroWalkRunResult.Refused) _session.SlowRun(running.Handle);
            // (The mark is refused only inside a table pass or a goal step, where this starter is never called from; the next repeat marks it again.)
            if (held && retargeted != HeroWalkRunResult.Refused) _session.TurnOnRunFlags(running.Handle, GoalRunFlags.Flight);
            return retargeted;
        }
        var request = new GoalStartRequest(Hero, run ? GoalStarters.Run : GoalStarters.Walk, new GoalFrame(goal, tile: destination),
            (run ? GoalRunFlags.Running : GoalRunFlags.None) | (held ? GoalRunFlags.Flight : GoalRunFlags.None));
        SessionGoalStartResult started;
        _requesting = true;
        try
        {
            started = StartHeroGoal(request, _ports);
            foreach (var end in started.Ended) EndNodes(end);
        }
        finally { _requesting = false; }
        return started.Started ? HeroWalkRunResult.Started : HeroWalkRunResult.Refused;
    }

    /// <summary>The step onto <paramref name="tile"/> that the hero's walk waits for ends in <paramref name="ms"/> real milliseconds: the walk looks again then. Nothing happens when it waits for something else.</summary>
    public void StepEndsIn(CellCoord tile, int ms)
    {
        if (WalkRun is { Top: { Goal: GoalType.AttemptMove, PathIndex: > 0 } top } run && top.PathIndex <= top.Path.Length && top.Path[top.PathIndex - 1] == tile) _session.PaceGoalStep(run.Handle, ms);
    }

    // The tile of the walk the route follower may hold now: the frame handed to it (a far goal), else the top walk goal, else the bottom's.
    private static CellCoord? RouteLeg(GoalRun run) =>
        (run.Frames.FirstOrDefault(f => (f.Flags & GoalFrameFlags.RouteFollow) != 0) ?? run.Frames.LastOrDefault(f => f.Goal is GoalType.MoveToTile or GoalType.RunToTile) ?? run.Bottom).Tile;

    /// <summary>
    /// ARC-DEV-311 (WM108, 0x433A00 in single player, GT14): one further waypoint of the town route. The route is <b>one run</b> of the table: the first waypoint's walk is the ground click's (<see cref="Walk"/>), and every
    /// further waypoint is a goal-3 walk put at the bottom of that run (0x44DBE0 through 0x44D9B0, <see cref="GameSessionOwner.InsertGoalAtBottom"/>), so the walks play in order, the one that arrives pops and the next one
    /// plans from where the hero stands. The finder takes the hero's walk run by goal 3 (aliases 7 and 4, so a running first waypoint is found too, the run keeps its gait); a bottom walk that already goes to the tile
    /// changes nothing. The original's finder sees only the hero's first run (GS4): an overlay in a lower slot, the glow of a kept spell, hides the walk run, and the caller then starts a fresh walk; Steamwoven looks past it (<c>CombatAnomalyProfile.OverlayHidesRun</c>). The gait is the run's; <paramref name="run"/> (the always-run rule at this waypoint) takes the original's path for a runner, 0x434030, which turns the
    /// found run's run flag on, the same tile included (ARC-WORLD-5393, WM122: with no load test in the original, <c>NavigationRuleProfile.OverloadedRunnerRunsOn</c>).
    /// </summary>
    [OriginalFunction(0x433A00, OriginalFunctionScope.Partial)]
    [OriginalFunction(0x434030, OriginalFunctionScope.Partial)]
    public HeroWalkAppendResult AppendWalk(CellCoord destination, bool run = false)
    {
        if (!_viewer.MayStart()) return HeroWalkAppendResult.Refused;
        if (_session.QueryGoals().RunRunningGoal(Hero, GoalType.MoveToTile, _session.Rules.Combat.OverlayHidesRun) is not { } running) return HeroWalkAppendResult.NoRun;
        if (run && MayTurnRunning) _session.TurnOnRunFlags(running.Handle, GoalRunFlags.Running);
        if (running.Bottom.Tile == destination) return HeroWalkAppendResult.Same;
        if (running.Frames.Count(f => f.Goal is GoalType.MoveToTile or GoalType.RunToTile) >= GoalRun.MaxFrames - 1) return HeroWalkAppendResult.StackFull;
        var inserted = _session.InsertGoalAtBottom(running.Handle, new GoalFrame(GoalType.MoveToTile, tile: destination));
        if (inserted.Inserted) return HeroWalkAppendResult.Appended;
        return inserted.Outcome == GoalInsertOutcome.StackFull ? HeroWalkAppendResult.StackFull : HeroWalkAppendResult.Refused;
    }

    /// <summary>
    /// ARC-DEV-169 (MIG13 S11a, GS26 and GS27): the object click's talk goal: the hero's click builds goal 21 itself, calling no starter and passing no start gate, but the viewer's movement gate (the hero can act, and in a round holds the
    /// turn) stands before it. The goal starts through the generic starter 0x44D4E0 (a level-3 interrupt of every run of the hero, its own priority 3; a talk run that is on already ends and the new one starts, GS27's
    /// "a repeated order restarts it"). <paramref name="run"/> sets the run flag (running is turned on by the always-run rule, GS27). False when the gate or a run's refusal (a spell attempt) stopped it.
    /// </summary>
    public bool MayTalk => _viewer.MayStart();

    public bool Talk(string target, bool run, bool noWalk = false)
    {
        if (!MayTalk) return false;
        var request = new GoalStartRequest(Hero, GoalStarters.Generic, new GoalFrame(GoalType.Talk, target), (run ? GoalRunFlags.Running : GoalRunFlags.None) | (noWalk ? GoalRunFlags.NoWalk : GoalRunFlags.None));
        var started = StartHeroGoal(request, _ports);
        // A walk, an approach or a turn this start interrupted is over: its end node stops the route (the talk's own approach sets its own).
        foreach (var end in started.Ended) EndNodes(end, "ROUTE_REPLACED_BY_TALK");
        return started.Started;
    }

    private static GoalType ClickGoalType(HeroClickGoal goal) => goal switch
    {
        HeroClickGoal.Talk => GoalType.Talk,
        HeroClickGoal.UseObject => GoalType.UseObject,
        HeroClickGoal.UseContainer => GoalType.UseContainer,
        HeroClickGoal.Pickup => GoalType.PickupItem,
        HeroClickGoal.Attack => GoalType.Attack,
        HeroClickGoal.AttemptAttack => GoalType.AttemptAttack,
        _ => GoalType.ThrowItem,
    };

    /// <summary>
    /// ARC-COMBAT-1949 (VC62): what the click's start branch (0x54ED30) reads of the hero's runs for a goal it is about to start: whether an equal goal is queued (0x44E6F0: the bottom goal of a run of the hero is the goal or its
    /// alias, the same objects), the main run's (0x423300) current-goal index and whether its top goal is 1 or 2 (0x4373F0), and whether the hero's first run is its main run with the fidget as bottom goal (0x44E830).
    /// <paramref name="goal"/> is the click's goal, or <see cref="HeroClickGoal.None"/> for a throw of <paramref name="item"/>.
    /// </summary>
    public HeroStartContext StartContext(HeroClickGoal goal, string? target, string? item = null)
    {
        var table = _session.QueryGoals();
        var equal = table.EqualGoalQueued(Hero, new GoalFrame(ClickGoalType(goal), target) { Item = item }) is not null;
        if (table.MainRunOf(Hero) is not { } main) return new(equal, 0, false, false);
        var first = table.FirstRunOf(Hero);
        return new(equal, main.Depth - 1, main.Top.Goal is GoalType.AnimateLoop or GoalType.Fidget, first is not null && first.Handle == main.Handle && main.Bottom.Goal == GoalType.Fidget);
    }

    /// <summary>
    /// ARC-COMBAT-1949 (VC62): a click's goal queued beneath the hero's main run (0x44DBE0 through 0x44D9B0, as <see cref="QueueCast"/> queues a cast): the goal's frame goes to the bottom of the run's stack, so the table plays it when
    /// the goals above have popped; the run, its flags and its pending step stay. False when the hero has no main run or the table refused (eight goals, the run being stepped).
    /// </summary>
    public bool QueueGoal(HeroClickGoal goal, string target)
    {
        if (_session.QueryGoals().MainRunOf(Hero) is not { } main) return false;
        return _session.InsertGoalAtBottom(main.Handle, new GoalFrame(ClickGoalType(goal), target)).Inserted;
    }

    /// <summary>Whether the hero's attack run holds another attack goal beneath the one playing (a repeated click queued under it, ARC-COMBAT-1949): the viewer's attack stays for it.</summary>
    public bool AttackQueuedBeneath => AttackRun is { } run && run.Frames.Any(f => !ReferenceEquals(f, run.Top) && f.Goal is GoalType.Attack or GoalType.AttemptAttack);

    /// <summary>
    /// ARC-COMBAT-1949 (VC62): the click's run flags on the hero's existing main run, where the click added nothing (label 0x54FB19): Shift (0x436C50) turns on the no-walk flag 0x100 and no running; otherwise running 0x40
    /// (0x436AB0), refused at encumbrance 4 or more (0x45F790); a use goal (38, 81) turns on 0x4000 as well (0x436ED0). The ORed flags are all the table keeps; a walk under way stops at its next step by the walk step's own
    /// reading of 0x100 (0x42E9B0, GT148/GT213; ARC-COMBAT-2561: <see cref="AiExecutorReason.NoWalkStep"/>). No-op with no main run in the table.
    /// </summary>
    public void ApplyClickFlags(bool shift, bool nearOccupied)
    {
        if (_session.QueryGoals().MainRunOf(Hero) is not { } main) return;
        var flags = shift ? GoalRunFlags.NoWalk : _viewer.HeroEncumbrance < AiExecutorRules.RunRefusedEncumbrance ? GoalRunFlags.Running : GoalRunFlags.None;
        if (nearOccupied) flags |= GoalRunFlags.NearOccupied;
        if (flags != GoalRunFlags.None) _session.TurnOnRunFlags(main.Handle, flags);
    }

    /// <summary>
    /// ARC-DEV-174 (MIG13 S11b, GS26 and GS27): the object click's use goal 38 (<paramref name="container"/>: 81), started as the talk is (<see cref="Talk"/>): the movement gate, the generic starter 0x44D4E0 (a level-3 interrupt of the
    /// hero's runs, so a repeated click restarts the run), the run flag on (<paramref name="run"/>), 0x4000 always and the no-walk flag 0x100 when <paramref name="noWalk"/> (ARC-COMBAT-1948). The goal's frame carries the target; node 1 writes the range. False when the gate or a run's refusal stopped it.
    /// </summary>
    public bool Use(string target, bool container, bool run, bool noWalk = false)
    {
        if (!MayTalk) return false;
        // ARC-COMBAT-1948 (0x436ED0, 0x436C50): the click's use goals always carry run flag 0x4000, and Shift adds the no-walk flag 0x100 (no running then).
        var request = new GoalStartRequest(Hero, GoalStarters.Generic, new GoalFrame(container ? GoalType.UseContainer : GoalType.UseObject, target), GoalRunFlags.NearOccupied | (run ? GoalRunFlags.Running : GoalRunFlags.None) | (noWalk ? GoalRunFlags.NoWalk : GoalRunFlags.None));
        var started = StartHeroGoal(request, _ports);
        foreach (var end in started.Ended) EndNodes(end, "ROUTE_REPLACED_BY_USE");
        return started.Started;
    }

    /// <summary>The door goal 11 at a door the hero stands before, started as a use is (<see cref="Use"/>), with neither a walk nor a turn: what the original's walk pushes on its next step (0x4284F0). False when the gate or a run's refusal stopped it.</summary>
    public bool OpenDoor(string door)
    {
        if (!MayTalk) return false;
        var started = StartHeroGoal(new(Hero, GoalStarters.Generic, AiExecutorRules.OpenDoorFrame(door)), _ports);
        foreach (var end in started.Ended) EndNodes(end, "ROUTE_REPLACED_BY_USE");
        return started.Started;
    }

    /// <summary>
    /// ARC-DEV-175 (MIG13 S11c, GS26 and GS27): the object click's pickup goal 15, started as the talk and the use are (<see cref="Talk"/>): the movement gate, the generic starter 0x44D4E0 (a level-3 interrupt of the hero's
    /// runs, so a repeated click restarts the run), the run flag on. False when the gate or a run's refusal stopped it.
    /// </summary>
    public bool Pickup(string target, bool run, bool noWalk = false)
    {
        if (!MayTalk) return false;
        var request = new GoalStartRequest(Hero, GoalStarters.Generic, new GoalFrame(GoalType.PickupItem, target), (run ? GoalRunFlags.Running : GoalRunFlags.None) | (noWalk ? GoalRunFlags.NoWalk : GoalRunFlags.None));
        var started = StartHeroGoal(request, _ports);
        foreach (var end in started.Ended) EndNodes(end, "ROUTE_REPLACED_BY_PICKUP");
        return started.Started;
    }

    /// <summary>
    /// ARC-DEV-181 (MIG13 S12a, GS26 and GS27): the object click's attack goal 18, started as the talk, the use and the pickup are (<see cref="Talk"/>): the movement gate, the generic starter 0x44D4E0 (a level-3 interrupt of the
    /// hero's runs), the run flag on. The goal's frame carries the target; the hit aim is the viewer's. False when the gate or a run's refusal stopped it.
    /// </summary>
    public bool Attack(string target, bool run)
    {
        if (!MayTalk) return false;
        var request = new GoalStartRequest(Hero, GoalStarters.Generic, new GoalFrame(GoalType.Attack, target), run ? GoalRunFlags.Running : GoalRunFlags.None);
        var started = StartHeroGoal(request, _ports);
        foreach (var end in started.Ended) EndNodes(end, "ROUTE_REPLACED_BY_ATTACK");
        return started.Started;
    }

    /// <summary>
    /// ARC-DEV-270: the attempt attack goal 19 of a click with Shift (GS26, GS27): the same start as <see cref="Attack"/> (the movement gate, the generic starter at level 3), the frame goal 19 and the run flag 0x100 in place of the run flag 0x40
    /// (the walk step answers 0 at once, so the hero swings from where it stands and the approach of node 7 of goal 18 finds no way). False when the gate or a run's refusal stopped it.
    /// </summary>
    public bool AttemptAttack(string target)
    {
        if (!MayTalk) return false;
        var request = new GoalStartRequest(Hero, GoalStarters.Generic, new GoalFrame(GoalType.AttemptAttack, target), GoalRunFlags.NoWalk);
        var started = StartHeroGoal(request, _ports);
        foreach (var end in started.Ended) EndNodes(end, "ROUTE_REPLACED_BY_ATTACK");
        return started.Started;
    }

    /// <summary>
    /// ARC-DEV-182 (MIG13 S12b, TT2): the throw goal 37 of a held item, started by the game-view press as the clicks' goals are (<see cref="Talk"/>): the movement gate, the generic starter (a level-3 interrupt of the hero's runs), no
    /// run flag. The frame carries the item and the pressed tile. False when the gate or a run's refusal stopped it.
    /// </summary>
    public bool Throw(string item, CellCoord tile, int? count = null)
    {
        if (!MayTalk) return false;
        // ARC-DEV-317 (MIG14 S9b): the units of a lifted stack (the cursor's count) ride in the frame's count (0: not a stack), so a save keeps a partial lift; the throw's nodes do not read it.
        var request = new GoalStartRequest(Hero, GoalStarters.Generic, new GoalFrame(GoalType.ThrowItem, tile: tile) { Item = item, Count = count is > 0 ? count.Value : 0 });
        var started = StartHeroGoal(request, _ports);
        foreach (var end in started.Ended) EndNodes(end, "ROUTE_REPLACED_BY_THROW");
        return started.Started;
    }

    /// <summary>
    /// ARC-DEV-183 (MIG13 S12c): the casting goal 26 for the magic run the cast host built. The starter 0x455C30 calls no gate; the generic starter interrupts at the goal's own priority (3), so a cast replaces the walk. False when a run's refusal stopped it.
    /// </summary>
    public bool Cast(int run, string? target)
    {
        var request = new GoalStartRequest(Hero, GoalStarters.Generic, new GoalFrame(GoalType.CastSpell, target) { SpellRun = run });
        var started = StartHeroGoal(request, _ports);
        foreach (var end in started.Ended) EndNodes(end, "ROUTE_REPLACED_BY_CAST");
        return started.Started;
    }

    /// <summary>
    /// ARC-DEV-318 (MIG14 S9c): a cast queued beneath the playing one (0x455C30's queue branch, 0x44D9B0), as the AI host queues an NPC's: the casting goal 26 for the run goes to the bottom of the hero's casting run, so the
    /// table plays it when the goals above it have popped (0x423D10 restarts it at its first node) and a save holds it with the run. A frame below the top for the same run (its slot freed and taken again, QC6) is replaced.
    /// <see cref="SessionGoalFailure.NoRun"/> when the hero has no casting run; the table's refusal otherwise (eight goals, the run being stepped).
    /// </summary>
    public SessionGoalFailure QueueCast(int run, string? target)
    {
        if (CastRun is not { } held) return SessionGoalFailure.NoRun;
        var frames = held.Frames.RemoveAll(f => !ReferenceEquals(f, held.Top) && f.SpellRun == run && f.Goal == GoalType.CastSpell)
            .Insert(0, new GoalFrame(GoalType.CastSpell, target) { SpellRun = run });
        return _session.ReplaceGoalFrames(held.Handle, frames);
    }

    private static GoalRunFlags RunFlag(bool run) => run ? GoalRunFlags.Running : GoalRunFlags.None;

    /// <summary>
    /// ARC-DEV-184 (MIG13 S12d, GT141): the skill goal 33 for a pick pocket, as the starter 0x4350F0 builds it (the victim, the item, skill 5, the plant flag, the run flag by the always-run rule): the movement gate, the generic
    /// starter (a level-3 interrupt of the hero's runs). False when the gate or a run's refusal stopped it.
    /// </summary>
    public bool PickPocket(string victim, string item, bool plant, bool run = false)
    {
        if (!MayTalk) return false;
        var frame = new GoalFrame(GoalType.UseSkill, victim) { Item = item, Skill = AiExecutorRules.PickpocketSkill, Flags = plant ? GoalFrameFlags.Plant : GoalFrameFlags.None };
        var started = StartHeroGoal(new GoalStartRequest(Hero, GoalStarters.Generic, frame, RunFlag(run)), _ports);
        foreach (var end in started.Ended) EndNodes(end, "ROUTE_REPLACED_BY_SKILL");
        return started.Started;
    }

    /// <summary>ARC-DEV-185 (MIG13 S12e): the skill goal 33 for a lock pick, where the original's press of lockpicks starts goal 40 (0x4352C0: the portal, the lockpicks, the skill, the run flag by the always-run rule): the movement gate, the generic starter. False when the gate or a run's refusal stopped it.</summary>
    public bool PickLock(string portal, string item, bool run = false)
    {
        if (!MayTalk) return false;
        var frame = new GoalFrame(GoalType.UseSkill, portal) { Item = item, Skill = AiExecutorRules.PickLocksSkill };
        var started = StartHeroGoal(new GoalStartRequest(Hero, GoalStarters.Generic, frame, RunFlag(run)), _ports);
        foreach (var end in started.Ended) EndNodes(end, "ROUTE_REPLACED_BY_SKILL");
        return started.Started;
    }

    /// <summary>
    /// ARC-DEV-365 (T-g, ledger IA8, IA11): the item use goal 39 (<paramref name="target"/> an object) or 41 (a tile) the item cursor's apply starts: the movement gate, the generic starter (a level-3 interrupt of the hero's runs),
    /// the run flag 0x4000 (the starter 0x435450 always sets it), the run flag when the press runs, and the no-walk flag 0x100 for a goal 39 started with Shift (out of reach the item is not used, IA8 and R6302). <paramref name="skill"/>: a healing kit on somebody else, the original's
    /// skill goal 33, whose frame names the healing skill. False when the gate or a run's refusal stopped it.
    /// </summary>
    public bool UseItem(string item, string target, bool run, bool noWalk, bool skill = false)
    {
        if (!MayTalk) return false;
        var flags = GoalRunFlags.NearOccupied | (run ? GoalRunFlags.Running : GoalRunFlags.None) | (noWalk ? GoalRunFlags.NoWalk : GoalRunFlags.None);
        var started = StartHeroGoal(new GoalStartRequest(Hero, GoalStarters.Generic, new GoalFrame(GoalType.UseItem, target) { Item = item, Skill = skill ? AiPassChoice.HealSkill : null }, flags), _ports);
        foreach (var end in started.Ended) EndNodes(end, "ROUTE_REPLACED_BY_ITEM_USE");
        return started.Started;
    }

    /// <summary>ARC-DEV-365: goal 41 for a trap device on a tile (ledger IA9, IA11): the starter 0x4355F0 sets no run flags, so the hero walks; Steamwoven runs by the always-run rule (<c>NavigationRuleProfile.TileUseWalks</c>).</summary>
    [OriginalFunction(0x4355F0, OriginalFunctionScope.Partial)]
    public bool UseItemOnTile(string item, CellCoord tile, bool run = false)
    {
        if (!MayTalk) return false;
        var started = StartHeroGoal(new GoalStartRequest(Hero, GoalStarters.Generic, new GoalFrame(GoalType.UseItemOnTile, tile: tile) { Item = item }, RunFlag(run && !_session.Rules.Navigation.TileUseWalks)), _ports);
        foreach (var end in started.Ended) EndNodes(end, "ROUTE_REPLACED_BY_ITEM_USE");
        return started.Started;
    }

    /// <summary>ARC-DEV-184: the hero's skill run ends (a cancel): the run is killed and the walk it pushed stops. False when there was none.</summary>
    public bool EndSkill(string why)
    {
        GoalRun? found;
        try { found = SkillRun; }
        catch (ObjectDisposedException) { return false; } // a replaced session
        if (found is not { } run) return false;
        var change = _session.KillGoal(run.Handle);
        foreach (var step in change.Steps)
            if (step.Ended is { } end) EndNodes(end, why);
        return true;
    }

    /// <summary>ARC-DEV-183: the hero's casting run ends (a cancel, a map change): the run is killed and its end node runs. False when there was none.</summary>
    public bool EndCast(string why)
    {
        GoalRun? found;
        try { found = CastRun; }
        catch (ObjectDisposedException) { return false; } // a replaced session
        if (found is not { } run) return false;
        var change = _session.KillGoal(run.Handle);
        foreach (var step in change.Steps)
            if (step.Ended is { } end) EndNodes(end, why);
        return true;
    }

    /// <summary>ARC-DEV-182: the hero's throw run ends (a cancel before the throw landed): the run is killed. False when there was none.</summary>
    public bool EndThrow(string why)
    {
        GoalRun? found;
        try { found = ThrowRun; }
        catch (ObjectDisposedException) { return false; } // a replaced session
        if (found is not { } run) return false;
        var change = _session.KillGoal(run.Handle);
        foreach (var step in change.Steps)
            if (step.Ended is { } end) EndNodes(end, why);
        return true;
    }

    /// <summary>ARC-DEV-181: the hero's attack run ends (a cancel: a new click, the stick, a window, the hero down): the run is killed and its walk's route stops. False when there was none.</summary>
    public bool EndAttack(string why)
    {
        GoalRun? found;
        try { found = AttackRun; }
        catch (ObjectDisposedException) { return false; } // a replaced session: nothing of it is left to end
        if (found is not { } run) return false;
        var change = _session.KillGoal(run.Handle);
        foreach (var step in change.Steps)
            if (step.Ended is { } end) EndNodes(end, why);
        return true;
    }

    /// <summary>ARC-DEV-175: the hero's pickup run ends (a cancel of the old walk-to-pick-up intent): the run is killed and its walk's route stops. False when there was none.</summary>
    public bool EndPickup(string why)
    {
        GoalRun? found;
        try { found = PickupRun; }
        catch (ObjectDisposedException) { return false; } // a replaced session: nothing of it is left to end
        if (found is not { } run) return false;
        var change = _session.KillGoal(run.Handle);
        foreach (var step in change.Steps)
            if (step.Ended is { } end) EndNodes(end, why);
        return true;
    }

    /// <summary>ARC-DEV-174: the hero's use run ends (a cancel of the old walk-to-use intent): the run is killed and its walk's route stops. False when there was none.</summary>
    public bool EndUse(string why)
    {
        GoalRun? found;
        try { found = UseRun; }
        catch (ObjectDisposedException) { return false; } // a replaced session: nothing of it is left to end
        if (found is not { } run) return false;
        var change = _session.KillGoal(run.Handle);
        foreach (var step in change.Steps)
            if (step.Ended is { } end) EndNodes(end, why);
        return true;
    }

    /// <summary>ARC-DEV-169: the hero's talk run ends (a cancel of the old approach intent: a quick load, the hero down, a stick, a reset): the run is killed and its walk's route stops. False when there was none.</summary>
    public bool EndTalk(string why)
    {
        GoalRun? found;
        try { found = TalkRun; }
        catch (ObjectDisposedException) { return false; } // a replaced session: nothing of it is left to end
        if (found is not { } run) return false;
        var change = _session.KillGoal(run.Handle);
        foreach (var step in change.Steps)
            if (step.Ended is { } end) EndNodes(end, why);
        return true;
    }

    /// <summary>
    /// ARC-DEV-147: the stick is released and the held walk ends where the hero is (Steamwoven's decision: the original's button release changes nothing and the hero walks on to the last tile, GT112, which a stick cannot ask).
    /// The hero's runs are interrupted at level 3 as a new ordinary action would (<see cref="Interrupt"/>): the walk run's end node stops the route, whose step under way still finishes at its cell centre. False when
    /// the hero has no walk run, or when a run of priority 4 or 5 (a spell attempt) refused the interrupt.
    /// </summary>
    public bool EndHeldWalk(string why) => WalkRun is not null && Interrupt(GoalInterruptRules.OrdinaryActions, why);

    /// <summary>
    /// The rotate starter (0x433440, GT100) once its gates passed (the viewer's request host decides them): goal 53 starts through 0x44D4E0, a level-2 interrupt of every run of the hero (its own priority,
    /// GS12), its target rotation in the frame; false when a run refuses it (a spell attempt) or the table cannot take it. The goal's first step comes 5 ms later (GS7).
    /// </summary>
    public bool Turn(int rotation)
    {
        var request = new GoalStartRequest(Hero, GoalStarters.Generic, new GoalFrame(GoalType.Rotate) { Rotation = rotation & 7 });
        var started = StartHeroGoal(request, _ports);
        // A walk this start interrupted is over (the turn asks nothing of the route's goal): its end node stops the route.
        foreach (var end in started.Ended) EndNodes(end, "ROUTE_STOPPED_BY_TURN");
        return started.Started;
    }

    /// <summary>
    /// The level-3 interrupt of every run of the hero (0x424070, GS17): the right button's release, a new ordinary action. The first refusal (a spell attempt of priority 4 or 5) stops it and
    /// answers false; an ended walk's end node stops the route. True when nothing refused.
    /// </summary>
    public bool Interrupt(int level, string why)
    {
        var change = _session.InterruptGoals(Hero, level);
        foreach (var step in change.Steps)
            if (step.Ended is { } end) EndNodes(end, why);
        return change.Failure == SessionGoalFailure.None && change.Succeeded;
    }

    /// <summary>
    /// ARC-DEV-302 (GT146, GT147, GT153): an ObjFlag component set entangled or paralysed on the hero: its runs whose bottom goal is 3 (a walk) or whose current goal is 61 are interrupted
    /// at level 6 (0x44E4D0 with the author −1), each with its end nodes (a walk's stops the route at the cell it is walking to). The hero's table has no goal 61: its walks that are goal 61 in the original end the same way
    /// (<see cref="AiExecutorRules.HeroWalksByGoal61"/>, ledger R6267). A run (goal 4) is not ended here: its next step is refused. Answers how many runs ended.
    /// A spell that moves the hero ends the same runs (0x424070, level 5) with no hold on him (<paramref name="held"/> false): then nobody is told that he cannot move.
    /// </summary>
    public int InterruptForHold(bool held = true)
    {
        var ended = 0;
        var goals = _session.QueryGoals();
        var ranged = _session.QueryHeroAttack()?.RangedPath == true;
        foreach (var run in HoldInterrupt.Runs(goals, Hero).Union(goals.RunsOf(Hero).Where(r => !r.Done && AiExecutorRules.HeroWalksByGoal61(r, ranged))).ToArray())
        {
            var change = _session.InterruptGoal(run.Handle, GoalInterruptRules.MaxLevel);
            foreach (var step in change.Steps)
                if (step.Ended is { } end) EndNodes(end, "HOLD");
            if (!change.Succeeded) continue;
            ended++;
            if (IsHeroAttack(run) && run.Bottom.Target is { } attacked) _viewer.AttackEnds(attacked, held ? AiExecutorReason.StepHeld : AiExecutorReason.StepBlocked);
            else if (held) TellHeld(run);
        }
        if (ended > 0) _viewer.HeroBreaksJump();
        return ended;
    }

    /// <summary>
    /// The end nodes of an ended run of the hero (a start's interrupt, a right release, a round's sweep, a map's close, the session's own end): a walk run's end node stops the route that still follows its destination
    /// (the route is the walk's feet, so the hero stops at the cell it is walking to). A walk this host's own start ended asks nothing of the route (the caller sets the next goal).
    /// </summary>
    public void EndNodes(GoalRunEnd end, string? why = null)
    {
        ArgumentNullException.ThrowIfNull(end);
        // ARC-DEV-287: the hero can own a knockback run (goal 43, pushed 64); a start, an interrupt or a close that ends it through this host hands the end to the knockback host, as the AI host does.
        if (AiExecutorRules.IsKnockbackRunGoal(end.Run.Bottom.Goal)) { KnockbackEnds?.Invoke(end); return; }
        if (end.Kind == GoalEndKind.Finished) return;
        // ARC-RENDER-5593 (WO4, WO7): the end nodes of an interrupted run write the hero's pixel offset 0, 0 (none runs at a reset or for a killed run).
        if (end.Kind == GoalEndKind.Interrupted && end.Run.Frames.Any(f => AiExecutorRules.CentresAtEnd(f.Goal))) _viewer.HeroCentres();
        // ARC-DEV-187: a stun cut short (a knock-down, a death, a reset) still clears the stunned bit (the stun goal's end node).
        if (IsHeroStun(end.Run)) { _viewer.HeroStunEnds(); return; }
        if (IsHeroFidget(end.Run)) { _viewer.HeroFidgetEnds(); return; }
        // ARC-DEV-189: a knock-down cut short (dying, a reset, a quick load) releases the forced fall (an unconscious or dead hero lies by its life state).
        if (IsHeroDown(end.Run)) { if (end.Run.Bottom.Goal == GoalType.KnockDown) _viewer.HeroFalls(false); return; }
        // The rotate goal's end node snaps the facing to the target, even when the run was interrupted (GT102): the walk that interrupted it draws its own facing after.
        if (IsHeroTurn(end.Run)) { _viewer.SnapFacing(end.Run.Bottom.Rotation); return; }
        // ARC-DEV-182: a throw interrupted before it landed leaves the item in the pack (the pose is cleared); one that ended on its own already said so.
        if (IsHeroThrow(end.Run)) { if (end.Run.Bottom.Item is { } thrown) _viewer.HeroThrowEnds(thrown, AiExecutorReason.ActionRefused); return; }
        // ARC-DEV-183: a cast cut before it ended frees its magic run through the end node (the viewer ignores a run whose goal already ended); ARC-DEV-318: the playing cast is the top (the queued ones are beneath it, dropped with it).
        if (IsHeroCast(end.Run)) { if (end.Run.Top.SpellRun is { } cut) _viewer.HeroCastInterrupted(cut, why ?? "interrupted"); return; }
        // ARC-DEV-311: a town route run holds several walks, and the route follower holds the leg under way (the frame with the route-follow flag, else the top walk), not the bottom, the last waypoint.
        if (!_requesting && IsHeroWalk(end.Run) && RouteLeg(end.Run) is { } destination) _viewer.StopWalking(destination, why ?? "ROUTE_STOPPED_BY_GOAL_END");
        // A talk run that walked (goal 8 pushed the walk 3 to a cell next to the target): its walk's route stops with it.
        else if (!_requesting && (IsHeroTalk(end.Run) || IsHeroUse(end.Run) || IsHeroItemUse(end.Run) || IsHeroPickup(end.Run) || IsHeroAttack(end.Run) || IsHeroSkill(end.Run)) && end.Run.Frames.FirstOrDefault(f => f.Goal is GoalType.MoveToTile or GoalType.RunToTile)?.Tile is { } walked)
            _viewer.StopWalking(walked, why ?? "ROUTE_STOPPED_BY_GOAL_END");
    }

    /// <summary>The runs the host drops with the view (a quick load, a replaced session, the map shown elsewhere): the hero's runs end at level 6 and the route stops with them.</summary>
    public void LoseAll(string why)
    {
        try
        {
            var change = _session.InterruptGoals(Hero, GoalInterruptRules.MaxLevel);
            foreach (var step in change.Steps)
                if (step.Ended is { } end) EndNodes(end, why);
        }
        catch (ObjectDisposedException) { /* a replaced session: nothing of it is left to end */ }
    }

    /// <inheritdoc />
    public SessionGoalStepAnswer StepGoal(GoalRun run, FrameClocks clocks)
    {
        ArgumentNullException.ThrowIfNull(run);
        _restartAfterStep = false;
        var answer = StepHeroGoal(run);
        // ARC-RENDER-5593 (WO7): the end of the hero's stun, get-up or fidget writes its pixel offset 0, 0; the walk stepper's goals write it as they end (WalkPorts).
        if (answer.NextDelayMs is null && run.Bottom.Goal is GoalType.AnimateStunned or GoalType.GetUp or GoalType.Fidget) _viewer.HeroCentres();
        // ARC-DEV-272 (TH8): the stepper's end of a hero run (a finish, an end step or a kill; not the node limit, an overflow or a goal no hero machine steps) calls the idle restart for the hero.
        if (answer.NextDelayMs is null && _restartAfterStep) _viewer.IdleRestart(run.Handle);
        return answer;
    }

    // Set by the step of a run that ended in the stepper's way (the idle restart follows it).
    private bool _restartAfterStep;

    private SessionGoalStepAnswer StepHeroGoal(GoalRun run)
    {
        if (IsHeroTurn(run))
        {
            Steps++; _restartAfterStep = true;
            return StepTurn(run);
        }
        // ARC-DEV-187: a stun whose animation (23) cannot start ends at its first step, as an NPC's does (goal-table.md §4): its end clears the stunned bit.
        // ARC-COMBAT-1741: the stun nodes run over the hero body's stunned ART, so the stun lasts its frames and counts its plays out; a body with no such ART still ends it at once.
        if (IsHeroStun(run))
        {
            Steps++;
            if (!_viewer.HeroLosesStun() && _viewer.StepHeroStun(run) is { NextDelayMs: not null } playing) return playing;
            _restartAfterStep = true; _viewer.HeroStunEnds();
            return SessionGoalStepAnswer.End;
        }
        // ARC-COMBAT-3979: the hero's timed random fidget plays over the AI host's nodes; its end is the stepper's, so the idle restart follows it (ATB23).
        if (IsHeroFidget(run))
        {
            Steps++;
            if (_viewer.StepHeroFidget(run) is { NextDelayMs: not null } playing) return playing;
            _restartAfterStep = true; _viewer.HeroFidgetEnds();
            return SessionGoalStepAnswer.End;
        }
        // ARC-DEV-189: the hero's states. The knock-down (62) forces the viewer's fall and ends when it lies (an unconscious hero stays down by its life state; a conscious one gets up by the viewer's own rule (AreaHeroKnockdownHost, with the 200 ms wait in Original), and the get-up
        // goal the NPC's node pushes are not modelled); the get-up (63) ends when the hero stands; dying (31) waits for the viewer's fall to end (ARC-COMBAT-1741; the death flow reads the life state, the dying animation is the viewer's).
        if (IsHeroDown(run))
        {
            Steps++; _restartAfterStep = true;
            switch (run.Bottom.Goal)
            {
                case GoalType.KnockDown:
                    if (!_viewer.HeroStateMayWait(false)) { _viewer.HeroFalls(false); return SessionGoalStepAnswer.End; }
                    _viewer.HeroFalls(true);
                    // The mark of the started fall: a kill from now on finds the hero in it (ledger R5781-1).
                    if (!_viewer.HeroFellDown) return SessionGoalStepAnswer.After(DownStepMs, AiExecutorRules.StartedFall(run));
                    _viewer.HeroFalls(false);
                    return SessionGoalStepAnswer.End;
                case GoalType.GetUp:
                    return _viewer.HeroStandsUp || !_viewer.HeroStateMayWait(true) ? SessionGoalStepAnswer.End : SessionGoalStepAnswer.After(DownStepMs);
                case GoalType.Dying:
                    // ARC-COMBAT-1741: the dying goal lasts while the hero's fall plays (the viewer's machine plays it for a dead hero: the dying animation), so the death cover's 5 s count from its end; a hero
                    // that already lies, or that the viewer cannot draw falling, ends it at once.
                    if (!_viewer.HeroFellDown && _viewer.HeroStateMayWait(false)) return SessionGoalStepAnswer.After(DownStepMs);
                    // ARC-MAGIC-3592: the end of the dying (0x42FF40), also for a fall the hero already lies in or the viewer cannot play; an interrupted run takes no step here and fires nothing.
                    _viewer.HeroDyingEnded();
                    return SessionGoalStepAnswer.End;
                default:
                    return SessionGoalStepAnswer.End;
            }
        }
        if (!IsHeroWalk(run) && !IsHeroTalk(run) && !IsHeroUse(run) && !IsHeroPickup(run) && !IsHeroAttack(run) && !IsHeroThrow(run) && !IsHeroCast(run) && !IsHeroSkill(run) && !IsHeroItemUse(run)) return SessionGoalStepAnswer.End;
        // 0x426F10, ledger R6875-1: an order given to a hero in a cut fall gets it up first and then goes on.
        switch (_viewer.HeroRisesForOrder())
        {
            case HeroOrderRise.Rising: return SessionGoalStepAnswer.After(AiExecutorRules.HeroRoutePollMs);
            case HeroOrderRise.Refused: return EndRefusedOrder(run);
        }
        Steps++;
        // ARC-DEV-149 (MIG13 S10b-2b): the walk is stepped by the table's nodes over the hero ports (goals 3 and 4 plan, goal 5 takes the steps on the hero's body); a far goal is handed to the route follower, and the run
        // lives while the route follows it.
        var stepped = GoalStepper.StepHeroWalk(run, _walkPorts);
        _restartAfterStep = stepped.End is not (GoalStepperEnd.NodeLimit or GoalStepperEnd.Overflow or GoalStepperEnd.UnknownGoal);
        if (stepped.Answer.NextDelayMs is null && stepped.End is not GoalStepperEnd.Finished) RouteEnds++;
        if (IsHeroAttack(run) && stepped.Answer.NextDelayMs is null) LastAttackEnd = $"{stepped.End} {stepped.Step?.Reason}";
        // ARC-COMBAT-2633: a Shift click that joined a walking attack run ends it at its next step; the viewer's status line gets the reason as the attack goal's own refusals give it.
        if (IsHeroAttack(run) && stepped.Answer.NextDelayMs is null && stepped.Step?.Reason is AiExecutorReason.NoWalkStep or AiExecutorReason.WindowEndsRun or AiExecutorReason.DoorStaysShut or AiExecutorReason.StepHeld && run.Bottom.Target is { } attacked) _viewer.AttackEnds(attacked, stepped.Step.Reason);
        // A Shift use, loot, pickup or item use out of reach ends silently in the original; the status line of the viewer must not keep saying the goal started.
        if ((IsHeroUse(run) || IsHeroPickup(run) || IsHeroItemUse(run)) && stepped.Answer.NextDelayMs is null && stepped.Step?.Reason == AiExecutorReason.NoWalkStep && run.Bottom.Target is { } clicked) _viewer.HeroClickNoWalkEnds(run.Bottom.Goal, clicked);
        // The same for one that a window jump at the end of its way ended (ledger R6352-3).
        if ((IsHeroUse(run) || IsHeroPickup(run) || IsHeroItemUse(run)) && stepped.Answer.NextDelayMs is null && stepped.Step?.Reason == AiExecutorReason.WindowEndsRun && run.Bottom.Target is { } behind) _viewer.HeroClickWindowEnds(run.Bottom.Goal, behind);
        if (stepped.Answer.NextDelayMs is null && stepped.Step?.Reason == AiExecutorReason.StepHeld) TellHeld(run);
        return stepped.Answer;
    }

    // 0x423560: a refused begin of the pushed get-up kills the order's run with its end nodes.
    private SessionGoalStepAnswer EndRefusedOrder(GoalRun run)
    {
        RouteEnds++; _restartAfterStep = true;
        if (IsHeroAttack(run) && run.Bottom.Target is { } attacked) _viewer.AttackEnds(attacked, AiExecutorReason.ActionRefused);
        EndNodes(new(run, GoalEndKind.Killed, [], 0), "ROUTE_STOPPED_BY_GOAL_END");
        return SessionGoalStepAnswer.End;
    }

    private void TellHeld(GoalRun run)
    {
        if ((IsHeroUse(run) || IsHeroPickup(run) || IsHeroItemUse(run)) && run.Bottom.Target is { } clicked) _viewer.HeroClickHeldEnds(run.Bottom.Goal, clicked);
    }

    /// <summary>
    /// ARC-DEV-148 (MIG13 S10b-2, GT102): one step of goal 53, node 0x42C440. A hero that no longer stands where the turn began (it walked, fell, or the map changed) ends the run, as does an art already facing the target (the step
    /// answers false: the run ends one tick after the step that reached it); in a round the hero is not the current participant for, nothing changes and the step comes again in 30 ms; otherwise the art turns one
    /// 45-degree step the short way (<see cref="HeroInputRules.RotateStep"/>) and the step comes again in <see cref="HeroInputRules.RotateStepMs"/>. A fast turn (<see cref="HeroFastTurn"/>, ARC-COMBAT-5427) shows the target
    /// at once and ends the run. An end by interrupt runs the end node
    /// (<see cref="EndNodes"/>), which snaps the facing to the target.
    /// </summary>
    private SessionGoalStepAnswer StepTurn(GoalRun run)
    {
        var target = run.Bottom.Rotation;
        if (!_viewer.TurnHolds) { RouteEnds++; return SessionGoalStepAnswer.End; }
        var facing = _viewer.HeroFacing;
        if (facing == target) return SessionGoalStepAnswer.End;
        if (_session.QueryCombatRound() is { } round && !round.Actor.IsHero) return SessionGoalStepAnswer.After(HeroInputRules.RotateStepMs);
        if (HeroFastTurn()) { _viewer.ShowFacing(target); return SessionGoalStepAnswer.End; }
        _viewer.ShowFacing(HeroInputRules.RotateStep(facing, target));
        TurnSteps++;
        return SessionGoalStepAnswer.After(HeroInputRules.RotateStepMs);
    }

    // ARC-COMBAT-5427 (0x4B8040): the hero is a PC, so only the setting makes its turn fast; the predicate's last three tests are asked of a non-PC alone.
    /// <summary>ARC-COMBAT-5524: the hero's walk covers its tiles at once now (its own turn of a round with the fast turn-based option on).</summary>
    public bool FastWalking => HeroFastTurn();
    private bool HeroFastTurn() => _session.QueryCombatRound() is { } round
        && TurnBasedRules.FastTurn(roundActive: true, round.Actor.IsHero, _viewer.FastTurnBased, pc: true, inCombatMode: false, attackGoal: false, backingOff: false);

    /// <summary>The 45-degree steps goal 53's runs took (a test and the diagnostic line read it).</summary>
    public int TurnSteps { get; private set; }

    /// <summary>The steps the walks gave the hero's body (a test and the diagnostic line read it).</summary>
    public int WalkSteps { get; private set; }
    /// <summary>ARC-COMBAT-5524: the jumps of the Original fast walk that moved the hero.</summary>
    public int Jumps { get; private set; }

    // ARC-DEV-149: the hero's walk ports (IAiHeroWalkWorld) over the viewer's body, planner and route follower.
    private sealed class WalkPorts(AreaHeroRunsHost host) : IAiHeroWalkWorld
    {
        public CellCoord? Tile() => host._viewer.HeroTile;
        public void CentreOnTile() => host._viewer.HeroCentres();
        public void CentreAtTurn(CellCoord at, CellCoord next) => host._viewer.HeroCentresAtTurn(at, next);
        public int Encumbrance => host._viewer.HeroEncumbrance;
        public bool OverloadedRunsOn => host._session.Rules.Navigation.OverloadedRunnerRunsOn;
        public bool OutOfFatigue => host._viewer.HeroOutOfFatigue;
        public void WalkGait(bool running) => host._viewer.WalkGait(running);
        public bool Down => host._viewer.HeroDown;
        public bool HeldOnly => host._viewer.HeroHeldOnly;
        public bool StepsHeld => host._viewer.HeroStepsHeld;
        public bool InRound => host._viewer.InRound;
        public AiHeroPlan PlanWalk(CellCoord destination, bool running, bool straight) => host._viewer.PlanWalk(destination, running, straight);
        public AiHeroPlan PlanOwnWalk(CellCoord destination, bool running, bool straight) => host._viewer.PlanOwnWalk(destination, running, straight);
        public AiStepBlock StepBlocked(CellCoord from, CellCoord next, bool lastOfSegment) => host._viewer.StepBlocked(from, next, lastOfSegment);
        public bool StepUnpaid => host._viewer.StepUnpaid;
        public bool FastWalk => host.HeroFastTurn();
        public bool FastWalkIsOneJump => host._session.Rules.Navigation.FastWalkIsOneJump;
        public int ActionPoints => host._session.QueryCombatRound() is { Actor.IsHero: true } round ? round.ActionPoints : 0;
        public bool EnteredTileWaits => host._viewer.EnteredTileWaits;
        public bool StepOpen(CellCoord from, CellCoord next) => host._viewer.StepOpen(from, next);
        public bool AttackRanged(string target) => host._session.QueryHeroAttack()?.RangedPath == true;
        public bool NoticesTrap(CellCoord next) => host._viewer.NoticesTrap(next);
        public void NextTurnDecides() => host._viewer.NextTurnDecides();
        public bool StepTowardClear(string target) => host._viewer.StepTowardClear(target);
        public bool WindowJumpEndsOrder => host._session.Rules.Combat.WindowJumpEndsOrder;
        public void NoWalkApproachRefused() { if (host._session.Rules.Combat.RefusedApproachEndsTurn) host._viewer.EndHeroTurn(); }
        public void JumpTo(CellCoord before, CellCoord to) { if (host._viewer.JumpTo(before, to)) host.Jumps++; }

        public bool StepAtOnce(CellCoord from, CellCoord next, bool running, bool untested, bool straight)
        {
            if (!host._viewer.StepAtOnce(from, next, untested, straight)) return false;
            host.WalkSteps++;
            return true;
        }

        public bool ChargeReplanStep(CellCoord at, bool running) => host._viewer.ChargeReplanStep(at, running);
        public void StartRunSegment(int count) => host._viewer.StartRunSegment(count);
        public int RunSteps => host._viewer.RunSteps;

        public int BeginStep(CellCoord from, CellCoord next, bool running)
        {
            var ms = host._viewer.BeginStep(from, next, running);
            if (ms > 0) host.WalkSteps++;
            return ms;
        }

        public int BeginCritterUntestedStep(CellCoord from, CellCoord next, bool running)
        {
            var ms = host._viewer.BeginCritterUntestedStep(from, next, running);
            if (ms > 0) host.WalkSteps++;
            return ms;
        }

        public int BeginTestedStep(CellCoord from, CellCoord next, bool running)
        {
            var ms = host._viewer.BeginTestedStep(from, next, running);
            if (ms > 0) host.WalkSteps++;
            return ms;
        }

        public bool StepPending(CellCoord from, CellCoord to) => host._viewer.StepPending(from, to);
        public bool FollowRoute(CellCoord destination) => host._viewer.FollowRoute(destination);
        public bool RouteFollowing(CellCoord destination) => host._viewer.Walking(destination);
        public void StopRoute(CellCoord destination) => host._viewer.StopFarWalk(destination, "ROUTE_STOPPED_BY_RUN_END");
        public AiHeroTarget? ObjectTarget(string target) => host._viewer.ObjectTarget(target);
        public CellCoord? ApproachTile(string target, int range) => host._viewer.ApproachTile(target, range);
        public void OpenDialog(string target) => host._viewer.OpenDialog(target);
        public bool ChargeUse(string target) => host._viewer.ChargeUse(target);
        public void UseObject(string target) => host._viewer.UseObject(target);
        public void PickUpObject(string target) => host._viewer.PickUpObject(target);
        public IAiDoorWorld? Doors => host._viewer.Doors;
        public string? ClosedDoorOn(CellCoord from, CellCoord next) => host._viewer.ClosedDoorOn(from, next);
        public string? ClosedDoorOnRoute(CellCoord destination) => host._viewer.ClosedDoorOnRoute(destination);
        public bool HeldWalkerOpensDoor => host._viewer.HeldWalkerOpensDoor;
        public bool WindowOn(CellCoord from, CellCoord next) => host._viewer.WindowOn(from, next);
        public AiHeroAttackTarget? AttackTarget(string target) => host._viewer.AttackTarget(target);
        public bool AttackPossible(string target) => host._viewer.AttackPossible(target);
        public bool InAttackReach(string target) => host._viewer.InAttackReach(target);
        public CellCoord? AttackApproachTile(string target) => host._viewer.AttackApproachTile(target);
        public bool AttackWalkInReach(string target) => host._viewer.AttackWalkInReach(target);
        public AiAttackSwing? HeroBeginAttack(string target) => host._viewer.HeroBeginAttack(target);
        public void HeroFaceAttack(string target) => host._viewer.HeroFaceAttack(target);
        public void HeroAttackHit(string target) => host._viewer.HeroAttackHit(target);
        public AttackFireOn? HeroFireOnTiming(string target) => host._viewer.HeroFireOnTiming(target);
        public bool HeroFiresOn(string target) => host._viewer.HeroFiresOn(target);
        public bool HeroAttackRepeats(string target) => host._viewer.HeroAttackRepeats(target);
        public void AttackEnds(string target, AiExecutorReason reason) => host._viewer.AttackEnds(target, reason);
        public AiAttackSwing? HeroBeginThrow(string item, CellCoord tile) => host._viewer.HeroBeginThrow(item, tile);
        public bool HeroThrowItem(string item, CellCoord tile) => host._viewer.HeroThrowItem(item, tile);
        public void HeroThrowEnds(string item, AiExecutorReason reason) => host._viewer.HeroThrowEnds(item, reason);
        public AiCastGoalStart HeroStartCast(int run) => host._viewer.HeroStartCast(run);
        public bool HeroFaceCast(int run) => host._viewer.HeroFaceCast(run);
        public AiCastSwing HeroBeginCast(int run) => host._viewer.HeroBeginCast(run);
        public bool HeroCastActionFrame(int run) => host._viewer.HeroCastActionFrame(run);
        public bool HeroReleaseCast(int run) => host._viewer.HeroReleaseCast(run);
        public void HeroCastEnds(int run, HeroCastEnd how) => host._viewer.HeroCastEnds(run, how);
        public bool HeroFaceSkill(string target) => host._viewer.HeroFaceSkill(target);
        public void HeroPickPocket(string target, string item, bool plant) => host._viewer.HeroPickPocket(target, item, plant);
        public int? HeroPickPocketClip(string target) => host._viewer.HeroPickPocketClip(target);
        public void HeroPickLock(string target, string item) => host._viewer.HeroPickLock(target, item);
        public CellCoord? ItemTileApproach(CellCoord tile, int range) => host._viewer.ItemTileApproach(tile, range);
        public void HeroUseItem(string item, string target) => host._viewer.HeroUseItem(item, target);
        public void HeroUseItemOnTile(string item, CellCoord tile) => host._viewer.HeroUseItemOnTile(item, tile);
        bool IAiHeroWalkWorld.HeroSettled => host._viewer.HeroSettled;
        public bool NeedsTurn(int rotation) => host._viewer.HeroSettled && host._viewer.HeroFacing != host._viewer.StepFacing(rotation & 7);

        // Goal 53 pushed by a walk (node 0x42C440): the standing hero's art turns one 45-degree step the short way; a hero that moved on needs no turn (its step shows its facing).
        public int TurnStep(int rotation)
        {
            if (!host._viewer.HeroSettled) return 0;
            rotation = host._viewer.StepFacing(rotation & 7);
            var facing = host._viewer.HeroFacing;
            if (facing == (rotation & 7)) return 0;
            if (host._session.QueryCombatRound() is { } round && !round.Actor.IsHero) return HeroInputRules.RotateStepMs;
            if (host.HeroFastTurn()) { host._viewer.ShowFacing(rotation & 7); return 0; }
            host._viewer.ShowFacing(HeroInputRules.RotateStep(facing, rotation & 7));
            host.TurnSteps++;
            return HeroInputRules.RotateStepMs;
        }
    }

    // The walk starters' gate (0x4339A0) is the viewer's: asked before the start. The table's own gate has nothing more to ask of the hero.
    private sealed class StartPorts(AreaHeroRunsHost host) : IGoalStartPorts
    {
        public bool GatePasses(GoalStartRequest request) => host._viewer.MayStart();
        public bool Loading => false;
        public bool IsDestroyed(string owner) => false;
    }

    // The knock-down's starter asks neither whether the hero can act nor whose turn it is.
    private sealed class UngatedPorts : IGoalStartPorts
    {
        public bool GatePasses(GoalStartRequest request) => true;
        public bool Loading => false;
        public bool IsDestroyed(string owner) => false;
    }
}
