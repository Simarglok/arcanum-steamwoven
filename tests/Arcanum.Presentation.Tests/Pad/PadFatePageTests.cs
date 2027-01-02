using Arcanum.Presentation.Pad;
using Arcanum.Simulation.Character;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Input.ControllerButtons;

namespace Arcanum.Presentation.Tests.Pad;

/// <summary>The page of the fate points over the real rules, by the simulated pad.</summary>
[TestClass]
public sealed class PadFatePageTests
{
    private sealed class Hero : IPadFatePort
    {
        public PadPageFrameTests.Game Game { get; } = new() { Window = PadPageFrame.ScreenOf(PadTab.Fate) };
        public FateState State = new(2, 0);
        public List<FateStatus> Done { get; } = [];
        public Action<bool> Ask { get; set; } = _ => { };
        private readonly AreaFateTexts _texts = AreaFateTexts.Project("test");
        public FateState? Fate => Game.Window == PadPageFrame.ScreenOf(PadTab.Fate) ? State : null;
        public string FateName(FateKind kind) => _texts.Line((int)kind);
        public void PressFate(FateKind kind)
        {
            var change = FateRules.IsArmed(State, kind) ? FateRules.Undo(State, kind) : FateRules.Arm(State, kind);
            Done.Add(change.Status);
            State = change.After;
        }
        public void AskHealing(bool open) => Ask(open);
        public double Measure(string text, double size, bool heavy) => Game.Measure(text, size, heavy);
    }

    private static (Hero Hero, PadFatePage Page, PadStack Stack, PadDriver Pad) Open()
    {
        var hero = new Hero();
        var frame = new PadPageFrame(hero.Game);
        PadStack stack = null!;
        var page = new PadFatePage(hero, frame, () => stack.Held(PadPageFrame.ScreenOf(PadTab.Fate)));
        stack = new(PadOriginalPage.Pages(() => { }, frame, page)) { OpenPages = frame.Open };
        // As the client does it (ViewerPad.Ask).
        hero.Ask = open => { if (!open) { stack.Close(page.Question.Layer.Id); return; } stack.Open(page.Question); stack.SetFocus(PadQuestionPage.Second); };
        stack.Follow(frame.Screen(hero.Game.Window));
        return (hero, page, stack, new PadDriver(stack).Wait(.05));
    }

    /// <summary>The list, the list with a kind that waits, and the question before the healing (<see cref="PadTwiceTests"/>).</summary>
    internal static IEnumerable<Func<PadScene>> Scenes()
    {
        PadScene Scene(string name, Action<PadDriver> first)
        {
            var (hero, _, _, pad) = Open();
            first(pad); pad.Wait(.5);
            return new("fate, " + name, pad, () => $"{hero.State} {string.Join(",", hero.Done)} {string.Join(",", hero.Game.Asked)}", () => { });
        }
        yield return () => Scene("nothing called", _ => { });
        yield return () => Scene("one waits", pad => pad.Press(DpadDown, A));
        yield return () => Scene("the healing", pad => pad.Press(A));
    }

    private static PadElement The(PadFatePage page, string id) => page.Elements().Single(element => element.Id == id);
    private static string Left(PadFatePage page) => The(page, "points").Text["Fate points left: ".Length..];
    private static string Waiting(PadFatePage page) => The(page, "waiting").Text;

    [TestMethod]
    public void The_twelve_kinds_stand_at_once_each_with_its_own_text()
    {
        var (_, page, stack, pad) = Open();
        var rows = page.Elements().Where(element => element.List is not null).ToArray();
        Assert.HasCount(FateRules.KindCount, rows);
        Assert.IsFalse(rows.Any(row => row.Hidden), "none is out of sight");
        var texts = new HashSet<string>();
        for (var i = 0; i < rows.Length; i++)
        {
            Assert.AreEqual(rows[i].Id, stack.Focus);
            Assert.AreEqual(rows[i].Text, The(page, "open title").Text);
            var text = The(page, "open text");
            Assert.IsLessThanOrEqualTo(text.Box.Height + .01, PadPicture.TextHeight(text.Text, text.Box.Width, text.TextSize, false, new PadPageFrameTests.Game().Measure));
            texts.Add(text.Text);
            Assert.IsFalse(PadPicture.Draw(stack, Arcanum.Input.GlyphFamily.Xbox, Arcanum.Input.PadHoldMode.Hold, new PadPageFrameTests.Game().Measure).Any(mark => mark.Text.EndsWith('…')), text.Text);
            pad.Press(DpadDown);
        }
        Assert.HasCount(FateRules.KindCount, texts);
        Assert.IsEmpty(PadLayerCheck.Faults(page));
    }

    [TestMethod]
    public void A_calls_a_kind_and_takes_it_back()
    {
        var (hero, page, _, pad) = Open();
        pad.Press(DpadDown, DpadDown);
        Assert.AreEqual("A Call, B Back", pad.Prompts);
        pad.Press(A);
        Assert.AreEqual((new FateState(1, FateRules.Mask(FateKind.CriticalHit)), "1", "Waiting: Critical hit"), (hero.State, Left(page), Waiting(page)));
        Assert.AreEqual(("waits", (PadColour?)PadPicture.Blue), (The(page, "fate 2").Detail, The(page, "fate 2").Ink));
        Assert.AreEqual("A Take back, B Back", pad.Prompts);
        pad.Press(A);
        Assert.AreEqual((new FateState(2, 0), "Waiting: nothing"), (hero.State, Waiting(page)));
    }

    [TestMethod]
    public void Each_point_has_a_lamp_and_what_was_given_away_a_dark_one()
    {
        var (hero, page, _, pad) = Open();
        string Lamps() => string.Join("", page.Elements().Where(element => element.Kind == PadElementKind.Gauge).Select(lamp => lamp.Part == 1 ? "*" : "-"));
        Assert.AreEqual(("**", "None is given away"), (Lamps(), The(page, "given").Text));
        pad.Press(DpadDown, A);
        Assert.AreEqual(("*-", "1 given to what waits", "waits for its moment"), (Lamps(), The(page, "given").Text, The(page, "state").Detail));
        pad.Press(DpadDown, A, DpadDown);
        Assert.AreEqual(("--", "2 given to what waits", "needs a fate point"), (Lamps(), The(page, "given").Text, The(page, "state").Detail));
        hero.State = new(40, 0);
        Assert.AreEqual(12, Lamps().Length, "the number says it where there are too many");
        Assert.IsEmpty(PadLayerCheck.Faults(page));
        hero.State = new(0, 0);
        Assert.AreEqual("", Lamps());
    }

    [TestMethod]
    [DataRow(1.25)]
    [DataRow(1.5)]
    public void With_larger_text_the_lamps_stay_in_one_line_each_in_its_own_light(double size) => TestLook.With(new(size, false), () =>
    {
        var (_, page, stack, pad) = Open();
        stack.Type = () => new(new(size, false), PadTextSizeTests.Measure, Arcanum.Input.GlyphFamily.Xbox);
        pad.Press(DpadDown, A);
        var shown = stack.Elements(page);
        var lamps = shown.Where(element => element.Kind == PadElementKind.Gauge).ToArray();
        Assert.HasCount(2, lamps);
        Assert.HasCount(1, lamps.Select(lamp => lamp.Box.Y).Distinct());
        var light = shown.Single(element => element.Role == "lamp.large.light");
        Assert.AreEqual((lamps[0].Box.CentreX, lamps[0].Box.CentreY), (light.Box.CentreX, light.Box.CentreY));
    });

    [TestMethod]
    public void Without_a_point_only_what_waits_can_be_taken_back()
    {
        var (hero, page, _, pad) = Open();
        pad.Press(DpadDown, A, DpadDown, A);
        Assert.AreEqual(0, hero.State.Points);
        Assert.AreEqual("0,3,4,5,6,7,8,9,10,11", string.Join(",", page.Elements().Where(element => element.List is not null && element.Grey).Select(row => row.Id["fate ".Length..])));
        pad.Press(DpadDown);
        Assert.AreEqual("B Back", pad.Prompts);
        pad.Press(A, DpadUp, A);
        Assert.AreEqual("Armed,Armed,Undone", string.Join(",", hero.Done));
    }

    [TestMethod]
    public void The_healing_asks_first_and_opens_on_the_harmless_answer_each_time()
    {
        var (hero, page, stack, pad) = Open();
        Assert.AreEqual("A Heal, B Back", pad.Prompts);
        foreach (var leave in new[] { A, B })
        {
            pad.Press(A);
            Assert.AreEqual((page.Question, PadQuestionPage.Second), ((PadQuestionPage)stack.Top, stack.Focus));
            Assert.IsEmpty(PadLayerCheck.Faults(page.Question));
            pad.Press(leave);
            Assert.AreSame(page, stack.Top);
        }
        pad.Press(A, DpadLeft, B);
        Assert.IsEmpty(hero.Done, "nothing was spent");
        pad.Press(A, DpadLeft, A);
        Assert.AreEqual((FateStatus.UsedAtOnce, new FateState(1, 0)), (hero.Done.Single(), hero.State));
        Assert.AreSame(page, stack.Top);
    }

    [TestMethod]
    public void B_leaves_the_page_and_a_window_that_closes_takes_the_question_along()
    {
        var (hero, page, stack, pad) = Open();
        pad.Press(A);
        hero.Game.Window = PadLayer.World; stack.Follow(PadLayer.World);
        Assert.IsFalse(stack.Layers.Contains(page.Question));
        Assert.IsFalse(page.Question.Asked);
        hero.Game.Window = PadPageFrame.ScreenOf(PadTab.Fate); stack.Follow(hero.Game.Window); pad.Wait(.05).Press(B);
        Assert.AreEqual("close Fate", hero.Game.Asked[^1]);
    }
}
