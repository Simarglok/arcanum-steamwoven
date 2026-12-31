using Arcanum.Input;
using Arcanum.Presentation.Pad;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Input.ControllerButtons;

namespace Arcanum.Presentation.Tests.Pad;

/// <summary>A finger on the layers a test drives: it comes down, moves and is lifted, with the frames of the client between.</summary>
internal sealed class PadFinger(PadDriver pad, PadHoldMode holds = PadHoldMode.Hold, Func<IReadOnlyList<PadElement>>? beside = null)
{
    public PadTouch Touch { get; } = new(pad.Stack, (text, size, heavy) => text.Length * size * (heavy ? .55 : .5), beside);
    public List<(double X, double Y)> Clicks { get; } = [];
    /// <summary>What the client does after each frame.</summary>
    public Action Follow { get; init; } = () => { };

    public PadFinger Down(double x, double y, int finger = 0) { Touch.Down(finger, x, y, GlyphFamily.Xbox, holds, pad.Seconds); return Frames(1); }
    public PadFinger Move(double x, double y, int finger = 0) { Touch.Move(finger, x, y); return Frames(1); }
    public PadFinger Up(double x, double y, int finger = 0, bool cancelled = false) { Touch.Up(finger, x, y, cancelled); return Frames(3); }
    public PadFinger Tap(double x, double y) => Down(x, y).Up(x, y);
    public PadFinger Tap(string element) { var box = Box(element); return Tap(box.CentreX, box.CentreY); }
    public PadBox Box(string element) => pad.Stack.Top.Elements().First(shown => shown.Id == element).Box;
    public PadBox Prompt(string row) => PadPicture.Pills(pad.Stack.Prompts(GlyphFamily.Xbox, holds), (text, size, heavy) => text.Length * size * (heavy ? .55 : .5)).First(pill => pill.Prompt.Id == row).Box;

    public PadFinger Frames(int count)
    {
        for (var i = 0; i < count; i++) { pad.Wait(1d / 60); Follow(); Touch.Play(GlyphFamily.Xbox, holds, pad.Seconds, (x, y) => Clicks.Add((x, y))); Follow(); }
        return this;
    }
}

/// <summary>A finger on the pad's interface: on every page it does what the focus and A or the button of a sign do, and nothing before it is lifted.</summary>
[TestClass]
public sealed class PadTouchTests
{
    private static PadElement Entry(string id, double x, double y, double width = 300, double height = 72) => new(id, PadElementKind.Entry, new(x, y, width, height), id, 24);
    private static PadElement Label(string id, double x, double y, double width, double height) => new(id, PadElementKind.Label, new(x, y, width, height), id, 24);

    private static (TestPage Page, PadDriver Pad, PadFinger Finger) Open(params PadElement[] elements)
    {
        var page = new TestPage(new("page", PadLayer.Row("use", "Use", A, "more", "More"), PadLayer.Row("sort", "Sort", Y), PadLayer.Row("side", "Side", PromptTrigger.Left)), elements);
        var stack = new PadStack(new PadPages(screen => new PadOriginalPage(screen), page));
        stack.Follow("page");
        var pad = new PadDriver(stack).Wait(.05);
        return (page, pad, new(pad));
    }

    private static string Play(Func<PadScene> open, string? place, Action<PadDriver, PadFinger> act)
    {
        var scene = open();
        var finger = new PadFinger(scene.Pad) { Follow = scene.Follow };
        if (place is not null) scene.Pad.Stack.SetFocus(place);
        scene.Pad.Wait(.02); scene.Follow();
        act(scene.Pad, finger);
        finger.Frames(30);
        return PadTwiceTests.Seen(scene);
    }

    [TestMethod]
    public void A_finger_on_a_show_goes_on_as_A_does_and_once()
    {
        foreach (var (id, leave) in new[] { (PadPages.Movie, (string?)null), (PadPages.Slides, "Leave") })
        {
            var (runs, done) = (true, new List<bool>());
            var stack = new PadStack(new PadPages(screen => new PadOriginalPage(screen), new PadShowPage(id, "Next", leave, () => runs, done.Add)));
            stack.Follow(id);
            var finger = new PadFinger(new PadDriver(stack).Wait(.05));
            finger.Tap(960, 400);
            CollectionAssert.AreEqual(new[] { false }, done, id);
            finger.Tap(960, 400);
            Assert.AreEqual(1, done.Count, "the second touch of a double tap ends no second part");
            finger.Frames(60); var next = finger.Prompt(PadShowPage.Next);
            finger.Tap(next.CentreX, next.CentreY);
            CollectionAssert.AreEqual(new[] { false, false }, done, "the prompt is A");
            runs = false;
            finger.Frames(60).Tap(960, 400);
            Assert.AreEqual((2, 0), (done.Count, finger.Clicks.Count), "between two parts a finger does nothing");
        }
    }

    [TestMethod]
    public void On_every_page_a_finger_on_an_element_is_the_focus_and_A()
    {
        var (wrong, acted) = (new List<string>(), 0);
        foreach (var open in PadTwiceTests.Scenes())
        {
            var first = open();
            if (PadTouch.OnOriginal(first.Pad.Stack.Top)) continue;
            foreach (var element in first.Pad.Stack.Top.Elements().Where(element => element is { TakesFocus: true, Hidden: false }).ToArray())
            {
                var none = Play(open, element.Id, (_, _) => { });
                var pressed = Play(open, element.Id, (pad, _) => pad.Press(A));
                var touched = Play(open, null, (_, finger) => finger.Tap(element.Box.CentreX, element.Box.CentreY));
                if (none != pressed) acted++;
                if (pressed != touched) wrong.Add($"{first.Name}, {element.Id}:\n  {Cut(pressed)}\n  {Cut(touched)}");
            }
        }
        Assert.AreEqual("", string.Join("\n", wrong.Take(12)), $"{wrong.Count} wrong");
        Assert.IsGreaterThan(100, acted, "the presses did something");
    }

    [TestMethod]
    public void On_every_page_a_finger_on_a_prompt_is_its_button()
    {
        var (wrong, acted) = (new List<string>(), 0);
        foreach (var open in PadTwiceTests.Scenes())
        {
            var first = open();
            var stack = first.Pad.Stack;
            if (stack.Top.Layer.OriginalWindow) continue;
            foreach (var prompt in stack.Prompts(GlyphFamily.Xbox).ToArray())
            {
                var row = stack.Top.Layer.Rows.Entries.First(row => row.Id == prompt.Id);
                var (left, right) = (row.Trigger == PromptTrigger.Left ? 1 : 0, row.Trigger == PromptTrigger.Right ? 1 : 0);
                var none = Play(open, null, (_, _) => { });
                var pressed = Play(open, null, (pad, _) =>
                {
                    // Where only the held action acts, the finger need not hold, unless the row says so.
                    if (row.Trigger != PromptTrigger.None) pad.Triggers(left, right).Wait(.02).Triggers(0, 0).Wait(.02);
                    else if (prompt.Text.Length == 0) pad.Hold(row.Button, row.HeldAfter + .05); else pad.Press(row.Button);
                });
                var touched = Play(open, null, (_, finger) => { var box = finger.Prompt(prompt.Id); finger.Down(box.X + 10, box.CentreY).Frames(row.FingerHolds ? (int)(row.HeldAfter * 60) + 3 : 0).Up(box.X + 10, box.CentreY); });
                if (none != pressed) acted++;
                if (pressed != touched) wrong.Add($"{first.Name}, {prompt.Line}:\n  {Cut(pressed)}\n  {Cut(touched)}");
            }
        }
        Assert.AreEqual("", string.Join("\n", wrong.Take(12)), $"{wrong.Count} wrong");
        Assert.IsGreaterThan(60, acted, "the presses did something");
    }

    [TestMethod]
    public void On_every_page_a_finger_on_a_tab_is_taken_where_LB_is()
    {
        var (dead, tabs) = (new List<string>(), 0);
        foreach (var open in PadTwiceTests.Scenes())
        {
            var scene = open();
            var top = scene.Pad.Stack.Top;
            if (top.Layer.OriginalWindow) continue;
            foreach (var element in top.Elements().Where(element => element is { Hidden: false, Tap.Action: { } action } && action.StartsWith("tab ", StringComparison.Ordinal)))
            {
                tabs++;
                if (top.Can(element.Tap!.Action!, element.Id) != top.Can(PadPageFrame.Before, null)) dead.Add($"{scene.Name}, {element.Id}");
            }
        }
        Assert.AreEqual("", string.Join("\n", dead));
        Assert.IsGreaterThan(20, tabs);
    }

    [TestMethod]
    public void Two_quick_fingers_on_the_sign_of_B_lead_back_once()
    {
        var (page, pad, finger) = Open(Entry("a", 100, 100));
        var backs = 0;
        page.OnBack = () => ++backs > 0;
        var sign = finger.Prompt(PadLayer.Back);
        finger.Tap(sign.CentreX, sign.CentreY).Tap(sign.CentreX, sign.CentreY);
        Assert.AreEqual(1, backs, "many layers have it in the same place");
        pad.Wait(.3);
        finger.Tap(sign.CentreX, sign.CentreY);
        Assert.AreEqual(2, backs);
    }

    [TestMethod]
    public void On_every_page_what_has_a_tap_of_its_own_leads_where_the_pad_leads()
    {
        var (wrong, kinds) = (new List<string>(), new HashSet<string>());
        foreach (var open in PadTwiceTests.Scenes())
        {
            var first = open();
            if (first.Pad.Stack.Top.Layer.OriginalWindow) continue;
            var elements = first.Pad.Stack.Top.Elements().ToArray();
            foreach (var element in elements.Where(element => element is { Hidden: false, Tap: { Action: null } }))
            {
                var tap = element.Tap!;
                if (tap.Element is { } row && !elements.Any(shown => shown.Id == row && shown.TakesFocus)) { wrong.Add($"{first.Name}, {element.Id}: no element {row}"); continue; }
                // Another mark may lie over the middle of this one.
                if (elements.Last(shown => shown.Tap is not null && Inside(shown.Box, element.Box.CentreX, element.Box.CentreY)) != element) continue;
                var pressed = Play(open, tap.Element, (pad, _) =>
                {
                    if (tap.Element is not null) { pad.Press(A); return; }
                    for (var i = 0; i < tap.Times; i++)
                        if (tap.Trigger == PromptTrigger.None) pad.Press(tap.Button);
                        else pad.Triggers(tap.Trigger == PromptTrigger.Left ? 1 : 0, tap.Trigger == PromptTrigger.Right ? 1 : 0).Wait(.02).Triggers(0, 0).Wait(.02);
                });
                var touched = Play(open, null, (_, finger) => finger.Tap(element.Box.CentreX, element.Box.CentreY));
                kinds.Add($"{first.Pad.Stack.Top.GetType().Name} {element.Id.Split(' ')[0]}");
                // The filters between change what has the focus in the end, which the finger does not see.
                if (tap.Times > 1 && element.Id.StartsWith("part ", StringComparison.Ordinal)) (pressed, touched) = (WithoutFocus(pressed), WithoutFocus(touched));
                if (pressed != touched) wrong.Add($"{first.Name}, {element.Id}:\n  {Cut(pressed)}\n  {Cut(touched)}");
            }
        }
        Assert.AreEqual("", string.Join("\n", wrong.Take(12)), $"{wrong.Count} wrong");
        foreach (var kind in new[] { "PadLandMapPage name", "PadLandMapPage number", "PadTownMapPage name", "PadExchangePage their", "PadExchangePage my", "PadBagPage part", "PadSlotsPage slot", "PadCompanionsPage who", "PadWorldPage name" })
            Assert.IsTrue(kinds.Contains(kind) || kind.Contains("their", StringComparison.Ordinal) && kinds.Contains(kind.Replace("their", "my", StringComparison.Ordinal)), $"{kind} is among them: {string.Join(", ", kinds)}");

        static string WithoutFocus(string seen) => string.Join('|', seen.Split('|').Where((_, i) => i != 1))[..200];
        static bool Inside(PadBox box, double x, double y) => x >= box.X && x < box.Right && y >= box.Y && y < box.Bottom;
    }

    private static string Cut(string seen) => seen.Length > 260 ? seen[..260] : seen;

    [TestMethod]
    public void Nothing_acts_when_the_finger_comes_down_and_sliding_off_takes_it_back()
    {
        var (page, _, finger) = Open(Entry("a", 100, 100), Entry("b", 100, 200));
        finger.Down(150, 130).Frames(60);
        Assert.IsEmpty(page.Done);
        finger.Move(380, 160).Up(380, 160);
        CollectionAssert.AreEqual(new[] { "use a" }, page.Done, "inside the element it may move");
        finger.Down(150, 130).Move(150, 230).Up(150, 230);
        finger.Down(150, 130).Move(150, 230).Move(150, 130).Up(150, 130);
        finger.Down(150, 130).Up(150, 230);
        finger.Down(150, 130).Up(150, 130, cancelled: true);
        Assert.HasCount(1, page.Done, "slid to another element, slid off and back, lifted elsewhere, taken away by the system");
        var pill = finger.Prompt("sort");
        finger.Down(pill.CentreX, pill.CentreY).Move(pill.CentreX, pill.Y - 60).Up(pill.CentreX, pill.Y - 60);
        Assert.HasCount(1, page.Done);
        finger.Tap(pill.CentreX, pill.CentreY);
        CollectionAssert.AreEqual(new[] { "use a", "sort a" }, page.Done);
    }

    [TestMethod]
    public void Two_fingers_mean_nothing_and_the_next_one_alone_counts_again()
    {
        var (page, _, finger) = Open(Entry("a", 100, 100), Entry("b", 100, 200));
        finger.Down(150, 130).Down(150, 230, 1).Up(150, 230, 1).Up(150, 130);
        Assert.IsEmpty(page.Done);
        finger.Tap("b");
        CollectionAssert.AreEqual(new[] { "use b" }, page.Done);
    }

    [TestMethod]
    public void What_is_drawn_small_is_taken_as_48_and_the_nearer_one_wins()
    {
        var (page, _, finger) = Open(Label("panel", 60, 60, 600, 300), Label("dot", 200, 200, 18, 18) with { Tap = new(Action: "dot") }, Label("spot", 240, 200, 18, 18) with { Tap = new(Action: "spot") });
        finger.Tap(209 - 23, 209 + 23);
        CollectionAssert.AreEqual(new[] { "dot dot" }, page.Done);
        finger.Tap(209 - 26, 209);
        Assert.HasCount(1, page.Done, "beyond that it is the panel, which does nothing");
        finger.Tap(222, 209); finger.Tap(236, 209);
        CollectionAssert.AreEqual(new[] { "dot dot", "dot dot", "spot spot" }, page.Done);
    }

    [TestMethod]
    public void Two_quick_fingers_on_two_things_both_count_and_two_on_one_are_one()
    {
        var (page, pad, finger) = Open(Entry("a", 100, 100), Entry("b", 100, 200));
        finger.Tap("a").Tap("b");
        CollectionAssert.AreEqual(new[] { "use a", "use b" }, page.Done);
        Assert.IsLessThan(.25, pad.Seconds - .05, "sooner than a second A would count");
        finger.Tap("b");
        Assert.HasCount(2, page.Done, "the second of one place is the end of a double tap");
        pad.Wait(.3);
        finger.Tap("b");
        Assert.HasCount(3, page.Done);
        finger.Tap(finger.Prompt("sort").CentreX, finger.Prompt("sort").CentreY).Tap(finger.Prompt("sort").CentreX, finger.Prompt("sort").CentreY);
        Assert.HasCount(5, page.Done, "Y knows no wait, for a finger neither");
    }

    [TestMethod]
    public void A_layer_that_came_under_the_finger_or_a_word_that_changed_is_not_pressed()
    {
        var (page, pad, finger) = Open(Entry("a", 100, 100));
        var over = new TestPage(new("over", PadLayer.Row("answer", "Answer", A)), Entry("yes", 100, 100));
        finger.Down(150, 130);
        pad.Stack.Open(over);
        finger.Up(150, 130);
        Assert.IsEmpty(over.Done); Assert.IsEmpty(page.Done);
        pad.Stack.Close("over");
        finger.Down(150, 130);
        page.Shown[0] = page.Shown[0] with { Text = "another" };
        finger.Up(150, 130);
        Assert.IsEmpty(page.Done);
    }

    [TestMethod]
    public void A_sign_on_the_page_is_its_button_and_the_HUD_beside_it_counts_too()
    {
        var (page, pad, _) = Open(Entry("a", 100, 100), Label("sign", 500, 100, 68, 56) with { Button = Y }, Label("left", 600, 100, 68, 56) with { Trigger = PromptTrigger.Left });
        var finger = new PadFinger(pad, beside: () => [Label("life", 900, 900, 200, 48), Label("slot", 1200, 700, 200, 72) with { Tap = new(Button: Y) }]);
        finger.Tap("sign").Tap("left").Tap(1300, 730).Tap(1000, 920);
        CollectionAssert.AreEqual(new[] { "sort a", "side a", "sort a" }, page.Done);
    }

    [TestMethod]
    public void A_dpad_sign_moves_and_a_place_nothing_takes_is_the_page_s()
    {
        var (_, pad, finger) = Open(Entry("a", 100, 100), Entry("b", 100, 200), Label("down", 500, 100, 68, 56) with { Button = DpadDown });
        finger.Tap("down");
        Assert.AreEqual("b", pad.Stack.Focus);
        finger.Tap(1500, 600);
        Assert.AreEqual("b", pad.Stack.Focus);
        Assert.IsEmpty(finger.Clicks, "only the original's picture is clicked");
    }

    [TestMethod]
    public void In_the_world_a_thing_is_A_the_ground_a_walk_and_the_plate_of_the_target_its_button()
    {
        var (port, pad) = PadWorldPageTests.World();
        var finger = new PadFinger(pad);
        finger.Tap(300, 400);
        CollectionAssert.AreEqual(new[] { "walk 300,400" }, port.Done);
        port.Done.Clear();
        port.ThingsUpTo = 500;
        finger.Tap(310, 700);
        Assert.AreEqual("choose", port.Done[0]);
        Assert.AreEqual(2, port.Done.Count, "A on it: " + string.Join(", ", port.Done));
        var act = port.Done[1];
        pad.Wait(.5); port.Done.Clear();
        finger.Tap("name");
        CollectionAssert.AreEqual(new[] { act }, port.Done);
        pad.Wait(.5); port.Done.Clear();
        finger.Tap("word");
        CollectionAssert.AreEqual(new[] { act }, port.Done);
        pad.Wait(.5); port.Done.Clear();
        port.AttacksNoFoe = true;
        finger.Tap(310, 700);
        Assert.IsFalse(port.Done.Contains(act), "an attack on who is no foe is asked about first: " + string.Join(", ", port.Done));
    }

    [TestMethod]
    public void A_menu_with_the_original_s_picture_is_clicked_when_the_finger_is_lifted()
    {
        var page = new TestPage(new(PadPages.Menu, PadLayer.Row("choose", "Choose", A)));
        var stack = new PadStack(new PadPages(screen => new PadOriginalPage(screen), page));
        stack.Follow(PadPages.Menu);
        var finger = new PadFinger(new PadDriver(stack).Wait(.05));
        finger.Down(700, 300);
        Assert.IsEmpty(finger.Clicks);
        finger.Up(700, 300);
        CollectionAssert.AreEqual(new[] { (700d, 300d) }, finger.Clicks);
        finger.Tap(finger.Prompt("choose").CentreX, finger.Prompt("choose").CentreY);
        Assert.HasCount(1, finger.Clicks);
        CollectionAssert.AreEqual(new[] { "choose" }, page.Done);
    }

    [TestMethod]
    public void A_double_tap_over_a_change_of_menu_and_movie_acts_once()
    {
        var (screen, skipped) = (PadPages.Menu, 0);
        var stack = new PadStack(new PadPages(name => new PadOriginalPage(name), new TestPage(new(PadPages.Menu, PadLayer.Row("choose", "Choose", A))),
            new PadShowPage(PadPages.Movie, "Skip", null, () => screen == PadPages.Movie, _ => { skipped++; screen = PadPages.Menu; })));
        stack.Follow(screen);
        var pad = new PadDriver(stack).Wait(.05);
        PadFinger finger = null!;
        // A click on the line of the menu starts the movie.
        finger = new(pad) { Follow = () => { if (finger.Clicks.Count == 1 && skipped == 0) screen = PadPages.Movie; stack.Follow(screen); } };
        finger.Tap(700, 300).Tap(700, 300);
        Assert.AreEqual((1, 0, PadPages.Movie), (finger.Clicks.Count, skipped, stack.Top.Layer.Id), "the second tap does not skip what the first one began");
        finger.Frames(30).Tap(700, 300).Tap(700, 300);
        Assert.AreEqual((1, 1, PadPages.Menu), (finger.Clicks.Count, skipped, stack.Top.Layer.Id), "nor does it press the menu that came back");
        finger.Frames(30).Tap(700, 300).Tap(700, 300);
        Assert.AreEqual((3, 1), (finger.Clicks.Count, skipped), "on one page both count");
    }

    private sealed class TwoWindows : IPadPage
    {
        public object? Window { get; set; } = "first";
        public PadLayer Layer { get; } = new(PadPages.Menu, PadLayer.Row("choose", "Choose", A));
        public IReadOnlyList<PadElement> Elements() => [];
        public bool Can(string action, string? focus) => true;
        public void Do(string action, string? focus) { }
    }

    [TestMethod]
    public void A_double_tap_that_changes_the_window_of_the_menu_presses_nothing_in_the_next_one()
    {
        var page = new TwoWindows();
        var stack = new PadStack(new PadPages(name => new PadOriginalPage(name), page));
        stack.Follow(PadPages.Menu);
        PadFinger finger = null!;
        finger = new(new PadDriver(stack).Wait(.05)) { Follow = () => { if (finger.Clicks.Count > 0) page.Window = "second"; } };
        finger.Tap(700, 300).Tap(700, 300);
        Assert.HasCount(1, finger.Clicks);
        finger.Frames(30).Tap(700, 300).Tap(700, 300);
        Assert.HasCount(3, finger.Clicks, "in one window both count, as on the arrows of an option");
    }
}
