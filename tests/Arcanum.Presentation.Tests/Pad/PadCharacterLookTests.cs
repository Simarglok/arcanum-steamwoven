using Arcanum.Input;
using Arcanum.Presentation.Pad;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests.Pad;

/// <summary>How the parts of the page Character are laid out: the room between columns and over headings, the lamps of the points, the instruments and the signs cut out of the game's own buttons.</summary>
[TestClass]
public sealed class PadCharacterLookTests
{
    // The frame of the focus goes so far over its row (assets/pad-kit/parts.json, "focus").
    private const double Frame = 9, Between = 20, Air = 16;

    private static PadDriver Part(int part)
    {
        var pad = PadCharacterPageTests.Scenes().First()().Pad;
        for (var i = 0; i < part; i++) pad.Triggers(0, 1).Wait(.05).Triggers(0, 0).Wait(.05);
        return pad;
    }

    [TestMethod]
    public void Columns_stand_apart_and_no_focus_cuts_a_heading_at_any_size()
    {
        var headings = 0;
        foreach (var size in new[] { 1, 1.25, 1.5 })
            TestLook.With(new(size, false), () =>
            {
                for (var part = 0; part < 4; part++)
                {
                    var stack = Part(part).Stack;
                    stack.Type = () => new(new(size, false), PadTextSizeTests.Measure, GlyphFamily.Xbox);
                    var shown = stack.Elements(stack.Top).Where(element => !element.Hidden).ToArray();
                    PadElement[] rows = [.. shown.Where(element => element.List is not null)];
                    // Rows at one height: those in a row of cells stand closer, since no other row lies between them.
                    foreach (var one in rows.Where(row => row.List != "resistances"))
                        foreach (var other in rows.Where(other => other.List != "resistances" && other.Box.X > one.Box.X && other.Box.Y < one.Box.Bottom && other.Box.Bottom > one.Box.Y))
                            Assert.IsGreaterThanOrEqualTo(Between, other.Box.X - one.Box.Right, $"part {part} at {size}: {one.Id} and {other.Id}");
                    foreach (var heading in shown.Where(element => element.Role == "heading.quiet"))
                    {
                        headings++;
                        var text = PadPicture.DrawHud([heading], PadTextSizeTests.Measure).Single(mark => mark.Kind == PadMarkKind.Text).Box;
                        PadElement[] column = [.. rows.Where(row => row.Box.X < heading.Box.Right && row.Box.Right > heading.Box.X)];
                        foreach (var row in column)
                            Assert.IsTrue(row.Box.Y - Frame >= text.Bottom || row.Box.Bottom + Frame <= text.Y, $"part {part} at {size}: the focus on {row.Id} cuts '{heading.Text}'");
                        if (column.Where(row => row.Box.Bottom <= heading.Box.Y).Select(row => (double?)row.Box.Bottom).Max() is { } above)
                            Assert.IsGreaterThanOrEqualTo(Air, heading.Box.Y - above, $"part {part} at {size}: over '{heading.Text}'");
                    }
                }
            });
        Assert.IsGreaterThan(15, headings);
    }

    [TestMethod]
    public void The_lamps_show_as_many_points_as_fit_and_say_when_there_are_more()
    {
        Assert.AreEqual((0, 0, false), PadCharacterLook.Lamps(0, 0));
        Assert.AreEqual((5, 2, false), PadCharacterLook.Lamps(5, 2));
        var (all, _, more) = PadCharacterLook.Lamps(60, 0);
        Assert.IsTrue(all > 8 && more);
        Assert.AreEqual((all, 0, false), PadCharacterLook.Lamps(all, 0));
        Assert.AreEqual((1, all - 1, true), PadCharacterLook.Lamps(2, 60), "one stays green while a point is free");
        Assert.AreEqual((0, all, false), PadCharacterLook.Lamps(0, 60));
    }

    [TestMethod]
    public void The_needle_the_pointer_and_the_tube_stand_where_the_value_is()
    {
        PadElement Of(IEnumerable<PadElement> elements, string id) => elements.Single(element => element.Id == id);
        foreach (var (value, turn, number) in new[] { (-100, -90d, "-100"), (0, 0, "0"), (50, 45, "+50"), (300, 90, "+300") })
        {
            PadElement[] dial = [.. PadInstruments.Dial(new(0, 0, 190, 190), value)];
            Assert.AreEqual(turn, Of(dial, "dial needle").Turn);
            Assert.AreEqual(number, Of(dial, "dial number").Text);
        }
        double At(int value) => Of(PadInstruments.Scale(0, 0, 324, value), "scale pointer").Box.CentreX;
        Assert.IsTrue(At(-100) < At(-1) && At(-1) < At(0) && At(0) < At(100));
        Assert.AreEqual(162, At(0), .01, "nobody leans to a side in the middle");

        PadElement[] tube = [.. PadInstruments.Tube("skill 1", new(0, 0, 212, 20), 20, 4, 2, .5)];
        Assert.AreEqual((.2, 5.5 / 20), (Of(tube, "skill 1 tube kept").Part, Of(tube, "skill 1 tube").Part));
        Assert.IsTrue(tube.All(element => element.On == "skill 1"), "it is drawn over the light of its line");
    }

    [TestMethod]
    public void A_sign_of_the_aptitude_is_the_coloured_figure_of_the_button_alone()
    {
        // The olive plate of the button with a square in it, in the dark colours of the original.
        const int side = 40;
        foreach (var (name, colour, channel) in new[] { (PadInstruments.Technology, new byte[] { 0x59, 0x2c, 0x01 }, 0), (PadInstruments.Magick, [0x17, 0x36, 0x63], 2) })
        {
            var button = new byte[4 * side * side];
            for (var i = 0; i < side * side; i++)
            {
                byte[] here = i % side is >= 10 and < 30 && i / side is >= 12 and < 32 ? colour : [0x2a, 0x29, 0x0d];
                (button[4 * i], button[4 * i + 1], button[4 * i + 2], button[4 * i + 3]) = (here[0], here[1], here[2], 255);
            }
            var cut = PadAptitude.Cut(name, button, side, side, 22)!;
            Assert.HasCount(4 * 22 * 22, cut);
            Assert.AreEqual((byte)0, cut[3], name + ": nothing of the plate");
            var middle = 4 * (11 * 22 + 11);
            Assert.AreEqual(255, cut[middle + 3], name);
            Assert.IsGreaterThan(180, cut[middle + channel], name + ": lighter than in its button");
            Assert.IsNull(PadAptitude.Cut(name, new byte[4 * side * side], side, side, 22));
            Assert.IsNull(PadAptitude.Cut(name, button, side, side + 1, 22));
        }
        Assert.IsTrue(PadAptitude.ArtOf(PadInstruments.Magick) is not null && PadAptitude.ArtOf("Hammer") is null);
    }
}
