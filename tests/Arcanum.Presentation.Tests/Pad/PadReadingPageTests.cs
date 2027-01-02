using Arcanum.Data.Content;
using Arcanum.Data.Written;
using Arcanum.Input;
using Arcanum.Presentation.Pad;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Input.ControllerButtons;

namespace Arcanum.Presentation.Tests.Pad;

/// <summary>Reading by the simulated pad: the sheet, its pages, the original's picture and the way back. All words but those of the opt-in check are invented.</summary>
[TestClass]
public sealed class PadReadingPageTests
{
    private sealed class Desk : IPadReadingPort
    {
        public PadPageFrameTests.Game Game { get; } = new();
        public List<int> Turned { get; } = [];
        public (int At, int Count) Spread = (0, 1);
        public double Wider = 1;
        private AreaReadingView? _view;

        public AreaReadingView? View => Game.Window == PadPages.Of(InterfaceMode.Book) ? _view : null;
        public object? Opened { get; private set; }
        public string Title { get; private set; } = "";
        public bool FromBag { get; private set; }
        public int Fillers { get; set; } = 2;
        public bool CanTurn(int by) => Spread.At + by >= 0 && Spread.At + by < Spread.Count;
        public void Turn(int by) { Turned.Add(by); Spread.At += by; }
        public void Close() => Game.Window = PadLayer.World;
        public double Measure(string text, double size, bool heavy) => Game.Measure(text, size, heavy) * Wider;
        public PadLook Look => TestLook.Now;

        // The game takes the open window away and puts the document in its place.
        public void Read(AreaReadingArtDocument document, string? thing, bool bag)
        {
            (_view, Opened, Title, FromBag) = (new(document.Subtype, document.BackgroundArt, [], "", "", 0, 1, null, null, Art: document), new(), thing ?? "", bag);
            Game.Window = PadPages.Of(InterfaceMode.Book);
        }
    }

    private sealed class Play
    {
        private readonly PadDriver _pad;
        public Desk Desk { get; } = new();
        public PadPageFrame Frame { get; }
        public PadReadingPage Page { get; }
        public PadStack Stack { get; }

        public Play()
        {
            Frame = new(Desk.Game);
            Page = new(Desk, () => Frame.Return(PadTab.Inventory));
            Stack = new(PadOriginalPage.Pages(() => { }, Frame, Page)) { OpenPages = Frame.Open, Notice = () => Frame.Notice };
            _pad = new PadDriver(Stack).Wait(.05);
        }

        public string Prompts => _pad.Prompts;
        public Play Follow() { Stack.Follow(Frame.Screen(Desk.Game.Window)); return this; }
        public Play Press(params ControllerButtons[] buttons) { foreach (var button in buttons) { Follow(); _pad.Press(button); } return Follow(); }
        public Play Hold(ControllerButtons button, double seconds) { Follow(); _pad.Hold(button, seconds); return Follow(); }
        public Play Trigger(bool right) { Follow(); _pad.Triggers(right ? 0 : 1, right ? 1 : 0).Wait(.05).Triggers(0, 0).Wait(.05); return Follow(); }
        public Play Read(AreaReadingArtDocument document, string? thing = null, bool bag = true) { Follow(); Desk.Read(document, thing, bag && thing is not null); return Follow(); }

        public string[] Lines => [.. Page.Elements().Where(element => element.Kind == PadElementKind.Reading).Select(element => element.Text)];
        public PadElement? Title => Page.Elements().SingleOrDefault(element => element.Id == "title");
        public string World => Desk.Game.Window;
    }

    private static AreaReadingMessage Say(string text, bool centred = false, int font = 37) => new(text, font, centred);
    private static AreaReadingArtDocument Book(params AreaReadingMessage[] body) => new(WrittenSubtype.Book, 477, false, [], body, [], "");
    private static AreaReadingArtDocument Note(string text) => new(WrittenSubtype.Note, 489, false, [], [], [], text);
    private static AreaReadingArtDocument Picture() => new(WrittenSubtype.Picture, 700, false, [], [], [], "");
    private static AreaReadingArtDocument Long(int paragraphs = 60) => Book([.. Enumerable.Range(1, paragraphs).Select(i => Say($"Paragraph {i}"))]);

    // A bag of one letter, which A reads, and the letter's page.
    private static (Desk Desk, PadDriver Pad, Action Follow, List<string> Read) Bag()
    {
        var desk = new Desk();
        var frame = new PadPageFrame(desk.Game);
        var read = new List<string>();
        var bag = new TestPage(new(PadPageFrame.ScreenOf(PadTab.Inventory), PadLayer.Row("read", "Read", A)), new PadElement("letter", PadElementKind.Entry, new(100, 100, 300, 72), "A letter", 24))
        {
            OnDo = _ => { read.Add("read"); desk.Read(Note("Dear friend"), "A letter", true); },
        };
        var stack = new PadStack(PadOriginalPage.Pages(() => { }, frame, bag, new PadReadingPage(desk, () => { read.Add("closed"); frame.Return(PadTab.Inventory); }))) { OpenPages = frame.Open };
        void Follow() => stack.Follow(frame.Screen(desk.Game.Window));
        desk.Game.Window = PadPageFrame.ScreenOf(PadTab.Inventory);
        Follow();
        return (desk, new PadDriver(stack).Wait(.05), Follow, read);
    }

    internal static IEnumerable<Func<PadScene>> Scenes()
    {
        yield return () => Scene(false);
        yield return () => Scene(true);

        static PadScene Scene(bool open)
        {
            var (_, pad, follow, read) = Bag();
            if (open) { pad.Press(A); follow(); pad.Wait(.5); }
            return new(open ? "letter" : "letter in the bag", pad, () => string.Join(", ", read), follow);
        }
    }

    [TestMethod]
    public void Two_quick_presses_open_a_letter_once_and_close_it_once()
    {
        var (_, pad, follow, read) = Bag();
        void Twice() { pad.Quick(A); follow(); pad.Quick(A); follow(); }
        Twice();
        Assert.AreEqual((PadPages.Of(InterfaceMode.Book), "read"), (pad.Top, string.Join(", ", read)), "it is not closed unread");
        pad.Wait(.3);
        Twice();
        Assert.AreEqual((PadPageFrame.ScreenOf(PadTab.Inventory), "read, closed"), (pad.Top, string.Join(", ", read)), "it is not read again");
    }

    [TestMethod]
    public void A_letter_of_the_bag_stands_on_the_sheet_and_A_or_B_leads_back_to_the_bag()
    {
        foreach (var button in new[] { A, B })
        {
            var play = new Play().Press(View);
            Assert.AreEqual(PadPageFrame.ScreenOf(PadTab.Inventory), play.World);
            play.Read(Note("Dear friend,\n\nthe lamp shows twice.\n\n\n\n"), "A letter");
            CollectionAssert.AreEqual(new[] { "Dear friend,", "the lamp shows twice." }, play.Lines);
            Assert.AreEqual(("A letter", "A Close, X Picture, B Back"), (play.Title!.Text, play.Prompts));
            Assert.IsEmpty(PadLayerCheck.Faults(play.Page));
            play.Press(button);
            Assert.AreEqual(PadPageFrame.ScreenOf(PadTab.Inventory), play.World, button.ToString());
            play.Press(View);
            Assert.AreEqual(PadLayer.World, play.World);
        }
    }

    [TestMethod]
    public void What_a_script_opens_has_no_name_and_ends_in_the_world()
    {
        var play = new Play().Press(View).Read(Book(Say("Beware of the dog")));
        Assert.IsNull(play.Title);
        play.Press(A);
        Assert.AreEqual(PadLayer.World, play.World, "the game ended the page the script came over");
    }

    [TestMethod]
    public void A_thing_read_from_a_quick_slot_has_its_name_and_ends_in_the_world()
    {
        foreach (var button in new[] { A, B })
        {
            var play = new Play().Read(Note("One"), "A letter", bag: false);
            Assert.AreEqual("A letter", play.Title!.Text);
            play.Press(button);
            Assert.AreEqual(PadLayer.World, play.World, button.ToString());
            Assert.IsFalse(play.Desk.Game.Asked.Any(asked => asked.StartsWith("open", StringComparison.Ordinal)), "no page opens");
        }
    }

    [TestMethod]
    public void A_bag_that_does_not_open_again_says_why()
    {
        var play = new Play().Press(View).Read(Note("One"), "A letter");
        play.Desk.Game.Refuses[PadTab.Inventory] = "not now";
        play.Press(B);
        Assert.AreEqual((PadLayer.World, "Inventory: not now"), (play.World, play.Frame.Notice), "no other page opens in its place");
        play = new Play().Press(View).Read(Note("One"), "A letter");
        play.Desk.Game.Refusal = "the turn of another";
        play.Press(B);
        Assert.AreEqual((PadLayer.World, "the turn of another"), (play.World, play.Frame.Notice));
    }

    [TestMethod]
    public void A_long_text_is_scrolled_from_its_first_to_its_last_line_and_nothing_is_lost()
    {
        var play = new Play().Read(Long(), "A diary");
        var (seen, whole) = (new HashSet<string>(), Enumerable.Range(1, 60).Select(i => $"Paragraph {i}").ToArray());
        Assert.AreEqual(("Paragraph 1", "1 / 5"), (play.Lines[0], play.Title!.Detail));
        Assert.AreEqual("A Close, X Picture, B Back, RT Page on", play.Prompts);
        for (var i = 0; i < 40; i++) { seen.UnionWith(play.Lines); play.Press(DpadDown); }
        Assert.IsEmpty(whole.Except(seen));
        Assert.AreEqual(("Paragraph 60", "5 / 5", "A Close, X Picture, B Back, LT Page back"), (play.Lines[^1], play.Title.Detail, play.Prompts));
        var scroll = play.Page.Elements().Single(element => element.Kind == PadElementKind.Scroll);
        Assert.AreEqual(scroll.Box.Bottom, scroll.Thumb.Bottom, .01);
        Assert.IsGreaterThanOrEqualTo(play.Page.Elements().Where(element => element.Kind == PadElementKind.Reading).Max(element => element.Box.Right) + 12, scroll.Box.X);
        play.Hold(DpadUp, 9);
        Assert.AreEqual("Paragraph 1", play.Lines[0], "held, it goes on to the start");
        Assert.IsEmpty(PadLayerCheck.Faults(play.Page));
    }

    [TestMethod]
    public void The_triggers_and_the_sides_turn_whole_pages()
    {
        var play = new Play().Read(Long(), "A diary");
        var seen = new List<string>(play.Lines);
        play.Trigger(right: true); seen.AddRange(play.Lines);
        play.Press(DpadRight); seen.AddRange(play.Lines);
        CollectionAssert.AreEqual(Enumerable.Range(1, seen.Count).Select(i => $"Paragraph {i}").ToArray(), seen, "each page goes on where the last one ended");
        Assert.AreEqual("3 / 5", play.Title!.Detail);
        play.Trigger(right: false).Press(DpadLeft, DpadLeft);
        Assert.AreEqual(("Paragraph 1", "1 / 5"), (play.Lines[0], play.Title!.Detail));
        Assert.IsEmpty(play.Desk.Turned, "the pages of the picture stay");
    }

    [TestMethod]
    public void X_changes_to_the_picture_and_back_and_the_picture_turns_its_own_pages()
    {
        var play = new Play().Read(Long(), "A diary").Press(DpadDown);
        play.Desk.Spread = (0, 3);
        var lines = play.Lines;
        play.Press(X);
        Assert.IsTrue(play.Page.ShowsPicture && !play.Stack.LeavesInputToOriginal);
        Assert.IsFalse(PadPicture.Draw(play.Stack, GlyphFamily.Xbox, PadHoldMode.Hold, play.Desk.Measure).Any(mark => mark.Kind == PadMarkKind.Cover), "nothing lies over the picture");
        Assert.AreEqual("A Close, X Text, B Back, RT Page on", play.Prompts);
        Assert.IsEmpty(PadLayerCheck.Faults(play.Page));
        play.Press(DpadRight).Trigger(right: true).Trigger(right: true).Press(DpadLeft);
        CollectionAssert.AreEqual(new[] { 1, 1, -1 }, play.Desk.Turned, "no page after the last");
        play.Press(X);
        CollectionAssert.AreEqual(lines, play.Lines, "the sheet is where it was left");
        play.Press(X, A);
        Assert.AreEqual(PadPageFrame.ScreenOf(PadTab.Inventory), play.World, "A closes the picture too");
        play.Read(Long(), "A diary");
        Assert.AreEqual((false, "Paragraph 1"), (play.Page.ShowsPicture, play.Lines[0]), "each opening begins with the text");
    }

    [TestMethod]
    public void A_picture_without_text_is_shown_as_it_is()
    {
        foreach (var document in new[] { Picture(), Note("\n \n") })
        {
            var play = new Play().Read(document, "A drawing");
            Assert.IsTrue(play.Page.ShowsPicture);
            Assert.AreEqual("A Close, B Back", play.Prompts);
            play.Press(X, DpadDown);
            Assert.IsTrue(play.Page.ShowsPicture && play.Page.Elements().Count == 0);
            play.Press(B);
            Assert.AreEqual(PadPageFrame.ScreenOf(PadTab.Inventory), play.World);
        }
    }

    [TestMethod]
    public void Another_size_of_the_view_breaks_the_lines_anew_and_keeps_the_place()
    {
        var play = new Play().Read(Book([.. Enumerable.Range(1, 40).Select(i => Say($"Part {i} " + string.Join(' ', Enumerable.Repeat("word", 40)) + "\n"))]), "A diary");
        play.Trigger(right: true).Trigger(right: true);
        // The number of the paragraph that begins first in sight; its neighbour before it may still end above it.
        int Part() => int.Parse(play.Lines.First(line => line.StartsWith("Part", StringComparison.Ordinal)).Split(' ')[1], System.Globalization.CultureInfo.InvariantCulture);
        var before = Part();
        play.Desk.Wider = 1.4;
        Assert.IsLessThanOrEqualTo(1, Math.Abs(before - Part()), $"{before} {Part()}");
        Assert.IsTrue(play.Lines.All(line => play.Desk.Measure(line, PadReadingPage.TextSize, false) <= 900));
    }

    [TestMethod]
    public void A_newspaper_begins_with_its_name_and_has_the_fillers_its_picture_has_room_for()
    {
        AreaReadingMessage[] header = [Say("EXTRA!"), Say("[ THE HERALD ]"), Say("EXTRA!"), Say("Price 1 Coin"), Say("All of it true"), Say("Price 1 Coin")];
        var play = new Play().Read(new(WrittenSubtype.Newspaper, 487, false, header, [Say("COW FOUND!", true), Say("It was in the barn.")], [Say("_ WEATHER _", true), Say("Rain."), Say("_ LOST _", true)], ""), "Newspaper");
        Assert.AreEqual("THE HERALD", play.Title!.Text);
        CollectionAssert.AreEqual(new[] { "EXTRA! · Price 1 Coin · All of it true", "COW FOUND!", "It was in the barn.", "WEATHER", "Rain." }, play.Lines);
        var headline = play.Page.Elements().Single(element => element.Text == "COW FOUND!");
        Assert.IsTrue(headline is { Centred: true, Marked: true });
        play.Desk.Fillers = 3;
        Assert.AreEqual("LOST", play.Lines[^1], "the picture was laid out anew with more room");
    }

    [TestMethod]
    public void A_telegram_begins_with_its_message_and_its_print_follows()
    {
        var header = Enumerable.Range(0, 12).Select(i => Say("print " + i)).ToArray();
        var play = new Play().Read(new(WrittenSubtype.Telegram, 491, false, header, [], [], "Arrive Monday STOP"), "Telegram");
        Assert.AreEqual("print 5 print 6", play.Title!.Text);
        CollectionAssert.AreEqual(new[] { "Arrive Monday STOP", "print 0", "print 1", "print 2", "print 3", "print 4", "print 7", "print 8", "print 9", "print 10", "print 11" }, play.Lines);
    }

    [TestMethod]
    public void Drawings_among_the_letters_are_named_and_the_place_of_the_words_is_not_kept()
    {
        var text = PadReadingText.Of(Book(Say("\n\n\nTHE MINES\n\n\n", true), Say("5", true, PadReadingText.BookDrawings), Say("\tIt is dark\x92s end.\n")), 0);
        CollectionAssert.AreEqual(new[] { "THE MINES", "", PadReadingText.DrawingHere, "", "\u00a0\u00a0\u00a0\u00a0It is dark\u2019s end." }, text.Parts.Select(part => part.Text).ToArray());
        Assert.IsTrue(text.Parts[0].Heavy && text.Parts[2].Picture);
    }

    /// <summary>Opt-in (<c>DAT_ROOT</c>, the game folder): each installed document is read from its first to its last word. Only counts and sizes are compared.</summary>
    [TestMethod, TestCategory("RealData")]
    public void Every_installed_document_is_read_whole()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Fail("DAT_ROOT is required for the opt-in check of the documents; this is not a synthetic pass.");
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var texts = WrittenTexts.Open(stack);
        var (counts, faults, most) = (new Dictionary<WrittenSubtype, int>(), new List<string>(), 0);
        static string Letters(string text) => string.Concat(text.Where(letter => !char.IsWhiteSpace(letter) && letter is not ('_' or '\u2026')));
        foreach (var kind in new[] { WrittenSubtype.Book, WrittenSubtype.Note, WrittenSubtype.Newspaper, WrittenSubtype.Telegram, WrittenSubtype.Plaque })
            for (var start = 0; start < 60_000; start++)
            {
                // The numbers between two documents are the later lines of the first one.
                if (texts.Read((int)kind, start - 1, false, null).Body.Count > 0 && start % 10 != 0) continue;
                var document = texts.Read((int)kind, start, false, null);
                if (document.Body.Count == 0) continue;
                counts[kind] = counts.GetValueOrDefault(kind) + 1;
                var art = AreaReading.View(document, texts, 0, AreaHoverIndex.TextProfile, null)!.Art!;
                // At the usual size and at the larger ones.
                foreach (var look in new[] { PadLook.Usual, new PadLook(1.25, false), new PadLook(1.5, true) }) TestLook.With(look, () =>
                {
                    var play = new Play().Read(art, "A thing");
                    play.Stack.Type = () => new(look, PadTextSizeTests.Measure, GlyphFamily.Xbox);
                    var read = new System.Text.StringBuilder(string.Concat(play.Lines));
                    var where = $"{kind} {start} at {look.Text}";
                    // Every line in sight, one press after the other: three new lines each time.
                    for (var guard = 0; guard < 2_000 && play.Page.Can(PadReadingPage.After, null); guard++)
                    {
                        var before = play.Page.Elements().Where(element => element.Kind == PadElementKind.Reading).Select(element => element.Id).ToHashSet();
                        play.Page.Move(PadDirection.Down, false);
                        read.Append(string.Concat(play.Page.Elements().Where(element => element.Kind == PadElementKind.Reading && !before.Contains(element.Id)).Select(element => element.Text)));
                    }
                    most = Math.Max(most, read.Length);
                    if (play.Page.Can(PadReadingPage.After, null)) faults.Add(where + " has no end");
                    var sheet = Letters(read.ToString());
                    foreach (var message in document.Body.Where(message => message.Font is not (PadReadingText.BookDrawings or PadReadingText.NewsDrawings)))
                    {
                        var told = Letters(Arcanum.Data.Messages.MesText.Decode(System.Text.Encoding.Latin1.GetBytes(message.Text), AreaHoverIndex.TextProfile).Text ?? message.Text);
                        if (!sheet.Contains(told, StringComparison.Ordinal)) faults.Add($"{where}, message {message.Number}, is not whole");
                    }
                    if (PadPicture.Draw(play.Stack, GlyphFamily.Xbox, PadHoldMode.Hold, PadTextSizeTests.Measure).FirstOrDefault(mark => mark.Text.EndsWith('…')) is { } cut) faults.Add($"{where} is cut at {cut.Text.Length} letters");
                    faults.AddRange(PadLayerCheck.Faults(play.Page));
                });
            }
        Console.WriteLine($"{string.Join(", ", counts)} longest={most} faults={faults.Count}");
        foreach (var kind in new[] { WrittenSubtype.Book, WrittenSubtype.Note, WrittenSubtype.Newspaper, WrittenSubtype.Plaque }) Assert.IsGreaterThan(10, counts.GetValueOrDefault(kind), kind.ToString());
        Assert.IsEmpty(faults, string.Join("; ", faults.Take(8)));
    }
}
