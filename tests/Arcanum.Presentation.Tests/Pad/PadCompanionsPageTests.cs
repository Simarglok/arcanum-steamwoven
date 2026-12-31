using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Simulation.Party;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Input.ControllerButtons;

namespace Arcanum.Presentation.Tests.Pad;

/// <summary>The companions and their orders by the simulated pad: who, then what; what cannot be ordered with its reason; and the ways to the page.</summary>
[TestClass]
public sealed class PadCompanionsPageTests
{
    private sealed class Party : IPadCompanionsPort
    {
        public List<PadCompanion> People { get; } = [new("virgil", "Virgil", new(41, 50, 30, 40, 0)), new("dog", "Worthless Mutt", new(9, 60, 50, 50, 12)), new("sogg", "Sogg Mead Mug", new(70, 70, 0, 50, 0), Deaf: true)];
        public Dictionary<string, Func<PadCompanionFacts, PadCompanionFacts>> Of { get; } = [];
        public List<string> Done { get; } = [];
        public AreaFollowerMenuTexts Words { get; set; } = AreaFollowerMenuTexts.Project("test");
        public IReadOnlyList<PadCompanion> Companions => People;
        public int Waiting { get; set; }
        public PadCompanionFacts Facts(string? who)
        {
            var facts = new PadCompanionFacts(who is null, Words) { Hears = who is null || !People.Single(one => one.Entity == who).Deaf, FollowHears = true, Opens = true };
            return Of.TryGetValue(who ?? "all", out var with) ? with(facts) : facts;
        }
        public void Order(PadCompanionOrder order, string? who) => Done.Add($"{order.Id} {who ?? "all"}");
        public void Tell(string text) => Done.Add("tell " + text);
    }

    private static (Party Game, PadCompanionsPage Page, PadStack Stack, PadDriver Pad) Open(string? who = null, Action<Party>? set = null)
    {
        var game = new Party();
        set?.Invoke(game);
        PadStack stack = null!;
        var page = new PadCompanionsPage(game, () => stack);
        stack = new(PadOriginalPage.Pages(() => { }, null, new TestPage(new(PadLayer.World))));
        page.Begin(who);
        stack.Open(page);
        stack.SetFocus(PadCompanionsPage.First);
        return (game, page, stack, new PadDriver(stack).Wait(.05));
    }

    internal static IEnumerable<Func<PadScene>> Scenes()
    {
        yield return () => { var (game, _, _, pad) = Open(); return new("companions, everyone", pad, () => string.Join(", ", game.Done), () => { }); };
        yield return () => { var (game, _, _, pad) = Open("virgil"); return new("companions, one", pad, () => string.Join(", ", game.Done), () => { }); };
    }

    private static string Orders(IPadPage page) => string.Join(" | ", page.Elements().Where(element => element.List == "orders").Select(element => element.Text + (element.Grey ? ": " + element.Detail : "")));
    private static PadElement The(IPadPage page, string id) => page.Elements().Single(element => element.Id == id);
    private static string Marked(IPadPage page) => page.Elements().Single(element => element.Marked && element.Id.EndsWith(" name", StringComparison.Ordinal)).Text;

    [TestMethod]
    public void Every_state_of_the_page_is_read_and_reached()
    {
        foreach (var who in new[] { null, "virgil", "dog", "sogg" })
            foreach (var set in new Action<Party>[] { _ => { }, game => game.Waiting = 2, game => game.Of["all"] = facts => facts with { Held = "not your turn" }, game => game.People[0] = game.People[0] with { Life = null },
                game => game.People.AddRange(Enumerable.Range(1, 9).Select(i => new PadCompanion("more " + i, "Number " + i, new(10, 20, 10, 20, 0)))) })
                Assert.AreEqual("", string.Join("; ", PadLayerCheck.Faults(Open(who, set).Page)));
    }

    [TestMethod]
    public void Everyone_stands_first_and_then_the_companions_in_the_order_of_the_game()
    {
        var (game, page, stack, pad) = Open();
        CollectionAssert.AreEqual(new[] { "Everyone", "Virgil", "Worthless Mutt", "Sogg Mead Mug" }, page.Elements().Where(element => element.Id.EndsWith(" name", StringComparison.Ordinal)).Select(element => element.Text).ToArray());
        Assert.AreEqual(("Health", "41 of 50", "Fatigue", "30 of 40"), (The(page, "who 1 health").Text, The(page, "who 1 health").Detail, The(page, "who 1 fatigue").Text, The(page, "who 1 fatigue").Detail));
        Assert.AreEqual(.82, The(page, "who 1 health column").Part, 1e-9);
        Assert.AreEqual(("", "poisoned", "down, " + PadCompanionsPage.TooFar), (The(page, "who 1 name").Detail, The(page, "who 2 name").Detail, The(page, "who 3 name").Detail));
        Assert.AreEqual("3 companions, 1 too far to hear", The(page, "who 0 count").Text);
        game.Waiting = 1;
        Assert.AreEqual("3 companions, 1 too far to hear, 1 waits nearby", The(page, "who 0 count").Text);
        Assert.IsTrue(stack.StopsWorld);
        Assert.AreEqual("A Give the order, B Back, D-pad Right Who", pad.Prompts);
        Assert.AreEqual("Everyone", Marked(page));
        pad.Press(DpadRight);
        Assert.AreEqual("Virgil", Marked(page));
        pad.Press(DpadLeft, DpadLeft);
        Assert.AreEqual("Sogg Mead Mug", Marked(page), "it goes round");
        pad.Stick(1, 0).Wait(.05).Stick(0, 0).Wait(.05);
        Assert.AreEqual("Everyone", Marked(page), "the stick chooses too");
        Assert.AreEqual(PadCompanionsPage.First, stack.Focus, "the order in focus stays");
    }

    [TestMethod]
    public void Everyone_gets_the_orders_of_the_keys_and_one_the_menu_of_the_original()
    {
        var (game, page, _, _) = Open();
        Assert.AreEqual("Walk | Attack | Stay Close | Spread Out | Back Off | Follow | Wait: choose one | Inventory: choose one | Character Sheet: choose one", Orders(page));
        game.Of["all"] = facts => facts with { FollowHears = null };
        Assert.AreEqual("Walk | Attack | Stay Close | Spread Out | Back Off | Wait: choose one | Inventory: choose one | Character Sheet: choose one", Orders(page), "the Original rules know no order to follow");
        Assert.AreEqual("Walk | Attack | Stay Close | Spread Out | Back Off | Wait | Inventory | Character Sheet", Orders(Open("virgil").Page));
        // A row without a word is not in the menu of the game.
        game.Words = AreaFollowerMenuTexts.From(number => number == (int)FollowerMenuItem.Attack ? null : "word " + number, "test");
        Assert.AreEqual("word 0 | word 2 | word 3 | word 4 | word 5: choose one | word 6: choose one | word 7: choose one", Orders(page));
    }

    [TestMethod]
    public void The_order_to_everyone_is_the_one_of_the_same_key()
    {
        foreach (var order in Open().Game.Facts(null).Orders())
        {
            if (order.Item is { } item && CompanionOrderRules.PortraitOrder(item, false) is var type && type is null or CompanionOrderType.Wait) { Assert.IsNull(order.Preset, order.Id); continue; }
            var preset = CompanionOrderRules.Preset(order.Preset!.Value, CompanionOrderRuleProfile.Steamwoven);
            Assert.AreEqual((order.Item is { } of ? CompanionOrderRules.PortraitOrder(of, false)!.Value : CompanionOrderType.Follow, true), (preset.Type, preset.All), order.Id);
        }
    }

    [TestMethod]
    public void What_cannot_be_ordered_says_why_and_is_not_pressed()
    {
        var (game, page, _, pad) = Open("sogg");
        const string far = ": " + PadCompanionsPage.TooFar;
        Assert.AreEqual($"Walk{far} | Attack{far} | Stay Close{far} | Spread Out{far} | Back Off{far} | Wait{far} | Inventory | Character Sheet", Orders(page), "the windows need no ear");
        pad.Press(A);
        Assert.AreEqual((0, PadCompanionsPage.Id), (game.Done.Count, pad.Top));
        game.Of["virgil"] = facts => facts with { MindHeld = true, Opens = false, HeroDown = true };
        Assert.AreEqual("Walk: you are down | Attack: you are down | Stay Close | Spread Out | Back Off | Wait: held by a spell | Inventory: not with this one | Character Sheet", Orders(Open("virgil", party => party.Of["virgil"] = game.Of["virgil"]).Page));
        Assert.AreEqual("Walk: nobody hears you | Attack: nobody hears you | Stay Close: nobody hears you | Spread Out: nobody hears you | Back Off: nobody hears you | Follow | Wait: choose one | Inventory: choose one | Character Sheet: choose one",
            Orders(Open(null, party => party.Of["all"] = facts => facts with { Hears = false }).Page), "those who wait hear the order to follow");
        Assert.IsTrue(Open("virgil", party => party.Of["virgil"] = facts => facts with { Held = "not your turn" }).Page.Elements().Where(element => element.List == "orders").All(element => element.Grey && element.Detail == "not your turn"));
    }

    [TestMethod]
    public void In_anothers_turn_one_companion_takes_orders_and_everyone_does_not()
    {
        Assert.AreEqual("not your turn", PadCompanionFacts.HeldBy(everyone: true, anotherHasTheTurn: true, keysOpen: false, rowsOpen: true));
        Assert.IsNull(PadCompanionFacts.HeldBy(everyone: false, anotherHasTheTurn: true, keysOpen: false, rowsOpen: true));
        Assert.AreEqual("not now", PadCompanionFacts.HeldBy(everyone: false, anotherHasTheTurn: true, keysOpen: false, rowsOpen: false));
        Assert.IsNull(PadCompanionFacts.HeldBy(everyone: true, anotherHasTheTurn: false, keysOpen: true, rowsOpen: true));
        Assert.AreEqual("not now", PadCompanionFacts.HeldBy(everyone: true, anotherHasTheTurn: false, keysOpen: false, rowsOpen: true));
    }

    [TestMethod]
    public void An_order_closes_the_page_and_is_told_unless_a_target_or_a_window_comes()
    {
        var (game, _, _, pad) = Open();
        pad.Press(A);
        Assert.AreEqual(PadLayer.World, pad.Top);
        CollectionAssert.AreEqual(new[] { "StayClose all", "tell Everyone: Stay Close" }, game.Done);
        foreach (var (who, order, told) in new[] { (null, "Follow", "tell Everyone: Follow"), (null, "Walk", null), ("dog", "Attack", null), ("dog", "Wait", "tell Worthless Mutt: Wait"), ("dog", "Inventory", null), ("sogg", "CharacterSheet", null) })
        {
            var (one, page, stack, press) = Open(who);
            stack.SetFocus(order); press.Wait(.3);
            Assert.AreEqual(order is "Inventory" or "CharacterSheet" ? "Open" : "Give the order", stack.Prompts(Arcanum.Input.GlyphFamily.Xbox)[0].Text);
            press.Press(A);
            CollectionAssert.AreEqual(new[] { $"{order} {who ?? "all"}", told }.OfType<string>().ToArray(), one.Done, order);
            Assert.AreEqual(PadLayer.World, press.Top);
        }
    }

    [TestMethod]
    public void B_leads_back_without_an_order()
    {
        var (game, _, _, pad) = Open("virgil");
        pad.Press(B);
        Assert.AreEqual((PadLayer.World, 0), (pad.Top, game.Done.Count));
    }

    [TestMethod]
    public void When_the_chosen_one_goes_A_orders_nobody_else()
    {
        foreach (var order in new[] { "StayClose", "Walk", "Attack", "BackOff", "Wait", "Inventory", "CharacterSheet" })
        {
            var (game, page, stack, pad) = Open("dog");
            stack.SetFocus(order); pad.Wait(.3);
            game.People.RemoveAt(1);
            pad.Press(A);
            Assert.AreEqual((0, PadCompanionsPage.Id, "dog", order), (game.Done.Count, pad.Top, page.Who, stack.Focus), string.Join(", ", game.Done));
            Assert.AreEqual(("Worthless Mutt", PadCompanionsPage.Gone), (Marked(page), The(page, "who 2 name").Detail), "the one who is gone keeps the place");
            Assert.AreEqual("2 companions, 1 too far to hear", The(page, "who 0 count").Text);
            Assert.IsTrue(page.Elements().Where(element => element.List == "orders").All(element => element is { Grey: true, Detail: PadCompanionsPage.Gone }), Orders(page));
            Assert.AreEqual("", string.Join("; ", PadLayerCheck.Faults(page)));
            // The next one is chosen by the player, and the one who is gone goes from the row.
            pad.Press(DpadLeft);
            Assert.AreEqual("Virgil", Marked(page));
            Assert.AreEqual(3, page.Elements().Count(element => element.Id.EndsWith(" name", StringComparison.Ordinal)));
            stack.SetFocus("StayClose"); pad.Wait(.3).Press(A);
            CollectionAssert.AreEqual(new[] { "StayClose virgil", "tell Virgil: Stay Close" }, game.Done);
        }
    }

    [TestMethod]
    public void When_the_last_companion_goes_everyone_gets_no_order()
    {
        // The order to follow would reach the one who waits, and that one was not meant.
        var (game, page, stack, pad) = Open(null, party => party.Waiting = 1);
        stack.SetFocus("Follow"); pad.Wait(.3);
        game.People.Clear();
        pad.Press(A);
        Assert.AreEqual((0, PadCompanionsPage.Id), (game.Done.Count, pad.Top), string.Join(", ", game.Done));
        Assert.IsTrue(page.Elements().Where(element => element.List == "orders").All(element => element is { Grey: true, Detail: PadCompanionsPage.NobodyFollows }), Orders(page));
        Assert.AreEqual("", string.Join("; ", PadLayerCheck.Faults(page)));
        // Opened when only somebody who waits is near, the page calls that one.
        var (other, _, second, press) = Open(null, party => { party.Waiting = 1; party.People.Clear(); });
        second.SetFocus("Follow"); press.Wait(.3).Press(A);
        CollectionAssert.AreEqual(new[] { "Follow all", "tell Everyone: Follow" }, other.Done);
        // One who was alone goes too: only "Everyone" is left to choose.
        var (_, last, _, turn) = Open("virgil", party => party.People.RemoveRange(1, 2));
        last.Elements(); Assert.AreEqual("Virgil", Marked(last));
        turn.Press(DpadRight);
        Assert.AreEqual("Everyone", Marked(last));
    }

    [TestMethod]
    public void Many_are_scrolled()
    {
        var (game, page, _, pad) = Open();
        game.People.RemoveAt(0); pad.Wait(.05);
        game.People.AddRange(Enumerable.Range(1, 9).Select(i => new PadCompanion("more " + i, "Number " + i, null)));
        for (var i = 1; i <= 11; i++)
        {
            pad.Press(DpadRight);
            Assert.AreEqual(game.People[i - 1].Name, Marked(page), "the one who is meant is in sight");
            Assert.AreEqual(PadCompanionsPage.Most, page.Elements().Count(element => element.Id.EndsWith(" name", StringComparison.Ordinal)));
        }
        pad.Press(DpadRight);
        Assert.AreEqual("Everyone", Marked(page));
    }

    [TestMethod]
    public void The_menu_of_a_companion_leads_to_the_orders()
    {
        var facts = new PadTargetFacts(new(ObjectPressBranch.None));
        Assert.IsFalse(PadTargetMenu.Entries(facts).Any(entry => entry.Order == PadTargetOrder.Orders));
        Assert.IsTrue(PadTargetMenu.Entries(facts with { TakesOrders = true, Held = PadTargetWords.NotYourTurn }).Any(entry => entry is { Order: PadTargetOrder.Orders, Text: "Give an order", Grey: false }), "the page says itself what waits");
    }
}
