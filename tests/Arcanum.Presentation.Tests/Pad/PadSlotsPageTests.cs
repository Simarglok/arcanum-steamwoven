using Arcanum.Input;
using Arcanum.Presentation.Pad;
using Arcanum.Simulation.Hotkeys;

namespace Arcanum.Presentation.Tests.Pad;

/// <summary>The ten slots and the two last actions played by a simulated pad: in the world, with LT and in the choice of a target; and what a slot says of its entry.</summary>
[TestClass]
public sealed class PadSlotsPageTests
{
    private static readonly PadSlotWhy Tired = new("too tired", "Not enough strength for it.");

    internal sealed class Port : IPadSlotsPort
    {
        public readonly List<string> Done = [];
        public PadHoldMode Holds;
        public Action<int>? OnUse;
        public PadSlot[] Set = [.. Enumerable.Range(1, 12).Select(i => new PadSlot("Name " + i, i + " left", Picture: "thing " + i) { Count = i })];
        public IReadOnlyList<PadSlot> Slots => Set;
        public bool NearShown { get; set; } = true;
        public bool EmptyShown { get; set; } = true;
        public int ShownEmpty;
        public void ShowEmpty() => ShownEmpty++;
        public int? Own { get; set; }
        public bool HasNames { get; set; } = true;
        public GlyphFamily Family { get; set; } = TestLook.Family;
        public double Measure(string text, double size, bool heavy) => text.Length * size * .5 * TestLook.Now.Text;
        public PadLook Look => TestLook.Now;
        public void Use(int place) { Done.Add("use " + (place + 1)); OnUse?.Invoke(place); }
        public void Tell(string text) => Done.Add("tell " + text);
        public void OpenNames() => Done.Add("names");
        public bool HasCompanions { get; set; } = true;
        public void OpenCompanions() => Done.Add("companions");
    }

    private sealed class Choice : IPadChoicePort
    {
        public readonly List<string> Done = [];
        public bool Meant = true;
        public PadChoiceView? View => new("Harm", "a target", new("Cast", true), Meant ? new(default, "Wolf", [], new(930, 460, 60, 130), new(910, 560, 100, 50)) : null, []) { Things = true };
        public IReadOnlyList<PadBox> KeepInView => [];
        public PadBox Free => new(96, 54, 1728, 912);
        public IReadOnlyList<PadBox> Hud => TestLook.Hud;
        public GlyphFamily Family => TestLook.Family;
        public double Measure(string text, double size, bool heavy) => text.Length * size * .5 * TestLook.Now.Text;
        public PadLook Look => TestLook.Now;
        public void Step(int by) => Done.Add("step");
        public void MoveMark(Arcanum.Simulation.Movement.NeighborDirection to) => Done.Add("mark");
        public bool PointAt(double x, double y) => false;
        public void Press() => Done.Add("press");
        public void SpareParty(bool on) => Done.Add("spare");
        public void Leave() => Done.Add("leave");
    }

    private static (Port Port, PadWorldPageTests.Port World, Choice Choice, PadSlotsPage Page, PadDriver Pad) Opened(PadHoldMode holds = PadHoldMode.Hold)
    {
        var (port, world, choice) = (new Port { Holds = holds }, new PadWorldPageTests.Port(), new Choice());
        PadStack? stack = null;
        var page = new PadSlotsPage(port, () => stack!, () => port.Holds);
        world.Page = new PadWorldPage(world, world, new PadGait(), () => PadGaitChoice.Tilt, page);
        world.Stack = stack = new PadStack(PadOriginalPage.Pages(() => { }, null, world.Page, new PadChoicePage(choice, page)));
        return (port, world, choice, page, new PadDriver(stack, holds).Wait(.1));
    }

    internal static IEnumerable<Func<PadScene>> Scenes()
    {
        yield return () =>
        {
            var (port, world, _, _, pad) = Opened();
            Tap(pad).Wait(.5);
            return new("the six other slots", pad, () => string.Join(", ", port.Done.Concat(world.Done)), () => { });
        };
    }

    private static PadDriver Tap(PadDriver pad) => pad.Triggers(1, 0).Wait(.1).Triggers(0, 0).Wait(.05);
    private static PadDriver RightTrigger(PadDriver pad, double left = 0) => pad.Triggers(left, 1).Wait(.05).Triggers(left, 0).Wait(.05);
    private static string Shown(IReadOnlyList<PadElement> elements) => string.Join(" | ", elements.Where(element => element.Text.Length > 0).Select(element => element.Text));

    private static string Pictures(IReadOnlyList<PadElement> elements) => string.Join(" | ", elements.Where(element => element.Picture is not null).Select(element => element.Picture));

    [TestMethod]
    public void The_four_near_ones_lie_on_X_Y_RB_and_RT()
    {
        var (port, world, _, page, pad) = Opened();
        pad.Press(ControllerButtons.X, ControllerButtons.Y, ControllerButtons.RB);
        RightTrigger(pad);
        CollectionAssert.AreEqual(new[] { "use 1", "use 2", "use 3", "use 4" }, port.Done);
        Assert.IsEmpty(world.Done);
        Assert.AreEqual(("thing 1 | thing 2 | thing 3 | thing 4", "1 | 2 | 3 | 4"), (Pictures(page.Near), Shown(page.Near)), "pictures alone, and how many there are");
        Assert.AreEqual(PromptTrigger.Left, page.Near.Single(element => element.Id == "slots").Trigger, "the sign of LT leads to the others");
        port.NearShown = false;
        Assert.IsEmpty(page.Near);
        pad.Press(ControllerButtons.X);
        Assert.AreEqual("use 1", port.Done[^1], "a hidden slot works");
        port.Set = [];
        pad.Press(ControllerButtons.X); Tap(pad);
        Assert.AreEqual((5, PadLayer.World), (port.Done.Count, pad.Top), "without a hero there are none");
    }

    [TestMethod]
    public void LT_held_brings_the_others_until_it_is_let_go()
    {
        var (port, world, _, page, pad) = Opened();
        pad.Triggers(1, 0).Wait(.5);
        Assert.AreEqual(PadSlotsPage.Id, pad.Top);
        Assert.IsTrue(Shown(page.Elements()).Contains("Open while held", StringComparison.Ordinal));
        foreach (var i in Enumerable.Range(5, 8)) StringAssert.Contains(Pictures(page.Elements()), "thing " + i);
        Assert.IsNull(world.Page!.Elements().FirstOrDefault(element => element.Id == "word"), "A is a slot now and no act at the target");
        pad.Press(ControllerButtons.X, ControllerButtons.Y, ControllerButtons.RB);
        RightTrigger(pad, left: 1).Press(ControllerButtons.A, ControllerButtons.B, ControllerButtons.DpadLeft, ControllerButtons.DpadRight);
        CollectionAssert.AreEqual(Enumerable.Range(5, 8).Select(i => "use " + i).ToArray(), port.Done);
        Assert.AreEqual(PadSlotsPage.Id, pad.Top, "it stays as long as LT is down");
        pad.Triggers(0, 0).Wait(.05);
        Assert.AreEqual(PadLayer.World, pad.Top);
        Assert.IsEmpty(world.Done, "nothing of it reached the world");
        Assert.IsNotNull(world.Page.Elements().FirstOrDefault(element => element.Id == "word"));
        // Held and let go without a use closes as well.
        pad.Triggers(1, 0).Wait(PadSlotsPage.Tap + .1).Triggers(0, 0).Wait(.05);
        Assert.AreEqual(PadLayer.World, pad.Top);
        // A slot used within the time of a tap is no tap.
        pad.Triggers(1, 0).Wait(.05).Press(ControllerButtons.X).Triggers(0, 0).Wait(.05);
        Assert.AreEqual(PadLayer.World, pad.Top);
    }

    [TestMethod]
    public void LT_and_down_brings_the_companions()
    {
        var (port, world, _, page, pad) = Opened();
        Tap(pad).Wait(.3);
        Assert.IsTrue(Shown(page.Elements()).Contains("Companions", StringComparison.Ordinal));
        var boxes = page.Elements().Where(element => element.Kind == PadElementKind.Panel).Select(element => element.Box).ToArray();
        foreach (var box in boxes) Assert.AreEqual(1, boxes.Count(other => other.X < box.Right && box.X < other.Right && other.Y < box.Bottom && box.Y < other.Bottom), "no plate lies on another");
        pad.Press(ControllerButtons.DpadDown);
        CollectionAssert.AreEqual(new[] { "companions" }, port.Done);
        Assert.AreEqual(PadLayer.World, pad.Top, "the slots are gone");
        port.HasCompanions = false;
        Tap(pad).Wait(.3).Press(ControllerButtons.DpadDown);
        Assert.HasCount(1, port.Done);
        Assert.IsFalse(Shown(page.Elements()).Contains("Companions", StringComparison.Ordinal));
        Assert.IsEmpty(world.Done);
    }

    [TestMethod]
    public void A_tap_keeps_them_for_one_use_and_a_second_tap_closes_them()
    {
        var (port, _, _, page, pad) = Opened();
        Tap(pad).Wait(2);
        Assert.AreEqual(PadSlotsPage.Id, pad.Top);
        Assert.IsTrue(Shown(page.Elements()).Contains("Again closes", StringComparison.Ordinal));
        Tap(pad);
        Assert.AreEqual(PadLayer.World, pad.Top);
        Assert.IsEmpty(port.Done);
        Tap(pad).Press(ControllerButtons.B);
        Assert.AreEqual((PadLayer.World, "use 10"), (pad.Top, string.Join(",", port.Done)));
        Tap(pad).Press(ControllerButtons.DpadUp);
        Assert.AreEqual((PadLayer.World, "names"), (pad.Top, port.Done[^1]));
    }

    [TestMethod]
    public void With_toggle_nothing_has_to_be_held_or_let_go_in_time()
    {
        var (_, _, _, _, pad) = Opened(PadHoldMode.Toggle);
        pad.Triggers(1, 0).Wait(2).Triggers(0, 0).Wait(.1);
        Assert.AreEqual(PadSlotsPage.Id, pad.Top);
        Tap(pad);
        Assert.AreEqual(PadLayer.World, pad.Top);
    }

    [TestMethod]
    public void An_empty_slot_says_how_to_fill_it_and_a_grey_one_still_asks_the_game()
    {
        var (port, _, _, page, pad) = Opened();
        (port.Set[0], port.Set[1], port.Set[10]) = (PadSlot.Nothing, new("Harm", "5 fatigue", Tired), PadSlot.Nothing);
        pad.Press(ControllerButtons.X, ControllerButtons.Y);
        Tap(pad).Press(ControllerButtons.DpadLeft);
        CollectionAssert.AreEqual(new[] { "tell " + PadSlots.HowToFill(GlyphFamily.Xbox), "use 2", "tell " + PadSlots.NothingYet }, port.Done);
        Assert.AreEqual(1, port.ShownEmpty, "the near one alone brings the empty ones into view");
        port.Set[1] = port.Set[1] with { Picture = "harm", Count = 2 };
        Assert.AreEqual("harm | thing 3 | thing 4", Pictures(page.Near));
        Assert.IsTrue(page.Near.Where(element => element.Id is "slot 1" or "slot 2" or "slot 2 picture" or "slot 2 count").All(element => element.Grey) && !page.Near.Any(element => element.Id.StartsWith("slot 3", StringComparison.Ordinal) && element.Grey));
    }

    [TestMethod]
    public void In_the_choice_the_slots_own_button_confirms_and_another_takes_its_place()
    {
        var (port, _, choice, _, pad) = Opened();
        // The game opens the choice at the press of the slot 1.
        port.OnUse = place => { port.Own = place; pad.Stack.Follow(PadPages.Choice); };
        pad.Press(ControllerButtons.X);
        Assert.AreEqual((PadPages.Choice, 0), (pad.Top, choice.Done.Count), "the press that opens it confirms nothing");
        pad.Press(ControllerButtons.X);
        CollectionAssert.AreEqual(new[] { "press" }, choice.Done);
        pad.Press(ControllerButtons.Y);
        Assert.AreEqual(("use 1,use 2", 1), (string.Join(",", port.Done), choice.Done.Count));
        choice.Meant = false;
        pad.Press(ControllerButtons.Y);
        Assert.AreEqual((2, 1), (port.Done.Count, choice.Done.Count), "with nobody meant its own button does nothing");
        choice.Meant = true;
        // The slot 5 is X with LT; without LT X is the slot 1.
        port.Own = 4;
        pad.Triggers(1, 0).Wait(.05).Press(ControllerButtons.X);
        Assert.AreEqual((2, 2), (port.Done.Count, choice.Done.Count));
        pad.Press(ControllerButtons.B);
        Assert.AreEqual("leave", choice.Done[^1], "B leaves, with LT too");
        pad.Triggers(0, 0).Wait(.05).Press(ControllerButtons.X);
        Assert.AreEqual("use 1", port.Done[^1]);
    }

    [TestMethod]
    public void After_a_tap_the_button_alone_confirms_and_a_half_pulled_LT_still_holds()
    {
        foreach (var holds in new[] { PadHoldMode.Hold, PadHoldMode.Toggle })
        {
            var (port, _, choice, _, pad) = Opened(holds);
            port.OnUse = place => { port.Own = place; pad.Stack.Follow(PadPages.Choice); };
            if (holds == PadHoldMode.Hold) Tap(pad); else pad.Triggers(1, 0).Wait(.5);
            pad.Press(ControllerButtons.X);
            Assert.AreEqual(("use 5", PadPages.Choice), (string.Join(",", port.Done), pad.Top));
            pad.Triggers(0, 0).Wait(.05).Press(ControllerButtons.X);
            Assert.AreEqual(("use 5", 1), (string.Join(",", port.Done), choice.Done.Count), $"{holds}: X alone is still the slot 5");
            pad.Press(ControllerButtons.Y);
            pad.Press(ControllerButtons.X);
            Assert.AreEqual("use 5,use 2,use 1", string.Join(",", port.Done), "after another slot X is the slot 1 again");
        }
        var (kept, _, still, _, goes) = Opened();
        kept.OnUse = place => { if (place != 2) kept.Own = place; goes.Stack.Follow(PadPages.Choice); };
        kept.Set[1] = PadSlot.Nothing;
        Tap(goes).Press(ControllerButtons.X).Press(ControllerButtons.RB).Press(ControllerButtons.Y).Press(ControllerButtons.X);
        Assert.AreEqual(("use 5,use 3,tell " + PadSlots.HowToFill(GlyphFamily.Xbox), 1), (string.Join(",", kept.Done), still.Done.Count), "a slot that opens no choice leaves the one of the slot 5 to X");
        var (half, _, meant, _, at) = Opened();
        half.OnUse = place => { half.Own = place; at.Stack.Follow(PadPages.Choice); };
        at.Triggers(1, 0).Wait(.5).Triggers(.4, 0).Wait(.05).Press(ControllerButtons.X).Press(ControllerButtons.X);
        Assert.AreEqual(("use 5", 1), (string.Join(",", half.Done), meant.Done.Count), "LT eased to .4 is still held");
    }

    [TestMethod]
    public void Everything_is_readable_and_stands_apart_on_every_pad()
    {
        var (port, _, _, page, pad) = Opened();
        port.Set = [.. port.Set.Select(slot => slot with { Name = "Summon the greater elemental of stone" })];
        Tap(pad);
        Assert.IsEmpty(PadLayerCheck.Faults(page));
        foreach (var family in new[] { GlyphFamily.Xbox, GlyphFamily.PlayStation, GlyphFamily.Nintendo, GlyphFamily.SteamDeck })
        {
            port.Family = family;
            foreach (var elements in new[] { page.Near, page.Elements() })
            {
                Assert.IsTrue(elements.All(element => element.Box is { X: >= 96, Right: <= 1824, Y: >= 54, Bottom: <= 1026 }), family.ToString());
                var plates = elements.Where(element => element.Kind == PadElementKind.Panel || element.Id == "slots").Select(element => element.Box).ToArray();
                for (var i = 0; i < plates.Length; i++)
                    foreach (var other in plates.Skip(i + 1)) Assert.IsFalse(PadPlate.Meet(plates[i], other), $"{family}: {plates[i]} and {other}");
                var marks = PadPicture.DrawHud(elements, port.Measure, family);
                foreach (var sign in marks.Where(mark => mark.Kind == PadMarkKind.Sign))
                    Assert.IsFalse(marks.Any(mark => mark.Kind == PadMarkKind.Text && PadPlate.Meet(mark.Box, sign.Box)), $"{family}: the sign {sign.Text} is free");
            }
            Assert.IsTrue(page.Near.All(element => element.Box.Bottom <= PadPicture.PromptLine.Y), "the near ones leave the line of prompts free");
        }
    }

    [TestMethod]
    public void A_filled_slot_is_its_picture_with_the_sign_over_it_and_a_grey_one_dims_it()
    {
        foreach (var look in new[] { PadLook.Usual, new PadLook(1.25), new PadLook(1.5) }) TestLook.With(look, () =>
        {
            var (port, _, _, page, pad) = Opened();
            port.Set[1] = port.Set[1] with { Why = Tired };
            port.Set[3] = port.Set[11] = PadSlot.Nothing;
            Tap(pad);
            foreach (var (elements, filled) in new[] { (page.Near, new[] { 1, 2, 3 }), (page.Elements(), new[] { 5, 6, 7, 8, 9, 10, 11 }) })
            {
                var marks = PadPicture.DrawHud(elements, port.Measure);
                var pictures = marks.Where(mark => mark.Kind == PadMarkKind.Picture).ToArray();
                CollectionAssert.AreEqual(filled.Select(i => "thing " + i).ToArray(), pictures.Select(mark => mark.Text).ToArray(), "one for each filled slot, none for an empty one");
                foreach (var picture in pictures)
                {
                    Assert.AreEqual(picture.Text == "thing 2", picture.Colour.A < 255, picture.Text);
                    var slot = elements.Single(element => element.Picture == picture.Text).Id[..^" picture".Length];
                    var (place, count) = (elements.Single(element => element.Id == slot).Box, marks.Single(mark => mark.Kind == PadMarkKind.Text && PadPlate.Meet(mark.Box, picture.Box)));
                    Assert.IsTrue(count.Box.X > place.CentreX && count.Box.Y > place.CentreY - 2 && PadPicture.Holds(place, count.Box), $"{look.Text}: how many there are stands in the lower corner of {picture.Text}");
                    var sign = marks.Single(mark => mark.Kind == PadMarkKind.Sign && PadPlate.Meet(mark.Box, place));
                    Assert.IsTrue(Math.Abs(sign.Box.CentreX - place.CentreX) < .01 && Math.Abs(sign.Box.CentreY - place.Y) < .01, $"{look.Text}: the sign stands on the upper edge of {picture.Text}");
                    Assert.IsLessThan(.25, Math.Max(0, sign.Box.Bottom - picture.Box.Y) / picture.Box.Height, $"{look.Text}: most of {picture.Text} is seen");
                }
            }
        });
    }

    // The prototype allowed 11 % of the world with the near slots, measured in whole percents. All four shown, it is 11.3 % now: the bars have the width of round 7 of the prototype and the time has its date, both the owner's (2027-01-01).
    // So 11.5 % is the limit, and what grows over it is a finding, not a new limit. The hero stands in the middle.
    [TestMethod]
    public void The_slots_keep_to_the_share_of_the_screen_and_leave_the_hero_and_the_prompts_free()
    {
        var hud = PadLayerCheck.Covered([.. PadHudTests.Plates(PadHudTests.Calm with { Date = "12/30/1885" }), PadHud.Strip(PadLook.Usual)]);
        foreach (var look in new[] { PadLook.Usual, new PadLook(1.25), new PadLook(1.5), new PadLook(1, true), new PadLook(1.5, true) }) TestLook.With(look, () =>
        {
            var (port, _, _, page, _) = Opened();
            foreach (var elements in new[] { page.Near, page.Elements() })
            {
                Assert.IsFalse(elements.Any(element => PadPlate.Meet(element.Box, new(900, 440, 120, 170))), $"{look.Text}: the hero is free");
                Assert.IsFalse(elements.Any(element => PadPlate.Meet(element.Box, PadHud.Strip(look))), $"{look.Text}: the way to the next level is free");
            }
            Assert.IsTrue(page.Near.All(element => element.Box.Bottom <= PadPicture.PromptLine.Y - look.Raise), $"{look.Text}: the line of prompts is free");
            var covered = PadLayerCheck.Covered([.. page.Near.Select(element => element.Box)]);
            Assert.IsTrue(look.Text > 1 || covered + hud < .115, $"{covered:P1} and {hud:P1}");
        });
    }

    private sealed class Game : IPadSlotGame
    {
        public (bool Dead, bool Unconscious) HeroDown { get; set; }
        public bool AnotherHasTheTurn { get; set; }
        public int Points { get; set; } = 10;
        public bool Dear { get; set; }
        public HotkeyItemAction? Action { get; set; } = HotkeyItemAction.Use;
        public bool Prowls { get; set; }
        public bool HasPoints(int cost) => cost <= Points;
        public int ThrowCost { get; set; } = 2;
        public string SpellName(int spell) => "Harm";
        public int? SpellCost(int spell) => spell < 80 ? 5 : null;
        public bool TooDear(int spell) => Dear;
        public string ItemName(string item) => "Potion";
        public HotkeyItemAction? ItemAction(string item) => Action;
        public string SkillName(SkillBarButton skill) => skill.ToString();
        public string PictureOf(HotkeyEntry entry) => entry.Kind == HotkeyKind.Item ? entry.Item! : $"{entry.Kind} {entry.Index}";
    }

    [TestMethod]
    public void A_slot_tells_its_name_with_the_count_or_the_cost_and_why_it_cannot_act()
    {
        var game = new Game();
        string Of(HotkeyEntry entry, int? count = null, bool asksTurn = true) => PadSlots.Of(entry, count, asksTurn, game) is var slot ? $"{slot.Name}, {slot.Note}, {slot.Why?.Short}" : "";
        var (spell, item, prowl) = (HotkeyEntry.ForSpell(33), HotkeyEntry.ForItem("a"), HotkeyEntry.ForSkill(SkillBarButton.Prowling));
        Assert.IsTrue(PadSlots.Of(HotkeyEntry.Empty, null, true, game).Empty);
        Assert.AreEqual(("", "Spell 33", "a"), (PadSlots.Of(HotkeyEntry.Empty, null, true, game).Picture, PadSlots.Of(spell, null, true, game).Picture, PadSlots.Of(item, 1, true, game).Picture));
        Assert.AreEqual("Harm, 5 fatigue, ", Of(spell));
        Assert.AreEqual("Harm, spell, ", Of(HotkeyEntry.ForSpell(100)));
        Assert.AreEqual("Harm, Potion, ", Of(HotkeyEntry.ForItemSpell("staff", 33)));
        Assert.AreEqual("Potion, 3 left, ", Of(item, 3));
        Assert.AreEqual("Prowling, skill, ", Of(prowl));
        game.Prowls = true;
        Assert.AreEqual("Prowling, on, ", Of(prowl));
        game.Dear = true;
        Assert.AreEqual("Harm, 5 fatigue, too tired", Of(spell));
        game.Points = 3;
        Assert.AreEqual("few points", PadSlots.Of(spell, null, true, game).Why!.Short);
        Assert.AreEqual("Potion, 3 left, few points", Of(item, 3));
        game.Action = HotkeyItemAction.Hold;
        Assert.AreEqual("Potion, 3 left, ", Of(item, 3), "a throw takes less than a use");
        game.Points = 1;
        Assert.AreEqual("Potion, 3 left, few points", Of(item, 3));
        game.ThrowCost = 0;
        Assert.AreEqual("Potion, 3 left, ", Of(item, 3), "the Original rules take none");
        game.Action = HotkeyItemAction.Wear;
        Assert.AreEqual("Potion, to wear, ", Of(item, 1), "wearing costs no points");
        game.Action = HotkeyItemAction.Nothing;
        Assert.AreEqual("Potion, 1 left, no use here", Of(item, 1));
        game.AnotherHasTheTurn = true;
        Assert.AreEqual("not your turn", PadSlots.Of(item, 1, true, game).Why!.Short);
        Assert.IsNull(PadSlots.Of(prowl, null, false, game).Why, "the last action asks for no turn, as the key A");
        game.HeroDown = (false, true);
        Assert.AreEqual("unconscious", PadSlots.Of(prowl, null, false, game).Why!.Short);
        game.HeroDown = (true, false);
        Assert.AreEqual("dead", PadSlots.Of(prowl, null, false, game).Why!.Short);
    }
}
