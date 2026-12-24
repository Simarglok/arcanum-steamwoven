using System.Collections.Immutable;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Simulation.Tests.Ai;

/// <summary>ARC-COMBAT-5524 (0x42E9B0 with 0x4B8040, GT230): the hero's fast walk of a round over a fake world, each stop of the row in both rule modes.</summary>
[TestClass]
public sealed class HeroFastWalkTests
{
    private static readonly CellCoord Start = new(10, 10);

    private sealed class Doors : IAiDoorWorld
    {
        public bool DoorValid(string door) => true;
        public bool DoorOpen(string door) => false;
        public bool DoorBusy(string door) => false;
        public bool DoorRefusesOpen(string opener, string door) => false;
        public bool DoorHeld(string door) => false;
        public bool DoorStaysOpen(string door) => false;
        public bool DoorRound => true;
        public bool DoorwayOccupied(string door) => false;
        public bool StartDoorRun(string door, GoalType goal, string opener) => true;
        public bool DoorStep(string door, bool opening) => true;
        public int DoorStepMs(string door) => 100;
        public void PlayDoorSound(string door, DoorSound sound) { }
        public void SnapDoorClosed(string door) { }
    }

    private sealed class World : IAiHeroWalkWorld
    {
        public CellCoord At = Start;
        public bool Fast = true, Original, IsDown, Straight, Overdraft;
        public int Points = 20, Paid, TimedSteps, PlanCap = 8;
        public CellCoord? Critter, Trap, Door, Closed, Window, Script, FallsPaying;
        public bool Waits;
        public readonly List<CellCoord> Entered = [];
        public readonly List<(CellCoord Before, CellCoord To)> Jumps = [];
        public readonly List<string> Order = [];

        public CellCoord? Tile() => At;
        public int Encumbrance => 0;
        public bool Down => IsDown;
        public bool InRound => true;
        public AiHeroPlan PlanWalk(CellCoord destination, bool running, bool straight)
        {
            var cells = ImmutableArray.CreateBuilder<CellCoord>();
            for (var at = At; at != destination;) cells.Add(at = new(at.X + Math.Sign(destination.X - at.X), at.Y + Math.Sign(destination.Y - at.Y)));
            return new(AiHeroPlanOutcome.Found, cells.ToImmutable(), Straight || straight);
        }

        public AiStepBlock StepBlocked(CellCoord from, CellCoord next, bool lastOfSegment) => Original && lastOfSegment && Critter == next ? AiStepBlock.Occupied : AiStepBlock.Clear;
        public int BeginStep(CellCoord from, CellCoord next, bool running) { TimedSteps++; Points -= 2; At = next; return 100; }
        public bool StepPending(CellCoord from, CellCoord to) => false;
        public bool FollowRoute(CellCoord destination) => false;
        public bool RouteFollowing(CellCoord destination) => false;
        public bool NeedsTurn(int rotation) => false;
        public int TurnStep(int rotation) => 0;
        public bool StepUnpaid { get; private set; }
        public bool ChargeReplanStep(CellCoord at, bool running)
        {
            Assert.AreEqual(At, at, "the payment is made where the hero stands");
            var cost = running ? 1 : 2;
            if (Points < cost && !(Overdraft && Points > 0)) { Points = 0; StepUnpaid = true; Order.Add("unpaid"); return false; }
            Points = Math.Max(Points - cost, 0); Paid++;
            if (FallsPaying is { } last && Paid > last.X - Start.X) IsDown = true;
            return true;
        }

        public bool FastWalk => Fast;
        public bool FastWalkIsOneJump => Original;
        public int ActionPoints => Points;
        public bool StepAtOnce(CellCoord from, CellCoord next, bool running, bool untested, bool straight)
        {
            StepUnpaid = false;
            if (Critter == next || Trap == next || Closed == next || !ChargeReplanStep(from, running)) return false;
            At = next; Entered.Add(next);
            if (next == Script) Waits = true;
            return true;
        }
        public bool EnteredTileWaits => Waits;
        public bool StepOpen(CellCoord from, CellCoord next) => Closed != next && Critter != next;
        public bool Ranged, Settled = true;
        public readonly List<AiExecutorReason> AttackEnd = [];
        public bool AttackRanged(string target) => Ranged;
        public void AttackEnds(string target, AiExecutorReason reason) => AttackEnd.Add(reason);
        public AiHeroAttackTarget? AttackTarget(string target) => new(X(40));
        public bool AttackPossible(string target) => true;
        public CellCoord? AttackApproachTile(string target) => X(39);
        bool IAiHeroWalkWorld.HeroSettled => Settled;
        public bool NoticesTrap(CellCoord next) => Trap == next;
        public void NextTurnDecides() => Order.Add("next decides at " + At.X);
        public void JumpTo(CellCoord before, CellCoord to) { Jumps.Add((before, to)); At = to; Order.Add("jump"); }
        IAiDoorWorld? IAiHeroWalkWorld.Doors => Door is null ? null : new Doors();
        public string? ClosedDoorOn(CellCoord from, CellCoord next) => Door == next ? "door:1" : null;
        public bool WindowOn(CellCoord from, CellCoord next) => Window == next;
    }

    private static CellCoord X(int x) => new(x, 10);
    private static GoalRun Run(CellCoord destination, bool run = false) =>
        new("pc", default, new GoalFrame(GoalType.MoveToTile, tile: destination)) { Flags = run ? GoalRunFlags.Running : GoalRunFlags.None };

    // Drives the run to its end; the time is the sum of the delays.
    private static (AiRunEnd End, long Ms) Drive(World w, CellCoord destination, bool run = false, Action<World>? between = null)
    {
        var r = Run(destination, run); long ms = 0;
        for (var i = 0; i < 100; i++)
        {
            var step = AiExecutorRules.StepHeroWalk(r, w);
            if (step.Ended) return (step.End, ms);
            ms += step.DelayMs; r = step.Run!; between?.Invoke(w);
        }
        throw new InvalidOperationException("the walk did not end");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void TheRowPaysEveryTileAndStopsAtThePathsEnd(bool original)
    {
        var w = new World { Original = original };
        var (_, ms) = Drive(w, X(15));
        Assert.AreEqual(X(15), w.At);
        Assert.AreEqual((5, 10, 0), (w.Paid, w.Points, w.TimedSteps), "five tiles at 2, none of them a timed step");
        Assert.IsTrue(ms <= 2, $"no time passes: {ms}");
        if (original) CollectionAssert.AreEqual(new[] { (X(14), X(15)) }, w.Jumps, "one relocation, facing as the last step");
        else CollectionAssert.AreEqual(new[] { X(11), X(12), X(13), X(14), X(15) }, w.Entered, "every tile is entered");
    }

    [TestMethod]
    public void WithoutTheOptionTheWalkStaysTileByTile()
    {
        foreach (var original in new[] { false, true })
        {
            var w = new World { Fast = false, Original = original };
            var (_, ms) = Drive(w, X(14));
            Assert.AreEqual((4, 400L, 0, 0), (w.TimedSteps, ms, w.Jumps.Count, w.Entered.Count));
        }
    }

    [TestMethod]
    public void ARunPaysOneATile()
    {
        foreach (var original in new[] { false, true })
        {
            var w = new World { Original = original, Points = 5 };
            Drive(w, X(18), run: true);
            Assert.AreEqual((X(15), 0), (w.At, w.Points));
        }
    }

    // Point 3 of the comment on #5524: the stored path's 8 tiles end the original's walk; Steamwoven goes on.
    [TestMethod]
    public void TheEighthTileEndsTheWalkInOriginalAlone()
    {
        var o = new World { Original = true, Points = 60 };
        Drive(o, X(34));
        Assert.AreEqual((X(18), 1, 44), (o.At, o.Jumps.Count, o.Points));
        var s = new World { Points = 60 };
        Drive(s, X(34));
        Assert.AreEqual((X(34), 24, 12), (s.At, s.Entered.Count, s.Points));
        var far = new World { Points = 200 };
        Assert.AreEqual(AiRunEnd.Finished, Drive(far, X(90)).End, "a long row stays under the stepper's node guard");
        Assert.AreEqual(X(90), far.At);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void NoActionPointsLeftEndTheRowWithoutAnotherPayment(bool original)
    {
        var w = new World { Original = original, Points = 6 };
        Drive(w, X(17));
        Assert.AreEqual((X(13), 3, 0), (w.At, w.Paid, w.Order.Count(o => o == "unpaid")));
        // The overdraft: the last tile is covered with 1 point and ends the row.
        w = new World { Original = original, Points = 5, Overdraft = true };
        Drive(w, X(17));
        Assert.AreEqual((X(13), 0), (w.At, w.Points));
    }

    // Point 2 (B5): Original's next participant decides with the hero on its old tile.
    [TestMethod]
    public void AFailedPaymentKeepsTheCoveredTilesAndLetsTheNextDecideFirstInOriginalAlone()
    {
        var o = new World { Original = true, Points = 5 };
        Drive(o, X(17));
        Assert.AreEqual(X(12), o.At);
        CollectionAssert.AreEqual(new[] { "unpaid", "next decides at 10", "jump" }, o.Order);
        var s = new World { Points = 5 };
        Drive(s, X(17));
        Assert.AreEqual(X(12), s.At);
        CollectionAssert.AreEqual(new[] { "unpaid" }, s.Order, "the hero stands on the covered tile when the turn passes");
    }

    [TestMethod]
    public void ALivingCritterStopsTheRow()
    {
        // B3: Original pays the refused last tile, Steamwoven does not.
        var o = new World { Original = true, Critter = X(15) };
        Drive(o, X(15));
        Assert.AreEqual((X(14), 5), (o.At, o.Paid));
        var s = new World { Critter = X(15) };
        Drive(s, X(15));
        Assert.AreEqual((X(14), 4), (s.At, s.Paid));
        // A critter that came onto a middle tile is passed over in Original.
        o = new World { Original = true, Critter = X(12) };
        Drive(o, X(15));
        Assert.AreEqual(X(15), o.At);
        s = new World { Critter = X(12) };
        Drive(s, X(15));
        Assert.AreEqual(X(11), s.At);
    }

    [TestMethod]
    [DataRow(false, 2)]
    [DataRow(true, 3)]
    public void ANoticedTrapStopsTheRowBeforeItsTile(bool original, int paid)
    {
        var w = new World { Original = original, Trap = X(13) };
        Drive(w, X(16));
        Assert.AreEqual((X(12), paid), (w.At, w.Paid));
    }

    // Point 4: a row of no tile moves and turns nowhere.
    [TestMethod]
    [DataRow(false, 0)]
    [DataRow(true, 1)]
    public void ATrapOnTheFirstTileCoversNothing(bool original, int paid)
    {
        var w = new World { Original = original, Trap = X(11) };
        Drive(w, X(16));
        Assert.AreEqual((Start, paid, 0), (w.At, w.Paid, w.Jumps.Count));
    }

    // B2, B3: a refused tile further on is asked on Original's straight-line run alone, and paid there.
    [TestMethod]
    public void ARefusedTileStopsAStraightRowAndIsPaidInOriginalAlone()
    {
        var o = new World { Original = true, Straight = true, Closed = X(13) };
        Drive(o, X(16));
        Assert.AreEqual((X(12), 3), (o.At, o.Paid));
        o = new World { Original = true, Closed = X(13) };
        Drive(o, X(16));
        Assert.AreEqual(X(16), o.At, "nothing tests a tile past the first on an ordinary path");
        foreach (var straight in new[] { false, true })
        {
            var s = new World { Straight = straight, Closed = X(13) };
            Drive(s, X(16));
            Assert.AreEqual((X(12), 2), (s.At, s.Paid));
        }
    }

    // B2: the door nodes run once, before the jump.
    [TestMethod]
    public void OriginalOpensTheFirstTilesDoorAndPassesALaterOne()
    {
        var w = new World { Original = true, Door = X(13) };
        Drive(w, X(16));
        Assert.AreEqual(X(16), w.At);
        w = new World { Original = true, Door = X(11) };
        var r = Run(X(16));
        var step = AiExecutorRules.StepHeroWalk(r, w);
        Assert.AreEqual(GoalType.OpenDoor, step.Run!.Top.Goal);
        Assert.AreEqual((Start, 0), (w.At, w.Paid));
        w = new World { Original = true, Straight = true, Door = X(13) };
        Drive(w, X(16));
        Assert.AreEqual(X(12), w.At, "a straight-line run is refused by it");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AWindowOnTheFirstTileIsVaultedAsOnAnyWalkAndTheRowGoesOn(bool original)
    {
        var w = new World { Original = original, Window = X(11) };
        Drive(w, X(15));
        Assert.AreEqual((X(15), 1), (w.At, w.TimedSteps));
    }

    [TestMethod]
    public void ALaterWindowIsVaultedInSteamwovenAndPassedInOriginal()
    {
        var s = new World { Window = X(13) };
        Drive(s, X(15));
        Assert.AreEqual((X(15), 1), (s.At, s.TimedSteps));
        var o = new World { Original = true, Window = X(13) };
        Drive(o, X(15));
        Assert.AreEqual((X(15), 0), (o.At, o.TimedSteps));
    }

    // Point 5 (B6): a hero the payment knocks out ends the row where it stands and pays nothing more.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AHeroThatFallsEndsTheRow(bool original)
    {
        var w = new World { Original = original, FallsPaying = X(12) };
        Drive(w, X(17));
        Assert.AreEqual(3, w.Paid);
        Assert.AreEqual(original ? X(12) : X(13), w.At, "Steamwoven falls on the tile it entered, as on an ordinary walk");
        Assert.IsFalse(w.Order.Contains("unpaid"));
    }

    // Point 1 (B1): in Steamwoven the walk waits for the script of a tile it entered.
    [TestMethod]
    public void AScriptOnACoveredTileRunsBeforeTheRowGoesOn()
    {
        var w = new World { Script = X(13) };
        var waited = false;
        Drive(w, X(16), between: x => { if (!x.Waits) return; waited = true; Assert.AreEqual(X(13), x.At); x.Waits = false; });
        Assert.IsTrue(waited);
        Assert.AreEqual(X(16), w.At);
    }

    // Goal 61: the jump goes back to goal 8, which plans again; at 0 points the run is over.
    [TestMethod]
    public void AnApproachPlansAgainAfterAJump()
    {
        var w = new World { Original = true, Points = 60 };
        var run = new GoalRun("pc", default, new GoalFrame(GoalType.Talk, "npc:1")).WithFrames([new GoalFrame(GoalType.Talk, "npc:1"), new GoalFrame(GoalType.MoveNear, "npc:1"),
            new GoalFrame(GoalType.MoveToTile, tile: X(30))]);
        var step = AiExecutorRules.StepHeroWalk(run, w);
        Assert.IsFalse(step.Ended);
        Assert.AreEqual((X(18), GoalType.MoveNear), (w.At, step.Run!.Top.Goal));
        w = new World { Original = true, Points = 6 };
        Assert.IsTrue(AiExecutorRules.StepHeroWalk(run, w).Ended);
    }

    // AP5: a melee attack's walk (goal 61) approaches again after a jump, a ranged one's (goal 80) ends the attack.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnAttacksJumpApproachesAgainOrEndsARangedAttack(bool ranged)
    {
        var w = new World { Original = true, Points = 60, Ranged = ranged };
        var run = new GoalRun("pc", default, new GoalFrame(GoalType.Attack, "atk:1"));
        var step = AiExecutorRules.StepHeroWalk(run, w);
        Assert.AreEqual((X(18), ranged, ranged ? 1 : 0), (w.At, step.Ended, w.AttackEnd.Count));
        if (!ranged) Assert.AreEqual(GoalType.Attack, step.Run!.Top.Goal);
        // Steamwoven walks on to the approach in one go.
        w = new World { Points = 60, Ranged = ranged };
        for (step = AiExecutorRules.StepHeroWalk(run, w); !step.Ended && w.At != X(39); step = AiExecutorRules.StepHeroWalk(step.Run!, w)) { }
        Assert.AreEqual(X(39), w.At);
    }

    [TestMethod]
    public void AStepStillPlayedEndsBeforeTheFastWalkPlans()
    {
        var w = new World { Settled = false };
        var step = AiExecutorRules.StepHeroWalk(Run(X(15)), w);
        Assert.AreEqual((false, Start), (step.Ended, w.At));
        w.Settled = true;
        while (!step.Ended) step = AiExecutorRules.StepHeroWalk(step.Run!, w);
        Assert.AreEqual(X(15), w.At);
    }
}
