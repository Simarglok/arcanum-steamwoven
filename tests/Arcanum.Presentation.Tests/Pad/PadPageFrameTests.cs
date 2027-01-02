using Arcanum.Input;
using Arcanum.Presentation.Pad;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Input.ControllerButtons;

namespace Arcanum.Presentation.Tests.Pad;

/// <summary>The frame of the pages over a game that opens one window at a time: every page from every page, refusals, a window a script opens, another device in hand.</summary>
[TestClass]
public sealed class PadPageFrameTests
{
    /// <summary>A game of one window at a time. It writes down what it was asked.</summary>
    internal sealed class Game : IPadPagesPort
    {
        public string Window = PadLayer.World;
        public bool Pane;
        public Dictionary<PadTab, string> Refuses { get; } = [];
        public HashSet<PadTab> Waits { get; } = [];
        public List<string> Asked { get; } = [];
        public double Seconds { get; set; }
        public string? Refusal { get; set; }
        public bool SpellsShown => Pane;

        public (PadOpening Opening, string Why) Open(PadTab tab)
        {
            Assert.AreEqual(PadLayer.World, Window, "no window is open when another one is asked for");
            Asked.Add("open " + tab);
            if (Refuses.TryGetValue(tab, out var why)) return (PadOpening.Refused, why);
            if (Waits.Contains(tab)) return (PadOpening.Waits, "");
            if (tab == PadTab.Spells) Pane = true; else Window = PadPageFrame.ScreenOf(tab);
            return (PadOpening.Opened, "");
        }

        public void Close(PadTab tab)
        {
            Asked.Add("close " + tab);
            if (tab == PadTab.Spells) Pane = false; else if (Window == PadPageFrame.ScreenOf(tab)) Window = PadLayer.World;
        }

        public double Measure(string text, double size, bool heavy) => text.Length * size * (heavy ? .55 : .5) * TestLook.Now.Text;
        public PadLook Look => TestLook.Now;
    }

    [TestMethod]
    public void A_finger_on_a_tab_opens_that_page_alone_and_a_refusal_keeps_the_open_one()
    {
        var game = new Game { Window = PadPageFrame.ScreenOf(PadTab.Inventory) };
        var frame = new PadPageFrame(game);
        frame.Screen(game.Window);
        string Tab(PadTab tab) => frame.Tabs(PadTab.Inventory).First(element => element.Text == tab.ToString()).Tap!.Action!;
        Assert.IsTrue(frame.Do(Tab(PadTab.Map)));
        CollectionAssert.AreEqual(new[] { "close Inventory", "open Map" }, game.Asked, "no page between is opened");
        frame.Screen(game.Window);
        game.Asked.Clear();
        game.Refuses[PadTab.Rest] = "Not here";
        frame.Do(Tab(PadTab.Rest));
        CollectionAssert.AreEqual(new[] { "close Map", "open Rest", "open Map" }, game.Asked);
        Assert.AreEqual("Rest: Not here", frame.Notice);
        game.Asked.Clear();
        frame.Do(Tab(PadTab.Map));
        Assert.IsEmpty(game.Asked, "the open one");
        game.Refusal = "Another has the turn";
        frame.Do(Tab(PadTab.Fate));
        Assert.IsEmpty(game.Asked);
        Assert.AreEqual("Another has the turn", frame.Notice);
    }

    [TestMethod]
    public void Six_tabs_stand_in_the_upper_row_and_the_spells_and_the_schematics_under_that_of_the_character()
    {
        var frame = new PadPageFrame(new Game());
        PadElement[] Names(PadTab tab) => [.. frame.Tabs(tab).Where(element => element.Text.Length > 0)];
        var usual = Names(PadTab.Inventory);
        Assert.AreEqual("Inventory,Character,Logbook,Map,Rest,Fate", string.Join(",", usual.Select(name => name.Text)));
        foreach (var tab in Enum.GetValues<PadTab>())
        {
            var names = Names(tab);
            Assert.AreEqual(tab.ToString(), names.Single(name => name.Marked).Text);
            CollectionAssert.AreEqual(usual.Select(name => name.Box).ToArray(), names.Select(name => name.Box).ToArray(), "no tab moves");
        }
        Assert.AreEqual("Character", usual.Single(name => name.Tap == Names(PadTab.Schematics)[1].Tap).Text, "a finger on the tab of the spells leads to the character");
    }

    // The owner's words of 2027-01-01 (#6629): a thin upright line between the tabs in both rows, a little shorter than they are, none beside the chosen one and none at the signs.
    [TestMethod]
    public void A_line_parts_two_names_at_every_size_of_the_text_in_a_row_of_any_length()
    {
        string[] words = ["Rumors and notes", "Quests", "Reputations", "Keys", "A", "Kills and injuries", "Background", "Messages", "Of a name that is long"];
        foreach (var look in from size in new[] { 1, 1.25, 1.5 } from television in new[] { false, true } select new PadLook(size, television)) TestLook.With(look, () =>
        {
            for (var count = 1; count <= words.Length; count++) for (var open = 0; open < count; open++) foreach (var second in new[] { false, true })
            {
                var frame = new PadPageFrame(new Game());
                var page = new TestPage(new("page") { CoversWorld = true }, second ? [.. frame.Elements(PadTab.Map, words[..count], open)] : [.. frame.Names([.. words[..count].Select((word, i) => (word, i % 3 == 2))], open)]);
                var stack = new PadStack(new PadPages(screen => new PadOriginalPage(screen))) { Type = () => new(look, PadTextSizeTests.Measure, GlyphFamily.Xbox) };
                stack.Open(page);
                foreach (var row in stack.Elements(page).GroupBy(element => element.Strip))
                {
                    PadElement[] names = [.. row.Where(element => element.Text.Length > 0).OrderBy(element => element.Box.X)], lines = [.. row.Where(element => element.Role == PadPageFrame.Divider).OrderBy(element => element.Box.X)];
                    var what = $"{look}, {count} names, {row.Key} {open}";
                    var wanted = names.Zip(names.Skip(1)).Where(pair => !pair.First.Marked && !pair.Second.Marked).ToArray();
                    Assert.HasCount(wanted.Length, lines, what);
                    Assert.AreEqual(names.Length, names.Count(name => !name.Marked) + 1, what);
                    foreach (var ((left, right), line) in wanted.Zip(lines))
                    {
                        Assert.AreEqual((left.Box.Right + right.Box.X) / 2, line.Box.CentreX, .01, what + ": in the middle of the gap");
                        Assert.AreEqual((left.Box.Y + 12, left.Box.Bottom - 12), (line.Box.Y, line.Box.Bottom), what + ": 12 shorter above and below");
                        Assert.IsTrue(line.Tap is null && !line.TakesFocus, what + ": it takes neither the focus nor a finger");
                    }
                }
            }
        });
    }

    [TestMethod]
    public void A_finger_on_a_name_is_as_many_presses_as_it_is_away_without_those_that_do_not_open()
    {
        var frame = new PadPageFrame(new Game());
        var names = frame.Names([("a", false), ("b", true), ("c", false), ("d", false)], 0).Where(element => element.Text.Length > 0).ToArray();
        CollectionAssert.AreEqual(new PadTap?[] { null, null, new(Button: RB, Times: 1), new(Button: RB, Times: 2) }, names.Select(name => name.Tap).ToArray());
        names = [.. frame.Names([("a", false), ("b", true), ("c", false), ("d", false)], 3).Where(element => element.Text.Length > 0)];
        CollectionAssert.AreEqual(new PadTap?[] { new(Button: LB, Times: 2), null, new(Button: LB, Times: 1), null }, names.Select(name => name.Tap).ToArray());
    }

    // The client's part: before and after each step of the pad the layers follow the screen of the game.
    private sealed class Play
    {
        private readonly PadDriver _pad;
        public Game Game { get; } = new();
        public PadPageFrame Frame { get; }
        public PadStack Stack { get; }

        public Play(params PadTab[] built)
        {
            Frame = new(Game);
            Stack = new(PadOriginalPage.Pages(() => { }, Frame, built.Select(tab => new TestPage(PadPageFrame.Layer(tab, parts: false), new PadElement("a", PadElementKind.Entry, new(100, 300, 400, 60), "a", 24)) { OnDo = action => Frame.Do(action), OnBack = () => { Frame.Leave(); return true; } })))
            {
                OpenPages = Frame.Open, Notice = () => Frame.Notice,
            };
            _pad = new PadDriver(Stack).Wait(.05); // the pad at rest first, as in the client
        }

        public string Screen => Frame.Screen(Game.Window);
        public void Rest() => _pad.Wait(.05);
        public void Follow() => Stack.Follow(Screen);
        public void Press(ControllerButtons button) { Follow(); _pad.Press(button); Follow(); _pad.Wait(.02); }
        public void GoTo(PadTab tab)
        {
            if (Page is null) Press(View);
            for (var i = 0; i < Tabs.Length && Page != tab; i++) Press(RB);
            Assert.AreEqual(tab, Page);
        }
        public PadTab? Page => PadPageFrame.TabOf(Stack.Top.Layer.Id);
    }

    private static readonly PadTab[] Tabs = Enum.GetValues<PadTab>();

    [TestMethod]
    public void The_tabs_stand_in_the_order_of_the_prototype_and_each_has_a_screen()
    {
        Assert.AreEqual("Inventory, Character, Spells, Schematics, Logbook, Map, Rest, Fate", string.Join(", ", Tabs));
        foreach (var tab in Tabs) Assert.AreEqual(tab, PadPageFrame.TabOf(PadPageFrame.ScreenOf(tab)));
        Assert.AreEqual(Tabs.Length, Tabs.Select(PadPageFrame.ScreenOf).Distinct().Count());
        foreach (var other in new[] { PadLayer.World, PadPages.Menu, PadPages.Saves, PadPages.OutsidePanel, PadPages.Of(InterfaceMode.Loot), PadPages.Of(InterfaceMode.Dialog) }) Assert.IsNull(PadPageFrame.TabOf(other));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Every_page_is_reached_from_every_page_both_ways(bool built)
    {
        foreach (var from in Tabs)
            foreach (var to in Tabs)
                foreach (var (button, step) in new[] { (RB, 1), (LB, 7) })
                {
                    var play = new Play(built ? Tabs : []);
                    play.GoTo(from);
                    for (var at = (int)from; at != (int)to; at = (at + step) % Tabs.Length) play.Press(button);
                    Assert.AreEqual(to, play.Page, $"{from} to {to} by {button}");
                    Assert.AreEqual(to != PadTab.Spells, play.Game.Window == PadPageFrame.ScreenOf(to), "the window of the page is the only one open");
                    Assert.AreEqual(to == PadTab.Spells, play.Game.Pane);
                }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void View_leaves_a_page_and_opens_the_last_one_again(bool built)
    {
        foreach (var tab in Tabs)
        {
            var play = new Play(built ? Tabs : []);
            play.GoTo(tab);
            play.Press(View);
            Assert.AreEqual((PadLayer.World, PadLayer.World, false), (play.Stack.Top.Layer.Id, play.Game.Window, play.Game.Pane), $"{tab} was left");
            play.Press(View);
            Assert.AreEqual(tab, play.Page);
        }
    }

    [TestMethod]
    public void B_leaves_a_page_of_the_pad_and_what_does_not_hear_it_itself()
    {
        foreach (var (tab, built) in Tabs.Select(tab => (tab, true)).Concat([(PadTab.Spells, false), (PadTab.Fate, false)]))
        {
            var play = new Play(built ? Tabs : []);
            play.GoTo(tab);
            Assert.AreEqual(!built, play.Stack.TakesBack);
            play.Press(B);
            Assert.AreEqual((PadLayer.World, false), (play.Stack.Top.Layer.Id, play.Game.Pane), $"{tab}");
        }
    }

    [TestMethod]
    public void A_window_of_the_original_hears_B_itself()
    {
        var play = new Play();
        play.Press(View);
        Assert.IsTrue(play.Stack.LeavesInputToOriginal && !play.Stack.TakesBack);
        play.Press(B);
        CollectionAssert.AreEqual(new[] { "open Inventory" }, play.Game.Asked, "the frame leaves it to the window");
    }

    [TestMethod]
    public void A_page_that_refuses_says_why_and_the_frame_goes_on()
    {
        var play = new Play(Tabs);
        play.Game.Refuses[PadTab.Character] = "the sheet is wet";
        play.Game.Refuses[PadTab.Spells] = "";
        play.Press(View); play.Press(RB);
        Assert.AreEqual(PadTab.Schematics, play.Page);
        Assert.AreEqual("Character: the sheet is wet · Spells: cannot be opened now", play.Stack.Notice!());
        play.Press(LB);
        Assert.AreEqual(PadTab.Inventory, play.Page, "and past them the other way");
        play.Game.Seconds += 10;
        Assert.IsNull(play.Stack.Notice!(), "what it said goes after some seconds");
    }

    [TestMethod]
    public void When_the_last_page_refuses_the_next_one_opens_and_when_all_others_do_the_page_stays()
    {
        var play = new Play(Tabs);
        play.Press(View); play.Press(View);
        play.Game.Refuses[PadTab.Inventory] = "no";
        play.Press(View);
        Assert.AreEqual(PadTab.Character, play.Page);
        foreach (var tab in Tabs) if (tab != PadTab.Character) play.Game.Refuses[tab] = "no";
        play.Press(RB);
        Assert.AreEqual(PadTab.Character, play.Page);
        play.Press(View);
        play.Game.Refuses[PadTab.Character] = "no";
        play.Press(View);
        Assert.AreEqual(PadLayer.World, play.Stack.Top.Layer.Id);
        Assert.IsNotNull(play.Stack.Notice!());
    }

    [TestMethod]
    public void In_the_turn_of_another_the_page_stays_and_none_opens()
    {
        foreach (var tab in Tabs)
        {
            var play = new Play(Tabs);
            play.GoTo(tab);
            play.Game.Refusal = "not now";
            var asked = play.Game.Asked.Count;
            play.Press(RB); play.Press(LB);
            Assert.AreEqual((tab, asked, "not now"), (play.Page!.Value, play.Game.Asked.Count, play.Stack.Notice!()), "nothing was closed");
            play.Press(View);
            Assert.AreEqual(PadLayer.World, play.Stack.Top.Layer.Id, "it can still be left");
            play.Press(View);
            Assert.AreEqual(PadLayer.World, play.Stack.Top.Layer.Id);
        }
    }

    [TestMethod]
    public void A_page_the_game_opens_by_itself_in_a_moment_is_not_passed_over()
    {
        var play = new Play(Tabs);
        play.Game.Waits.Add(PadTab.Map);
        play.Press(View);
        for (var i = 0; i < 5; i++) play.Press(RB);
        Assert.AreEqual(PadLayer.World, play.Stack.Top.Layer.Id);
        Assert.AreEqual("open Map", play.Game.Asked[^1]);
        Assert.IsNull(play.Stack.Notice!());
        play.Game.Window = PadPageFrame.ScreenOf(PadTab.Map); play.Follow();
        Assert.AreEqual(PadTab.Map, play.Page);
    }

    [TestMethod]
    public void A_window_a_script_opens_takes_the_place_of_the_page_and_the_world_comes_after_it()
    {
        foreach (var tab in Tabs)
        {
            var play = new Play(Tabs);
            play.GoTo(tab);
            play.Game.Window = PadPages.Of(InterfaceMode.Dialog); play.Follow();
            Assert.AreEqual(PadPages.Of(InterfaceMode.Dialog), play.Stack.Top.Layer.Id);
            var asked = play.Game.Asked.Count;
            play.Press(RB); play.Press(View);
            Assert.HasCount(asked, play.Game.Asked, "the buttons of the frame are not those of the other window");
            play.Game.Window = PadLayer.World; play.Follow();
            Assert.AreEqual(PadLayer.World, play.Stack.Top.Layer.Id, $"{tab}: also when the pane of spells is still there");
        }
    }

    [TestMethod]
    public void A_page_a_key_opened_is_the_last_one_too_and_the_pane_of_spells_alone_is_no_page()
    {
        var play = new Play(Tabs);
        play.Game.Window = PadPageFrame.ScreenOf(PadTab.Rest); play.Follow();
        play.Game.Window = PadLayer.World; play.Follow();
        Assert.AreEqual(PadTab.Rest, play.Frame.Last);
        play.Game.Pane = true; play.Follow();
        Assert.AreEqual(PadLayer.World, play.Stack.Top.Layer.Id, "who opened the pane with the mouse walks on with it");
    }

    [TestMethod]
    public void The_menu_over_a_page_leads_back_to_it()
    {
        var play = new Play(Tabs);
        play.Press(View); play.Press(RB); play.Press(RB);
        Assert.AreEqual(PadTab.Spells, play.Page);
        play.Game.Window = PadPages.Menu; play.Follow();
        play.Game.Window = PadLayer.World; play.Follow();
        Assert.AreEqual(PadTab.Spells, play.Page);
    }

    [TestMethod]
    public void Another_device_in_hand_leaves_the_page_and_its_focus()
    {
        var play = new Play(Tabs);
        play.Press(View); play.Press(RB);
        play.Stack.Changed(); play.Follow(); play.Rest();
        Assert.AreEqual((PadTab.Character, "a"), (play.Page, play.Stack.Focus));
        play.Press(RB);
        Assert.AreEqual(PadTab.Spells, play.Page);
    }

    [TestMethod]
    public void The_signs_of_the_frame_stand_at_the_tabs_and_no_prompt_repeats_them()
    {
        var play = new Play(Tabs);
        play.Press(View);
        Assert.AreEqual("Back", string.Join(",", play.Stack.Prompts(GlyphFamily.Xbox).Select(prompt => prompt.Text)));
        var strip = play.Frame.Elements(PadTab.Map, ["Land", "Town"], 1);
        Assert.AreEqual("LB,RB", string.Join(",", strip.Where(element => element.Button != None).Select(element => element.Button)));
        Assert.AreEqual("Left,Right", string.Join(",", strip.Where(element => element.Trigger != PromptTrigger.None).Select(element => element.Trigger)));
        Assert.AreEqual("Map,Town", string.Join(",", strip.Where(element => element.Marked).Select(element => element.Text)));
        Assert.IsTrue(strip.All(element => !element.TakesFocus && element.Box.X >= 96 && element.Box.Right <= 1824.01 && (element.Box.Height >= 48 || element.Role == PadPageFrame.Divider)));
        var original = new Play();
        original.Press(View);
        Assert.AreEqual("Back,Previous page,Next page,Close", string.Join(",", original.Stack.Prompts(GlyphFamily.Xbox).Select(prompt => prompt.Text)), "the original's window has no tabs, so there the prompts name them");
    }

    [TestMethod]
    public void Each_part_keeps_its_focus()
    {
        string? held = "a3"; var set = new List<string>();
        var parts = new PadParts(() => held, set.Add);
        Assert.AreEqual(1, parts.Turn(0, 1, 3));
        Assert.IsEmpty(set);
        held = "b1";
        Assert.AreEqual(0, parts.Turn(1, -1, 3));
        Assert.AreEqual("a3", set[^1]);
        Assert.AreEqual(2, parts.Turn(0, -1, 3), "round at the end");
        held = "c0";
        Assert.AreEqual(1, parts.Turn(2, -1, 3));
        Assert.AreEqual("b1", set[^1]);
    }
}
