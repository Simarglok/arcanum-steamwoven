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

    private static IReadOnlyList<PadElement> RowOf(PadTurnLamps lamps, PadLook? look = null) => [.. PadHud.Elements(PadHudTests.Full with { Points = lamps.Cue is null ? lamps.Points : null, Acting = "Wolf", Takes = lamps.Takes, Cue = lamps.Cue ?? 0 }, [], Measure, look)
        .Where(element => element.Role?.StartsWith("lamp", StringComparison.Ordinal) == true)];

    private static PadElement[] LampsOf(PadTurnLamps lamps, PadLook? look = null) => [.. RowOf(lamps, look).Where(element => element.Kind == PadElementKind.Gauge)];

    // G: left, O: the plan takes it, R: it is missing, a point: dark.
    private static string Row(PadTurnLamps lamps) => string.Concat(lamps.States.Select(state => state switch { ActionPointLamp.Left => 'G', ActionPointLamp.Cost => 'O', ActionPointLamp.Shortfall => 'R', _ => '.' }));

    [TestMethod]
    public void The_lamps_tell_what_is_left_what_the_plan_takes_and_what_is_missing()
    {
        Assert.AreEqual("GGGOOOOO............", Row(new(8, 5)));
        Assert.AreEqual("GGG.................", Row(new(3, 0)));
        Assert.AreEqual("OOORR...............", Row(new(3, 5)));
        Assert.AreEqual(new string('.', 20), Row(new(0, 5)), "nothing is left");
        Assert.AreEqual(new string('G', 20), Row(new(60, 5)), "never more than the twenty of the original");
        Assert.AreEqual("G......G.....G......", Row(new(0, 0, 0)), "another's turn");
        Assert.AreEqual(".G......G.....G.....", Row(new(0, 0, 1)));
        Assert.AreEqual("1 8 14", string.Join(" ", LampsOf(new(0, 0, 0)).Select((lamp, i) => lamp.Part > 0 ? i + 1 : 0).Where(i => i > 0)), "the HUD draws them, whatever layer is open over it");
    }

    [TestMethod]
    public void The_lamps_lie_on_their_rod_and_over_their_light()
    {
        foreach (var theme in PadThemes.All)
        {
            var marks = PadPicture.DrawHud(RowOf(new(3, 5)), Measure, kit: PadKitTests.Kit(theme));
            Assert.AreEqual("lamp.rod lamp.short.light lamp.short.light lamp.cost lamp.cost lamp.cost lamp.short lamp.short lamp.off", string.Join(" ", marks.Take(9).Select(mark => mark.Text)));
            marks = PadPicture.DrawHud(RowOf(new(2, 1)), Measure, kit: PadKitTests.Kit(theme));
            Assert.AreEqual("lamp.rod lamp.light lamp.off lamp lamp.cost lamp.off", string.Join(" ", marks.Take(6).Select(mark => mark.Text)));
            Assert.IsTrue(marks.All(mark => mark.Kind == PadMarkKind.Part && mark.Seen is null), "whole parts");
        }
        // Without the kit each state has a length of its own beside its colour.
        var plain = PadPicture.DrawHud([.. LampsOf(new(1, 0)), .. LampsOf(new(1, 2))], Measure).Where(mark => mark.Kind == PadMarkKind.Fill && mark.Colour != PadPicture.Dark).ToArray();
        Assert.AreEqual(3, plain.Select(mark => (mark.Box.Width, mark.Colour)).Distinct().Count());
    }

    // The part of the rod has its joints and its crosses where the lamps meet.
    [TestMethod]
    public void The_row_lies_in_the_middle_of_the_panel_of_the_turn_beside_health_and_fatigue()
    {
        var part = PadKitTests.Kit(PadThemes.Wood).For("lamp.rod")!.Single().Part;
        foreach (var look in Looks) TestLook.With(look, () =>
        {
            var hud = PadHud.Elements(PadHudTests.Full with { Points = 14, Companions = [] }, [], look.Widths(Measure), look);
            PadBox Of(string id) => hud.Single(element => element.Id == id).Box;
            var (panel, words, rod, lamps) = (Of("turn"), Of("turn words"), RowOf(new(14, 3), look).Single(element => element.Id == "points rod").Box, LampsOf(new(14, 3), look));
            Assert.AreEqual((Of("health").Right + 8, Of("health").Y, Of("fatigue").Bottom), (panel.X, panel.Y, panel.Bottom), look.ToString());
            Assert.IsTrue(panel.Right <= PadSlots.X - 12, look.ToString());
            Assert.AreEqual(look.Text > 1 ? (432, 7, 8) : (450, 16, 17), (panel.Width, rod.X - panel.X, panel.Right - rod.Right), look.ToString());
            Assert.AreEqual((part.Cut.Left, part.Cut.Right), (lamps[0].Box.X - rod.X, rod.Right - lamps[^1].Box.Right), look.ToString());
            Assert.AreEqual(part.Width - part.Cut.Left - part.Cut.Right, lamps[5].Box.X - lamps[0].Box.X, "a group and its cross");
            Assert.IsTrue(words.Y >= panel.Y + 6 && words.Bottom <= rod.Y && rod.Bottom <= panel.Bottom - 9, $"{look}: {panel} {words} {rod}");
        });
    }

    // Nothing is drawn plainly in the turn and in the menu.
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
                string[] wanted = name.StartsWith("menu", StringComparison.Ordinal) ? ["ground", "panel", "focus", "row", "grey", "prompt", "sign"] : ["plate", "prompt", "sign"];
                CollectionAssert.IsSubsetOf(wanted, marks.Where(mark => mark.Kind == PadMarkKind.Part).Select(mark => mark.Text).Distinct().ToArray(), $"{theme} {name}");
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
