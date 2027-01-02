using Arcanum.Data.Area;
using Arcanum.Input;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Skills;
using Arcanum.World;

namespace Arcanum.Presentation.Tests.Pad;

/// <summary>The choice of a target played by a simulated pad: the D-pad, the mark, A, B and the party's sparing, over the real choice (<see cref="PadChoice"/>).</summary>
[TestClass]
public sealed class PadChoicePageTests
{
    private static AreaObjectKey Key(int index) => new(new string('a', 64), 1, AreaSourceKind.Mobile, 1, index, index * 100L, new string('b', 64), 100);

    private sealed class Port : IPadChoicePort
    {
        public readonly List<string> Done = [];
        public readonly PadChoice Choice = new();
        public bool Ringed, Open = true, Ground = true, Things = true;
        public bool? Spares;
        public PadTargetWord Word = new("Cast", true);
        public List<(string, string)> Lines = [("Resisted", "35%")];
        public List<PadBox> Area = [new(900, 500, 160, 80)];

        public PadChoiceView? View => !Open ? null : new("Harm", "a target", Word, Shown(), Area)
        {
            Ground = Ground, Things = Things, Others = Choice.Things.Count > 1 || Choice.Aim.Mark is not null && Things, OnGround = Choice.Aim.Mark is not null, SparesParty = Spares,
        };
        private PadWorldTarget? Shown() => Choice.Aim.None ? null : new(Choice.Aim.Thing?.Key ?? Key(99), Choice.Aim.Thing?.Name ?? "The ground", Lines, new(930, 460, 60, 130), new(910, 560, 100, 50)) { Ringed = Ringed };
        public IReadOnlyList<PadBox> KeepInView => [];
        public PadBox Free => new(96, 54, 1728, 912);
        public IReadOnlyList<PadBox> Hud => TestLook.Hud;
        public GlyphFamily Family => TestLook.Family;
        public double Measure(string text, double size, bool heavy) => text.Length * size * .5 * TestLook.Now.Text;
        public PadLook Look => TestLook.Now;
        public void Step(int by) { Choice.Step(by); Done.Add("step " + by); }
        public void MoveMark(NeighborDirection to) { Choice.MoveMark(PadTarget.Vector(to), (0, 0), _ => true); Done.Add("mark " + Choice.Aim.Mark); }
        public bool PointAt(double x, double y) { Done.Add($"point {x},{y}"); return x < 500; }
        public void Press() => Done.Add("press " + (Choice.Aim.Thing?.Name ?? Choice.Aim.Mark.ToString()));
        public void SpareParty(bool on) { Spares = on; Done.Add("spare " + on); }
        public void Leave() { Open = false; Done.Add("leave"); }
    }

    [TestMethod]
    public void A_finger_means_a_place_and_does_it_when_the_game_says_so()
    {
        var (port, _, pad) = Opened();
        var finger = new PadFinger(pad);
        finger.Tap(700, 300);
        CollectionAssert.AreEqual(new[] { "point 700,300" }, port.Done);
        finger.Tap(300, 300);
        CollectionAssert.AreEqual(new[] { "point 700,300", "point 300,300", "press Wolf" }, port.Done);
    }

    private static (Port Port, PadChoicePage Page, PadDriver Pad) Opened(Action<Port>? change = null)
    {
        var port = new Port();
        port.Choice.Open([new(Key(1), "Wolf", (4, 0), 4, PadChoiceSide.Foe), new(Key(2), "Virgil", (1, 0), 1, PadChoiceSide.Friend), new(null, "Myself", (0, 0), 0, PadChoiceSide.Myself)], PadChoiceSide.Foe, null, null);
        change?.Invoke(port);
        var page = new PadChoicePage(port);
        var stack = new PadStack(PadOriginalPage.Pages(() => { }, null, page));
        stack.Follow(PadPages.Choice);
        return (port, page, new PadDriver(stack).Wait(.1));
    }

    /// <summary>The open choice with the word of A, and with the spared party where a spell knows one.</summary>
    internal static PadStack Stack(string act, bool? spares) => Opened(port => (port.Word, port.Spares) = (new(act, true), spares)).Pad.Stack;

    internal static IEnumerable<Func<PadScene>> Scenes()
    {
        static PadScene Scene(string name, Action<Port>? change)
        {
            var (port, _, pad) = Opened(change);
            pad.Wait(.5);
            return new(name, pad, () => string.Join(", ", port.Done), () => { });
        }
        yield return () => Scene("choice of a target", null);
        yield return () => Scene("choice of a place", port => { port.Things = false; port.Choice.Open([], PadChoiceSide.Other, null, (5, 5)); });
    }

    [TestMethod]
    public void The_dpad_goes_through_the_targets_A_acts_and_the_choice_stays_open()
    {
        var (port, page, pad) = Opened();
        Assert.IsTrue(pad.Stack.Top == page && pad.Stack.ShowsHud);
        StringAssert.StartsWith(pad.Prompts, "A Cast");
        StringAssert.Contains(pad.Prompts, "B Back");
        pad.Press(ControllerButtons.A, ControllerButtons.DpadRight, ControllerButtons.DpadRight, ControllerButtons.A, ControllerButtons.DpadLeft, ControllerButtons.A);
        CollectionAssert.AreEqual(new[] { "press Wolf", "step 1", "step 1", "press Myself", "step -1", "press Virgil" }, port.Done);
        Assert.IsTrue(pad.Stack.Top == page, "nothing but the game closes it");
        pad.Press(ControllerButtons.B);
        Assert.AreEqual("leave", port.Done[^1]);
    }

    [TestMethod]
    public void The_stick_moves_the_mark_one_cell_a_push_and_on_while_it_is_held()
    {
        var (port, _, pad) = Opened();
        pad.Stick(1, 0).Wait(.05).Stick(0, 0).Wait(.05);
        CollectionAssert.AreEqual(new[] { "mark (3, 1)" }, port.Done, "right on the screen is x-1, y+1");
        pad.Stick(.7, -.7).Wait(.05).Stick(0, 0).Wait(.05);
        Assert.AreEqual("mark (2, 1)", port.Done[^1], "between two sides of the pad lies one cell too");
        pad.Stick(0, 1).Wait(1).Stick(0, 0).Wait(.05);
        Assert.IsTrue(port.Done.Count is > 5 and < 20, "held it goes on: " + port.Done.Count);
        Assert.IsNull(pad.Stack.Focus);
        pad.Press(ControllerButtons.DpadRight, ControllerButtons.A);
        Assert.AreEqual("press Wolf", port.Done[^1], "and the D-pad leads back to the targets");
    }

    // The stick that walked the hero to the choice must not move the mark of it.
    [TestMethod]
    public void A_stick_held_while_the_choice_opens_moves_nothing_until_it_was_let_go()
    {
        var (port, _, pad) = Opened();
        pad.Stack.Follow(PadLayer.World);
        pad.Stick(1, 0).Wait(.2);
        pad.Stack.Follow(PadPages.Choice);
        pad.Wait(1);
        Assert.AreEqual(0, port.Done.Count, string.Join(",", port.Done));
        pad.Stick(0, 0).Wait(.05).Stick(1, 0).Wait(.05);
        Assert.AreEqual(1, port.Done.Count);
    }

    [TestMethod]
    public void Without_ground_the_stick_goes_through_the_targets_and_without_targets_the_dpad_moves_the_mark()
    {
        var (port, _, pad) = Opened(port => port.Ground = false);
        pad.Stick(1, 0).Wait(.05).Stick(0, 0).Wait(.05).Stick(-1, 0).Wait(.05).Stick(0, 0).Wait(.05);
        CollectionAssert.AreEqual(new[] { "step 1", "step -1" }, port.Done);
        (port, _, pad) = Opened(port => { port.Things = false; port.Choice.Open([], PadChoiceSide.Foe, null, (10, 10)); });
        pad.Press(ControllerButtons.DpadRight, ControllerButtons.DpadUp, ControllerButtons.DpadLeft, ControllerButtons.DpadDown, ControllerButtons.A);
        CollectionAssert.AreEqual(new[] { "mark (9, 11)", "mark (8, 10)", "mark (9, 9)", "mark (10, 10)", "press (10, 10)" }, port.Done);
    }

    [TestMethod]
    public void LB_spares_the_party_only_where_the_game_knows_that()
    {
        var (port, _, pad) = Opened(port => port.Spares = true);
        StringAssert.Contains(pad.Prompts, "LB Strike the party too");
        pad.Press(ControllerButtons.LB);
        StringAssert.Contains(pad.Prompts, "LB Spare the party");
        pad.Press(ControllerButtons.LB);
        CollectionAssert.AreEqual(new[] { "spare False", "spare True" }, port.Done);
        (port, _, pad) = Opened();
        Assert.IsFalse(pad.Prompts.Contains("LB"), pad.Prompts);
        pad.Press(ControllerButtons.LB);
        Assert.AreEqual(0, port.Done.Count);
    }

    // The pad's word is a hint: a press goes to the game even where it says no, and the game answers.
    [TestMethod]
    public void A_is_never_kept_back_by_the_page()
    {
        var (port, page, pad) = Opened(port => { port.Word = new("Not now", false); port.Lines = [("", "Too far")]; });
        pad.Press(ControllerButtons.A);
        CollectionAssert.AreEqual(new[] { "press Wolf" }, port.Done);
        var word = page.Elements().Single(element => element.Id == "word");
        Assert.IsTrue(word.Grey && word.Button == ControllerButtons.None);
        port.Choice.Open([], PadChoiceSide.Other, null, null);
        Assert.IsFalse(page.Can(PadChoicePage.Act, null), "nothing is meant");
    }

    [TestMethod]
    public void Where_the_world_draws_the_originals_rings_the_page_draws_none()
    {
        var (_, page, _) = Opened(port => port.Ringed = true);
        Assert.IsFalse(page.Elements().Any(element => element.Kind == PadElementKind.Ring));
        Assert.IsTrue(page.Elements().Any(element => element.Id == "name"), "the plate stays");
    }

    [TestMethod]
    public void The_page_keeps_the_rules_of_the_pads_interface()
    {
        foreach (var spares in new bool?[] { null, true, false })
            foreach (var (things, ground) in new[] { (true, true), (true, false), (false, true) })
            {
                var (_, page, _) = Opened(port => { (port.Spares, port.Things, port.Ground) = (spares, things, ground); if (!things) port.Choice.Open([], PadChoiceSide.Foe, null, (10, 10)); });
                Assert.AreEqual("", string.Join("; ", PadLayerCheck.Faults(page)));
                var elements = page.Elements();
                Assert.AreEqual(things, elements.Any(element => element.Kind == PadElementKind.Ring), "a ring goes around a thing, not around a cell");
                Assert.AreEqual("Harm: a target", elements.Single(element => element.Id == "asks").Text);
                Assert.IsTrue(elements[0].Kind == PadElementKind.Ground, "the ground lies under the rest");
            }
    }

    [TestMethod]
    public void The_chance_is_told_in_the_words_of_what_it_counts()
    {
        Assert.AreEqual(("Chance", "62%"), PadChoicePage.ChanceLine(new(ActionChanceWord.Percent, 62)));
        Assert.AreEqual(("Chance", "sure"), PadChoicePage.ChanceLine(new(ActionChanceWord.Sure)));
        Assert.AreEqual(("Chance", "too hard"), PadChoicePage.ChanceLine(new(ActionChanceWord.TooHard)));
        Assert.IsNull(PadChoicePage.ChanceLine(null));
        Assert.AreEqual(("Resisted", "35%"), PadChoicePage.ResistLine(new(ActionChanceWord.Percent, 35), harms: true));
        Assert.AreEqual(("Resisted in part", "35%"), PadChoicePage.ResistLine(new(ActionChanceWord.Percent, 35, InPart: true), harms: true));
        Assert.AreEqual(("Resisted", "never"), PadChoicePage.ResistLine(new(ActionChanceWord.Never), harms: true));
        Assert.IsNull(PadChoicePage.ResistLine(new(ActionChanceWord.Never), harms: false), "nobody resists being healed");
    }

    [TestMethod]
    public void A_warning_is_the_answer_the_cast_would_give()
    {
        Assert.IsNull(PadChoicePage.Warning(new(SpellCastAttemptOutcome.Started)));
        Assert.AreEqual("Not enough strength for it", PadChoicePage.Warning(new(SpellCastAttemptOutcome.CannotAfford)));
        Assert.AreEqual("No clear line", PadChoicePage.Warning(new(SpellCastAttemptOutcome.NoLineOfFire)));
        Assert.AreEqual("No clear line", PadChoicePage.Warning(new(SpellCastAttemptOutcome.Refused, SpellInvocationRefusal.NoLineOfFire)));
        Assert.AreEqual(PadChoicePage.TooFar, PadChoicePage.Warning(new(SpellCastAttemptOutcome.Refused, SpellInvocationRefusal.OutOfRange)));
        Assert.AreEqual("It would fail there", PadChoicePage.Warning(new(SpellCastAttemptOutcome.Refused, SpellInvocationRefusal.None)));
        foreach (var why in Enum.GetValues<GameSessionFailure>()) Assert.IsTrue(PadChoicePage.Refused(why).Length is > 0 and < 32, why.ToString());
    }

    [TestMethod]
    public void The_box_around_boxes_holds_them_all()
    {
        Assert.AreEqual(new PadBox(10, 5, 90, 65), PadBox.Around([new(10, 20, 30, 50), new(60, 5, 40, 10)]));
        Assert.AreEqual(default, PadBox.Around([]));
    }
}
