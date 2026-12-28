using System.Text;
using Arcanum.Data.Characters;
using Arcanum.Data.Combat;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Data.Messages;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Settings;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

// ARC-UI-050: the barter window's model over a session (invented prototypes, prices and entities).
[TestClass]
public sealed partial class AreaBarterTests
{
    private const int KitSword = 4030, Axe = 4040, Bolts = 7059;

    private static CombatFields Weapon(int prototype, int worth, uint flags = 0) =>
        new(CombatFieldOrigin.Prototype, new CombatObjectFields((int)SessionItemType.Weapon, prototype, 0, 0, 0, 0, 0, 40, 0, 0, 4, [0, 0, 0, 0, 0], 0),
            new CombatItemFields(flags, 10, worth, 0, 0, 0, 0, [], 0, 0, 0, 0), null, null, null, null, null, null);

    private static CombatFields Gold() =>
        new(CombatFieldOrigin.Prototype, new CombatObjectFields((int)SessionItemType.Gold, AreaBarterData.GoldPrototype, 0, 0, 3200, 33200, 0, 1, 0, 0, 4, [0, 0, 0, 0, 0], 0),
            new CombatItemFields(0, 0, 1, 0, 0, 0, 0, [], 0, 0, 0, 0), null, null, null, null, null, null);

    private static MesFile Mes(string text) => MesFile.Parse(Encoding.ASCII.GetBytes(text)).File!;

    private static CombatFields Bolt() =>
        new(CombatFieldOrigin.Prototype, new CombatObjectFields((int)SessionItemType.Ammo, Bolts, 0, 0, 0, 0, 0, 1, 0, 0, 4, [0, 0, 0, 0, 0], 0),
            new CombatItemFields(0, 1, 10, 0, 0, 0, 0, [], 0, 0, 0, 0), null, null, null, null, null, null);

    private static AreaBarterData Data(string buy = "{1}{4010 4020}") => AreaBarterData.Create(Mes("{1}{Smith: 1,1}{2}{End: 1,1}"), Mes(buy),
        new Dictionary<int, CombatFields> { [KitSword] = Weapon(KitSword, 100), [Axe] = Weapon(Axe, 400), [AreaBarterData.GoldPrototype] = Gold(), [Bolts] = Bolt() });

    // ARC-UI-1926: a hero whose haggle (skill 9 of the twelve basic skills) is Master, level 20.
    private static SessionHeroAdvancement MasterHaggleAdvancement()
    {
        int[] basic = new int[12];
        basic[(int)Arcanum.Simulation.Skills.Skill.Haggle] = 20 | (int)Arcanum.Simulation.Combat.SkillTraining.Master << 6;
        return new([.. basic], [.. new int[4]], [.. new int[16]], [.. new int[8]], 0, 0, 0);
    }

    private sealed class HomeRecords(AreaInventoryMap home) : IMapRecordSource
    {
        public MapRecordsLoad Load(int runtimeMap, CancellationToken token) => runtimeMap == home.RuntimeMap ? new(home, string.Empty) : new(null, "only the home map is read");
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    public void A_companions_ware_is_priced_from_its_own_fields_at_home_and_away(int shown)
    {
        // ARC-WORLD-5810: the item's own row, not its prototype's fields (worth 400 here), also when its map is not the shown one.
        var row = AreaCarriedCompanionLightTests.TorchRow();
        string item = "oid:" + row.Key.ObjectIdSha256, npc = "oid:" + AreaCarriedCompanionLightTests.NpcRow().Key.ObjectIdSha256;
        var home = new AreaInventoryMap(1, new([new(npc, SessionHolderKind.Npc, false, false, [], [item])], [new(item, new(new(SessionItemType.Weapon, Axe, 4200, 34200), 1, 0, 0, null, []), null)]),
            new Dictionary<string, Arcanum.Data.Area.AreaObjectRecord> { [npc] = AreaCarriedCompanionLightTests.NpcRow(), [item] = row });
        using var session = ConversationSessionFixture.CreateWithHero(shown);
        var inventory = new AreaInventoryHost([shown == 1 ? home : new AreaInventoryMap(shown, new([], []), new Dictionary<string, Arcanum.Data.Area.AreaObjectRecord>())], records: new HomeRecords(home));
        Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
        inventory.AttachCompanionHome(session, npc, 1);
        var barter = new AreaBarter(session, inventory, Data(), new AreaBarterMerchant(npc, "Companion", 100, false, false, Data().BuyList(1), true), () => 50, _ => true, (entity, _) => entity);
        var own = CombatFieldReader.Read(row).Fields!.Item!;
        var ware = barter.View().Wares.Single();
        Assert.AreNotEqual(0u, own.Flags, "the prototype's flags are 0");
        Assert.AreEqual((Math.Max(2, own.Worth), own.Flags), (ware.Worth, ware.ItemFlags), "2 is the least worth of a trade");
    }

    private static GameSessionOwner Session(bool masterHaggle = false, bool chest = false, bool vest = true, bool bolts = false, string npc = "merchant")
    {
        var hero = new SessionHeroDefinition(16089, CharacterRace.HalfElf, CharacterGender.Male, [8, 8, 8, 8, 8, 8, 8, 8, 0, 0], 1, 5, 0,
            null, null, 1000, [new SessionHeroKitItem(new(SessionItemType.Weapon, KitSword, 4100, 34100))],
            Advancement: masterHaggle ? MasterHaggleAdvancement() : null);
        var load = new AreaHeroLoad(AreaHeroStatus.Ready, AreaStartingHero.Find("half-elf-male")!, hero, 2352, 0, null, "synthetic");
        var session = AreaTransitionCoordinator.CreateSession(ConversationSessionFixture.Clock, Guid.NewGuid(), Guid.NewGuid(),
            AreaGridSession.Cell(AreaGridSession.Spawn), 1, load).Owner!;
        SessionItemFacts Facts(SessionItemType type, int prototype, int location = 0, int? quantity = null) =>
            new(new(type, prototype, 4200, 34200), 10, 0, location, quantity, []);
        List<SessionSeedHolder> holders = [new(npc, SessionHolderKind.Npc, false, false, [], vest ? ["axe", "vest", "coins"] : ["axe", "coins"])];
        List<SessionSeedItem> items = [new("axe", Facts(SessionItemType.Weapon, Axe), null), new("vest", Facts(SessionItemType.Weapon, Axe, location: 1006), null),
             new("coins", Facts(SessionItemType.Gold, AreaBarterData.GoldPrototype, quantity: 100), null)];
        if (!vest) items.RemoveAll(item => item.Entity == "vest");
        if (bolts)
        {
            holders[0] = holders[0] with { Items = [.. holders[0].Items, "bolts"] };
            items.Add(new("bolts", new(new(SessionItemType.Ammo, Bolts, 4200, 34200), 1, 0, 0, 20, []) { AmmoType = 1 }, null));
        }
        if (chest)
        {
            holders.Add(new("chest", SessionHolderKind.Container, false, false, [], ["chest-axe"]));
            items.Add(new("chest-axe", Facts(SessionItemType.Weapon, Axe), null));
        }
        var seed = new SessionMapInventorySeed(holders, items);
        Assert.AreEqual(GameSessionFailure.None, session.AttachMapInventory(session.QueryActor().Map, seed).Failure);
        return session;
    }

    private static AreaBarter Barter(GameSessionOwner session, AreaBarterData data, List<int> changes, int reaction = 50, bool follower = false,
        int set = 1, bool wearer = false, AreaMerchantLines? lines = null, SessionInsertCheck? slotCheck = null, SessionInsertCheck? gridCheck = null, string npc = "merchant") =>
        new(session, new AreaInventoryHost([]) { NpcWearerFacts = wearer ? (_, _) => new EquipmentWearer() : null, NpcSlotInsertCheck = slotCheck is null ? null : _ => slotCheck, NpcGridInsertCheck = gridCheck is null ? null : _ => gridCheck }, data, new AreaBarterMerchant(npc, "Smith", 100, false, false, data.BuyList(set), follower),
            () => reaction, change => { changes.Add(change); return true; }, (entity, _) => entity) { Lines = lines };

    [TestMethod]
    public void The_price_option_changes_what_the_open_window_asks_and_what_is_paid_but_not_under_the_original_rules()
    {
        using var session = Session();
        var barter = Barter(session, Data(), []);
        int Asked() => barter.View().Wares.Single(line => line.Entity == "axe").Quote.Price;
        int Offered() => barter.View().Hero.First(line => line.Quote.Price > 0).Quote.Price;
        var (plain, offered) = (Asked(), Offered());
        foreach (var (percent, asked) in new[] { (RuleOptions.BuyPrice.Least, 401), (200, 2 * plain), (RuleOptions.BuyPrice.Greatest, 10 * plain) })
        {
            session.SelectRules(session.Rules.With(RuleOptions.Standard.With(RuleOptions.BuyPrice, percent)));
            Assert.AreEqual((asked, offered), (Asked(), Offered()), $"{percent} percent");
            session.SelectRules(RuleMode.Original);
            Assert.AreEqual((plain, offered), (Asked(), Offered()), $"{percent} percent under Original");
            session.SelectRules(RuleMode.Steamwoven);
        }
        session.SelectRules(session.Rules.With(RuleOptions.Standard.With(RuleOptions.BuyPrice, RuleOptions.BuyPrice.Least)));
        var gold = session.QueryGold();
        Assert.IsTrue(barter.Buy("axe").Moved);
        Assert.AreEqual(gold - 401, session.QueryGold());
    }

    [TestMethod]
    public void The_window_quotes_the_heros_items_for_sale_and_the_merchants_unworn_wares_for_purchase()
    {
        using var session = Session();
        var view = Barter(session, Data(), []).View();
        Assert.AreEqual((1000, 100, 10), (view.HeroGold, view.MerchantGold, view.Haggle), "haggle level 0: 4L + 10");
        var kit = view.Hero.Single();
        // Sale: 100 × (5 + 50) / 100.
        Assert.AreEqual(("kit:1", 55, 100), (kit.Entity, kit.Quote.Price, kit.Worth));
        // Buy: 400 + 90 × 100 × 400 / 10000; the worn vest and the coins are not wares.
        Assert.AreEqual(("axe", 760), (view.Wares.Single().Entity, view.Wares.Single().Quote.Price));
        Assert.AreEqual(TradeRefusal.NotDealt, Barter(session, Data(), [], set: 2).View().Hero.Single().Quote.Refusal, "a set without a buy line");
    }

    // ARC-SCRIPT-3232: a bought stack of units the hero refused lies on the tile; the trade stands (paid) and its text says where the stack is.
    [TestMethod]
    public void A_purchase_whose_new_stack_lies_on_the_tile_is_still_a_trade_and_says_so()
    {
        using var session = Session();
        var barter = Barter(session, Data(), []);
        var line = new AreaBarterLine("arrows", "arrows ×10", 10, new TradeQuote(3, TradeRefusal.None), 3, new SessionItemKind(SessionItemType.Ammo, 7059, 3301, 33301));
        var version = session.Version;
        var left = new InventoryMutationResult(GameSessionDisposition.Changed, GameSessionFailure.None, "made:1", SessionInsertVerdict.NoRoom, version) { OnTile = true };
        var trade = barter.Settle(TradeDirection.PcBuys, line, left);
        Assert.IsTrue(trade.Moved);
        Assert.AreEqual("bought arrows ×10 for 30 — no free room in the grid: it lies on the ground", trade.Text);
        var skipped = barter.Settle(TradeDirection.PcBuys, line, left with { Verdict = null, DeclinedBy = Arcanum.Session.SessionScriptPoint.Get });
        Assert.AreEqual("bought arrows ×10 for 30 — the item's get script declined it: it lies on the ground", skipped.Text);
        Assert.AreEqual("bought arrows ×10 for 30", barter.Settle(TradeDirection.PcBuys, line, left with { OnTile = false, Verdict = SessionInsertVerdict.Accepted }).Text, "an accepted stack adds no note");
        Assert.AreEqual(" — the recipient cannot take it: it lies on the ground", AreaInventoryHost.OnTileNote(left, recipientHero: false));
    }

    [TestMethod]
    public void Trades_move_items_and_coins_and_a_follower_trades_for_nothing()
    {
        using var session = Session();
        var changes = new List<int>();
        var barter = Barter(session, Data(), changes);
        var bought = barter.Buy("axe");
        Assert.IsTrue(bought.Moved, bought.Text);
        Assert.AreEqual((240, 860, 760), (session.QueryGold(), session.QueryNpcGold("merchant"), bought.Total));
        var sold = barter.Sell("kit:1");
        Assert.IsTrue(sold.Moved, sold.Text);
        Assert.AreEqual((295, 805), (session.QueryGold(), session.QueryNpcGold("merchant")));
        CollectionAssert.AreEqual(Array.Empty<int>(), changes, "a neutral merchant's reaction does not move");
        var free = Barter(session, Data(), changes, follower: true).Buy("kit:1");
        Assert.AreEqual((true, 295, 805), (free.Moved, session.QueryGold(), session.QueryNpcGold("merchant")));
    }

    private static int MerchantBolts(GameSessionOwner session) =>
        session.QueryNpcHolder("merchant")!.Value.Holder.Items.Where(item => item.Entity == "bolts").Sum(item => item.Facts.Quantity ?? 0);

    // ARC-UI-3343 (ledger QW1, QW5): the barter takes a count of an ammunition stack in both directions: the units and the price are the count's, the rest stays, 0 moves nothing.
    [TestMethod]
    public void A_stack_trades_the_asked_count_in_both_directions()
    {
        using var session = Session(bolts: true);
        var barter = Barter(session, Data("{1}{4010 4020 7039}"), []);
        var stack = barter.View().Wares.Single(line => line.Entity == "bolts");
        Assert.AreEqual((20, true), (stack.Count, stack.Stack));
        var unit = stack.Quote.Price;
        var gold = session.QueryGold();
        Assert.IsFalse(barter.Buy("bolts", 0).Moved, "a count of 0 moves nothing (QW5)");
        Assert.IsFalse(barter.Buy("bolts", 21).Moved, "a count above the stack is refused");
        Assert.AreEqual((gold, 20), (session.QueryGold(), MerchantBolts(session)));
        var bought = barter.Buy("bolts", 5);
        Assert.IsTrue(bought.Moved, bought.Text);
        Assert.AreEqual((5, unit * 5, gold - unit * 5, 15), (bought.Count, bought.Total, session.QueryGold(), MerchantBolts(session)));
        var held = barter.View().Hero.Single(line => line.Stack);
        Assert.AreEqual(5, held.Count);
        var sold = barter.Sell(held.Entity, 2);
        Assert.IsTrue(sold.Moved, sold.Text);
        Assert.AreEqual((2, 3, 17), (sold.Count, session.QueryAmmo(held.Entity)!.Value.Units, MerchantBolts(session)));
        Assert.IsFalse(barter.Sell(held.Entity, 0).Moved);
        Assert.IsFalse(barter.Sell(held.Entity, 4).Moved, "more than the hero's stack");
        Assert.AreEqual(3, session.QueryAmmo(held.Entity)!.Value.Units);
    }

    // 0x575360, 0x575200 (R6453): coins have no price, so only a companion's window moves them, by the count and for nothing.
    [TestMethod]
    public void Coins_go_to_a_companion_and_back_by_the_count()
    {
        using var session = Session();
        var barter = Barter(session, Data(), [], follower: true);
        var view = barter.View();
        var (own, its) = (barter.Offered(view, SessionHeroGrid.GoldEntity, sell: true)!, barter.Offered(view, "coins", sell: false)!);
        Assert.AreEqual((1000, true, true), (own.Count, own.Stack, barter.CanTrade(view, own, sell: true)), "the question is over the hero's pile");
        Assert.AreEqual((100, true, true), (its.Count, its.Stack, barter.CanTrade(view, its, sell: false)));
        Assert.IsFalse(barter.Sell(SessionHeroGrid.GoldEntity, 0).Moved, "a count of 0 moves nothing (QW5)");
        Assert.IsFalse(barter.Sell(SessionHeroGrid.GoldEntity, 1001).Moved, "more than the pile");
        var given = barter.Sell(SessionHeroGrid.GoldEntity, 30);
        Assert.AreEqual((true, 30, 0, 970, 130), (given.Moved, given.Count, given.Total, session.QueryGold(), session.QueryNpcGold("merchant")), given.Text);
        var taken = barter.Buy("coins", 50);
        Assert.AreEqual((true, 50, 0, 1020, 80), (taken.Moved, taken.Count, taken.Total, session.QueryGold(), session.QueryNpcGold("merchant")), taken.Text);
        Assert.IsTrue(barter.Buy("coins").Moved, "the whole pile");
        Assert.IsNull(barter.Offered(barter.View(), "coins", sell: false), "an emptied pile is gone");
        Assert.IsTrue(barter.Sell(SessionHeroGrid.GoldEntity, 7).Moved, "a companion without coins gets a new pile");
        Assert.AreEqual((1093, 7), (session.QueryGold(), session.QueryNpcGold("merchant")));
    }

    [TestMethod]
    public void Coins_go_back_at_a_merchant_in_both_directions()
    {
        using var session = Session();
        var barter = Barter(session, Data(), []);
        var view = barter.View();
        Assert.IsFalse(barter.CanTrade(view, barter.Offered(view, SessionHeroGrid.GoldEntity, sell: true)!, sell: true), "so nothing is asked");
        Assert.IsFalse(barter.CanTrade(view, barter.Offered(view, "coins", sell: false)!, sell: false));
        Assert.IsFalse(barter.Sell(SessionHeroGrid.GoldEntity).Moved);
        Assert.IsFalse(barter.Buy("coins").Moved);
        Assert.AreEqual((1000, 100), (session.QueryGold(), session.QueryNpcGold("merchant")));
        Assert.IsNull(barter.Offered(view, "axe", sell: true), "the merchant's item is not the hero's");
    }

    [TestMethod]
    public void A_count_on_a_single_item_is_refused_and_the_whole_stack_is_the_default()
    {
        using var session = Session(bolts: true);
        var barter = Barter(session, Data("{1}{4010 4020 7039}"), []);
        Assert.IsFalse(barter.Buy("axe", 1 + 1).Moved);
        var all = barter.Buy("bolts");
        Assert.IsTrue(all.Moved, all.Text);
        Assert.AreEqual(20, all.Count);
    }

    // ARC-UI-1926 (0x575200 on a location of 1000 and up, 0x462230): the merchant's worn items are not wares; the doll view's buy takes them, at no price below Master haggle.
    [TestMethod]
    public void A_worn_item_of_the_merchant_is_quoted_with_no_price_and_not_bought_below_master_haggle()
    {
        using var session = Session();
        var barter = Barter(session, Data(), []);
        var view = barter.View();
        var vest = view.WornWares.Single();
        Assert.AreEqual(("vest", 0, TradeRefusal.Worn), (vest.Entity, vest.Quote.Price, vest.Quote.Refusal));
        CollectionAssert.DoesNotContain(view.Wares.Select(line => line.Entity).ToArray(), "vest", "the diagnostic wares leave worn items out");
        var refused = barter.Buy("vest");
        Assert.AreEqual((false, 1000, 100, "won't sell (Worn)"), (refused.Moved, session.QueryGold(), session.QueryNpcGold("merchant"), refused.Text));
        Assert.AreEqual("vest", barter.View().WornWares.Single().Entity, "still worn");
    }

    // ARC-SCRIPT-2386 (IV14, mode 1 of the inventory window: 0x576520 paints, 0x575FA0 hit-tests): a switched-off item is on no barter line, the hero's, the merchant's or its worn one, so it cannot be bought or sold.
    [TestMethod]
    public void A_switched_off_item_is_on_no_barter_line()
    {
        using var session = Session(masterHaggle: true);
        var barter = Barter(session, Data(), []);
        var map = session.QueryActor().Map;
        var before = barter.View();
        Assert.IsTrue(before.Hero.Count > 0 && before.Wares.Count > 0 && before.WornWares.Count == 1);
        var items = before.Hero.Concat(before.Wares).Concat(before.WornWares).Select(line => line.Entity).ToArray();
        var changes = items.Select(entity => new MapChangeEdit(map, SessionItemOff.Key(entity), 1)).ToArray();
        Assert.AreEqual(GameSessionDisposition.Changed, session.ApplyChanges(session.Version, null, changes).Disposition);
        var view = barter.View();
        Assert.AreEqual((0, 0, 0), (view.Hero.Count, view.Wares.Count, view.WornWares.Count));
        Assert.IsFalse(barter.Buy("vest").Moved, "an item the window does not offer is not bought");
        Assert.AreEqual(GameSessionDisposition.Changed, session.ApplyChanges(session.Version, null, items.Select(entity => new MapChangeEdit(map, SessionItemOff.Key(entity), null)).ToArray()).Disposition);
        Assert.AreEqual(before.Hero.Count + before.Wares.Count + before.WornWares.Count, barter.View().Hero.Count + barter.View().Wares.Count + barter.View().WornWares.Count);
    }

    [TestMethod]
    public void A_master_of_haggle_buys_a_worn_item_which_leaves_the_merchants_slot_and_is_paid_for()
    {
        using var session = Session(masterHaggle: true);
        var barter = Barter(session, Data(), []);
        var vest = barter.View().WornWares.Single();
        Assert.AreEqual(TradeRefusal.None, vest.Quote.Refusal);
        Assert.IsTrue(vest.Quote.Price > 0, "a priced worn item");
        var bought = barter.Buy("vest");
        Assert.IsTrue(bought.Moved, bought.Text);
        Assert.AreEqual((1000 - vest.Quote.Price, 100 + vest.Quote.Price), (session.QueryGold(), session.QueryNpcGold("merchant")));
        Assert.AreEqual(0, barter.View().WornWares.Count, "it left the slot");
        CollectionAssert.Contains(barter.View().Hero.Select(line => line.Entity).ToArray(), "vest");
    }

    [TestMethod]
    public void A_worn_item_is_bought_from_the_merchant_itself_when_a_substitute_container_is_shown()
    {
        using var session = Session(masterHaggle: true, chest: true);
        var data = Data();
        var barter = new AreaBarter(session, new AreaInventoryHost([]), data,
            new AreaBarterMerchant("merchant", "Smith", 100, false, false, data.BuyList(1), false) { Container = "chest", ContainerBuyList = data.BuyList(1) },
            () => 50, _ => true, (entity, _) => entity);
        var view = barter.View();
        Assert.AreEqual("vest", view.WornWares.Single().Entity, "the doll view is the merchant's");
        Assert.AreEqual("chest-axe", view.Wares.Single().Entity, "the shown grid is the container's");
        var bought = barter.Buy("vest");
        Assert.IsTrue(bought.Moved, bought.Text);
        Assert.AreEqual("chest-axe", barter.View().Wares.Single().Entity, "the container's list is untouched");
    }

    // ARC-WORLD-5059 (0x573590): the window also closes when its shown object, the substitute container, is removed (a script's destroy or a break that destroyed it).
    [TestMethod]
    public void The_barter_closes_on_the_removal_of_its_shown_substitute_container()
    {
        AreaBarter WithChest(GameSessionOwner session, string container = "chest")
        {
            var data = Data();
            return new AreaBarter(session, new AreaInventoryHost([]), data,
                new AreaBarterMerchant("merchant", "Smith", 100, false, false, data.BuyList(1), false) { Container = container, ContainerBuyList = data.BuyList(1) },
                () => 50, _ => true, (entity, _) => entity);
        }
        using var scripted = Session(chest: true);
        var shown = WithChest(scripted);
        Assert.IsFalse(shown.ShownRemoved(1), "a whole container stays");
        Assert.AreEqual(GameSessionDisposition.Changed, scripted.ApplyChanges(scripted.Version, null,
            [new(new SessionMapId(1), MapChangeKey.ForEntity("chest", AreaUseScriptHost.DestroyedProperty), 1)]).Disposition);
        Assert.IsTrue(shown.ContainerRemoved(1), "a script destroyed the container");
        Assert.IsFalse(shown.MerchantRemoved(1), "the merchant is still there");
        Assert.IsTrue(shown.ShownRemoved(1));

        using var broken = Session(chest: true);
        var spilled = WithChest(broken);
        Assert.AreEqual(GameSessionDisposition.Changed, broken.ApplyChanges(broken.Version, null,
            [new(new SessionMapId(1), MapChangeKey.ForEntity("chest", GameSessionOwner.ObjectConditionProperty), (long)SessionObjectCondition.Destroyed)]).Disposition);
        Assert.IsTrue(spilled.ContainerRemoved(1), "a break destroyed or spilled the container");

        using var busted = Session(chest: true);
        Assert.AreEqual(GameSessionDisposition.Changed, busted.ApplyChanges(busted.Version, null,
            [new(new SessionMapId(1), MapChangeKey.ForEntity("chest", GameSessionOwner.ObjectConditionProperty), (long)SessionObjectCondition.Busted)]).Disposition);
        Assert.IsFalse(WithChest(busted).ContainerRemoved(1), "a busted container is still there");

        using var plain = Session();
        var own = Barter(plain, Data(), []);
        Assert.IsFalse(own.ContainerRemoved(1), "a merchant with no substitute container has nothing to test");
        Assert.IsFalse(own.ShownRemoved(1));
        Assert.AreEqual(GameSessionDisposition.Changed, plain.ApplyChanges(plain.Version, null,
            [new(new SessionMapId(1), MapChangeKey.ForEntity("chest", AreaUseScriptHost.DestroyedProperty), 1)]).Disposition);
        Assert.IsFalse(own.ShownRemoved(1), "another object's removal closes nothing");
    }

    [TestMethod]
    public void A_followers_worn_item_is_taken_for_nothing_and_leaves_its_slot()
    {
        using var session = Session();
        var barter = Barter(session, Data(), [], follower: true);
        var taken = barter.Buy("vest");
        Assert.IsTrue(taken.Moved, taken.Text);
        Assert.AreEqual((1000, 100), (session.QueryGold(), session.QueryNpcGold("merchant")), "no coins change hands");
        Assert.AreEqual(0, barter.View().WornWares.Count, "it left the slot");
        CollectionAssert.Contains(barter.View().Hero.Select(line => line.Entity).ToArray(), "vest");
    }

    private static readonly SessionWearableItem Sword = new(new(SessionItemType.Weapon, KitSword, 4100, 34100), [], false, new EquipmentItem
    {
        Kind = EquipmentItemKind.Weapon, HitPoints = 20, MaxHitPoints = 20,
        Weapon = new EquipmentWeapon { Skill = Arcanum.Simulation.Combat.CombatSkill.Melee, SpeedFactor = 15 },
    });

    // ARC-UI-2570 (BA1, RM3d): the merchant's wear of a body armour is the art and light hooks' input: the worn record names the armour, so the NPC's body art is derived from it and its carried light is recalculated.
    [TestMethod]
    public void A_body_armour_sold_onto_the_merchants_slot_changes_its_body_art()
    {
        using var session = Session(vest: false);
        var barter = Barter(session, Data(), [], wearer: true);
        var armor = new SessionWearableItem(Sword.Kind, [], false, new EquipmentItem { Kind = EquipmentItemKind.Armor, Armor = new EquipmentArmor { Coverage = ArmorCoverage.Torso, Sizes = ArmorSizes.Medium } });
        Assert.IsNull(session.QueryNpcBodyArmorChange("merchant"), "the map data's art stands before the sale");
        var sold = barter.SellOnSlot("kit:1", EquipmentSlot.Armor, armor);
        Assert.IsTrue(sold.Moved, $"{sold.Text} {barter.MerchantWearRefusal(armor, EquipmentSlot.Armor)} {sold.Result.Failure}");
        Assert.AreEqual("kit:1", session.QueryNpcWorn("merchant")!.Worn.Single(worn => worn.Slot == EquipmentSlot.Armor).Item);
        Assert.IsNotNull(session.QueryNpcBodyArmorChange("merchant"), "the wield-on hook rewrote the merchant's body art");
    }

    // ARC-UI-2138 (0x574BC1..0x574BF7, 0x575360 with 1000 + slot): the hero's item released on an empty fitting slot of the merchant's doll is sold and worn by the merchant.
    [TestMethod]
    public void A_hero_item_sold_onto_an_empty_slot_of_the_merchants_doll_is_paid_for_and_worn_by_the_merchant()
    {
        using var session = Session(vest: false);
        var barter = Barter(session, Data(), [], wearer: true);
        var sold = barter.SellOnSlot("kit:1", EquipmentSlot.Weapon, Sword);
        Assert.IsTrue(sold.Moved, sold.Text);
        Assert.AreEqual((1055, 45, 55), (session.QueryGold(), session.QueryNpcGold("merchant"), sold.Total), "the sale price 55 is paid");
        CollectionAssert.AreEqual(new[] { (EquipmentSlot.Weapon, "kit:1") }, session.QueryNpcWorn("merchant")!.Worn.Select(worn => (worn.Slot, worn.Item)).ToArray());
        var view = barter.View();
        Assert.AreEqual("kit:1", view.WornWares.Single().Entity, "the doll view shows it on the merchant");
        CollectionAssert.DoesNotContain(view.Hero.Select(line => line.Entity).ToArray(), "kit:1");
    }

    [TestMethod]
    public void A_slot_that_refuses_the_item_draws_no_quote()
    {
        List<int> picks = [];
        using var bare = Session(vest: false);
        Assert.AreEqual("", Barter(bare, Data(), [], wearer: true, lines: Voice(picks)).SellOnSlot("kit:1", EquipmentSlot.Shield, Sword).Text, "the wear test");
        using var dressed = Session();
        var armor = new SessionWearableItem(Sword.Kind, [], false, new EquipmentItem { Kind = EquipmentItemKind.Armor, Armor = new EquipmentArmor { Coverage = ArmorCoverage.Torso, Sizes = ArmorSizes.Medium } });
        var filled = Barter(dressed, Data(), [], wearer: true, lines: Voice(picks)).SellOnSlot("kit:1", EquipmentSlot.Armor, armor);
        Assert.AreEqual((false, "", 0), (filled.Moved, filled.Text, picks.Count), "the filled slot");
        Assert.AreEqual("L1100 55.", Barter(bare, Data(), [], wearer: true, lines: Voice(picks)).SellOnSlot("kit:1", EquipmentSlot.Weapon, Sword).Line, "a slot that takes it quotes it first");
    }

    [TestMethod]
    public void A_wear_test_refusal_or_a_filled_slot_puts_the_item_back_silently()
    {
        using var session = Session(vest: false);
        var barter = Barter(session, Data(), [], wearer: true);
        var version = session.Version;
        var wrong = barter.SellOnSlot("kit:1", EquipmentSlot.Shield, Sword);
        Assert.AreEqual((false, "", 1000, 100), (wrong.Moved, wrong.Text, session.QueryGold(), session.QueryNpcGold("merchant")), "a sword does not fit the shield slot");
        var crippled = new AreaInventoryHost([]) { NpcWearerFacts = (_, _) => new EquipmentWearer { CrippledArmsBoth = true } };
        var cannot = new AreaBarter(session, crippled, Data(), new AreaBarterMerchant("merchant", "Smith", 100, false, false, Data().BuyList(1), false), () => 50, _ => true, (entity, _) => entity)
            .SellOnSlot("kit:1", EquipmentSlot.Weapon, Sword);
        Assert.AreEqual((false, ""), (cannot.Moved, cannot.Text), "a merchant with both arms crippled cannot wield it");
        Assert.AreEqual(version, session.Version, "nothing changed");
        Assert.IsNull(session.QueryNpcWorn("merchant"));
        Assert.IsFalse(Barter(session, Data(), []).SellOnSlot("kit:1", EquipmentSlot.Weapon, Sword).Moved, "a merchant the host cannot describe takes nothing");
        // A slot the merchant's list shows filled: the session refuses before any effect (the original never swaps an NPC's slot).
        var armor = new SessionWearableItem(Sword.Kind, [], false, new EquipmentItem { Kind = EquipmentItemKind.Armor, Armor = new EquipmentArmor { Coverage = ArmorCoverage.Torso } });
        using var dressed = Session();
        var filled = dressed.BarterSellWorn(dressed.Version, "merchant", "kit:1", EquipmentSlot.Armor, armor, 55, default, AreaInventoryHost.DiagnosticInsertCheck);
        Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.InvalidEquipment), (filled.Disposition, filled.Failure));
        // The merchant that already wears map data items keeps them: the new record has the vest and the sword; a refused sale leaves the record as it was.
        var tooDear = dressed.BarterSellWorn(dressed.Version, "merchant", "kit:1", EquipmentSlot.Weapon, Sword, 500, default, AreaInventoryHost.DiagnosticInsertCheck);
        Assert.AreEqual(GameSessionFailure.GoldShort, tooDear.Failure, "500 coins more than the merchant has");
        Assert.IsNull(dressed.QueryNpcWorn("merchant"), "no record made by the refused sale");
        var added = dressed.BarterSellWorn(dressed.Version, "merchant", "kit:1", EquipmentSlot.Weapon, Sword, 55, default, AreaInventoryHost.DiagnosticInsertCheck);
        Assert.AreEqual(GameSessionDisposition.Changed, added.Disposition, added.Failure.ToString());
        CollectionAssert.AreEqual(new[] { (EquipmentSlot.Weapon, "kit:1"), (EquipmentSlot.Armor, "vest") },
            dressed.QueryNpcWorn("merchant")!.Worn.Select(worn => (worn.Slot, worn.Item)).ToArray());
        var scripted = session.BarterSellWorn(session.Version, "merchant", "kit:1", EquipmentSlot.Weapon, Sword with { ScriptPoints = [SessionScriptPoint.WieldOn] }, 55, default, AreaInventoryHost.DiagnosticInsertCheck);
        Assert.AreEqual(GameSessionFailure.ItemScriptUnsupported, scripted.Failure, "NOT READY: the wield scripts of the merchant's wear");
        var spelled = session.BarterSellWorn(session.Version, "merchant", "kit:1", EquipmentSlot.Weapon, Sword with { HasItemSpells = true }, 55, default, AreaInventoryHost.DiagnosticInsertCheck);
        Assert.AreEqual(GameSessionFailure.ItemEffectUnsupported, spelled.Failure);
        Assert.AreEqual(version, session.Version, "still nothing changed");
    }

    private static SessionWearableItem Fitting(EquipmentSlot slot) => slot == EquipmentSlot.Weapon ? Sword : new(Sword.Kind, [], false, new EquipmentItem
    {
        Kind = EquipmentItemKind.Armor,
        Armor = new EquipmentArmor
        {
            Sizes = ArmorSizes.Medium,
            Coverage = slot switch
            {
                EquipmentSlot.Helmet => ArmorCoverage.Helmet,
                EquipmentSlot.Ring1 or EquipmentSlot.Ring2 => ArmorCoverage.Ring,
                EquipmentSlot.Medallion => ArmorCoverage.Medallion,
                EquipmentSlot.Shield => ArmorCoverage.Shield,
                EquipmentSlot.Armor => ArmorCoverage.Torso,
                EquipmentSlot.Gauntlets => ArmorCoverage.Gauntlets,
                _ => ArmorCoverage.Boots,
            },
        },
    });

    // ARC-MAGIC-5580 (EQ1, 0x464D20): a merchant or a follower whose spell flags hold a "body of" form (0x4..0x20) or a polymorph (0x20000) refuses the release on every slot of its doll silently, in both rule modes; the release
    // on its grid still moves the item, and once the form is off the same release on the slot is worn.
    [TestMethod]
    [DataRow(0x4)]
    [DataRow(0x8)]
    [DataRow(0x10)]
    [DataRow(0x20)]
    [DataRow(0x20000)]
    public void A_merchant_or_a_follower_in_a_no_wear_form_refuses_an_item_on_its_doll_silently(int form)
    {
        // The session keeps spell flags for map entities only.
        const string Shaped = "oid:shaped";
        foreach (var mode in Enum.GetValues<RuleMode>())
        foreach (var follower in new[] { false, true })
        foreach (var grid in new[] { false, true })
        {
            var why = $"{mode} follower {follower} grid {grid} 0x{form:X}";
            using var session = Session(vest: false, npc: Shaped);
            session.SelectRules(mode);
            void Flag(int bits, bool on) => session.WriteObjectFlag(session.Version, Shaped, SessionObjectFlagField.Spell, bits, on, false);
            var barter = Barter(session, Data(), [], follower: follower, wearer: true, npc: Shaped);
            Flag(form, true);
            Assert.AreEqual(form, session.QueryObjectFlags(Shaped).Spell(0), why);
            var version = session.Version;
            foreach (var slot in Enum.GetValues<EquipmentSlot>())
            {
                // An item that fits the slot, so that only the form refuses it.
                Assert.AreEqual(EquipmentRefusal.NotWieldable, barter.MerchantWearRefusal(Fitting(slot), slot), $"{why} {slot}");
                var refused = barter.SellOnSlot("kit:1", slot, Fitting(slot));
                Assert.AreEqual((false, ""), (refused.Moved, refused.Text), $"{why} {slot}");
            }
            Assert.AreEqual((version, 1000, 100), (session.Version, session.QueryGold(), session.QueryNpcGold(Shaped)), why);
            Assert.IsNull(session.QueryNpcWorn(Shaped), why);
            CollectionAssert.Contains(barter.View().Hero.Select(line => line.Entity).ToArray(), "kit:1", why);
            if (grid)
            {
                var given = barter.Sell("kit:1");
                Assert.IsTrue(given.Moved, $"{why}: {given.Text}");
                Assert.AreEqual(0, barter.View().WornWares.Count, $"{why}: it lies in the pack");
                CollectionAssert.Contains(barter.View().Wares.Select(line => line.Entity).ToArray(), "kit:1", why);
                continue;
            }
            Flag(form, false);
            // A spell flag outside the form (shrunk) refuses nothing.
            Flag(0x80000, true);
            foreach (var slot in Enum.GetValues<EquipmentSlot>()) Assert.AreEqual(EquipmentRefusal.None, barter.MerchantWearRefusal(Fitting(slot), slot), $"{why} {slot}: the form is off");
            var worn = barter.SellOnSlot("kit:1", EquipmentSlot.Weapon, Sword);
            Assert.IsTrue(worn.Moved, $"{why}: {worn.Text}");
            CollectionAssert.AreEqual(new[] { (EquipmentSlot.Weapon, "kit:1") }, session.QueryNpcWorn(Shaped)!.Worn.Select(item => (item.Slot, item.Item)).ToArray(), why);
        }
    }

    // ARC-UI-2571 (0x466510 in 0x461CA0): a grid sale into the merchant takes the weight test (code 1) and the grid room test (code 2): the item stays with the hero, nothing is paid, the refusal is the insert refusal's text.
    [TestMethod]
    public void A_grid_sale_the_merchant_cannot_carry_or_has_no_room_for_is_refused()
    {
        using var session = Session(vest: false);
        var version = session.Version;
        var heavy = Barter(session, Data(), [], gridCheck: _ => SessionInsertVerdict.TooHeavy).Sell("kit:1");
        Assert.IsFalse(heavy.Moved, heavy.Text);
        Assert.AreEqual(GameSessionFailure.InsertRefused, heavy.Result.Failure);
        Assert.AreEqual(SessionInsertVerdict.TooHeavy, heavy.Result.Verdict);
        StringAssert.StartsWith(heavy.Text, "refused:");
        var crowded = Barter(session, Data(), [], gridCheck: _ => SessionInsertVerdict.NoRoom).Sell("kit:1");
        Assert.IsFalse(crowded.Moved, crowded.Text);
        Assert.AreEqual(SessionInsertVerdict.NoRoom, crowded.Result.Verdict);
        StringAssert.Contains(crowded.Text, "no free room in the grid");
        Assert.AreEqual((version, 1000, 100), (session.Version, session.QueryGold(), session.QueryNpcGold("merchant")));
        var fits = Barter(session, Data(), [], gridCheck: _ => SessionInsertVerdict.Accepted).Sell("kit:1");
        Assert.IsTrue(fits.Moved, fits.Text);
    }

    // ARC-UI-2571: a merchant the AI host cannot describe (no grid check) keeps the diagnostic check.
    [TestMethod]
    public void A_grid_sale_into_a_merchant_the_host_cannot_describe_takes_the_diagnostic_check()
    {
        using var session = Session(vest: false);
        Assert.IsTrue(Barter(session, Data(), []).Sell("kit:1").Moved);
    }

    // ARC-UI-2159 (0x466510 in 0x466640): the weight test of the merchant's carry weight refuses the sale onto a slot as it refuses a grid sale: the item stays with the hero, nothing is paid and no worn record is made.
    [TestMethod]
    public void A_sale_onto_a_slot_the_merchant_cannot_carry_is_refused_by_the_weight_test()
    {
        using var session = Session(vest: false);
        var version = session.Version;
        var heavy = Barter(session, Data(), [], wearer: true, slotCheck: _ => SessionInsertVerdict.TooHeavy).SellOnSlot("kit:1", EquipmentSlot.Weapon, Sword);
        Assert.IsFalse(heavy.Moved, heavy.Text);
        StringAssert.StartsWith(heavy.Text, "refused:");
        Assert.AreEqual((version, 1000, 100), (session.Version, session.QueryGold(), session.QueryNpcGold("merchant")));
        Assert.IsNull(session.QueryNpcWorn("merchant"));
        var light = Barter(session, Data(), [], wearer: true, slotCheck: _ => SessionInsertVerdict.Accepted).SellOnSlot("kit:1", EquipmentSlot.Weapon, Sword);
        Assert.IsTrue(light.Moved, light.Text);
    }

    [TestMethod]
    public void A_sale_onto_a_slot_in_a_followers_window_is_free_and_a_refused_sale_leaves_no_worn_record()
    {
        using var session = Session(vest: false);
        var free = Barter(session, Data(), [], follower: true, wearer: true).SellOnSlot("kit:1", EquipmentSlot.Weapon, Sword);
        Assert.IsTrue(free.Moved, free.Text);
        Assert.AreEqual((1000, 100), (session.QueryGold(), session.QueryNpcGold("merchant")), "no coins change hands");
        Assert.AreEqual(EquipmentSlot.Weapon, session.QueryNpcWorn("merchant")!.Worn.Single().Slot);
        using var refused = Session(vest: false);
        var notDealt = Barter(refused, Data("{1}{4020}"), [], wearer: true).SellOnSlot("kit:1", EquipmentSlot.Weapon, Sword);
        Assert.AreEqual((false, "won't buy (NotDealt)"), (notDealt.Moved, notDealt.Text), "price 0 puts it back");
        Assert.IsNull(refused.QueryNpcWorn("merchant"));
    }

    // ARC-UI-1824: the lines an item script printed during a trade follow the trade's text (as the loot window shows them), for a trade that moved and for a refused one.
    [TestMethod]
    public void The_lines_an_item_script_printed_during_a_trade_follow_the_trade_text()
    {
        using var session = Session();
        var barter = Barter(session, Data(), []);
        var line = barter.View().Wares.First(item => item.Entity == "axe");
        InventoryMutationResult Result(GameSessionDisposition disposition, GameSessionFailure failure, params SessionScriptMessage[] printed) =>
            new(disposition, failure, null, null, session.Version) { Messages = printed };
        var said = new SessionScriptMessage(600, 2, 0, "The ring hums.");
        var also = new SessionScriptMessage(600, 3, 0, " It cools. ");

        var bought = barter.Settle(TradeDirection.PcBuys, line, Result(GameSessionDisposition.Changed, GameSessionFailure.None, said, also));
        Assert.IsTrue(bought.Text.StartsWith("bought axe", StringComparison.Ordinal), bought.Text);
        Assert.IsTrue(bought.Text.EndsWith(" — The ring hums. It cools.", StringComparison.Ordinal), bought.Text);

        var sold = barter.Settle(TradeDirection.PcSells, line, Result(GameSessionDisposition.Changed, GameSessionFailure.None, said));
        Assert.IsTrue(sold.Text.StartsWith("sold axe", StringComparison.Ordinal) && sold.Text.EndsWith(" — The ring hums.", StringComparison.Ordinal), sold.Text);

        var refused = barter.Settle(TradeDirection.PcSells, line, Result(GameSessionDisposition.Rejected, GameSessionFailure.GoldShort, said));
        Assert.AreEqual("the merchant cannot pay — The ring hums.", refused.Text, "a script that ran before the refusal may have printed");

        var silent = barter.Settle(TradeDirection.PcBuys, line, Result(GameSessionDisposition.Changed, GameSessionFailure.None));
        Assert.IsFalse(silent.Text.Contains('—', StringComparison.Ordinal), "no printed line, no suffix");

        CollectionAssert.AreEqual(new[] { said, also }, bought.Printed.ToArray(), "the message window gets the lines themselves");
        Assert.AreEqual((null, null), (bought.Line, refused.Line), "none of them is on the quote line, nor is the refusal");
    }

    [TestMethod]
    public void A_finished_trade_leaves_the_quote_line_as_the_quote_made_it()
    {
        using var session = Session();
        List<int> picks = [];
        var barter = Barter(session, Data(), [], lines: Voice(picks));
        var text = new AreaBarterText();
        text.Say(barter.Hover("kit:1")!);
        text.Note("how many of kit:1?");
        text.Take(barter.Sell("kit:1"));
        Assert.AreEqual(("L1100 55.", "sold kit:1 for 55", 1), (text.Quote, text.Message, picks.Count));

        text.Take(barter.Buy("kit:1"));
        Assert.IsTrue(text.Message.StartsWith("bought kit:1", StringComparison.Ordinal), text.Message);
        Assert.IsTrue(text.Quote.StartsWith("L800 ", StringComparison.Ordinal), "a drop without a rest quotes the item first: " + text.Quote);
        Assert.AreEqual(2, picks.Count);

        Assert.AreEqual("L900.", barter.QuoteDrop(barter.View(), "vest"), "a stack's quantity question comes after the quote");
        text.Take(barter.Buy("vest"));
        Assert.AreEqual(3, picks.Count, "the drop that goes on draws no second line");
        Assert.AreEqual("L900.", text.Quote, "the drop's own quote stays after the refusal");

        var mute = Barter(session, Data(), []);
        text.Say("kept");
        text.Take(mute.Sell("kit:1"));
        Assert.AreEqual("kept", text.Quote, "without a voice the line stays too");
    }

    // Ledger R6261-1, R6261-2, R6261-4: the hero is told why a move was refused in the message window, and the merchant's quote stays.
    [TestMethod]
    public void A_refused_move_leaves_the_quote_and_tells_the_hero_in_the_message_window()
    {
        using var session = Session(vest: false, bolts: true);
        int[] Told() => session.TakeItemRefusalReceipts().Select(receipt => receipt.Message).ToArray();
        AreaBarterText Rested(AreaBarter barter, string item) { var text = new AreaBarterText(); text.Say(barter.Hover(item)!); return text; }
        AreaBarter Taking(SessionInsertVerdict hero) => new(session, new AreaInventoryHost([], _ => hero), Data(), new AreaBarterMerchant("merchant", "Smith", 100, false, false, Data().BuyList(1), false),
            () => 50, _ => true, (entity, _) => entity) { Lines = Voice([]) };

        foreach (var (verdict, line) in new[] { (SessionInsertVerdict.TooHeavy, 101), (SessionInsertVerdict.NoRoom, 102) })
        {
            var selling = Barter(session, Data(), [], wearer: true, lines: Voice([]), gridCheck: _ => verdict, slotCheck: _ => verdict);
            foreach (var sell in new Func<AreaBarterTrade>[] { () => selling.Sell("kit:1"), () => selling.SellOnSlot("kit:1", EquipmentSlot.Weapon, Sword) })
            {
                var text = Rested(selling, "kit:1");
                text.Take(sell());
                Assert.AreEqual("L1100 55.", text.Quote);
                StringAssert.StartsWith(text.Message, "refused:");
                CollectionAssert.AreEqual(new[] { line }, Told(), "the merchant's refusal is told to the hero, once");
            }

            var buying = Taking(verdict);
            var ware = Rested(buying, "axe");
            var quote = ware.Quote;
            ware.Take(buying.Buy("axe"));
            Assert.AreEqual(quote, ware.Quote);
            StringAssert.StartsWith(quote, "L800 ");
            StringAssert.StartsWith(ware.Message, "refused:");
            CollectionAssert.AreEqual(new[] { line }, Told());

            Assert.IsFalse(buying.RefusedBeforeLift("axe", sell: false)!.Moved);
            CollectionAssert.AreEqual(new[] { line }, Told(), "Steamwoven gives the reason of a right release too");
            session.SelectRules(RuleMode.Original);
            Assert.IsFalse(buying.RefusedBeforeLift("axe", sell: false)!.Moved);
            Assert.AreEqual(0, Told().Length, "the original asks the ware's owner, so nobody is told");
            Assert.IsFalse(buying.Buy("axe").Moved);
            CollectionAssert.AreEqual(new[] { line }, Told(), "a drag tells under both");
            session.SelectRules(RuleMode.Steamwoven);
        }

        // A stack without room lies on the tile and is paid for: the move itself has told the hero.
        var bolts = Barter(session, Data(), []);
        bolts.Settle(TradeDirection.PcBuys, bolts.View().Wares.Single(line => line.Entity == "bolts"),
            new(GameSessionDisposition.Changed, GameSessionFailure.None, "made:1", SessionInsertVerdict.NoRoom, session.Version) { OnTile = true });
        Assert.AreEqual(0, Told().Length, "no second message");
    }

    // Ledger R6261-4: the receiver is asked with the whole stack before the quote, the price, the coins and the quantity question.
    [TestMethod]
    public void A_right_released_stack_the_receiver_refuses_is_neither_quoted_nor_moved_nor_paid()
    {
        using var session = Session(vest: false, bolts: true);
        int[] Told() => session.TakeItemRefusalReceipts().Select(receipt => receipt.Message).ToArray();
        var data = Data("{1}{4010 4020 7039}");
        Assert.IsTrue(Barter(session, data, []).Buy("bolts", 5).Moved);
        var own = Barter(session, data, []).View().Hero.Single(line => line.Stack).Entity;
        var before = (session.Version, session.QueryGold(), session.QueryNpcGold("merchant"), MerchantBolts(session), session.QueryAmmo(own)!.Value.Units);
        void Refused(AreaBarter barter, string item, bool sell, SessionInsertVerdict verdict, params int[] told)
        {
            var text = new AreaBarterText();
            text.Say("kept");
            var trade = barter.RefusedBeforeLift(item, sell);
            Assert.IsNotNull(trade, item);
            text.Take(trade);
            Assert.AreEqual((false, verdict, "kept"), (trade.Moved, trade.Result.Verdict, text.Quote));
            StringAssert.StartsWith(text.Message, "refused:");
            CollectionAssert.AreEqual(told, Told());
            Assert.AreEqual(before, (session.Version, session.QueryGold(), session.QueryNpcGold("merchant"), MerchantBolts(session), session.QueryAmmo(own)!.Value.Units));
        }
        foreach (var mode in new[] { RuleMode.Steamwoven, RuleMode.Original })
        {
            session.SelectRules(mode);
            before = before with { Version = session.Version };
            foreach (var follower in new[] { false, true })
            {
                var selling = Barter(session, data, [], follower: follower, gridCheck: _ => SessionInsertVerdict.TooHeavy);
                Refused(selling, own, sell: true, SessionInsertVerdict.TooHeavy, 101);
                Refused(selling, SessionHeroGrid.GoldEntity, sell: true, SessionInsertVerdict.TooHeavy, 101);
                var buying = new AreaBarter(session, new AreaInventoryHost([], _ => SessionInsertVerdict.TooHeavy), data, new AreaBarterMerchant("merchant", "Smith", 100, false, false, data.BuyList(1), follower),
                    () => 50, _ => true, (entity, _) => entity);
                foreach (var ware in new[] { "bolts", "coins", "axe" })
                    Refused(buying, ware, sell: false, SessionInsertVerdict.TooHeavy, mode == RuleMode.Original ? [] : [101]);
            }
            var fits = Barter(session, data, [], gridCheck: _ => SessionInsertVerdict.Accepted);
            Assert.IsNull(fits.RefusedBeforeLift(own, sell: true));
            Assert.IsNull(fits.RefusedBeforeLift("bolts", sell: false));
            Assert.IsNull(fits.RefusedBeforeLift("nothing", sell: false), "the trade's to refuse");
        }
    }

    [TestMethod]
    public void A_right_release_with_a_stock_chest_asks_the_chest_for_a_sale_and_the_hero_for_its_wares()
    {
        using var session = Session(chest: true, vest: true);
        var host = new AreaInventoryHost([], _ => SessionInsertVerdict.NoRoom) { NpcGridInsertCheck = holder => holder == "merchant" ? _ => SessionInsertVerdict.TooHeavy : null };
        var barter = new AreaBarter(session, host, Data(), new AreaBarterMerchant("merchant", "Smith", 100, false, false, Data().BuyList(1), false) { Container = "chest" }, () => 50, _ => true, (entity, _) => entity);
        Assert.IsNull(barter.RefusedBeforeLift("kit:1", sell: true), "the chest has room; the merchant's own weight is not asked");
        Assert.AreEqual(SessionInsertVerdict.NoRoom, barter.RefusedBeforeLift("chest-axe", sell: false)?.Result.Verdict);
        Assert.AreEqual(SessionInsertVerdict.NoRoom, barter.RefusedBeforeLift("vest", sell: false)?.Result.Verdict, "a worn ware is the merchant's own");
        Assert.AreEqual(SessionInsertVerdict.NoRoom, barter.RefusedBeforeLift("coins", sell: false)?.Result.Verdict, "so are its coins");
    }

    [TestMethod]
    public void A_slot_that_refuses_the_item_leaves_the_quote_line()
    {
        using var session = Session(vest: false);
        var barter = Barter(session, Data(), [], wearer: true, lines: Voice([]));
        var text = new AreaBarterText();
        text.Say(barter.Hover("kit:1")!);
        text.Take(barter.SellOnSlot("kit:1", EquipmentSlot.Shield, Sword));
        Assert.AreEqual(("L1100 55.", ""), (text.Quote, text.Message));
        Assert.AreEqual(0, session.TakeItemRefusalReceipts().Count, "the merchant's slot refuses without a word");
    }

    [TestMethod]
    public void The_shop_before_a_game_posts_the_scripts_lines_and_then_the_refusals_once()
    {
        using var session = Session(vest: false);
        Barter(session, Data(), [], gridCheck: _ => SessionInsertVerdict.TooHeavy).Sell("kit:1");
        var said = new SessionScriptMessage(600, 2, 4, "The ring hums.");
        CollectionAssert.AreEqual(new[] { "The ring hums.", "You cannot carry that much weight" }, AreaScriptMessages.ShopEntries(session, [said], () => null).Select(entry => entry.Title).ToArray());
        CollectionAssert.AreEqual(new[] { "The ring hums." }, AreaScriptMessages.ShopEntries(session, [said], () => throw new InvalidOperationException("no texts are asked for")).Select(entry => entry.Title).ToArray());
    }

    [TestMethod]
    public void A_sale_pays_at_most_the_merchants_coins()
    {
        using var session = Session();
        Assert.AreEqual(GameSessionFailure.None, session.TakeGoldFromNpc(session.Version, "merchant", 70).Failure);
        var sold = Barter(session, Data(), []).Sell("kit:1");
        Assert.AreEqual((true, 30, "sold kit:1 for 30"), (sold.Moved, sold.Total, sold.Text), "the quote 55 capped at 30 coins");
        Assert.AreEqual((1100, 0), (session.QueryGold(), session.QueryNpcGold("merchant")));
    }

    [TestMethod]
    public void Refusals_and_a_loving_merchants_reaction()
    {
        using var session = Session();
        var changes = new List<int>();
        Assert.AreEqual("won't buy (NotDealt)", Barter(session, Data("{1}{4020}"), changes).Sell("kit:1").Text);
        // Reaction 101 (love): the buy price is 80 % of 760 = 608; the merchant's surplus 208 gives 5 + 8 / 100 = 5.
        var loving = Barter(session, Data(), changes, reaction: 101);
        var bought = loving.Buy("axe");
        Assert.AreEqual((true, 608, 5), (bought.Moved, bought.Total, bought.ReactionChange));
        CollectionAssert.AreEqual(new[] { 5 }, changes);
        Assert.IsFalse(loving.Buy("axe").Moved, "no longer a ware");
        using var poor = Session();
        Assert.AreEqual(GameSessionFailure.None, poor.BarterSell(poor.Version, "merchant", "kit:1", 1, 0, default, AreaInventoryHost.DiagnosticInsertCheck).Failure);
        Assert.AreEqual(GameSessionFailure.None, poor.TakeGoldFromNpc(poor.Version, "merchant", 100).Failure);
        Assert.AreEqual("not enough money", Barter(poor, Data(), changes, reaction: -10).Buy("axe").Text, "1520 > 1100");
    }

    // A voice that names the range it was asked for and prints the numbers it got; the picks are counted.
    private static AreaMerchantLines Voice(List<int> picks, Func<bool>? canSpeak = null) => new((first, last) =>
        {
            Assert.AreEqual(first + 99, last);
            picks.Add(first);
            return first is 1400 ? $"L{first} %d of %d." : first is 800 or 1100 ? $"L{first} %d." : $"L{first}.";
        }, group => $"C{group}.", canSpeak ?? (() => true));

    [TestMethod]
    public void The_merchant_says_its_line_for_each_quote_and_refusal()
    {
        using var session = Session();
        List<int> picks = [];
        var barter = Barter(session, Data(), [], lines: Voice(picks));
        Assert.AreEqual("L1100 55.", barter.Hover("kit:1"));
        Assert.AreEqual("L800 760.", barter.Hover("axe"));
        Assert.AreEqual("L900.", barter.Hover("vest"), "a worn ware below Master haggle");
        Assert.AreEqual("L900.", barter.Hover("coins"), "the merchant's own coins");
        Assert.AreEqual("L1200.", barter.Hover(SessionHeroGrid.GoldEntity), "the hero's coins");
        Assert.AreEqual("", barter.Hover(null), "no item clears the line");
        Assert.IsNull(barter.Hover("nothing"));
        Assert.AreEqual(5, picks.Count, "one pick a rest");
        Assert.AreEqual("L1200.", Barter(session, Data("{1}{4020}"), [], lines: Voice(picks)).Hover("kit:1"), "not dealt in");
        Assert.AreEqual(GameSessionFailure.None, session.TakeGoldFromNpc(session.Version, "merchant", 60).Failure);
        Assert.AreEqual("L1400 55 of 40.", barter.Hover("kit:1"), "the uncapped price, then the coins");
        Assert.AreEqual(40, barter.Sell("kit:1").Total, "the sale goes on for the coins");
    }

    [TestMethod]
    public void A_stolen_item_has_a_refusal_of_its_own()
    {
        using var session = Session();
        List<int> picks = [];
        var data = AreaBarterData.Create(Mes("{1}{Smith: 1,1}"), Mes("{1}{4010 4020}"),
            new Dictionary<int, CombatFields> { [KitSword] = Weapon(KitSword, 100, TradeRules.StolenFlag), [Axe] = Weapon(Axe, 400), [AreaBarterData.GoldPrototype] = Gold() });
        Assert.AreEqual("L4600.", Barter(session, data, [], lines: Voice(picks)).Hover("kit:1"));
    }

    [TestMethod]
    public void A_master_of_haggle_hears_the_not_for_sale_line_the_price_and_the_markup()
    {
        using var session = Session(masterHaggle: true);
        List<int> picks = [];
        var barter = Barter(session, Data(), [], lines: Voice(picks));
        var price = barter.View().WornWares.Single().Quote.Price;
        var markup = Math.Max(1, (price - 400) * 100 / 400);
        Assert.AreEqual($"L1000. L800 {price}. ({markup}%)", barter.Hover("vest"));
        Assert.AreEqual($"L800 {price}. ({markup}%)", barter.Hover("axe"));
        session.SelectRules(RuleMode.Original);
        Assert.AreEqual($"L1000.L800 {price}.({markup}%)", barter.Hover("vest"));
        var mute = Barter(session, Data(), [], lines: Voice(picks, () => false));
        Assert.AreEqual($"({markup}%)", mute.Hover("axe"), "only the window's markup is left");
        Assert.AreEqual("", mute.Hover("kit:1"));
    }

    [TestMethod]
    public void A_refused_drop_leaves_the_line_of_the_rest_and_draws_one_only_without_it()
    {
        using var session = Session();
        List<int> picks = [];
        var barter = Barter(session, Data("{1}{4020}"), [], lines: Voice(picks));
        Assert.AreEqual("L1200.", barter.Hover("kit:1"));
        Assert.AreEqual("L1200.", barter.Sell("kit:1").Text);
        Assert.AreEqual(1, picks.Count, "the text of the rest stays");
        Assert.AreEqual("L900.", barter.Buy("vest").Text);
        Assert.AreEqual(2, picks.Count, "no rest on it: quoted at the drop");
        Assert.AreEqual("L1200.", barter.Sell("kit:1").Text);
        Assert.AreEqual(3, picks.Count, "a drop ends the rest");
    }

    [TestMethod]
    public void The_bets_line_takes_the_place_of_the_quote_for_a_later_refused_drop()
    {
        using var session = Session();
        List<int> picks = [];
        var barter = Barter(session, Data(), [], lines: Voice(picks));
        Assert.AreEqual("L900.", barter.Hover("vest"));
        var bet = barter.CheckGamble("vest");
        Assert.AreNotEqual("L900.", bet.Text);
        Assert.AreEqual(bet.Text, barter.Buy("vest").Text);
        Assert.AreEqual(1, picks.Count, "no new quote");
    }

    [TestMethod]
    public void A_stack_asks_its_quantity_only_when_the_drop_goes_on_to_the_move()
    {
        using var session = Session(bolts: true);
        bool Can(AreaBarter barter, string entity, bool sell, int? gold = null)
        {
            var view = barter.View();
            if (gold is { } coins) view = view with { HeroGold = coins };
            return barter.CanTrade(view, (sell ? view.Hero : [.. view.Wares, .. view.WornWares]).Single(line => line.Entity == entity), sell);
        }
        var merchant = Barter(session, Data(), []);
        var unit = merchant.View().Wares.Single(line => line.Entity == "bolts").Quote.Price;
        Assert.IsTrue(Can(merchant, "bolts", sell: false, gold: unit), "the coins reach for one unit");
        Assert.IsFalse(Can(merchant, "bolts", sell: false, gold: unit - 1));
        Assert.IsFalse(Can(merchant, "vest", sell: false), "a refused ware");
        Assert.IsTrue(Can(merchant, "kit:1", sell: true, gold: 0));
        Assert.IsFalse(Can(Barter(session, Data("{1}{4020}"), []), "kit:1", sell: true), "a refused item of the hero");
        Assert.IsTrue(Can(Barter(session, Data(), [], follower: true), "bolts", sell: false, gold: 0), "a follower's window has no prices");
    }

    [TestMethod]
    public void A_hero_without_the_money_hears_the_class_line_and_a_follower_quotes_nothing()
    {
        using var poor = Session();
        List<int> picks = [];
        Assert.AreEqual(GameSessionFailure.None, poor.BarterSell(poor.Version, "merchant", "kit:1", 1, 0, default, AreaInventoryHost.DiagnosticInsertCheck).Failure);
        var barter = Barter(poor, Data(), [], reaction: -10, lines: Voice(picks));
        Assert.AreEqual("L800 1520.", barter.Hover("axe"));
        Assert.AreEqual("C2000.", barter.Buy("axe").Text);
        Assert.AreEqual("", Barter(poor, Data(), [], reaction: -10, lines: Voice(picks, () => false)).Buy("axe").Text);
        var follower = Barter(poor, Data(), [], follower: true, lines: Voice(picks));
        Assert.IsNull(follower.Hover("axe"));
        Assert.AreEqual("", follower.Hover(null));
    }

    [TestMethod]
    public void Without_a_line_to_read_the_window_prints_its_own_text()
    {
        using var session = Session(bolts: true);
        var silent = Barter(session, Data(), []);
        Assert.AreEqual("Sell kit:1: 55", silent.Hover("kit:1"));
        Assert.AreEqual("Buy vest (worn): no price (Worn)", silent.Hover("vest"));
        StringAssert.EndsWith(silent.Hover("bolts"), " each");
        Assert.IsNull(silent.Hover("coins"));
        var unread = new AreaBarter(session, new AreaInventoryHost([]), Data(), silent.Merchant, () => 50, _ => true, (entity, _) => entity) { Lines = new((_, _) => null, _ => null, () => true) };
        Assert.AreEqual("Sell kit:1: 55", unread.Hover("kit:1"));
    }

    // ARC-WORLD-090: a merchant whose set has no buy line and whose chest (set 1) buys the kit sword; the chest holds a magickal axe of
    // worth 400 (complexity 30, not identified) and 50 coins.
    private const int MagicAxe = 4050;

    private static AreaBarterData StockData() => AreaBarterData.Create(Mes("{1}{Smith: 1,1}{2}{End: 1,1}"), Mes("{1}{4010}"),
        new Dictionary<int, CombatFields>
        {
            [KitSword] = Weapon(KitSword, 100), [MagicAxe] = Weapon(MagicAxe, 400) is var axe ? axe with { Item = axe.Item! with { MagickTechComplexity = 30 } } : null!,
            [AreaBarterData.GoldPrototype] = Gold(),
        });

    private static GameSessionOwner StockSession()
    {
        var session = Session();
        SessionItemFacts Facts(SessionItemType type, int prototype, int complexity = 0, int? quantity = null) =>
            new(new(type, prototype, 4200, 34200), 10, complexity, 0, quantity, []);
        var seed = new SessionMapInventorySeed(
            [new("merchant", SessionHolderKind.Npc, false, true, [], ["coins"]), new("chest", SessionHolderKind.Container, false, false, [], ["magic-axe", "chest-coins"])],
            [new("coins", Facts(SessionItemType.Gold, AreaBarterData.GoldPrototype, quantity: 100), null),
             new("magic-axe", Facts(SessionItemType.Weapon, MagicAxe, complexity: 30), null),
             new("chest-coins", Facts(SessionItemType.Gold, AreaBarterData.GoldPrototype, quantity: 50), null)]);
        Assert.AreEqual(GameSessionFailure.None, session.AttachMapInventory(session.QueryActor().Map, seed).Failure);
        return session;
    }

    [TestMethod]
    public void The_substitute_limit_measures_the_speaker_from_its_live_cell()
    {
        // ARC-WORLD-2245 (0x45F650): a merchant the AI host walked away from its T0 cell is measured where it stands now.
        var data = StockData();
        var own = new AreaBarterMerchant("merchant", "Smith", 100, false, false, data.BuyList(2), false);
        var chest = new AreaSubstituteContainer("chest", 1, new(40, 40));
        var speaker = new AreaSpeaker(2, AreaAiRouteTests.Npc(0, [], 0, (20, 25), (20, 25)), 1, 40, 40);
        Func<AreaSpeaker, (long X, long Y)> at(CellCoord? host) => AreaSpeakerCells.Live(null, _ => host);

        Assert.AreEqual("chest", own.WithSubstitute(chest, speaker, at(null), data).Container, "nobody holds it: the T0 cell, 0 tiles");
        Assert.IsNull(own.WithSubstitute(chest, speaker, at(new(61, 40)), data).Container, "the AI host walked it 21 tiles away");
        Assert.AreEqual("chest", own.WithSubstitute(chest, speaker, at(new(60, 20)), data).Container, "20 tiles away (Chebyshev), not the T0 cell");
        var away = new AreaSpeaker(2, speaker.Row, 1, 100, 100);
        Assert.AreEqual("chest", own.WithSubstitute(chest, away, at(new(41, 41)), data).Container, "far at T0, the host walked it next to the chest");
        Assert.IsNull(own.WithSubstitute(chest, away, at(null), data).Container, "far at T0 and nobody holds it");
    }

    [TestMethod]
    public void A_merchant_with_a_stock_chest_trades_through_it_after_the_open()
    {
        using var session = StockSession();
        var data = StockData();
        var own = new AreaBarterMerchant("merchant", "Smith", 100, false, false, data.BuyList(2), false);
        var near = own.WithSubstitute(new("chest", 1, new(40, 40)), new(60, 20), data);
        Assert.AreEqual(("chest", InventorySourceBuyStatus.Listed), (near.Container, near.ContainerBuyList!.Status), "20 tiles away (Chebyshev)");
        Assert.IsNull(own.WithSubstitute(new("chest", 1, new(40, 40)), new(61, 40), data).Container, "21 tiles away");
        Assert.IsNull((own with { Follower = true }).WithSubstitute(new("chest", 1, new(40, 40)), new(40, 40), data).Container, "a follower has a leader");
        var barter = new AreaBarter(session, new AreaInventoryHost([]), data, near, () => 50, _ => true, (entity, _) => entity);
        // Before the open the axe is not identified: worth 300, so 300 + 90 × 100 × 300 / 10000 = 570.
        Assert.AreEqual(("magic-axe", 570), (barter.View().Wares.Single().Entity, barter.View().Wares.Single().Quote.Price));
        var opened = barter.Open();
        Assert.AreEqual((50, 1), (opened.Coins, opened.Piles));
        var view = barter.View();
        Assert.AreEqual((150, 760), (view.MerchantGold, view.Wares.Single().Quote.Price), "the chest's coins are the merchant's; the axe is identified");
        Assert.AreEqual(55, view.Hero.Single().Quote.Price, "the chest's buy list deals in the sword (BT8)");
        Assert.AreEqual(TradeRefusal.NotDealt, new AreaBarter(session, new AreaInventoryHost([]), data, own, () => 50, _ => true, (entity, _) => entity)
            .View().Hero.Single().Quote.Refusal, "without the chest the merchant buys nothing");
        Assert.IsTrue(barter.Sell("kit:1").Moved);
        Assert.AreEqual((1055, 95), (session.QueryGold(), session.QueryNpcGold("merchant")));
        CollectionAssert.AreEqual(new[] { "magic-axe", "kit:1" }, barter.View().Wares.Select(line => line.Entity).ToArray(), "the sale went into the chest");
        Assert.IsTrue(barter.Buy("magic-axe").Moved);
        Assert.AreEqual((295, 855), (session.QueryGold(), session.QueryNpcGold("merchant")));
        Assert.AreEqual(400, barter.View().Hero.Single(line => line.Entity == "magic-axe").Worth, "a bought item stays identified");
    }

    /// <summary>ARC-WORLD-2119: the substitute container is for a merchant with no leader at all (0x45F650 reads the direct leader, null), so a merchant an NPC leads gets none; the open's identify step
    /// (0x572640) reads the chain to the PC, so a merchant led through a follower is not identified though no follower barter opens.</summary>
    [TestMethod]
    public void A_merchant_led_by_an_npc_gets_no_substitute_and_one_led_through_a_follower_is_not_identified()
    {
        using var session = StockSession();
        var data = StockData();
        var own = new AreaBarterMerchant("merchant", "Smith", 100, false, false, data.BuyList(2), false);
        var chest = new AreaSubstituteContainer("chest", 1, new(40, 40));
        Assert.IsNull((own with { Led = true }).WithSubstitute(chest, new(40, 40), data).Container, "a merchant an NPC leads has a leader");
        Assert.IsNotNull(own.WithSubstitute(chest, new(40, 40), data).Container);
        using var other = StockSession();
        var identified = new AreaBarter(other, new AreaInventoryHost([]), data, own.WithSubstitute(chest, new(40, 40), data), () => 50, _ => true, (entity, _) => entity);
        identified.Open();
        Assert.AreEqual(760, identified.View().Wares.Single().Quote.Price, "a merchant with no leader: identified");
        // A led merchant never gets a container; it is attached directly here only to see the open's identify flag act on the chest's items.
        var chained = own with { Led = true, PcLeads = true, Container = "chest", ContainerBuyList = data.BuyList(1) };
        var barter = new AreaBarter(session, new AreaInventoryHost([]), data, chained, () => 50, _ => true, (entity, _) => entity);
        barter.Open();
        Assert.AreEqual(570, barter.View().Wares.Single().Quote.Price, "not identified: the chain reaches the PC");
    }

    // ARC-WORLD-4184: the open barter closes on the removal of the merchant's object, not on distance, death or combat (the substitute container's is tested by ContainerRemoved).
    [TestMethod]
    public void The_barter_closes_on_the_removal_of_its_merchant_only()
    {
        using var session = Session();
        var present = Barter(session, Data(), []);
        Assert.IsFalse(present.MerchantRemoved(1), "a merchant of the map that nothing destroyed stays");
        var gone = new AreaBarter(session, new AreaInventoryHost([]), Data(), new AreaBarterMerchant("oid:critter:9", "Smith", 100, false, false, Data().BuyList(1), false), () => 50, _ => true, (entity, _) => entity);
        Assert.IsTrue(gone.MerchantRemoved(1), "a created critter the session no longer holds is removed");
        Assert.AreEqual(GameSessionDisposition.Changed, session.ApplyChanges(session.Version, null,
            [new(new SessionMapId(1), MapChangeKey.ForEntity("merchant", AreaUseScriptHost.DestroyedProperty), 1)]).Disposition);
        Assert.IsTrue(present.MerchantRemoved(1), "a script destroyed the map NPC");
        Assert.IsFalse(Barter(session, Data(), [], follower: true).MerchantRemoved(1), "a follower's window is not tested here");
    }

    /// <summary>Opt-in (DAT_ROOT = the game folder): the installed buy lists by status, and the
    /// NPCs of every whole map that are merchants (an inventory source that buys something, their own or their substitute container's), with
    /// their price multipliers. Counts only.</summary>
    [TestMethod, TestCategory("RealData"), TestCategory("WholeInstall")]
    public void Original_buy_lists_and_the_merchants_of_the_maps()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("DAT_ROOT is required.");
        var module = Path.Combine(root, "modules", "Arcanum.dat");
        var loaded = AreaBarterData.Load(module);
        Assert.AreEqual(AreaBarterDataStatus.Ready, loaded.Status, loaded.Detail);
        var data = loaded.Data!;
        var statuses = Enumerable.Range(1, data.Sources.Count).GroupBy(set => data.BuyList(set).Status).ToDictionary(g => g.Key, g => g.Count());
        Console.WriteLine($"data: {loaded.Detail}; buy lists: {string.Join(", ", statuses.OrderBy(p => p.Key).Select(p => $"{p.Key} {p.Value}"))}");
        // First observation 2026-10-28 (the loot lines of 1..123 parse; 35 sets have a buy line that buys something).
        Assert.AreEqual((2, 33, 0), (statuses.GetValueOrDefault(InventorySourceBuyStatus.Everything), statuses.GetValueOrDefault(InventorySourceBuyStatus.Listed),
            statuses.GetValueOrDefault(InventorySourceBuyStatus.Emptied)), "the census changed: update the barter contract");
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        // A merchant buys through its own source or, failing that, its substitute container's (0x464200); its wares are the container's
        // list when it has one within reach (ARC-WORLD-090: no leader, 20 tiles, 0x45F650).
        int npcs = 0, own = 0, throughContainer = 0, speakersOwn = 0, speakersContainer = 0, inReach = 0, stock = 0, stockCoins = 0, stockPiles = 0, ammoStacks = 0;
        var multipliers = new SortedDictionary<int, int>();
        var perMap = new List<(string Map, int Count)>();
        var detachedPerMap = new List<(string Map, int Count)>();
        foreach (var map in WorldCatalog.Open(stack).Maps.Where(m => m.Name != "arcanum1-024-fixed"))
        {
            Arcanum.Data.Area.AreaSnapshot snapshot;
            try
            {
                snapshot = InteriorLoads.Load(root, map.Name)!.Snapshot;
            }
            catch (Exception error) when (error is InvalidOperationException or Arcanum.Data.Area.AreaException) { continue; }
            if (Arcanum.Data.Inventory.AreaInventoryReader.Read(snapshot).Inventory is not { } inventory) continue;
            if (inventory.Detached.Count > 0) detachedPerMap.Add((map.Name, inventory.Detached.Count));
            var speakers = AreaConversationHost.FindSpeakers(snapshot).Select(s => s.Row.Key).ToHashSet();
            bool Buys(int set) => data.BuyList(set).Status is InventorySourceBuyStatus.Listed or InventorySourceBuyStatus.Everything;
            var count = 0;
            foreach (var npc in inventory.Holders.Where(h => h.Type == Arcanum.Data.Inventory.AreaInventoryHolderType.Npc))
            {
                npcs++;
                var container = npc.SubstituteInventory?.SourceIndex is { } index && inventory.TryGetHolder(index, out var found) ? found : null;
                var speaker = speakers.Contains(npc.Key);
                if (Buys(npc.InventorySource)) { own++; if (speaker) speakersOwn++; }
                else if (container is not null && Buys(container.InventorySource)) { throughContainer++; if (speaker) speakersContainer++; }
                else continue;
                if (container is { WorldX: { } cx, WorldY: { } cy } && npc is { Leader: null, WorldX: { } nx, WorldY: { } ny } &&
                    Math.Max(Math.Abs(cx - nx), Math.Abs(cy - ny)) <= AreaBarterMerchant.SubstituteRange)
                {
                    inReach++;
                    var items = inventory.ListOf(container.SourceIndex);
                    stock += items.Count;
                    stockPiles += items.Count(item => item.Type == Arcanum.Data.Inventory.AreaItemType.Gold);
                    stockCoins += items.Where(item => item.Type == Arcanum.Data.Inventory.AreaItemType.Gold).Sum(item => item.Quantity ?? 0);
                    // ARC-UI-3343: the stacks the barter's quantity window is for (ammunition of more than one unit in a merchant's wares).
                    ammoStacks += items.Count(item => item.Type == Arcanum.Data.Inventory.AreaItemType.Ammo && item.Quantity > 1);
                }
                count++;
                if (CombatFieldReader.Read(snapshot.Objects.Single(o => o.Key == npc.Key)).Fields?.Npc is { } fields)
                    multipliers[fields.RetailPriceMultiplier] = multipliers.GetValueOrDefault(fields.RetailPriceMultiplier) + 1;
            }
            if (count > 0) perMap.Add((map.Name, count));
        }
        var merchants = own + throughContainer;
        Console.WriteLine($"NPCs {npcs}; merchants {merchants} on {perMap.Count} maps: own buy list {own} ({speakersOwn} dialog speakers), through the substitute container {throughContainer} ({speakersContainer} speakers)");
        Console.WriteLine($"ammunition stacks of more than one unit in the containers in reach: {ammoStacks}");
        Console.WriteLine($"multipliers: {string.Join(", ", multipliers.Select(p => $"{p.Key}×{p.Value}"))}");
        Console.WriteLine($"containers in reach {inReach}: {stock} items, {stockPiles} gold piles of {stockCoins} coins");
        Console.WriteLine("held but unlisted (detached) items per map: " + string.Join(", ", detachedPerMap.Select(p => $"{p.Map} {p.Count}")));
        Console.WriteLine("most: " + string.Join(", ", perMap.OrderByDescending(p => p.Count).Take(8).Select(p => $"{p.Map} {p.Count}")));
        // First observation 2026-10-28: no merchant buys through its own source; four (wheel clan 3, shopmap 1) through their containers.
        // Since ARC-DEV-085 (MIG6b, #614) a held item that no holder lists no longer refuses a map's inventory view (it is detached), so the
        // maps that this census skipped for that refusal read: qintarra (one detached item) adds four merchants through their containers (eight in all); its
        // four containers hold 109 items and 4,796 coins. Re-observed 2026-11-07 (ARC-DEV-166).
        Assert.AreEqual((0, 8), (own, throughContainer), "the census changed: update the barter contract");
        // ARC-WORLD-090, first observation 2026-10-28: all four containers lay in reach of a merchant without a leader; since #614 all eight do
        // (the four of qintarra with 109 items, 4 gold piles of 4,796 coins).
        Assert.AreEqual((8, 222, 8, 9881), (inReach, stock, stockPiles, stockCoins), "the census changed: update the barter contract");
        // ARC-UI-3343: the installed merchants' wares hold ammunition stacks, so the quantity window of a purchase is reached (observation, see the ledger QW1 row).
        Assert.IsTrue(ammoStacks > 0, "no merchant stocks an ammunition stack: the barter's quantity window would be unreached on the installed data");
    }
}
