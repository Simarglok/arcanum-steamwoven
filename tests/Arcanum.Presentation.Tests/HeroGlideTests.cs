using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.World;
using GamepadLab.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Hand = Arcanum.Presentation.Tests.StickPaceTests.Hand;

namespace Arcanum.Presentation.Tests;

/// <summary>The hero's drawn body under the gamepad's stick (<see cref="HeroGlide"/>), in numbers. Invented ground; the grid, the goal table, the held walk and the body are the game's.</summary>
[TestClass]
public sealed class HeroGlideTests
{
    /// <summary>The largest turn of the drawn way in a sixtieth of a second, in degrees: with a stick held still, and with one that is turned.</summary>
    private const double SteadyTurn = 3, TurnedTurn = 22;

    private static readonly Vec2 Foot = new(AreaGridSession.LocationOriginX, 20);
    private static Vec2 Middle(CellCoord cell) => DiagnosticActorMotion.Project(new(cell.X, cell.Y)) + Foot;
    private static CellCoord Under(Vec2 body) { var at = DiagnosticActorMotion.Unproject(body - Foot); return new((int)Math.Round(at.X), (int)Math.Round(at.Y)); }
    private static double Way(Vec2 v) => Math.Atan2(v.Y, v.X) * 180 / Math.PI;
    private static double Between(double a, double b) => Math.Abs(Math.IEEERemainder(a - b, 360));
    private static Hand Start(int rate, double degrees, IReadOnlySet<CellCoord>? walls = null) => new(rate, start: new(32, 32), walls: walls) { Glides = true, Degrees = degrees };

    // The largest turn between two frames in which he moves by more than a third of a point.
    private static double Turn(IReadOnlyList<(Vec2 At, double Ms)> bodies)
    {
        var most = 0d;
        for (var i = 2; i < bodies.Count; i++)
        {
            var (a, b) = (bodies[i - 1].At - bodies[i - 2].At, bodies[i].At - bodies[i - 1].At);
            if (a.Length > .33 && b.Length > .33) most = Math.Max(most, Between(Way(a), Way(b)));
        }
        return most;
    }

    [TestMethod]
    [DataRow(30), DataRow(60), DataRow(120)]
    public void LetGoHeComesToRestWithin150MsOnTheCellThatCounts(int rate)
    {
        var (longest, furthest) = (0d, 0d);
        foreach (var degrees in new[] { 0d, 10, 27, 45, 90, 160, 200, 250, 300 })
            for (var frames = rate / 2; frames < rate / 2 + rate * 6 / 10; frames++)
            {
                using var hand = Start(rate, degrees);
                for (var i = 0; i < frames; i++) hand.Push(1);
                var (from, count) = (hand.Bodies[^1], hand.Grid.State.CommittedCell);
                for (var i = 0; i < rate; i++)
                {
                    hand.Push(0);
                    Assert.AreEqual(MovementPhase.Settled, hand.Grid.State.Phase, "the grid stops with the stick");
                    Assert.AreEqual(count, hand.Grid.State.CommittedCell);
                }
                var last = hand.Bodies.FindLastIndex(body => (body.At - hand.Bodies[^1].At).Length > .01);
                longest = Math.Max(longest, hand.Bodies[last + 1].Ms - from.Ms);
                furthest = Math.Max(furthest, (hand.Bodies[^1].At - from.At).Length);
                Assert.AreEqual(count, Under(hand.Bodies[^1].At), $"{rate}/s {degrees} after {frames} frames: he stands on the cell that counts");
                Assert.AreEqual(ActorDiagnosticAction.Idle, hand.Actor.State.Action);
            }
        Console.WriteLine($"{rate}/s: at rest after {longest:F0} ms at most, {furthest:F1} points further at most");
        Assert.IsTrue(longest <= 150, $"{longest} ms");
        Assert.IsTrue(furthest <= 20, $"{furthest} points");
    }

    [TestMethod]
    public void OverMixedStepsTheDrawnWayIsTheLineOfTheStick()
    {
        var (most, widest, pulse) = (0d, 0d, 0d);
        for (var degrees = 0; degrees < 360; degrees += 5)
        {
            using var hand = Start(60, degrees);
            for (var i = 0; i < 180; i++) hand.Push(1);
            Assert.IsTrue(hand.Entered.Count >= 5, $"{degrees}: {hand.Entered.Count} cells");
            var (turn, begun) = (Turn(hand.Bodies), hand.Bodies.FindIndex(body => body.At != hand.Bodies[0].At));
            most = Math.Max(most, turn);
            var along = new Vec2(Math.Cos(degrees * Math.PI / 180), Math.Sin(degrees * Math.PI / 180));
            foreach (var (at, _) in hand.Bodies) widest = Math.Max(widest, Math.Abs(along.X * (at - hand.Bodies[0].At).Y - along.Y * (at - hand.Bodies[0].At).X) - Math.Tan(5 * Math.PI / 180) * (at - hand.Bodies[0].At).Length);
            // The speed along the line after the first half second, between its slowest and its fastest tenth of a second.
            var paces = Enumerable.Range(0, hand.Bodies.Count - 50).Select(i => (hand.Bodies[i + 50].At - hand.Bodies[i + 44].At).Length).ToArray();
            pulse = Math.Max(pulse, paces.Max() / paces.Min());
            Assert.IsTrue(turn <= SteadyTurn, $"{degrees}: {turn:F1} degrees in a frame, he began in frame {begun}");
        }
        Console.WriteLine($"steady stick: {most:F2} degrees in a frame at most, {widest:F2} points beside the line (beyond the 5 degrees of the straight ways), the fastest tenth of a second {pulse:F2} times the slowest");
        Assert.IsTrue(widest <= 1, $"{widest}");
    }

    [TestMethod]
    public void AStickThatIsTurnedTurnsTheWayWithoutACorner()
    {
        var most = 0d;
        foreach (var (any, speed) in new[] { (true, 45), (true, 90), (true, 180), (false, 45), (false, 90) })
        {
            using var hand = Start(60, 20);
            for (var i = 0; i < 480; i++) { if (any) hand.Degrees = 20 + i * speed / 60d; else (hand.Degrees, hand.Way) = (null, DiagnosticGridActor.Resolve(new(Math.Cos(i * speed / 60d * Math.PI / 180), Math.Sin(i * speed / 60d * Math.PI / 180)))!.Value); hand.Push(1); }
            var turn = Turn(hand.Bodies);
            Console.WriteLine($"any angle {any}, turned {speed} degrees a second: {turn:F1} degrees in a frame at most");
            most = Math.Max(most, turn);
        }
        Assert.IsTrue(most <= TurnedTurn, $"{most}");
    }

    [TestMethod]
    public void HeNeverStandsInSomethingThatBlocks()
    {
        var frames = 0;
        for (var seed = 0; seed < 24; seed++)
        {
            var random = new Random(seed);
            var walls = new HashSet<CellCoord>();
            for (var x = 0; x < 64; x++) for (var y = 0; y < 64; y++)
                if (x is < 24 or > 40 || y is < 24 or > 40 || random.Next(6) == 0 && (x, y) != (32, 32)) walls.Add(new(x, y));
            using var hand = Start(60, 0, walls);
            for (var i = 0; i < 1500; i++, frames++)
            {
                if (random.Next(40) == 0) hand.Degrees = random.Next(360);
                var push = i % 200 < 150 && random.Next(300) != 0 ? 1 : 0;
                var before = hand.Actor.FootAnchor;
                hand.Push(push);
                var (body, state) = (hand.Actor.FootAnchor, hand.Grid.State);
                Assert.IsFalse(walls.Contains(Under(body)), $"seed {seed} frame {i}: in the wall {Under(body)}");
                Assert.IsTrue((body - before).Length <= 14, $"seed {seed} frame {i}: a jump of {(body - before).Length:F1}, {state.CommittedCell} {state.Phase} off {hand.Actor.Glide.Offset}");
                if (i % 200 < 175 || state.Phase != MovementPhase.Settled) continue;
                // At rest: on his cell, and well inside it towards each wall beside it.
                Assert.AreEqual(state.CommittedCell, Under(body));
                var off = DiagnosticActorMotion.Unproject(body - Middle(state.CommittedCell));
                foreach (var (way, lean) in new[] { (NeighborDirection.XPlus, off.X), (NeighborDirection.XMinus, -off.X), (NeighborDirection.YPlus, off.Y), (NeighborDirection.YMinus, -off.Y) })
                    if (walls.Contains(RoutePlanner.Neighbor(state.CommittedCell, way))) Assert.IsTrue(lean <= HeroGlide.ShutEdge + 1e-6, $"seed {seed} frame {i}: {lean} towards {way}");
            }
        }
        Console.WriteLine($"{frames} frames among walls");
    }

    // A tap shorter than half a tile brings no new cell, but the next one goes on from where he stands, and never backwards.
    [TestMethod]
    public void TapsGoOnFromWhereHeStands()
    {
        foreach (var degrees in new[] { 0d, 27, 90, 200 })
        {
            using var hand = Start(60, degrees);
            var along = new Vec2(Math.Cos(degrees * Math.PI / 180), Math.Sin(degrees * Math.PI / 180));
            var (gone, moving) = (0d, 0);
            for (var i = 0; i < 360; i++)
            {
                var before = hand.Actor.FootAnchor;
                hand.Push(i % 30 < 10 ? 1 : 0);
                var step = hand.Actor.FootAnchor - before;
                var forward = step.X * along.X + step.Y * along.Y;
                Assert.IsTrue(forward >= -2, $"{degrees} frame {i}: {forward:F2} backwards");
                gone += forward; if (forward > .3) moving++;
            }
            Console.WriteLine($"{degrees}: {gone:F0} points by 12 taps, {hand.Entered.Count} cells, {moving} frames in motion");
            Assert.IsTrue(hand.Entered.Count >= 3, $"{degrees}: {hand.Entered.Count} cells");
            Assert.AreEqual(hand.Grid.State.CommittedCell, Under(hand.Actor.FootAnchor));
        }
    }

    [TestMethod]
    [DataRow(30), DataRow(60), DataRow(120)]
    public void WhenAFightBeginsHeIsInTheMiddleWithin150MsAndNothingIsSpent(int rate)
    {
        var far = 0d;
        for (var frames = rate / 2; frames < rate; frames++)
        {
            using var hand = Start(rate, 20);
            for (var i = 0; i < frames; i++) hand.Push(1);
            for (var i = 0; i < rate / 3; i++) hand.Push(0);
            var (state, charged, off) = (hand.Grid.State, hand.Charged.Count, hand.Actor.Glide.Offset.Length);
            far = Math.Max(far, off);
            hand.Fights = true;
            var begun = hand.Ms;
            var jump = 0d;
            while (hand.Actor.Glide.Offset != default)
            {
                var before = hand.Actor.FootAnchor;
                hand.Push(0);
                jump = Math.Max(jump, (hand.Actor.FootAnchor - before).Length);
                Assert.IsTrue(hand.Ms - begun <= 150 + 1e-6, $"{rate}/s: {hand.Ms - begun} ms from {off:F1} points");
            }
            Assert.IsTrue(jump <= off * 1.6 * (1000d / rate) / (HeroGlide.MiddleSeconds * 1000) + 1e-6, $"a jump of {jump:F1} of {off:F1}");
            Assert.AreEqual((state.CommittedCell, MovementPhase.Settled, charged), (hand.Grid.State.CommittedCell, hand.Grid.State.Phase, hand.Charged.Count), "no step and no point");
            Assert.AreEqual(Middle(state.CommittedCell), hand.Actor.FootAnchor);
            // In the fight the stick takes him from middle to middle.
            for (var i = 0; i < rate; i++) { hand.Push(1); Assert.AreEqual(default, hand.Actor.Glide.Offset); }
            for (var i = 0; i < rate; i++) hand.Push(0);
            Assert.AreEqual(Middle(hand.Grid.State.CommittedCell), hand.Actor.FootAnchor);
        }
        Assert.IsTrue(far > 10, $"he stood {far:F1} points off at most");
    }

    [TestMethod]
    public void AFightThatBeginsInAStepTakesHimToTheMiddleToo()
    {
        for (var frames = 20; frames < 60; frames++)
        {
            using var hand = Start(60, 20);
            for (var i = 0; i < frames; i++) hand.Push(1);
            hand.Fights = true;
            for (var i = 0; i < 9; i++) hand.Push(1);
            Assert.AreEqual(default, hand.Actor.Glide.Offset, $"{frames}");
        }
    }

    [TestMethod]
    public void TheThreeReadersOfThePictureSeeOneBodyAndTheRulesTheCell()
    {
        using var hand = Start(60, 20);
        for (var i = 0; i < 47; i++) hand.Push(1);
        for (var i = 0; i < 30; i++) hand.Push(0);
        var (actor, cell, offset) = (hand.Actor, hand.Grid.State.CommittedCell, hand.Actor.Glide.Offset);
        Assert.IsTrue(offset.Length > 3, $"{offset}");
        var (x, y) = actor.DrawnOffset(hand.Grid.State);
        Assert.AreEqual(((int)Math.Round(offset.X), (int)Math.Round(offset.Y)), (x, y), "the texts over his head");
        var placed = actor.Placement();
        Assert.AreEqual(((long?)cell.X, (long?)cell.Y, (int?)x, (int?)y), (placed.MapX, placed.MapY, placed.InstanceOffsetX, placed.InstanceOffsetY), "the body, its shadow, its ring and its light");
        Assert.AreEqual(Middle(cell) + offset, actor.FootAnchor, "the camera");
        var read = actor.WithoutGlide(placed);
        Assert.AreEqual(((int?)0, (int?)0), (read.InstanceOffsetX, read.InstanceOffsetY), "the light a rule reads");
        Assert.AreEqual((0, 0), actor.Rest, "the offset a save keeps");
        Assert.AreEqual(new(cell.X, cell.Y), hand.Session.QueryActor().Cell is var stood ? new CellCoord((int)stood.X, (int)stood.Y) : default);
        // Another window of the map: the same hero stays where he is seen; another place: in the middle.
        actor.KeepsGlide = true; actor.Configure(hand.Grid.Snapshot, hand.Grid.State.Time, chart: hand.Grid.Chart, start: cell); actor.KeepsGlide = false;
        Assert.AreEqual(Middle(cell) + offset, actor.FootAnchor);
        Assert.IsTrue(actor.Relocate(new(30, 30)));
        Assert.AreEqual(Middle(new(30, 30)), actor.FootAnchor);
    }

    // The hosts run a trap, a tile's script, a jump point and another sector's entry when the step begins (Charged names each begin), so such a step is never given up and begun again.
    [TestMethod]
    public void AStepThatHasRunSomethingIsFinished()
    {
        foreach (var degrees in new[] { 0d, 27, 90, 200 })
        {
            using var hand = Start(60, degrees);
            hand.Acts = cell => cell != new CellCoord(32, 32);
            for (var i = 0; i < 360; i++)
            {
                hand.Push(i % 60 < 7 + i / 60 ? 1 : 0);
                if (i % 60 == 59) Assert.AreEqual(MovementPhase.Settled, hand.Grid.State.Phase);
            }
            Assert.IsTrue(hand.Charged.Count >= 3, $"{degrees}: {hand.Charged.Count}");
            CollectionAssert.AllItemsAreUnique(hand.Charged, "no cell is entered twice");
            CollectionAssert.AreEqual(hand.Charged.Select(step => step.To).ToArray(), hand.Entered, "each step that began was entered");
        }
        // Without anything to run a tap before the half leaves him on his cell, and the next one begins the step anew.
        using var free = Start(60, 90);
        for (var i = 0; i < 120; i++) free.Push(i % 60 < 9 ? 1 : 0);
        Assert.IsTrue(free.Charged.Count > free.Entered.Count, $"{free.Charged.Count} {free.Entered.Count}");
    }

    [TestMethod]
    public void TheKeyboardWalksHimToTheMiddleAsBefore()
    {
        using var keys = Start(60, 20); using var off = Start(60, 20);
        (keys.Keyboard, off.Keyboard, off.Glides) = (true, true, false);
        for (var i = 0; i < 300; i++)
        {
            var push = i % 50 < 12 ? 1 : 0;
            keys.Push(push); off.Push(push);
            Assert.AreEqual((off.Grid.State.CommittedCell, off.Grid.State.Phase, off.Actor.FootAnchor), (keys.Grid.State.CommittedCell, keys.Grid.State.Phase, keys.Actor.FootAnchor), $"frame {i}");
        }
        Assert.IsTrue(keys.Entered.Count >= 3);
    }

    [TestMethod]
    public void WithTheOptionOffNothingChanges()
    {
        using var on = Start(60, 20); using var off = Start(60, 20); off.Glides = false;
        for (var i = 0; i < 120; i++) { on.Push(1); off.Push(1); Assert.AreEqual(default, off.Actor.Glide.Offset); }
        CollectionAssert.AreEqual(off.Entered, on.Entered, "the cells of a steady stick are the same");
        for (var i = 0; i < 60; i++) off.Push(0);
        Assert.AreEqual(Middle(off.Grid.State.CommittedCell), off.Actor.FootAnchor);
    }

    [TestMethod]
    public void WhoLeadsTheBody()
    {
        var glide = new HeroGlide();
        Assert.AreEqual(HeroGlideLead.Middle, glide.LedBy(true, false, false, false, false), "the stick has not led him yet");
        Assert.AreEqual(HeroGlideLead.Led, glide.LedBy(true, false, false, true, true));
        Assert.AreEqual(HeroGlideLead.Stands, glide.LedBy(true, false, false, false, false));
        Assert.AreEqual(HeroGlideLead.Walks, glide.LedBy(true, false, false, false, true), "a click walks him");
        Assert.AreEqual(HeroGlideLead.Middle, glide.LedBy(true, false, false, false, false), "and he ends in the middle");
        foreach (var (may, fights, acts) in new[] { (false, false, false), (true, true, false), (true, false, true) })
        {
            glide.LedBy(true, false, false, true, true);
            Assert.AreEqual(HeroGlideLead.Middle, glide.LedBy(may, fights, acts, true, true));
            Assert.AreEqual(HeroGlideLead.Middle, glide.LedBy(true, false, false, false, false));
        }
    }
}
