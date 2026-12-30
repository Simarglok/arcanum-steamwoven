using System.Text;
using Arcanum.Data.Characters;
using Arcanum.Data.Combat;
using Arcanum.Data.Messages;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Reaction;
using Arcanum.Simulation.Skills;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

// ARC-UI-1740 (FR-ITEM-019, ledger BT6, BW3, SK5): the barter window's bet over a session (invented prototypes, prices and entities). The hero has intelligence
// 20 and as many Gambling points as asked (level 4 each, to 20), so a level 20 hero against a merchant of level 0 has the capped effectiveness 95.
[TestClass]
public sealed class AreaBarterGambleTests
{
    private const int KitSword = 4030, Axe = 4040, Bolts = 7059;

    private static CombatFields Weapon(int prototype, int worth, uint flags = 0) =>
        new(CombatFieldOrigin.Prototype, new CombatObjectFields((int)SessionItemType.Weapon, prototype, 0, 0, 0, 0, 0, 40, 0, 0, 4, [0, 0, 0, 0, 0], 0),
            new CombatItemFields(flags, 10, worth, 0, 0, 0, 0, [], 0, 0, 0, 0), null, null, null, null, null, null);

    private static CombatFields Gold() =>
        new(CombatFieldOrigin.Prototype, new CombatObjectFields((int)SessionItemType.Gold, AreaBarterData.GoldPrototype, 0, 0, 3200, 33200, 0, 1, 0, 0, 4, [0, 0, 0, 0, 0], 0),
            new CombatItemFields(0, 0, 1, 0, 0, 0, 0, [], 0, 0, 0, 0), null, null, null, null, null, null);

    private static CombatFields Bolt() =>
        new(CombatFieldOrigin.Prototype, new CombatObjectFields((int)SessionItemType.Ammo, Bolts, 0, 0, 0, 0, 0, 1, 0, 0, 4, [0, 0, 0, 0, 0], 0),
            new CombatItemFields(0, 1, 10, 0, 0, 0, 0, [], 0, 0, 0, 0), null, null, null, null, null, null);

    private static MesFile Mes(string text) => MesFile.Parse(Encoding.ASCII.GetBytes(text)).File!;

    private static AreaBarterData Data() => AreaBarterData.Create(Mes("{1}{Smith: 1,1}{2}{End: 1,1}"), Mes("{1}{4010 4020}"),
        new Dictionary<int, CombatFields> { [KitSword] = Weapon(KitSword, 100), [Axe] = Weapon(Axe, 400), [AreaBarterData.GoldPrototype] = Gold(), [Bolts] = Bolt() });

    private static GameSessionOwner Session(int points, int gold = 1000, ulong seed = 0, SkillTraining training = SkillTraining.None, bool masterHaggle = false, bool bolts = false)
    {
        int[] basic = new int[12];
        basic[(int)Skill.Gambling] = points | (int)training << 6;
        if (masterHaggle) basic[(int)Skill.Haggle] = 20 | (int)SkillTraining.Master << 6;
        var hero = new SessionHeroDefinition(16089, CharacterRace.HalfElf, CharacterGender.Male, [20, 20, 20, 20, 20, 20, 20, 20, 0, 0], 1, 5, 0,
            null, null, gold, [new SessionHeroKitItem(new(SessionItemType.Weapon, KitSword, 4100, 34100))],
            Advancement: SessionHeroAdvancement.None with { BasicSkills = [.. basic] });
        var load = new AreaHeroLoad(AreaHeroStatus.Ready, AreaStartingHero.Find("half-elf-male")!, hero, 2352, 0, null, "synthetic");
        var session = AreaTransitionCoordinator.CreateSession(ConversationSessionFixture.Clock, Guid.NewGuid(), Guid.NewGuid(),
            AreaGridSession.Cell(AreaGridSession.Spawn), 1, load, randomSeed: seed).Owner!;
        SessionItemFacts Facts(SessionItemType type, int prototype, int location = 0, int? quantity = null) =>
            new(new(type, prototype, 4200, 34200), 10, 0, location, quantity, []) { };
        var seedInventory = new SessionMapInventorySeed(
            [new("merchant", SessionHolderKind.Npc, false, false, [], bolts ? ["axe", "vest", "coins", "bolts"] : ["axe", "vest", "coins"])],
            [new("axe", Facts(SessionItemType.Weapon, Axe), null), new("vest", Facts(SessionItemType.Weapon, Axe, location: 1006), null),
             new("coins", Facts(SessionItemType.Gold, AreaBarterData.GoldPrototype, quantity: 100), null),
             .. bolts ? new SessionSeedItem[] { new("bolts", Facts(SessionItemType.Ammo, Bolts, quantity: 20) with { AmmoType = 1 }, null) } : []]);
        Assert.AreEqual(GameSessionFailure.None, session.AttachMapInventory(session.QueryActor().Map, seedInventory).Failure);
        return session;
    }

    // Lines: category N says "lineN", and a line that carries a price says "lineN %d".
    private static string? Line(int category) => category is 4 or 8 or 1 ? $"line{category} %d" : $"line{category}";

    private static SessionSkill MerchantSkill(int points, int level) => new(Skill.Gambling, points, points, level, SkillTraining.None);

    private static AreaBarter Barter(GameSessionOwner session, List<int> changes, SessionSkill? merchant, bool lines = true, int reaction = 50, bool follower = false) =>
        new(session, new AreaInventoryHost([]), Data(), new AreaBarterMerchant("merchant", "Smith", 100, false, false, Data().BuyList(1), follower),
            () => reaction, change => { changes.Add(change); return true; }, (entity, _) => entity, () => merchant, lines ? Line : null);

    [TestMethod]
    public void The_gate_refuses_with_the_merchants_line_of_the_category()
    {
        using var rich = Session(5);
        var barter = Barter(rich, [], MerchantSkill(3, 0));
        barter.Open();
        var hers = barter.CheckGamble("kit:1");
        Assert.AreEqual((GambleRefusal.HeroSide, "line2"), (hers.Gate.Refusal, hers.Text), "the hero's own item");
        Assert.AreEqual(GambleRefusal.NoGambler, Barter(rich, [], MerchantSkill(0, 0)).CheckGamble("axe").Gate.Refusal);
        Assert.AreEqual("line9", Barter(rich, [], null).CheckGamble("axe").Text, "no sheet: no points");
        using var untrained = Session(0);
        var valuable = Barter(untrained, [], MerchantSkill(3, 0)).CheckGamble("axe");
        Assert.AreEqual((GambleRefusal.TooValuable, "line3"), (valuable.Gate.Refusal, valuable.Text), "level 0: the limit is 0, the axe quotes 720 for this haggle (intelligence 20: 20)");
        using var poor = Session(5, gold: 700);
        var short1 = Barter(poor, [], MerchantSkill(3, 0)).CheckGamble("axe");
        Assert.AreEqual((GambleRefusal.TooPoor, "line4 720"), (short1.Gate.Refusal, short1.Text), "the price goes into the line");
        Assert.AreEqual(720, short1.Price);
    }

    [TestMethod]
    public void The_chance_of_a_stake_is_told_by_the_rules_and_a_window_knows_what_was_dealt()
    {
        using var session = Session(5);
        var barter = Barter(session, [], MerchantSkill(3, 4));
        barter.Open();
        var (version, roll) = (session.Version, session.QueryGamblingRoll());
        Assert.AreEqual(session.Chances.Stake(4), barter.StakeChance());
        Assert.IsNotNull(barter.StakeChance());
        Assert.AreEqual((version, roll), (session.Version, session.QueryGamblingRoll()), "asked, not thrown");
        session.SelectRules(RuleMode.Original);
        Assert.IsNull(barter.StakeChance(), "the Original rules tell none");

        var text = new AreaBarterText();
        text.Take(barter.Buy("vest"));
        Assert.AreEqual((false, false), (text.Trade!.Moved, text.Dealt), "a refused trade is none");
        var bet = barter.Gamble("axe");
        text.Take(bet);
        Assert.AreEqual((true, true), (ReferenceEquals(bet, text.Bet), text.Dealt));
    }

    [TestMethod]
    public void An_allowed_gate_says_the_confirm_line_with_the_price_and_the_window_prints_its_own_text_without_lines()
    {
        using var session = Session(5);
        var check = Barter(session, [], MerchantSkill(3, 0)).CheckGamble("axe");
        Assert.AreEqual((true, 720, "line8 720"), (check.Allowed, check.Price, check.Text));
        var own = Barter(session, [], MerchantSkill(3, 0), lines: false).CheckGamble("axe");
        Assert.AreEqual("Stake it? A loss costs 720 coins.", own.Text, "the fallback text carries the price too");
    }

    [TestMethod]
    public void A_bet_wins_for_nothing_and_the_merchant_loses_reaction_or_loses_and_the_hero_pays_without_the_item()
    {
        // A seed whose first roll is at most 90 wins against the capped 95; one of 96 or more loses.
        var (won, lost) = (false, false);
        for (ulong seed = 0; seed < 600 && !(won && lost); seed++)
        {
            using var session = Session(5, seed: seed);
            var changes = new List<int>();
            var barter = Barter(session, changes, MerchantSkill(3, 0));
            barter.Open();
            var roll = session.QueryGamblingRoll()!.Value;
            if (roll is > 90 and < 96 || roll <= 90 && won || roll >= 96 && lost) continue;
            var worth = barter.View().Wares.Single().Worth;
            var result = barter.Gamble("axe");
            Assert.IsTrue(result.Settled, result.Text);
            Assert.AreEqual(roll, result.Bet!.Check!.Check.Roll, "the saved roll decides");
            if (roll <= 90)
            {
                won = true;
                Assert.IsTrue(session.QueryPcInventory().Any(item => item.Entity == "axe"));
                Assert.AreEqual((true, 0, 1000, 100, "line0"), (result.Won, result.Paid, session.QueryGold(), session.QueryNpcGold("merchant"), result.Text));
                var expected = GamblingRules.WonReaction(worth, 1, ReactionRules.Category(50));
                Assert.AreEqual((expected, expected < 0), (result.ReactionChange, true));
                CollectionAssert.AreEqual(new[] { expected }, changes);
            }
            else
            {
                lost = true;
                Assert.AreEqual((false, 720, 280, 820, "line1 720"), (result.Won, result.Paid, session.QueryGold(), session.QueryNpcGold("merchant"), result.Text));
                // ARC-UI-2215 (0x578EA0 skips the move block under flag 0x10): the loss pays and the axe stays with the merchant.
                Assert.IsFalse(session.QueryPcInventory().Any(item => item.Entity == "axe"), "a lost bet takes no item");
                CollectionAssert.AreEqual(new[] { "axe" }, barter.View().Wares.Select(ware => ware.Entity).ToArray(), "the axe is still the merchant's ware");
                CollectionAssert.Contains(session.QueryHolderItems("merchant")!.Select(item => item.Entity).ToArray(), "axe");
                CollectionAssert.AreEqual(Array.Empty<int>(), changes, "a neutral merchant's reaction does not move on a paid loss");
            }
            Assert.AreEqual(result.Bet.Check.NextGamblingRoll, session.QueryGamblingRoll(), "a new roll was thrown for the next bet");
        }
        Assert.IsTrue(won && lost, "both outcomes were seen");
    }

    // ARC-UI-1808 (0x578330, 0x579840, 0x579B60 → 0x461F80, 0x578EA0; ledger BT6, GB1, GB3): the follower window's price 0 lives in the hover quote alone, so the bet gate and a
    // lost bet price a follower's item with the ordinary buy quote, and a won bet takes the item's worth from the follower's reaction as it does from a merchant's.
    [TestMethod]
    public void A_follower_window_prices_the_bet_at_the_real_buy_quote_while_its_wares_quote_nothing()
    {
        using var session = Session(5);
        var barter = Barter(session, [], MerchantSkill(3, 0), follower: true);
        barter.Open();
        Assert.AreEqual(0, barter.View().Wares.Single().Quote.Price, "the follower window shows no price");
        var check = barter.CheckGamble("axe");
        Assert.AreEqual((true, 720, "line8 720"), (check.Allowed, check.Price, check.Text), "the same price as a merchant's");
        using var poor = Session(5, gold: 700);
        var short1 = Barter(poor, [], MerchantSkill(3, 0), follower: true).CheckGamble("axe");
        Assert.AreEqual((GambleRefusal.TooPoor, "line4 720"), (short1.Gate.Refusal, short1.Text), "the coin test reads the real price");
        using var untrained = Session(0);
        Assert.AreEqual(GambleRefusal.TooValuable, Barter(untrained, [], MerchantSkill(3, 0), follower: true).CheckGamble("axe").Gate.Refusal, "so does the limit");
    }

    // The reaction change is checked at the window's delegate (the session's 0x4C0DE0 rules, with the charisma 20 exemption, are the reaction tests').
    [TestMethod]
    public void A_follower_bet_wins_for_nothing_and_asks_the_reaction_change_or_loses_and_the_hero_pays_the_real_price()
    {
        var (won, lost) = (false, false);
        for (ulong seed = 0; seed < 600 && !(won && lost); seed++)
        {
            using var session = Session(5, seed: seed);
            var changes = new List<int>();
            var barter = Barter(session, changes, MerchantSkill(3, 0), follower: true);
            barter.Open();
            var roll = session.QueryGamblingRoll()!.Value;
            if (roll is > 90 and < 96 || roll <= 90 && won || roll >= 96 && lost) continue;
            var worth = barter.View().Wares.Single().Worth;
            var result = barter.Gamble("axe");
            Assert.IsTrue(result.Settled, result.Text);
            if (roll <= 90)
            {
                won = true;
                Assert.IsTrue(session.QueryPcInventory().Any(item => item.Entity == "axe"));
                Assert.AreEqual((true, 0, 1000, 100, "line0"), (result.Won, result.Paid, session.QueryGold(), session.QueryNpcGold("merchant"), result.Text));
                var expected = GamblingRules.WonReaction(worth, 1, ReactionRules.Category(50));
                Assert.AreEqual((expected, expected < 0), (result.ReactionChange, true));
                CollectionAssert.AreEqual(new[] { expected }, changes, "the follower's reaction pays the item's worth");
            }
            else
            {
                lost = true;
                Assert.AreEqual((false, 720, 280, 820, "line1 720"), (result.Won, result.Paid, session.QueryGold(), session.QueryNpcGold("merchant"), result.Text), "a lost bet charges the real quote");
                Assert.IsFalse(session.QueryPcInventory().Any(item => item.Entity == "axe"), "and takes no item (ARC-UI-2215)");
                CollectionAssert.AreEqual(Array.Empty<int>(), changes);
            }
        }
        Assert.IsTrue(won && lost, "both outcomes were seen");
    }

    // ARC-UI-2139 (0x579840, 0x579B60, 0x461CA0; ledger BW3, GB1): a worn item of the merchant lifted from its doll is the merchant's item, still worn (location 1000..1008), and its buy
    // quote is 0 below Master haggle (0x462230), so the gate passes the price tests and asks the worn tier (Expert gambling) alone.
    [TestMethod]
    public void A_worn_merchant_item_meets_the_worn_tier_of_the_gate_and_costs_nothing_below_master_haggle()
    {
        using var novice = Session(5);
        var barter = Barter(novice, [], MerchantSkill(3, 0));
        var refused = barter.CheckGamble("vest");
        Assert.AreEqual((GambleRefusal.NeedsExpert, 0, "line5"), (refused.Gate.Refusal, refused.Price, refused.Text));
        var silent = barter.Gamble("vest");
        Assert.AreEqual((GambleRefusal.NeedsExpert, (SessionGambleResult?)null, ""), (silent.Gate.Refusal, silent.Bet, silent.Text));
        Assert.AreEqual("vest", barter.View().WornWares.Single().Entity, "it stays on the slot");

        using var expert = Session(5, training: SkillTraining.Expert);
        var allowed = Barter(expert, [], MerchantSkill(3, 0)).CheckGamble("vest");
        Assert.AreEqual((true, true, 0, "line7 line8 0"), (allowed.Allowed, allowed.Gate.Warned, allowed.Price, allowed.Text));
        Assert.AreEqual(720, Barter(expert, [], MerchantSkill(3, 0)).CheckGamble("axe").Price, "an unworn ware keeps its price");
    }

    [TestMethod]
    public void A_master_of_haggle_stakes_a_worn_merchant_item_at_its_buy_price()
    {
        using var session = Session(5, training: SkillTraining.Expert, masterHaggle: true);
        var barter = Barter(session, [], MerchantSkill(3, 0));
        var vest = barter.View().WornWares.Single();
        Assert.IsTrue(vest.Quote.Price > 0);
        var check = barter.CheckGamble("vest");
        Assert.AreEqual((true, vest.Quote.Price, $"line7 line8 {vest.Quote.Price}"), (check.Allowed, check.Price, check.Text));
    }

    [TestMethod]
    public void A_won_bet_on_a_worn_merchant_item_takes_it_off_the_slot_and_a_lost_one_leaves_it()
    {
        var (won, lost) = (false, false);
        for (ulong seed = 0; seed < 600 && !(won && lost); seed++)
        {
            using var session = Session(5, seed: seed, training: SkillTraining.Expert);
            var changes = new List<int>();
            var barter = Barter(session, changes, MerchantSkill(3, 0));
            barter.Open();
            var roll = session.QueryGamblingRoll()!.Value;
            if (roll is > 90 and < 96 || roll <= 90 && won || roll >= 96 && lost) continue;
            var worth = barter.View().WornWares.Single().Worth;
            var result = barter.Gamble("vest");
            Assert.IsTrue(result.Settled, result.Text);
            Assert.AreEqual(roll, result.Bet!.Check!.Check.Roll, "the saved roll decides");
            Assert.AreEqual((1000, 100, 0), (session.QueryGold(), session.QueryNpcGold("merchant"), result.Paid), "no coin moves: the quote is 0");
            if (roll <= 90)
            {
                won = true;
                Assert.IsTrue(session.QueryPcInventory().Any(item => item.Entity == "vest"), "it went to the hero's pack");
                Assert.AreEqual(0, barter.View().WornWares.Count, "it left the merchant's slot");
                var expected = GamblingRules.WonReaction(worth, 1, ReactionRules.Category(50));
                Assert.AreEqual((true, "line0", expected), (result.Won, result.Text, result.ReactionChange), "the reaction takes the base worth, not the quote");
                CollectionAssert.AreEqual(new[] { expected }, changes);
            }
            else
            {
                lost = true;
                Assert.AreEqual((false, "line1 0"), (result.Won, result.Text));
                Assert.IsFalse(session.QueryPcInventory().Any(item => item.Entity == "vest"), "a lost bet takes no item (ARC-UI-2215)");
                Assert.AreEqual(1, barter.View().WornWares.Count, "the vest stays on the merchant's slot");
                CollectionAssert.AreEqual(Array.Empty<int>(), changes);
            }
        }
        Assert.IsTrue(won && lost, "both outcomes were seen");
    }

    [TestMethod]
    public void A_lost_bet_on_a_worn_item_costs_a_master_of_haggle_its_buy_price_and_leaves_it_worn()
    {
        for (ulong seed = 0; seed < 600; seed++)
        {
            using var session = Session(5, seed: seed, training: SkillTraining.Expert, masterHaggle: true);
            var barter = Barter(session, [], MerchantSkill(3, 0));
            barter.Open();
            if (session.QueryGamblingRoll()!.Value < 96) continue;
            var price = barter.View().WornWares.Single().Quote.Price;
            Assert.IsTrue(price > 0);
            var result = barter.Gamble("vest");
            Assert.IsTrue(result.Settled, result.Text);
            Assert.AreEqual((false, price, 1000 - price, 100 + price, $"line1 {price}"), (result.Won, result.Paid, session.QueryGold(), session.QueryNpcGold("merchant"), result.Text));
            Assert.IsFalse(session.QueryPcInventory().Any(item => item.Entity == "vest"), "the loss takes no item (ARC-UI-2215)");
            Assert.AreEqual(1, barter.View().WornWares.Count);
            Assert.IsTrue(session.QueryHolderItems("merchant")!.Any(item => item.Entity == "vest" && item.Facts.Worn), "the merchant's list still shows the vest worn");
            return;
        }
        Assert.Fail("no losing seed found");
    }

    // A roll of at most 90 wins, one of 96 or more loses. The hero has no room for the won item.
    [TestMethod]
    public void A_refused_stake_leaves_the_line()
    {
        for (ulong seed = 0; seed < 600; seed++)
        {
            using var session = Session(5, gold: 1000, seed: seed);
            var barter = new AreaBarter(session, new AreaInventoryHost([], _ => SessionInsertVerdict.NoRoom), Data(), new AreaBarterMerchant("merchant", "Smith", 100, false, false, Data().BuyList(1), false), () => 50, _ => true, (entity, _) => entity,
                () => MerchantSkill(3, 0), Line);
            barter.Open();
            if (session.QueryGamblingRoll() is > 90) continue;
            var check = barter.CheckGamble("axe");
            Assert.IsTrue(check.Allowed, check.Text);
            var text = new AreaBarterText();
            text.Say(check.Text);
            var result = barter.Gamble("axe");
            text.Take(result);
            Assert.IsFalse(result.Settled);
            Assert.AreEqual(check.Text, text.Quote, "the project's text of a refused stake is not the merchant's");
            StringAssert.StartsWith(text.Message, "refused:");
            CollectionAssert.AreEqual(new[] { 102 }, session.TakeItemRefusalReceipts().Select(receipt => receipt.Message).ToArray());
            return;
        }
        Assert.Fail("no seed wins");
    }

    // 0x578FAE (ledger R6496-1): the coins must reach price x count for a win as for a loss; equal coins do.
    [TestMethod]
    public void A_stack_the_hero_cannot_pay_is_refused_whether_the_roll_wins_or_loses()
    {
        int price;
        using (var asked = Session(5, bolts: true)) price = Barter(asked, [], MerchantSkill(3, 0)).CheckGamble("bolts").Price;
        var (won, lost) = (false, false);
        for (ulong seed = 0; seed < 600 && !(won && lost); seed++)
        {
            using var session = Session(5, gold: price * 20 - 1, seed: seed, bolts: true);
            var changes = new List<int>();
            var barter = Barter(session, changes, MerchantSkill(3, 0));
            barter.Open();
            var roll = session.QueryGamblingRoll()!.Value;
            if (roll is > 90 and < 96 || roll <= 90 && won || roll >= 96 && lost) continue;
            Assert.IsTrue(barter.CheckGamble("bolts").Allowed, "one unit is within the coins");
            var before = (session.Version, session.QueryGamblingRoll(), session.QueryRandom().Draws, session.QueryGold());
            var result = barter.Gamble("bolts");
            Assert.AreEqual((false, 0, 0, $"line4 {price * 20}"), (result.Settled, result.Paid, changes.Count, result.Line), $"roll {roll}");
            Assert.AreEqual(before, (session.Version, session.QueryGamblingRoll(), session.QueryRandom().Draws, session.QueryGold()));
            Assert.AreEqual(0, session.TakeItemRefusalReceipts().Count);

            using var able = Session(5, gold: price * 20, seed: seed, bolts: true);
            var covered = Barter(able, [], MerchantSkill(3, 0));
            covered.Open();
            var settled = covered.Gamble("bolts");
            Assert.AreEqual((true, roll <= 90, roll <= 90 ? price * 20 : 0), (settled.Settled, settled.Won, able.QueryGold()), "just enough coins");
            if (roll <= 90) won = true; else lost = true;
        }
        Assert.IsTrue(won && lost);
    }

    private static GameSessionOwner BoltGambler(bool original, bool wins, int gold = 1000)
    {
        for (ulong seed = 0; seed < 600; seed++)
        {
            var session = Session(5, gold: gold, seed: seed, bolts: true);
            if (original) session.SelectRules(RuleMode.Original);
            Barter(session, [], MerchantSkill(3, 0)).Open();
            if (wins ? session.QueryGamblingRoll() is <= 90 : session.QueryGamblingRoll() is >= 96) return session;
            session.Dispose();
        }
        throw new AssertFailedException("no seed throws the wanted roll");
    }

    private static int Units(GameSessionOwner session, string item) => session.QueryAmmo(item)?.Units ?? 0;

    // 0x578AEA to 0x578B69 (ledger R6496-1): the chosen count moves on a win, and a loss pays the unit price for it.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void A_bet_on_a_stack_asks_and_stakes_the_chosen_units(bool original)
    {
        using var winner = BoltGambler(original, wins: true);
        var changes = new List<int>();
        var barter = Barter(winner, changes, MerchantSkill(3, 0));
        var price = barter.CheckGamble("bolts").Price;
        var stake = barter.AskStake("bolts");
        Assert.AreEqual((20, "bolts", original), (stake!.Line.Count, stake.Line.Entity, stake.Thrown is not null));
        var won = barter.Gamble("bolts", 3, stake.Thrown);
        Assert.AreEqual((true, true, 0, 1000, "line0"), (won.Settled, won.Won, won.Paid, winner.QueryGold(), won.Text));
        Assert.AreEqual((17, 3), (Units(winner, "bolts"), winner.QueryHeroAmmo().Sum(stack => winner.QueryAmmo(stack.Entity)!.Value.Units)));
        CollectionAssert.AreEqual(new[] { GamblingRules.WonReaction(stake.Line.Worth, 3, ReactionRules.Category(50)) }, changes, "the merchant minds the units it lost");

        using var loser = BoltGambler(original, wins: false);
        var losing = Barter(loser, [], MerchantSkill(3, 0));
        var asked = losing.AskStake("bolts")!;
        var lost = losing.Gamble("bolts", 3, asked.Thrown);
        Assert.AreEqual((true, false, 3 * price, 1000 - 3 * price, $"line1 {3 * price}"), (lost.Settled, lost.Won, lost.Paid, loser.QueryGold(), lost.Text));
        Assert.AreEqual(20, Units(loser, "bolts"), "a loss moves none");
        Assert.IsNull(losing.Gamble("bolts", 21).Bet, "more than the stack is no bet");
        Assert.IsNull(losing.Gamble("bolts", 0).Bet);
    }

    [TestMethod]
    public void A_single_item_a_refused_ware_and_a_stack_of_one_are_not_asked()
    {
        using var session = BoltGambler(original: true, wins: true);
        var barter = Barter(session, [], MerchantSkill(3, 0));
        var before = (session.Version, session.QueryGamblingRoll());
        Assert.IsNull(barter.AskStake("axe"));
        Assert.IsNull(barter.AskStake("vest"), "the gate refuses the worn vest");
        Assert.IsNull(barter.AskStake("kit:1"));
        Assert.IsNull(Barter(session, [], null).AskStake("bolts"), "no gambler");
        Assert.AreEqual(before, (session.Version, session.QueryGamblingRoll()), "nothing is thrown for a bet that is not asked");
        Assert.IsTrue(barter.Buy("bolts", 19).Moved);
        Assert.IsNull(barter.AskStake("bolts"), "one unit is staked at once");
    }

    // 0x578FAE: the coins are asked for the chosen units, so a hero who cannot pay the stack stakes a part of it; equal coins do.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void The_coins_cover_the_chosen_units_not_the_stack(bool original)
    {
        int price;
        using (var asked = Session(5, bolts: true)) price = Barter(asked, [], MerchantSkill(3, 0)).CheckGamble("bolts").Price;
        foreach (var wins in new[] { true, false })
        {
            using var session = BoltGambler(original, wins, gold: 4 * price);
            var barter = Barter(session, [], MerchantSkill(3, 0));
            var (roll, stake) = (session.QueryGamblingRoll(), barter.AskStake("bolts")!);
            var refused = barter.Gamble("bolts", 5, stake.Thrown);
            Assert.AreEqual((false, $"line4 {5 * price}", 4 * price, 20), (refused.Settled, refused.Line, session.QueryGold(), Units(session, "bolts")));
            Assert.AreEqual(original, session.QueryGamblingRoll() != roll || stake.Thrown is not null, "Original has used the roll up, Steamwoven keeps it");
            if (original) continue;
            var settled = barter.Gamble("bolts", 4, barter.AskStake("bolts")!.Thrown);
            Assert.AreEqual((true, wins, wins ? 4 * price : 0), (settled.Settled, settled.Won, session.QueryGold()));
            Assert.AreEqual(roll, settled.Bet!.Check!.Check.Roll, "the roll kept through the refusal decides");
        }
    }

    // Cancel and 0 end the question without a bet: nothing is called after AskStake.
    [TestMethod]
    public void An_unsettled_bet_uses_up_the_roll_and_the_fate_point_in_Original_alone()
    {
        foreach (var original in new[] { false, true })
        {
            using var session = BoltGambler(original, wins: false);
            Assert.AreEqual(GameSessionDisposition.Changed, session.GrantHeroFatePoint(session.Version).Disposition);
            Assert.AreEqual(GameSessionDisposition.Changed, session.ArmHeroFate(session.Version, FateKind.Gambling).Disposition);
            var barter = Barter(session, [], MerchantSkill(3, 0));
            var before = (session.Version, session.QueryRandom().Draws, session.QueryGold());
            var stake = barter.AskStake("bolts")!;
            Assert.AreEqual(!original, session.HeroFateArmed(FateKind.Gambling));
            Assert.AreEqual((original ? 2 : 0, original ? 1 : 0), ((int)(session.QueryRandom().Draws - before.Item2), (int)(session.Version.Revision - before.Item1.Revision)));
            Assert.AreEqual((before.Item3, 20), (session.QueryGold(), Units(session, "bolts")));
            if (original) Assert.AreEqual((stake.Thrown!.Check!.NextGamblingRoll, true, true), (session.QueryGamblingRoll(), stake.Thrown.FateUsed, stake.Thrown.Check.Success));
            else Assert.IsNull(stake.Thrown);
        }
    }

    // A won item without room: the original has thrown by then too.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void A_won_stake_without_room_uses_up_the_roll_in_Original_alone(bool original)
    {
        using var session = BoltGambler(original, wins: true);
        var barter = new AreaBarter(session, new AreaInventoryHost([], _ => SessionInsertVerdict.NoRoom), Data(), new AreaBarterMerchant("merchant", "Smith", 100, false, false, Data().BuyList(1), false), () => 50, _ => true, (entity, _) => entity,
            () => MerchantSkill(3, 0), Line);
        var (draws, revision) = (session.QueryRandom().Draws, session.Version.Revision);
        var result = barter.Gamble("axe");
        Assert.AreEqual((false, true), (result.Settled, result.Won));
        Assert.AreEqual((original ? 2 : 0, original ? 1 : 0), ((int)(session.QueryRandom().Draws - draws), (int)(session.Version.Revision - revision)));
    }

    // 0x461F80, 0x579840 (ledger R6545-1): the coins' price is 0, so the gate passes them even for a hero whose limit is 0; the count asked moves on a win, and a loss costs nothing.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void The_merchants_coins_are_a_free_bet_in_Original(bool follower)
    {
        using var untrained = Session(0, gold: 0);
        untrained.SelectRules(RuleMode.Original);
        Assert.IsTrue(Barter(untrained, [], MerchantSkill(3, 0), follower: follower).CheckGamble("coins").Allowed, "a price of 0 passes the limit and the coins test");
        Assert.AreEqual(GambleRefusal.NoGambler, Barter(untrained, [], null, follower: follower).CheckGamble("coins").Gate.Refusal);
        Assert.AreEqual(GambleRefusal.HeroSide, Barter(untrained, [], MerchantSkill(3, 0)).CheckGamble(SessionHeroGrid.GoldEntity).Gate.Refusal, "the hero's own coins");

        using var winner = BoltGambler(original: true, wins: true);
        var changes = new List<int>();
        var barter = Barter(winner, changes, MerchantSkill(3, 0), follower: follower);
        var check = barter.CheckGamble("coins");
        Assert.AreEqual((true, 0, "line8 0"), (check.Allowed, check.Price, check.Text));
        var stake = barter.AskStake("coins")!;
        Assert.AreEqual((100, true), (stake.Line.Count, stake.Thrown is not null), "the window asks how many");
        var won = barter.Gamble("coins", 30, stake.Thrown);
        Assert.AreEqual((true, true, 0, "line0", 1030, 70), (won.Settled, won.Won, won.Paid, won.Text, winner.QueryGold(), winner.QueryNpcGold("merchant")));
        CollectionAssert.AreEqual(new[] { GamblingRules.WonReaction(stake.Line.Worth, 30, ReactionRules.Category(50)) }, changes, "the merchant minds the coins it lost");
        Assert.IsNull(barter.Gamble("coins", 71).Bet, "more than the pile is no bet");

        using var loser = BoltGambler(original: true, wins: false);
        var kept = new List<int>();
        var losing = Barter(loser, kept, MerchantSkill(3, 0), follower: follower);
        var lost = losing.Gamble("coins", 30, losing.AskStake("coins")!.Thrown);
        Assert.AreEqual((true, false, 0, "line1 0", 1000, 100, 0), (lost.Settled, lost.Won, lost.Paid, lost.Text, loser.QueryGold(), loser.QueryNpcGold("merchant"), kept.Count));
    }

    [TestMethod]
    public void The_merchants_coins_are_refused_in_Steamwoven_with_the_line_of_a_thing_it_does_not_sell()
    {
        using var session = BoltGambler(original: false, wins: true);
        var barter = Barter(session, [], MerchantSkill(3, 0));
        var before = (session.Version, session.QueryGamblingRoll());
        var own = barter.CheckGamble("coins");
        Assert.AreEqual((GambleRefusal.Coins, "The merchant does not stake coins."), (own.Gate.Refusal, own.Text), "no voice: the window's own text");
        Assert.IsTrue(AreaBarter.IsBetFallback(own.Text));
        var voiced = new AreaBarter(session, new AreaInventoryHost([]), Data(), new AreaBarterMerchant("merchant", "Smith", 100, false, false, Data().BuyList(1), false), () => 50, _ => true, (entity, _) => entity,
            () => MerchantSkill(3, 0), Line) { Lines = new((first, _) => $"range{first}", _ => null, () => true) };
        Assert.AreEqual((GambleRefusal.Coins, $"range{TradeLineRules.BuyRefused}"), (voiced.CheckGamble("coins").Gate.Refusal, voiced.CheckGamble("coins").Text));
        Assert.AreEqual("line9", Barter(session, [], null).CheckGamble("coins").Text, "a merchant that does not gamble says so first");
        Assert.IsNull(barter.AskStake("coins"));
        Assert.IsNull(barter.Gamble("coins", 30).Bet);
        Assert.AreEqual((before, 1000, 100), ((session.Version, session.QueryGamblingRoll()), session.QueryGold(), session.QueryNpcGold("merchant")));
    }

    [TestMethod]
    public void A_refused_gate_runs_nothing_and_says_nothing()
    {
        using var session = Session(0);
        var barter = Barter(session, [], MerchantSkill(3, 0));
        barter.Open();
        var (revision, roll, gold) = (session.Version.Revision, session.QueryGamblingRoll(), session.QueryGold());
        var result = barter.Gamble("axe");
        Assert.AreEqual((GambleRefusal.TooValuable, (SessionGambleResult?)null, ""), (result.Gate.Refusal, result.Bet, result.Text));
        Assert.AreEqual((revision, roll, gold), (session.Version.Revision, session.QueryGamblingRoll(), session.QueryGold()));
        Assert.IsFalse(barter.Gamble("kit:1").Gate.Allowed, "the hero's own item goes back");
    }

    [TestMethod]
    public void The_open_throws_the_first_roll_once()
    {
        using var session = Session(5);
        var barter = Barter(session, [], MerchantSkill(3, 0));
        Assert.IsNull(session.QueryGamblingRoll());
        barter.Open();
        var roll = session.QueryGamblingRoll();
        Assert.IsTrue(roll is >= 1 and <= 100);
        barter.Open();
        Assert.AreEqual(roll, session.QueryGamblingRoll(), "a second open keeps the roll");
    }
}
