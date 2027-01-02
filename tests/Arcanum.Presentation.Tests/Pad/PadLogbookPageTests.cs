using Arcanum.Data.Content;
using Arcanum.Data.Characters;
using Arcanum.Data.Messages;
using Arcanum.Input;
using Arcanum.Presentation.Pad;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Input.ControllerButtons;

namespace Arcanum.Presentation.Tests.Pad;

/// <summary>The page of the logbook: its seven parts and the messages, by the simulated pad.</summary>
[TestClass]
public sealed class PadLogbookPageTests
{
    private const string Date = "March 4, 1885  2:07pm    ";

    private sealed class Book : IPadLogbookPort
    {
        public Dictionary<AreaLogbookTab, AreaLogbookEntry[]> Entries { get; } = new()
        {
            [AreaLogbookTab.Rumors] = [new(3, 1, Date, null, "The bridge is out.", AreaLogbookStyle.Plain), new(9, 2, Date, null, "A bear keeps the inn.", AreaLogbookStyle.Struck)],
            [AreaLogbookTab.Quests] = [Quest(1, "mentioned", AreaLogbookStyle.Plain), Quest(2, "accepted", AreaLogbookStyle.Active), Quest(3, "completed", AreaLogbookStyle.Completed), Quest(4, "botched", AreaLogbookStyle.Failed)],
            [AreaLogbookTab.BlessingsCurses] = [new(50, 1, Date, null, "Kind wind", AreaLogbookStyle.Blessing), new(50, 2, Date, null, "Cold hand", AreaLogbookStyle.Curse)],
            [AreaLogbookTab.KillsInjuries] = [new(0, 0, "", null, "Kills: 2", AreaLogbookStyle.Plain), new(7, 0, "", null, "", AreaLogbookStyle.Plain), new(8, 0, "", null, "Injuries", AreaLogbookStyle.Plain), new(40, 0, "", null, "Scarred by a goat", AreaLogbookStyle.Struck)],
            [AreaLogbookTab.Keys] = [new(5, 0, "", null, "Cellar key", AreaLogbookStyle.Plain), new(5, 0, "", null, "Cellar key", AreaLogbookStyle.Plain)],
        };
        public AreaMessageLog Log { get; } = new();
        public PadPageFrameTests.Game Game { get; } = new();
        public List<AreaLogbookTab> Chosen { get; } = [];
        private AreaLogbookView? _view;

        public Book() => View = Of(AreaLogbookTab.Rumors);
        public AreaLogbookView? View { get => Game.Window == PadPageFrame.ScreenOf(PadTab.Logbook) ? _view : null; set => _view = value; }
        public void Choose(AreaLogbookTab tab) { Chosen.Add(tab); View = Of(tab); }
        public IReadOnlyList<AreaMessageEntry> Messages => Log.History;
        public int MessagesKept => Log.Kept;
        public double Measure(string text, double size, bool heavy) => Game.Measure(text, size, heavy);
        public PadLook Look => TestLook.Now;
        public LogbookLook Kept { get; set; } = LogbookLook.Default;
        public void Keep(LogbookLook look) => Kept = look;
        public AreaLogbookView Of(AreaLogbookTab tab) => new(tab, Entries.GetValueOrDefault(tab) ?? [], false, null);
        private static AreaLogbookEntry Quest(int number, string state, AreaLogbookStyle style) => new(number, number, Date, state, $"Errand {number}", style);
    }

    private static (Book Book, PadLogbookPage Page, PadStack Stack, PadDriver Pad) Open()
    {
        var book = new Book();
        var frame = new PadPageFrame(book.Game);
        PadStack stack = null!;
        var id = PadPageFrame.ScreenOf(PadTab.Logbook);
        var page = new PadLogbookPage(book, frame, () => stack);
        stack = new(PadOriginalPage.Pages(() => { }, frame, page)) { OpenPages = frame.Open };
        book.Game.Window = id;
        stack.Follow(frame.Screen(id));
        return (book, page, stack, new PadDriver(stack).Wait(.05));
    }

    internal static IEnumerable<Func<PadScene>> Scenes()
    {
        foreach (var (name, button) in new[] { ("quests in groups", None), ("filter of the quests", X), ("quest in large letters", A) })
            yield return () => { var (book, _, _, pad) = Open(); Turn(pad, true); pad.Press(DpadDown); if (button != None) pad.Press(button); return new(name, pad.Wait(.5), () => string.Join(", ", book.Chosen) + book.Kept, () => { }); };
        yield return () => { var (book, _, _, pad) = Open(); return new("logbook", pad.Wait(.5), () => string.Join(", ", book.Chosen), () => { }); };
    }

    // All quests in one list in the order of the game, as before there were groups.
    private static void Plain(Book book) => book.Kept = book.Kept with { Grouped = false, Quests = LogbookOrder.Oldest, Rumors = LogbookOrder.Oldest };

    private static void Turn(PadDriver pad, bool right) => pad.Triggers(right ? 0 : 1, right ? 1 : 0).Wait(.05).Triggers(0, 0).Wait(.05);
    private static PadElement[] Rows(PadLogbookPage page) => [.. page.Elements().Where(element => element.List is not null)];
    private static PadElement The(PadLogbookPage page, string id) => page.Elements().Single(element => element.Id == id);

    [TestMethod]
    public void The_triggers_go_through_the_seven_parts_and_the_messages_and_round()
    {
        var (book, page, _, pad) = Open();
        var seen = new List<string>();
        for (var i = 0; i < 9; i++)
        {
            Assert.IsEmpty(PadLayerCheck.Faults(page));
            seen.Add(page.Elements().Last(element => element.Marked && element.Id.StartsWith("part", StringComparison.Ordinal)).Text);
            Turn(pad, right: true);
        }
        Assert.AreEqual("Rumors,Quests,Reputation,Blessings and curses,Kills and injuries,Background,Keys,Messages,Rumors", string.Join(",", seen));
        Turn(pad, right: false); Turn(pad, right: false);
        Assert.AreEqual("Messages", page.Elements().Last(element => element.Marked).Text);
        Assert.AreEqual(AreaLogbookTab.Rumors, book.Chosen[^1], "the messages leave the game's own part as it is");
    }

    [TestMethod]
    public void The_entries_keep_the_order_colour_and_line_of_the_logbook_and_a_word_stands_beside_each_colour()
    {
        var (book, page, _, pad) = Open();
        Plain(book);
        Assert.AreEqual("The bridge is out./, A bear keeps the inn./settled struck", Told(page));
        Turn(pad, true);
        Assert.AreEqual("Errand 1/mentioned, Errand 2/accepted blue, Errand 3/completed green struck, Errand 4/botched red struck", Told(page));
        Turn(pad, true);
        Assert.AreEqual("Nothing yet/", Told(page));
        Turn(pad, true);
        Assert.AreEqual("Kind wind/blessing blue, Cold hand/curse red", Told(page));
        Turn(pad, true);
        Assert.AreEqual("Kills: 2/, Injuries/, Scarred by a goat/healed struck", Told(page));

        static string Told(PadLogbookPage page) => string.Join(", ", Rows(page).Select(row =>
        {
            Assert.IsTrue(row.Ink is null || row.Detail.Length > 0, "a colour has its word");
            return $"{row.Text}/{row.Detail}{(row.Ink == PadPicture.Blue ? " blue" : row.Ink == PadPicture.Green ? " green" : row.Ink == PadPicture.Red ? " red" : "")}{(row.Struck ? " struck" : "")}";
        }));
    }

    [TestMethod]
    public void The_open_entry_stands_beside_the_list_and_follows_the_focus()
    {
        var (book, page, _, pad) = Open();
        Plain(book);
        Turn(pad, true); pad.Press(DpadDown, DpadDown);
        var (title, text) = (The(page, "open title"), The(page, "open text"));
        Assert.AreEqual(("March 4, 1885  2:07pm", "completed", "Errand 3"), (title.Text, title.Detail, text.Text));
        Assert.IsTrue(!text.Struck && text.Ink == PadPicture.Green, "it is struck through in the list, not where it is read");
    }

    private static string Listed(PadLogbookPage page) => string.Join("|", Rows(page).Select(row => row.Head switch { PadHead.Open => $"[{row.Text} {row.Detail}]", PadHead.Folded => $"({row.Text} {row.Detail})", _ => row.Text }));

    [TestMethod]
    public void The_quests_stand_in_groups_that_fold_and_what_is_achieved_stands_first()
    {
        var (book, page, stack, pad) = Open();
        var quests = book.Entries[AreaLogbookTab.Quests];
        book.Entries[AreaLogbookTab.Quests] = [.. quests, quests[1] with { Number = 9, TimestampMs = 9, Text = "Errand 9" }, quests[1] with { Number = 0, TimestampMs = 0, State = "achieved", Text = "Errand 0", Achieved = true }];
        Turn(pad, true);
        Assert.AreEqual("[Active 3]|Errand 0|Errand 9|Errand 2|[Heard of 1]|Errand 1|(Completed 1)|(Failed 1)", Listed(page));
        Assert.IsTrue(Rows(page).All(row => row.Box.Right == 896 && row.Box.X == (row.Head == PadHead.None ? 124 : 96)), "the quests are moved in under their heading");
        Assert.AreEqual(("Active, 3", "A Fold, X Filter, Y Sort: Newest first, B Back"), (The(page, "open title").Text, pad.Prompts));
        pad.Press(A);
        Assert.AreEqual(("(Active 3)|[Heard of 1]|Errand 1|(Completed 1)|(Failed 1)", "Quests group Active"), (Listed(page), stack.Focus));
        Assert.StartsWith("A Unfold", pad.Prompts);
        pad.Wait(.3).Press(DpadDown, DpadDown).Press(DpadDown).Press(A);
        Assert.AreEqual("(Active 3)|[Heard of 1]|Errand 1|[Completed 1]|Errand 3|(Failed 1)", Listed(page));
        Assert.AreEqual(LogbookGroups.Active | LogbookGroups.Failed, book.Kept.Folded);
        Assert.IsEmpty(PadLayerCheck.Faults(page));
    }

    [TestMethod]
    public void Y_sorts_three_of_the_parts_and_tells_how_and_each_keeps_its_own_order()
    {
        var (book, page, _, pad) = Open();
        book.Log.Post(AreaMessageEntry.Text(AreaMessageKind.Message, "Beta"), 5000); book.Log.Post(AreaMessageEntry.Text(AreaMessageKind.Message, "Alpha"), 15000); book.Log.Post(AreaMessageEntry.Text(AreaMessageKind.Message, "Gamma"), 25000);
        Assert.AreEqual("A bear keeps the inn.|The bridge is out.", Listed(page), "the newest first");
        pad.Press(Y);
        Assert.AreEqual(("The bridge is out.|A bear keeps the inn.", LogbookOrder.Oldest, LogbookOrder.Newest), (Listed(page), book.Kept.Rumors, book.Kept.Quests));
        pad.Press(Y);
        Assert.AreEqual(("A bear keeps the inn.|The bridge is out.", "Y Sort: By name, B Back"), (Listed(page), pad.Prompts));
        Turn(pad, false);
        Assert.AreEqual("Gamma|Alpha|Beta", Listed(page));
        pad.Press(Y); Assert.AreEqual("Beta|Alpha|Gamma", Listed(page));
        pad.Press(Y); Assert.AreEqual("Alpha|Beta|Gamma", Listed(page));
        pad.Press(Y); Assert.AreEqual((LogbookOrder.Newest, LogbookOrder.Name), (book.Kept.Messages, book.Kept.Rumors));
        for (var i = 0; i < 3; i++) Turn(pad, true);
        pad.Press(Y);
        Assert.AreEqual("B Back", pad.Prompts, "the reputations keep the order of the game");
    }

    [TestMethod]
    public void X_filters_the_groups_at_once_and_the_focus_goes_to_the_heading()
    {
        var (book, page, stack, pad) = Open();
        Turn(pad, true); pad.Press(DpadDown);
        Assert.AreEqual("Errand 2", The(page, stack.Focus!).Text);
        pad.Press(X);
        PadElement[] Ticks() => [.. stack.Elements(stack.Top).Where(element => element.List == "filter")];
        Assert.AreEqual("Active/1/On, Heard of/1/On, Completed/1/On, Failed/1/On, In groups/on/On", string.Join(", ", Ticks().Select(row => $"{row.Text}/{row.Detail}/{row.Head}")));
        Assert.IsEmpty(PadLayerCheck.Faults(stack.Top));
        pad.Press(A);
        Assert.AreEqual(("1, left out", PadHead.Off, LogbookGroups.Active), (Ticks()[0].Detail, Ticks()[0].Head, book.Kept.LeftOut));
        Assert.IsTrue(stack.Elements(stack.Top).Any(element => element.Text == "1 quest is not shown"));
        pad.Press(B);
        Assert.AreEqual("[Heard of 1]|Errand 1|(Completed 1)|(Failed 1)", Listed(page));
        Assert.Contains("X Filter: 3 of 4", pad.Prompts);
        Assert.IsTrue(Rows(page).Any(row => row.Id == stack.Focus), "the focus has a row");
        book.Kept = LogbookLook.Default with { LeftOut = LogbookGroups.All }; pad.Wait(.05);
        Assert.AreEqual("The filter leaves nothing", Listed(page));
        // Back in groups, a quest of a folded group leads to its heading.
        book.Kept = LogbookLook.Default with { Grouped = false }; pad.Wait(.05);
        while (The(page, stack.Focus!).Text != "Errand 3") pad.Press(DpadDown);
        pad.Press(X, DpadUp); pad.Wait(.3).Press(A).Press(B);
        Assert.AreEqual((true, "Quests group Completed"), (book.Kept.Grouped, stack.Focus));
    }

    [TestMethod]
    public void A_shows_a_quest_in_large_letters_and_no_entry_of_another_part()
    {
        var (book, page, stack, pad) = Open();
        pad.Press(A);
        Assert.AreSame(page, stack.Top);
        Assert.IsTrue(The(page, "open text").Struck, "a settled rumor is struck through at the right too");
        Turn(pad, true); pad.Press(DpadDown).Press(A);
        var elements = stack.Elements(stack.Top);
        Assert.AreEqual(("March 4, 1885  2:07pm, accepted", "Errand 2", 34d), (elements.Single(element => element.Id == "title").Text, elements.Single(element => element.Id == "text").Text, elements.Single(element => element.Id == "text").TextSize));
        Assert.IsEmpty(PadLayerCheck.Faults(stack.Top));
        pad.Wait(.3).Press(A);
        Assert.AreSame(page, stack.Top);
        book.Entries[AreaLogbookTab.Quests] = [.. book.Entries[AreaLogbookTab.Quests].Select(quest => quest with { Text = string.Join(' ', Enumerable.Repeat("a long word", 90)) })];
        book.View = book.Of(AreaLogbookTab.Quests); pad.Wait(.3).Press(A);
        Assert.IsTrue(stack.Elements(stack.Top).All(element => element.Box.Bottom <= PadPageFrame.Bottom), "a long one is written smaller");
    }

    [TestMethod]
    public void Each_part_keeps_its_focus_also_while_the_page_is_closed()
    {
        var (book, page, stack, pad) = Open();
        Plain(book);
        pad.Press(DpadDown);
        Turn(pad, true); pad.Press(DpadDown, DpadDown);
        var quest = stack.Focus;
        Turn(pad, false);
        Assert.AreEqual("The bridge is out.", The(page, stack.Focus!).Text);
        Turn(pad, true);
        Assert.AreEqual(quest, stack.Focus);
        pad.Press(B);
        Assert.AreEqual(PadLayer.World, book.Game.Window);
        stack.Follow(PadLayer.World); pad.Press(View);
        book.Game.Window = PadPageFrame.ScreenOf(PadTab.Logbook); stack.Follow(book.Game.Window);
        pad.Wait(.05);
        Assert.AreEqual(quest, stack.Focus);
    }

    [TestMethod]
    public void The_focus_stays_with_a_quest_that_moves_and_two_keys_of_one_number_are_two_rows()
    {
        var (book, page, stack, pad) = Open();
        Plain(book);
        Turn(pad, true); pad.Press(DpadDown);
        var quests = book.Entries[AreaLogbookTab.Quests];
        book.Entries[AreaLogbookTab.Quests] = [quests[0], quests[2], quests[3], quests[1] with { State = "achieved" }];
        book.View = book.Of(AreaLogbookTab.Quests); pad.Wait(.05);
        Assert.AreEqual(("Errand 2", "achieved"), (The(page, stack.Focus!).Text, The(page, stack.Focus!).Detail));
        for (var i = 0; i < 5; i++) Turn(pad, true);
        Assert.HasCount(2, Rows(page).Select(row => row.Id).Distinct());
    }

    [TestMethod]
    public void The_messages_stand_with_the_newest_first()
    {
        var (book, page, stack, pad) = Open();
        for (var i = 1; i <= 12; i++) book.Log.Post(AreaMessageEntry.Text(AreaMessageKind.Message, "Message " + i), i * 5000);
        book.Log.Post(AreaMessageEntry.Text(AreaMessageKind.Curse, "The fog follows you"), 90000);
        Turn(pad, false);
        var rows = Rows(page);
        Assert.HasCount(AreaMessageLog.Capacity, rows);
        Assert.AreEqual(("The fog follows you", "curse", (PadColour?)PadPicture.Red), (rows[0].Text, rows[0].Detail, rows[0].Ink));
        Assert.AreEqual(("Message 12", "Message 4"), (rows[1].Text, rows[^1].Text));
        pad.Press(DpadDown);
        book.Log.Post(AreaMessageEntry.Text(AreaMessageKind.Message, "One more"), 99000); pad.Wait(.05);
        Assert.AreEqual("Message 12", The(page, stack.Focus!).Text, "the focus stays with its message");
        pad.Press(DpadUp, DpadUp);
        book.Log.Post(AreaMessageEntry.Text(AreaMessageKind.Message, "One more"), 99500); pad.Wait(.05);
        Assert.AreEqual(("One more", Rows(page)[0].Id), (The(page, stack.Focus!).Text, stack.Focus), "a repeat is no new message");
        Assert.IsEmpty(PadLayerCheck.Faults(page));
    }

    [TestMethod]
    public void A_part_chosen_with_the_mouse_takes_the_place_of_the_messages()
    {
        var (book, page, _, pad) = Open();
        string Part() => page.Elements().Last(element => element.Marked && element.Id.StartsWith("part", StringComparison.Ordinal)).Text;
        Turn(pad, right: false);
        Assert.AreEqual("Messages", Part());
        book.View = book.Of(AreaLogbookTab.Rumors);
        Assert.AreEqual("Messages", Part(), "the same part built anew is no choice");
        book.View = book.Of(AreaLogbookTab.Keys);
        Assert.AreEqual("Keys", Part());
    }

    [TestMethod]
    public void A_long_text_is_written_smaller_before_it_is_cut()
    {
        var (book, page, _, pad) = Open();
        double Size(int letters)
        {
            var text = string.Join(' ', Enumerable.Repeat("word", letters / 5));
            book.Entries[AreaLogbookTab.Background] = [new(1, 0, "", null, text, AreaLogbookStyle.Plain)];
            book.View = book.Of(AreaLogbookTab.Background);
            return The(page, "open text").TextSize;
        }
        Assert.AreEqual(28, Size(500));
        Assert.AreEqual(26, Size(1050));
        Assert.AreEqual(24, Size(9000));
        Assert.IsEmpty(PadLayerCheck.Faults(page));
    }

    /// <summary>Opt-in (<c>DAT_ROOT</c>, the game folder): each installed text stands whole beside the list, with the longest date and state the logbook writes over it. Only counts and sizes are compared.</summary>
    [TestMethod, TestCategory("RealData")]
    public void Every_installed_text_of_the_logbook_fits_whole()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Fail("DAT_ROOT is required for the opt-in check of the logbook; this is not a synthetic pass.");
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var texts = LogbookTexts.Load(stack).Texts!;
        string Text(MesMessage? message) => message is not null && MesText.Decode(message, MesTextProfile.Windows1252) is { Status: MesDecodeStatus.Decoded } decoded ? decoded.Text! : "";
        string Longest(int first, int count) => Enumerable.Range(first, count).Select(number => Text(texts.UiLine(number))).MaxBy(text => text.Length)!;
        var (date, state) = ($"{Longest(LogbookTexts.FirstMonthMessage + 1, 12)} 30, 1885  12:59pm    ", Longest(LogbookTexts.FirstStateMessage + 1, 6));
        var (book, page, layers, pad) = Open();
        var (counts, longest, faults) = (new Dictionary<AreaLogbookTab, int>(), 0, new List<string>());
        void Check(AreaLogbookTab tab, int number, string text, string over, string? word)
        {
            if (text.Length == 0) return;
            (counts[tab], longest) = (counts.GetValueOrDefault(tab) + 1, Math.Max(longest, text.Length));
            book.Kept = LogbookLook.Default with { Grouped = false };
            book.Entries[tab] = [new(number, 1, over, word, text, AreaLogbookStyle.Plain)];
            book.View = book.Of(tab);
            var (title, body) = (page.Elements().SingleOrDefault(element => element.Id == "open title"), The(page, "open text"));
            // The blank lines around a text are left out, nothing else of it.
            if (body.Text != text.Trim()) faults.Add($"{tab} {number} shows another text");
            if (PadPicture.TextHeight(body.Text, body.Box.Width, body.TextSize, false, book.Measure) > body.Box.Height) faults.Add($"{tab} {number} of {text.Length} letters is cut");
            if (title is not null && book.Measure(title.Text, title.TextSize, true) + book.Measure(title.Detail, title.TextSize, true) + 14 > title.Box.Width) faults.Add($"{tab} {number}: the date is cut");
            PadTextSizeTests.Larger(pad, $"{tab} {number}", faults);
            if (tab != AreaLogbookTab.Quests) return;
            var large = new PadLogbookEntryPage(layers, book.Measure);
            large.Open($"{over.Trim()}, {word}", text.Trim(), null);
            var written = large.Elements().Single(element => element.Id == "text");
            if (PadPicture.TextHeight(written.Text, written.Box.Width, written.TextSize, false, book.Measure) > written.Box.Height + .01) faults.Add($"{tab} {number} of {text.Length} letters is cut in large letters");
            layers.Close(PadLogbookEntryPage.Id);
        }
        for (var quest = LogbookTexts.FirstQuest; quest <= LogbookTexts.LastQuest; quest++) foreach (var wit in new[] { 1, 20 }) Check(AreaLogbookTab.Quests, quest, Text(texts.QuestDescription(quest, wit)), date, state);
        for (var rumor = 0; rumor < 3000; rumor++) foreach (var wit in new[] { 1, 20 }) Check(AreaLogbookTab.Rumors, rumor, Text(texts.RumorText(rumor, wit)), date, null);
        for (var number = 0; number < 5000; number++)
            if (texts.Backgrounds!.Text(number) is { Status: not BackgroundTextStatus.Missing, Body.IsEmpty: false } background) Check(AreaLogbookTab.Background, number, System.Text.Encoding.Latin1.GetString(background.Body.Span), "", null);
        Console.WriteLine($"{string.Join(", ", counts)} longest={longest} faults={faults.Count}");
        foreach (var tab in new[] { AreaLogbookTab.Quests, AreaLogbookTab.Rumors, AreaLogbookTab.Background }) Assert.IsGreaterThan(20, counts.GetValueOrDefault(tab), tab.ToString());
        Assert.IsEmpty(faults, string.Join("; ", faults.Take(8)));
    }
}
