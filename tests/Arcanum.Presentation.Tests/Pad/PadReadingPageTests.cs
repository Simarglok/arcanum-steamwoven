using Arcanum.Data.Content;
using Arcanum.Data.Written;
using Arcanum.Data.Hd;
using Arcanum.Input;
using Arcanum.Presentation.Pad;
using Arcanum.Session.Launcher;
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
        public bool CanTurn(int by) => Spread.At + by >= 0 && Spread.At + by < Spread.Count;
        public void Turn(int by) { Turned.Add(by); Spread.At += by; }
        public void Close() => Game.Window = PadLayer.World;
        public double Measure(string text, double size, PadLetter letter) => Game.Measure(text, size, letter == PadLetter.Name) * Wider;
        public string? PictureOf(int art) => Unread ? null : "writing:" + art;
        public bool Unread;
        public double Seconds { get; set; }
        public FightMarksMotion Motion { get; set; }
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

        public PadSheet Sheet => Page.Elements().Single(element => element.Kind == PadElementKind.Sheet).Sheet!;
        private IEnumerable<PadMark> Texts => Sheet.Open.Where(mark => mark.Kind == PadMarkKind.Text);
        // The words of the writing, those of a page before it: its name, and where the reader is.
        public string[] Lines => [.. Texts.Where(mark => mark.Letter is not (PadLetter.Interface or PadLetter.Name)).Select(mark => mark.Text)];
        public string Name => string.Join(' ', Texts.Where(mark => mark.Letter == PadLetter.Name).Select(mark => mark.Text));
        public string Place => Texts.SingleOrDefault(mark => mark.Letter == PadLetter.Interface)?.Text ?? "";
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
            Assert.AreEqual((PadWritingKind.Note, "", "A Close, X Picture, B Back"), (play.Sheet.Writing.Kind, play.Name, play.Prompts), "as in the original, a note has no name on it");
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
        Assert.AreEqual("", play.Name);
        play.Press(A);
        Assert.AreEqual(PadLayer.World, play.World, "the game ended the page the script came over");
    }

    [TestMethod]
    public void A_thing_read_from_a_quick_slot_has_its_name_and_ends_in_the_world()
    {
        foreach (var button in new[] { A, B })
        {
            var play = new Play().Read(Book(Say("One")), "A diary", bag: false);
            Assert.AreEqual("A diary", play.Name);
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
    public void A_long_book_is_read_from_its_first_to_its_last_line_by_every_button_that_turns()
    {
        foreach (var on in new Func<Play, Play>[] { play => play.Press(DpadDown), play => play.Press(DpadRight), play => play.Trigger(right: true) })
        {
            var play = new Play().Read(Long(), "A diary");
            Assert.AreEqual(("A diary", "A Close, X Picture, B Back, RT Page on"), (play.Name, play.Prompts));
            StringAssert.StartsWith(play.Place, "1 and 2 of ");
            Assert.IsEmpty(PadLayerCheck.Faults(play.Page));
            var seen = new List<string>(play.Lines);
            while (play.Page.Can(PadReadingPage.After, null)) { on(play); seen.AddRange(play.Lines); }
            CollectionAssert.AreEqual(Enumerable.Range(1, 60).Select(i => $"Paragraph {i}").ToArray(), seen, "each page goes on where the last one ended");
            Assert.AreEqual("A Close, X Picture, B Back, LT Page back", play.Prompts);
            for (var i = play.Sheet.Writing.Count; i > 0; i--) play.Press(i % 2 == 0 ? DpadUp : DpadLeft);
            Assert.AreEqual("Paragraph 1", play.Lines[0]);
            Assert.IsEmpty(play.Desk.Turned, "the pages of the picture stay");
        }
    }


    [TestMethod]
    public void A_held_direction_turns_one_page()
    {
        var play = new Play().Read(Long(200), "A diary").Hold(DpadDown, 3);
        Assert.AreEqual(1, play.Sheet.Page);
    }

    [TestMethod]
    public void A_page_turns_over_the_spine_and_answers_on_its_way()
    {
        var play = new Play().Read(Long(300), "A diary");
        play.Desk.Seconds = 10;
        Assert.IsFalse(play.Sheet.Moves);
        Assert.AreEqual(play.Sheet, play.Sheet, "at rest nothing is drawn anew");
        play.Trigger(right: true);
        Assert.AreEqual((1, 0, 1, true), (play.Sheet.Page, play.Sheet.Under, play.Sheet.Upper, play.Sheet.Moves), "the page that counts changes at the press");
        Assert.AreEqual(0, play.Sheet.Air[0].Over(10), .001);
        play.Desk.Seconds = 10.3;
        var half = play.Sheet.Air[0];
        Assert.IsTrue(half.Over(10.3) is > .3 and < .7 && half.Ahead(10.3) == 1);
        // Back: the same page returns from where it is.
        play.Trigger(right: false);
        Assert.HasCount(1, play.Sheet.Air);
        Assert.AreEqual(half.Over(10.3), play.Sheet.Air[0].Over(10.3), .001);
        play.Desk.Seconds = 10.9;
        Assert.AreEqual((0, false), (play.Sheet.Page, play.Sheet.Moves));
        // On and on: the one in the air falls in at most 170 ms and the next begins at once.
        play.Trigger(right: true); play.Desk.Seconds = 11.0; play.Trigger(right: true);
        Assert.AreEqual((2, 2), (play.Sheet.Page, play.Sheet.Air.Count));
        play.Desk.Seconds = 11.18;
        Assert.HasCount(1, play.Sheet.Air);
        for (var i = 0; i < 6; i++) play.Trigger(right: true);
        Assert.IsLessThanOrEqualTo(3, play.Sheet.Air.Count);
        play.Desk.Seconds = 11.8;
        Assert.AreEqual((8, false), (play.Sheet.Page, play.Sheet.Moves));
    }

    [TestMethod]
    public void Calm_fades_and_off_changes_at_once()
    {
        foreach (var (motion, part) in new[] { (FightMarksMotion.Calm, .5), (FightMarksMotion.Off, 1) })
        {
            var play = new Play().Read(Long(300), "A diary");
            (play.Desk.Motion, play.Desk.Seconds) = (motion, 10);
            play.Trigger(right: true);
            play.Desk.Seconds = 10.06;
            Assert.IsEmpty(play.Sheet.Air, "nothing bends");
            Assert.AreEqual((1, part), (play.Sheet.Page, Math.Round(play.Sheet.Going.Part, 3)), motion.ToString());
            play.Desk.Seconds = 10.13;
            Assert.IsFalse(play.Sheet.Moves);
        }
    }

    [TestMethod]
    public void A_bent_page_is_as_long_as_a_flat_one_and_never_goes_through_the_book()
    {
        foreach (var over in Enumerable.Range(0, 21).Select(i => i / 20d))
            foreach (var ahead in new[] { -1d, 0, 1 })
            {
                var bend = PadLeaves.Bent(over, ahead, 729);
                Assert.AreEqual(729, bend.Skip(1).Zip(bend, (b, a) => Math.Sqrt(Math.Pow(b.X - a.X, 2) + Math.Pow(b.Z - a.Z, 2))).Sum(), .01);
                Assert.IsTrue(bend.All(edge => edge.Z >= -1e-6), $"{over} {ahead}");
                if (over is > .2 and < .8 && ahead != 0) Assert.IsGreaterThan(.5, Math.Abs(bend[^1].Slope - bend[1].Slope), "it is bent paper, no flat flap");
            }
    }


    [TestMethod]
    public void X_changes_to_the_picture_and_back_and_the_picture_turns_its_own_pages()
    {
        var play = new Play().Read(Long(), "A diary").Press(DpadDown);
        play.Desk.Spread = (0, 3);
        var lines = play.Lines;
        play.Press(X);
        Assert.IsTrue(play.Page.ShowsPicture && !play.Stack.LeavesInputToOriginal);
        Assert.IsFalse(PadPicture.Draw(play.Stack, GlyphFamily.Xbox, PadHoldMode.Hold, PadTextSizeTests.Measure).Any(mark => mark.Kind == PadMarkKind.Cover), "nothing lies over the picture");
        Assert.AreEqual("A Close, X Text, B Back, RT Page on", play.Prompts);
        Assert.IsEmpty(PadLayerCheck.Faults(play.Page));
        play.Press(DpadRight).Trigger(right: true).Trigger(right: true).Press(DpadLeft);
        CollectionAssert.AreEqual(new[] { 1, 1, -1 }, play.Desk.Turned, "no page after the last");
        play.Press(X);
        CollectionAssert.AreEqual(lines, play.Lines, "the book is open where it was left");
        play.Press(X, A);
        Assert.AreEqual(PadPageFrame.ScreenOf(PadTab.Inventory), play.World, "A closes the picture too");
        play.Read(Long(), "A diary");
        Assert.AreEqual((false, "Paragraph 1"), (play.Page.ShowsPicture, play.Lines[0]), "each opening begins with the text");
    }


    [TestMethod]
    public void A_picture_stands_alone_and_X_shows_the_originals_window_of_it()
    {
        var play = new Play().Read(Picture(), "A drawing");
        Assert.AreEqual(("writing:700", "A Close, X Window, B Back"), (play.Sheet.Writing.Picture, play.Prompts));
        var marks = PadPicture.Draw(play.Stack, GlyphFamily.Xbox, PadHoldMode.Hold, PadTextSizeTests.Measure);
        Assert.IsTrue(marks.Any(mark => mark is { Kind: PadMarkKind.Picture, Text: "writing:700" }) && !marks.Any(mark => mark.Kind is PadMarkKind.Sheet or PadMarkKind.Part), "on nothing of ours");
        play.Press(X);
        Assert.AreEqual((true, "A Close, X Large, B Back"), (play.Page.ShowsPicture, play.Prompts));
        play.Press(X, DpadDown, B);
        Assert.AreEqual(PadPageFrame.ScreenOf(PadTab.Inventory), play.World);
    }

    [TestMethod]
    public void What_has_neither_text_nor_a_picture_of_ours_shows_the_originals_window()
    {
        foreach (var document in new[] { Picture(), Note("\n \n") })
        {
            var play = new Play();
            play.Desk.Unread = true;
            play.Read(document, "A drawing");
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
        Assert.IsLessThanOrEqualTo(3, Math.Abs(before - Part()), $"{before} {Part()}");
        Assert.IsTrue(play.Sheet.Open.All(mark => mark.Box.Right <= play.Sheet.Writing.Right.Right));
    }

    [TestMethod]
    public void A_newspaper_has_its_head_its_headline_and_the_fillers_its_picture_has_room_for()
    {
        foreach (var old in new[] { false, true })
        {
            AreaReadingMessage[] header = [Say("EXTRA!", font: 485), Say("[ THE HERALD ]", font: 484), Say("EXTRA!"), Say("Price 1 Coin"), Say("All of it true"), Say("Price 1 Coin")];
            var play = new Play().Read(new(WrittenSubtype.Newspaper, old ? 817 : 487, old, header, [Say("COW FOUND!", true, 490), Say("It was in the barn.", font: 483)], [Say("_ WEATHER _", true, 492), Say("Rain.", font: 483)], ""), "Newspaper");
            Assert.AreEqual(old ? PadWritingKind.OldNewspaper : PadWritingKind.Newspaper, play.Sheet.Writing.Kind);
            CollectionAssert.AreEqual(new[] { "THE HERALD", "EXTRA!", "EXTRA!", "Price 1 Coin", "All of it true", "Price 1 Coin", "COW FOUND!", "It was in the barn.", "WEATHER", "Rain." }, play.Lines);
            PadLetter Of(string text) => play.Sheet.Open.First(mark => mark.Text == text).Letter;
            Assert.AreEqual((old ? PadLetter.OldMasthead : PadLetter.Masthead, PadLetter.Headline, PadLetter.News, PadLetter.Narrow), (Of("THE HERALD"), Of("COW FOUND!"), Of("Rain."), Of("WEATHER")));
            // Fillers stand on the last page alone, each once and whole, and never make one more.
            AreaReadingMessage[] fillers = [.. Enumerable.Range(1, 40).SelectMany(i => new[] { Say($"_ NEWS {i} _", true, 492), Say($"The news number {i}. " + string.Join(' ', Enumerable.Repeat("word", 30)), font: 483) })];
            var writing = play.Read(new(WrittenSubtype.Newspaper, old ? 817 : 487, old, header, [Say("COW FOUND!", true, 490), Say("It was in the barn.", font: 483)], [.. fillers, .. fillers], ""), "Newspaper").Sheet.Writing;
            Assert.AreEqual(1, writing.Count);
            Assert.IsTrue(play.Lines.Count(line => line.StartsWith("NEWS", StringComparison.Ordinal)) is > 4 and < 40);
            Assert.AreEqual(play.Lines.Count(line => line.StartsWith("NEWS", StringComparison.Ordinal)) * 30, play.Lines.Sum(line => line.Split(' ').Count(word => word == "word")));
        }
    }


    [TestMethod]
    public void A_telegram_has_its_form_and_its_message()
    {
        var header = Enumerable.Range(0, 12).Select(i => Say("print " + i)).ToArray();
        var play = new Play().Read(new(WrittenSubtype.Telegram, 491, false, header, [], [], "Arrive Monday STOP"), "Telegram");
        CollectionAssert.AreEquivalent(header.Select(line => line.Text).Append("Arrive Monday STOP").ToArray(), play.Lines);
        Assert.AreEqual(PadLetter.Wire, play.Sheet.Open.Last(mark => mark.Kind == PadMarkKind.Text).Letter);
    }


    [TestMethod]
    public void Drawings_among_the_letters_are_named_and_the_place_of_the_words_is_not_kept()
    {
        var text = PadReadingText.Of(Book(Say("\n\n\nTHE MINES\n\n\n", true), Say("5", true, PadReadingText.BookDrawings), Say("\tIt is dark\x92s end.\n")));
        CollectionAssert.AreEqual(new[] { "THE MINES", "", PadReadingText.DrawingHere, "", "\u00a0\u00a0\u00a0\u00a0It is dark\u2019s end." }, text.Parts.Select(part => part.Text).ToArray());
        Assert.IsTrue(text.Parts[0].Heads && text.Parts[2].Picture);
    }

    [TestMethod]
    public void Black_letters_are_set_small_with_a_capital_at_each_word()
    {
        foreach (var (told, set) in new[] { ("THE SECOND LAMP", "The Second Lamp"), ("THE 1ST AGE", "The 1st Age"), ("PART XIV", "Part XIV"), ("HALF-OGRE", "Half-Ogre"), ("The Mines", "The Mines"), ("(THE END)", "(The End)") }) Assert.AreEqual(set, PadLetters.Titled(told));
    }

    [TestMethod]
    public void Each_kind_is_laid_on_its_own_ground_and_only_a_book_has_a_spine()
    {
        foreach (var theme in PadThemes.All)
        {
            var kit = PadKitTests.Kit(theme);
            Assert.IsTrue(PadPaper.Dresses(kit));
            foreach (var document in new[] { Long(), Note("Dear friend"), new AreaReadingArtDocument(WrittenSubtype.Plaque, 633, false, [], [Say("HERE", true, 28)], [], "") })
            {
                var play = new Play().Read(document, "A thing");
                var mark = PadPicture.Draw(play.Stack, GlyphFamily.Xbox, PadHoldMode.Hold, PadTextSizeTests.Measure, kit).Single(mark => mark.Kind == PadMarkKind.Sheet);
                Assert.AreEqual(kit.Ink(document.Subtype == WrittenSubtype.Plaque ? "text" : "ink"), mark.Colour);
            }
            // Without the kit the words stand on a plain plate.
            var plain = new Play().Read(Note("Dear friend"));
            Assert.IsTrue(PadPicture.Draw(plain.Stack, GlyphFamily.Xbox, PadHoldMode.Hold, PadTextSizeTests.Measure).Any(mark => mark.Text == "Dear friend" && mark.Colour == PadPicture.Light));
        }
    }

    [TestMethod]
    public void The_outline_of_a_loose_sheet_is_the_same_each_time_and_stays_at_its_edge()
    {
        foreach (var kind in new[] { PadWritingKind.Note, PadWritingKind.Newspaper, PadWritingKind.OldNewspaper, PadWritingKind.Telegram })
        {
            var box = PadWriting.BoxOf(kind);
            var outline = PadPaper.Outline(kind, box);
            CollectionAssert.AreEqual(outline.ToArray(), PadPaper.Outline(kind, box).ToArray());
            // The engine fills only an outline that does not cross itself.
            static double Turn((double X, double Y) a, (double X, double Y) b, (double X, double Y) c) => (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
            for (var i = 0; i < outline.Count; i++) for (var j = i + 2; j < outline.Count; j++)
            {
                if (i == 0 && j == outline.Count - 1) continue;
                var (a, b, c, d) = (outline[i], outline[i + 1], outline[j], outline[(j + 1) % outline.Count]);
                Assert.IsFalse(Turn(a, b, c) * Turn(a, b, d) < 0 && Turn(c, d, a) * Turn(c, d, b) < 0, $"{kind}: {i} and {j} cross");
            }
            // The words begin 48 units inside.
            Assert.IsTrue(outline.All(point => Math.Min(Math.Min(Math.Abs(point.X - box.X), Math.Abs(point.X - box.Right)), Math.Min(Math.Abs(point.Y - box.Y), Math.Abs(point.Y - box.Bottom))) <= 36), kind.ToString());
        }
    }

    [TestMethod]
    public void The_ink_reaches_seven_to_one_on_the_paper_and_the_stone_of_both_themes()
    {
        static double Linear(double value) => value <= .04045 ? value / 12.92 : Math.Pow((value + .055) / 1.055, 2.4);
        static double Light(double r, double g, double b) => .2126 * Linear(r / 255) + .7152 * Linear(g / 255) + .0722 * Linear(b / 255);
        foreach (var theme in PadThemes.All)
        {
            var kit = PadKitTests.Kit(theme);
            HdPngImage Image(string part) => HdPng.Decode(kit.Picture(kit.Parts.Single(one => one.Name == part))!, 1 << 25).Image!;
            foreach (var (ground, over, ink) in new[] { ("paper", "book.light.left", "ink"), ("paper", "book.light.right", "ink"), ("paper", "paper.old", "ink"), ("stone", null, "text") })
            {
                var (image, shade, colour) = (Image(ground), over is null ? null : Image(over), kit.Ink(ink));
                // The darkest places of the paper under the darkest of what lies over it, where words stand: 50 units and more from the sides.
                var worst = new List<double>();
                for (var i = 0; i < 20_000; i++)
                {
                    var at = (int)(i * 7919L % (image.Width * image.Height)) * 4;
                    double[] seen = [image.Rgba[at], image.Rgba[at + 1], image.Rgba[at + 2]];
                    if (shade is not null)
                    {
                        var (x, y) = ((int)(shade.Width * (.07 + .86 * (i % 997 / 997d))), (int)(shade.Height * (.1 + .8 * (i % 503 / 503d))));
                        var upon = (y * shade.Width + x) * 4;
                        for (var c = 0; c < 3; c++) seen[c] += (shade.Rgba[upon + c] - seen[c]) * shade.Rgba[upon + 3] / 255d;
                    }
                    worst.Add(Light(seen[0], seen[1], seen[2]));
                }
                var (own, under) = (Light(colour.R, colour.G, colour.B), worst.Order().ElementAt(ink == "ink" ? worst.Count / 20 : worst.Count * 19 / 20));
                Assert.IsGreaterThanOrEqualTo(7, (Math.Max(own, under) + .05) / (Math.Min(own, under) + .05), $"{theme}: {ink} on {ground} under {over}");
            }
        }
    }

    /// <summary>Opt-in (<c>DAT_ROOT</c>, the game folder): each installed writing has one of the seven builds and is read from its first to its last word, in order and each once, in every size of the text and with letters in whole pixels as on both screens. Only counts and sizes are compared.</summary>
    [TestMethod, TestCategory("RealData")]
    public void Every_installed_writing_has_its_build_and_is_read_whole()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Fail("DAT_ROOT is required for the opt-in check of the documents; this is not a synthetic pass.");
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var texts = WrittenTexts.Open(stack);
        var (counts, faults) = (new SortedDictionary<PadWritingKind, int>(), new List<string>());
        static string Letters(string text) => string.Concat(text.Where(letter => !char.IsWhiteSpace(letter) && letter is not ('_' or '\u2026'))).ToUpperInvariant();
        // The pictures the written things of the game name are numbers of art; any number has the build of a picture.
        foreach (var (kind, old) in new[] { (WrittenSubtype.Book, false), (WrittenSubtype.Note, false), (WrittenSubtype.Newspaper, false), (WrittenSubtype.Newspaper, true), (WrittenSubtype.Telegram, false), (WrittenSubtype.Plaque, false), (WrittenSubtype.Picture, false) })
            for (var start = 0; start < 60_000; start++)
            {
                if (kind == WrittenSubtype.Picture && (start is < 700 or > 720)) continue;
                // The numbers between two documents are the later lines of the first one.
                if (kind != WrittenSubtype.Picture && start % 10 != 0 && texts.Read((int)kind, start - 1, old, null).Body.Count > 0) continue;
                var document = texts.Read((int)kind, start, old, null);
                if (document.Body.Count == 0 && kind != WrittenSubtype.Picture) continue;
                var art = AreaReading.View(document, texts, 0, AreaHoverIndex.TextProfile, null)!.Art!;
                counts[PadReadingText.KindOf(art)] = counts.GetValueOrDefault(PadReadingText.KindOf(art)) + 1;
                foreach (var (grown, scale) in from grown in new[] { 1, 1.25, 1.5 } from scale in new[] { PadPicture.Place(1920, 1080).Scale, PadPicture.Place(1280, 800).Scale } select (grown, scale))
                {
                    var where = $"{kind} {start} at {grown}, {scale:0.00}";
                    // Wide and narrow letters at whole pixels.
                    double Measure(string words, double size, PadLetter letter) => words.Sum(sign => char.IsUpper(sign) ? .68 : sign is 'i' or 'l' or 't' or '.' or ',' or ' ' ? .28 : .5) * Math.Ceiling(size * scale) / scale;
                    var text = PadReadingText.Of(art);
                    if (kind == WrittenSubtype.Picture) { if (text.Kind != PadWritingKind.Picture) faults.Add(where); continue; }
                    var writing = PadWriting.Of(text, "The name of a thing that is rather long", grown, Measure);
                    var marks = writing.Pages.SelectMany(page => page).ToArray();
                    var sheet = Letters(string.Concat(marks.Where(mark => mark.Kind == PadMarkKind.Text && mark.Letter is not (PadLetter.Interface or PadLetter.Name)).Select(mark => mark.Text)));
                    // What is printed on each sheet stands between the pages; a message that goes over a page is looked for in pieces.
                    foreach (var message in document.Body.Where(message => message.Font is not (PadReadingText.BookDrawings or PadReadingText.NewsDrawings)))
                        foreach (var line in (Arcanum.Data.Messages.MesText.Decode(System.Text.Encoding.Latin1.GetBytes(message.Text), AreaHoverIndex.TextProfile).Text ?? message.Text).Split(' ', '\n', '\t'))
                            if (!sheet.Contains(Letters(line), StringComparison.Ordinal) && line.Length * 28 * grown * .5 < 200) faults.Add($"{where}, message {message.Number}, is not whole");
                    // All of the text in its order and each word once, without what is printed on every sheet; then as many of the newspaper's fillers as there is room for, whole.
                    var printed = PadWriting.Of(text with { Headline = [], Parts = [], Fillers = [] }, string.Empty, grown, Measure).Pages.SelectMany(page => page).ToHashSet();
                    var read = Letters(string.Concat(marks.Where(mark => mark.Kind == PadMarkKind.Text && mark.Letter is not (PadLetter.Interface or PadLetter.Name) && !printed.Contains(mark)).Select(mark => mark.Text)));
                    static string Said(IEnumerable<PadReadingPart> parts) => Letters(string.Concat(parts.Select(part => part.Text)));
                    var told = Said([.. text.Headline, .. text.Parts]);
                    if (!Enumerable.Range(0, text.Fillers.Count + 1).Any(count => read == told + string.Concat(text.Fillers.Take(count).Select(Said)))) faults.Add(where + " loses, doubles or moves words");
                    if (writing.Pages.Any(page => page.Any(mark => mark.Text.EndsWith('…')))) faults.Add(where + " is cut");
                    foreach (var mark in marks)
                    {
                        // The words of a book stay on the paper, those of a loose sheet on it, above the number of the page.
                        var inside = writing.Kind == PadWritingKind.Book ? new PadBox(writing.Left.X + 40, writing.Left.Y + 20, 2 * writing.Left.Width - 80, writing.Left.Height - 60) : new(writing.Box.X + 20, writing.Box.Y + 18, writing.Box.Width - 40, writing.Box.Height - 36);
                        if (mark.Box.X < inside.X || mark.Box.Y < inside.Y || mark.Box.Right > inside.Right || mark.Box.Bottom > inside.Bottom) { faults.Add($"{where}: {mark.Kind} of {mark.Text.Length} letters in {mark.Letter} {mark.Size} at {mark.Box} leaves the sheet"); break; }
                    }
                }
            }
        Console.WriteLine($"{string.Join(", ", counts)} faults={faults.Count}");
        CollectionAssert.AreEquivalent(Enum.GetValues<PadWritingKind>(), counts.Keys.ToArray(), "every kind was met");
        foreach (var kind in new[] { PadWritingKind.Book, PadWritingKind.Note, PadWritingKind.Newspaper, PadWritingKind.Plaque }) Assert.IsGreaterThan(10, counts[kind], kind.ToString());
        Assert.IsEmpty(faults, string.Join("; ", faults.Take(8)));
    }
}
