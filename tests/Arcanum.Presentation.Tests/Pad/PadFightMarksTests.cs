using Arcanum.Presentation.Pad;
using Arcanum.Session.Launcher;
using Arcanum.Simulation.Movement;

namespace Arcanum.Presentation.Tests.Pad;

/// <summary>The marks of a fight from a picture made by hand: no game, no screen.</summary>
[TestClass]
public sealed class PadFightMarksTests
{
    private static readonly PadFightTable Table = PadFightTable.Standard;
    private static readonly CellCoord Hero = new(20, 30);

    private static PadFightReach Reach(int points, int blow) => new(Hero, Enumerable.Range(-points, 2 * points + 1).SelectMany(x => Enumerable.Range(-points, 2 * points + 1).Select(y => (x, y)))
        .ToDictionary(at => new CellCoord(Hero.X + at.x, Hero.Y + at.y), at => Math.Max(Math.Abs(at.x), Math.Abs(at.y)) is var cost ? new PadFightCell(cost, cost + blow <= points) : default));

    private static PadFightWay Way(int cells, int paid, CellCoord? asked = null) => new([.. Enumerable.Range(0, cells + 1).Select(i => new CellCoord(Hero.X, Hero.Y + i))], paid, asked);

    // A whole turn by hand: what every slice of the marks is given.
    private static PadFightPicture Whole => new()
    {
        Reach = Reach(4, 2), Way = Way(6, 4), Target = new("Wolf", new(20, 33), Foe: true, "62%"), Area = new(new(18, 30), [new(18, 30), new(19, 30)], [new(19, 30)]),
        Line = new(Hero, new(20, 33), (new(20, 31), "Tree")), Order = [new("Hero", Hero: true), new("Virgil", Friend: true), new("Wolf")], Points = new(4, 3),
    };

    [TestMethod]
    public void The_picture_of_a_turn_is_made_by_hand_and_holds_what_the_turn_shows()
    {
        var picture = Whole;
        Assert.AreEqual((new PadFightCell(2, true), new PadFightCell(3, false)), (picture.Reach!.Cells[new(22, 30)], picture.Reach.Cells[new(23, 30)]), "the cost and whether a blow is left");
        Assert.AreEqual((true, 4, false), (picture.Way!.Short, picture.Way.Paid, Way(3, 3).Short), "where the points end");
        Assert.AreEqual(("Tree", 1, 3, 1), (picture.Line!.Obstacle!.Value.Name, picture.Area!.Friends.Count, picture.Order.Count, picture.Points!.Left - picture.Points.Takes));
        Assert.AreEqual((picture.Reach, picture.Way, picture.Area), (Whole.Reach, Whole.Way, Whole.Area), "the same turn asked again is the same picture");
        Assert.AreNotEqual(Reach(4, 2), Reach(4, 3));
    }

    [TestMethod]
    public void The_table_and_the_choice_know_the_same_styles_and_sets()
    {
        foreach (var mark in Enum.GetValues<FightMark>())
            CollectionAssert.AreEquivalent(Table.NumbersOf(mark).SelectMany(number => Table.HasFinishes(mark, number) ? new[] { number + "a", number + "b", number + "c" } : Table.OtherVariant(mark, number) is { } other ? [number, number + other] : [number]).ToArray(), FightMarksChoice.StylesOf(mark).ToArray(), mark.ToString());
        foreach (var set in FightMarksChoice.Sets)
        {
            var (motion, styles) = Table.SetOf(set.Set);
            Assert.AreEqual((motion, string.Join(' ', styles)), (set.Motion.ToString().ToLowerInvariant(), string.Join(' ', Enum.GetValues<FightMark>().Select(mark => set[mark]))), set.Set);
        }
        foreach (var theme in PadThemes.All)
            foreach (var name in new[] { Table.Lantern.Near.Light, Table.Lantern.Near.Warmth, Table.Lantern.Far.Dark, Table.Lantern.Far.Line, Table.Lantern.QuietEdge.Colour, Table.Escapement.Bar.Colour, "lit", "ink" })
                Assert.AreNotEqual(default, Table.Colour(theme, name), $"{theme} {name}");
        Assert.IsTrue(Table.StepsBack("21", FightMark.Way, "24") && Table.StepsBack("2b", FightMark.Way, "3c") && Table.StepsBack("1a", FightMark.Area, "1c") && !Table.StepsBack("21", FightMark.Way, "6a"));
    }

    private static byte[] Pixel(PadReachMap map, int x, int y) => map.Pixels[(4 * (x - map.X + map.Width * (y - map.Y)))..][..4];

    [TestMethod]
    public void The_map_of_the_reach_tells_near_and_far_cells_what_is_new_and_what_steps_back()
    {
        var reach = new PadFightReach(Hero, Reach(3, 1).Cells.Where(cell => cell.Key != new CellCoord(23, 33)).ToDictionary());
        var map = PadReachMap.Of(reach, Reach(2, 1), [new(20, 31)], [new(17, 30)], Table.QuietRest);
        Assert.AreEqual((-3, -3, 7, 7), (map.X, map.Y, map.Width, map.Height));
        CollectionAssert.AreEqual(new byte[] { PadReachMap.Near, 255, 0, 0 }, Pixel(map, 0, 0));
        CollectionAssert.AreEqual(new byte[] { PadReachMap.Near, 255, 255, 0 }, Pixel(map, 2, 0), "only the step was paid before, now a blow is left too");
        CollectionAssert.AreEqual(new byte[] { PadReachMap.Far, 255, 255, 0 }, Pixel(map, 3, 0), "it was out of reach");
        CollectionAssert.AreEqual(new byte[4], Pixel(map, 3, 3), "a hole stays one");
        CollectionAssert.AreEqual(new byte[] { PadReachMap.Near, 76, 0, 0 }, Pixel(map, 0, 1), "under the way three tenths are left");
        CollectionAssert.AreEqual(new byte[] { PadReachMap.Far, 76, 255, 255 }, Pixel(map, -3, 0), "under an area the edge stays");
        Assert.AreEqual(0, PadReachMap.Of(reach, null, [], [], .3).Pixels.Where((_, at) => at % 4 == 2).Max(value => (int)value), "a reach that opens has no new cells");
        Assert.AreEqual((1, 1), (PadReachMap.Of(new(Hero, new Dictionary<CellCoord, PadFightCell>()), null, [], [], .3).Width, 1));
    }

    [TestMethod]
    public void The_box_holds_every_cell_as_the_ground_lies()
    {
        Assert.AreEqual((-40d, 20d), PadFightCells.From(Hero, new(21, 30), Table), "one step along the first axis goes left and down");
        Assert.AreEqual((40d, 20d), PadFightCells.From(Hero, new(20, 31), Table));
        var reach = new PadFightReach(Hero, new[] { new CellCoord(19, 30), new CellCoord(20, 33), new CellCoord(22, 29) }.ToDictionary(cell => cell, _ => default(PadFightCell)));
        var box = PadReachMap.Of(reach, null, [], [], .3).Box(Table);
        foreach (var cell in reach.Cells.Keys)
        {
            var (x, y) = PadFightCells.From(Hero, cell, Table);
            Assert.IsTrue(x - 40 >= box.X && x + 40 <= box.X + box.Width && y - 20 >= box.Y && y + 20 <= box.Y + box.Height, $"{cell} in {box}");
        }
    }

    private static (PadFightWay What, PadFightPhase Phase)? WayAt(PadFightTracks tracks, double time, FightMarksMotion motion = FightMarksMotion.Full) => tracks.Way.At(time, Table.Escapement.Motion, Table.Motion, motion);

    [TestMethod]
    public void The_first_frame_after_a_move_is_whole_and_only_an_accent_takes_time()
    {
        var tracks = new PadFightTracks(Table.Motion);
        Assert.IsTrue(tracks.Feed(new() { Way = Way(2, 2) }, 1000));
        Assert.IsFalse(tracks.Feed(new() { Way = Way(2, 2) }, 1016), "the same plan asked again starts nothing");
        var style = new PadEscapement(Table, PadThemes.Wood);
        for (var step = 0; step < 30; step++)
        {
            var (time, way) = (2000 + step * 33.0, Way(3 + step % 5, 3 + step % 3));
            tracks.Feed(new() { Way = way with { Paid = Math.Min(way.Paid, way.Cells.Count - 1) } }, time);
            var (what, phase) = WayAt(tracks, time)!.Value;
            Assert.AreEqual(way.Cells.Count, what.Cells.Count, "the way of this frame, not of the last one");
            Assert.AreEqual(1, phase.Opacity);
            var (moving, still) = (style.Stamps(what, phase), style.Stamps(what, PadFightPhase.Rest));
            Assert.IsEmpty(still.Except(moving), "every tick, the end and the cell that was asked for are there at once");
        }
    }

    [TestMethod]
    public void Accents_do_not_start_anew_while_the_cursor_is_held()
    {
        var tracks = new PadFightTracks(Table.Motion);
        tracks.Feed(new() { Way = Way(1, 1) }, 0);
        tracks.Feed(new() { Way = Way(2, 2) }, 1000);
        Assert.IsTrue(WayAt(tracks, 1010)!.Value.Phase is { Change: < 1, Moves: true });
        Assert.AreEqual(Way(1, 1), tracks.Way.Before);
        tracks.Feed(new() { Way = Way(3, 3) }, 1110);
        Assert.AreEqual((Way(3, 3), 1d), (WayAt(tracks, 1111)!.Value.What, WayAt(tracks, 1111)!.Value.Phase.Change), "a step sooner than the gap shows its way without an accent");
        tracks.Feed(new() { Way = Way(4, 4) }, 1110 + Table.Motion.RestartGap);
        Assert.IsTrue(WayAt(tracks, 1111 + Table.Motion.RestartGap)!.Value.Phase.Change < 1);
    }

    [TestMethod]
    public void It_fades_when_it_closes_and_is_cut_when_something_else_opens()
    {
        var tracks = new PadFightTracks(Table.Motion);
        tracks.Feed(new() { Way = Way(2, 2), Reach = Reach(2, 1) }, 0);
        Assert.IsTrue(WayAt(tracks, 70)!.Value.Phase is { Run: > .4 and < .6, Moves: true });
        Assert.AreEqual(PadFightPhase.Rest, WayAt(tracks, 500)!.Value.Phase);
        tracks.Feed(null, 1000);
        Assert.IsTrue(WayAt(tracks, 1025)!.Value.Phase.Opacity is > .4 and < .6);
        Assert.IsNull(WayAt(tracks, 1051));
        tracks.Feed(new() { Way = Way(2, 2) }, 2000);
        tracks.Feed(new() { Reach = Reach(2, 1) }, 3000);
        Assert.IsNull(WayAt(tracks, 3001), "the reach opens in its place");
        tracks.Feed(null, 4000); tracks.Clear();
        Assert.IsNull(tracks.Reach.At(4001, Table.Lantern.Motion, Table.Motion, FightMarksMotion.Full), "another map");
    }

    [TestMethod]
    public void Calm_has_one_change_of_brightness_and_Off_none()
    {
        var tracks = new PadFightTracks(Table.Motion);
        tracks.Feed(new() { Way = Way(2, 2) }, 0);
        Assert.AreEqual(PadFightPhase.Rest with { Opacity = Table.Motion.Calm.From, Moves = true }, WayAt(tracks, 0, FightMarksMotion.Calm)!.Value.Phase);
        Assert.AreEqual(PadFightPhase.Rest, WayAt(tracks, 60, FightMarksMotion.Calm)!.Value.Phase);
        Assert.AreEqual(PadFightPhase.Rest, WayAt(tracks, 0, FightMarksMotion.Off)!.Value.Phase);
        tracks.Feed(new() { Way = Way(3, 3) }, 1000);
        Assert.AreEqual(PadFightPhase.Rest, WayAt(tracks, 1000, FightMarksMotion.Calm)!.Value.Phase, "a change moves nothing");
        tracks.Feed(null, 2000);
        Assert.IsTrue(WayAt(tracks, 2020, FightMarksMotion.Calm)!.Value.Phase.Opacity == .5 && WayAt(tracks, 2000, FightMarksMotion.Off) is null);
    }

    [TestMethod]
    public void The_escapement_has_a_long_tick_at_every_cell_and_says_where_the_points_end()
    {
        foreach (var theme in PadThemes.All)
        {
            var style = new PadEscapement(Table, theme);
            // A step along one axis is 45 units of the ground long, one straight to the right 80: a tick every ten.
            Assert.AreEqual(2 * 4 + 1, style.Stamps(Way(2, 2), PadFightPhase.Rest).Count, "the ticks and the stop");
            Assert.AreEqual(8 + 1, style.Stamps(new([Hero, new(19, 31)], 1), PadFightPhase.Rest).Count);
            var full = style.Stamps(Way(2, 2), PadFightPhase.Rest);
            var over = style.Stamps(Way(4, 2), PadFightPhase.Rest);
            Assert.AreEqual(4 * 4 + 2, over.Count, "the bar in place of the stop, and the rhomb at the cell that was asked for");
            Assert.AreEqual(((80d, 40d), (160d, 80d)), ((over[^2].X, over[^2].Y), (over[^1].X, over[^1].Y)));
            Assert.AreNotEqual(full[^1].Glyph, over[^2].Glyph);
            CollectionAssert.DoesNotContain(full.Select(stamp => stamp.Glyph).ToArray(), over[^3].Glyph, "what is not paid looks another way");
            Assert.AreEqual(over[^1].Glyph, style.Stamps(new([Hero], 0, new(25, 30)), PadFightPhase.Rest).Single().Glyph, "without a way only the cell is marked");
            Assert.AreEqual(1, style.Stamps(Way(2, 2, asked: new(20, 40)), PadFightPhase.Rest).Count(stamp => stamp.Glyph == over[^1].Glyph), "he goes as near as he can");
            Assert.AreEqual(0, style.Stamps(Way(3, 0), PadFightPhase.Rest).Count(stamp => stamp.Glyph == over[^2].Glyph || stamp.Glyph == full[^1].Glyph), "not one step is paid: no stop on his own cell");
            foreach (var glyph in over.Concat(full).Select(stamp => stamp.Glyph).Distinct()) Assert.AreEqual("svg", System.Xml.Linq.XDocument.Parse(glyph.Svg).Root!.Name.LocalName);
        }
    }

    [TestMethod]
    public void The_route_has_dashes_to_a_cross_where_the_points_end_and_pale_ones_behind_it()
    {
        foreach (var theme in PadThemes.All)
            foreach (var finish in new[] { "a", "c" })
            {
                var style = new PadRoute(Table, theme, finish);
                var (look, mark) = (Table.Route, Table.Finish(finish).Mark);
                var dash = finish == "c" ? look.BrokenDash : look.Dash;
                var full = style.Stamps(Way(4, 4), PadFightPhase.Rest);
                // Four steps along one axis are a straight line of four times 44.7 units: one dash in each period, between the shadow of the cross and the cross.
                var dashes = full.Skip(1).SkipLast(1).ToArray();
                Assert.AreEqual(Math.Floor((4 * Math.Sqrt(2000) - dash[0] / 2) / (dash[0] + dash[1])) + 1, dashes.Length);
                Assert.IsTrue(dashes.Select(one => one.Glyph).Distinct().Count() == 1 && dashes.All(one => one.Opacity == mark && Math.Abs(one.Turn - Math.Atan2(20, 40)) < 1e-9 && Math.Abs(one.Y - one.X / 2) < 1e-9));
                Assert.AreEqual((160d, 80d, mark), (full[^1].X, full[^1].Y, full[^1].Opacity), "the cross stands at the last cell");
                var over = style.Stamps(Way(4, 2), PadFightPhase.Rest);
                Assert.AreEqual((80d, 40d), (over.Single(one => one.Glyph == full[^1].Glyph).X, over.Single(one => one.Glyph == full[^1].Glyph).Y), "the cross where the points end");
                Assert.IsTrue(over[^1] is { X: 160, Y: 80 } && over.Count(one => one.Glyph != full[^1].Glyph && one.X is > 80 and < 160) > 3, "behind it the way goes on to the cell that was asked for");
                Assert.AreEqual(1, style.Stamps(new([Hero], 0, new(25, 30)), PadFightPhase.Rest).Count);
                var open = style.Stamps(Way(4, 4), PadFightPhase.Rest with { Run = 0, Open = 0 });
                Assert.AreEqual(mark * Table.Motion.AccentFrom, open[^1].Opacity, 1e-9, "the ink darkens from a half");
                Assert.HasCount(full.Count + 2, style.Stamps(Way(4, 4), PadFightPhase.Rest with { Change = .5 }), "after a change the cross and the last step are lit");
                var shade = style.Shade(Way(3, 1), PadFightPhase.Rest)!;
                Assert.AreEqual(((0d, 0d), (40d, 20d), 4), (shade.Line[0], shade.Line[^1], shade.Line.Count), "the shadow goes as far as the points, one step too");
                Assert.IsNull(style.Shade(Way(3, 0), PadFightPhase.Rest));
            }
    }

    [TestMethod]
    public void A_way_bends_smoothly_and_a_style_that_is_not_there_yet_is_drawn_as_the_usual_one()
    {
        var line = PadRoute.Smooth([(0, 0), (80, 0), (80, 40)]);
        Assert.AreEqual(((0d, 0d), (80d, 20d), (80d, 40d)), (line[0], line[^2], line[^1]));
        Assert.IsFalse(line.Contains((80, 0)), "the corner is cut");
        Assert.AreEqual(("6c", "6a", "24"), (PadWayStyle.Drawn("1b"), PadWayStyle.Drawn("6a"), PadWayStyle.Drawn("24")));
        foreach (var style in FightMarksChoice.StylesOf(FightMark.Way)) Assert.IsNotEmpty(PadWayStyle.Of(Table, PadThemes.Glass, style).Stamps(Way(2, 1), PadFightPhase.Rest));
    }

    [TestMethod]
    public void The_easing_is_the_curve_of_its_handles()
    {
        Assert.AreEqual((0d, 1d, 1d), (PadFightEasing.At([.25, .46, .45, .94], 0), PadFightEasing.At([.25, .46, .45, .94], 1), PadFightEasing.At([0, 0, 1, 1], 7)));
        Assert.AreEqual(.3, PadFightEasing.At([0, 0, 1, 1], .3), 1e-6);
        Assert.IsTrue(PadFightEasing.At([.25, .46, .45, .94], .3) > .4, "ease-out is ahead at first");
    }
}
