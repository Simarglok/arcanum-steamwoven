using Arcanum.Data.Area;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>The one thing the hero has in front of him: chosen by distance and facing, kept, changed, dropped. Invented things around a hero on (0, 0) unless he walks.</summary>
[TestClass]
public sealed class PadTargetTests
{
    private const NeighborDirection East = NeighborDirection.XPlus, West = NeighborDirection.XMinus;
    private static readonly (long X, long Y) Origin = (0, 0);

    private static AreaObjectKey Key(int index) => new(new string('a', 64), 1, AreaSourceKind.Mobile, 1, index, index * 100L, new string('b', 64), 100);

    private static PadNearThing Thing(int index, int x, int y, bool follower = false, bool after = false) =>
        new(Key(index), "thing " + index, PadNearKind.Person, (x, y), Math.Max(Math.Abs(x), Math.Abs(y)), false, follower, after);

    // "x,y" or "x,yf" (a follower), "x,yd" (one that comes after the living), numbered from 1.
    private static PadNearThing[] Things(string places) => [.. places.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select((place, i) =>
    {
        var at = place.TrimEnd('f', 'd').Split(',');
        return Thing(i + 1, int.Parse(at[0]), int.Parse(at[1]), place.EndsWith('f'), place.EndsWith('d'));
    })];

    private static int Faced(PadTarget target, PadNearThing[] near, (long X, long Y)? hero = null, NeighborDirection facing = East, PadHeroMotion motion = PadHeroMotion.Steered) =>
        target.Update(near, hero ?? Origin, facing, motion)?.SourceIndex ?? 0;

    [TestMethod]
    public void In_combat_mode_the_steps_go_over_the_living()
    {
        PadNearThing[] near = [Thing(1, 1, 0) with { Dead = true }, Thing(2, 2, 0), Thing(3, 2, 1) with { Kind = PadNearKind.DoorOrChest }, Thing(4, 3, 0, follower: true)];
        static string Of(IReadOnlyList<PadNearThing> things) => string.Join(" ", things.Select(thing => thing.Key.SourceIndex));
        Assert.AreEqual("1 2 3 4", Of(PadTarget.StepsOver(near, combat: false)));
        Assert.AreEqual("2 4", Of(PadTarget.StepsOver(near, combat: true)));
        Assert.AreEqual("1 3", Of(PadTarget.StepsOver([near[0], near[2]], combat: true)), "nobody lives here, so the bodies and doors are reached");
    }

    [TestMethod]
    [DataRow("", 0, "nothing near")]
    [DataRow("3,0 2,0", 2, "the nearer of two in front")]
    [DataRow("-2,0 3,0", 2, "the one in front, not the nearer one behind")]
    [DataRow("2,2 3,0", 2, "straight ahead before one half aside")]
    [DataRow("1,1 3,0", 1, "aside, but much nearer")]
    [DataRow("-1,0", 1, "right behind him: the cells around count on every side")]
    [DataRow("-2,0", 0, "two steps behind him")]
    [DataRow("0,2", 0, "two steps to the side")]
    [DataRow("4,0", 1, "the end of his sight")]
    [DataRow("5,0", 0, "in the list, but too far to face")]
    [DataRow("0,0 1,0", 1, "on his own cell")]
    [DataRow("2,0f 3,0", 2, "a follower later than another a step farther")]
    [DataRow("1,0f 4,0", 1, "a follower beside him before one far off")]
    [DataRow("1,0f", 1, "a follower alone")]
    [DataRow("2,0d 3,0", 2, "in combat the dead after the living")]
    [DataRow("1,0f 1,1f 2,0f 2,1f 0,1 2,0 1,-1f", 6, "a foe behind a crowd of followers")]
    [DataRow("-1,-1 -1,0 -1,1 0,-1 0,1 1,-1 1,1 1,0", 8, "all around him: the one he looks at")]
    [DataRow("4,1 4,-1 3,1 3,-1 2,1 2,-1 4,0", 5, "a crowd ahead: the nearest, the first in the list of two alike")]
    public void The_target_is_chosen_by_distance_and_facing(string places, int expected, string why) => Assert.AreEqual(expected, Faced(new(), Things(places)), why);

    [TestMethod]
    public void Every_facing_picks_the_neighbour_it_looks_at()
    {
        var ring = Enum.GetValues<NeighborDirection>().Select(d => { var (x, y) = PadTarget.Vector(d); return Thing((int)d + 1, 2 * x, 2 * y); }).ToArray();
        foreach (var direction in Enum.GetValues<NeighborDirection>())
        {
            Assert.AreEqual((int)direction + 1, Faced(new(), ring, facing: direction), direction.ToString());
            var (x, y) = PadTarget.Vector(direction);
            Assert.AreEqual((int)direction, AreaSpellCastMap.Direction(x, y), "the original's numbers of the directions");
        }
    }

    [TestMethod]
    public void The_target_stays_when_the_stick_is_let_go()
    {
        var target = new PadTarget();
        var near = Things("3,0 -2,0 1,1f");
        Assert.AreEqual(1, Faced(target, near));
        Assert.AreEqual(1, Faced(target, near, facing: West, motion: PadHeroMotion.Stands), "he turns without the stick");
        Assert.AreEqual(1, Faced(target, [.. near, Thing(4, 1, 0)], motion: PadHeroMotion.Stands), "another comes nearer");
        Assert.AreEqual(1, Faced(target, near, facing: West, motion: PadHeroMotion.Sent), "he walks by himself");
        Assert.AreEqual(2, Faced(target, near, facing: West), "the stick turns him");
    }

    [TestMethod]
    public void Another_takes_its_place_only_when_it_is_clearly_better()
    {
        var target = new PadTarget();
        Assert.AreEqual(1, Faced(target, Things("3,0")));
        Assert.AreEqual(1, Faced(target, Things("3,0 2,1")), "a little better: 2.24 cells and a turn against 3");
        Assert.AreEqual(1, Faced(target, Things("3,0 2,0")), "just as much better as is needed is not enough");
        Assert.AreEqual(3, Faced(target, Things("3,0 2,0 1,0")), "clearly better");
        // Two that walk past each other do not make the target jump: each change needs a whole cell.
        var jumps = 0; var last = Faced(target, Things("2,1 2,-1"));
        for (var i = 0; i < 20; i++) { var now = Faced(target, i % 2 == 0 ? Things("2,1 2,0") : Things("2,0 2,1")); if (now != last) jumps++; last = now; }
        Assert.AreEqual(0, jumps);
    }

    [TestMethod]
    public void The_numbers_can_be_tuned_without_the_code()
    {
        var near = Things("3,0 2,0");
        var quick = new PadTarget(new() { ClearlyBetter = 0.5 });
        Assert.AreEqual(1, Faced(quick, [near[0]]));
        Assert.AreEqual(2, Faced(quick, near));
        Assert.AreEqual(1, Faced(new(new() { FacedDistance = 5 }), Things("5,0")));
        Assert.AreEqual(2, Faced(new(new() { LaterCost = 5 }), Things("1,0f 4,0")));
        Assert.AreEqual(1, Faced(new(new() { AngleCost = 0 }), Things("2,1 3,0")));
    }

    [TestMethod]
    public void A_target_that_is_gone_gives_way_and_one_left_behind_is_let_go()
    {
        var target = new PadTarget();
        Assert.AreEqual(1, Faced(target, Things("2,0 3,0")));
        Assert.AreEqual(2, Faced(target, [Things("2,0 3,0")[1]], motion: PadHeroMotion.Stands), "out of the list: the next in front, also while he stands");
        Assert.AreEqual(0, Faced(target, [], motion: PadHeroMotion.Stands));
        Assert.AreEqual(1, Faced(target, Things("2,0")));
        Assert.AreEqual(1, Faced(target, Things("2,0"), hero: (6, 0)), "four cells behind him, nothing else in front");
        Assert.AreEqual(0, Faced(target, Things("2,0"), hero: (7, 0)), "five cells");
    }

    [TestMethod]
    public void A_target_chosen_by_hand_is_kept_until_he_has_walked_three_cells()
    {
        var target = new PadTarget();
        var near = Things("1,0 0,3 4,0");
        Assert.AreEqual(1, Faced(target, near));
        Assert.IsTrue(target.Step(near, 1, Origin));
        Assert.IsTrue(target.ByHand);
        Assert.AreEqual(2, Faced(target, near), "he faces the first and keeps the second");
        Assert.AreEqual(2, Faced(target, near, hero: (2, 0)));
        Assert.AreEqual(3, Faced(target, near, hero: (3, 0)));
        Assert.IsFalse(target.ByHand);
        target.Choose(Key(2), (3, 0));
        Assert.AreEqual(3, Faced(target, [near[0], near[2]], hero: (3, 0)), "chosen by hand and gone");
    }

    [TestMethod]
    public void Stepping_goes_through_the_whole_list_and_round_its_ends()
    {
        var target = new PadTarget();
        var near = Things("1,0 0,3 -5,0");
        int Step(int by) { Assert.IsTrue(target.Step(near, by, Origin)); return target.Key!.Value.SourceIndex; }
        CollectionAssert.AreEqual(new[] { 1, 2, 3, 1, 3, 2 }, new[] { Step(1), Step(1), Step(1), Step(1), Step(-1), Step(-1) });
        target.Clear();
        Assert.AreEqual(3, Step(-1), "back from nothing is the last");
        Assert.AreEqual(3, Step(int.MaxValue / 3 * 3), "whole rounds");
        Assert.IsFalse(target.Step([], 1, Origin));
        Assert.AreEqual(3, target.Key!.Value.SourceIndex, "an empty list changes nothing by itself");
    }

    [TestMethod]
    public void A_dropped_target_stays_dropped_until_the_hero_moves()
    {
        var target = new PadTarget();
        var near = Things("1,0 2,0");
        Assert.AreEqual(1, Faced(target, near));
        target.Drop(Origin);
        foreach (var motion in Enum.GetValues<PadHeroMotion>()) Assert.AreEqual(0, Faced(target, near, motion: motion), motion.ToString());
        Assert.AreEqual(0, Faced(target, [], motion: PadHeroMotion.Stands));
        Assert.AreEqual(0, Faced(target, near, facing: West), "turning on the spot is no move, and neither is another list");
        Assert.AreEqual(2, Faced(target, near, hero: (1, 1), facing: NeighborDirection.XPlusYMinus), "he moved");
        target.Drop((1, 1));
        Assert.IsTrue(target.Step(near, 1, (1, 1)));
        Assert.AreEqual(1, Faced(target, near, hero: (1, 1)), "taken again by hand");
        target.Drop((1, 1));
        Assert.AreEqual(0, Faced(target, near, hero: (1, 0), motion: PadHeroMotion.Stands), "the step he had begun ends");
        Assert.AreEqual(0, Faced(target, near, hero: (1, 0)), "turned on the spot there");
        Assert.AreNotEqual(0, Faced(target, near, hero: (2, 0)), "moved by the stick");
        target.Drop((1, 1)); target.Clear();
        Assert.AreEqual(1, Faced(target, near, hero: (1, 1), facing: NeighborDirection.YMinus), "another map remembers no drop");
    }

    // One frame of a tenth of a second with a target that others may cover.
    private static int Frame(PadTarget target, PadNearThing[] near, PadNearThing[] covered, PadHeroMotion motion = PadHeroMotion.Steered) =>
        target.Update(near, Origin, East, motion, covered, .1)?.SourceIndex ?? 0;

    [TestMethod]
    public void A_target_that_somebody_covers_stays_half_a_second_and_no_longer()
    {
        var target = new PadTarget(new() { CoveredSeconds = .45 });
        var one = Things("2,0");
        Assert.AreEqual(1, Frame(target, one, []));
        for (var i = 0; i < 4; i++) Assert.AreEqual(1, Frame(target, [], one), $"frame {i}");
        Assert.AreEqual(1, Frame(target, one, []), "it comes back into view");
        for (var i = 0; i < 4; i++) Assert.AreEqual(1, Frame(target, [], one), $"and has the whole time again, frame {i}");
        Assert.AreEqual(0, Frame(target, [], one), "the time is over");
        Assert.AreEqual(0, Frame(target, [], one), "and it does not come back by being covered");
        Assert.AreEqual(.5, PadTargetWeights.Default.CoveredSeconds);
    }

    // The one who covers it is in the list himself: he takes over only when he is clearly better, as beside a target in view.
    [TestMethod]
    public void Somebody_who_steps_before_the_target_does_not_become_it()
    {
        var both = Things("3,0 2,1");
        var target = new PadTarget();
        Assert.AreEqual(1, Frame(target, both[..1], []));
        for (var i = 0; i < 4; i++) Assert.AreEqual(1, Frame(target, both[1..], both[..1]), $"frame {i}");
        for (var i = 0; i < 2; i++) _ = Frame(target, both[1..], both[..1]);
        Assert.AreEqual(2, Frame(target, both[1..], both[..1]), "the time is over");

        var nearer = Things("4,0 1,0");
        target = new PadTarget();
        Assert.AreEqual(1, Frame(target, nearer[..1], []));
        Assert.AreEqual(2, Frame(target, nearer[1..], nearer[..1]), "clearly better: at once");
    }

    // The names of what is near choose the target anew, also at the moment somebody stands before it.
    [TestMethod]
    public void A_body_or_a_living_one_chosen_while_covered_stays()
    {
        var target = new PadTarget();
        target.Choose(Key(1), Origin, dead: true);
        Assert.AreEqual(1, Frame(target, [], [Thing(1, 1, 0) with { Dead = true }]), "a body");
        target.Clear();
        target.Choose(Key(2), Origin);
        Assert.AreEqual(2, Frame(target, [], [Thing(2, 1, 0)]), "a living one after a body");
    }

    [TestMethod]
    public void A_covered_target_that_is_gone_or_dies_is_lost_at_once()
    {
        var one = Things("2,0");
        var gone = new PadTarget();
        Assert.AreEqual(1, Frame(gone, one, []));
        Assert.AreEqual(0, Frame(gone, [], []), "gone, hidden or too far: neither list has it");
        var dies = new PadTarget();
        Assert.AreEqual(1, Frame(dies, one, []));
        Assert.AreEqual(0, Frame(dies, [], [one[0] with { Dead = true }]));
        var body = new PadTarget();
        PadNearThing[] dead = [one[0] with { Dead = true }];
        Assert.AreEqual(1, Frame(body, dead, []));
        Assert.AreEqual(1, Frame(body, [], dead), "a body that is covered for a moment stays");
    }
}
