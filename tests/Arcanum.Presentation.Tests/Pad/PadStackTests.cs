using Arcanum.Input;
using Arcanum.Presentation.Pad;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Input.ControllerButtons;

namespace Arcanum.Presentation.Tests.Pad;

/// <summary>The layers of the pad, played by the simulated pad: focus, repeat, prompts, the way back and the screens that are not built yet.</summary>
[TestClass]
public sealed class PadStackTests
{
    private static PadElement Entry(string id, double x, double y, string? list = null) => new(id, PadElementKind.Entry, new(x, y, 300, 60), id, 24, list);

    private static TestPage List(string id, params string[] entries) => new(
        new(id, PadLayer.Row("use", "Use", A, "more", "More"), PadLayer.Row("sort", "Sort", Y)),
        entries.Select((entry, i) => Entry(entry, 100, 100 + i * 70, "list")).ToArray());

    private static PadDriver Open(params TestPage[] pages)
    {
        var driver = new PadDriver(new PadStack(new PadPages(screen => new PadOriginalPage(screen), pages)));
        driver.Stack.Follow(pages[0].Layer.Id);
        return driver.Wait(0);
    }

    [TestMethod]
    public void A_list_goes_round_at_a_press_and_stops_when_the_direction_is_held()
    {
        var driver = Open(List("bag", "a", "b", "c"));
        Assert.AreEqual("a", driver.Stack.Focus);
        driver.Press(DpadUp);
        Assert.AreEqual("c", driver.Stack.Focus);
        driver.Press(DpadDown);
        Assert.AreEqual("a", driver.Stack.Focus);
        driver.Hold(DpadDown, 2);
        Assert.AreEqual("c", driver.Stack.Focus);
    }

    [TestMethod]
    public void A_grid_does_not_go_round_and_the_nearest_neighbour_or_the_named_one_takes_the_focus()
    {
        var page = new TestPage(new("grid") { FirstFocus = "1 1" }, [.. from y in Enumerable.Range(0, 2) from x in Enumerable.Range(0, 2) select Entry($"{x} {y}", 100 + x * 310, 100 + y * 70, "grid")]);
        var driver = Open(page);
        Assert.AreEqual("1 1", driver.Stack.Focus, "the layer's own first focus");
        driver.Press(DpadRight, DpadDown);
        Assert.AreEqual("1 1", driver.Stack.Focus);
        driver.Press(DpadLeft, DpadUp);
        Assert.AreEqual("0 0", driver.Stack.Focus);
        page.Shown[0] = page.Shown[0] with { Right = "1 1" };
        driver.Press(DpadRight);
        Assert.AreEqual("1 1", driver.Stack.Focus);
    }

    [TestMethod]
    [DataRow(.39, 1)]
    [DataRow(.41, 2)]
    [DataRow(.51, 3)]
    [DataRow(.81, 6)]
    public void A_held_direction_repeats_after_400_ms_every_100_ms(double seconds, int steps)
    {
        var entries = Enumerable.Range(0, 9).Select(i => i.ToString()).ToArray();
        Assert.AreEqual(entries[steps], Open(List("bag", entries)).Hold(DpadDown, seconds).Stack.Focus, "the D-pad");
        Assert.AreEqual(entries[steps], Open(List("bag", entries)).Stick(0, 1).Wait(seconds).Stick(0, 0).Stack.Focus, "the left stick");
    }

    [TestMethod]
    public void A_trembling_or_slanting_stick_makes_one_step()
    {
        var driver = Open(List("bag", "a", "b", "c", "d"));
        foreach (var (x, y) in new[] { (0, .6), (0, .4), (0, .56), (.6, .55), (.5, .56), (0, .1) }) driver.Stick(x, y);
        Assert.AreEqual("b", driver.Stack.Focus);
        driver.Stick(double.NaN, 1);
        Assert.AreEqual("b", driver.Stack.Focus);
    }

    [TestMethod]
    [DataRow("b", "c", "a c d")]
    [DataRow("d", "c", "a b c")]
    [DataRow("b", "d", "a d")]
    [DataRow("b", "other", "")]
    public void The_focus_of_an_element_that_goes_is_taken_by_the_next_of_its_list(string focused, string heir, string left)
    {
        var page = List("bag", "a", "b", "c", "d"); page.Shown.Add(Entry("other", 900, 100));
        var driver = Open(page);
        driver.Stack.SetFocus(focused); driver.Wait(0);
        Assert.AreEqual(focused, driver.Stack.Focus);
        page.Shown.RemoveAll(element => element.List is not null && !left.Split(' ').Contains(element.Id)); driver.Wait(0);
        Assert.AreEqual(heir, driver.Stack.Focus);
        page.Shown.Clear(); driver.Wait(0);
        Assert.IsNull(driver.Stack.Focus, "nothing is there to take it");
        page.Shown.Add(Entry("new", 100, 100)); driver.Wait(0);
        Assert.AreEqual("new", driver.Stack.Focus);
    }

    [TestMethod]
    public void A_layer_opens_with_the_focus_where_it_was_left()
    {
        var driver = Open(List("bag", "a", "b", "c"), List("log", "x", "y"));
        driver.Press(DpadDown, DpadDown); driver.Stack.Follow("log"); driver.Press(DpadDown);
        Assert.AreEqual("y", driver.Stack.Focus);
        driver.Stack.Follow("bag"); driver.Wait(0);
        Assert.AreEqual("c", driver.Stack.Focus);
    }

    [TestMethod]
    public void What_was_pressed_before_a_layer_opened_does_nothing_in_it()
    {
        var (bag, box) = (List("bag", "a", "b"), List("box", "yes", "no"));
        var driver = Open(bag); bag.OnDo = _ => driver.Stack.Open(box);
        driver.Down(A).Down(DpadDown).Stick(0, 1).Down(Y).Wait(1).Up(A).Wait(1);
        Assert.AreEqual("box", driver.Top);
        Assert.AreEqual("yes", driver.Stack.Focus, "a direction from before moves nothing");
        Assert.IsEmpty(box.Done, "neither the held button nor the one let go acts");
        driver.Up(Y).Up(DpadDown).Stick(0, 0).Wait(0).Press(DpadDown, A);
        CollectionAssert.AreEqual(new[] { "use no" }, box.Done);
    }

    [TestMethod]
    public void Another_device_in_hand_drops_the_presses_and_keeps_layers_and_focus()
    {
        var bag = List("bag", "a", "b"); var driver = Open(bag); driver.Stack.Open(List("box", "yes", "no"));
        driver.Press(DpadDown).Down(A).Down(DpadUp); driver.Stack.SetFocus("no"); driver.Stack.Changed(); driver.Wait(1).Up(A).Up(DpadUp);
        Assert.AreEqual("box no", driver.Top + " " + driver.Stack.Focus);
        Assert.IsEmpty(((TestPage)driver.Stack.Top).Done);
    }

    [TestMethod]
    public void B_goes_one_layer_back_and_a_page_may_go_back_by_itself()
    {
        var (bag, menu, box) = (List("bag", "a"), List("menu", "m"), List("box", "yes")); var closed = 0; var asked = false;
        bag.OnBack = () => { closed++; return true; };
        box.OnBack = () => !asked && (asked = true);
        var driver = Open(bag); driver.Stack.Open(menu); driver.Stack.Open(box); driver.Stack.Open(box);
        Assert.HasCount(3, driver.Stack.Layers);
        driver.Hold(B, 1);
        Assert.AreEqual("box", driver.Top, "the box asked first");
        driver.Hold(B, 1);
        Assert.AreEqual("menu", driver.Top, "one press takes one layer");
        driver.Press(B);
        Assert.AreEqual("bag 0", driver.Top + " " + closed);
        driver.Press(B);
        Assert.AreEqual("bag 1", driver.Top + " " + closed, "the page closes its window; the stack follows the game");
        driver.Stack.Open(menu); driver.Stack.Follow(PadLayer.World);
        Assert.AreEqual(PadLayer.World, driver.Top, "another screen takes the pad's layers away");
        driver.Press(B);
        Assert.HasCount(1, driver.Stack.Layers);
    }

    [TestMethod]
    public void The_prompts_are_the_rows_that_act_and_the_held_action_is_one_of_them()
    {
        var bag = new TestPage(new("bag", PadLayer.Row("take", "Take", A), PadLayer.Row("use", "Use", A, "more", "More"), PadLayer.Row("slots", "Slots", PromptTrigger.Left, hold: true),
            PadLayer.Row("sort", "Sort", Y)), Entry("a", 100, 100));
        var driver = Open(bag);
        Assert.AreEqual("A Take, Y Sort, B Back, LT Slots", driver.Prompts);
        bag.Cannot.UnionWith(["take", "sort"]);
        Assert.AreEqual("A Use, B Back, LT Slots", driver.Prompts, "a row that cannot act is neither shown nor pressed");
        driver.Press(Y, A).Hold(A, .5);
        CollectionAssert.AreEqual(new[] { "use a", "more a" }, bag.Done);
        driver.Down(A).Wait(.225);
        Assert.AreEqual(new PadPrompt("use", "Cross", "Use", "More", .5), driver.Stack.Prompts(GlyphFamily.PlayStation)[0] with { Held = Math.Round(driver.Stack.Prompts(GlyphFamily.PlayStation)[0].Held, 1) });
        driver.Up(A); bag.Done.Clear(); bag.Cannot.Add("more");
        driver.Down(A);
        CollectionAssert.AreEqual(new[] { "use a" }, bag.Done, "without its held action the row acts at the press");
        driver.Up(A).Triggers(1, 0);
        Assert.IsTrue(driver.Stack.Active("slots") && driver.Stack.Prompts(GlyphFamily.Xbox)[^1].Lasts);
        driver.Triggers(0, 0);
        Assert.IsFalse(driver.Stack.Active("slots"));
    }

    [TestMethod]
    public void A_row_that_can_only_be_held_does_nothing_at_a_tap_and_leaves_its_button_to_the_next_row()
    {
        var (use, sort) = (PadLayer.Row("use", "Use", A, "more", "More"), PadLayer.Row("sort", "Sort", A));
        foreach (var holds in new[] { PadHoldMode.Hold, PadHoldMode.Toggle })
        {
            var hold = holds == PadHoldMode.Hold;
            var page = new TestPage(new("bag", use), Entry("a", 100, 100)); page.Cannot.Add("use");
            var driver = new PadDriver(new PadStack(new PadPages(screen => new PadOriginalPage(screen), page)), holds); driver.Stack.Follow("bag");
            Assert.AreEqual(hold ? "Hold A More, B Back" : "B Back", string.Join(", ", driver.Stack.Prompts(GlyphFamily.Xbox, holds).Select(prompt => prompt.Line)));
            driver.Wait(0).Press(A).Hold(A, .5);
            CollectionAssert.AreEqual(hold ? new[] { "more a" } : [], page.Done, holds.ToString());

            page = new TestPage(new("bag", use, sort), Entry("a", 100, 100)); page.Cannot.Add("use");
            driver = new PadDriver(new PadStack(new PadPages(screen => new PadOriginalPage(screen), page)), holds); driver.Stack.Follow("bag");
            driver.Wait(0).Press(A).Hold(A, .5);
            CollectionAssert.AreEqual(hold ? new[] { "sort a", "more a" } : ["sort a", "sort a"], page.Done, holds.ToString());
        }
    }

    [TestMethod]
    public void A_press_that_closed_a_window_of_the_original_does_not_act_on_the_screen_behind_it()
    {
        var left = 0; var stack = new PadStack(PadOriginalPage.Pages(() => true, () => left++));
        var (choice, b, none) = (PadPages.Of(InterfaceMode.SkillTarget), new PadFrame(B), default(PadFrame));
        void Play(string screen, params PadFrame[] changes) => stack.Play(screen, changes, changes.Length > 0 ? changes[^1] : none, PadHoldMode.Hold, .016);
        Play(choice); Play(PadPages.OutsidePanel);
        Play(choice, b); // the menu took the press at its event and is gone
        Assert.AreEqual(0, left);
        stack.Play(choice, [], b, PadHoldMode.Hold, .016); Play(choice, none);
        Assert.AreEqual(0, left, "nor while the button stays down");
        Play(choice, b, none);
        Assert.AreEqual(1, left, "a press shorter than a frame counts");
    }

    [TestMethod]
    public void A_press_in_a_long_frame_is_not_older_than_the_frame()
    {
        var page = List("bag", "a"); var stack = new PadStack(new PadPages(screen => new PadOriginalPage(screen), page)); var a = new PadFrame(A);
        stack.Play("bag", [], default, PadHoldMode.Hold, 0); stack.Play("bag", [], default, PadHoldMode.Hold, 0);
        stack.Play("bag", [a], a, PadHoldMode.Hold, .25); stack.Play("bag", [], a, PadHoldMode.Hold, .25);
        Assert.IsEmpty(page.Done, "held for 0.25 s");
        stack.Play("bag", [], a, PadHoldMode.Hold, .25);
        CollectionAssert.AreEqual(new[] { "more a" }, page.Done);
    }

    [TestMethod]
    public void A_row_on_the_D_pad_keeps_its_direction_from_the_focus()
    {
        var page = new TestPage(new("hud", PadLayer.Row("list", "List", DpadUp)), Entry("a", 100, 100, "l"), Entry("b", 100, 170, "l"));
        var driver = Open(page).Press(DpadDown, DpadUp);
        Assert.AreEqual("b", driver.Stack.Focus);
        CollectionAssert.AreEqual(new[] { "list b" }, page.Done);
    }

    [TestMethod]
    public void A_layer_that_stops_the_world_says_so_from_below_too()
    {
        var driver = Open(List("bag", "a"));
        Assert.IsFalse(driver.Stack.StopsWorld);
        driver.Stack.Open(new TestPage(new("menu") { StopsWorld = true })); driver.Stack.Open(List("box", "yes"));
        Assert.IsTrue(driver.Stack.StopsWorld);
        driver.Press(B, B);
        Assert.IsFalse(driver.Stack.StopsWorld);
    }

    [TestMethod]
    [DataRow(InterfaceMode.Game, "")]
    [DataRow(InterfaceMode.SpellTarget, "leaves the choice")]
    [DataRow(InterfaceMode.SkillTarget, "leaves the choice")]
    [DataRow(InterfaceMode.Dialog, "original, while it lets out")]
    [DataRow(InterfaceMode.Barter, "original")]
    [DataRow(InterfaceMode.WorldMap, "original")]
    [DataRow(InterfaceMode.Sleep, "original")]
    [DataRow(InterfaceMode.Logbook, "original")]
    [DataRow(InterfaceMode.Inventory, "original")]
    [DataRow(InterfaceMode.Character, "original")]
    [DataRow(InterfaceMode.Loot, "original")]
    [DataRow(InterfaceMode.Steal, "original")]
    [DataRow(InterfaceMode.QuantityPicker, "original")]
    [DataRow(InterfaceMode.Schematic, "original")]
    [DataRow(InterfaceMode.Book, "original")]
    [DataRow(InterfaceMode.ItemTarget, "leaves the choice")]
    [DataRow(InterfaceMode.FollowerOrder, "leaves the choice")]
    [DataRow(InterfaceMode.InventoryKind5, "original")]
    [DataRow(InterfaceMode.InventoryKind6, "original")]
    public void Every_mode_without_a_page_shows_the_original_and_B_leads_back(InterfaceMode mode, string back)
    {
        var (left, lets) = (0, true);
        var driver = new PadDriver(new PadStack(PadOriginalPage.Pages(() => lets, () => left++)));
        driver.Stack.Follow(PadPages.Of(mode)); driver.Wait(0);
        Assert.IsTrue(driver.Stack.LeavesInputToOriginal, "the original's picture takes the presses");
        Assert.AreEqual(mode == InterfaceMode.Game ? "" : "B Back", driver.Prompts);
        driver.Press(B, A, X, Y);
        Assert.AreEqual(back == "leaves the choice" ? 1 : 0, left, "only a choice of a target needs the pad's own way back");
        lets = false;
        Assert.AreEqual(back is "original, while it lets out" or "" ? "" : "B Back", driver.Prompts);
    }

    [TestMethod]
    public void Every_mode_the_game_can_show_is_in_the_test_above()
    {
        var named = typeof(PadStackTests).GetMethod(nameof(Every_mode_without_a_page_shows_the_original_and_B_leads_back))!
            .GetCustomAttributes(typeof(DataRowAttribute), false).Cast<DataRowAttribute>().Select(row => (InterfaceMode)row.Data![0]!).ToArray();
        // Mode 12 has no code in the original and the viewer never opens the matchmaker (17).
        CollectionAssert.AreEquivalent(Enum.GetValues<InterfaceMode>().Except([InterfaceMode.Unused, InterfaceMode.Matchmaker]).ToArray(), named);
    }

    [TestMethod]
    public void All_layers_keep_the_sizes_and_the_way_back()
    {
        var pages = PadOriginalPage.Pages(() => true, () => { });
        foreach (var mode in Enum.GetValues<InterfaceMode>()) _ = pages[PadPages.Of(mode)];
        _ = pages[PadPages.OutsidePanel];
        Assert.IsEmpty(pages.All.SelectMany(PadLayerCheck.Faults).ToArray());
        Assert.IsEmpty(PadLayerCheck.Faults(List("bag", "a", "b", "c")));
    }

    [TestMethod]
    public void The_check_names_each_fault()
    {
        void Fault(string expected, PadLayer layer, params PadElement[] elements) => StringAssert.Contains(string.Join("; ", PadLayerCheck.Faults(new TestPage(layer, elements))), expected);
        Fault("text of 20, at least 22", new("bag"), Entry("a", 100, 100) with { TextSize = 20 });
        Fault("text of 23, at least 24", new("bag"), new PadElement("a", PadElementKind.Reading, new(100, 100, 300, 60), "a", 23));
        Fault("300 x 40, at least 48", new("bag"), Entry("a", 100, 100) with { Box = new(100, 100, 300, 40) });
        Fault("over the edge", new("bag"), Entry("a", 20, 100));
        Fault("two elements 'a'", new("bag"), Entry("a", 100, 100), Entry("a", 100, 200));
        Fault("'b' is never reached", new("bag"), Entry("a", 100, 100) with { Down = "c" }, Entry("b", 105, 103), Entry("c", 100, 300) with { Up = "a" });
        Fault("6 prompts, at most 5", new("bag", PadLayer.Row("1", "1", A), PadLayer.Row("2", "2", X), PadLayer.Row("3", "3", Y), PadLayer.Row("4", "4", LB), PadLayer.Row("5", "5", RB)));
        Fault("B does not lead back", new("bag", PadLayer.Row(PadLayer.Back, "Back", X)));
    }

    [TestMethod]
    public void A_layer_or_a_registry_with_a_fault_is_refused()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new PadLayer("bag", PadLayer.Row("a", "A", A), PadLayer.Row("a", "B", Y)));
        Assert.ThrowsExactly<ArgumentException>(() => new PadLayer("bag", PadLayer.Row("a", "A", None)));
        Assert.ThrowsExactly<ArgumentException>(() => new PadPages(screen => new PadOriginalPage(screen), List("bag", "a"), List("bag", "b")));
    }
}
