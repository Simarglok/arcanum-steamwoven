using Arcanum.Input;
using Arcanum.Presentation.Pad;
using Arcanum.World;

namespace Arcanum.Presentation.Tests.Pad;

/// <summary>When the empty near slots stand on the play screen, by a clock of the test, and what is left of the group without them.</summary>
[TestClass]
public sealed class PadEmptySlotsTests
{
    private sealed class Screen
    {
        private double _now = 500;
        public readonly PadEmptySlotsClock Clock = new();
        public PadEmptySlots Choice;
        public object Game = new();
        public PadSlot[] Slots = [.. Enumerable.Range(1, 12).Select(i => i is 1 or 3 ? new PadSlot("Name " + i) : PadSlot.Nothing)];
        public string Shows = PadLayer.World;
        public string? Over;

        public double Wait(double seconds)
        {
            for (var i = 0; i < (int)Math.Round(seconds / .01); i++)
            {
                _now += .01;
                Clock.Step(Choice, Game, Slots, Shows, Over ?? Shows, Over is null && Shows is PadLayer.World or PadPages.Turn, _now);
            }
            return Clock.Strength;
        }

        public Screen Gone() { Assert.AreEqual(0, Wait(4)); return this; }

        public void Runs(string why)
        {
            Assert.AreEqual(1, Wait(.01), why);
            Assert.AreEqual(1, Wait(2.95), why + ": for 3 seconds");
            Assert.AreEqual(.5, Wait(.3), .05, why + ": half gone");
            Assert.AreEqual(0, Wait(.3), why + ": gone within half a second");
            Assert.AreEqual(0, Wait(60), why + ": and stays so");
        }
    }

    [TestMethod]
    public void Briefly_shows_them_at_the_beginning_and_after_what_may_have_changed_them()
    {
        var screen = new Screen();
        screen.Runs("the first game on a pad");
        screen.Game = new();
        screen.Runs("a game that was loaded");
        foreach (var page in new[] { PadPages.Of(InterfaceMode.Inventory), PadPages.Of(InterfaceMode.Character), PadPages.Of(InterfaceMode.Barter) })
        {
            screen.Shows = page; screen.Wait(20); screen.Shows = PadLayer.World;
            screen.Runs("back from " + page);
        }
        screen.Over = PadPutPage.Id; screen.Wait(20); screen.Over = null;
        screen.Runs("back from laying something on a button");
        screen.Slots[2] = PadSlot.Nothing;
        screen.Runs("the last potion is used up");
        screen.Slots[8] = new("Harm");
        screen.Runs("a slot of LT was filled");
    }

    [TestMethod]
    public void Nothing_else_brings_them()
    {
        var screen = new Screen().Gone();
        foreach (var page in new[] { PadPages.Of(InterfaceMode.Logbook), PadPages.Menu, PadPages.Choice, PadPages.Turn, PadPages.Of(InterfaceMode.Dialog) })
        {
            screen.Shows = page; Assert.AreEqual(0, screen.Wait(1), page);
            screen.Shows = PadLayer.World; Assert.AreEqual(0, screen.Wait(1), "back from " + page);
        }
        screen.Slots[0] = screen.Slots[0] with { Note = "2 left", Why = new("few points", "Too few points.") };
        screen.Slots[10] = new("Harm");
        Assert.AreEqual(0, screen.Wait(1), "another count, a reason or a last action is no other contents");
    }

    [TestMethod]
    public void A_page_opened_meanwhile_begins_the_time_anew_and_a_choice_of_a_target_or_LT_does_not()
    {
        var screen = new Screen();
        screen.Wait(2); screen.Shows = PadPages.Menu; screen.Wait(20); screen.Shows = PadLayer.World;
        screen.Runs("back from the menu");
        foreach (var (shows, over) in new[] { (PadPages.Choice, null), (PadLayer.World, PadSlotsPage.Id) })
        {
            screen.Game = new(); screen.Wait(1);
            (screen.Shows, screen.Over) = (shows, over); screen.Wait(4); (screen.Shows, screen.Over) = (PadLayer.World, null);
            Assert.AreEqual(0, screen.Wait(.01), "the time went on under " + (over ?? shows));
        }
        // What changed out of sight waits until it can be seen.
        screen.Over = PadSlotsPage.Id; screen.Slots[0] = PadSlot.Nothing; screen.Wait(10); screen.Over = null;
        screen.Runs("a slot was emptied under LT");
    }

    [TestMethod]
    public void A_long_frame_takes_little_of_the_time()
    {
        var clock = new PadEmptySlotsClock();
        var slots = new Screen().Slots;
        clock.Step(PadEmptySlots.Briefly, null, slots, PadLayer.World, PadLayer.World, true, 1);
        clock.Step(PadEmptySlots.Briefly, null, slots, PadLayer.World, PadLayer.World, true, 11);
        Assert.AreEqual(1, clock.Strength, "the first picture of a game took ten seconds");
    }

    [TestMethod]
    public void Always_and_never_act_at_once_and_a_press_of_an_empty_slot_shows_them_in_never_too()
    {
        var screen = new Screen { Choice = PadEmptySlots.Never };
        Assert.AreEqual(0, screen.Wait(.01), "a game begins");
        screen.Shows = PadPages.Of(InterfaceMode.Character); screen.Wait(1); screen.Shows = PadLayer.World; screen.Slots[0] = PadSlot.Nothing;
        Assert.AreEqual(0, screen.Wait(.01), "nor after a page or a change");
        screen.Clock.Ask();
        screen.Runs("a press in Never");
        screen.Choice = PadEmptySlots.Always;
        Assert.AreEqual(1, screen.Wait(60));
        screen.Choice = PadEmptySlots.Never;
        Assert.AreEqual(0, screen.Wait(.01));
        screen.Choice = PadEmptySlots.Briefly;
        Assert.AreEqual(0, screen.Wait(.01));
        screen.Clock.Ask();
        screen.Runs("a press in Briefly");
    }

    [TestMethod]
    public void Filled_slots_keep_their_places_and_the_plate_of_LT_stays_while_it_leads_to_something()
    {
        foreach (var look in new[] { PadLook.Usual, new PadLook(1.5, true) }) TestLook.With(look, () =>
        {
            var port = new PadSlotsPageTests.Port();
            (port.Set[1], port.Set[3]) = (PadSlot.Nothing, PadSlot.Nothing);
            var all = PadSlots.NearElements(port);
            CollectionAssert.AreEquivalent(new[] { "slot 2", "slot 4" }, all.Where(element => element.Fades).Select(element => string.Join(' ', element.Id.Split(' ').Take(2))).Distinct().ToArray());
            var marks = PadPicture.DrawHud(all, port.Measure);
            Assert.IsTrue(marks.Where(mark => mark.Text is "Empty" or "slot 2" or "slot 4").All(mark => mark.Fades) && marks.Where(mark => mark.Text.StartsWith("Name", StringComparison.Ordinal) || mark.Kind == PadMarkKind.Picture).All(mark => !mark.Fades));
            port.EmptyShown = false;
            CollectionAssert.AreEqual(all.Where(element => !element.Fades).ToArray(), PadSlots.NearElements(port).ToArray(), "the same elements in the same boxes, and nothing of the empty ones");
            for (var i = PadSlots.Near; i < PadSlots.All; i++) port.Set[i] = PadSlot.Nothing;
            Assert.IsFalse(PadSlots.NearElements(port).Any(element => element.Id == "slots"), "a last action does not keep the plate of LT");
            Assert.HasCount(PadSlots.WithLast - PadSlots.Near, PadSlots.FarElements(port, "Open while held").Where(element => element.Kind == PadElementKind.Panel && element.Id.Split(' ')[0] is "slot" or "last").Where(element => element.Kind == PadElementKind.Panel), "LT shows all of its own");
            (port.Set[0], port.Set[2]) = (PadSlot.Nothing, PadSlot.Nothing);
            Assert.IsEmpty(PadSlots.NearElements(port), "nothing of the group");
            port.EmptyShown = true;
            Assert.IsTrue(PadSlots.NearElements(port) is { Count: > 8 } shown && shown.All(element => element.Fades));
        });
    }
}
