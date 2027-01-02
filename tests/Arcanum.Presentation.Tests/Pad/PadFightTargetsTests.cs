using Arcanum.Input;
using Arcanum.Presentation.Pad;
using Arcanum.Session.Launcher;
using Arcanum.Simulation.Movement;

namespace Arcanum.Presentation.Tests.Pad;

/// <summary>The styles of a target and of a spell on one creature, from figures made by hand.</summary>
[TestClass]
public sealed class PadFightTargetsTests
{
    private static readonly PadFightTable Table = PadFightTable.Standard;
    // A wolf, and a creature as wide as three men and half as tall again.
    private static readonly PadFightFigure Wolf = new(-17, -27, 19, 5), Huge = new(-60, -140, 70, 12), Worm = new(-80, -60, 80, 20);
    private static readonly PadFightFigure[] Figures = [PadFightFigure.Man, Wolf, Huge, Worm];

    private static byte[] Picture(int width, int height, Func<int, int, bool> seen) => [.. Enumerable.Range(0, width * height).SelectMany(at => new byte[] { 9, 9, 9, (byte)(seen(at % width, at / width) ? 255 : 0) })];

    [TestMethod]
    public void A_figure_is_what_is_seen_of_the_picture_in_both_directions()
    {
        // Seen from the second to the ninth column and from the third row to the last but one, in a part of a larger picture.
        var picture = Picture(40, 30, (x, y) => x is >= 12 and < 19 && y is >= 8 and < 24);
        var right = PadFightFigure.Of(picture, 40, (10, 5, 20, 20), (false, false), (6, 18), (1, 1));
        Assert.AreEqual(new PadFightFigure(2 - 6, 3 - 18, 9 - 6, 19 - 18), right);
        var left = PadFightFigure.Of(picture, 40, (10, 5, 20, 20), (true, false), (20 - 6, 18), (1, 1))!;
        Assert.AreEqual((-right!.Right, -right.Left, right.Top, right.Bottom), (left.Left, left.Right, left.Top, left.Bottom), "turned over it lies on the other side of the same foot");
        Assert.AreEqual(right.Width * 2, PadFightFigure.Of(picture, 40, (10, 5, 20, 20), (false, false), (12, 36), (2, 2))!.Width, "a body drawn twice as large");
        Assert.IsTrue(!PadFightFigure.Man.Low && Wolf.Low && !Huge.Low && Worm.Low);
    }

    [TestMethod]
    public void A_creature_without_a_usable_picture_gets_the_blade_and_the_preview_says_so()
    {
        Assert.IsNull(PadFightFigure.Of(Picture(20, 20, (_, _) => false), 20, (0, 0, 20, 20), default, (10, 18), (1, 1)));
        Assert.IsNull(PadFightFigure.Of(Picture(20, 20, (x, y) => x < 3 && y < 3), 20, (0, 0, 20, 20), default, (10, 18), (1, 1)), "a few pixels are no figure");
        Assert.IsNull(PadFightFigure.Of(Picture(90, 20, (_, y) => y == 4), 90, (0, 0, 90, 20), default, (10, 18), (1, 1)), "nor is a line");
        foreach (var style in FightMarksChoice.StylesOf(FightMark.Target))
        {
            Assert.AreEqual((PadFightTargets.Blade, style == PadFightTargets.Blade ? string.Empty : PadFightTargets.NoPicture), PadFightTargets.Drawn(style, null));
            foreach (var figure in Figures) Assert.AreEqual((style, string.Empty), PadFightTargets.Drawn(style, figure));
        }
        var blade = PadFightTargets.BladeAt(Table, null, right: true);
        Assert.IsTrue(blade.HiltX > blade.X && blade.HiltY < blade.Y, "it needs the place alone");
    }

    [TestMethod]
    public void Every_place_goes_with_the_figure()
    {
        foreach (var figure in Figures)
        {
            var oval = PadFightTargets.Oval(Table, figure);
            Assert.IsTrue(oval.Rx - figure.Half >= 90 && oval.Ry > oval.InnerY && oval.InnerX >= figure.Half, $"{figure}: dark ground is left beside it: {oval}");
            foreach (var right in new[] { true, false })
            {
                var (x, y, hiltX, hiltY, turn) = PadFightTargets.BladeAt(Table, figure, right);
                Assert.IsTrue(Math.Sign(hiltX - x) == (right ? 1 : -1) && Math.Abs(hiltX) > figure.Half && hiltY < y && y <= 0, $"{figure}: the blade comes from the side and from above");
                var stamp = PadFightTargets.BladeStamp(Table, PadThemes.Wood, figure, right, PadFightPhase.Rest, 1);
                Assert.AreEqual((x, y, turn), (stamp.X, stamp.Y, stamp.Turn));
                var opening = PadFightTargets.BladeStamp(Table, PadThemes.Wood, figure, right, PadFightPhase.Rest with { Open = 0 }, 1);
                Assert.AreEqual(Table.Blade.EnterBy, Math.Sign(opening.X - x) * (right ? 1 : -1) * Math.Sqrt(Math.Pow(opening.X - x, 2) + Math.Pow(opening.Y - y, 2)), 1e-9, "it comes out of the plate");
            }
            var (leanX, leanY) = PadFightTargets.Lean(Table, figure, 1, false);
            Assert.IsTrue(leanX > 0 && leanY < 0, "the second shadow falls to the left of the foot and below it");
            Assert.AreEqual((-leanX, leanY), PadFightTargets.Lean(Table, figure, 1, true));
        }
        Assert.AreEqual(Table.Darkroom.Man, PadFightTargets.Oval(Table, PadFightFigure.Man), "a man has the numbers of the table");
        Assert.AreEqual(Table.Darkroom.Beast, PadFightTargets.Oval(Table, Wolf));
    }

    [TestMethod]
    public void Darkness_and_light_have_a_limit()
    {
        Assert.IsTrue(PadFightTargets.LeftOfMarks(Table) >= .4, $"{PadFightTargets.LeftOfMarks(Table)}: marks of the ground and friends in danger can be read at the darkest place");
        Assert.IsTrue(Table.Darkroom.Brighter <= .6 && Table.LightUnderDarkroom is > 0 and <= .6, "the creature gets no more than that lighter, and the light of the reach steps back");
        Assert.AreEqual((1d, .5, .4, 0d), (Table.Strength("25", PadFightAside.None), Table.Strength("28", PadFightAside.Action), Table.Strength("25", PadFightAside.Area), Table.Strength("29", PadFightAside.Action)));
    }

    [TestMethod]
    public void What_is_seen_through_a_faded_wall_is_not_darkened_twice()
    {
        var whole = PadFightTargets.LeftOfMarks(Table);
        Assert.AreEqual(1, PadFightTargets.MaskPart(1), "a whole body before the target is as dark as what lies behind it");
        // 64 of 255 is a whole faded wall, 128 the faded side of a corner. By how much the eye gets less of the mark counts only as far as the mark is seen through the wall.
        foreach (var seen in new[] { 64 / 255d, 128 / 255d }) Assert.IsTrue(PadFightTargets.LeftBehind(Table, seen) > .8 * whole, $"{seen}: {PadFightTargets.LeftBehind(Table, seen)} of {whole}");
        for (var seen = 0d; seen <= 1; seen += .05) Assert.IsTrue((whole - PadFightTargets.LeftBehind(Table, seen)) * (1 - seen) < .05, $"{seen}");
    }

    [TestMethod]
    public void The_plate_of_a_spell_or_a_thing_tells_no_chance_of_a_blow()
    {
        (string, string)[] hover = [("Chance", "45%"), ("Health", "100%")];
        CollectionAssert.AreEqual(new[] { ("Resisted in part", "20%"), ("Health", "100%") }, PadTurnWords.Joined([("Resisted in part", "20%")], hover, noBlow: true).ToArray());
        CollectionAssert.AreEqual(new[] { ("Chance", "70%"), ("Health", "100%") }, PadTurnWords.Joined([("Chance", "70%")], hover, noBlow: false).ToArray(), "one chance, that of the act");
        CollectionAssert.AreEqual(hover, PadTurnWords.Joined([], hover, noBlow: false).ToArray());
    }

    [TestMethod]
    public void A_target_that_fell_does_not_fade()
    {
        PadFightTarget target = new("wolf", new(3, 4), Foe: true);
        var tracks = new PadFightTracks(Table.Motion);
        tracks.Feed(new() { Target = target }, 0);
        tracks.Feed(new(), 1000);
        Assert.IsNotNull(tracks.Target.At(1010, Table.Foil.Motion, Table.Motion, FightMarksMotion.Full), "one that is left fades");
        tracks.Feed(new() { Target = target }, 2000);
        tracks.DropTarget();
        tracks.Feed(new(), 3000);
        Assert.IsNull(tracks.Target.At(3010, Table.Foil.Motion, Table.Motion, FightMarksMotion.Full));
    }

    private static readonly (double X, double Y) Hand = (-200, -20);

    [TestMethod]
    public void Help_and_harm_differ_by_form_without_their_colours()
    {
        Assert.AreNotEqual(Table.SpellFriend.Sign, Table.SpellFoe.Sign);
        foreach (var theme in PadThemes.All)
            foreach (var style in FightMarksChoice.StylesOf(FightMark.Spell))
            {
                var spells = new PadFightSpells(Table, theme);
                string Forms(bool friend) => string.Join('\n', spells.Over(style, friend, PadFightFigure.Man, Hand, PadFightPhase.Rest) is var over
                    ? over.Stamps.Select(stamp => System.Text.RegularExpressions.Regex.Replace(stamp.Glyph.Svg, "#[0-9a-f]{6}", "#") + Math.Round(stamp.X) + "," + Math.Round(stamp.Y)).Concat(over.Lines.Select(line => string.Join(' ', line.Line))) : []);
                Assert.AreNotEqual(Forms(true), Forms(false), $"{theme} {style}");
                foreach (var glyph in spells.Over(style, true, Huge, Hand, PadFightPhase.Rest).Stamps.Select(stamp => stamp.Glyph).Distinct()) Assert.AreEqual("svg", System.Xml.Linq.XDocument.Parse(glyph.Svg).Root!.Name.LocalName);
            }
    }

    [TestMethod]
    public void The_signs_stand_around_the_figure_whatever_its_shape()
    {
        var spells = new PadFightSpells(Table, PadThemes.Wood);
        foreach (var figure in Figures)
            foreach (var friend in new[] { true, false })
            {
                var over = spells.Over("33", friend, figure, Hand, PadFightPhase.Rest);
                var end = over.Lines[0].Line[^1];
                Assert.AreEqual(Hand, over.Lines[0].Line[0]);
                Assert.IsTrue(Math.Abs(end.X - (figure.Left - Table.Transfer.EndAside)) < 1e-6 && end.Y < 0 && end.Y > figure.Top, $"{figure}: the thread ends at its nearer side: {end}");
                Assert.IsTrue(over.Stamps.All(stamp => stamp.Turn != 0 || Math.Abs(stamp.X - figure.Middle) >= .8 * figure.Half || stamp.X < figure.Left), $"{figure}: no sign and no dust on its middle");
                Assert.IsEmpty(spells.Over("33", friend, figure, null, PadFightPhase.Rest).Lines, "to himself no thread leads");
                var sigils = spells.Over("32", friend, figure, Hand, PadFightPhase.Rest);
                Assert.IsTrue(sigils.Lines.Count == 0 && sigils.Stamps[0].Glyph.Width / 2 >= Math.Min(figure.Half, 3 * 18), $"{figure}: the fronds reach out from under it");
            }
    }

    [TestMethod]
    public void The_first_frame_has_every_sign_and_the_wave_runs_again_at_rest()
    {
        var spells = new PadFightSpells(Table, PadThemes.Glass);
        PadFightOver At(PadFightPhase phase) => spells.Over("33", false, Wolf, Hand, phase);
        var (rest, first) = (At(PadFightPhase.Rest), At(PadFightPhase.Rest with { Run = 0, Open = 0, Moves = true }));
        CollectionAssert.AreEqual(rest.Stamps.ToArray(), first.Stamps.ToArray());
        Assert.HasCount(rest.Lines.Count + 1, At(PadFightPhase.Rest with { Run = .5 }).Lines);

        var (tracks, look) = (new PadFightTracks(Table.Motion), Table.Transfer);
        tracks.Feed(new() { Spell = new("Wolf", new(4, 4), new(1, 1), false) }, 1000);
        PadFightPhase Phase(double passed, FightMarksMotion motion) => tracks.Spell.At(1000 + passed, look.Motion, Table.Motion, motion, look.Idle)!.Value.Phase;
        Assert.IsNull(Phase(100, FightMarksMotion.Full).Idle);
        Assert.AreEqual(.5, Phase(look.Motion.Enter + look.Idle.Every + look.Idle.Run / 2, FightMarksMotion.Full).Idle!.Value, 1e-9);
        Assert.AreEqual(PadFightPhase.Rest, Phase(look.Motion.Enter + look.Idle.Every - 1, FightMarksMotion.Full), "between two waves nothing moves");
        foreach (var still in new[] { FightMarksMotion.Calm, FightMarksMotion.Off }) Assert.AreEqual(PadFightPhase.Rest, Phase(look.Motion.Enter + look.Idle.Every + 9, still));
    }

    [TestMethod]
    public void Another_foe_is_marked_in_the_same_frame_and_the_old_one_is_let_go()
    {
        var tracks = new PadFightTracks(Table.Motion);
        PadFightTarget First = new("a", new(3, 3), true, "40%") { Part = "body" }, Second = new("b", new(5, 3), true, "60%") { Part = "body" };
        (PadFightTarget What, PadFightPhase Phase)? At(double time) => tracks.Target.At(time, Table.Foil.Motion, Table.Motion, FightMarksMotion.Full);
        tracks.Feed(new() { Target = First }, 0);
        tracks.Feed(new() { Target = Second }, 1000);
        Assert.AreEqual((Second, 1d, 0d), (At(1000)!.Value.What, At(1000)!.Value.Phase.Opacity, At(1000)!.Value.Phase.Change));
        tracks.Feed(new() { Target = Second with { Part = "head" } }, 2000);
        Assert.IsTrue(At(2001)!.Value.Phase.Change < 1, "another part of the body shows its accent");
        tracks.Feed(new() { Target = Second with { Foe = false } }, 3000);
        Assert.AreEqual(Second with { Part = "head" }, At(3001)!.Value.What, "who is not struck has no style: the last one fades");
        Assert.IsNull(At(3000 + Table.Foil.Motion.Exit));
    }

    [TestMethod]
    public void The_small_picture_holds_the_figure_and_develops()
    {
        static (double, double, double, double) Left(double u, double v) => u < .5 ? (1, 0, 0, 1) : default;
        foreach (var figure in Figures)
        {
            byte[] Paint(PadFightPhase phase) => PadFightPortrait.Paint(Table, PadThemes.Wood, figure, Left, phase, 2);
            var (rest, first) = (Paint(PadFightPhase.Rest), Paint(PadFightPhase.Rest with { Open = 0 }));
            static int At(int x, int y) => 4 * (y * 100 + x);
            var (seen, clear) = (At(48, 56), At(54, 56));
            Assert.IsTrue(rest[seen + 3] == 255 && rest[seen] > rest[seen + 1] && rest[clear] == rest[clear + 1] + (Table.Colour(PadThemes.Wood, Table.Tintype.Light) is var light ? light.R - light.G : 0), $"{figure}: the figure in its colour, beside it the glow");
            Assert.IsTrue(first[seen] < rest[seen], "it is darker while it develops");
            Assert.AreEqual(0, rest[3], "the corner is clear");
        }
    }

    private static double Measure(string text, double size, bool heavy) => text.Length * size * .5;
    private static readonly PadBox Free = new(96, 54, 1700, 900), Body = new(800, 400, 60, 180);

    private static PadWorldTarget Target => new(default, "Bandit", [("Chance", "45%"), ("Aimed at", "head")], Body, default) { Marked = true };
    private static IReadOnlyList<PadElement> Plate(PadTargetPlate plate, PadWorldTarget target, params PadBox[] keep) => plate.Elements(target, new("Strike", true), ControllerButtons.A, keep, Free, default, Measure);

    [TestMethod]
    public void The_plate_stands_at_the_blade_or_takes_it_in()
    {
        var plate = new PadTargetPlate();
        var target = Target with { Hilts = [new(960, 480, true), new(700, 480, false)] };
        Assert.IsTrue(Plate(plate, target) is var right && plate.Blade == PadBladeSide.Right && right.Min(element => element.Box.X) >= 959.5 && right.All(element => element.Picture is null));
        PadBox wall = new(1000, 300, 100, 400), other = new(300, 300, 300, 400);
        Assert.IsTrue(Plate(plate, target, wall) is var left && plate.Blade == PadBladeSide.Left && left.Max(element => element.Box.Right) <= 700.5);
        _ = Plate(plate, target);
        Assert.AreEqual(PadBladeSide.Left, plate.Blade, "it keeps its side while that is free");
        var inside = Plate(plate, target, wall, other);
        Assert.AreEqual(PadBladeSide.InPlate, plate.Blade);
        var picture = inside.Single(element => element.Picture == PadTargetPlate.BladePicture).Box;
        Assert.IsTrue(inside.Where(element => element.Picture is null).All(element => !PadPlate.Meet(element.Box, picture)) && inside.All(element => !PadPlate.Meet(element.Box, Body)));
    }

    [TestMethod]
    public void The_plate_leaves_the_second_shadow_free()
    {
        // Each place of the figure, laid down as the shadow is, lies in the box.
        foreach (var figure in Figures)
            foreach (var mirrored in new[] { false, true })
            {
                var (box, lean) = (PadFightTargets.ShadowBox(Table, figure, mirrored), PadFightTargets.Lean(Table, figure, 1, mirrored));
                foreach (var x in new[] { figure.Left, figure.Right })
                    foreach (var y in new[] { figure.Top, 0, figure.Bottom })
                        Assert.IsTrue(x + y * lean.X is var across && y * lean.Y is var down && box.X < across && across < box.Right && box.Y < down && down < box.Bottom, $"{figure}, {mirrored}: {x}, {y}");
            }
        // Only the left and the ground below are free around him, and the shadow lies at his left foot.
        PadBox[] around = [new(Body.X - 400, 0, 1200, Body.Y - 100), new(Body.Right, 0, 600, 1080)];
        var shadow = new PadBox(Body.X - 90, Body.Bottom - 60, 110, 90);
        Assert.IsTrue(Plate(new(), Target, around).Any(element => PadPlate.Meet(element.Box, shadow)), "without it the plate would stand there");
        Assert.IsTrue(Plate(new(), Target with { Shadow = shadow }, around).All(element => !PadPlate.Meet(element.Box, shadow) && !PadPlate.Meet(element.Box, Body)));
        // Where only the ground below is free it stands under the shadow.
        PadBox[] sides = [new(0, 0, 1920, Body.Y), new(0, Body.Y, Body.X, Body.Height), new(Body.Right, Body.Y, 1000, Body.Height)];
        Assert.IsTrue(Plate(new(), Target with { Shadow = shadow }, sides).All(element => element.Box.Y >= shadow.Bottom && sides.All(other => !PadPlate.Meet(element.Box, other))));
        // And where that is taken too, past its end.
        PadBox[] tight = [new(0, 0, 1920, Body.Y), new(Body.Right, Body.Y, 1000, 700), new(0, shadow.Bottom + 60, 1920, 400)];
        var past = Plate(new(), Target with { Shadow = shadow }, tight);
        Assert.IsTrue(past.Count > 0 && past.All(element => element.Box.Right <= shadow.X && tight.All(other => !PadPlate.Meet(element.Box, other))));
    }

    [TestMethod]
    public void Part_and_chance_stand_once_in_the_plate()
    {
        foreach (var target in new[] { Target, Target with { Portrait = "one" }, Target with { Hilts = [new(960, 480, true)] } })
        {
            var texts = Plate(new(), target).SelectMany(element => new[] { element.Text, element.Detail }).ToArray();
            Assert.AreEqual((1, 1, 1), (texts.Count(text => text.Contains("45%", StringComparison.Ordinal)), texts.Count(text => text == "head"), texts.Count(text => text == "Bandit")));
        }
        // No mark holds a text.
        foreach (var style in FightMarksChoice.StylesOf(FightMark.Spell)) Assert.IsFalse(new PadFightSpells(Table, PadThemes.Wood).Over(style, false, Wolf, Hand, PadFightPhase.Rest).Stamps.Any(stamp => stamp.Glyph.Svg.Contains("<text", StringComparison.Ordinal)));
    }
}
