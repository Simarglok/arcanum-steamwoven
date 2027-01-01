using Arcanum.Input;
using Arcanum.Presentation.Hud;
using Arcanum.Presentation.Pad;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests.Pad;

/// <summary>The points of the turn, the plate of its target and the menu of a target in the parts of the kit.</summary>
[TestClass]
public sealed class PadRoundLookTests
{
    private static readonly PadLook[] Looks = [.. from size in new[] { 1, 1.25, 1.5 } from television in new[] { false, true } select new PadLook(size, television)];

    private static double Measure(string text, double size, bool heavy) => PadTextSizeTests.Measure(text, size, heavy);

    private static PadScene Scene(string name) => PadTwiceTests.Scenes().Select(open => open()).First(scene => scene.Name == name);

    private static IReadOnlyList<PadMark> Drawn(PadScene scene, PadKit? kit) => PadPicture.Draw(scene.Pad.Stack, GlyphFamily.Xbox, PadHoldMode.Hold, Measure, kit);

    private static (PadBox Panel, PadElement[] Lamps) LampsOf(PadTurnLamps lamps)
    {
        var elements = PadTurnPageTests.OfAnothersTurn(lamps);
        return (elements.Single(element => element.Id == "lamps").Box, [.. elements.Where(element => element.Id.StartsWith("lamp ", StringComparison.Ordinal))]);
    }

    // G: left, O: the plan takes it, R: it is missing, a point: dark.
    private static string Row(PadTurnLamps lamps) => string.Concat(lamps.States.Select(state => state switch { ActionPointLamp.Left => 'G', ActionPointLamp.Cost => 'O', ActionPointLamp.Shortfall => 'R', _ => '.' }));

    [TestMethod]
    public void The_lamps_tell_what_is_left_what_the_plan_takes_what_is_missing_and_what_is_spent()
    {
        Assert.AreEqual("GGGOOOOO", Row(new(8, 5, 8)));
        Assert.AreEqual("GGG.....", Row(new(3, 0, 8)));
        Assert.AreEqual("OOORR...", Row(new(3, 5, 8)));
        Assert.AreEqual("OOOOOOOORR", Row(new(8, 10, 8)), "longer only by what is missing");
        Assert.AreEqual("GG", Row(new(2, 0, 0)), "what the turn began with is not known");
        Assert.AreEqual("........", Row(new(0, 5, 8)), "nothing is left");
        Assert.AreEqual(new string('G', 20), Row(new(60, 5, 60)), "never more than the twenty of the original");
        Assert.AreEqual("G......G.....G......", Row(new(0, 0, 0, 0)), "another's turn");
        Assert.AreEqual(".G......G.....G.....", Row(new(0, 0, 0, 1)));
        Assert.AreEqual(0, PadTurnPageTests.OfAnothersTurn(default).Count);
    }

    [TestMethod]
    public void The_form_of_a_lamp_tells_the_same_as_its_colour_with_the_kit_and_without()
    {
        foreach (var theme in PadThemes.All)
        {
            var marks = PadPicture.DrawHud(LampsOf(new(3, 5, 6)).Lamps, Measure, kit: PadKitTests.Kit(theme));
            Assert.AreEqual("lamp.cost lamp.cost lamp.cost lamp.short lamp.short lamp.off", string.Join(" ", marks.Select(mark => mark.Text)));
            marks = PadPicture.DrawHud(LampsOf(new(2, 1, 2)).Lamps, Measure, kit: PadKitTests.Kit(theme));
            Assert.AreEqual("lamp.off lamp lamp.cost", string.Join(" ", marks.Select(mark => mark.Text)));
            Assert.IsTrue(marks.All(mark => mark.Seen is null), "whole parts");
        }
        var plain = PadPicture.DrawHud([.. LampsOf(new(1, 0, 1)).Lamps, .. LampsOf(new(1, 2, 3)).Lamps], Measure).Where(mark => mark.Kind == PadMarkKind.Fill && mark.Colour != PadPicture.Dark).ToArray();
        Assert.AreEqual(3, plain.Select(mark => (mark.Box.Width, mark.Colour)).Distinct().Count());
    }

    [TestMethod]
    public void The_lamps_stand_alike_between_the_values_and_the_slots_however_many_there_are()
    {
        foreach (var look in Looks) TestLook.With(look, () =>
        {
            for (var points = 1; points <= 25; points++)
            {
                var (panel, lamps) = LampsOf(new(points, 1, points));
                var what = $"{look} {points}";
                Assert.IsTrue(panel.X >= PadHud.Beside(look) && panel.Right <= PadSlots.X - 12, what);
                Assert.AreEqual(Math.Min(points, 20), lamps.Length, what);
                Assert.IsTrue(lamps[0].Box.X == panel.X + 12 && lamps[^1].Box.Right == panel.Right - 12, what + ": the same free space at both ends");
                double[] pitches = [.. lamps.Zip(lamps.Skip(1)).Select((pair, at) => pair.Second.Box.X - pair.First.Box.X - (lamps.Length > 10 && at % 5 == 4 ? 6 : 0)).Distinct()];
                Assert.IsTrue(pitches.Length == 0 || pitches is [18 or 21 or 24], what + ": " + string.Join(" ", pitches));
            }
        });
    }

    // Nothing but the marks on the ground is drawn plainly in the turn and in the menu.
    [TestMethod]
    public void The_turn_and_the_menu_are_drawn_with_the_kit_in_both_themes()
    {
        foreach (var theme in PadThemes.All)
        {
            var kit = PadKitTests.Kit(theme);
            foreach (var name in new[] { "turn, a foe", "turn, too few points", "turn, no points left", "menu of a target" })
            {
                var marks = Drawn(Scene(name), kit);
                Assert.IsFalse(marks.Any(mark => mark.Kind is PadMarkKind.Fill or PadMarkKind.Frame or PadMarkKind.Dashes), $"{theme} {name}");
                string[] wanted = name.StartsWith("menu", StringComparison.Ordinal) ? ["ground", "panel", "focus", "row", "grey", "prompt", "sign"] : ["plate", "lamp.off", "prompt", "sign"];
                CollectionAssert.IsSubsetOf(wanted, marks.Where(mark => mark.Kind == PadMarkKind.Part).Select(mark => mark.Text).Distinct().ToArray(), $"{theme} {name}");
                foreach (var ground in marks.Where(mark => mark.Kind == PadMarkKind.Reach)) Assert.AreEqual(kit.Mark("ground", PadPicture.Reached), ground.Colour, "the reach has the colour of the theme");
            }
        }
    }

    [TestMethod]
    public void The_rows_of_the_menu_leave_the_frame_of_the_panel_free_and_one_that_is_off_has_a_broken_frame_in_focus_too()
    {
        var kit = PadKitTests.Kit(PadThemes.Wood);
        foreach (var look in Looks) TestLook.With(look, () =>
        {
            var scene = Scene("menu of a target");
            scene.Pad.Stack.Type = () => new(look, Measure, GlyphFamily.Xbox);
            scene.Pad.Wait(.1);
            var elements = scene.Pad.Stack.Elements(scene.Pad.Stack.Top);
            var (panel, rows) = (elements.Single(element => element.Kind == PadElementKind.Panel).Box, elements.Where(element => element.Kind == PadElementKind.Entry).ToArray());
            Assert.IsTrue(rows.All(row => Math.Abs(row.Box.X - panel.X - 24) < .01 && Math.Abs(panel.Right - row.Box.Right - 24) < .01), look.ToString());
            // The corners of wood reach 27 into the panel.
            Assert.IsGreaterThanOrEqualTo(27 + 8, panel.Bottom - rows[^1].Box.Bottom, look.ToString());
            var off = rows.Single(row => row.Grey);
            string[] Of(PadElement row) => [.. Drawn(scene, kit).Where(mark => mark.Kind == PadMarkKind.Part && mark.Box == row.Box).Select(mark => mark.Text)];
            CollectionAssert.AreEqual(new[] { "grey" }, Of(off));
            scene.Pad.Stack.SetFocus(off.Id);
            CollectionAssert.AreEqual(new[] { "focus.off" }, Of(off));
        });
    }

    // A panel has corners that reach 48 into it, where the texts of this plate begin.
    [TestMethod]
    public void The_lines_of_a_target_stand_on_a_plate_however_many_there_are()
    {
        var kit = PadKitTests.Kit(PadThemes.Wood);
        foreach (var lines in new[] { 1, 6, 12 })
        {
            var target = new PadWorldTarget(default, "Wolf", [.. Enumerable.Range(1, lines).Select(line => ("A line of some length", $"{line} of them"))], new(900, 200, 60, 130), new(890, 300, 100, 50));
            var marks = PadPicture.DrawHud(new PadTargetPlate().Elements(target, new("Attack", true), ControllerButtons.A, [], new(32, 32, 1856, 930), GlyphFamily.Xbox, Measure), Measure, kit: kit);
            Assert.AreEqual("plate plate sign plate", string.Join(" ", marks.Where(mark => mark.Kind == PadMarkKind.Part).Select(mark => mark.Text)), $"{lines} lines");
            Assert.AreEqual(2 + 2 * lines, marks.Count(mark => mark.Kind == PadMarkKind.Text));
            Assert.IsTrue(marks.Where(mark => mark.Kind == PadMarkKind.Text).All(mark => mark.Colour == kit.Ink("text")), "the numbers too");
        }
    }
}
