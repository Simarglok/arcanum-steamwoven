using Arcanum.Data.Area;
using Arcanum.Input;
using Arcanum.Presentation.Pad;
using Arcanum.World;

namespace Arcanum.Presentation.Tests.Pad;

/// <summary>The names of what is near, played by a simulated pad: at the things, as a list in groups, A and B.</summary>
[TestClass]
public sealed class PadNamesPageTests
{
    private static AreaObjectKey Key(int index) => new(new string('a', 64), 1, AreaSourceKind.Mobile, 1, index, index * 100L, new string('b', 64), 100);

    private static PadNamed Thing(int index, double x, double y, PadNearKind kind = PadNearKind.Thing, string? name = null) => new(Key(index), name ?? "Thing " + index, kind, index, new(x, y, 60, 100));

    // The client in small: the mark follows the focus once a frame, and the target of the world comes back when the names go.
    private sealed class Game : IPadNamesPort
    {
        public readonly PadWorldPageTests.Port World = new();
        public readonly PadStack Stack;
        public readonly PadNamesPage Page;
        public readonly PadDriver Pad;
        public AreaObjectKey? Chosen;

        public Game(params PadNamed[] near)
        {
            Near = near;
            World.Page = new PadWorldPage(World, World, new PadGait(), () => PadGaitChoice.Tilt);
            World.Stack = Stack = new PadStack(PadOriginalPage.Pages(() => { }, null, World.Page));
            Page = new PadNamesPage(this, World.Page, () => Stack.Held(PadNamesPage.Id), id => Stack.SetFocus(id), () => Stack.Close(PadNamesPage.Id));
            World.HasNear = true;
            World.Names = () => { Stack.Open(Page); Page.Begin(World.Target?.Key); };
            Pad = new PadDriver(Stack).Wait(.1);
        }

        public bool OnlyChooses { get; set; }
        public IReadOnlyList<PadNamed>? Near { get; set; }
        public PadWorldTarget? Target => World.Target;
        public IReadOnlyList<PadBox> Hud { get; set; } = [];
        public IReadOnlyList<PadBox> Speech { get; set; } = [];
        public PadBox Free => World.Free;
        public double Measure(string text, double size, bool heavy) => World.Measure(text, size, heavy);
        public PadLook Look => TestLook.Now;
        public void Choose() => Chosen = Target!.Key;

        public Game Frame()
        {
            World.NamesStand = Open && Page.ListBox is null;
            if (Open) World.Target = Page.Marked is { } marked && Near!.FirstOrDefault(thing => thing.Key == marked) is { } thing ? new(marked, thing.Name, [], thing.Body, thing.Body) : null;
            Pad.Wait(.01);
            return this;
        }
        public Game Press(params ControllerButtons[] buttons) { foreach (var button in buttons) { Pad.Press(button); Frame(); } return this; }
        public bool Open => Stack.Top == Page;
        public string? Focus => Page.Marked is { } key ? Near!.First(thing => thing.Key == key).Name : null;
        public string[] Shown => [.. Page.Elements().Where(element => element.Kind == PadElementKind.Entry && element.TakesFocus).Select(element => element.Text)];
        public PadBox Box(string name) => Page.Elements().First(element => element.Kind == PadElementKind.Entry && element.Text == name).Box;
    }

    private static PadNamed[] Row(int count) => [.. Enumerable.Range(1, count).Select(i => Thing(i, 100 + i * 220, 500))];

    private static bool Meet(PadBox a, PadBox b) => a.X < b.Right && b.X < a.Right && a.Y < b.Bottom && b.Y < a.Bottom;

    [TestMethod]
    public void Six_names_stand_at_their_things_and_seven_are_a_list()
    {
        var game = new Game(Row(6)).Press(ControllerButtons.DpadUp);
        Assert.IsTrue(game.Open && game.Page.ListBox is null);
        foreach (var thing in game.Near!)
        {
            var box = game.Box(thing.Name);
            Assert.IsTrue(box.Bottom < thing.Body.Y && thing.Body.Y - box.Bottom < 20 && Math.Abs(box.CentreX - thing.Body.CentreX) < 1, $"{thing.Name}: {box}");
        }
        Assert.AreEqual(string.Empty, string.Join("; ", PadLayerCheck.Faults(game.Page)));
        Assert.IsFalse(game.World.Page!.Elements().Any(element => element.Text.Length > 0), "the plate of the target is no second name");
        Assert.AreEqual(1, game.World.Page.Elements().Count(element => element.Kind == PadElementKind.Ring), "its mark stays");
        Assert.IsTrue(game.Page.Elements().Any(element => element.Id == "line text" && element.Text == "Thing 1" && element.Detail == "1 of 6, 1 step"));

        game = new Game(Row(7)).Press(ControllerButtons.DpadUp);
        Assert.IsTrue(game.Page.ListBox is not null);
        CollectionAssert.AreEqual(game.Near!.Select(thing => thing.Name).ToArray(), game.Shown, "nearest first");
        Assert.AreEqual("Thing 1", game.Focus, "the press that opens the list moves nothing in it");
        game.Pad.Hold(ControllerButtons.DpadUp, .05); game.Frame();
        Assert.AreEqual("Thing 7", game.Focus, "the next one does, round the end");
        Assert.AreEqual(string.Empty, string.Join("; ", PadLayerCheck.Faults(game.Page)));
        Assert.IsTrue(game.World.Page!.Elements().Any(element => element.Kind == PadElementKind.Ring) && game.World.Page.Elements().Any(element => element.Id == "name"), "the one in focus has its mark and its plate");
    }

    // A seventh that comes while the names stand makes them a list; the focus stays, and it is a list until it is closed.
    [TestMethod]
    public void The_list_comes_when_a_seventh_does_and_stays()
    {
        var game = new Game(Row(6)).Press(ControllerButtons.DpadUp, ControllerButtons.RB);
        Assert.AreEqual("Thing 2", game.Focus);
        game.Near = Row(7); game.Frame();
        Assert.AreEqual(("Thing 2", true), (game.Focus, game.Page.ListBox is not null));
        game.Near = Row(3); game.Frame();
        Assert.AreEqual(("Thing 2", true), (game.Focus, game.Page.ListBox is not null));
        game.Press(ControllerButtons.B, ControllerButtons.DpadUp);
        Assert.IsTrue(game.Open && game.Page.ListBox is null);
    }

    [TestMethod]
    public void Names_over_each_other_go_up_and_become_a_list_when_that_does_not_help()
    {
        var game = new Game(Thing(1, 900, 500), Thing(2, 930, 500), Thing(3, 960, 500)).Press(ControllerButtons.DpadUp);
        PadBox[] boxes = [game.Box("Thing 1"), game.Box("Thing 2"), game.Box("Thing 3")];
        Assert.IsTrue(game.Page.ListBox is null && boxes[1].Y < boxes[0].Y && boxes[2].Y < boxes[1].Y);
        Assert.IsFalse(Meet(boxes[0], boxes[1]) || Meet(boxes[1], boxes[2]));
        Assert.IsTrue(new Game([.. Enumerable.Range(1, 6).Select(i => Thing(i, 900, 500))]).Press(ControllerButtons.DpadUp).Page.ListBox is not null, "the sixth would stand too far from its thing");
        Assert.IsTrue(new Game(Thing(1, 900, 130), Thing(2, 900, 130)).Press(ControllerButtons.DpadUp).Page.ListBox is not null, "there is no room above");
    }

    [TestMethod]
    public void No_name_and_no_list_covers_the_HUD()
    {
        var spell = new PadBox(1500, 300, 324, 40);
        var game = new Game(Thing(1, 1600, 400)) { Hud = [spell] }.Press(ControllerButtons.DpadUp);
        Assert.IsTrue(game.Page.ListBox is null && game.Box("Thing 1").Bottom < spell.Y);
        game.Near = [Thing(1, 1600, 150)]; game.Frame();
        Assert.IsTrue(game.Page.ListBox is { } list && list.Y > spell.Bottom, "at the clock there is no place above, and the list begins under what the HUD has there");
        foreach (var thing in new[] { Thing(1, 200, 960), Thing(1, 400, 900), Thing(1, 250, 220) })
        {
            game = new Game(thing).Press(ControllerButtons.DpadUp);
            Assert.IsFalse(game.Page.Elements().Any(element => !element.Hidden && PadWorldPage.HudPlaces.Any(place => Meet(place, element.Box))), thing.Body.ToString());
        }
    }

    [TestMethod]
    public void A_name_leaves_a_spoken_text_free_and_becomes_no_list_for_it()
    {
        var game = new Game(Thing(1, 900, 500)).Press(ControllerButtons.DpadUp);
        var speech = game.Box("Thing 1") with { Width = 400 };
        game.Speech = [speech]; game.Frame();
        Assert.IsTrue(game.Page.ListBox is null && game.Box("Thing 1").Bottom <= speech.Y, game.Box("Thing 1").ToString());
        // No room beside so much text: the name stands where it stood.
        game.Speech = [speech with { Y = 60, Height = 460 }]; game.Frame();
        Assert.AreEqual((true, speech.Y), (game.Page.ListBox is null, game.Box("Thing 1").Y));
    }

    [TestMethod]
    public void The_list_stands_in_groups_and_RB_and_LB_go_from_one_to_the_next()
    {
        PadNamed[] near = [.. Row(6), Thing(7, 900, 700, PadNearKind.Person, "Virgil"), Thing(8, 900, 700, PadNearKind.Other, "Fountain"), Thing(9, 900, 700, PadNearKind.DoorOrChest, "Chest")];
        var game = new Game(near);
        game.World.Target = null;
        game.Press(ControllerButtons.DpadUp);
        Assert.AreEqual("Thing 1", game.Focus, "without a target the nearest");
        CollectionAssert.AreEqual(new[] { "Virgil", "Chest", "Thing 1", "Thing 2", "Thing 3", "Thing 4", "Thing 5", "Thing 6", "Fountain" }, game.Shown);
        PadElement[] Words() => [.. game.Page.Elements().Where(element => element.Id.StartsWith("group ", StringComparison.Ordinal) && element.Kind == PadElementKind.Label)];
        CollectionAssert.AreEqual(new[] { "People", "Doors, chests", "Things", "Other" }, Words().Select(word => word.Text).ToArray());
        CollectionAssert.AreEqual(new[] { "Virgil", "Chest", "Thing 1", "Fountain" }.Select(name => game.Box(name).Y).ToArray(), Words().Select(word => word.Box.Y).ToArray(), "each beside its first row");
        Assert.AreEqual("A Talk, X More, B Back, RB Next group", game.Pad.Prompts);
        foreach (var name in new[] { "Fountain", "Virgil", "Chest", "Thing 1" }) Assert.AreEqual(name, game.Press(ControllerButtons.RB).Focus);
        foreach (var name in new[] { "Chest", "Virgil", "Fountain" }) Assert.AreEqual(name, game.Press(ControllerButtons.LB).Focus);
        Assert.AreEqual(string.Empty, string.Join("; ", PadLayerCheck.Faults(game.Page)));
    }

    [TestMethod]
    public void A_acts_on_the_one_in_focus_and_B_closes()
    {
        var game = new Game(Row(3));
        game.World.Target = new(Key(2), "Thing 2", [], default, default);
        game.Press(ControllerButtons.DpadUp);
        Assert.AreEqual("Thing 2", game.Focus, "it opens on the target");
        game.Press(ControllerButtons.DpadRight);
        Assert.AreEqual(("Thing 3", "A Talk, X More, B Back"), (game.Focus, game.Pad.Prompts));
        game.Press(ControllerButtons.A);
        Assert.AreEqual((false, (AreaObjectKey?)Key(3), "press"), (game.Open, game.Chosen, string.Join(",", game.World.Done)), "once, also when the button is let go");
        game.Press(ControllerButtons.DpadUp, ControllerButtons.B);
        Assert.AreEqual((false, "press"), (game.Open, string.Join(",", game.World.Done)), "B only closes");
        game.World.Word = new("dead", false);
        game.Press(ControllerButtons.DpadUp, ControllerButtons.A);
        Assert.IsTrue(game.Open && game.World.Done.Count == 1, "what A cannot do it does not do here either");
    }

    [TestMethod]
    public void In_the_turn_of_a_round_A_only_chooses()
    {
        var game = new Game(Row(3)) { OnlyChooses = true };
        game.World.Word = new("too few points", false);
        game.Press(ControllerButtons.DpadUp, ControllerButtons.DpadRight);
        var focus = game.Focus;
        StringAssert.StartsWith(game.Pad.Prompts, "A Choose");
        game.Press(ControllerButtons.A);
        Assert.AreEqual((false, focus, 0), (game.Open, game.Near!.First(thing => thing.Key == game.Chosen).Name, game.World.Done.Count), "chosen, and nothing ordered");
    }

    [TestMethod]
    public void X_opens_the_menu_of_the_one_in_focus_and_B_leads_from_it_into_the_world()
    {
        foreach (var near in new[] { 3, 7 })
        {
            var game = new Game(Row(near)).Press(ControllerButtons.DpadUp, ControllerButtons.DpadDown);
            var (list, focus) = (game.Page.ListBox is not null, game.Page.Marked);
            Assert.AreEqual((near == 7, "A Talk, X More, B Back"), (list, game.Pad.Prompts));
            game.Press(ControllerButtons.X);
            Assert.IsTrue(game.Stack.Top == game.World.Page!.Menu && game.Page.ListBox is null == !list && !game.Stack.Layers.Contains(game.Page), "the names go");
            Assert.AreEqual((focus, focus, 0), (game.Chosen, game.World.Target?.Key, game.World.Done.Count));
            game.Press(ControllerButtons.B);
            Assert.AreEqual((PadLayer.World, 0), (game.Pad.Top, game.World.Done.Count));
        }
        // What A cannot do is in the menu all the same.
        var other = new Game(Row(7));
        other.World.Word = new("dead", false);
        other.Press(ControllerButtons.DpadUp);
        Assert.AreEqual("X More, B Back", other.Pad.Prompts);
        other.Press(ControllerButtons.X);
        Assert.IsFalse(other.Open);
    }

    internal static IEnumerable<Func<PadScene>> Scenes()
    {
        static PadScene Scene(string name, int near, bool noFoe)
        {
            var game = new Game(Row(near));
            game.World.AttacksNoFoe = noFoe;
            game.Press(ControllerButtons.DpadUp); game.Pad.Wait(.5); game.Frame();
            return new(name, game.Pad, () => string.Join(", ", game.World.Done) + " at " + game.Chosen?.SourceIndex, () => game.Frame());
        }
        yield return () => Scene("names", 3, false);
        yield return () => Scene("names as a list", 7, false);
        yield return () => Scene("names, no foe", 3, true);
    }

    [TestMethod]
    public void An_attack_on_no_foe_is_asked_first_here_too()
    {
        var game = new Game(Row(2));
        (game.World.Word, game.World.AttacksNoFoe) = (new("Attack", true), true);
        game.Press(ControllerButtons.DpadUp, ControllerButtons.A);
        Assert.IsTrue(game.Stack.Top == game.World.Page!.Question && game.World.Done.Count == 0);
    }

    // Two presses in one frame: the mark is still at the first thing when A comes, so A waits for it.
    [TestMethod]
    public void A_does_nothing_before_the_mark_is_at_the_focus()
    {
        var game = new Game(Row(2)).Press(ControllerButtons.DpadUp);
        game.Pad.Press(ControllerButtons.RB, ControllerButtons.A);
        Assert.IsTrue(game.Open && game.World.Done.Count == 0);
        game.Frame().Press(ControllerButtons.A);
        Assert.AreEqual(Key(2), game.Chosen);
    }

    [TestMethod]
    public void The_names_follow_their_things_and_go_with_them()
    {
        var game = new Game(Row(3)).Press(ControllerButtons.DpadUp, ControllerButtons.RB);
        var before = game.Box("Thing 2");
        game.Near = [.. game.Near!.Select(thing => thing with { Body = thing.Body with { X = thing.Body.X + 40, Y = thing.Body.Y - 30 } })];
        game.Frame();
        Assert.AreEqual((before.X + 40, before.Y - 30), (game.Box("Thing 2").X, game.Box("Thing 2").Y));
        // Another window of the map: for a moment nothing is known, and the focus waits.
        var near = game.Near;
        game.Near = null; game.Pad.Wait(.05);
        Assert.AreEqual(0, game.Page.Elements().Count);
        game.Near = near; game.Pad.Wait(.05); game.Frame();
        Assert.AreEqual("Thing 2", game.Focus);
        game.Near = [near![0], near[2]]; game.Pad.Wait(.05);
        CollectionAssert.AreEqual(new[] { "Thing 1", "Thing 3" }, game.Shown);
        Assert.AreEqual("Thing 3", game.Focus, "the next takes the focus");
        game.Near = []; game.Pad.Wait(.05);
        CollectionAssert.AreEqual(new[] { "Nothing is near" }, game.Shown);
        Assert.AreEqual(string.Empty, string.Join("; ", PadLayerCheck.Faults(game.Page)));
        game.Pad.Press(ControllerButtons.B);
        Assert.IsFalse(game.Open);
    }

    [TestMethod]
    public void With_nothing_near_there_is_no_prompt_and_no_layer()
    {
        var game = new Game(Row(1));
        Assert.IsTrue(game.Pad.Prompts.EndsWith("D-pad Up Nearby", StringComparison.Ordinal), game.Pad.Prompts);
        game.World.HasNear = false;
        Assert.IsFalse(game.Pad.Prompts.Contains("Nearby", StringComparison.Ordinal));
        game.Press(ControllerButtons.DpadUp);
        Assert.IsFalse(game.Open);
    }
}
