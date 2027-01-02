using Arcanum.Input;
using Arcanum.Presentation.Hud;
using Arcanum.Presentation.Pad;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Input.ControllerButtons;

namespace Arcanum.Presentation.Tests.Pad;

/// <summary>The common list and the quantity box, played by the simulated pad.</summary>
[TestClass]
public sealed class PadListTests
{
    private static double Measure(string text, double size, bool heavy) => text.Length * size * (heavy ? .55 : .5);

    // A page of one list with 5 rows in sight, and a text beside it that takes the focus.
    private sealed class ListPage : IPadPage
    {
        private readonly PadList _list;
        public PadStack Stack = null!;
        public List<PadListRow> Rows { get; } = [];
        public ListPage() => _list = new("things", new(96, 200, 600, 5 * 68 - 8), "Nothing of this kind", () => Stack.Held("list"));
        public PadLayer Layer { get; } = new("list") { CoversWorld = true };
        public string? Chosen => _list.Chosen;
        public IReadOnlyList<PadElement> Elements() => [.. _list.Elements(Rows), new("beside", PadElementKind.Entry, new(900, 200, 300, 60), "beside", 24)];
        public bool Can(string action, string? focus) => true;
        public void Do(string action, string? focus) { }
        public string[] InSight => [.. Elements().Where(element => element is { List: "things", Hidden: false }).Select(element => element.Id)];
    }

    private static (ListPage Page, PadDriver Pad) Open(int rows)
    {
        var page = new ListPage();
        page.Rows.AddRange(Enumerable.Range(0, rows).Select(i => new PadListRow("row " + i, "Thing " + i)));
        page.Stack = new PadStack(new PadPages(screen => new PadOriginalPage(screen)));
        page.Stack.Open(page);
        return (page, new PadDriver(page.Stack).Wait(.05));
    }

    [TestMethod]
    public void It_scrolls_with_the_focus_and_no_further_than_needed()
    {
        var (page, pad) = Open(12);
        for (var i = 1; i < 12; i++)
        {
            pad.Press(DpadDown);
            Assert.AreEqual("row " + i, page.Stack.Focus);
            Assert.AreEqual("row " + Math.Max(4, i), page.InSight[^1]);
            Assert.HasCount(5, page.InSight);
        }
        for (var i = 10; i >= 0; i--)
        {
            pad.Press(DpadUp);
            Assert.AreEqual("row " + i, page.Stack.Focus);
            Assert.AreEqual("row " + Math.Min(7, i), page.InSight[0]);
        }
        Assert.IsEmpty(PadLayerCheck.Faults(page));
    }

    [TestMethod]
    public void Rows_of_other_heights_and_moved_in_scroll_whole_and_the_bar_tells_where()
    {
        var (page, pad) = Open(0);
        page.Rows.AddRange(Enumerable.Range(0, 14).Select(i => new PadListRow("row " + i, "Thing " + i) { Height = i % 4 == 0 ? 72 : i % 4 == 1 ? 110 : null, Indent = i % 4 == 0 ? 0 : 28 }));
        pad.Wait(.05);
        for (var way = 0; way < 2; way++) for (var i = 0; i < 14; i++)
        {
            pad.Press(way == 0 ? DpadDown : DpadUp);
            var elements = page.Elements().Where(element => element.List == "things").ToArray();
            var (seen, bar) = (elements.Where(element => !element.Hidden).ToArray(), page.Elements().Single(element => element.Kind == PadElementKind.Scroll));
            Assert.Contains(page.Stack.Focus!, page.InSight);
            Assert.AreEqual((200d, true), (seen[0].Box.Y, seen[^1].Box.Bottom <= 200 + 5 * 68 - 8));
            foreach (var (above, below) in elements.Zip(elements.Skip(1))) Assert.AreEqual(8, below.Box.Y - above.Box.Bottom, .001);
            Assert.IsTrue(elements.All(element => element.Box.Right == 696), "they end level");
            Assert.IsTrue(bar.Thumb.Y >= bar.Box.Y - .001 && bar.Thumb.Bottom <= bar.Box.Bottom + .001);
            if (elements[^1].Hidden == false) Assert.AreEqual(bar.Box.Bottom, bar.Thumb.Bottom, .001, "at its end");
        }
        Assert.IsEmpty(PadLayerCheck.Faults(page));
    }

    [TestMethod]
    public void It_goes_round_by_a_press_and_stops_at_the_end_while_the_direction_is_held()
    {
        var (page, pad) = Open(12);
        pad.Press(DpadUp);
        Assert.AreEqual(("row 11", "row 7"), (page.Stack.Focus, page.InSight[0]));
        pad.Press(DpadDown);
        Assert.AreEqual(("row 0", "row 0"), (page.Stack.Focus, page.InSight[0]));
        pad.Hold(DpadDown, 5);
        Assert.AreEqual("row 11", page.Stack.Focus);
    }

    [TestMethod]
    public void An_empty_list_says_so_and_still_has_the_focus()
    {
        var (page, pad) = Open(0);
        pad.Press(DpadDown);
        var (nothing, marks) = (page.Elements()[0], PadPicture.Draw(page.Stack, GlyphFamily.Xbox, PadHoldMode.Hold, Measure));
        Assert.AreEqual(("things nothing", true), (page.Stack.Focus, nothing.Grey));
        Assert.IsTrue(marks.Any(mark => mark.Text == "Nothing of this kind"));
        page.Rows.Add(new("row 0", "Thing"));
        pad.Wait(.1);
        Assert.AreEqual("row 0", page.Stack.Focus);
    }

    [TestMethod]
    public void A_row_that_goes_hands_the_focus_to_the_next_and_the_last_one_to_the_one_before()
    {
        var (page, pad) = Open(12);
        for (var i = 0; i < 6; i++) pad.Press(DpadDown);
        page.Rows.RemoveAt(6); pad.Wait(.1);
        Assert.AreEqual("row 7", page.Stack.Focus);
        page.Rows.RemoveRange(6, 5); pad.Wait(.1);
        Assert.AreEqual("row 5", page.Stack.Focus);
        Assert.Contains("row 5", page.InSight);
    }

    [TestMethod]
    public void The_chosen_row_stays_marked_and_in_sight_while_the_focus_is_beside_the_list()
    {
        var (page, pad) = Open(12);
        for (var i = 0; i < 7; i++) pad.Press(DpadDown);
        page.Stack.SetFocus("beside"); pad.Wait(.1);
        Assert.AreEqual(("beside", "row 7"), (page.Stack.Focus, page.Chosen));
        Assert.AreEqual("row 7", page.Elements().Single(element => element.Marked).Id);
        Assert.Contains("row 7", page.InSight);
    }

    [TestMethod]
    public void Only_rows_in_sight_are_drawn_and_a_bar_tells_how_far_the_list_is()
    {
        var (page, pad) = Open(12);
        pad.Press(DpadUp);
        var marks = PadPicture.Draw(page.Stack, GlyphFamily.Xbox, PadHoldMode.Hold, Measure);
        Assert.AreEqual("Thing 7,Thing 8,Thing 9,Thing 10,Thing 11", string.Join(",", marks.Where(mark => mark.Kind == PadMarkKind.Text && mark.Text.StartsWith("Thing", StringComparison.Ordinal)).Select(mark => mark.Text).Order(Comparer<string>.Create((a, b) => a.Length != b.Length ? a.Length - b.Length : string.CompareOrdinal(a, b)))));
        var bar = page.Elements().Single(element => element.Kind == PadElementKind.Scroll);
        Assert.AreEqual(bar.Box.Bottom, bar.Thumb.Bottom, .01);
        Assert.AreEqual(page.Elements().First(element => element.List == "things").Box.Right + 12, bar.Box.X, "clear of the frame of the focus");
        Assert.IsTrue(Open(5).Page.Elements().All(element => element.Kind != PadElementKind.Scroll), "a list that is wholly in sight has none");
    }

    [TestMethod]
    public void The_picture_of_a_thing_stands_before_its_name_and_all_names_begin_at_one_place()
    {
        var (page, _) = Open(0);
        page.Rows.AddRange([new("a", "Axe") { Picture = "oid:axe" }, new("b", "Coat") { Picture = "" }, new("c", "Oil") { Picture = "oid:oil" }]);
        var marks = PadPicture.Draw(page.Stack, GlyphFamily.Xbox, PadHoldMode.Hold, Measure);
        var pictures = marks.Where(mark => mark.Kind == PadMarkKind.Picture).ToArray();
        CollectionAssert.AreEquivalent(new[] { "oid:axe", "oid:oil" }, pictures.Select(mark => mark.Text).ToArray());
        Assert.HasCount(1, pictures.Select(mark => (mark.Box.X, mark.Box.Width, mark.Box.Height)).Distinct());
        var names = marks.Where(mark => mark.Text is "Axe" or "Coat" or "Oil").ToArray();
        Assert.HasCount(1, names.Select(mark => mark.Box.X).Distinct());
        Assert.IsTrue(names[0].Box.X >= pictures[0].Box.Right);
    }

    [TestMethod]
    public void A_coloured_and_struck_row_is_dark_in_focus_and_its_line_goes_through_the_text()
    {
        var (page, pad) = Open(0);
        page.Rows.AddRange([new("a", "First") { Ink = PadPicture.Green, Struck = true }, new("b", "Second") { Ink = PadPicture.Red, Detail = "botched" }]);
        pad.Wait(.05);
        var marks = PadPicture.Draw(page.Stack, GlyphFamily.Xbox, PadHoldMode.Hold, Measure);
        PadMark Text(string text) => marks.Single(mark => mark.Kind == PadMarkKind.Text && mark.Text == text);
        Assert.AreEqual((PadPicture.Dark, PadPicture.Red, PadPicture.Red), (Text("First").Colour, Text("Second").Colour, Text("botched").Colour));
        var (first, second) = (Text("First").Box, Text("Second").Box);
        bool Through(PadBox text) => marks.Any(mark => mark.Kind == PadMarkKind.Fill && mark.Box.Height == 2 && mark.Box.X == text.X && mark.Box.Width == text.Width && mark.Box.Y > text.Y && mark.Box.Y < text.Bottom);
        Assert.IsTrue(Through(first) && !Through(second));
    }

    [TestMethod]
    public void What_the_pad_tells_stands_beside_the_prompts_and_never_over_them()
    {
        foreach (var text in new[] { "Rest: not here", string.Join(' ', Enumerable.Repeat("a long reason", 30)) })
        {
            var stack = new PadStack(new PadPages(screen => new PadOriginalPage(screen))) { Notice = () => text };
            stack.Open(new TestPage(new("page", PadLayer.Row("use", "Use", A), PadLayer.Row("sort", "Sort the whole of it", X), PadLayer.Row("sell", "Sell everything", Y)) { CoversWorld = true }, new PadElement("a", PadElementKind.Entry, new(100, 300, 400, 60), "a", 24)));
            var marks = PadPicture.Draw(stack, GlyphFamily.Xbox, PadHoldMode.Hold, Measure);
            var prompts = marks.Where(mark => mark.Kind == PadMarkKind.Sign).Min(mark => mark.Box.X);
            var told = marks.Where(mark => mark.Kind == PadMarkKind.Text && mark.Box.X < prompts && mark.Box.Y > 900).ToArray();
            Assert.IsTrue(told.Length is 1 or 2 && told.All(mark => mark.Box.Right < prompts && mark.Box.Bottom < PadPicture.PromptLine.Bottom && mark.Size >= 22), $"{told.Length} lines");
            // In the world the HUD stands at the left end of the line.
            stack.LineFrom = 640;
            var behind = PadPicture.Draw(stack, GlyphFamily.Xbox, PadHoldMode.Hold, Measure).Where(mark => mark.Kind == PadMarkKind.Text && mark.Box.X < prompts && mark.Box.Y > 900).ToArray();
            Assert.IsTrue(behind.Length is 1 or 2 && behind.All(mark => mark.Box.X >= 640 && mark.Box.Right < prompts), "behind what the HUD has there");
            Assert.IsTrue(marks.Where(mark => mark.Kind == PadMarkKind.Fill && mark.Box.Bottom == PadPicture.PromptLine.Bottom).All(mark => mark.Box.Y >= PadPicture.NoticeTop(PadLook.Usual) - .01), "and no higher than the plate in the world leaves free");
        }
    }

    private sealed class Pile : IPadAmountPort
    {
        public QuantityBar? Count = QuantityBar.Open(57);
        public string Done = "";
        public bool Locked { get; set; }
        public PadAmount? Amount => Count is { } count ? new("Arrows", count) : null;
        public void Press(QuantityAction action) => Count = Count!.Value.Apply(action);
        public void Accept() { Done = "took " + Count!.Value.Count; Count = null; }
        public void Cancel() { Done = "cancelled"; Count = null; }
    }

    private static (Pile Pile, PadAmountPage Page, PadDriver Pad, PadStack Stack) Ask()
    {
        var pile = new Pile();
        var (page, stack) = (new PadAmountPage(pile), new PadStack(new PadPages(screen => new PadOriginalPage(screen))));
        stack.Follow(PadPages.Of(World.InterfaceMode.Inventory), page);
        return (pile, page, new PadDriver(stack).Wait(.05), stack);
    }

    internal static IEnumerable<Func<PadScene>> Scenes()
    {
        yield return () => { var (pile, page, pad, stack) = Ask(); return new("quantity", pad.Wait(.5), () => pile.Done + pile.Count?.Count, () => stack.Follow(PadPages.Of(World.InterfaceMode.Inventory), page.Asked ? page : null)); };
    }

    [TestMethod]
    public void The_quantity_box_counts_by_one_and_by_ten_from_none_to_the_pile()
    {
        var (pile, page, pad, stack) = Ask();
        Assert.IsEmpty(PadLayerCheck.Faults(page));
        int Now() => pile.Count!.Value.Count;
        foreach (var (button, count) in new[] { (DpadLeft, 0), (DpadDown, 0), (DpadRight, 1), (DpadUp, 11), (DpadUp, 21), (DpadLeft, 20), (DpadDown, 10), (DpadDown, 0), (Y, 57), (DpadRight, 57), (DpadUp, 57), (DpadDown, 47), (DpadLeft, 46) })
        {
            pad.Press(button);
            Assert.AreEqual(count, Now(), $"after {button}");
        }
        pad.Hold(DpadUp, 3);
        Assert.AreEqual(57, Now(), "a held direction goes on");
        Assert.AreEqual("A Accept, B Cancel", string.Join(", ", pad.Prompts.Split(", ")), "All does nothing at the whole pile");
        Assert.IsTrue(stack.StopsWorld);
        pad.Press(A);
        Assert.AreEqual("took 57", pile.Done);
        Assert.IsFalse(page.Asked);
    }

    [TestMethod]
    public void In_the_turn_of_another_the_box_takes_no_press()
    {
        var (pile, _, pad, _) = Ask();
        pad.Press(DpadUp);
        pile.Locked = true;
        pad.Press(DpadUp, DpadLeft, Y, A, B);
        Assert.AreEqual((10, ""), (pile.Count?.Count, pile.Done));
        Assert.AreEqual("", pad.Prompts);
        pile.Locked = false;
        pad.Press(A);
        Assert.AreEqual("took 10", pile.Done);
    }

    [TestMethod]
    public void B_takes_nothing_of_the_pile()
    {
        var (pile, _, pad, _) = Ask();
        pad.Press(DpadUp, B);
        Assert.AreEqual("cancelled", pile.Done);
    }
}
