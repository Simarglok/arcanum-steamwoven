using Arcanum.Data.Area;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>ARC-DEV-145 (MIG13 S10a): the hero's request boundary over a recording port: the tile click, the right release's tail (RR5) and the turn.</summary>
[TestClass]
public sealed class HeroRequestsTests
{
    private static readonly AreaObjectKey Foe = new("s", 1, AreaSourceKind.Static, 0, 1, 2, "foe", 1);

    private sealed class Hero : IHeroActions
    {
        public HeroFacts State = new(new CellCoord(10, 10), 5, true, 0, false, false, false);
        public HeroInputOptions Input;
        public bool Retargets;
        public Func<HeroFacts, HeroFacts>? AfterInterrupt;
        public readonly List<string> Calls = [];
        public HeroFacts Facts() => State;
        public HeroInputOptions Options() => Input;
        public bool SetWalkTarget(CellCoord tile, bool run, bool held, bool slows) { Calls.Add($"walk {tile.X},{tile.Y} run={run}{(held ? " held" : "")}{(slows ? " slows" : "")}"); return !Retargets; }
        public void InterruptOrdinary(string why) { Calls.Add("interrupt " + why); State = AfterInterrupt is not null ? AfterInterrupt(State) : State with { HighestRunPriority = 0, HasMainRun = false }; }
        public void StartTurn(int rotation) => Calls.Add("turn " + rotation);
        public Func<HeroFacts, HeroFacts>? Restart;
        public bool IdleRestart() { if (Restart is null) return false; Calls.Add("restart"); State = Restart(State); return State.HoldsFidget; }
        public void WriteFacing(int rotation) => Calls.Add("write " + rotation);
        public bool Walking;
        public Action? Steering;
        public void EndSteering() => Steering?.Invoke();
        public bool EndHeldWalk() { Calls.Add("end held walk"); return Walking; }
        public HeroClickFacts Click = new(true, false, false, false, false, HeroClickTarget.Critter);
        public bool TalkStarts = true;
        public HeroClickFacts ClickFacts(string target, bool alt, bool shift) => Click with { Alt = alt, Shift = shift };
        public HeroImmediateResult ImmediateResult = HeroImmediateResult.Moved;
        public HeroImmediateResult ImmediateAction(string target) { Calls.Add("immediate " + target); return ImmediateResult; }
        public bool StartTalk(string target, bool run, bool noWalk) { Calls.Add($"talk {target} run={run}{(noWalk ? " nowalk" : "")}"); return TalkStarts; }
        public bool StartUse(string target, bool container, bool run, bool noWalk) { Calls.Add($"use {target} container={container} run={run}{(noWalk ? " nowalk" : "")}"); return TalkStarts; }
        public bool StartPickup(string target, bool run, bool noWalk) { Calls.Add($"pickup {target} run={run}{(noWalk ? " nowalk" : "")}"); return TalkStarts; }
        public bool StartAttack(string target, bool run) { Calls.Add($"attack {target} run={run}"); return TalkStarts; }
        public bool StartAttemptAttack(string target) { Calls.Add($"attempt {target}"); return TalkStarts; }
        public bool StartLockpick(string portal, string item, bool run) { Calls.Add($"lockpick {portal} {item} run={run}"); return TalkStarts; }
        public bool StartPickPocket(string victim, string item, bool plant, bool run) { Calls.Add($"pickpocket {victim} {item} plant={plant} run={run}"); return TalkStarts; }
        public bool StartCast(int run, string? target) { Calls.Add($"cast {run} {target}"); return TalkStarts; }
        public HeroStartContext Context;
        public bool Queues = true;
        public HeroStartContext StartContext(HeroClickGoal goal, string? target, string? item = null, AreaObjectKey? pressed = null) => Context;
        public bool QueueGoal(HeroClickGoal goal, string target) { Calls.Add($"queue {goal} {target}"); return Queues; }
        public void ApplyClickFlags(bool shift, bool nearOccupied) => Calls.Add($"flags shift={shift} near={nearOccupied}");
        public bool InterruptRefused;
        public bool StartInterruptRefused => InterruptRefused;
        public bool StartThrow(string item, CellCoord tile, AreaObjectKey? pressed) { Calls.Add($"throw {item} {tile.X},{tile.Y}"); return TalkStarts; }
        public bool StartUseItem(string item, string target, bool run, bool noWalk, bool skill) { Calls.Add($"use-item {item} {target} run={run} nowalk={noWalk}{(skill ? " skill" : "")}"); return TalkStarts; }
        public bool StartUseItemOnTile(string item, CellCoord tile, bool run) { Calls.Add($"use-item-tile {item} {tile.X},{tile.Y} run={run}"); return TalkStarts; }
    }

    [TestMethod]
    public void AnOrderOfThePlayerEndsTheSteeringAndTheSticksOwnRequestsAndRefusedOnesDoNot()
    {
        CellCoord tile = new(12, 10);
        int Ends(HeroRequest request, Action<Hero>? with = null)
        {
            var (hero, ends) = (new Hero(), 0);
            with?.Invoke(hero);
            hero.Steering = () => ends++;
            new HeroRequestHost(hero).Apply(request);
            return ends;
        }
        foreach (var order in new HeroRequest[] { new WalkRequest(tile, false), new StopRequest(null), new ObjectClickRequest("npc"), new ThrowRequest("knife", tile, null), new ThrowRequest("knife", tile, Foe),
            new PickPocketRequest("npc", "coin", false), new LockpickRequest("door", "pick"), new UseItemRequest("salve", "npc", false, false), new UseItemOnTileRequest("mine", tile) })
        {
            Assert.AreEqual(1, Ends(order), $"{order}");
            if (order is not WalkRequest) Assert.AreEqual(0, Ends(order, hero => (hero.State, hero.Click) = (hero.State with { Active = false }, hero.Click with { HeroActive = false })), $"a hero who cannot act: {order}");
        }
        foreach (var other in new HeroRequest[] { new WalkRequest(tile, false, Held: true, Runs: true), new WalkRequest(tile, false, Repeat: true), new WalkRequest(tile, false, Shift: true), new ReleaseWalkRequest(),
            new FaceRequest(tile), new OpenDoorRequest("door"), new CastRequest(1, null) }) Assert.AreEqual(0, Ends(other), $"{other}");
        Assert.AreEqual(0, Ends(new StopRequest(null), hero => hero.State = hero.State with { HighestRunPriority = 4 }), "a stop that is refused");
    }

    [TestMethod]
    public void InARoundThePressOnAnObjectIsAskedAfterTheSticksWalkEnded()
    {
        var hero = new Hero { State = new(new CellCoord(10, 10), 5, true, 2, true, true, true) };
        hero.Steering = () => hero.State = hero.State with { HighestRunPriority = 0, HasMainRun = false };
        Assert.AreEqual(HeroRequestOutcome.Done, new HeroRequestHost(hero).Apply(new ObjectClickRequest("npc")).Outcome);
    }

    [TestMethod]
    public void AWalkRequestRunsByTheAlwaysRunRule()
    {
        var hero = new Hero { Input = new(AlwaysRunOption: true, NumLockRun: false) };
        var host = new HeroRequestHost(hero);
        Assert.IsTrue(host.Apply(new WalkRequest(new(12, 10), Ctrl: false)).Run);
        Assert.IsFalse(host.Apply(new WalkRequest(new(12, 10), Ctrl: true)).Run);
        hero.Input = new(false, false);
        Assert.IsFalse(host.Apply(new WalkRequest(new(12, 10), false)).Run);
        Assert.IsTrue(host.Apply(new WalkRequest(new(12, 10), true)).Run);
        hero.Input = new(false, true);
        Assert.IsTrue(host.Apply(new WalkRequest(new(12, 10), false)).Run);
    }

    [TestMethod]
    public void AWalkRequestToTheSameGoalIsUnchanged()
    {
        var hero = new Hero { Retargets = true };
        var result = new HeroRequestHost(hero).Apply(new WalkRequest(new(12, 10), false));
        Assert.AreEqual(HeroRequestOutcome.Unchanged, result.Outcome);
        Assert.AreEqual(HeroRequestOutcome.Done, new HeroRequestHost(new Hero()).Apply(new WalkRequest(new(12, 10), false)).Outcome);
    }

    [TestMethod]
    public void AWalkRequestWithShiftHeldDoesNothing()
    {
        // ARC-INPUT-1936 (GT107, SA47): the tile press with a Shift key held returns before the walk starter and the held flag.
        var hero = new Hero();
        var result = new HeroRequestHost(hero).Apply(new WalkRequest(new(12, 10), Ctrl: false, Shift: true));
        Assert.AreEqual(HeroRequestOutcome.Ignored, result.Outcome);
        Assert.AreEqual(0, hero.Calls.Count, "no walk target, no interrupt");
        Assert.AreEqual(HeroRequestOutcome.Ignored, new HeroRequestHost(hero).Apply(new WalkRequest(new(12, 10), Ctrl: true, Held: true, Shift: true)).Outcome, "a repeat is an ordinary press");
        Assert.AreEqual(HeroRequestOutcome.Done, new HeroRequestHost(hero).Apply(new WalkRequest(new(12, 10), Ctrl: false)).Outcome, "without Shift the walk starts");
    }

    [TestMethod]
    public void AStopInterruptsAWalkingHeroAndTurnsItTowardThePointer()
    {
        var hero = new Hero { State = new(new CellCoord(10, 10), 5, true, 2, true, false, false) };
        var result = new HeroRequestHost(hero).Apply(new StopRequest(new CellCoord(10, 14)));
        Assert.AreEqual(HeroRequestOutcome.Done, result.Outcome);
        Assert.AreEqual(3, result.Rotation);
        CollectionAssert.AreEqual(new[] { "interrupt right release", "turn 3" }, hero.Calls);
    }

    [TestMethod]
    public void TheTurnIsDecidedAfterAnInterruptedTurnSnappedTheFacing()
    {
        // A turn toward rotation 3 is under way (priority 2) and shows 4; the interrupt snaps the art to 3, so a release toward 3 starts nothing.
        var hero = new Hero { State = new(new CellCoord(10, 10), 4, true, 2, true, false, false), AfterInterrupt = f => f with { Facing = 3, HighestRunPriority = 0, HasMainRun = false } };
        var result = new HeroRequestHost(hero).Apply(new StopRequest(new CellCoord(10, 14)));
        Assert.AreEqual(HeroRequestOutcome.Done, result.Outcome);
        Assert.AreEqual(RotateStartVerdict.AlreadyFacing, result.Verdict);
        CollectionAssert.AreEqual(new[] { "interrupt right release" }, hero.Calls);
        // Toward another rotation the turn starts from the snapped facing's side.
        hero.Calls.Clear(); hero.State = new(new CellCoord(10, 10), 4, true, 2, true, false, false);
        new HeroRequestHost(hero).Apply(new StopRequest(new CellCoord(10, 6)));
        CollectionAssert.AreEqual(new[] { "interrupt right release", "turn 7" }, hero.Calls);
    }

    [TestMethod]
    public void AStopOfAnIdleHeroOnlyTurns()
    {
        var hero = new Hero();
        var result = new HeroRequestHost(hero).Apply(new StopRequest(new CellCoord(10, 6)));
        Assert.AreEqual(HeroRequestOutcome.Done, result.Outcome);
        CollectionAssert.AreEqual(new[] { "turn 7" }, hero.Calls);
    }

    [TestMethod]
    public void ACastingHeroRefusesTheStopAndKeepsItsFacing()
    {
        var hero = new Hero { State = new(new CellCoord(10, 10), 5, true, 4, true, false, false) };
        var result = new HeroRequestHost(hero).Apply(new StopRequest(new CellCoord(10, 14)));
        Assert.AreEqual(HeroRequestOutcome.Refused, result.Outcome);
        Assert.AreEqual(0, hero.Calls.Count);
    }

    // The release (0x54DE50) asks for a main run (0x423300) again after the interrupt; one whose current goal is a no-interrupt goal (a door being opened within a use) was passed over and gets no turn.
    [TestMethod]
    public void AStopTurnsNoHeroWhoseMainRunTheInterruptPassedOver()
    {
        var hero = new Hero { State = new(new CellCoord(10, 10), 5, true, 0, true, false, false) };
        var result = new HeroRequestHost(hero).Apply(new StopRequest(new CellCoord(10, 14)));
        Assert.AreEqual((HeroRequestOutcome.Ignored, RotateStartVerdict.MainRunBusy), (result.Outcome, result.Verdict));
        Assert.AreEqual(0, hero.Calls.Count);
    }

    [TestMethod]
    public void AnInactiveHeroTakesNoStopAtAll()
    {
        var hero = new Hero { State = new(new CellCoord(10, 10), 5, false, 2, true, false, false) };
        var result = new HeroRequestHost(hero).Apply(new StopRequest(new CellCoord(10, 14)));
        Assert.AreEqual(HeroRequestOutcome.Ignored, result.Outcome);
        Assert.AreEqual(0, hero.Calls.Count);
    }

    [TestMethod]
    public void AStopWithNoPointerTileInterruptsButDoesNotTurn()
    {
        var hero = new Hero { State = new(new CellCoord(10, 10), 5, true, 3, true, false, false) };
        var result = new HeroRequestHost(hero).Apply(new StopRequest(null));
        Assert.AreEqual(HeroRequestOutcome.Done, result.Outcome);
        Assert.IsNull(result.Rotation);
        CollectionAssert.AreEqual(new[] { "interrupt right release" }, hero.Calls);
    }

    [TestMethod]
    public void AnIdleHeroAlreadyFacingThePointerChangesNothing()
    {
        var hero = new Hero();
        var result = new HeroRequestHost(hero).Apply(new StopRequest(new CellCoord(14, 10)));
        Assert.AreEqual(HeroRequestOutcome.Unchanged, result.Outcome);
        Assert.AreEqual(RotateStartVerdict.AlreadyFacing, result.Verdict);
        Assert.AreEqual(0, hero.Calls.Count);
    }

    [TestMethod]
    public void AFaceRequestTurnsAnIdleHeroOnlyWhenNoMainRunGoesOn()
    {
        var hero = new Hero();
        var host = new HeroRequestHost(hero);
        Assert.AreEqual(HeroRequestOutcome.Done, host.Apply(new FaceRequest(new CellCoord(10, 14))).Outcome);
        hero.State = hero.State with { HighestRunPriority = 2, HasMainRun = true };
        var busy = host.Apply(new FaceRequest(new CellCoord(10, 14)));
        Assert.AreEqual(HeroRequestOutcome.Ignored, busy.Outcome);
        Assert.AreEqual(RotateStartVerdict.MainRunBusy, busy.Verdict);
        CollectionAssert.AreEqual(new[] { "turn 3" }, hero.Calls);
    }

    [TestMethod]
    public void ARoundGivesTheTurnToItsCurrentParticipantOnly()
    {
        var hero = new Hero { State = new(new CellCoord(10, 10), 5, true, 0, false, InRound: true, IsCurrentParticipant: false) };
        var result = new HeroRequestHost(hero).Apply(new FaceRequest(new CellCoord(10, 14)));
        Assert.AreEqual(RotateStartVerdict.NotParticipant, result.Verdict);
        Assert.AreEqual(0, hero.Calls.Count);
    }

    [TestMethod]
    public void AHeroWithNoCellIsInterruptedButNotTurned()
    {
        var hero = new Hero { State = new(null, 5, true, 2, true, false, false) };
        var result = new HeroRequestHost(hero).Apply(new StopRequest(new CellCoord(10, 14)));
        Assert.AreEqual(HeroRequestOutcome.Done, result.Outcome);
        Assert.IsNull(result.Rotation);
        CollectionAssert.AreEqual(new[] { "interrupt right release" }, hero.Calls);
        Assert.AreEqual(HeroRequestOutcome.Ignored, new HeroRequestHost(hero).Apply(new FaceRequest(new CellCoord(10, 14))).Outcome);
    }

    private static HeroFacts Fidgeting(HeroFacts facts) => facts with { HighestRunPriority = 1, HasMainRun = true, HoldsFidget = true };

    [TestMethod]
    public void AStopRestartsTheFidgetAfterTheInterruptAndWritesTheFacingOverIt()
    {
        // ARC-COMBAT-4100 (ATB32, ATB35): interrupt, idle restart, then the direct write instead of goal 53.
        var hero = new Hero { State = new(new CellCoord(10, 10), 5, true, 2, true, false, false), AfterInterrupt = f => f with { HighestRunPriority = 0, HasMainRun = false }, Restart = Fidgeting };
        var result = new HeroRequestHost(hero).Apply(new StopRequest(new CellCoord(10, 14)));
        Assert.AreEqual(HeroRequestOutcome.Done, result.Outcome);
        Assert.IsTrue(result.FacingWritten);
        Assert.AreEqual(3, result.Rotation);
        CollectionAssert.AreEqual(new[] { "interrupt right release", "restart", "write 3" }, hero.Calls);
    }

    [TestMethod]
    public void AStopOfAnIdleHeroStillRestartsTheFidgetAndWritesEvenTheFacingItShows()
    {
        // Nothing to interrupt (0x424070 answers 1 without a run); the write has no equality test.
        var hero = new Hero { State = new(new CellCoord(10, 10), 7, true, 0, false, false, false), Restart = Fidgeting };
        var result = new HeroRequestHost(hero).Apply(new StopRequest(new CellCoord(10, 6)));
        Assert.AreEqual(HeroRequestOutcome.Done, result.Outcome);
        CollectionAssert.AreEqual(new[] { "restart", "write 7" }, hero.Calls);
    }

    [TestMethod]
    public void AStopWithNoPointerTileRestartsTheFidgetWithoutAWrite()
    {
        var hero = new Hero { Restart = Fidgeting };
        var result = new HeroRequestHost(hero).Apply(new StopRequest(null));
        Assert.AreEqual(HeroRequestOutcome.Done, result.Outcome);
        Assert.IsFalse(result.FacingWritten);
        CollectionAssert.AreEqual(new[] { "restart" }, hero.Calls);
    }

    [TestMethod]
    public void ARefusedStopRestartsNothing()
    {
        var hero = new Hero { State = new(new CellCoord(10, 10), 5, true, 4, true, false, false), Restart = Fidgeting };
        new HeroRequestHost(hero).Apply(new StopRequest(new CellCoord(10, 14)));
        Assert.AreEqual(0, hero.Calls.Count);
    }

    [TestMethod]
    public void NullPortAndNullRequestAreRejected()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new HeroRequestHost(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new HeroRequestHost(new Hero()).Apply(null!));
    }

    // ---- ARC-DEV-147 (MIG13 S10c): the held walk ----

    [TestMethod]
    public void AHeldWalkRequestPassesTheHeldFlagAndRunsByTheAlwaysRunRuleWithoutCtrl()
    {
        var hero = new Hero { Input = new(AlwaysRunOption: false, NumLockRun: true) };
        var result = new HeroRequestHost(hero).Apply(new WalkRequest(new(18, 10), Ctrl: false, Held: true));
        Assert.AreEqual(HeroRequestOutcome.Done, result.Outcome);
        Assert.IsTrue(result.Run, "the stick runs while the Num Lock toggle is on");
        CollectionAssert.AreEqual(new[] { "walk 18,10 run=True held" }, hero.Calls);
        hero.Calls.Clear();
        new HeroRequestHost(hero).Apply(new WalkRequest(new(18, 10), false));
        CollectionAssert.AreEqual(new[] { "walk 18,10 run=True" }, hero.Calls, "a plain click is not held");
    }

    [TestMethod]
    [DataRow(true, true)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(false, false)]
    public void TheGaitOfTheStickStandsInPlaceOfTheAlwaysRunRule(bool option, bool runs)
    {
        var hero = new Hero { Input = new(AlwaysRunOption: option, NumLockRun: option) };
        Assert.AreEqual(runs, new HeroRequestHost(hero).Apply(new WalkRequest(new(18, 10), Ctrl: false, Held: true, Runs: runs)).Run);
        CollectionAssert.AreEqual(new[] { runs ? "walk 18,10 run=True held" : "walk 18,10 run=False held slows" }, hero.Calls);
    }

    [TestMethod]
    public void AReleaseEndsTheHeldWalkAndSaysWhatItDid()
    {
        var walking = new Hero { Walking = true };
        Assert.AreEqual(HeroRequestOutcome.Done, new HeroRequestHost(walking).Apply(new ReleaseWalkRequest()).Outcome);
        CollectionAssert.AreEqual(new[] { "end held walk" }, walking.Calls);
        Assert.AreEqual(HeroRequestOutcome.Unchanged, new HeroRequestHost(new Hero()).Apply(new ReleaseWalkRequest()).Outcome, "no walk to end");
        var casting = new Hero { State = new(new CellCoord(10, 10), 5, true, 4, true, false, false) };
        Assert.AreEqual(HeroRequestOutcome.Refused, new HeroRequestHost(casting).Apply(new ReleaseWalkRequest()).Outcome, "a run of priority 4 refused the interrupt");
    }

    // ARC-DEV-169 (MIG13 S11a): the object click's talk.

    [TestMethod]
    public void AnObjectClickOnAnNpcStartsTheTalkRunning()
    {
        var hero = new Hero { Input = new(AlwaysRunOption: false, NumLockRun: false) };
        var result = new HeroRequestHost(hero).Apply(new ObjectClickRequest("npc:1"));
        Assert.AreEqual(HeroRequestOutcome.Done, result.Outcome);
        Assert.AreEqual(HeroClickGoal.Talk, result.Click);
        Assert.IsTrue(result.Run, "GS27: after the decision running is turned on, whatever the always-run option says");
        CollectionAssert.AreEqual(new[] { "talk npc:1 run=True" }, hero.Calls);
    }

    [TestMethod]
    public void AShiftClickOnAnNpcStartsTheTalkWithTheNoWalkFlagAndNoRunning()
    {
        // ARC-AI-1137 (GT122): the Shift branch of the start replaces the running call: run flag 0x100 and no running.
        var hero = new Hero { Input = new(AlwaysRunOption: true, NumLockRun: false) };
        var result = new HeroRequestHost(hero).Apply(new ObjectClickRequest("npc:1", Shift: true));
        Assert.AreEqual(HeroRequestOutcome.Done, result.Outcome);
        Assert.AreEqual(HeroClickGoal.Talk, result.Click);
        Assert.IsFalse(result.Run);
        CollectionAssert.AreEqual(new[] { "talk npc:1 run=False nowalk" }, hero.Calls);
    }

    [TestMethod]
    public void AShiftClickOnAContainerSceneryOrItemStartsTheGoalWithTheNoWalkFlagAndNoRunning()
    {
        // ARC-COMBAT-1948 (VC62, 0x54ED30 start tail): Shift sets run flag 0x100 in place of running for every goal the click builds, the use, loot and pickup goals too.
        foreach (var (kind, expected) in new[]
        {
            (HeroClickTarget.Container, "use obj:1 container=True run=False nowalk"),
            (HeroClickTarget.Scenery, "use obj:1 container=False run=False nowalk"),
            (HeroClickTarget.Item, "pickup obj:1 run=False nowalk"),
        })
        {
            var hero = new Hero { Click = new(true, false, false, false, false, kind), Input = new(AlwaysRunOption: true, NumLockRun: false) };
            var result = new HeroRequestHost(hero).Apply(new ObjectClickRequest("obj:1", Shift: true));
            Assert.AreEqual(HeroRequestOutcome.Done, result.Outcome, kind.ToString());
            Assert.IsFalse(result.Run, kind.ToString());
            CollectionAssert.AreEqual(new[] { expected }, hero.Calls, kind.ToString());
        }
    }

    [TestMethod]
    public void APlainClickOnAContainerOrItemStillRunsWithoutTheNoWalkFlag()
    {
        foreach (var (kind, expected) in new[]
        {
            (HeroClickTarget.Container, "use obj:1 container=True run=True"),
            (HeroClickTarget.Item, "pickup obj:1 run=True"),
        })
        {
            var hero = new Hero { Click = new(true, false, false, false, false, kind) };
            new HeroRequestHost(hero).Apply(new ObjectClickRequest("obj:1"));
            CollectionAssert.AreEqual(new[] { expected }, hero.Calls, kind.ToString());
        }
    }

    [TestMethod]
    public void AnObjectClickTheRulesRefuseStartsNothing()
    {
        var hero = new Hero { Click = new(false, false, false, false, false, HeroClickTarget.Critter) };
        var result = new HeroRequestHost(hero).Apply(new ObjectClickRequest("npc:1"));
        Assert.AreEqual(HeroRequestOutcome.Ignored, result.Outcome);
        Assert.AreEqual(HeroClickGoal.None, result.Click);
        Assert.AreEqual(0, hero.Calls.Count);
    }

    // ARC-DEV-270: a Shift click on a creature in combat mode is the attempt attack 19 (GS26) with run flag 0x100 in place of running (GS27).
    [TestMethod]
    public void AShiftClickOnACreatureInCombatModeStartsTheAttemptAttackWithoutRunning()
    {
        var hero = new Hero { Click = new(true, false, false, false, true, HeroClickTarget.Critter, Shift: true) };
        var result = new HeroRequestHost(hero).Apply(new ObjectClickRequest("npc:1", Shift: true));
        Assert.AreEqual(HeroRequestOutcome.Done, result.Outcome);
        Assert.AreEqual(HeroClickGoal.AttemptAttack, result.Click);
        Assert.IsFalse(result.Run);
        CollectionAssert.AreEqual(new[] { "attempt npc:1" }, hero.Calls);
    }

    [TestMethod]
    public void AShiftClickTheGateRefusesIsARefusal()
    {
        var hero = new Hero { Click = new(true, false, false, false, true, HeroClickTarget.Critter, Shift: true), TalkStarts = false };
        var result = new HeroRequestHost(hero).Apply(new ObjectClickRequest("npc:1", Shift: true));
        Assert.AreEqual(HeroRequestOutcome.Refused, result.Outcome);
        Assert.AreEqual(HeroClickGoal.AttemptAttack, result.Click);
    }

    // ARC-DEV-181 (MIG13 S12a): the object click's attack.
    [TestMethod]
    public void AClickOnACreatureInCombatModeStartsTheAttackGoal()
    {
        var hero = new Hero { Click = new(true, false, false, false, true, HeroClickTarget.Critter) };
        var result = new HeroRequestHost(hero).Apply(new ObjectClickRequest("npc:1"));
        Assert.AreEqual(HeroRequestOutcome.Done, result.Outcome);
        Assert.AreEqual(HeroClickGoal.Attack, result.Click);
        CollectionAssert.AreEqual(new[] { "attack npc:1 run=True" }, hero.Calls);
    }

    [TestMethod]
    public void AnAltClickOnAnObjectInCombatModeStartsTheAttackGoal()
    {
        var hero = new Hero { Click = new(true, false, false, false, true, HeroClickTarget.Scenery, Alt: true) };
        var result = new HeroRequestHost(hero).Apply(new ObjectClickRequest("obj:1", Alt: true));
        Assert.AreEqual(HeroClickGoal.Attack, result.Click);
        CollectionAssert.AreEqual(new[] { "attack obj:1 run=True" }, hero.Calls);
    }

    // ARC-COMBAT-2736 (tail of ARC-COMBAT-1941): Shift+Alt on a container or scenery in combat mode stays the attempt attack 19 with no running, through the request host as well as the rule table.
    [TestMethod]
    public void AShiftAltClickOnAContainerOrSceneryInCombatModeStaysTheAttemptAttack()
    {
        foreach (var kind in new[] { HeroClickTarget.Container, HeroClickTarget.Scenery })
        {
            var hero = new Hero { Click = new(true, false, false, false, true, kind, Alt: true, Shift: true) };
            var result = new HeroRequestHost(hero).Apply(new ObjectClickRequest("obj:1", Alt: true, Shift: true));
            Assert.AreEqual(HeroRequestOutcome.Done, result.Outcome, kind.ToString());
            Assert.AreEqual(HeroClickGoal.AttemptAttack, result.Click, kind.ToString());
            Assert.IsFalse(result.Run, kind.ToString());
            CollectionAssert.AreEqual(new[] { "attempt obj:1" }, hero.Calls, kind.ToString());
        }
    }

    // ARC-COMBAT-1949 (VC62): the start branch of the click.
    [TestMethod]
    public void AnEqualClickIsIgnoredWithTheAutoAttackOptionOnAndChangesNoFlag()
    {
        var hero = new Hero { Input = new(false, false, true), Context = new(true, 1, false, false) };
        hero.State = hero.State with { HighestRunPriority = 3, HasMainRun = true };
        var result = new HeroRequestHost(hero).Apply(new ObjectClickRequest("npc:1"));
        Assert.AreEqual(HeroRequestOutcome.Ignored, result.Outcome);
        Assert.AreEqual(HeroClickStart.Ignored, result.Start);
        Assert.AreEqual(0, hero.Calls.Count, "no start, no flag");
    }

    // ARC-COMBAT-2560 (0x54F6B8 to 0x54FB19): a refused level-3 interrupt gives the click's flags to the main run with the option off, and nothing with it on (0x54F433).
    [TestMethod]
    public void ARefusedInterruptGivesTheClicksFlagsToTheMainRunWithTheOptionOffAndNothingWithItOn()
    {
        foreach (var autoAttack in new[] { false, true })
        {
            var hero = new Hero { Input = new(false, false, autoAttack), InterruptRefused = true, TalkStarts = false };
            hero.State = hero.State with { HighestRunPriority = 4, HasMainRun = true };
            var result = new HeroRequestHost(hero).Apply(new ObjectClickRequest("npc:1", Shift: true));
            Assert.AreEqual(HeroRequestOutcome.Refused, result.Outcome);
            Assert.AreEqual(HeroClickStart.InterruptAndStart, result.Start);
            Assert.AreEqual(autoAttack ? 0 : 1, hero.Calls.Count(c => c == "flags shift=True near=False"), "auto attack " + autoAttack);
        }
    }

    [TestMethod]
    public void AGateRefusalAddsNoFlagsEvenWithTheOptionOff()
    {
        var hero = new Hero { TalkStarts = false };
        hero.State = hero.State with { HighestRunPriority = 3, HasMainRun = true };
        Assert.AreEqual(HeroRequestOutcome.Refused, new HeroRequestHost(hero).Apply(new ObjectClickRequest("npc:1")).Outcome);
        Assert.IsFalse(hero.Calls.Any(c => c.StartsWith("flags")));
    }

    [TestMethod]
    public void ARepeatedAttackIsQueuedBeneathTheRunningOneWithTheOptionOff()
    {
        var hero = new Hero { Click = new(true, false, false, false, true, HeroClickTarget.Critter), Context = new(true, 1, false, false) };
        hero.State = hero.State with { HighestRunPriority = 3, HasMainRun = true };
        var result = new HeroRequestHost(hero).Apply(new ObjectClickRequest("npc:1"));
        Assert.AreEqual(HeroRequestOutcome.Done, result.Outcome);
        Assert.AreEqual(HeroClickStart.QueueBeneath, result.Start);
        CollectionAssert.AreEqual(new[] { "queue Attack npc:1" }, hero.Calls);
    }

    [TestMethod]
    public void AnAttackThatCannotBeQueuedAddsNothingAndTurnsTheFlagsOnTheMainRun()
    {
        var hero = new Hero { Click = new(true, false, false, false, true, HeroClickTarget.Critter), Context = new(true, 1, false, false), Queues = false };
        hero.State = hero.State with { HighestRunPriority = 3, HasMainRun = true };
        var result = new HeroRequestHost(hero).Apply(new ObjectClickRequest("npc:1"));
        Assert.AreEqual(HeroRequestOutcome.Ignored, result.Outcome);
        Assert.AreEqual(HeroClickStart.FlagsOnly, result.Start);
        CollectionAssert.AreEqual(new[] { "queue Attack npc:1", "flags shift=False near=False" }, hero.Calls);
    }

    [TestMethod]
    public void AnEqualTalkWithTheOptionOffRestartsAsBefore()
    {
        var hero = new Hero { Context = new(true, 1, false, false) };
        hero.State = hero.State with { HighestRunPriority = 3, HasMainRun = true };
        var result = new HeroRequestHost(hero).Apply(new ObjectClickRequest("npc:1"));
        Assert.AreEqual(HeroRequestOutcome.Done, result.Outcome);
        CollectionAssert.AreEqual(new[] { "talk npc:1 run=True" }, hero.Calls);
    }

    [TestMethod]
    public void AUseClickInARoundBeneathAFidgetMainRunQueuesTheUseGoalNotAnAttack()
    {
        var hero = new Hero { Click = new(true, false, false, false, false, HeroClickTarget.Scenery), Context = new(false, 1, false, true) };
        hero.State = hero.State with { HighestRunPriority = 1, HasMainRun = true, InRound = true };
        var result = new HeroRequestHost(hero).Apply(new ObjectClickRequest("obj:1"));
        Assert.AreEqual(HeroClickStart.QueueBeneath, result.Start);
        CollectionAssert.AreEqual(new[] { "queue UseObject obj:1" }, hero.Calls);
    }

    [TestMethod]
    public void AClickInARoundWhoseMainRunGoesOnTurnsTheClicksFlagsOnThatRun()
    {
        var hero = new Hero { Click = new(true, false, false, false, true, HeroClickTarget.Critter, Shift: true) };
        hero.State = hero.State with { HighestRunPriority = 2, HasMainRun = true, InRound = true };
        var result = new HeroRequestHost(hero).Apply(new ObjectClickRequest("npc:1", Shift: true));
        Assert.AreEqual(HeroRequestOutcome.Ignored, result.Outcome);
        Assert.AreEqual(HeroClickStart.FlagsOnly, result.Start);
        CollectionAssert.AreEqual(new[] { "flags shift=True near=False" }, hero.Calls);
    }

    [TestMethod]
    public void AUseClickWithADeepStackTurnsTheNearOccupiedFlagOn()
    {
        var hero = new Hero { Click = new(true, false, false, false, false, HeroClickTarget.Scenery), Context = new(false, 4, false, false) };
        hero.State = hero.State with { HighestRunPriority = 2, HasMainRun = true, InRound = true };
        new HeroRequestHost(hero).Apply(new ObjectClickRequest("obj:1"));
        CollectionAssert.AreEqual(new[] { "flags shift=False near=True" }, hero.Calls);
    }

    // ARC-DEV-182 (MIG13 S12b): the press with an item on the cursor.
    [TestMethod]
    public void AThrowRequestStartsTheThrowGoalAtTheTile()
    {
        var hero = new Hero();
        var result = new HeroRequestHost(hero).Apply(new ThrowRequest("kit:7", new(14, 10), null));
        Assert.AreEqual(HeroRequestOutcome.Done, result.Outcome);
        CollectionAssert.AreEqual(new[] { "throw kit:7 14,10" }, hero.Calls);
    }

    [TestMethod]
    public void AThrowTheGateRefusesIsARefusalAndAnInactiveHeroIgnoresIt()
    {
        Assert.AreEqual(HeroRequestOutcome.Refused, new HeroRequestHost(new Hero { TalkStarts = false }).Apply(new ThrowRequest("kit:7", new(14, 10), null)).Outcome);
        var down = new Hero { State = new(new CellCoord(10, 10), 0, false, 0, false, false, false) };
        var result = new HeroRequestHost(down).Apply(new ThrowRequest("kit:7", new(14, 10), null));
        Assert.AreEqual(HeroRequestOutcome.Ignored, result.Outcome);
        Assert.AreEqual(0, down.Calls.Count);
    }

    // The starters of the item uses (0x435450, 0x4355F0) and of the throw at a tile (0x434F80) ask for no main run; the press on an object does (0x54ED30).
    [TestMethod]
    public void InARoundAWalkingHeroStartsAnItemUseAndAThrowAtATileButNoThrowAtAnObject()
    {
        foreach (var (request, call) in new (HeroRequest, string)[]
        {
            (new UseItemRequest("kit:3", "npc:2", false, false), "use-item kit:3 npc:2 run=True nowalk=False"), (new UseItemOnTileRequest("kit:3", new(3, 4)), "use-item-tile kit:3 3,4 run=False"),
            (new ThrowRequest("kit:7", new(14, 10), null), "throw kit:7 14,10"),
        })
        {
            var hero = new Hero { State = new(new CellCoord(10, 10), 5, true, 2, true, InRound: true, IsCurrentParticipant: true), Context = new(false, 1, false, false) };
            Assert.AreEqual(HeroRequestOutcome.Done, new HeroRequestHost(hero).Apply(request).Outcome, call);
            CollectionAssert.AreEqual(new[] { call }, hero.Calls);
        }
        var press = new Hero { State = new(new CellCoord(10, 10), 5, true, 2, true, InRound: true, IsCurrentParticipant: true), Context = new(false, 1, false, false) };
        var refused = new HeroRequestHost(press).Apply(new ThrowRequest("kit:7", new(14, 10), Foe));
        Assert.AreEqual((HeroRequestOutcome.Ignored, (HeroClickStart?)HeroClickStart.FlagsOnly), (refused.Outcome, refused.Start));
        Assert.AreEqual(0, press.Calls.Count);
    }

    [TestMethod]
    [DataRow(true, true)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(false, false)]
    public void AnEqualThrowAtATileThatIsQueuedIsRefusedWhateverTheAutoAttackOptionSays(bool autoAttack, bool round)
    {
        var hero = new Hero { State = new(new CellCoord(10, 10), 5, true, 3, true, round, round), Input = new(false, false, autoAttack), Context = new(true, 0, false, false) };
        Assert.AreEqual(HeroRequestOutcome.Ignored, new HeroRequestHost(hero).Apply(new ThrowRequest("kit:7", new(14, 10), null)).Outcome);
        Assert.AreEqual(0, hero.Calls.Count);
        // The press on an object reads the option out of a round: with it off the same order interrupts and starts again.
        var press = new HeroRequestHost(hero).Apply(new ThrowRequest("kit:7", new(14, 10), Foe));
        Assert.AreEqual(!round && !autoAttack ? HeroRequestOutcome.Done : HeroRequestOutcome.Ignored, press.Outcome);
    }

    // ARC-DEV-183 (MIG13 S12c): the cast request.
    [TestMethod]
    public void ACastRequestStartsTheCastingGoalAndAHeroThatCannotActIgnoresIt()
    {
        var hero = new Hero();
        Assert.AreEqual(HeroRequestOutcome.Done, new HeroRequestHost(hero).Apply(new CastRequest(7, "npc:1")).Outcome);
        CollectionAssert.AreEqual(new[] { "cast 7 npc:1" }, hero.Calls);
        Assert.AreEqual(HeroRequestOutcome.Refused, new HeroRequestHost(new Hero { TalkStarts = false }).Apply(new CastRequest(7, null)).Outcome);
        var down = new Hero { State = new(new CellCoord(10, 10), 0, false, 0, false, false, false) };
        Assert.AreEqual(HeroRequestOutcome.Ignored, new HeroRequestHost(down).Apply(new CastRequest(7, null)).Outcome);
        Assert.AreEqual(0, down.Calls.Count);
    }

    // ARC-DEV-184 (MIG13 S12d): the pick pocket request.
    [TestMethod]
    public void APickPocketRequestStartsTheSkillGoalAndAHeroThatCannotActIgnoresIt()
    {
        var hero = new Hero();
        Assert.AreEqual(HeroRequestOutcome.Done, new HeroRequestHost(hero).Apply(new PickPocketRequest("npc:1", "item:1", Plant: true)).Outcome);
        CollectionAssert.AreEqual(new[] { "pickpocket npc:1 item:1 plant=True run=False" }, hero.Calls);
        Assert.AreEqual(HeroRequestOutcome.Refused, new HeroRequestHost(new Hero { TalkStarts = false }).Apply(new PickPocketRequest("npc:1", "item:1", false)).Outcome);
        var down = new Hero { State = new(new CellCoord(10, 10), 0, false, 0, false, false, false) };
        Assert.AreEqual(HeroRequestOutcome.Ignored, new HeroRequestHost(down).Apply(new PickPocketRequest("npc:1", "item:1", false)).Outcome);
    }

    // ARC-DEV-185 (MIG13 S12e): the lockpick request.
    [TestMethod]
    public void ALockpickRequestStartsTheSkillGoalAndAHeroThatCannotActIgnoresIt()
    {
        var hero = new Hero();
        Assert.AreEqual(HeroRequestOutcome.Done, new HeroRequestHost(hero).Apply(new LockpickRequest("door:1", "item:picks")).Outcome);
        CollectionAssert.AreEqual(new[] { "lockpick door:1 item:picks run=False" }, hero.Calls);
        Assert.AreEqual(HeroRequestOutcome.Refused, new HeroRequestHost(new Hero { TalkStarts = false }).Apply(new LockpickRequest("door:1", "item:picks")).Outcome);
        var down = new Hero { State = new(new CellCoord(10, 10), 0, false, 0, false, false, false) };
        Assert.AreEqual(HeroRequestOutcome.Ignored, new HeroRequestHost(down).Apply(new LockpickRequest("door:1", "item:picks")).Outcome);
    }

    [TestMethod]
    public void AnAttackTheGateRefusesIsARefusal()
    {
        var hero = new Hero { TalkStarts = false, Click = new(true, false, false, false, true, HeroClickTarget.Critter) };
        Assert.AreEqual(HeroRequestOutcome.Refused, new HeroRequestHost(hero).Apply(new ObjectClickRequest("npc:1")).Outcome);
    }

    [TestMethod]
    public void AGateThatRefusesTheTalkIsARefusal()
    {
        var hero = new Hero { TalkStarts = false };
        Assert.AreEqual(HeroRequestOutcome.Refused, new HeroRequestHost(hero).Apply(new ObjectClickRequest("npc:1")).Outcome);
    }

    // ARC-DEV-174 (MIG13 S11b): the object click's use.

    [TestMethod]
    public void AnObjectClickOnSceneryStartsTheUseGoalRunning()
    {
        var hero = new Hero { Click = new(true, false, false, false, false, HeroClickTarget.Scenery) };
        var result = new HeroRequestHost(hero).Apply(new ObjectClickRequest("obj:1"));
        Assert.AreEqual(HeroRequestOutcome.Done, result.Outcome);
        Assert.AreEqual(HeroClickGoal.UseObject, result.Click);
        CollectionAssert.AreEqual(new[] { "use obj:1 container=False run=True" }, hero.Calls);
    }

    [TestMethod]
    public void AnObjectClickOnAContainerStartsGoalEightyOne()
    {
        var hero = new Hero { Click = new(true, false, false, false, false, HeroClickTarget.Container) };
        Assert.AreEqual(HeroClickGoal.UseContainer, new HeroRequestHost(hero).Apply(new ObjectClickRequest("obj:2")).Click);
        CollectionAssert.AreEqual(new[] { "use obj:2 container=True run=True" }, hero.Calls);
    }

    // ARC-DEV-175 (MIG13 S11c): the object click's pickup.

    [TestMethod]
    public void AnObjectClickOnAnItemStartsGoalFifteenRunning()
    {
        var hero = new Hero { Click = new(true, false, false, false, false, HeroClickTarget.Item) };
        var result = new HeroRequestHost(hero).Apply(new ObjectClickRequest("obj:3"));
        Assert.AreEqual(HeroRequestOutcome.Done, result.Outcome);
        Assert.AreEqual(HeroClickGoal.Pickup, result.Click);
        CollectionAssert.AreEqual(new[] { "pickup obj:3 run=True" }, hero.Calls);
    }

    [TestMethod]
    public void AnObjectClickOnADeadCreatureStartsGoalEightyOneAndOnACorpseInCombatModeNeedsAlt()
    {
        var hero = new Hero { Click = new(true, false, false, false, false, HeroClickTarget.Critter, TargetDead: true) };
        Assert.AreEqual(HeroClickGoal.UseContainer, new HeroRequestHost(hero).Apply(new ObjectClickRequest("obj:4")).Click);
        CollectionAssert.AreEqual(new[] { "use obj:4 container=True run=True" }, hero.Calls);
        hero.Calls.Clear();
        hero.Click = new(true, false, false, false, true, HeroClickTarget.Critter, TargetDead: true);
        var result = new HeroRequestHost(hero).Apply(new ObjectClickRequest("obj:4"));
        Assert.AreEqual(HeroRequestOutcome.Ignored, result.Outcome, "a corpse in combat mode without Alt does nothing");
        Assert.AreEqual(0, hero.Calls.Count);
        Assert.AreEqual(HeroClickGoal.UseContainer, new HeroRequestHost(hero).Apply(new ObjectClickRequest("obj:4", Alt: true)).Click, "with Alt it is looted");
    }

    // ARC-INPUT-1946 (0x4445A0): the Alt click on a loose item or a body out of combat mode builds no goal and runs no start branch; the port moves the target.
    [TestMethod]
    public void AnAltClickOnAnItemOrABodyOutOfCombatModeIsTheImmediateActionAndStartsNoGoal()
    {
        foreach (var click in new[] { new HeroClickFacts(true, false, false, false, false, HeroClickTarget.Item), new(true, false, false, false, false, HeroClickTarget.Critter, TargetDead: true) })
        {
            var hero = new Hero { Click = click, Context = new(true, 3, false, false) };
            var result = new HeroRequestHost(hero).Apply(new ObjectClickRequest("inv:5", Alt: true));
            Assert.AreEqual((HeroRequestOutcome.Done, HeroClickGoal.Immediate, (HeroClickStart?)null), (result.Outcome, result.Click, result.Start));
            CollectionAssert.AreEqual(new[] { "immediate inv:5" }, hero.Calls, "no goal, no queue, no flags, no interrupt");
            hero.ImmediateResult = HeroImmediateResult.TooFar;
            Assert.AreEqual(HeroRequestOutcome.Ignored, new HeroRequestHost(hero).Apply(new ObjectClickRequest("inv:5", Alt: true)).Outcome, "out of reach: nothing moved");
            hero.ImmediateResult = HeroImmediateResult.None;
            Assert.AreEqual(HeroRequestOutcome.Ignored, new HeroRequestHost(hero).Apply(new ObjectClickRequest("inv:5", Alt: true)).Outcome);
        }
        var inCombat = new Hero { Click = new(true, false, false, false, true, HeroClickTarget.Item) };
        Assert.AreEqual(HeroClickGoal.Pickup, new HeroRequestHost(inCombat).Apply(new ObjectClickRequest("inv:5", Alt: true)).Click, "in combat mode Alt on an item still picks it up");
        Assert.IsFalse(inCombat.Calls.Any(c => c.StartsWith("immediate")));
        var plain = new Hero { Click = new(true, false, false, false, false, HeroClickTarget.Item) };
        Assert.AreEqual(HeroClickGoal.Pickup, new HeroRequestHost(plain).ClickGoalOf("inv:5", alt: false, shift: false));
        Assert.AreEqual(HeroClickGoal.Immediate, new HeroRequestHost(plain).ClickGoalOf("inv:5", alt: true, shift: false));
    }

    // ---- ARC-DEV-365 (T-g): the item use goals 39 and 41 ----

    [TestMethod]
    public void AnItemUseRequestStartsGoal39RunningAndShiftSetsTheNoWalkFlag()
    {
        var hero = new Hero { Input = new(AlwaysRunOption: false, NumLockRun: false) };
        var host = new HeroRequestHost(hero);
        var result = host.Apply(new UseItemRequest("kit:3", "npc:2", Ctrl: true, Shift: true));
        Assert.AreEqual((HeroRequestOutcome.Done, true), (result.Outcome, result.Run));
        CollectionAssert.AreEqual(new[] { "use-item kit:3 npc:2 run=True nowalk=True" }, hero.Calls);
        hero.Calls.Clear();
        Assert.IsTrue(host.Apply(new UseItemRequest("kit:3", "npc:2", Ctrl: false, Shift: false)).Run, "as a click on an object, with Always Run off");
        CollectionAssert.AreEqual(new[] { "use-item kit:3 npc:2 run=True nowalk=False" }, hero.Calls);
    }

    // 0x462CC0 starts the healing at once and the cursor returns before its Shift test.
    [TestMethod]
    public void ShiftKeepsNoHealerFromWalkingUp()
    {
        var hero = new Hero { Input = new(AlwaysRunOption: true, NumLockRun: false) };
        new HeroRequestHost(hero).Apply(new UseItemRequest("kit:3", "npc:2", Ctrl: false, Shift: true, Skill: true));
        CollectionAssert.AreEqual(new[] { "use-item kit:3 npc:2 run=True nowalk=False skill" }, hero.Calls);
    }

    // The skill starters 0x4350F0 and 0x4352C0 ask the always-run rule 0x4304C0 for a player character; the use on a tile asks none in the original, which the host of the runs keeps (ledger R6718-2, R6718-3).
    [TestMethod]
    [DataRow(false, false, false, false)]
    [DataRow(false, true, false, true)]
    [DataRow(false, false, true, true)]
    [DataRow(true, false, false, true)]
    [DataRow(true, true, false, false)]
    [DataRow(true, false, true, true)]
    public void ASkillAndAUseOnATileRunByTheAlwaysRunRule(bool option, bool ctrl, bool numLock, bool runs)
    {
        foreach (var request in new HeroRequest[]
        {
            new PickPocketRequest("npc:1", "item:1", false, ctrl), new LockpickRequest("door:1", "item:picks", ctrl), new UseItemRequest("kit:3", "npc:2", ctrl, false, Skill: true), new UseItemOnTileRequest("kit:3", new(3, 4), ctrl),
        })
        {
            var hero = new Hero { Input = new(option, numLock) };
            Assert.AreEqual(HeroRequestOutcome.Done, new HeroRequestHost(hero).Apply(request).Outcome);
            StringAssert.Contains(hero.Calls.Single(), $"run={runs}");
        }
    }

    [TestMethod]
    public void AnItemUseRequestIsIgnoredForAHeroThatCannotActAndRefusedWhenTheStartIs()
    {
        var down = new Hero { State = new(new CellCoord(10, 10), 5, false, 0, false, false, false) };
        Assert.AreEqual(HeroRequestOutcome.Ignored, new HeroRequestHost(down).Apply(new UseItemRequest("kit:3", "npc:2", false, false)).Outcome);
        Assert.AreEqual(HeroRequestOutcome.Ignored, new HeroRequestHost(down).Apply(new UseItemOnTileRequest("kit:3", new(3, 4))).Outcome);
        Assert.AreEqual(0, down.Calls.Count);
        var refused = new Hero { TalkStarts = false };
        Assert.AreEqual(HeroRequestOutcome.Refused, new HeroRequestHost(refused).Apply(new UseItemRequest("kit:3", "npc:2", false, false)).Outcome);
        Assert.AreEqual(HeroRequestOutcome.Refused, new HeroRequestHost(refused).Apply(new UseItemOnTileRequest("kit:3", new(3, 4))).Outcome);
    }

    [TestMethod]
    public void AnItemUseOnATileRequestStartsGoal41WithNoRunFlag()
    {
        var hero = new Hero();
        var result = new HeroRequestHost(hero).Apply(new UseItemOnTileRequest("kit:3", new(3, 4)));
        Assert.AreEqual((HeroRequestOutcome.Done, false), (result.Outcome, result.Run));
        CollectionAssert.AreEqual(new[] { "use-item-tile kit:3 3,4 run=False" }, hero.Calls);
    }
}
