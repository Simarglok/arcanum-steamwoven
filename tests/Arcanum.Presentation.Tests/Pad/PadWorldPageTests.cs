using Arcanum.Data.Area;
using Arcanum.Input;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.World;

namespace Arcanum.Presentation.Tests.Pad;

/// <summary>The world with the pad, played by a simulated one: the plate of the target, its word, A, the D-pad and B.</summary>
[TestClass]
public sealed class PadWorldPageTests
{
    private static AreaObjectKey Key(int index) => new(new string('a', 64), 1, AreaSourceKind.Mobile, 1, index, index * 100L, new string('b', 64), 100);

    internal sealed class Port : IPadWorldPort, IPadWorldHost
    {
        public readonly List<string> Done = [];
        public PadStack? Stack;
        public PadWorldPage? Page;
        public PadWorldTarget? Target { get; set; } = Shown("Virgil");
        public PadTargetWord Word { get; set; } = new("Talk", true);
        public bool HasOthers { get; set; }
        public bool HeroWalks { get; set; }
        public bool Paper { get; set; }
        public void WillRead() => Done.Add("will read");
        public bool Holds { get; set; } = true;
        public string? Given { get; set; }
        public void ReadGiven() { Done.Add("read " + Given); Given = null; }
        public bool HasNear { get; set; }
        public bool NamesStand { get; set; }
        public Action? Names { get; set; }
        public bool HasCompanions { get; set; }
        public void OpenCompanions() => Done.Add("companions");
        public void OpenNames() => Names!();
        public bool AttacksNoFoe { get; set; }
        bool IPadTargetMenuPort.AttacksNoFoe(PadTargetOrder order) => AttacksNoFoe && order is PadTargetOrder.Act or PadTargetOrder.Attack;
        public IReadOnlyList<PadTargetEntry> Entries { get; set; } = [new(PadTargetOrder.Act, "Talk"), new(PadTargetOrder.Look, "Look closely"), new(PadTargetOrder.PickPocket, "Pick the pocket", "you do not see this one", true), new(PadTargetOrder.Attack, "Attack")];
        public PadTargetOrder? Asked { get; private set; }
        public bool MenuOpen => Stack!.Layers.Contains(Page!.Menu);
        public IReadOnlyList<PadBox> KeepInView { get; set; } = [];
        public PadBox Free { get; set; } = new(96, 54, 1728, 912);
        public GlyphFamily Family => TestLook.Family;
        public double Measure(string text, double size, bool heavy) => text.Length * size * .5 * TestLook.Now.Text;
        public PadLook Look => TestLook.Now;
        public void Prowl() => Done.Add("prowl");
        public void NextZoom() => Done.Add("zoom");
        public void CentreView() => Done.Add("centre");
        public bool WeaponReady { get; set; }
        public bool MayTurnWeapon { get; set; }
        public void TurnWeapon() { Done.Add("weapon"); WeaponReady = !WeaponReady; }
        public void Press(PadTargetOrder order) => Done.Add(order == PadTargetOrder.Act ? "press" : order.ToString());
        public void OpenMenu(bool open)
        {
            if (!open) { Stack!.Close(Page!.Menu.Layer.Id); return; }
            Stack!.Open(Page!.Menu); Focus(Entries[0].Order);
        }
        public void Focus(PadTargetOrder entry) => Stack!.SetFocus(PadTargetMenuPage.IdOf(entry));
        public void Step(int by) => Done.Add(by > 0 ? "next" : "previous");
        public void Drop() { Done.Add("drop"); Target = null; }
        /// <summary>A thing stands at the places left of this one.</summary>
        public double ThingsUpTo { get; set; }
        public bool ChooseAt(double x, double y) { if (x >= ThingsUpTo) return false; Done.Add("choose"); return true; }
        public void WalkTo(double x, double y) => Done.Add($"walk {x},{y}");
        public void StopHero() { Done.Add("stop"); HeroWalks = false; }
        public void Ask(PadTargetOrder? attack)
        {
            Asked = attack;
            if (attack is null) { Stack!.Close(Page!.Question.Layer.Id); return; }
            Stack!.Open(Page!.Question); Stack.SetFocus(PadQuestionPage.Second);
        }
    }

    private static PadWorldTarget Shown(string name, params (string, string)[] lines) => new(Key(1), name, lines, new(930, 460, 60, 130), new(910, 560, 100, 50));

    internal static (Port Port, PadDriver Pad) World(PadHoldMode holds = PadHoldMode.Hold)
    {
        var port = new Port();
        port.Page = new PadWorldPage(port, port, new PadGait(), () => PadGaitChoice.Tilt);
        port.Stack = new PadStack(PadOriginalPage.Pages(() => { }, null, port.Page));
        // A pad that is just taken in hand presses nothing until it was seen at rest.
        return (port, new PadDriver(port.Stack, holds).Wait(.1));
    }

    // A held, which opens the menu of the target.
    private static PadDriver Held(PadDriver pad) => pad.Hold(ControllerButtons.A, .5);

    internal static IEnumerable<Func<PadScene>> Scenes()
    {
        static PadScene Scene(string name, bool foe, bool asked)
        {
            var (port, pad) = World();
            port.AttacksNoFoe = foe;
            if (asked) pad.Press(ControllerButtons.A);
            pad.Wait(.5);
            return new(name, pad, () => string.Join(", ", port.Done), () => { });
        }
        yield return () => Scene("world", false, false);
        yield return () => Scene("world, no foe", true, false);
        yield return () => Scene("question of an attack", true, true);
        yield return () => Menu("menu of a target", false, false);
        yield return () => Menu("menu of a target, no foe", true, false);
        yield return () => Menu("question of an attack from the menu", true, true);

        // The entries as the menu opens; the question comes over it from the attack.
        static PadScene Menu(string name, bool noFoe, bool asked)
        {
            var (port, pad) = World();
            port.AttacksNoFoe = noFoe;
            port.OpenMenu(true); pad.Wait(.5);
            if (asked) { port.Focus(PadTargetOrder.Attack); pad.Press(ControllerButtons.A); pad.Wait(.5); }
            return new(name, pad, () => string.Join(", ", port.Done), () => { });
        }
    }

    private static (Port Port, PadDriver Pad) WithPages()
    {
        var port = new Port();
        port.Page = new PadWorldPage(port, port, new PadGait(), () => PadGaitChoice.Tilt);
        port.Stack = new PadStack(PadOriginalPage.Pages(() => { }, null, port.Page)) { Menu = () => port.Done.Add("game menu"), OpenPages = () => port.Done.Add("pages") };
        return (port, new PadDriver(port.Stack).Wait(.1));
    }

    [TestMethod]
    public void A_held_on_a_paper_takes_and_reads_it_and_let_go_takes_it()
    {
        var (port, pad) = WithPages();
        (port.Paper, port.Word) = (true, new("Take", true));
        StringAssert.StartsWith(pad.Prompts, "A Take, B Drop target, View");
        Assert.AreEqual("Take, hold: Read|Drop target|Hold: More", string.Join('|', PadPicture.Pills(pad.Stack.Prompts(GlyphFamily.Xbox), port.Measure).Select(pill => pill.Words)));
        Assert.AreEqual(PadTargetPlate.TakeAndRead, port.Page!.Elements().Single(element => element.Id == "hold").Text, "its plate tells it too");
        pad.Press(ControllerButtons.A);
        Held(pad.Wait(.3));
        CollectionAssert.AreEqual(new[] { "press", "will read", "press" }, port.Done);
        Assert.IsFalse(port.MenuOpen);
        pad.Hold(ControllerButtons.View, .6);
        Assert.IsTrue(port.MenuOpen, "its menu is on View held");
        // With Hold: Toggle there is no such hold, and the plate promises none.
        port.Holds = false;
        pad.Stack.Close(port.Page.Menu.Layer.Id);
        Assert.IsTrue(port.Page.Elements().Any(element => element.Id == "name") && !port.Page.Elements().Any(element => element.Id == "hold"));
        // One that cannot be taken is not read either.
        (port, pad) = WithPages();
        (port.Paper, port.Word) = (true, new("too far", false));
        Held(pad);
        Assert.IsTrue(port.MenuOpen && port.Done.Count == 0);
    }

    [TestMethod]
    public void View_held_opens_the_menu_of_every_target_and_let_go_the_pages()
    {
        var (port, pad) = WithPages();
        pad.Down(ControllerButtons.View).Wait(.1);
        Assert.IsEmpty(port.Done, "it waits for the release");
        pad.Up(ControllerButtons.View).Wait(.05);
        CollectionAssert.AreEqual(new[] { "pages" }, port.Done);
        pad.Hold(ControllerButtons.View, .6);
        Assert.AreEqual((true, 1), (port.MenuOpen, port.Done.Count), "and lets no page open");
        Assert.IsFalse(port.Page!.Layer.Rows.Entries.Single(row => row.Id == PadWorldPage.MoreToo + " row") is { Quiet: false }, "no prompt tells of it: A held does the same");
        (port, pad) = WithPages();
        port.Target = null;
        pad.Down(ControllerButtons.View).Wait(.02);
        CollectionAssert.AreEqual(new[] { "pages" }, port.Done, "without a target the press counts at once");
    }

    [TestMethod]
    public void Menu_held_reads_what_the_hero_was_given_and_its_plate_stands_free()
    {
        foreach (var look in new[] { PadLook.Usual, new PadLook(1.25), new PadLook(1.5), new PadLook(1.5, true) }) TestLook.With(look, () =>
        {
            var (port, pad) = WithPages();
            pad.Press(ControllerButtons.Menu);
            CollectionAssert.AreEqual(new[] { "game menu" }, port.Done);
            port.Given = "A letter from Mr. Pettibone";
            port.KeepInView = [new(900, 440, 120, 170), new(96, 54, 470, 150), new(1474, 54, 350, 100), new(700, 54, 300, 60)];
            var elements = port.Page!.Elements();
            var plate = elements.Single(element => element.Id == "given").Box;
            Assert.IsTrue(port.KeepInView.Concat(elements.Where(element => !element.Id.StartsWith("given", StringComparison.Ordinal)).Select(element => element.Box)).All(box => !PadPlate.Meet(box, plate)), $"{look}: {plate}");
            Assert.IsTrue(elements.Where(element => element.Id.StartsWith("given ", StringComparison.Ordinal)).All(element => PadPicture.Holds(plate, element.Box) && PadPicture.Fits(element, false, GlyphFamily.Xbox, port.Measure)), $"{look}");
            port.KeepInView = [.. port.KeepInView, new(96, 900, 200, 100)];
            Assert.AreEqual(plate, port.Page.Elements().Single(element => element.Id == "given").Box, "it stays where it is free");
            pad.Press(ControllerButtons.Menu);
            Assert.AreEqual(("game menu", 2), (port.Done[^1], port.Done.Count));
            pad.Hold(ControllerButtons.Menu, .6);
            Assert.AreEqual(("read A letter from Mr. Pettibone", 3), (port.Done[^1], port.Done.Count));
            Assert.IsFalse(port.Page.Elements().Any(element => element.Id.StartsWith("given", StringComparison.Ordinal)));
            (port.Given, port.KeepInView) = (string.Empty, []);
            Assert.AreEqual("You received a paper|Hold: read", string.Join('|', port.Page.Elements().Where(element => element.Id.StartsWith("given ", StringComparison.Ordinal)).Select(element => element.Text)), "a paper without a name");
            port.Given = "A letter";
            port.KeepInView = [new(0, 0, 1920, 1080)];
            Assert.IsFalse(port.Page.Elements().Any(element => element.Id.StartsWith("given", StringComparison.Ordinal)), "without a free place it is not shown");
        });
    }

    // A acts when it is let go, so a page may open under the finger; and what was pressed on the page does nothing in the world.
    [TestMethod]
    public void A_held_while_a_page_opens_or_closes_does_nothing_in_the_world()
    {
        var port = new Port();
        port.Page = new PadWorldPage(port, port, new PadGait(), () => PadGaitChoice.Tilt);
        port.Stack = new PadStack(PadOriginalPage.Pages(() => { }, null, port.Page, new TestPage(new PadLayer("page") { CoversWorld = true }))) { OpenPages = () => port.Stack!.Follow("page") };
        var pad = new PadDriver(port.Stack).Wait(.1);
        Assert.IsTrue(port.Stack.ShowsHud);
        pad.Down(ControllerButtons.A).Wait(.05).Press(ControllerButtons.View);
        Assert.AreEqual(("page", false), (pad.Top, port.Stack.ShowsHud), "View opens the pages while a target is marked");
        pad.Up(ControllerButtons.A).Wait(.1);
        pad.Down(ControllerButtons.A).Wait(.05);
        port.Stack.Follow(PadLayer.World);
        pad.Wait(.05).Up(ControllerButtons.A).Wait(.1);
        Assert.AreEqual(0, port.Done.Count, string.Join(",", port.Done));
        Assert.IsTrue(port.Stack.ShowsHud && port.Stack.Top == port.Page, "the target and the HUD are back");
        pad.Press(ControllerButtons.A);
        CollectionAssert.AreEqual(new[] { "press" }, port.Done);
    }

    private static PadElement? Part(Port port, string id) => port.Page!.Elements().FirstOrDefault(element => element.Id == id);

    [TestMethod]
    public void LB_readies_the_weapon_and_puts_it_away()
    {
        var (port, pad) = World();
        pad.Wait(.3).Press(ControllerButtons.LB);
        Assert.AreEqual(0, port.Done.Count, "without a hero who can act there is nothing to ready");
        Assert.IsFalse(pad.Prompts.Contains("LB", StringComparison.Ordinal));
        (port.MayTurnWeapon, port.HasOthers, port.HasNear) = (true, true, true);
        Assert.AreEqual("A Talk, B Drop target, LB Combat, D-pad Up Nearby", pad.Prompts);
        pad.Press(ControllerButtons.LB);
        StringAssert.Contains(pad.Prompts, "LB End combat");
        pad.Press(ControllerButtons.LB);
        CollectionAssert.AreEqual(new[] { "weapon", "weapon" }, port.Done);
        StringAssert.Contains(pad.Prompts, "LB Combat");
    }

    // A bed with somebody in it: the press strikes the sleeper, so the question names him.
    [TestMethod]
    public void An_attack_on_a_bed_asks_about_the_sleeper()
    {
        var (port, pad) = World();
        (port.Target, port.Word, port.AttacksNoFoe) = (Shown("Bed") with { Person = false }, new("Attack", true), true);
        pad.Press(ControllerButtons.A);
        Assert.AreEqual(0, port.Done.Count);
        Assert.IsTrue(port.Page!.Question.Elements().Any(element => element.Text == "The one who sleeps here is no foe of yours."));
    }

    // A press that does nothing and has no reason to tell: the click rules answer so at a plain thing.
    [TestMethod]
    public void A_target_without_a_word_still_has_its_name()
    {
        var (port, pad) = World();
        port.Word = default;
        Assert.AreEqual("Virgil", Part(port, "name")!.Text);
        Assert.IsNull(Part(port, "word"));
        pad.Press(ControllerButtons.A);
        Assert.AreEqual(0, port.Done.Count);
    }

    [TestMethod]
    public void The_target_has_its_name_the_word_of_A_the_lines_and_a_mark()
    {
        var (port, pad) = World();
        port.Target = Shown("Virgil", ("Reaction: 60 (Amiable)", "Level: 1"), ("Health", "100%"));
        Assert.AreEqual("Virgil", Part(port, "name")!.Text);
        Assert.AreEqual(("Talk", ControllerButtons.A, false), (Part(port, "word")!.Text, Part(port, "word")!.Button, Part(port, "word")!.Grey));
        Assert.AreEqual(("Reaction: 60 (Amiable)", "Level: 1"), (Part(port, "line 1")!.Text, Part(port, "line 1")!.Detail));
        Assert.IsTrue(Part(port, "look")!.Box.Y >= Part(port, "name")!.Box.Bottom, "the lines stand under the name");
        Assert.AreEqual(port.Target.Ground, Part(port, "mark")!.Box);
        Assert.AreEqual("A Talk, B Drop target", pad.Prompts);
        Assert.AreEqual(string.Empty, string.Join("; ", PadLayerCheck.Faults(port.Page!)));
        var marks = PadPicture.Draw(port.Stack!, GlyphFamily.Xbox, PadHoldMode.Hold, port.Measure);
        Assert.AreEqual(2, marks.Count(mark => mark.Kind == PadMarkKind.Ring), "light on dark");
        Assert.IsFalse(marks.Any(mark => mark.Kind == PadMarkKind.Cover), "the world stays in view");
        Assert.IsFalse(marks.Any(mark => mark.Text.EndsWith('…')), "nothing is cut: " + string.Join("|", marks.Select(mark => mark.Text)));
        port.Target = port.Target with { Ringed = true };
        Assert.IsNull(Part(port, "mark"), "where the world draws the original's rings the pad draws none");
        Assert.AreEqual("Virgil", Part(port, "name")!.Text);
    }

    [TestMethod]
    public void A_name_the_script_keeps_silent_is_not_shown_and_A_still_says_what_it_does()
    {
        var (port, _) = World();
        port.Target = Shown("");
        Assert.IsNull(Part(port, "name"));
        Assert.AreEqual("Talk", Part(port, "word")!.Text);
        port.Target = null;
        Assert.AreEqual(0, port.Page!.Elements().Count);
    }

    [TestMethod]
    public void A_acts_when_it_is_let_go_and_only_then()
    {
        var (port, pad) = World();
        pad.Down(ControllerButtons.A).Wait(.3);
        Assert.AreEqual((0, PadLayer.World), (port.Done.Count, pad.Top), "not at the press");
        pad.Up(ControllerButtons.A);
        CollectionAssert.AreEqual(new[] { "press" }, port.Done);
        // The target goes while the button is down.
        port.Done.Clear();
        pad.Down(ControllerButtons.A);
        port.Target = null;
        pad.Wait(.1).Up(ControllerButtons.A).Wait(.1);
        Assert.AreEqual(0, port.Done.Count, string.Join(",", port.Done));
        var (at, toggled) = World(PadHoldMode.Toggle);
        toggled.Down(ControllerButtons.A);
        CollectionAssert.AreEqual(new[] { "press" }, at.Done, "with Pad Holds on Toggle at the press");
    }

    // The hold fills the prompt of A, opens the menu and never also does what A alone does, neither when the menu comes nor when the button is let go in it.
    [TestMethod]
    public void A_held_shows_its_progress_and_opens_the_menu_and_nothing_else()
    {
        var (port, pad) = World();
        PadPrompt Prompt() => port.Stack!.Prompts(GlyphFamily.Xbox).First(prompt => prompt.Id == PadWorldPage.Act);
        Assert.AreEqual(("Talk", "More", 0d), (Prompt().Text, Prompt().HeldText, Prompt().Held));
        pad.Down(ControllerButtons.A).Wait(.2);
        Assert.IsTrue(Prompt().Held is > .3 and < .6, $"it fills: {Prompt().Held}");
        pad.Wait(.3);
        Assert.AreEqual((port.Page!.Menu.Layer.Id, true, nameof(PadTargetOrder.Act)), (pad.Top, port.Stack!.StopsWorld, port.Stack.Focus!));
        pad.Wait(1).Up(ControllerButtons.A).Wait(.1);
        Assert.AreEqual((0, port.Page.Menu.Layer.Id), (port.Done.Count, pad.Top), string.Join(",", port.Done));
        Assert.AreEqual("mark", string.Join(",", port.Page.Elements().Select(element => element.Id)), "the menu has the name, the plate in the world goes");
        // The entry of A does what A does, once.
        pad.Press(ControllerButtons.A);
        CollectionAssert.AreEqual(new[] { "press" }, port.Done);
        Assert.AreEqual(PadLayer.World, pad.Top);
        Held(pad).Press(ControllerButtons.B);
        Assert.AreEqual((1, PadLayer.World), (port.Done.Count, pad.Top), "B leads back and drops no target");
        // X is the first of the slots (#6611): here it opens nothing.
        pad.Press(ControllerButtons.X);
        Assert.AreEqual((1, PadLayer.World), (port.Done.Count, pad.Top));
        port.Target = null;
        Held(pad);
        Assert.AreEqual(PadLayer.World, pad.Top, "nothing there, no menu");
    }

    [TestMethod]
    public void The_menu_shows_what_can_be_done_and_why_something_cannot()
    {
        var (port, pad) = World();
        port.Target = Shown("Virgil", ("Reaction: 60 (Amiable)", "Level: 1"), (string.Join(" ", Enumerable.Repeat("A long tale of a thing that nobody has seen since the crash.", 4)), ""));
        Held(pad);
        var menu = port.Page!.Menu;
        CollectionAssert.AreEqual(new[] { "Virgil", "Talk", "Look closely", "Pick the pocket", "Attack" }, menu.Elements().Where(element => element.Text.Length > 0).Select(element => element.Text).ToArray());
        Assert.AreEqual(string.Empty, string.Join("; ", PadLayerCheck.Faults(menu)));
        var (body, box) = (port.Target.Body, menu.Elements()[0].Box);
        Assert.IsTrue(box.X >= body.Right || box.Right <= body.X || box.Y >= body.Bottom || box.Bottom <= body.Y, "the target stays in view");
        // The grey entry takes the focus, says why and does nothing.
        pad.Press(ControllerButtons.DpadDown, ControllerButtons.DpadDown);
        Assert.AreEqual((nameof(PadTargetOrder.PickPocket), "B Back"), (port.Stack!.Focus!, pad.Prompts));
        Assert.AreEqual("you do not see this one", menu.Elements().First(element => element.Id == port.Stack.Focus).Detail);
        pad.Press(ControllerButtons.A);
        Assert.AreEqual((0, menu.Layer.Id), (port.Done.Count, pad.Top));
        // Looking shows the text of the game in the same place, whole, and B leads to the entries again.
        pad.Press(ControllerButtons.DpadUp, ControllerButtons.A);
        CollectionAssert.AreEqual(port.Target.Lines.Select(line => line.Text).ToArray(), menu.Elements().Where(element => element.Kind == PadElementKind.Label).Select(element => element.Text).ToArray());
        Assert.AreEqual(string.Empty, string.Join("; ", PadLayerCheck.Faults(menu)));
        Assert.IsFalse(PadPicture.Draw(port.Stack, GlyphFamily.Xbox, PadHoldMode.Hold, port.Measure).Any(mark => mark.Text.EndsWith('…')), "nothing is cut");
        pad.Press(ControllerButtons.A, ControllerButtons.B);
        Assert.AreEqual((menu.Layer.Id, nameof(PadTargetOrder.Look), 0), (pad.Top, port.Stack.Focus!, port.Done.Count));
        Held(pad.Press(ControllerButtons.B));
        Assert.AreEqual(nameof(PadTargetOrder.Act), port.Stack.Focus, "it opens on its first entry, whatever was chosen before");
    }

    [TestMethod]
    public void An_attack_from_the_menu_on_somebody_who_is_no_foe_is_asked_by_the_same_question()
    {
        var (port, pad) = World();
        port.AttacksNoFoe = true;
        Held(pad).Press(ControllerButtons.DpadUp);
        Assert.AreEqual(nameof(PadTargetOrder.Attack), port.Stack!.Focus);
        pad.Press(ControllerButtons.A);
        Assert.AreEqual((0, port.Page!.Question.Layer.Id, PadQuestionPage.Second), (port.Done.Count, pad.Top, port.Stack.Focus!));
        pad.Press(ControllerButtons.A);
        Assert.AreEqual((0, port.Page.Menu.Layer.Id), (port.Done.Count, pad.Top), "let be: the menu is there again");
        pad.Press(ControllerButtons.A, ControllerButtons.DpadLeft, ControllerButtons.A);
        CollectionAssert.AreEqual(new[] { nameof(PadTargetOrder.Attack) }, port.Done);
        Assert.AreEqual(PadLayer.World, pad.Top);
        // A foe is not asked about.
        port.AttacksNoFoe = false;
        Held(pad).Press(ControllerButtons.DpadUp, ControllerButtons.A);
        Assert.AreEqual(2, port.Done.Count);
    }

    [TestMethod]
    public void What_A_cannot_do_is_said_in_grey_and_not_pressed()
    {
        var (port, pad) = World();
        port.Word = PadTargetWords.Of(new(ObjectPressBranch.Attack, Refusal: ObjectPressRefusal.CompanionWithoutLeftAlt));
        var word = Part(port, "word")!;
        Assert.AreEqual(("a companion, no attack", true, ControllerButtons.None), (word.Text, word.Grey, word.Button));
        Assert.AreEqual("A , B Drop target", pad.Prompts, "A alone does nothing, held it opens the menu");
        pad.Press(ControllerButtons.A);
        Assert.AreEqual((0, PadLayer.World), (port.Done.Count, pad.Top));
        pad.Down(ControllerButtons.A).Wait(.5);
        Assert.AreEqual(port.Page!.Menu.Layer.Id, pad.Top);
    }

    [TestMethod]
    public void Down_brings_the_companions_while_somebody_follows()
    {
        var (port, pad) = World();
        pad.Press(ControllerButtons.DpadDown);
        Assert.IsEmpty(port.Done);
        port.HasCompanions = true;
        Assert.AreEqual("A Talk, B Drop target, D-pad Down Companions", pad.Prompts);
        pad.Press(ControllerButtons.DpadDown);
        CollectionAssert.AreEqual(new[] { "companions" }, port.Done);
        (port.HasOthers, port.HasNear, port.MayTurnWeapon) = (true, true, true);
        Assert.AreEqual("", string.Join("; ", PadLayerCheck.Faults(port.Page!)), "there is room for every prompt");
        Assert.AreEqual("A Talk, B Drop target, LB Combat, D-pad Up Nearby, D-pad Down Companions", pad.Prompts);
        port.Target = null;
        Assert.AreEqual("", string.Join("; ", PadLayerCheck.Faults(port.Page!)), "and without a target");
        Assert.AreEqual("LB Combat, D-pad Right Next, D-pad Up Nearby, D-pad Down Companions", pad.Prompts);
    }

    [TestMethod]
    public void Left_and_right_go_through_the_targets_and_B_stops_the_hero_before_it_drops_one()
    {
        var (port, pad) = World();
        pad.Press(ControllerButtons.DpadRight);
        Assert.AreEqual(0, port.Done.Count, "nobody else is near");
        (port.HasOthers, port.HeroWalks) = (true, true);
        Assert.AreEqual("A Talk, B Stop", pad.Prompts);
        pad.Press(ControllerButtons.DpadRight, ControllerButtons.DpadLeft, ControllerButtons.B, ControllerButtons.B, ControllerButtons.B);
        CollectionAssert.AreEqual(new[] { "next", "previous", "stop", "drop" }, port.Done, string.Join(",", port.Done));
    }

    [TestMethod]
    public void An_attack_on_somebody_who_is_no_foe_is_asked_first_and_the_harmless_answer_has_the_focus()
    {
        var (port, pad) = World();
        (port.Word, port.AttacksNoFoe) = (new("Attack", true), true);
        pad.Press(ControllerButtons.A);
        Assert.AreEqual((0, port.Page!.Question.Layer.Id, PadQuestionPage.Second), (port.Done.Count, pad.Top, port.Stack!.Focus!));
        Assert.IsTrue(port.Stack!.StopsWorld);
        Assert.AreEqual(string.Empty, string.Join("; ", PadLayerCheck.Faults(port.Page.Question)));
        pad.Press(ControllerButtons.A);
        Assert.AreEqual((0, PadLayer.World), (port.Done.Count, pad.Top), "let be");
        pad.Press(ControllerButtons.A, ControllerButtons.B);
        Assert.AreEqual((0, PadLayer.World), (port.Done.Count, pad.Top), "B lets be too, and drops no target");
        pad.Press(ControllerButtons.A, ControllerButtons.DpadLeft, ControllerButtons.A);
        CollectionAssert.AreEqual(new[] { "press" }, port.Done, string.Join(",", port.Done));
        Assert.AreEqual(PadLayer.World, pad.Top);
    }

    [TestMethod]
    public void The_lines_are_those_of_the_hover_window()
    {
        var critter = new AreaMessageEntry(AreaMessageKind.Object, "Virgil") { SecondLine = "Reaction: 60", SecondValue = "Level: 1", CombatPanel = new(45, 0, "To Hit:") };
        CollectionAssert.AreEqual(new[] { ("Chance", "45%"), ("Reaction: 60", "Level: 1"), ("Health", "20/40"), ("Fatigue", "30/30") }, PadWorldPage.Lines(critter, (new(20, 40, 30, 30, 0), true)).ToArray());
        CollectionAssert.AreEqual(new[] { ("Reaction: 60", "Level: 1"), ("Health", "50%"), ("Fatigue", "100%") },
            PadWorldPage.Lines(critter with { CombatPanel = null }, (new(20, 40, 30, 30, 0), false)).ToArray(), "a stranger's in percent, as the game shows them");
        CollectionAssert.AreEqual(new[] { ("Locked", "10/10") }, PadWorldPage.Lines(new(AreaMessageKind.Object, "Chest", "Locked") { Value = "10/10" }, null).ToArray());
        Assert.AreEqual(0, PadWorldPage.Lines(new(AreaMessageKind.Object, "Tree"), null).Count);
    }
}

/// <summary>The word of A against what the press then does, over every kind of target, in combat mode and out of it.</summary>
[TestClass]
public sealed class PadTargetWordsTests
{
    private static readonly AreaObjectKey Thing = new(new string('a', 64), 1, AreaSourceKind.Mobile, 1, 1, 100L, new string('b', 64), 100);
    private static AreaObjectRecord Row => new(Thing, 0, 16, 1, "p", "p", "r", "s", AreaScope.Core, null, 5, 5, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [], [], true, true, true);

    // One target of the world as the press sees it. Each branch builds the goal the click rules give for its facts and writes down its name.
    private sealed class World : IObjectPressPort
    {
        public string? Speaker, Trigger, Door, Item, Did;
        public HeroClickTarget Kind;
        public bool Dead, Companion, Attacks, Closed, Combat, Throwing;
        public bool Creature => Kind == HeroClickTarget.Critter;

        public bool Stands(AreaObjectKey key) => true;
        public bool HeroActing => true;
        public (bool BodyOfAir, bool Polymorphed) HeroForm => default;
        public bool CombatMap => true;
        public bool HeroInCombatMode => Combat;
        public AreaCombatTarget? Foe(AreaObjectKey key) => Creature ? new("npc:1", Row, Dead, Companion, new(default, (SessionCritterCombat)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(SessionCritterCombat)))) : null;
        public bool EntersCombatMode(AreaObjectKey key, ObjectPressKeys keys) => Attacks && !Combat && !Dead;
        public AreaHeroObjectClick ThingAttack(AreaObjectKey key) => new(Kind is HeroClickTarget.Portal or HeroClickTarget.Container or HeroClickTarget.Scenery ? AreaHeroObjectClickKind.Attack : AreaHeroObjectClickKind.NotAttack);
        public bool ThrowsByDefault => Throwing;
        public string? TalkTarget(AreaObjectKey key) => Speaker;
        public string? UseTarget(AreaObjectKey key) => Trigger;
        public bool ExitClosed(AreaObjectKey key) => Closed;
        public string? DoorTarget(AreaObjectKey key) => Door;
        public string? InventoryTarget(AreaObjectKey key) => Item;
        public HeroClickFacts ClickFacts(string target, bool alt, bool shift) => new(true, false, false, false, Combat, Kind, TargetDead: Dead, Alt: alt, Shift: shift);
        public bool WorldHoldsPress() => false;
        public bool ChoiceHoldsPress() => false;
        public void EndDoorWalk() { }
        public bool EnterCombatMode(AreaObjectKey key, ObjectPressKeys keys) => EntersCombatMode(key, keys) && (Combat = true);
        public bool ActsFromHere(HeroClickGoal goal, string target) => true;
        public bool StrikesFromHere(AreaObjectRecord target) => true;
        public void ReadyWeapon() => Combat = true;
        public bool AnotherHasTheTurn => false;
        public void WaitForTurn() { }
        // As the client's own: a corpse with Alt goes on, a companion is refused without the left Alt, a thing is attacked with Alt.
        public bool Attack(AreaObjectKey key, ObjectPressKeys keys)
        {
            if (!Combat) return false;
            if (!Creature) { if (!keys.Alt || ThingAttack(key).Kind == AreaHeroObjectClickKind.NotAttack) return false; Did = "Attack"; return true; }
            if (Dead) return !keys.Alt;
            if (!Companion || keys.LeftAlt) Did = Throwing ? "Throw" : "Attack";
            return true;
        }
        public void EndAttack() { }
        private bool Goal(string? name, bool alt, string did)
        {
            if (name is null) return false;
            if (HeroClickRules.Decide(ClickFacts(name, alt, false)).Goal is var goal and not HeroClickGoal.None) Did = goal == HeroClickGoal.Pickup ? "Take" : did;
            return Did is not null || did != "Talk";
        }
        public bool Talk(AreaObjectKey key, ObjectPressKeys keys) => Goal(Speaker, false, "Talk");
        public bool Use(AreaObjectKey key, ObjectPressKeys keys) => Closed && Trigger is not null || Goal(Trigger, false, "Use");
        public bool UseDoor(AreaObjectKey key, ObjectPressKeys keys) => Goal(Door, keys.Alt && Combat, "Open");
        public bool TakeOrSearch(AreaObjectKey key, ObjectPressKeys keys, out bool atOnce) { atOnce = false; return Goal(Item, keys.Alt, Dead ? "Search" : "Open"); }
        public void SetApproachGait() { }
    }

    private static World Of(string kind) => kind switch
    {
        "talker" => new() { Speaker = "npc:1", Kind = HeroClickTarget.Critter },
        "attacker" => new() { Speaker = "npc:1", Kind = HeroClickTarget.Critter, Attacks = true },
        "thrown at" => new() { Speaker = "npc:1", Kind = HeroClickTarget.Critter, Attacks = true, Throwing = true },
        "companion" => new() { Speaker = "npc:1", Kind = HeroClickTarget.Critter, Companion = true },
        "body" => new() { Item = "inv:1", Kind = HeroClickTarget.Critter, Dead = true },
        "door" => new() { Door = "door:1", Kind = HeroClickTarget.Portal },
        "chest" => new() { Item = "inv:1", Kind = HeroClickTarget.Container },
        "thing" => new() { Item = "inv:1", Kind = HeroClickTarget.Item },
        "exit" => new() { Trigger = "obj:1", Kind = HeroClickTarget.Scenery },
        "closed exit" => new() { Trigger = "obj:1", Kind = HeroClickTarget.Scenery, Closed = true },
        _ => new() { Kind = HeroClickTarget.Other },
    };

    [TestMethod]
    [DataRow("talker", "Talk", "Attack")]
    [DataRow("attacker", "Attack", "Attack")]
    [DataRow("thrown at", "Throw", "Throw")]
    [DataRow("companion", "Talk", "-a companion, no attack")]
    [DataRow("body", "Search", "Search")]
    [DataRow("door", "Open", "Open")]
    [DataRow("chest", "Open", "Open")]
    [DataRow("thing", "Take", "Take")]
    [DataRow("exit", "Use", "Use")]
    [DataRow("closed exit", "-no way through", "-no way through")]
    [DataRow("tree", "", "")]
    public void The_word_is_what_the_press_then_does(string kind, string calm, string combat)
    {
        foreach (var (mode, expected) in new[] { (false, calm), (true, combat) })
        {
            var world = Of(kind);
            world.Combat = mode;
            var press = new AreaObjectPress(world);
            var keys = PadTargetWords.Keys(mode, world.Dead);
            Assert.AreEqual(new ObjectPressKeys(Alt: mode && kind == "body"), keys, $"{kind}: Alt goes only with the press on the dead in combat mode");
            var word = PadTargetWords.Of(press.WouldDo(Thing, keys), world.Dead ? PadTargetThing.Body : PadTargetThing.Other);
            Assert.AreEqual(expected.StartsWith('-') ? new PadTargetWord(expected[1..], false) : expected.Length == 0 ? default : new PadTargetWord(expected, true), word, $"{kind}, combat mode {mode}");
            press.PressByKey(Thing, keys);
            Assert.AreEqual(word.Acts ? word.Text : null, world.Did, $"{kind}, combat mode {mode}: the press does what the word says");
            // The attack of the menu: what it answers is what it does, with the weapon ready or not.
            world = Of(kind);
            (world.Combat, press) = (mode, new AreaObjectPress(world));
            var attack = press.WouldAttack(Thing, new(Alt: true, LeftAlt: true));
            press.AttackByKey(Thing, new(Alt: true, LeftAlt: true));
            Assert.AreEqual(attack.Goal == HeroClickGoal.None ? null : attack.Throws ? "Throw" : "Attack", world.Did, $"{kind}, combat mode {mode}: the attack");
        }
    }

    [TestMethod]
    public void What_holds_every_press_back_comes_before_what_the_press_would_do()
    {
        ObjectPressAnswer talk = new(ObjectPressBranch.Talk, HeroClickGoal.Talk);
        Assert.AreEqual(new("Talk", true), PadTargetWords.Now(false, false, talk));
        Assert.AreEqual(new("not your turn", false), PadTargetWords.Now(false, true, talk));
        Assert.AreEqual(new("not now", false), PadTargetWords.Now(true, true, talk));
    }

    [TestMethod]
    public void Every_goal_and_every_refusal_has_a_word_and_an_open_door_closes()
    {
        Assert.AreEqual(new("Close", true), PadTargetWords.Of(new(ObjectPressBranch.Door, HeroClickGoal.UseObject), PadTargetThing.OpenDoor));
        foreach (var goal in Enum.GetValues<HeroClickGoal>().Where(goal => goal != HeroClickGoal.None))
            Assert.IsTrue(PadTargetWords.Of(new(ObjectPressBranch.Use, goal)) is { Acts: true, Text.Length: > 0 }, goal.ToString());
        foreach (var refusal in Enum.GetValues<ObjectPressRefusal>().Where(refusal => refusal != ObjectPressRefusal.None))
            Assert.IsTrue(PadTargetWords.Of(new(ObjectPressBranch.Use, Refusal: refusal)) is { Acts: false, Text: not "not now" and { Length: > 0 } }, refusal.ToString());
    }
}
