using Arcanum.Input;
using Arcanum.Presentation.Pad;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using static Arcanum.Input.ControllerButtons;

namespace Arcanum.Presentation.Tests.Pad;

/// <summary>The page of the hero's turn played by a simulated pad: its buttons, the question at the end of the turn, and what a press that is not meant for it does.</summary>
[TestClass]
public sealed class PadTurnPageTests
{
    private const double Settled = PadTurnPage.Settles + .05;

    internal static PadTurnView Foe => new(8, new("Attack", true), new(default, "Wolf", [("Takes", "5 of 8 points"), ("Chance", "62%"), ("Aimed at", "body")], new(930, 460, 60, 130), new(910, 560, 100, 50)))
    {
        Hero = new(860, 500, 100, 50), Reach = new([(0, 0), (1, 0), (0, 1)]), Way = [(new(900, 520, 60, 30), true), (new(950, 545, 60, 30), false)], Takes = 5, Foes = true, Aims = true, Attacks = true,
    };
    internal static PadTurnView AtHero => new(8, default, new(default, "", [], new(860, 500, 100, 50), new(860, 500, 100, 50))) { AtHero = true, OnGround = true, Hero = new(860, 500, 100, 50), Foes = true };

    private sealed class Turn(PadWorldPageTests.Port world) : IPadTurnPort
    {
        public PadTurnView? View { get; set; } = Foe;
        public void MoveMarker(NeighborDirection to) => world.Done.Add("marker " + to);
        public void StepFoe(int by) => world.Done.Add("foe " + by);
        public void Aim(int by) => world.Done.Add("aim " + by);
        public void SwitchGait() => world.Done.Add("gait");
        public void Press() => world.Done.Add("order");
        public void Drop() => world.Done.Add("let be");
        public void EndTurn() { world.Done.Add("end"); View = null; }
    }

    private static (PadWorldPageTests.Port World, Turn Turn, PadTurnPage Page, PadDriver Pad) Opened()
    {
        var world = new PadWorldPageTests.Port();
        var turn = new Turn(world);
        PadStack? stack = null;
        var slots = new PadSlotsPage(new PadSlotsPageTests.Port(), () => stack!, () => PadHoldMode.Hold);
        world.Page = new PadWorldPage(world, world, new PadGait(), () => PadGaitChoice.Tilt, slots);
        var page = new PadTurnPage(turn, world, world, world.Page, slots, () => stack!);
        world.Stack = stack = new PadStack(PadOriginalPage.Pages(() => { }, null, world.Page, page)) { OpenPages = () => world.Done.Add("pages") };
        var pad = new PadDriver(stack).Wait(.1);
        stack.Follow(PadPages.Turn);
        return (world, turn, page, pad);
    }

    internal static IEnumerable<Func<PadScene>> Scenes()
    {
        static PadScene Scene(string name, PadTurnView view, bool noFoe = false, bool ends = false)
        {
            var (world, turn, _, pad) = Opened();
            (turn.View, world.AttacksNoFoe) = (view, noFoe);
            pad.Wait(.5);
            if (ends) pad.Press(LB).Wait(.5);
            return new(name, pad, () => string.Join(", ", world.Done), () => { });
        }
        yield return () => Scene("turn, a foe", Foe);
        yield return () => Scene("turn, no foe", Foe, noFoe: true);
        yield return () => Scene("turn, the marker at the hero", AtHero);
        yield return () => Scene("question at the end of the turn", Foe, ends: true);
    }

    private static string Done(PadWorldPageTests.Port world) { var done = string.Join(", ", world.Done); world.Done.Clear(); return done; }

    [TestMethod]
    public void Every_button_of_the_turn_does_its_own()
    {
        var (world, turn, page, pad) = Opened();
        pad.Wait(Settled);
        Assert.AreEqual("", string.Join("\n", PadLayerCheck.Faults(page)));
        pad.Press(DpadRight, DpadLeft, DpadUp, DpadDown, L3, A);
        Assert.AreEqual("foe 1, foe -1, aim -1, aim 1, gait, order", Done(world));
        pad.Press(B);
        Assert.AreEqual("let be", Done(world));
        world.HeroWalks = true;
        StringAssert.Contains(pad.Prompts, "B Stop");
        pad.Press(B);
        Assert.AreEqual("stop", Done(world));
        pad.Stick(1, 0).Wait(.05).Stick(0, 0).Wait(.05);
        Assert.AreEqual(1, world.Done.Count(done => done.StartsWith("marker", StringComparison.Ordinal)), "one push, one cell");
        world.Done.Clear();
        pad.Press(View);
        Assert.AreEqual("pages", Done(world), "the pages open in the turn too");
        turn.View = AtHero;
        pad.Wait(.1);
        Assert.AreEqual("", string.Join("\n", PadLayerCheck.Faults(page)));
        pad.Press(A);
        Assert.AreEqual("", Done(world), "the marker at the hero orders nothing");
        pad.Hold(A, .5);
        Assert.AreEqual("prowl", Done(world));
    }

    [TestMethod]
    public void In_the_turn_of_another_and_right_after_nothing_is_ordered()
    {
        var (world, turn, page, pad) = Opened();
        turn.View = null;
        pad.Wait(1);
        pad.Press(A, DpadRight, DpadUp, L3, LB, B).Stick(1, 0).Wait(.1).Stick(0, 0).Wait(.1);
        Assert.AreEqual(("", PadPages.Turn, 0), (Done(world), pad.Top, page.Elements().Count));
        // The turn begins under a press of A and of LB that were made for what was before.
        turn.View = Foe;
        pad.Quick(A).Quick(LB);
        Assert.AreEqual(("", PadPages.Turn), (Done(world), pad.Top));
        pad.Down(A).Down(LB).Wait(1).Up(A).Up(LB).Wait(.1);
        Assert.AreEqual("", Done(world), "a button that was held from before gives no order when the time is over");
        pad.Press(A);
        Assert.AreEqual("order", Done(world));
    }

    [TestMethod]
    public void A_button_held_in_the_world_gives_no_order_in_the_round_that_begins()
    {
        foreach (var button in new[] { A, LB })
        {
            var (world, _, _, pad) = Opened();
            pad.Stack.Follow(PadLayer.World);
            pad.Wait(.2).Down(button).Wait(.1);
            pad.Stack.Follow(PadPages.Turn);
            pad.Wait(1);
            world.Done.Clear();
            pad.Up(button).Wait(.2);
            Assert.AreEqual(("", PadPages.Turn), (Done(world), pad.Top), $"{button}");
        }
    }

    [TestMethod]
    public void LB_asks_while_points_are_left_and_only_a_second_calm_press_ends_the_turn()
    {
        var (world, turn, page, pad) = Opened();
        pad.Wait(Settled).Quick(LB);
        Assert.AreEqual((page.Question.Layer.Id, PadQuestionPage.Second), (pad.Top, pad.Stack.Focus));
        StringAssert.Contains(string.Join(" ", page.Question.Elements().Select(element => element.Text)), "8 points are left.");
        pad.Quick(LB).Wait(1);
        Assert.AreEqual(("", page.Question.Layer.Id), (Done(world), pad.Top), "a double press ends nothing");
        pad.Press(A);
        Assert.AreEqual(("", PadPages.Turn), (Done(world), pad.Top), "the focus stands on Go on");

        pad.Wait(Settled).Down(LB).Wait(3).Up(LB).Wait(.1);
        Assert.AreEqual(("", page.Question.Layer.Id), (Done(world), pad.Top), "a held button ends nothing");
        pad.Press(LB);
        Assert.AreEqual(("end", PadPages.Turn), (Done(world), pad.Top));

        turn.View = Foe with { Points = 0 };
        pad.Wait(Settled).Press(LB);
        Assert.AreEqual(("end", PadPages.Turn), (Done(world), pad.Top), "without points there is nothing to ask");
    }

    [TestMethod]
    public void The_LB_that_ends_the_last_turn_does_not_put_the_weapon_away()
    {
        var (world, turn, _, pad) = Opened();
        (world.WeaponReady, world.MayTurnWeapon, turn.View) = (true, true, Foe with { Points = 0 });
        pad.Wait(Settled).Down(LB);
        Assert.AreEqual("end", Done(world));
        pad.Stack.Follow(PadLayer.World);
        pad.Wait(1).Up(LB).Wait(.1);
        Assert.AreEqual("", Done(world), "the button is still held from the turn");
        pad.Stack.Follow(PadPages.Turn);
        (turn.View, world.WeaponReady) = (Foe, true);
        pad.Wait(Settled).Press(LB).Wait(.5).Quick(LB);
        Assert.AreEqual("end", Done(world), "through the question too");
        pad.Stack.Follow(PadLayer.World);
        pad.Wait(.05).Quick(LB);
        Assert.AreEqual("", Done(world), "a second quick press was meant for the turn");
        pad.Wait(PadWorldPage.Settles).Press(LB);
        Assert.AreEqual("weapon", Done(world));
    }

    [TestMethod]
    public void B_puts_the_weapon_away_only_where_nothing_is_meant_and_nobody_fights()
    {
        var (world, turn, _, pad) = Opened();
        turn.View = AtHero;
        pad.Wait(Settled).Press(B);
        Assert.AreEqual("", Done(world), "somebody fights the hero");
        Assert.IsFalse(pad.Prompts.Contains("Weapon away", StringComparison.Ordinal));
        turn.View = Foe with { MayLeave = true };
        StringAssert.Contains(pad.Prompts, "B Let be");
        pad.Press(B);
        Assert.AreEqual("let be", Done(world));
        turn.View = AtHero with { MayLeave = true };
        pad.Quick(B);
        Assert.AreEqual("", Done(world), "a second quick press was meant for the target");
        pad.Wait(Settled);
        StringAssert.Contains(pad.Prompts, "B Weapon away");
        pad.Press(B);
        Assert.AreEqual("weapon", Done(world));
    }

    [TestMethod]
    public void The_picture_shows_the_reach_the_way_the_target_and_the_points()
    {
        var (_, turn, page, pad) = Opened();
        var elements = page.Elements();
        Assert.AreEqual((false, true), (elements.Single(e => e.Id == "way 1").Grey, elements.Single(e => e.Id == "way 2").Grey), "the cells the points do not pay for are grey");
        Assert.AreEqual((PadElementKind.Reach, PadElementKind.Ring), (elements[0].Kind, elements.Single(e => e.Id == "mark").Kind), "the reach lies under all");
        Assert.AreEqual((8, 3), (elements.Count(e => e.Kind == PadElementKind.Gauge), elements.Count(e => e.Kind == PadElementKind.Gauge && e.Part == 1)), "of eight points three stay");
        var texts = string.Join(" ", PadPicture.Draw(pad.Stack, GlyphFamily.Xbox, PadHoldMode.Hold, (text, size, heavy) => text.Length * size * .5).Where(mark => mark.Kind == PadMarkKind.Text).Select(mark => mark.Text));
        StringAssert.Contains(texts, "62%");
        turn.View = AtHero;
        Assert.IsFalse(page.Elements().Any(element => element.Id == "mark"));
    }

    [TestMethod]
    public void The_shade_is_one_shape_with_a_line_around_it()
    {
        var area = new PadGroundArea([(0, 0), (1, 0), (2, 0), (0, 1), (2, 1)]);
        CollectionAssert.AreEqual(new[] { (0, 0, 2), (1, 0, 0), (1, 2, 2) }, area.Rows.ToArray());
        Assert.AreEqual((5, 12), (area.Count, area.Edges.Count));
        // As the view has it: X goes to the left below, Y to the right below.
        var box = new PadBox(100, 100, 80, 40);
        Assert.AreEqual((140d, 120d), PadGroundArea.At(box, 0, 0));
        Assert.AreEqual((100d, 140d), PadGroundArea.At(box, 1, 0));
        Assert.AreEqual((180d, 140d), PadGroundArea.At(box, 0, 1));
    }

    [TestMethod]
    public void The_words_are_those_of_the_plan()
    {
        var act = new PadTargetWord("Attack", true);
        var strikes = new PadTurnPlan(PadTurnEnd.Strikes) { Way = [new(1, 1), new(2, 1)], Walked = 2, WayCost = 2, BlowCost = 5, Points = 8, Left = 1 };
        Assert.AreEqual(act, PadTurnWords.Word(strikes, act, false, true));
        Assert.AreEqual("Takes 7 of 8 points, Aimed at head", Lines(strikes, HitLocation.Head));
        Assert.AreEqual("Takes 7 of 8 points, Running takes 1 fatigue, Too few points takes 2 fatigue", Lines(strikes with { ExertsAt = 2, Exertion = 2, RunFatigue = 1 }, null));
        Assert.AreEqual("Takes 7 of 8 points, Too few points you fall down", Lines(strikes with { ExertsAt = 2, Exertion = 2, KnockedOut = true }, null));

        var far = new PadTurnPlan(PadTurnEnd.OutOfPoints) { Way = [.. Enumerable.Range(1, 12).Select(x => new CellCoord(x, 0))], Walked = 8, WayCost = 12, BlowCost = 5, Points = 8, RunFatigue = 2 };
        Assert.AreEqual((PadTurnOrder.Nearer, new PadTargetWord(PadTurnWords.GoNearer, true)), (far.Order, PadTurnWords.Word(far, act, true, true)));
        Assert.AreEqual(new PadTargetWord("too few points", false), PadTurnWords.Word(far, act, false, true));
        Assert.AreEqual("Takes 17 points, you have 8", Lines(far, null), "the fatigue of a run that is not ordered is not told");

        var walk = new PadTurnPlan(PadTurnEnd.Arrives) { Way = [new(1, 1)], Walked = 1, WayCost = 2, Points = 8, Left = 6 };
        Assert.AreEqual(("Walk here", "Run here"), (PadTurnWords.Word(walk, default, false, false).Text, PadTurnWords.Word(walk, default, false, true).Text));
        Assert.AreEqual(new PadTargetWord("no way there", false), PadTurnWords.Word(new(PadTurnEnd.NoWay), act, false, true));

        static string Lines(PadTurnPlan plan, HitLocation? aim) => string.Join(", ", PadTurnWords.Lines(plan, aim).Select(line => line.Text + " " + line.Detail));
    }

    [TestMethod]
    public void The_menu_has_the_points_of_the_turn_and_does_not_contradict_A()
    {
        PadTargetEntry[] entries = [new(PadTargetOrder.Act, "Attack", "5 points"), new(PadTargetOrder.Look, "Look closely"), new(PadTargetOrder.PickPocket, "Pick the pocket", "you do not see this one", true), new(PadTargetOrder.FromHere, "From here")];
        var strikes = new PadTurnPlan(PadTurnEnd.Strikes) { Way = [new(1, 1)], Walked = 1, WayCost = 1, BlowCost = 5, Points = 8, Left = 2 };
        Assert.AreEqual("6 points", PadTurnWords.Entries(entries, new(strikes))[0].Detail);
        var tooFar = new PadTurnPlan(PadTurnEnd.OutOfPoints) { Way = [new(1, 1), new(2, 1)], Walked = 1, WayCost = 2, BlowCost = 5, Points = 1 };
        var far = PadTurnWords.Entries(entries, new(tooFar));
        Assert.AreEqual((true, "too far for this turn, A goes nearer"), (far[0].Grey, far[0].Detail));
        Assert.AreEqual((entries[1], entries[2], entries[3]), (far[1], far[2], far[3]), "what walks nowhere, and what is grey already, stay as they are");
    }

    [TestMethod]
    public void What_would_walk_without_a_plan_is_grey_in_the_menu()
    {
        PadTargetEntry[] entries = [new(PadTargetOrder.Look, "Look closely"), new(PadTargetOrder.Disarm, "Disarm the trap"), new(PadTargetOrder.Attack, "Attack it", "5 points"), new(PadTargetOrder.Pull, "Draw it nearer")];
        string Grey(PadTurnMenu menu) => string.Join(", ", PadTurnWords.Entries(entries, menu).Where(entry => entry.Grey).Select(entry => entry.Order + " " + entry.Detail));
        Assert.AreEqual("Disarm go up to it first, Attack go up to it first", Grey(new(null)));
        Assert.AreEqual("", Grey(new(null, Beside: true, Strikes: true)));
        Assert.AreEqual("Disarm go up to it first", Grey(new(null, Strikes: true)), "a bow reaches a thing the hands do not");
        // Somebody A does not strike, such as a companion, has a plan of the attack alone.
        var strikes = new PadTurnPlan(PadTurnEnd.Strikes) { Way = [new(1, 1)], Walked = 1, WayCost = 1, BlowCost = 5, Points = 8, Left = 2 };
        var tooFar = new PadTurnPlan(PadTurnEnd.OutOfPoints) { Way = [new(1, 1), new(2, 1)], Walked = 1, WayCost = 2, BlowCost = 5, Points = 1 };
        Assert.AreEqual("6 points", PadTurnWords.Entries(entries, new(null, strikes, Beside: true))[2].Detail);
        Assert.AreEqual("Attack too far for this turn", Grey(new(null, tooFar, Beside: true)));
        Assert.AreEqual(PadTurnWords.NotNow, new PadTurnMenu(null).Refuses(PadTargetOrder.Act));
    }

    [TestMethod]
    public void Prowling_is_reached_with_holding_switched_off()
    {
        var (world, turn, _, _) = Opened();
        turn.View = AtHero;
        var pad = new PadDriver(world.Stack!, PadHoldMode.Toggle).Wait(.1);
        world.Stack!.Follow(PadPages.Turn);
        pad.Wait(Settled).Press(A).Wait(.6);
        Assert.AreEqual("prowl", Done(world));
    }
}
