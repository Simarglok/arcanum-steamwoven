using Arcanum.Input;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Simulation.Hotkeys;
using static Arcanum.Input.ControllerButtons;

namespace Arcanum.Presentation.Tests.Pad;

/// <summary>A spell, a thing and a skill go on one of the ten buttons, by the simulated pad.</summary>
[TestClass]
public sealed class PadPutPageTests
{
    private static readonly HotkeyEntry Harm = HotkeyEntry.ForSpell(33), Salve = HotkeyEntry.ForItem("salve"), Prowl = HotkeyEntry.ForSkill(SkillBarButton.Prowling);

    // The bar of the game with its rules: a thing whose name begins alike is of the same kind.
    internal sealed class Bar : IPadPutPort
    {
        public PadLook Look => TestLook.Now;
        public HotkeyEntry[] Entries { get; } = [.. Enumerable.Repeat(HotkeyEntry.Empty, PadSlots.All)];
        public List<string> Done { get; } = [];
        public List<string> Told { get; } = [];
        public HashSet<string> Worn { get; } = [];
        public HashSet<string> Gone { get; } = [];
        public bool Hero { get; set; } = true;
        public bool AnothersTurn { get; set; }
        public IReadOnlyList<PadSlot> Slots => Hero ? [.. Entries.Select(entry => entry.IsEmpty ? PadSlot.Nothing : new PadSlot(NameOf(entry), "note", Picture: NameOf(entry))), PadSlot.Nothing, PadSlot.Nothing] : [];
        public GlyphFamily Family => TestLook.Family;
        public string NameOf(HotkeyEntry entry) => entry.Kind switch { HotkeyKind.Item => entry.Item!, HotkeyKind.Skill => $"skill {entry.Index}", _ => $"spell {entry.Index}" };
        public int? PlaceOf(HotkeyEntry entry) => Array.IndexOf(Entries, entry) is >= 0 and var at ? at : null;
        public HotkeyRefusal Refusal(int place, HotkeyEntry entry) => entry.Kind != HotkeyKind.Item ? HotkeyRefusal.None : Gone.Contains(entry.Item!) ? HotkeyRefusal.NotHeld : Worn.Contains(entry.Item!) ? HotkeyRefusal.Worn
            : entry.Item == "gold" ? HotkeyRefusal.GoldOrAmmunition : Entries.Where((other, i) => i != place && other.Kind == HotkeyKind.Item && other.Item![..3] == entry.Item![..3]).Any() ? HotkeyRefusal.KindOnAnotherSlot : HotkeyRefusal.None;
        public bool Locked(HotkeyEntry? entry) => AnothersTurn && entry?.Kind != HotkeyKind.Item;
        public bool Put(int place, HotkeyEntry entry)
        {
            Done.Add($"put {NameOf(entry)} {place + 1}");
            if (Refusal(place, entry) != HotkeyRefusal.None) return false;
            if (PlaceOf(entry) is { } from) (Entries[from], Entries[place]) = (Entries[place], Entries[from]); else Entries[place] = entry;
            return true;
        }
        public bool Clear(int place) { Done.Add($"clear {place + 1}"); Entries[place] = HotkeyEntry.Empty; return true; }
        public void Tell(string text) => Told.Add(text);
    }

    private static (Bar Bar, PadPutPage Page, TestPage Below, PadDriver Pad) Opened(HotkeyEntry entry, PadHoldMode holds = PadHoldMode.Hold, Action<Bar>? set = null, bool quick = false)
    {
        var bar = new Bar();
        set?.Invoke(bar);
        PadStack stack = null!;
        var page = new PadPutPage(bar, () => stack, () => holds);
        // A page below that uses every button, as the bag does.
        var below = new TestPage(new("page", PadLayer.Row("a", "A", A), PadLayer.Row("x", "X", X), PadLayer.Row("y", "Y", Y), PadLayer.Row("rb", "RB", RB), PadLayer.Row("lt", "LT", PromptTrigger.Left), PadLayer.Row("rt", "RT", PromptTrigger.Right)));
        stack = new(new PadPages(screen => new PadOriginalPage(screen), below));
        stack.Follow("page");
        below.OnDo = action => { if (action == "y") page.Open(entry); };
        var pad = new PadDriver(stack, holds).Wait(.05).Press(Y).Wait(quick ? .02 : .3);
        below.Done.Clear();
        return (bar, page, below, pad);
    }

    internal static IEnumerable<Func<PadScene>> Scenes()
    {
        static PadScene Scene(string name, HotkeyEntry entry, Action<Bar>? set = null)
        {
            var (bar, _, below, pad) = Opened(entry, set: set);
            pad.Wait(.5);
            return new(name, pad, () => string.Join(", ", bar.Done.Concat(bar.Told).Concat(below.Done)), () => { });
        }
        yield return () => Scene("a spell for a button", Harm);
        yield return () => Scene("a thing for a button", Salve, bar => bar.Entries[6] = HotkeyEntry.ForItem("salve 2"));
    }

    private static PadDriver Tap(PadDriver pad) => pad.Triggers(1, 0).Wait(.1).Triggers(0, 0).Wait(.05);
    private static string Entries(Bar bar) => string.Join(",", bar.Entries.Select(entry => entry.IsEmpty ? "-" : bar.NameOf(entry)));

    [TestMethod]
    public void The_ten_places_lie_as_under_the_thumb_and_keep_the_rules_of_the_screen()
    {
        var (bar, page, _, pad) = Opened(Harm, set: bar => bar.Entries[0] = Salve);
        Assert.IsEmpty(PadLayerCheck.Faults(page), string.Join("; ", PadLayerCheck.Faults(page)));
        var places = page.Elements().Where(element => element.TakesFocus).ToArray();
        CollectionAssert.AreEqual(Enumerable.Range(1, 10).Select(i => "slot " + i).ToArray(), places.Select(place => place.Id).ToArray());
        foreach (var (a, b) in places.SelectMany((a, i) => places.Skip(i + 1).Select(b => (a.Box, b.Box))))
            Assert.IsFalse(a.X < b.Right && b.X < a.Right && a.Y < b.Bottom && b.Y < a.Bottom, $"{a} {b}");
        Assert.AreEqual(("salve\nnote", "Empty\nslot 2", "slot 2"), (places[0].Text, places[1].Text, pad.Stack.Focus), "the first empty one has the focus");
        Assert.AreEqual("A Put it here, B Back, LT Six more", pad.Prompts);
        var picture = PadPicture.Draw(pad.Stack, GlyphFamily.Xbox, PadHoldMode.Hold, (text, size, _) => text.Length * size * .5).Single(mark => mark.Kind == PadMarkKind.Picture);
        Assert.IsTrue(picture.Text == "salve" && PadPicture.Holds(places[0].Box, picture.Box), "the filled slot shows its picture");
        Assert.AreEqual("Put on a button: spell 33", page.Elements().Single(element => element.Id == "title").Text);
        Assert.IsEmpty(bar.Done);
    }

    [TestMethod]
    public void A_name_of_three_lines_leaves_the_line_under_it()
    {
        var (_, _, _, pad) = Opened(Harm, set: bar => bar.Entries[0] = HotkeyEntry.ForItem("Exceptionally Enchanted Ceremonial Broadsword"));
        var texts = PadPicture.Draw(pad.Stack, GlyphFamily.Xbox, PadHoldMode.Hold, (text, size, _) => text.Length * size * .5).Where(mark => mark.Kind == PadMarkKind.Text).ToArray();
        var note = texts.Single(mark => mark.Text == "note");
        var name = texts.Where(mark => mark.Box.X == note.Box.X && mark.Box.Bottom <= note.Box.Y && note.Box.Y - mark.Box.Y < 96).ToArray();
        Assert.AreEqual("Exceptionally|Enchanted…", string.Join("|", name.Select(mark => mark.Text)));
    }

    [TestMethod]
    [DataRow(X, 1)]
    [DataRow(Y, 2)]
    [DataRow(RB, 3)]
    public void A_button_takes_it_and_the_same_press_does_nothing_below(ControllerButtons button, int slot)
    {
        var (bar, _, below, pad) = Opened(Harm);
        pad.Down(button).Wait(.1).Up(button).Wait(.6);
        Assert.AreEqual(($"put spell 33 {slot}", "page"), (string.Join(",", bar.Done), pad.Top));
        Assert.IsEmpty(below.Done);
        Assert.AreEqual($"spell 33 is on {PadSlots.NameOf(slot - 1, GlyphFamily.Xbox)}.", bar.Told.Single());
    }

    [TestMethod]
    public void RT_takes_it_and_LT_held_or_tapped_brings_the_six_others()
    {
        var (bar, _, below, pad) = Opened(Harm);
        pad.Triggers(0, 1).Wait(.1).Triggers(0, 0).Wait(.1);
        Assert.AreEqual(("put spell 33 4", 0), (bar.Done[^1], below.Done.Count));
        foreach (var (button, slot) in new[] { (X, 5), (Y, 6), (RB, 7), (A, 9), (B, 10) })
        {
            foreach (var held in new[] { true, false })
            {
                (bar, _, below, pad) = Opened(Harm);
                if (held) pad.Triggers(1, 0).Wait(.5); else Tap(pad).Wait(1);
                pad.Press(button).Wait(.1).Triggers(0, 0).Wait(.1);
                Assert.AreEqual(($"put spell 33 {slot}", "page", 0), (string.Join(",", bar.Done), pad.Top, below.Done.Count), $"{button}, held {held}");
            }
        }
        (bar, _, below, pad) = Opened(Harm);
        pad.Triggers(1, 0).Wait(.5).Triggers(1, 1).Wait(.1).Triggers(0, 0).Wait(.1);
        Assert.AreEqual(("put spell 33 8", 0), (string.Join(",", bar.Done), below.Done.Count));
        Assert.AreEqual("spell 33 is on LT and RT.", bar.Told.Single());
        // LT let go after a hold, or tapped again, leads back to the four.
        (bar, _, _, pad) = Opened(Harm);
        pad.Triggers(1, 0).Wait(.5).Triggers(0, 0).Wait(.05).Press(X);
        Assert.AreEqual("put spell 33 1", bar.Done.Single());
        (bar, _, _, pad) = Opened(Harm);
        Tap(Tap(pad)).Press(X);
        Assert.AreEqual("put spell 33 1", bar.Done.Single());
    }

    [TestMethod]
    public void A_lays_it_on_the_place_in_focus_and_B_leaves_everything()
    {
        var (bar, _, _, pad) = Opened(Prowl);
        pad.Stack.SetFocus("slot 8");
        pad.Wait(.05).Press(A);
        Assert.AreEqual(("put skill 0 8", "page"), (string.Join(",", bar.Done), pad.Top));
        (bar, _, _, pad) = Opened(Prowl);
        pad.Press(B);
        Assert.AreEqual((0, "page"), (bar.Done.Count, pad.Top));
        (bar, _, _, pad) = Opened(Prowl);
        pad.Press(DpadRight);
        Assert.AreNotEqual("slot 1", pad.Stack.Focus, "the first step counts");
    }

    [TestMethod]
    public void What_lies_on_a_button_already_changes_places()
    {
        var (bar, page, _, pad) = Opened(Harm, set: bar => (bar.Entries[2], bar.Entries[7]) = (Salve, Harm));
        Assert.AreEqual("slot 8", pad.Stack.Focus, "the focus is where it lies");
        Assert.IsTrue(page.Elements().Single(element => element.Id == "slot 8").Marked);
        StringAssert.StartsWith(pad.Prompts, "A Leave it here");
        pad.Press(RB);
        Assert.AreEqual("-,-,spell 33,-,-,-,-,salve,-,-", Entries(bar));
    }

    [TestMethod]
    public void The_right_stick_empties_the_place_in_focus_and_X_is_the_first_slot_however_long()
    {
        void Fill(Bar bar) => (bar.Entries[0], bar.Entries[1]) = (Prowl, Salve);
        foreach (var holds in new[] { PadHoldMode.Hold, PadHoldMode.Toggle })
        {
            var (bar, _, below, pad) = Opened(Harm, holds, Fill);
            pad.Stack.SetFocus("slot 2"); pad.Wait(.05);
            Assert.AreEqual("A Put it here, B Back, LT Six more, R3 Empty it", pad.Prompts);
            pad.Press(R3);
            Assert.AreEqual(("clear 2", PadPutPage.Id, "slot 2"), (string.Join(",", bar.Done), pad.Top, pad.Stack.Focus), "the choice stays");
            Assert.AreEqual("salve is off Y.", bar.Told.Single());
            pad.Press(R3);
            Assert.HasCount(1, bar.Done, "nothing is left there");
            pad.Stack.SetFocus("slot 1"); pad.Wait(.05).Down(X);
            Assert.AreEqual(("clear 2,put spell 33 1", "page"), (string.Join(",", bar.Done), pad.Top), "at the press");
            pad.Wait(.6).Up(X).Wait(.1);
            Assert.AreEqual((2, 0), (bar.Done.Count, below.Done.Count));

            // In the turn of another a thing of the bag may be laid on a slot, but nothing is taken off.
            (bar, _, _, pad) = Opened(HotkeyEntry.ForItem("potion"), holds, bar => { Fill(bar); bar.AnothersTurn = true; });
            pad.Stack.SetFocus("slot 2"); pad.Wait(.05).Press(R3);
            Assert.AreEqual((PadPutPage.Id, "slot 2", 0), (pad.Top, pad.Stack.Focus, bar.Done.Count));
            pad.Press(X);
            Assert.AreEqual("put potion 1", string.Join(",", bar.Done));
        }
    }

    [TestMethod]
    public void Two_quick_presses_of_Y_open_the_choice_and_lay_nothing()
    {
        var (bar, _, _, pad) = Opened(Harm, set: bar => bar.Entries[1] = Prowl, quick: true);
        pad.Press(Y);
        Assert.AreEqual((PadPutPage.Id, 0), (pad.Top, bar.Done.Count));
        pad.Wait(PadStack.QuietAfterA).Press(Y);
        Assert.AreEqual("put spell 33 2", bar.Done.Single());
    }

    [TestMethod]
    public void The_refusal_says_why()
    {
        var (bar, _, _, pad) = Opened(Salve, set: bar => bar.Worn.Add("salve"));
        Assert.AreEqual(("page", "What you wear cannot lie on a button. Take it off first."), (pad.Top, bar.Told.Single()));
        (bar, _, _, pad) = Opened(HotkeyEntry.ForItem("gold"));
        Assert.AreEqual(("page", "Gold and ammunition cannot lie on a button."), (pad.Top, bar.Told.Single()));
        (bar, _, _, pad) = Opened(Harm, set: bar => bar.AnothersTurn = true);
        Assert.AreEqual(("page", "Another one has the turn."), (pad.Top, bar.Told.Single()));
        (bar, _, _, pad) = Opened(Harm, set: bar => bar.Hero = false);
        Assert.AreEqual(("page", 1), (pad.Top, bar.Told.Count));

        // One of its kind lies on a button: no other one takes it, and that one does.
        (bar, var page, _, pad) = Opened(Salve, set: bar => bar.Entries[6] = HotkeyEntry.ForItem("salve 2"));
        Assert.AreEqual("slot 7", pad.Stack.Focus);
        StringAssert.Contains(page.Elements().Single(element => element.Id == "note").Text, "LT and RB");
        pad.Press(X);
        Assert.AreEqual((PadPutPage.Id, 0, "One of its kind lies on LT and RB already. Empty that button first."), (pad.Top, bar.Done.Count, bar.Told.Single()));
        pad.Press(A);
        Assert.AreEqual(("page", Salve), (pad.Top, bar.Entries[6]));

        // The thing goes while the choice is open.
        (bar, _, _, pad) = Opened(Salve);
        bar.Gone.Add("salve"); pad.Wait(.1);
        Assert.AreEqual("page", pad.Top);
    }
}
