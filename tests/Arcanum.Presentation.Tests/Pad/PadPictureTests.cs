using Arcanum.Input;
using Arcanum.Presentation.Pad;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Input.ControllerButtons;

namespace Arcanum.Presentation.Tests.Pad;

/// <summary>The picture of the layers as marks: the order of the layers, the signs of the focus, plates, text that is too long, prompts and the signs of the buttons.</summary>
[TestClass]
public sealed class PadPictureTests
{
    // Every letter is half as wide as the text is high, a heavy one a little more.
    private static double Measure(string text, double size, bool heavy) => text.Length * size * (heavy ? .55 : .5);

    private static PadElement Entry(string id, double y) => new(id, PadElementKind.Entry, new(100, y, 400, 60), id, 24, "list");

    private static TestPage List(string id, bool covers) => new(new(id, PadLayer.Row("use", "Use", A, "more", "More"), PadLayer.Row("sort", "Sort", X)) { CoversWorld = covers, StopsWorld = true }, Entry("a", 100), Entry("b", 178));

    private static PadStack Open(params TestPage[] own)
    {
        var stack = new PadStack(new PadPages(screen => new PadOriginalPage(screen)));
        foreach (var page in own) stack.Open(page);
        return stack;
    }

    private static IReadOnlyList<PadMark> Draw(PadStack stack, GlyphFamily family = GlyphFamily.Xbox) => PadPicture.Draw(stack, family, PadHoldMode.Hold, Measure);

    private static PadMark Text(IReadOnlyList<PadMark> marks, string text) => marks.Single(mark => mark.Kind == PadMarkKind.Text && mark.Text == text);

    // The contrast of WCAG, by which the rules count.
    private static double Contrast(PadColour one, PadColour other)
    {
        static double Light(PadColour colour)
        {
            static double Part(byte value) { var part = value / 255d; return part <= .04045 ? part / 12.92 : Math.Pow((part + .055) / 1.055, 2.4); }
            return .2126 * Part(colour.R) + .7152 * Part(colour.G) + .0722 * Part(colour.B);
        }
        var (a, b) = (Light(one), Light(other));
        return (Math.Max(a, b) + .05) / (Math.Min(a, b) + .05);
    }

    [TestMethod]
    public void What_lies_on_the_ground_goes_under_the_plates_of_the_HUD_and_nothing_else_does()
    {
        var box = new PadBox(100, 100, 80, 40);
        var page = new TestPage(new("aim", PadLayer.Row("use", "Use", A)), new PadElement("cell", PadElementKind.Ground, box), new("mark", PadElementKind.Ring, box), new("word", PadElementKind.Label, new(100, 60, 200, 40), "Throw", 24));
        var marks = Draw(Open(page));
        var ground = marks.Where(PadPicture.OnGround).ToArray();
        CollectionAssert.AreEquivalent(new[] { PadMarkKind.Ground, PadMarkKind.GroundLine, PadMarkKind.Ring }, ground.Select(mark => mark.Kind).Distinct().ToArray());
        CollectionAssert.AreEqual(marks.Take(ground.Length).ToArray(), ground, "on one canvas too the ground comes first");
        Assert.IsFalse(PadPicture.OnGround(Text(marks, "Throw")) || PadPicture.OnGround(Text(marks, "Use")), "words and prompts stay above");
        var hud = PadPicture.DrawHud([new("fate", PadElementKind.Label, box, "Fate 0", 24)], Measure);
        Assert.IsTrue(hud.Count > 1 && !hud.Any(PadPicture.OnGround), "the plates of the HUD lie over the ground");
    }

    [TestMethod]
    public void The_original_screen_on_top_is_not_drawn_over()
    {
        var stack = Open();
        Assert.IsEmpty(Draw(stack));
        stack.Open(List("bag", covers: true));
        Assert.IsNotEmpty(Draw(stack));
        stack.GoBack();
        Assert.IsEmpty(Draw(stack));
    }

    [TestMethod]
    public void A_covering_layer_hides_those_below_and_another_one_shades_them()
    {
        var marks = Draw(Open(List("low", covers: false), List("page", covers: true), List("question", covers: false)));
        var covers = marks.Where(mark => mark.Kind == PadMarkKind.Cover).Select(mark => mark.Colour.A).ToArray();
        CollectionAssert.AreEqual(new byte[] { 255, PadPicture.Shade.A }, covers);
        Assert.AreEqual(PadMarkKind.Cover, marks[0].Kind);
        Assert.AreEqual(2, marks.Count(mark => mark.Text == "a"), "the lowest layer is not drawn");
    }

    [TestMethod]
    public void The_page_of_a_screen_shades_the_world_too_when_it_stops_it()
    {
        foreach (var stops in new[] { true, false })
        {
            var stack = new PadStack(new PadPages(screen => new PadOriginalPage(screen), new TestPage(new("talk") { StopsWorld = stops }, Entry("a", 100))));
            stack.Follow("talk");
            Assert.AreEqual(stops ? 1 : 0, Draw(stack).Count(mark => mark.Kind == PadMarkKind.Cover && mark.Colour == PadPicture.Shade));
        }
    }

    [TestMethod]
    public void The_focus_has_a_light_fill_with_heavy_dark_text_and_a_frame_on_a_dark_ground()
    {
        var marks = Draw(Open(List("bag", covers: true)));
        var (held, other) = (Text(marks, "a"), Text(marks, "b"));
        Assert.IsTrue(held.Heavy && !other.Heavy);
        Assert.AreEqual(PadPicture.Dark, held.Colour);
        var frame = marks.Single(mark => mark.Kind == PadMarkKind.Frame && mark.Size == 4);
        Assert.IsTrue(frame.Box.X < 100 && frame.Box.Right > 500 && frame.Box.Y < 100 && frame.Box.Bottom > 160);
        Assert.IsTrue(marks.Any(mark => mark.Kind == PadMarkKind.Fill && mark.Colour == PadPicture.Plate && mark.Box.X < frame.Box.X && mark.Box.Bottom > frame.Box.Bottom), "it stands out from a light world too");
    }

    [TestMethod]
    public void The_focus_of_a_layer_below_keeps_a_light_border_alone()
    {
        var marks = Draw(Open(List("bag", covers: true), new TestPage(new("question"), Entry("yes", 500))));
        Assert.AreEqual(1, marks.Count(mark => mark.Kind == PadMarkKind.Frame && mark.Size == 4));
        Assert.IsFalse(Text(marks, "a").Heavy);
        Assert.IsTrue(marks.Any(mark => mark.Kind == PadMarkKind.Frame && mark.Box == new PadBox(100, 100, 400, 60) && mark.Colour == PadPicture.Light));
    }

    [TestMethod]
    public void What_cannot_act_has_a_weak_frame_and_in_focus_a_dull_plate()
    {
        foreach (var first in new[] { "a", "b" })
        {
            var page = new TestPage(new("bag") { FirstFocus = first }, Entry("a", 100) with { Grey = true }, Entry("b", 178));
            var marks = Draw(Open(page)).Where(mark => mark.Box.Y == 100).ToArray();
            Assert.AreEqual(first == "a" ? (PadPicture.Off, PadPicture.Off) : (PadPicture.Plate, PadPicture.Line), (marks.First(mark => mark.Kind == PadMarkKind.Fill).Colour, marks.Single(mark => mark.Kind == PadMarkKind.Frame).Colour));
        }
    }

    [TestMethod]
    public void A_square_picture_stands_as_far_from_the_top_the_bottom_and_the_left_and_the_name_behind_it()
    {
        foreach (var (height, gap, size) in new[] { (60, 10, 40), (84, 10, 64), (120, 28, 64) })
        {
            var row = Entry("a", 100) with { Box = new(100, 100, 400, height), Picture = "spell", Square = true };
            foreach (var grey in new[] { false, true })
            {
                var marks = Draw(Open(new TestPage(new("spells") { FirstFocus = "b" }, row with { Grey = grey }, Entry("b", 400))));
                var picture = marks.Single(mark => mark.Kind == PadMarkKind.Picture);
                Assert.AreEqual((new PadBox(100 + gap, 100 + gap, size, size), row.Box, false, grey), (picture.Box, picture.Row!.Value, picture.Lit, picture.Colour.A < 255));
                Assert.AreEqual(picture.Box.Right + 12, marks.First(mark => mark.Kind == PadMarkKind.Text && mark.Text == row.Text).Box.X);
            }
            Assert.IsTrue(Draw(Open(new TestPage(new("spells"), row))).Single(mark => mark.Kind == PadMarkKind.Picture).Lit, "on the focus");
        }
    }

    [TestMethod]
    public void A_heading_of_a_group_points_down_or_to_the_right_and_a_box_is_ticked_or_not()
    {
        PadMark[] Marks(PadHead head) => [.. Draw(Open(new TestPage(new("list") { FirstFocus = "b" }, Entry("a", 100) with { Head = head }, Entry("b", 200))))];
        Assert.IsFalse(Marks(PadHead.Open).Single(mark => mark.Kind == PadMarkKind.Tail).Turned);
        Assert.IsTrue(Marks(PadHead.Folded).Single(mark => mark.Kind == PadMarkKind.Tail).Turned);
        int Filled(PadHead head) => Marks(head).Count(mark => mark.Kind == PadMarkKind.Fill && mark.Box is { Width: < 24 });
        Assert.AreEqual((0, 1), (Filled(PadHead.Off), Filled(PadHead.On)));
        foreach (var head in Enum.GetValues<PadHead>()) Assert.IsTrue(Marks(head).First(mark => mark.Kind == PadMarkKind.Text).Box.X >= (head == PadHead.None ? 118 : 148), head.ToString());
    }

    [TestMethod]
    public void Text_over_the_world_lies_on_a_plate_and_on_a_page_or_a_panel_it_needs_none()
    {
        var label = new PadElement("name", PadElementKind.Label, new(200, 200, 300, 48), "name", 24);
        int Plates(bool covers, params PadElement[] more) => Draw(Open(new TestPage(new("tag") { CoversWorld = covers }, [.. more, label]))).Count(mark => mark.Kind == PadMarkKind.Fill && mark.Box == label.Box);
        Assert.AreEqual(1, Plates(covers: false));
        Assert.AreEqual(0, Plates(covers: true));
        Assert.AreEqual(0, Plates(covers: false, new PadElement("panel", PadElementKind.Panel, new(100, 100, 600, 400))));
    }

    [TestMethod]
    public void A_long_text_breaks_between_words_and_what_does_not_fit_ends_in_dots()
    {
        CollectionAssert.AreEqual(new[] { "one two", "three", "four" }, PadPicture.Lines("one two three\nfour", 80, 20, false, 9, Measure).ToArray());
        CollectionAssert.AreEqual(new[] { "one two", "three…" }, PadPicture.Lines("one two three four", 80, 20, false, 2, Measure).ToArray());
        CollectionAssert.AreEqual(new[] { "an", "unbreaka", "ble one" }, PadPicture.Lines("an unbreakable one", 80, 20, false, 9, Measure).ToArray());
        CollectionAssert.AreEqual(new[] { "unbreak…" }, PadPicture.Lines("unbreakable", 80, 20, false, 1, Measure).ToArray());
        var long_ = Entry("a", 100) with { Text = "a name that is much too long for its row", Detail = "120" };
        var marks = Draw(Open(new TestPage(new("bag") { CoversWorld = true }, long_)));
        var name = marks.Single(mark => mark.Kind == PadMarkKind.Text && mark.Text.EndsWith('…'));
        Assert.IsTrue(name.Box.Right < Text(marks, "120").Box.X && Text(marks, "120").Box.Right <= 500 - PadPicture.Padding + .01);
    }

    [TestMethod]
    public void The_prompts_stand_right_aligned_in_their_line_and_name_what_is_held()
    {
        var marks = Draw(Open(List("bag", covers: true)));
        var words = marks.Where(mark => mark.Kind == PadMarkKind.Text && mark.Size == 22).Select(mark => mark.Text).ToArray();
        CollectionAssert.AreEqual(new[] { "Use, hold: More", "Sort", "Back" }, words);
        var pills = marks.Where(mark => mark.Kind == PadMarkKind.Frame && mark.Radius > 0).Select(mark => mark.Box).ToArray();
        Assert.AreEqual(PadPicture.PromptLine.Right, pills[^1].Right, .01);
        Assert.IsTrue(pills.All(pill => pill.Y == PadPicture.PromptLine.Y) && pills.Zip(pills.Skip(1)).All(pair => pair.First.Right < pair.Second.X));
        CollectionAssert.AreEqual(new[] { "A", "X", "B" }, marks.Where(mark => mark.Kind == PadMarkKind.Sign).Select(mark => mark.Text).ToArray());
    }

    [TestMethod]
    public void A_held_button_fills_its_prompt()
    {
        var stack = Open(List("bag", covers: true));
        new PadDriver(stack).Wait(0).Down(A).Wait(.2);
        var fill = Draw(stack).Single(mark => mark.Kind == PadMarkKind.Fill && mark.Colour == PadPicture.OffDark);
        var pill = Draw(stack).First(mark => mark.Kind == PadMarkKind.Frame && mark.Radius > 0);
        Assert.IsTrue(fill.Box.X == pill.Box.X && fill.Box.Width < pill.Box.Width * .6);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void A_row_names_its_own_time_and_a_button_let_go_early_empties_its_prompt(bool tapOfAnotherRow)
    {
        var held = PadLayer.Row("use", "Use", A, "destroy", "Destroy") with { HeldAfter = 1.5 };
        var page = new TestPage(tapOfAnotherRow ? new("bag", held, PadLayer.Row("look", "Look", A)) : new("bag", held), Entry("a", 100));
        if (tapOfAnotherRow) page.Cannot.Add("use");
        var driver = new PadDriver(Open(page)).Wait(0).Down(A).Wait(.75);
        Assert.AreEqual(.5, driver.Stack.Prompts(GlyphFamily.Xbox)[0].Held, .02);
        driver.Up(A).Wait(0);
        Assert.AreEqual(0d, driver.Stack.Prompts(GlyphFamily.Xbox)[0].Held);
        CollectionAssert.AreEqual(new[] { tapOfAnotherRow ? "look a" : "use a" }, page.Done);
        driver.Hold(A, 1.4);
        Assert.IsFalse(page.Done.Contains("destroy a"));
        driver.Hold(A, 1.6);
        Assert.AreEqual("destroy a", page.Done[^1]);
    }

    [TestMethod]
    [DataRow(1920, 1080, 1, 0, 0)]
    [DataRow(1280, 800, 2 / 3d, 0, 40)]
    [DataRow(1280, 720, 2 / 3d, 0, 0)]
    [DataRow(3840, 2160, 2, 0, 0)]
    [DataRow(2560, 1080, 1, 320, 0)]
    public void The_layers_go_with_the_size_of_the_view(double width, double height, double scale, double x, double y)
    {
        var place = PadPicture.Place(width, height);
        Assert.AreEqual(scale, place.Scale, 1e-9);
        Assert.AreEqual(x, place.X, 1e-9);
        Assert.AreEqual(y, place.Y, 1e-9);
    }

    [TestMethod]
    public void Every_text_and_border_has_the_contrast_of_the_rules()
    {
        foreach (var (ink, ground) in new[] { (PadPicture.Light, PadPicture.Page), (PadPicture.Light, PadPicture.Plate), (PadPicture.Dim, PadPicture.Page), (PadPicture.Off, PadPicture.Page), (PadPicture.Dark, PadPicture.Light), (PadPicture.OffDark, PadPicture.Light), (PadPicture.Light, PadPicture.OffDark),
            (PadPicture.Blue, PadPicture.Plate), (PadPicture.Green, PadPicture.Plate), (PadPicture.Red, PadPicture.Plate) })
            Assert.IsGreaterThanOrEqualTo(4.5, Contrast(ink, ground), $"{ink} on {ground}");
        Assert.IsGreaterThanOrEqualTo(3, Contrast(PadPicture.Border, PadPicture.Plate));
    }

    [TestMethod]
    public void A_long_sign_is_drawn_or_stands_in_a_wide_box()
    {
        var button = new PadElement("next", PadElementKind.Label, new(200, 200, 300, 48), "next", 24) { Button = RB };
        PadMark Sign(ControllerButtons of, GlyphFamily family) => Draw(Open(new TestPage(new("tag"), button with { Button = of })), family).First(mark => mark.Kind == PadMarkKind.Sign);
        Assert.AreEqual(40, Sign(A, GlyphFamily.Xbox).Box.Width);
        Assert.AreEqual("Cross", Sign(A, GlyphFamily.PlayStation).Text);
        Assert.AreEqual(40, Sign(A, GlyphFamily.PlayStation).Box.Width);
        Assert.IsGreaterThan(40, Sign(RB, GlyphFamily.Xbox).Box.Width);
        foreach (var family in new[] { GlyphFamily.Xbox, GlyphFamily.PlayStation, GlyphFamily.Nintendo, GlyphFamily.SteamDeck })
            foreach (var one in Enum.GetValues<ControllerButtons>().Where(one => ControllerGlyphs.Label(family, one).Length > 0))
                Assert.IsTrue(PadSigns.Of(ControllerGlyphs.Label(family, one)) != PadSign.Letters || ControllerGlyphs.Label(family, one).Length <= 6, $"{family} {one}");
    }
}
