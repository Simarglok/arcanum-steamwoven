using Arcanum.Data.Characters;
using Arcanum.Input;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Combat;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Input.ControllerButtons;

namespace Arcanum.Presentation.Tests.Pad;

/// <summary>The trade screen and the page of a service by the simulated pad: prices, refusals, the merchant's words, the questions before a poor sale and a stake, and the way out of the opening shop.</summary>
[TestClass]
public sealed class PadTradePageTests
{
    private sealed class Shop : IPadTradePort, IPadServicePort
    {
        public PadPageFrameTests.Game Game { get; } = new() { Window = PadPages.Of(InterfaceMode.Barter) };
        public List<string> Theirs { get; } = ["axe", "bow", "coins", "crown"];
        public List<AreaGridItem> Mine { get; } = [new("sword", 0, 1, 4, "sword"), new("arrows", 3, 1, 2, "arrows"), new("rag", 45, 1, 1, "rag")];
        public Dictionary<string, int> Prices { get; } = new() { ["axe"] = 40, ["bow"] = 500, ["sword"] = 30, ["arrows"] = 2 };
        public List<string> Orders { get; } = [];
        public List<string?> Rests { get; } = [];
        public int HeroGold { get; set; } = 100;
        public int MerchantGold { get; set; } = 60;
        public SkillTraining Training { get; set; }
        public (bool, string, string?) Stake { get; set; } = (true, "It costs you 40 if you lose.", "45%");
        public bool Open { get; set; } = true;
        public bool Dealt { get; set; }
        public int Opening => 1;
        public string Partner => "Bolo";
        public string Words { get; private set; } = string.Empty;
        public IReadOnlyList<PadExchangeCompanion> Companions => [];

        // The stock lies in a chest beside him, the hat hangs on him.
        public AreaInventoryView? View => !Open ? null : new([.. Mine.Select(thing => new AreaInventoryLine(thing.Entity, thing.Entity) { Units = thing.Entity == "arrows" ? 30 : 0 })], "chest", "Chest",
            [.. Theirs.Select(item => new AreaInventoryLine(item, item))]) { Gold = HeroGold, Grid = Mine, Doll = [new(EquipmentSlot.Weapon, "sabre", "sabre")], BodyDoll = [new(EquipmentSlot.Helmet, "hat", "hat"), new(EquipmentSlot.Weapon, null, null)] };

        private AreaBarterLine Line(string item, int count = 1) => new(item, item, count, new(Prices.GetValueOrDefault(item), Prices.ContainsKey(item) ? TradeRefusal.None : TradeRefusal.NotDealt), 32, new(SessionItemType.Generic, 1, 0, 0));
        public AreaBarterView? Trade => new(new("bolo", "Bolo", 100, false, false, InventorySourceBuyList.Nothing, false), HeroGold, MerchantGold, 0, Training, 50,
            [.. Mine.Select(thing => Line(thing.Entity, thing.Entity == "arrows" ? 30 : 1))], [.. Theirs.Where(item => item != "coins").Select(item => Line(item))]) { WornWares = [Line("hat")] };
        public AreaItemServiceView? Service => !Open ? null : new(ItemServiceKind.Repair, "Smith", HeroGold,
            [new("sword", "sword", new(ItemServiceStatus.Quoted, 40, 0, 0)), new("arrows", "arrows", new(ItemServiceStatus.NothingToRepair, 0, 0, 0)), new("rag", "rag", new(ItemServiceStatus.Quoted, 300, 0, 0))], null, 0, Words);

        public AreaInventoryTexts Texts { get; } = AreaInventoryTexts.Project("test");
        public SessionItemType? TypeOf(string item) => SessionItemType.Generic;
        public AreaItemDescription? Describe(string item, bool focused) => new(null, "The " + item, AreaMessageColour.White) { Lines = new(Weight: "Weight: 40 stone") };
        public void LookAway() { }
        public double Measure(string text, double size, bool heavy) => text.Length * size * .5;
        public SessionInsertVerdict Verdict { get; set; } = SessionInsertVerdict.Accepted;
        public AreaExchangeForecast? Forecast(string item, bool take) => new(Verdict, take && Verdict == SessionInsertVerdict.Accepted ? new InventoryGridItem(57, 2, 3) : null);
        public IReadOnlyList<EquipmentSlot> WearSlots(string item) => item == "axe" ? [EquipmentSlot.Weapon] : [];
        // As the client's: a layout asks each time, only another thing is a rest.
        public void Rest(string? item) { if (Rests.Count > 0 && Rests[^1] == item) return; Rests.Add(item); Words = $"What of the {item}?"; }
        public (bool Allowed, string Words, string? Chance) AskStake(string item) { Orders.Add("ask " + item); return Stake; }
        public void Order(PadExchangeOrder order, string item, Func<AreaInventoryView, AreaMoveAnswers, string> words, EquipmentSlot? slot = null)
        {
            Orders.Add($"{order} {item}");
            if (order == PadExchangeOrder.Take) Theirs.Remove(item);
            if (order == PadExchangeOrder.Give) Mine.RemoveAll(thing => thing.Entity == item);
        }
        public void Order(string item) => Orders.Add("done " + item);
        public void Turn(bool next) => Orders.Add("turn");
        public void Leave() { Orders.Add("leave"); Open = false; }
        public void LeaveShop(bool start) => Orders.Add(start ? "start" : "back");
    }

    private static (Shop Game, IPadPage Page, PadStack Stack, PadDriver Pad, PadPageFrame Frame) Open(bool shop = false, Action<Shop>? set = null, bool service = false)
    {
        var game = new Shop();
        set?.Invoke(game);
        var frame = new PadPageFrame(game.Game);
        PadStack stack = null!;
        IPadPage page = service ? new PadServicePage(game, ItemServiceKind.Repair, () => stack) : new PadTradePage(game, frame, shop, () => stack);
        stack = new(PadOriginalPage.Pages(() => { }, frame, page));
        stack.Follow(page.Layer.Id);
        return (game, page, stack, new PadDriver(stack).Wait(.05), frame);
    }

    private static PadElement The(IPadPage page, string id) => page.Elements().Single(element => element.Id == id);
    private static void Go(PadStack stack, PadDriver pad, string id) { stack.SetFocus(id); pad.Wait(.05); Assert.AreEqual(id, stack.Focus); }
    private static string Orders(Shop game) => string.Join("|", game.Orders);

    internal static IEnumerable<Func<PadScene>> Scenes()
    {
        static PadScene Scene(string name, bool shop = false, bool service = false, Action<Shop>? set = null, string? on = null, params string[] menu)
        {
            var (game, _, stack, pad, _) = Open(shop, set, service);
            if (on is not null) Go(stack, pad, on);
            foreach (var entry in menu) { pad.Press(X).Wait(.5); stack.SetFocus(entry); pad.Press(A).Wait(.5); }
            return new(name, pad, () => Orders(game), () => { });
        }
        yield return () => Scene("trade");
        yield return () => Scene("trade with a poor merchant", set: game => game.MerchantGold = 5);
        yield return () => Scene("question of a stake", on: "theirs axe", menu: "do stake");
        yield return () => Scene("opening shop", shop: true, set: game => game.Dealt = true);
        yield return () => Scene("repair", service: true);
    }

    [TestMethod]
    public void Every_state_of_both_pages_is_read_and_reached()
    {
        foreach (var kind in new[] { (false, false), (true, false), (false, true) })
            foreach (var set in new Action<Shop>[] { _ => { }, game => game.Theirs.Clear(), game => game.Mine.Clear(), game => game.HeroGold = 0, game => game.MerchantGold = 0, game => game.Theirs.AddRange(Enumerable.Range(0, 30).Select(i => "more" + i)) })
                Assert.AreEqual("", string.Join("; ", PadLayerCheck.Faults(Open(kind.Item1, set, kind.Item2).Page)));
    }

    [TestMethod]
    public void Each_row_has_its_price_or_a_word_and_what_he_wears_stands_last()
    {
        var (game, page, stack, pad, _) = Open();
        CollectionAssert.AreEqual(new[] { "The axe|40|False", "The bow|500|True", "The coins|not for sale|True", "The crown|not for sale|True", "The hat|worn|True" },
            page.Elements().Where(element => element.Id.StartsWith("theirs ", StringComparison.Ordinal)).Select(element => $"{element.Text}|{element.Detail}|{element.Grey}").ToArray());
        Assert.AreEqual(("Price 40", "What of the axe?", "There is room in your bag"), (The(page, PadTradePage.Price).Text, The(page, PadTradePage.Said).Text, The(page, PadExchangePage.Answer).Text));
        Go(stack, pad, "theirs bow");
        Assert.AreEqual(("Price 500", "You have only 100 coins"), (The(page, PadTradePage.Price).Text, The(page, PadExchangePage.Answer).Text));
        pad.Press(A);
        Go(stack, pad, "theirs crown");
        Assert.AreEqual("Not for sale", The(page, PadTradePage.Price).Text);
        pad.Press(A);
        Assert.AreEqual(string.Empty, Orders(game), "neither goes");
        game.Prices["hat"] = 12;
        Go(stack, pad, "theirs hat");
        Assert.AreEqual(("worn, 12", "A Buy, X More, B Back"), (The(page, "theirs hat").Detail, pad.Prompts), "a master buys it off his head");
        Assert.AreEqual((true, false), (The(page, "mine rag").Grey, The(page, "mine sword").Grey));
        game.Verdict = SessionInsertVerdict.TooHeavy;
        Go(stack, pad, "theirs axe");
        Assert.AreEqual(("40", true, "Too heavy: you cannot carry that much more"), (The(page, "theirs axe").Detail, The(page, "theirs axe").Grey, The(page, PadExchangePage.Answer).Text), "the price stays, the reason stands in the middle");
    }

    [TestMethod]
    public void The_surcharge_stands_only_with_haggling_trained_and_he_names_a_price_once()
    {
        var (game, page, stack, pad, _) = Open(set: game => game.Training = SkillTraining.Apprentice);
        Assert.AreEqual("Price 40, 25 % over its worth", The(page, PadTradePage.Price).Text);
        game.Prices["axe"] = 24;
        Assert.AreEqual("Price 24, 25 % below its worth", The(page, PadTradePage.Price).Text);
        game.Training = SkillTraining.None;
        Assert.AreEqual("Price 24", The(page, PadTradePage.Price).Text);
        pad.Wait(.5);
        Go(stack, pad, "mine sword");
        pad.Wait(.5);
        Assert.AreEqual("axe|sword", string.Join("|", game.Rests));
    }

    [TestMethod]
    public void A_buys_and_sells_one_and_asks_before_it_goes_for_less()
    {
        var (game, page, stack, pad, _) = Open();
        pad.Press(A);
        Go(stack, pad, "mine sword");
        Assert.AreEqual(("You get 30", "A Sell, X More, B Back"), (The(page, PadTradePage.Price).Text, pad.Prompts));
        pad.Press(A);
        Assert.AreEqual("Take axe|Give sword", Orders(game));

        (game, page, stack, pad, _) = Open(set: game => game.MerchantGold = 20);
        Go(stack, pad, "mine sword");
        Assert.AreEqual("You get 20 of 30: no more coins", The(page, PadTradePage.Price).Text);
        pad.Press(A);
        Assert.AreEqual(PadQuestionPage.Second, stack.Focus);
        Assert.IsTrue(stack.Top.Elements().Any(element => element.Text == "The price is 30, but there are only 20 coins to pay with."));
        pad.Press(A);
        Assert.AreEqual((string.Empty, true), (Orders(game), stack.Top == page), "a second press by habit keeps it");
        pad.Press(A, DpadLeft, A);
        Assert.AreEqual("Give sword", Orders(game));
        Go(stack, pad, "mine arrows");
        pad.Press(A);
        Assert.AreEqual("Give sword|Give arrows", Orders(game), "he can pay one of them: the game asks how many");
    }

    [TestMethod]
    public void Coins_are_staked_after_his_line_and_the_chance()
    {
        var (game, page, stack, pad, frame) = Open();
        pad.Press(X);
        CollectionAssert.AreEqual(new[] { "Buy|", "Stake coins for it|", "Wear at once|taken by The sabre" }, stack.Top.Elements().Where(element => element.List is not null).Select(element => $"{element.Text}|{element.Detail}").ToArray());
        pad.Press(DpadDown, A);
        Assert.AreEqual((PadQuestionPage.Second, "It costs you 40 if you lose.\nThe chance to win: 45%"), (stack.Focus, The(stack.Top, "text").Text));
        pad.Press(A);
        Assert.AreEqual(("ask axe", true), (Orders(game), stack.Top == page), "two quick presses stake nothing");
        pad.Press(X, DpadDown, A, DpadLeft, A);
        Assert.AreEqual("ask axe|ask axe|Stake axe", Orders(game));

        game.Stake = (true, "It costs you 40.", null);
        pad.Press(X, DpadDown, A);
        Assert.AreEqual("It costs you 40.", The(stack.Top, "text").Text, "the Original rules tell no chance");
        pad.Press(B);
        game.Stake = (false, "I do not gamble.", null);
        pad.Press(X, DpadDown, A);
        Assert.AreEqual(("I do not gamble.", true), (frame.Notice, stack.Top == page));
        Go(stack, pad, "mine sword");
        pad.Press(X);
        Assert.IsFalse(stack.Top.Elements().Any(element => element.Text == "Stake coins for it"), "only his things");
    }

    [TestMethod]
    public void The_opening_shop_starts_the_game_or_goes_back_after_a_question()
    {
        var (game, page, stack, pad, _) = Open(shop: true);
        Assert.AreEqual("A Buy, X More, Y Start the game, B Back", pad.Prompts);
        pad.Press(B);
        Assert.AreEqual("back", Orders(game), "nothing is lost yet");
        game.Dealt = true;
        pad.Press(B, A);
        Assert.AreEqual(("back", true), (Orders(game), stack.Top == page));
        pad.Press(B, DpadLeft, A);
        Assert.AreEqual("back|back", Orders(game));
        pad.Press(Y, B);
        Assert.AreEqual("back|back", Orders(game));
        pad.Press(Y, A);
        Assert.AreEqual("back|back|start", Orders(game));

        (game, _, _, pad, _) = Open();
        pad.Press(Y, B);
        Assert.AreEqual("leave", Orders(game), "in the world B leaves the trade and Y does nothing");
    }

    [TestMethod]
    public void A_service_has_its_price_in_each_row_and_is_paid_by_A()
    {
        var (game, page, stack, pad, _) = Open(service: true);
        CollectionAssert.AreEqual(new[] { "The sword|40|False", "The arrows|whole|True", "The rag|300|True" }, page.Elements().Where(element => element.List == "items").Select(element => $"{element.Text}|{element.Detail}|{element.Grey}").ToArray());
        Assert.AreEqual(("Price 40", "What of the sword?", "A Repair, B Back"), (The(page, PadServicePage.Price).Text, The(page, PadServicePage.Said).Text, pad.Prompts));
        pad.Press(A, DpadDown, A, DpadDown, A);
        Assert.AreEqual(("done sword", "You have only 100 coins"), (Orders(game), The(page, PadServicePage.Answer).Text));
        pad.Press(B);
        Assert.AreEqual("done sword|leave", Orders(game));
        Assert.AreEqual("sword|arrows|rag", string.Join("|", game.Rests));
    }
}
