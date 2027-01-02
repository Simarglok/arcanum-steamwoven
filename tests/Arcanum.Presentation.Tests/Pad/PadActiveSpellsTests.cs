using Arcanum.Input;
using Arcanum.Presentation.Pad;

namespace Arcanum.Presentation.Tests.Pad;

/// <summary>The spells that are kept up: their row over health, the layer the D-pad held down leads to, and the held buttons that end them.</summary>
[TestClass]
public sealed class PadActiveSpellsTests
{
    private static readonly PadLook[] Looks = [new(), new(1.25), new(1.5), new(1, true), new(1.5, true)];

    private static double Measure(string text, double size, bool heavy) => text.Length * size * (heavy ? .55 : .5);

    private static PadActiveSpell Spell(int run, string name = "Shield of Protection") => new(run, run, name, "spell " + run, 2, 10);

    private static PadActiveSpells Two => new(3, [Spell(7), Spell(9, "Agility of Fire")], 24, 75) { Pulse = 1 };

    internal sealed class Port : IPadActiveSpellsPort
    {
        public readonly List<string> Done = [];
        public PadActiveSpells? Active { get; set; } = Two;
        public IReadOnlyList<(string Name, string Value)> Facts { get; set; } = [("Armour", "+30"), ("Takes from each blow", "10 of each kind")];
        public IReadOnlyList<(string Name, string Value)> Does(PadActiveSpell spell) => Facts;
        public void End(int run) { Done.Add("end " + run); Active = Active! with { Spells = [.. Active.Spells.Where(spell => spell.Run != run)] }; }
        public void Tell(string text) => Done.Add(text);
        public void ShowHollows() => Done.Add("hollows");
        public double Measure(string text, double size, bool heavy) => PadActiveSpellsTests.Measure(text, size * TestLook.Now.Text, heavy);
        public PadLook Look => TestLook.Now;
    }

    private static (Port Port, PadWorldPageTests.Port World, PadActiveSpellsPage Page, PadDriver Pad) Opened(PadHoldMode holds = PadHoldMode.Hold)
    {
        var (port, world) = (new Port(), new PadWorldPageTests.Port { HasCompanions = true });
        PadStack? stack = null;
        var page = new PadActiveSpellsPage(port, () => stack!);
        world.Page = new PadWorldPage(world, world, new PadGait(), () => PadGaitChoice.Tilt, active: page);
        world.Stack = stack = new PadStack(PadOriginalPage.Pages(() => { }, null, world.Page)) { Menu = () => world.Done.Add("menu"), OpenPages = () => world.Done.Add("pages") };
        return (port, world, page, new PadDriver(stack, holds).Wait(.1));
    }

    internal static IEnumerable<Func<PadScene>> Scenes()
    {
        yield return () =>
        {
            var (port, world, _, pad) = Opened();
            pad.Hold(ControllerButtons.DpadDown, .6).Wait(.5);
            return new("the active spells", pad, () => string.Join(", ", port.Done.Concat(world.Done)), () => { });
        };
    }

    [TestMethod]
    public void The_cross_held_down_leads_to_them_and_pressed_it_stays_what_it_was()
    {
        var (_, world, _, pad) = Opened();
        pad.Down(ControllerButtons.DpadDown).Wait(.1);
        Assert.IsEmpty(world.Done, "it waits for the release");
        pad.Up(ControllerButtons.DpadDown).Wait(.05);
        CollectionAssert.AreEqual(new[] { "companions" }, world.Done);
        StringAssert.Contains(pad.Prompts, "D-pad Down Companions");
        Assert.DoesNotContain("active", pad.Prompts, "the row itself names the hold");
        pad.Down(ControllerButtons.DpadDown).Wait(.6);
        Assert.AreEqual((PadActiveSpellsPage.Id, 1), (pad.Top, world.Done.Count));
        pad.Up(ControllerButtons.DpadDown).Wait(.1);
        Assert.AreEqual((PadActiveSpellsPage.Id, "active 7", true), (pad.Top, pad.Stack.Focus, pad.Stack.StopsWorld), "the first one has the focus, and the world waits");
        Assert.AreEqual("Hold: End the spell|Hold: End all|Back", string.Join('|', PadPicture.Pills(pad.Stack.Prompts(GlyphFamily.Xbox), Measure).Select(pill => pill.Words)));
        pad.Press(ControllerButtons.DpadRight);
        Assert.AreEqual("active 9", pad.Stack.Focus);
        pad.Press(ControllerButtons.DpadRight);
        Assert.AreEqual("active 7", pad.Stack.Focus, "the free place takes none: from the last it goes to the first");
        pad.Press(ControllerButtons.B);
        Assert.AreEqual(PadLayer.World, pad.Top);
    }

    [TestMethod]
    public void A_held_ends_one_X_held_all_and_the_last_one_closes_the_layer()
    {
        var (port, _, _, pad) = Opened();
        pad.Hold(ControllerButtons.DpadDown, .6).Press(ControllerButtons.DpadRight);
        pad.Hold(ControllerButtons.A, .8);
        Assert.IsEmpty(port.Done, "a second it takes");
        pad.Hold(ControllerButtons.A, 1.1);
        CollectionAssert.AreEqual(new[] { "end 9", "Agility of Fire ends." }, port.Done);
        Assert.AreEqual((PadActiveSpellsPage.Id, "active 7"), (pad.Top, pad.Stack.Focus), "the other one has the focus");
        pad.Hold(ControllerButtons.A, 1.1);
        Assert.AreEqual(PadLayer.World, pad.Top);

        (port, _, _, pad) = Opened();
        pad.Hold(ControllerButtons.DpadDown, .6).Hold(ControllerButtons.X, 1.1);
        CollectionAssert.AreEqual(new[] { "end 7", "end 9", "All spells end." }, port.Done);
        Assert.AreEqual(PadLayer.World, pad.Top);

        // One that ends by itself takes the layer along too.
        (port, _, _, pad) = Opened();
        pad.Hold(ControllerButtons.DpadDown, .6);
        port.Active = Two with { Spells = [] };
        Assert.AreEqual(PadLayer.World, pad.Wait(.1).Top);
    }

    [TestMethod]
    public void Without_a_spell_the_hold_shows_the_places_and_without_places_there_is_none()
    {
        var (port, world, _, pad) = Opened();
        port.Active = Two with { Spells = [], AMinute = 0, Lasts = null };
        pad.Hold(ControllerButtons.DpadDown, .6);
        Assert.AreEqual(PadLayer.World, pad.Top);
        CollectionAssert.AreEqual(new[] { "hollows", "No spell is active." }, port.Done);
        port.Active = null;
        pad.Hold(ControllerButtons.DpadDown, .6);
        CollectionAssert.AreEqual(new[] { "companions" }, world.Done, "the button then has its press alone");
    }

    private static IReadOnlyList<PadElement> Hud(PadHudFacts facts, PadLook look) => PadHud.Elements(facts, [], look.Widths(Measure), look);

    [TestMethod]
    public void The_row_is_as_wide_as_health_and_has_the_places_the_hero_may_use()
    {
        foreach (var look in Looks)
        {
            var (none, hud) = (Hud(PadHudTests.Calm, look), Hud(PadHudTests.Calm with { Active = Two, LeadsToActive = true }, look));
            PadBox Of(IReadOnlyList<PadElement> elements, string id) => elements.Single(element => element.Id == id).Box;
            Assert.IsFalse(none.Any(element => element.Id.StartsWith("active", StringComparison.Ordinal)), "a hero without such a spell has no row");
            var places = hud.Where(element => element.Id is "active 7" or "active 9" or "active hollow 3").ToArray();
            Assert.HasCount(3, places);
            Assert.IsFalse(hud.Any(element => element.Id == "active hollow 4"), "what the hero's intelligence does not open is not there");
            var health = Of(hud, "health");
            Assert.IsTrue(places.All(place => place.Box is { Width: >= 48 } && place.Box.Bottom == health.Y - PadActiveRow.Over) && places[0].Box.X == health.X, $"{look}");
            var five = Hud(PadHudTests.Calm with { Active = Two with { Places = 5 } }, look);
            Assert.AreEqual(health.Right, Of(five, "active hollow 5").Right, .01);
            Assert.AreEqual(PadActiveRow.High(look), Of(none, "stock").Y - Of(hud, "stock").Y, .01, "the counter goes up by the row");
            Assert.AreEqual(("\u221224 a minute", Of(hud, "fatigue").Y), (hud.Single(element => element.Id == "active cost").Text, Of(hud, "active cost").Y));
            Assert.AreEqual(PadActiveRow.Hold, hud.Single(element => element.Id == "active spells").Text);
            Assert.IsFalse(Hud(PadHudTests.Calm with { Active = Two }, look).Any(element => element.Id == "active spells"), "the words go where the button leads nowhere");
            Assert.IsFalse(hud.Any(element => element.Text.Contains("Kept up", StringComparison.Ordinal)), "the line above is gone");
        }
    }

    [TestMethod]
    public void Places_without_a_spell_come_and_go_with_the_option()
    {
        var facts = PadHudTests.Calm with { Active = Two with { Hollows = 0 } };
        Assert.IsFalse(Hud(facts, PadLook.Usual).Any(element => element.Id.StartsWith("active hollow", StringComparison.Ordinal)));
        Assert.IsTrue(Hud(facts, PadLook.Usual).Any(element => element.Id == "active 7"), "a spell is always in sight");
        Assert.AreEqual(.5, Hud(facts with { Active = Two with { Hollows = .5 } }, PadLook.Usual).Single(element => element.Id == "active hollow 3").Strength);
        var bare = Hud(facts with { Active = Two with { Spells = [], AMinute = 0, Hollows = 0 } }, PadLook.Usual);
        Assert.AreEqual(Hud(PadHudTests.Calm, PadLook.Usual).Single(element => element.Id == "stock").Box, bare.Single(element => element.Id == "stock").Box, "an empty row that is not seen takes no room");
    }

    [TestMethod]
    public void A_fatigue_that_lasts_less_than_half_a_minute_warns()
    {
        PadElement Of(PadActiveSpells active, string id) => Hud(PadHudTests.Calm with { Active = active }, PadLook.Usual).Single(element => element.Id == id);
        Assert.IsFalse((Two with { Lasts = 30 }).Low);
        Assert.IsFalse((Two with { Lasts = null }).Low);
        Assert.IsTrue(Of(Two, "active 7") is { Marked: false } && Of(Two, "active cost").Ink == PadPicture.Dim);
        var low = Two with { Lasts = 21, Pulse = .4 };
        Assert.IsTrue(Of(low, "active 7") is { Marked: true, Strength: .4 } && Of(low, "active cost") is { Strength: .4 } cost && cost.Ink == PadActiveRow.Warns);
        Assert.IsFalse(Hud(PadHudTests.Calm with { Active = low }, PadLook.Usual).Any(element => element.Id == "active lasts"), "the pulse tells it");
        Assert.AreEqual((.4, 1d, 1d), (Of(low, "active cost").Strength, Of(low, "active cost plate").Strength, Of(low, "fatigue").Strength), "the number pulses, its plate stands");
        Assert.AreEqual(("fatigue for 20 s", 1d), (Of(low with { Pulse = null }, "active lasts").Text, Of(low with { Pulse = null }, "active 7").Strength), "without motion words tell it");
    }

    [TestMethod]
    public void The_cost_stands_beside_the_fatigue_and_in_a_round_inside_its_plate()
    {
        foreach (var look in Looks) foreach (var turn in new[] { PadHudTests.Calm with { Points = 9, Fights = true }, PadHudTests.Calm with { Acting = "Wolf", Fights = true } })
        {
            var hud = Hud(turn with { Active = Two }, look);
            var (plate, cost) = (hud.Single(element => element.Id == "fatigue").Box, hud.Single(element => element.Id == "active cost"));
            Assert.IsTrue(PadPicture.Holds(plate, cost.Box), $"{look}");
            StringAssert.StartsWith(cost.Text, "\u221224");
            var texts = PadPicture.DrawHud(hud, Measure, look: look).Where(mark => mark.Kind == PadMarkKind.Text && PadPicture.Holds(plate, mark.Box)).ToArray();
            Assert.HasCount(3, texts);
            Assert.IsFalse(texts.Any(one => texts.Any(other => one != other && PadPlate.Meet(one.Box, other.Box))), $"{look}: {string.Join(", ", texts.Select(text => text.Text + " " + text.Box))}");
            Assert.IsFalse(texts.Any(text => text.Text.EndsWith('…')), $"{look}");
        }
    }

    [TestMethod]
    public void The_plate_tells_what_the_spell_does_and_costs_and_stands_free()
    {
        foreach (var look in Looks) TestLook.With(look, () =>
        {
            var (port, _, page, pad) = Opened();
            pad.Stack.Type = () => new(look, Measure, GlyphFamily.Xbox);
            pad.Hold(ControllerButtons.DpadDown, .6);
            string Lines() => string.Join("; ", page.Elements().Where(element => element.Id.StartsWith("active line", StringComparison.Ordinal)).Select(element => $"{element.Text}: {element.Detail}"));
            Assert.AreEqual("Armour: +30; Takes from each blow: 10 of each kind; Costs: 2 fatigue each 10 s; Both together: 24 a minute; Your fatigue lasts: 75 s", Lines());
            var (plate, elements) = (page.Elements().Single(element => element.Id == "active plate").Box, pad.Stack.Elements(page));
            Assert.IsFalse(Hud(PadHudTests.Full with { Active = Two with { Open = true } }, look).Any(element => element.Id is "health" or "fatigue" or "stock" && PadPlate.Meet(element.Box, plate)), $"{look}: what stands at the left stays in sight");
            Assert.IsTrue(plate is { Right: <= 1824, Y: >= 54 }, $"{look}: {plate}");
            foreach (var element in elements.Where(element => element.Text.Length > 0))
                Assert.IsTrue(PadPicture.Holds(plate, element.Box) && PadPicture.Fits(element, false, GlyphFamily.Xbox, Measure), $"{look}: {element.Text}");
            port.Facts = [(string.Empty, "Something stands between you and the blow. It gets thinner with each one, and when it is gone you will know.")];
            port.Active = Two with { Spells = [Spell(7)], AMinute = 12, Lasts = null };
            Assert.AreEqual("Costs: 2 fatigue each 10 s; Your fatigue lasts: more than 10 min", Lines());
            Assert.IsTrue(page.Elements().Single(element => element.Id == "active text") is { Kind: PadElementKind.Reading });
            Assert.IsFalse(PadPicture.DrawHud(pad.Stack.Elements(page), Measure, look: look).Any(mark => mark.Text.EndsWith('\u2026')), $"{look}: its text is not cut");
            Assert.IsEmpty(PadLayerCheck.Faults(page));
        });
    }

    [TestMethod]
    public void Times_and_costs_are_told_in_round_numbers()
    {
        foreach (var (seconds, text) in new[] { (.2, "1 s"), (7.4, "7 s"), (12.4, "10 s"), (28, "30 s"), (89, "90 s"), (90, "2 min"), (430, "7 min") }) Assert.AreEqual(text, PadActiveSpells.TimeOf(seconds));
        Assert.AreEqual(("\u22125 a minute", "\u22125/min"), (PadActiveSpells.CostOf(4.5), PadActiveSpells.CostOf(4.5, brief: true)));
    }
}
