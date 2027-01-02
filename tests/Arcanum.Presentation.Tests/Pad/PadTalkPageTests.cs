using System.Text;
using Arcanum.Data;
using Arcanum.Data.Content;
using Arcanum.Input;
using Arcanum.Presentation.Pad;
using Arcanum.Scripting.Dialog;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Input.ControllerButtons;
using static Arcanum.Scripting.Dialog.DialogOptionTransition;

namespace Arcanum.Presentation.Tests.Pad;

/// <summary>The talk, played by the simulated pad: the answers in their order, the wait after a new line, the way of B, the place of the line, and room for every text of the game.</summary>
[TestClass]
public sealed class PadTalkPageTests
{
    private sealed class Talk : IPadTalkPort
    {
        public PadDriver Driver = null!;
        public TestPage Menu { get; } = new(new(PadPages.Menu, PadLayer.Row("go on", "Go on", A)));
        public List<int> Chosen { get; } = [];
        public int Left { get; private set; }
        public Action<int>? OnChoose { get; set; }

        public DialogNpcLine? Line { get; private set; }
        public string Notice { get; set; } = string.Empty;
        public string? Name { get; set; }
        public (double X, double Y)? Hero { get; set; }
        public IReadOnlyList<DialogOption> Answers { get; private set; } = [];
        public bool CanLeave => Answers.All(answer => answer.Block is not null);
        public (double X, double Y)? Speaker { get; set; }
        public double Seconds => Driver?.Seconds ?? 0;
        public double AnswersWait { get; set; } = .25;
        public bool AnswersLead { get; set; }
        // Wider than the font of the game is, so what fits here fits there.
        public double Measure(string text, double size, bool heavy) => Font is { } font ? font(text, size * TestLook.Now.Text, heavy) : text.Length * size * (heavy ? .53 : .5) * TestLook.Now.Text;
        /// <summary>Another font, asked at the size the text is drawn in.</summary>
        public PadMeasure? Font { get; set; }
        public PadLook Look => TestLook.Now;
        public void Choose(int number) { Chosen.Add(number); OnChoose?.Invoke(number); }
        public void Leave() => Left++;

        public void Say(string line, params (string Text, DialogOptionTransition Leads)[] answers)
        {
            Line = new(new(1), line);
            Offer(answers);
        }

        public Guid Conversation { get; private set; }
        /// <summary>The same words as another talk.</summary>
        public void Converse() { Conversation = Guid.NewGuid(); Answers = [.. Answers.Select(answer => answer with { Token = new(Conversation, 0, 0, answer.ResponseId) })]; }

        public void Offer(params (string Text, DialogOptionTransition Leads)[] answers) => Answers = [.. answers.Select((answer, i) => new DialogOption(i + 1, new(i), i, DialogOptionTextKind.Record, answer.Text, null, answer.Leads, null, null, new(Conversation, 0, 0, new(i)), null))];

        public void Block(int number) => Answers = [.. Answers.Select(answer => answer.Number == number ? answer with { Block = new(DialogOptionBlockKind.UnsupportedOperation) } : answer)];
        public string? Focused => Driver.Stack.Top.Elements().FirstOrDefault(element => element.Id == Driver.Stack.Focus)?.Text;
    }

    private static Talk Open(string line, params (string Text, DialogOptionTransition Leads)[] answers)
    {
        var talk = new Talk();
        talk.Say(line, answers);
        PadStack stack = null!;
        stack = new PadStack(PadOriginalPage.Pages(() => { }, null, new PadTalkPage(talk, id => stack.SetFocus(id), () => stack.Held(PadPages.Of(Arcanum.World.InterfaceMode.Dialog))), talk.Menu));
        talk.Driver = new PadDriver(stack);
        stack.Follow(PadPages.Of(Arcanum.World.InterfaceMode.Dialog));
        talk.Driver.Wait(0);
        return talk;
    }

    internal static IEnumerable<Func<PadScene>> Scenes()
    {
        yield return () =>
        {
            var talk = Open("You are standing on my rope.", Three);
            talk.Driver.Wait(.5);
            return new("talk", talk.Driver, () => string.Join(", ", talk.Chosen) + "|" + talk.Left, () => { });
        };
        yield return () =>
        {
            var talk = Open("You are standing on my rope.", Three);
            talk.AnswersLead = true;
            talk.Block(1);
            talk.Driver.Wait(.5);
            return new("talk that tells where it leads", talk.Driver, () => string.Join(", ", talk.Chosen), () => { });
        };
    }

    /// <summary>A long line with five long answers, longer than any of the game.</summary>
    internal static PadScene Long()
    {
        var sentence = "I have heard of a stranger who walked away from the wreck in the mountains, and of those who look for him. ";
        var talk = Open(string.Concat(Enumerable.Repeat(sentence, 6)).Trim(), [.. Enumerable.Range(1, 5).Select(i => ($"Answer {i}: " + sentence + sentence.Trim(), Direct))]);
        (talk.Name, talk.Speaker, talk.Hero) = ("A stranger with a long description", (900, 480), (980, 420));
        talk.Driver.Wait(.5);
        return new("long talk", talk.Driver, () => string.Join(", ", talk.Chosen), () => { });
    }

    private static readonly (string, DialogOptionTransition)[] Three = [("Who are you?", Direct), ("Good evening.", Exit), ("Show me your goods.", Barter)];

    [TestMethod]
    public void The_answers_stand_in_the_order_of_the_talk_without_a_number_and_A_gives_the_one_in_focus()
    {
        var talk = Open("You are standing on my rope.", Three);
        CollectionAssert.AreEqual(new[] { "You are standing on my rope.", "Who are you?", "Good evening.", "Show me your goods." }, talk.Driver.Stack.Top.Elements().Select(element => element.Text).Where(text => text.Length > 0).ToArray());
        Assert.IsTrue(talk.Driver.Stack.Top.Elements().All(element => element.Detail.Length == 0));
        talk.Driver.Wait(.3).Press(DpadDown, DpadDown, A);
        CollectionAssert.AreEqual(new[] { 3 }, talk.Chosen);
        Assert.AreEqual("A Answer, B To the last answer", talk.Driver.Prompts);
    }

    [TestMethod]
    [DataRow(0, 0, 0)] // the rule of two quick presses, whatever the player set for the answers
    [DataRow(0, .2, 0)]
    [DataRow(0, .27, 1)]
    [DataRow(.25, .2, 0)]
    [DataRow(.25, .27, 1)]
    [DataRow(.5, .45, 0)]
    [DataRow(.5, .52, 1)]
    public void A_new_line_takes_no_answer_for_its_time(double wait, double after, int given)
    {
        var talk = Open("One.", Three);
        talk.AnswersWait = wait;
        talk.Driver.Wait(1);
        talk.OnChoose = _ => { talk.OnChoose = null; talk.Say("Two.", Three); };
        talk.Driver.Down(A).Up(A);
        if (after > 0) talk.Driver.Wait(after);
        talk.Driver.Quick(A);
        Assert.HasCount(1 + given, talk.Chosen);
    }

    [TestMethod]
    [DataRow(.25)]
    [DataRow(0)]
    public void A_press_from_before_the_line_gives_nothing_however_long_it_lasts(double wait)
    {
        var talk = Open("One.", Three);
        talk.AnswersWait = wait;
        talk.Driver.Wait(1);
        talk.OnChoose = _ => talk.Say("Two.", Three);
        talk.Driver.Down(A).Wait(1);
        Assert.HasCount(1, talk.Chosen);
        talk.Say("Three.", Three);
        talk.Driver.Up(A).Wait(.1).Down(A).Wait(1).Up(A);
        Assert.HasCount(wait > 0 ? 1 : 2, talk.Chosen, "a press in the wait does not count when it is over");
    }

    [TestMethod]
    public void Other_answers_to_the_same_line_wait_and_begin_at_the_first_one_too()
    {
        var talk = Open("One.", Three);
        talk.Driver.Wait(1).Press(DpadDown);
        talk.OnChoose = _ => talk.Offer(Three[1..]);
        talk.Driver.Press(A, A);
        CollectionAssert.AreEqual(new[] { 2 }, talk.Chosen);
        Assert.AreEqual("Good evening.", talk.Focused);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void The_press_that_closes_a_question_or_the_menu_over_a_talk_gives_no_answer_with_the_next_one(bool question)
    {
        var talk = Open("One.", Three);
        talk.Driver.Wait(1);
        var (stack, dialog) = (talk.Driver.Stack, PadPages.Of(Arcanum.World.InterfaceMode.Dialog));
        var over = question ? new TestPage(new("question", PadLayer.Row("go on", "Go on", A))) : talk.Menu;
        over.OnDo = _ => stack.Follow(dialog);
        stack.Follow(question ? dialog : PadPages.Menu, question ? over : null);
        talk.Driver.Wait(1).Press(A, A);
        CollectionAssert.AreEqual(new[] { "go on" }, over.Done);
        Assert.AreEqual(dialog, talk.Driver.Top);
        Assert.IsEmpty(talk.Chosen);
        talk.Driver.Wait(.3).Press(A);
        CollectionAssert.AreEqual(new[] { 1 }, talk.Chosen);
    }

    [TestMethod]
    public void The_prompt_of_A_goes_while_nothing_is_taken_and_a_new_line_begins_at_its_first_answer()
    {
        var talk = Open("One.", Three);
        Assert.AreEqual("B To the last answer", talk.Driver.Prompts);
        talk.Driver.Wait(.3).Press(DpadDown);
        talk.Say("Two.", Three);
        talk.Driver.Wait(0);
        Assert.AreEqual("Who are you?", talk.Focused);
        Assert.AreEqual("B To the last answer", talk.Driver.Prompts);
    }

    [TestMethod]
    [DataRow(1, Exit, Direct, Direct)]
    [DataRow(2, Exit, ScriptLine, Direct)]
    [DataRow(2, Direct, FinalLine, Barter)]
    [DataRow(3, Exit, Direct, Exit)]
    [DataRow(3, Direct, Direct, Direct)]
    [DataRow(3, Direct, WorldMap, Barter)]
    public void B_goes_to_the_last_answer_that_ends_the_talk_and_gives_none(int expected, params DialogOptionTransition[] leads)
    {
        var talk = Open("One.", [.. leads.Select((lead, i) => ($"answer {i + 1}", lead))]);
        talk.Driver.Wait(1).Press(B);
        Assert.AreEqual("answer " + expected, talk.Focused);
        Assert.AreEqual("A Answer", talk.Driver.Prompts, "at the answer it leads nowhere further");
        talk.Driver.Press(B, B);
        Assert.IsEmpty(talk.Chosen);
        Assert.AreEqual(0, talk.Left);
        talk.Driver.Press(A);
        CollectionAssert.AreEqual(new[] { expected }, talk.Chosen);
    }

    [TestMethod]
    public void An_answer_that_cannot_run_is_grey_and_neither_A_nor_B_takes_it()
    {
        var talk = Open("One.", Three);
        talk.Block(2);
        talk.Driver.Wait(1).Press(DpadDown, A);
        Assert.IsTrue(talk.Driver.Stack.Top.Elements().Single(element => element.Text == "Good evening.").Grey);
        Assert.IsEmpty(talk.Chosen);
        talk.Driver.Press(B);
        Assert.AreEqual("Show me your goods.", talk.Focused);
    }

    [TestMethod]
    public void A_talk_without_an_answer_can_be_closed()
    {
        foreach (var button in new[] { A, B })
        {
            var talk = Open("Nothing more.");
            talk.Driver.Wait(1);
            Assert.AreEqual("A Close, B Close", talk.Driver.Prompts);
            talk.Driver.Press(button);
            Assert.AreEqual(1, talk.Left);
        }
    }

    private static PadElement At(Talk talk, string id) => talk.Driver.Stack.Top.Elements().Single(element => element.Id == id);

    private static PadElement[] Given(Talk talk) => [.. talk.Driver.Stack.Top.Elements().Where(element => element.TakesFocus)];

    [TestMethod]
    public void The_line_stands_over_the_speaker_inside_the_edges_and_over_the_answers()
    {
        var talk = Open("You are standing on my rope.", Three);
        talk.Name = "Captain";
        (PadBox Ground, PadBox Line) Said((double, double)? at) { talk.Speaker = at; return (At(talk, "line ground").Box, At(talk, "line").Box); }
        var over = Said((900, 500));
        Assert.AreEqual(At(talk, "speaker").Box.Bottom + 26 * .45 / 2, over.Line.Y, .01, "the name is as far from the first row as the rows are from each other");
        Assert.AreEqual((900d, 500d), (over.Ground.CentreX, over.Ground.Bottom));
        Assert.IsTrue(PadPicture.Holds(over.Ground, over.Line) && PadPicture.Holds(over.Ground, At(talk, "speaker").Box) && At(talk, "speaker").Box.Bottom <= over.Line.Y, "the name stands over the line, both on one ground");
        Assert.AreEqual(40, Said((10, 500)).Line.X);
        Assert.AreEqual(1880, Said((1900, 500)).Line.Right);
        Assert.IsTrue(Said((900, 1000)).Ground.Bottom < Given(talk)[0].Box.Y);
        Said((900, 20));
        Assert.AreEqual(40, At(talk, "speaker").Box.Y, "a head at the upper edge lies under it");
        Said(null);
        Assert.AreEqual(90, At(talk, "speaker").Box.Y);
        talk.Name = null;
        Assert.IsFalse(talk.Driver.Stack.Top.Elements().Any(element => element.Id == "speaker"));
        Assert.AreEqual(90 + 26 * .45 / 2, At(talk, "line").Box.Y, .01);
    }

    [TestMethod]
    public void The_line_covers_neither_of_the_two_heads()
    {
        var talk = Open("You are standing on my rope.", Three);
        talk.Name = "Captain";
        (talk.Speaker, talk.Hero) = ((900, 500), (1000, 420));
        Assert.AreEqual((420d, 900d), (At(talk, "line ground").Box.Bottom, At(talk, "line ground").Box.CentreX), "over the higher one, at the one who speaks");
        talk.Hero = (1000, 560);
        Assert.AreEqual(500, At(talk, "line ground").Box.Bottom);
        talk.Hero = (1500, 200);
        Assert.AreEqual(500, At(talk, "line ground").Box.Bottom, "a hero beside it is in nobody's way");
        // Eight rows of the usual width reach from the edge over the head; wider ones do not.
        talk.Say(string.Concat(Enumerable.Repeat("That is either bad manners or an opening offer. ", 9)).Trim(), Three);
        (talk.Speaker, talk.Hero) = ((900, 300), (1000, 380));
        var wide = At(talk, "line ground").Box;
        Assert.IsTrue(wide.Bottom <= 300 && wide.Width > 920, $"{wide}");
        talk.Speaker = (900, 600); talk.Hero = (1000, 700);
        Assert.AreEqual(wide.Width, At(talk, "line ground").Box.Width, "the same line does not break anew when there is more room");
        // A line that no shape brings over the heads goes on with the right stick; only where the screen ends three rows lie over them.
        talk.Say(string.Concat(Enumerable.Repeat("That is either bad manners or an opening offer. ", 30)).Trim(), Three);
        (talk.Speaker, talk.Hero) = ((900, 420), (1000, 400));
        var cut = At(talk, "line ground").Box;
        Assert.IsTrue(cut.Bottom <= 400.01 && talk.Driver.Prompts.StartsWith("RS Read on", StringComparison.Ordinal), $"{cut}");
        (talk.Speaker, talk.Hero) = ((900, 100), (1000, 120));
        Assert.HasCount(3, At(talk, "line").Text.Split('\n'));
        talk.Say("One.", Three);
        Assert.IsLessThan(300, At(talk, "line ground").Box.Width, "the ground is as wide as what is said");
    }

    [TestMethod]
    public void The_talk_is_drawn_with_a_soft_ground_one_band_and_a_mark_at_the_answer_in_focus()
    {
        foreach (var theme in PadThemes.All)
        {
            var kit = PadKitTests.Kit(theme);
            var talk = Open("You are standing on my rope.", Three);
            (talk.Name, talk.Speaker) = ("Captain", (900, 500));
            talk.Block(2);
            talk.Driver.Wait(1);
            PadMark[] Marks() => [.. PadPicture.Draw(talk.Driver.Stack, GlyphFamily.Xbox, PadHoldMode.Hold, talk.Measure, kit)];
            string[] Own(PadMark[] marks) => [.. marks.Where(mark => mark.Kind == PadMarkKind.Part && !mark.Text.StartsWith("prompt", StringComparison.Ordinal) && !mark.Text.StartsWith("sign", StringComparison.Ordinal)).Select(mark => mark.Text)];
            PadMark Words(PadMark[] marks, string text) => marks.Single(mark => mark.Kind == PadMarkKind.Text && mark.Text == text);
            var marks = Marks();
            CollectionAssert.AreEqual(new[] { "band", "speech", "answer.off", "answer.focus" }, Own(marks));
            Assert.IsFalse(marks.Any(mark => mark.Kind is PadMarkKind.Fill or PadMarkKind.Frame or PadMarkKind.Dashes or PadMarkKind.Tail), "no frame, no plate, no tail");
            Assert.IsTrue(Words(marks, "Captain") is { Heavy: true } name && name.Colour == kit.Ink("speaker"));
            Assert.AreEqual(kit.Ink("speech"), Words(marks, "You are standing on my rope.").Colour);
            Assert.IsTrue(Words(marks, "Who are you?") is { Heavy: true, Edge: null } held && held.Colour == kit.Ink("answer.focus"), "light letters on a dark ground have no cut edge");
            Assert.AreEqual(kit.Ink("answer.grey"), Words(marks, "Good evening.").Colour);
            Assert.AreEqual(kit.Ink("answer"), Words(marks, "Show me your goods.").Colour);
            talk.Driver.Press(DpadDown);
            marks = Marks();
            CollectionAssert.AreEqual(new[] { "band", "speech", "answer.focus.off" }, Own(marks));
            Assert.AreEqual(kit.Ink("answer.focus.grey"), Words(marks, "Good evening.").Colour);
        }
    }

    [TestMethod]
    public void The_world_goes_up_behind_a_talk_until_five_short_answers_leave_the_speakers_free()
    {
        var talk = Open("You are standing on my rope.", [.. Enumerable.Range(1, 5).Select(i => ("answer " + i, Direct))]);
        talk.Name = "Captain";
        var band = At(talk, "band").Box.Y;
        var lift = PadTalkPage.Lift(feet: 700, overHead: 450, room: 1000);
        Assert.IsTrue(lift > 0 && 700 - lift <= band + 20, $"{700 - lift} over {band}");
        Assert.AreEqual(0, PadTalkPage.Lift(420, 300, 1000), "they stand high enough");
        Assert.AreEqual(30, PadTalkPage.Lift(700, 450, 30), "no further than the ground goes");
        Assert.AreEqual(260, PadTalkPage.Lift(1000, 900, 1000), "a speaker far away does not take the hero out of the view");
        // Three rows with the name still fit over the head.
        talk.Say("You are standing on my rope. That is either bad manners or an opening offer, and I have no patience for the first. Say it.", Three);
        talk.Speaker = (900, 450 - PadTalkPage.Lift(900, 450, 1000));
        Assert.AreEqual(talk.Speaker.Value.Y, At(talk, "line ground").Box.Bottom, .01);
        Assert.IsGreaterThanOrEqualTo(40d, At(talk, "speaker").Box.Y + .01);
        Assert.AreEqual(0, PadTalkPage.Lift(900, 100, 1000));
    }

    // Larger text breaks where the usual one does, so the answers do not climb over the two who talk.
    [TestMethod]
    [DataRow(1d, false), DataRow(1.25, false), DataRow(1.5, false), DataRow(1.5, true)]
    public void Answers_that_leave_the_speakers_free_do_so_at_every_size_of_the_text(double size, bool television) => TestLook.With(new(size, television), () =>
    {
        var talk = Open("You are standing on my rope. That is either bad manners or an opening offer, and I have no patience for the first.",
            [.. new[] { "I am looking for a passage up the river, and I can pay for it.", "Who asked about the gentleman with the grey case, and what did you tell them?", "What do you have to sell?", "Good evening, Captain.", "Goodbye." }.Select(text => (text, Direct))]);
        var lift = PadTalkPage.Lift(feet: 660, overHead: 480, room: 1000, talk.Look);
        talk.Speaker = (900, 480 - lift);
        var answers = talk.Driver.Stack.Top.Elements().Where(element => element.Kind == PadElementKind.Entry).ToArray();
        Assert.HasCount(5, answers);
        Assert.IsTrue(answers.All(answer => answer.Box.Height == answers[0].Box.Height), "one row each");
        Assert.IsLessThan(answers[0].Box.Y, 660 - lift);
    });

    [TestMethod]
    [DataRow(1d), DataRow(1.25), DataRow(1.5)]
    public void An_answer_that_breaks_once_more_beside_the_bar_is_whole(double size) => TestLook.With(new(size, false), () =>
    {
        // Letters of different widths, so that 16 units matter at every size.
        static double Font(string text, double size, bool heavy) => text.Sum(letter => letter switch { 'w' => .77, 'f' or 'r' or 't' or ' ' => .31, _ => .53 }) * size * (heavy ? 1.06 : 1);
        const double without = 1728 - 2 * PadPicture.Padding, beside = without - 16;
        // Three rows or more: a box of one row is high enough for two.
        double High(string text, double width) => PadPicture.TextHeight(text, width, 26 * size, true, Font);
        var texts = (from count in Enumerable.Range(1, 100) from first in Enumerable.Range(1, 12) select new string('w', first) + string.Concat(Enumerable.Repeat(" of stranger wreck", count))).ToArray();
        var text = texts.First(text => High(text, without) > 26 * size * 3 && High(text, beside) > High(text, without));
        var talk = Open(string.Concat(Enumerable.Repeat("I have heard of a stranger who walked away from the wreck in the mountains. ", 8)).Trim(), [.. Enumerable.Repeat((text, Direct), 6)]);
        talk.Font = Font;
        talk.Driver.Stack.Type = () => new(talk.Look, Font, GlyphFamily.Xbox);
        talk.Driver.Wait(.5);
        var page = talk.Driver.Stack.Top;
        foreach (var id in page.Elements().Where(element => element.TakesFocus).Select(element => element.Id).ToArray())
        {
            talk.Driver.Stack.SetFocus(id);
            talk.Driver.Wait(.02);
            var elements = talk.Driver.Stack.Elements(page);
            Assert.IsTrue(elements.Any(element => element.Id == "answers scroll"), "the answers do not all fit");
            var answer = elements.Single(element => element.Id == id);
            Assert.IsFalse(answer.Hidden, "the one in focus is in sight");
            Assert.AreEqual(beside, answer.Box.Width - 2 * PadPicture.Padding, "the width the answer is drawn in");
            Assert.AreEqual(26 * size, answer.TextSize, .01, "as large as its neighbours");
            Assert.IsFalse(PadPicture.Draw(talk.Driver.Stack, GlyphFamily.Xbox, PadHoldMode.Hold, Font).Any(mark => mark.Text.EndsWith('…')), "the answer is cut");
        }
    });

    [TestMethod]
    public void What_an_answer_leads_to_stands_beside_it_and_what_was_asked_is_quieter_only_when_the_player_wants_it()
    {
        foreach (var theme in PadThemes.All)
        {
            var kit = PadKitTests.Kit(theme);
            var talk = Open("One.", [.. Three, ("Not today.", Trainer)]);
            talk.Block(4);
            talk.Driver.Wait(1);
            PadMark[] Words() => [.. PadPicture.Draw(talk.Driver.Stack, GlyphFamily.Xbox, PadHoldMode.Hold, talk.Measure, kit).Where(mark => mark.Kind == PadMarkKind.Text)];
            PadMark One(string text) => Words().Single(mark => mark.Text == text);
            Assert.IsTrue(Given(talk).All(answer => answer.Detail.Length == 0 && answer.Role == "answer"));
            talk.Driver.Press(A);
            CollectionAssert.AreEqual(new[] { 1 }, talk.Chosen);
            talk.Driver.Wait(.3).Press(DpadDown);
            Assert.AreEqual(kit.Ink("answer"), One("Who are you?").Colour, "asked, but the option is off");

            talk.AnswersLead = true;
            CollectionAssert.AreEqual(new[] { "", "ends the talk", "trade", "not now" }, Given(talk).Select(answer => answer.Detail).ToArray());
            Assert.AreEqual(kit.Ink("dim"), One("Who are you?").Colour, "asked already");
            Assert.AreEqual(kit.Ink("answer"), One("Show me your goods.").Colour);
            Assert.IsTrue(One("ends the talk") is { Heavy: false, Size: 22 } held && held.Colour == kit.Ink("dim"), "quiet in focus too");
            Assert.AreEqual(kit.Ink("off"), One("not now").Colour);
            talk.Driver.Press(DpadUp);
            Assert.AreEqual(kit.Ink("answer.focus"), One("Who are you?").Colour, "the one in focus is as bright as any");

            talk.Say("Two.", Three);
            Assert.AreEqual(kit.Ink("answer"), One("Good evening.").Colour);
            talk.Converse();
            Assert.IsTrue(Given(talk).All(answer => answer.Role == "answer"), "another talk begins anew");
        }
    }

    [TestMethod]
    public void A_new_line_comes_up_within_a_moment_and_the_first_one_of_a_talk_stands_there()
    {
        var talk = Open("One.", Three);
        talk.Name = "Captain";
        Assert.AreEqual(1, At(talk, "line").Strength);
        var rests = At(talk, "line").Box.Y;
        talk.Say("Two.", Three);
        var (ground, comes) = (At(talk, "line ground"), At(talk, "line"));
        Assert.IsTrue(comes is { Strength: .55 } && At(talk, "speaker").Strength == .55 && comes.Box.Y == rests + 8 && ground.Strength == 1, $"{comes}");
        Assert.IsTrue(PadPicture.Draw(talk.Driver.Stack, GlyphFamily.Xbox, PadHoldMode.Hold, talk.Measure).Single(mark => mark.Text == "Two.").Strength == .55, "the canvas is told");
        talk.Driver.Wait(.05);
        Assert.IsTrue(At(talk, "line") is var half && half.Strength is > .55 and < 1 && half.Box.Y < comes.Box.Y);
        talk.Driver.Wait(.1);
        Assert.AreEqual((1d, rests), (At(talk, "line").Strength, At(talk, "line").Box.Y));
        talk.Offer(Three[1..]);
        Assert.AreEqual(1, At(talk, "line").Strength, "other answers to the same line");
        talk.Converse();
        talk.Say("Three.", Three);
        Assert.AreEqual(1, At(talk, "line").Strength, "another talk");
    }

    [TestMethod]
    [DataRow(1d, false), DataRow(1d, true), DataRow(1.5, false), DataRow(1.5, true)]
    public void A_line_that_goes_on_tells_it_and_its_bar_stays_out_of_the_margin(double size, bool television) => TestLook.With(new(size, television), () =>
    {
        var talk = Open("One.", Three);
        Assert.IsFalse(talk.Driver.Prompts.Contains("Read on", StringComparison.Ordinal));
        talk.Say(string.Concat(Enumerable.Repeat("I have heard of a stranger who walked away from the wreck in the mountains. ", 60)).Trim(), Three);
        foreach (var x in new[] { 20d, 960, 1900 })
        {
            talk.Speaker = (x, 500);
            var (bar, line) = (At(talk, "line scroll").Box, At(talk, "line").Box);
            Assert.IsTrue(line.X >= talk.Look.Side && bar.X >= line.Right && bar.Right <= PadPicture.Width - talk.Look.Side, $"{line} {bar}");
        }
        talk.Driver.Wait(.3);
        Assert.AreEqual("RS Read on, A Answer, B To the last answer", talk.Driver.Prompts);
    });

    [TestMethod]
    public void A_line_takes_its_shape_anew_when_the_size_of_the_text_changes()
    {
        var talk = Open("One.", Three);
        talk.Say(string.Concat(Enumerable.Repeat("That is either bad manners or an opening offer. ", 7)).Trim(), Three);
        (talk.Name, talk.Speaker, talk.Hero) = ("Captain", (900, 420), (1000, 460));
        var usual = At(talk, "line ground").Box;
        TestLook.With(new(1.5, false), () => Assert.IsGreaterThan(usual.Width * 1.5, At(talk, "line ground").Box.Width, "larger text needs wider rows over the head"));
        Assert.AreEqual(usual, At(talk, "line ground").Box, "and the usual one has its own shape back");
    }

    [TestMethod]
    public void A_line_read_to_its_end_has_full_rows_when_there_is_more_room()
    {
        var talk = Open("One.", Three);
        talk.Say(string.Concat(Enumerable.Repeat("That is either bad manners or an opening offer. ", 30)).Trim(), Three);
        (talk.Name, talk.Speaker, talk.Hero) = ("Captain", (900, 420), (1000, 460));
        int Rows() => At(talk, "line").Text.Split('\n').Length;
        var usual = Rows();
        TestLook.With(new(1.5, false), () =>
        {
            At(talk, "line");
            for (var i = 0; i < 100; i++) ((IPadPage)talk.Driver.Stack.Top).Watch(new() { RightStick = new(0, 1) }, .1);
            Assert.IsTrue(At(talk, "line").Text.EndsWith("offer.", StringComparison.Ordinal), "at its end");
        });
        Assert.AreEqual(usual, Rows(), "the end of the line, as many rows as there is room for");
        var bar = At(talk, "line scroll");
        Assert.IsTrue(At(talk, "line").Text.EndsWith("offer.", StringComparison.Ordinal) && bar.Thumb.Bottom <= bar.Box.Bottom + .01, $"{bar.Thumb} in {bar.Box}");
    }

    [TestMethod]
    [DataRow(1d), DataRow(2 / 3d), DataRow(2d)]
    public void The_line_stands_still_while_the_world_goes_up_behind_it_and_back(double scale)
    {
        // Pixels: the head is 500 down the view before the world moves, and it has to go 180 up.
        var (glide, at, moved, places) = (new PadTalkGlide(), 0d, 0, new HashSet<double>());
        glide.Rest(1);
        for (var frame = 1; frame <= 120; frame++)
        {
            var before = at;
            at = glide.Go(1 + frame / 60d, at, 180, scale);
            if (at != before) moved++;
            Assert.IsLessThanOrEqualTo(Math.Ceiling(PadTalkGlide.Speed * scale / 60) + .01, at - before);
            places.Add(500 - at - glide.ToGo);
        }
        Assert.IsTrue(moved > 5 && at == 180 && glide.ToGo == 0, $"{moved} frames to {at}");
        CollectionAssert.AreEqual(new[] { 320d }, places.ToArray(), "one place for the line in every frame");
        Assert.AreEqual(180, glide.Go(4, at, 181, scale), "the last pixel may waver");
        Assert.IsTrue(glide.Go(5, at, 0, scale) is > 0 and < 180 && glide.ToGo < 0, "a long frame is no jump");
        glide.Rest(6);
        Assert.AreEqual(0, glide.ToGo);
    }

    [TestMethod]
    public void The_talk_keeps_the_sizes_of_the_rules()
    {
        var talk = Open("You are standing on my rope.", Three);
        (talk.Name, talk.Speaker) = ("Captain", (900, 500));
        talk.Driver.Wait(1);
        Assert.IsEmpty(PadLayerCheck.Faults(talk.Driver.Stack.Top));
    }

    /// <summary>Opt-in (<c>DAT_ROOT</c>, the game folder): each line of the installed talks with the five longest of the answers that follow it, more than any talk can offer at once. Only counts and sizes are compared.</summary>
    [TestMethod, TestCategory("RealData"), TestCategory("DlgRealData")]
    public void Every_installed_line_and_its_answers_fit_whole()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Fail("DAT_ROOT is required for the opt-in check of the talks; this is not a synthetic pass.");
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var (talk, lines, longest, answer, faults) = (Open("One.", Three), 0, 0, 0, new List<string>());
        talk.Name = "A stranger with a long description";
        void Check(string where, string line, List<string> answers)
        {
            talk.AnswersLead = lines % 2 == 1;
            talk.Say(line, [.. answers.OrderByDescending(text => text.Length).Take(5).Select(text => (text, lines % 2 == 1 ? Exit : Direct))]);
            (lines, longest, answer) = (lines + 1, Math.Max(longest, line.Length), Math.Max(answer, answers.Select(text => text.Length).DefaultIfEmpty().Max()));
            var elements = talk.Driver.Stack.Top.Elements();
            var marks = PadPicture.Draw(talk.Driver.Stack, GlyphFamily.Xbox, PadHoldMode.Hold, talk.Measure);
            if (marks.Any(mark => mark.Text.EndsWith('…') && !line.EndsWith('…') && !answers.Any(text => text.EndsWith('…')))) faults.Add(where + " is cut: " + marks.First(mark => mark.Text.EndsWith('…')).Text.Length + " of " + line.Length + ", longest word " + line.Split(' ').Max(word => word.Length));
            if (elements.Any(element => element.Kind != PadElementKind.Panel && (element.Box.Y < 40 || element.Box.Bottom > 962)) || elements.FirstOrDefault(element => element.Id == "line") is { } said && elements.Any(element => element.TakesFocus && element.Box.Y < said.Box.Bottom)) faults.Add(where + " overlaps");
            // One line of an unhappy voice is a single word of a hundred letters, which stays smaller.
            if (line.Split(' ').Max(word => word.Length) < 80) PadTextSizeTests.Larger(talk.Driver, where, faults, everyFocus: true);
        }
        // Half of them with what the answers lead to beside them, which makes them narrower.
        foreach (var key in stack.Keys().Where(key => key.EndsWith(".dlg", StringComparison.Ordinal)))
        {
            var (line, where, answers) = ((string?)null, "", new List<string>());
            foreach (var record in DlgReader.Read(stack.Read(stack.Resolve(key).Winner!).Bytes!, new DlgReaderOptions { Mode = DlgReadMode.Original }).Records.OrderBy(record => record.Id))
            {
                var text = Encoding.Latin1.GetString(record.Text.Bytes.ToArray());
                if (record.Role == DlgRecordRole.Player) { answers.Add(text); continue; }
                if (line is not null) Check(where, line, answers);
                // The other text of a line is the one said to a woman.
                var other = Encoding.Latin1.GetString(record.AlternateText.Bytes.ToArray());
                (line, where, answers) = (other.Length > text.Length ? other : text, $"{key} {record.Id}", []);
            }
            if (line is not null) Check(where, line, answers);
        }
        Console.WriteLine($"lines={lines} longest line={longest} longest answer={answer} faults={faults.Count}");
        Assert.IsGreaterThan(10_000, lines);
        Assert.IsEmpty(faults, string.Join("; ", faults.Take(8)));
    }
}
