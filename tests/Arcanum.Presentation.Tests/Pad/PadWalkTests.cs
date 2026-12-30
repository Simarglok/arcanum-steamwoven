using Arcanum.Input;
using Arcanum.Presentation.Pad;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests.Pad;

/// <summary>The way from thing to thing: every one is reached, a step goes to the pressed side, and what lies straight ahead comes first.</summary>
[TestClass]
public sealed class PadWalkTests
{
    private static readonly PadDirection[] Directions = [PadDirection.Up, PadDirection.Down, PadDirection.Left, PadDirection.Right];

    private static PadWalk Lay(IReadOnlyList<(string Id, PadBox Box, int Field)> places) { var walk = new PadWalk(); walk.Lay(places); return walk; }

    /// <summary>What is wrong with the ways of these places; empty when nothing is.</summary>
    private static string Faults(IReadOnlyList<(string Id, PadBox Box, int Field)> places)
    {
        var walk = Lay(places);
        var boxes = places.ToDictionary(place => place.Id, place => place.Box);
        foreach (var (id, box, _) in places)
        {
            foreach (var direction in Directions)
                if (walk[id, direction] is { } to && boxes[to] is var there && !(direction switch { PadDirection.Up => there.Bottom <= box.Y, PadDirection.Down => there.Y >= box.Bottom, PadDirection.Left => there.Right <= box.X, _ => there.X >= box.Right }))
                    return $"{direction} from {id} leads to {to}, which lies elsewhere";
            var (seen, open) = (new HashSet<string> { id }, new Queue<string>([id]));
            while (open.TryDequeue(out var at)) foreach (var direction in Directions) if (walk[at, direction] is { } to && seen.Add(to)) open.Enqueue(to);
            if (seen.Count != places.Count) return $"from {id} {places.Count - seen.Count} are out of reach";
        }
        return string.Empty;
    }

    // A bag of 10 x 12 with things of the sizes the game has, laid at random.
    private static List<(string Id, PadBox Box, int Field)> Bag(Random random, int tries, double lit)
    {
        var (taken, things) = (new bool[10, 12], new List<(string, PadBox, int)>());
        for (var i = 0; i < tries; i++)
        {
            var (w, h) = (random.Next(1, 4), random.Next(1, 5));
            var (x, y) = (random.Next(0, 11 - w), random.Next(0, 13 - h));
            var free = true;
            for (var c = 0; c < w * h; c++) free &= !taken[x + c % w, y + c / w];
            if (!free) continue;
            for (var c = 0; c < w * h; c++) taken[x + c % w, y + c / w] = true;
            if (random.NextDouble() < lit) things.Add(($"{things.Count}", new(x * 61 + 1, y * 61 + 1, w * 61 - 2, h * 61 - 2), 0));
        }
        return things;
    }

    [TestMethod]
    [DataRow(300, 1.0)]
    [DataRow(300, .3)]
    [DataRow(25, 1.0)]
    public void Every_thing_of_a_bag_is_reached_from_every_other(int tries, double lit)
    {
        var random = new Random(6604);
        for (var i = 0; i < 250; i++)
        {
            var bag = Bag(random, tries, lit);
            if (i % 2 == 0) for (var place = 0; place < 9; place++) bag.Add(($"place {place}", new(-500 + place % 3 * 158, place / 3 * 128, 150, 122), 1));
            Assert.AreEqual(string.Empty, Faults(bag), $"bag {i}: " + string.Join(" ", bag));
        }
    }

    [TestMethod]
    public void What_lies_straight_ahead_comes_before_what_lies_aside()
    {
        var walk = Lay([("from", new(0, 0, 60, 60), 0), ("aside", new(61, 122, 60, 60), 0), ("ahead", new(183, 0, 60, 60), 0), ("far", new(244, 0, 60, 60), 0)]);
        Assert.AreEqual("ahead", walk["from", PadDirection.Right]);
        Assert.AreEqual("aside", walk["from", PadDirection.Down]);
        Assert.IsNull(walk["from", PadDirection.Up]);
        Assert.IsNull(walk["nobody", PadDirection.Up]);
    }

    [TestMethod]
    public void Two_fields_are_crossed_by_left_and_right_where_one_ends()
    {
        var walk = Lay([("body", new(-200, 200, 60, 60), 1), ("top", new(122, 0, 60, 60), 0), ("low", new(0, 610, 60, 60), 0)]);
        Assert.AreEqual("low", walk["top", PadDirection.Left], "far aside, but in the bag");
        Assert.AreEqual("low", walk["top", PadDirection.Down]);
        Assert.AreEqual("body", walk["low", PadDirection.Left]);
        Assert.IsNull(walk["body", PadDirection.Up]);
        Assert.IsNull(walk["body", PadDirection.Down]);
    }

    [TestMethod]
    public void No_place_and_one_place_have_no_ways()
    {
        Assert.AreEqual(string.Empty, Faults([]));
        Assert.AreEqual(string.Empty, Faults([("one", new(0, 0, 60, 60), 0)]));
    }

    [TestMethod]
    public void The_ways_follow_the_places()
    {
        var walk = Lay([("a", new(0, 0, 60, 60), 0), ("b", new(61, 0, 60, 60), 0)]);
        Assert.AreEqual("b", walk["a", PadDirection.Right]);
        walk.Lay([("a", new(61, 0, 60, 60), 0), ("b", new(0, 0, 60, 60), 0)]);
        Assert.AreEqual("b", walk["a", PadDirection.Left]);
        Assert.IsNull(walk["a", PadDirection.Right]);
    }
}
