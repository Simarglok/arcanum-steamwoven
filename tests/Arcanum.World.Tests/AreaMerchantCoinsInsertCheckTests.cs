using System.Text;
using Arcanum.Data.Characters;
using Arcanum.Data.Combat;
using Arcanum.Data.Messages;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Skills;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

// ARC-UI-5163 (0x464830 → 0x4617F0 → 0x466510, ledger NT1, NL7): the coins that reach a merchant as a NEW pile (a purchase's or a lost bet's payment, a service's fee, the open's pile from the substitute container) take the merchant's weight and grid room test
// (the host's NpcGridInsertCheck); a refused new pile stays on the merchant's tile while the trade stands (ARC-SCRIPT-2911). A merchant that already holds a pile takes the coins by a plain add and meets no check (NT1). Invented prototypes, prices and entities.
[TestClass]
public sealed class AreaMerchantCoinsInsertCheckTests
{
    private const int KitSword = 4030, KitAxe = 4040, Axe = 4050;

    private static CombatFields Weapon(int prototype, int worth, int complexity = 0) =>
        new(CombatFieldOrigin.Prototype, new CombatObjectFields((int)SessionItemType.Weapon, prototype, 0, 0, 0, 0, 0, 40, 0, 0, 4, [0, 0, 0, 0, 0], 0),
            new CombatItemFields(0, 10, worth, 0, complexity, 0, 0, [], 0, 0, 0, 0), null, null, null, null, null, null);

    private static CombatFields Gold() =>
        new(CombatFieldOrigin.Prototype, new CombatObjectFields((int)SessionItemType.Gold, AreaBarterData.GoldPrototype, 0, 0, 3200, 33200, 0, 1, 0, 0, 4, [0, 0, 0, 0, 0], 0),
            new CombatItemFields(0, 0, 1, 0, 0, 0, 0, [], 0, 0, 0, 0), null, null, null, null, null, null);

    private static MesFile Mes(string text) => MesFile.Parse(Encoding.ASCII.GetBytes(text)).File!;

    private static AreaBarterData Data() => AreaBarterData.Create(Mes("{1}{Smith: 1,1}{2}{End: 1,1}"), Mes("{1}{4010 4020}"),
        new Dictionary<int, CombatFields>
        {
            [KitSword] = Weapon(KitSword, 100), [KitAxe] = Weapon(KitAxe, 400, complexity: 30), [Axe] = Weapon(Axe, 400), [AreaBarterData.GoldPrototype] = Gold(),
        });

    // The hero has 1000 gold, intelligence 20 and 5 Gambling points; the merchant lists an axe and a worn vest, holds a pile of `pile` coins when it is above 0; the chest (a substitute container) holds a pile of `chestCoins`.
    private static GameSessionOwner Session(int pile = 0, int chestCoins = 0, ulong seed = 0)
    {
        int[] basic = new int[12];
        basic[(int)Skill.Gambling] = 5 | (int)SkillTraining.None << 6;
        var hero = new SessionHeroDefinition(16089, CharacterRace.HalfElf, CharacterGender.Male, [20, 20, 20, 20, 20, 20, 20, 20, 0, 0], 1, 5, 0,
            null, null, 1000, [new SessionHeroKitItem(new(SessionItemType.Weapon, KitSword, 4100, 34100)), new SessionHeroKitItem(new(SessionItemType.Weapon, KitAxe, 4200, 34200))],
            Advancement: SessionHeroAdvancement.None with { BasicSkills = [.. basic] });
        var load = new AreaHeroLoad(AreaHeroStatus.Ready, AreaStartingHero.Find("half-elf-male")!, hero, 2352, 0, null, "synthetic");
        var session = AreaTransitionCoordinator.CreateSession(ConversationSessionFixture.Clock, Guid.NewGuid(), Guid.NewGuid(),
            AreaGridSession.Cell(AreaGridSession.Spawn), 1, load, randomSeed: seed).Owner!;
        // The original leaves a refused new pile on the holder's tile (ARC-SCRIPT-2911): the host's tile source says where.
        session.AttachHolderCells(_ => new Arcanum.Simulation.Movement.CellCoord(40, 40));
        SessionItemFacts Facts(SessionItemType type, int prototype, int location = 0, int? quantity = null) => new(new(type, prototype, 4200, 34200), 10, 0, location, quantity, []);
        List<string> own = ["axe", "vest"], chest = [];
        List<SessionSeedItem> items = [new("axe", Facts(SessionItemType.Weapon, Axe), null), new("vest", Facts(SessionItemType.Weapon, Axe, location: 1006), null)];
        if (pile > 0) { own.Add("coins"); items.Add(new("coins", Facts(SessionItemType.Gold, AreaBarterData.GoldPrototype, quantity: pile), null)); }
        if (chestCoins > 0) { chest.Add("chest-coins"); items.Add(new("chest-coins", Facts(SessionItemType.Gold, AreaBarterData.GoldPrototype, quantity: chestCoins), null)); }
        var seedInventory = new SessionMapInventorySeed([new("merchant", SessionHolderKind.Npc, false, false, [], own), new("chest", SessionHolderKind.Container, false, false, [], chest)], items);
        Assert.AreEqual(GameSessionFailure.None, session.AttachMapInventory(session.QueryActor().Map, seedInventory).Failure);
        return session;
    }

    private static AreaBarter Barter(GameSessionOwner session, SessionInsertCheck? gridCheck, bool chest = false, Func<SessionSkill?>? gambling = null)
    {
        var data = Data();
        var merchant = new AreaBarterMerchant("merchant", "Smith", 100, false, false, data.BuyList(1), false);
        if (chest) merchant = merchant.WithSubstitute(new("chest", 1, new(40, 40)), new(40, 40), data);
        return new(session, new AreaInventoryHost([]) { NpcGridInsertCheck = gridCheck is null ? null : _ => gridCheck }, data, merchant, () => 50, _ => true, (entity, _) => entity, gambling);
    }

    // The refused new pile is made on the merchant's tile and stays there (0x4617F0 returns 0, the object keeps its place; ARC-SCRIPT-2911): the coins are not lost.
    private static void AssertPileLies(GameSessionOwner session, string what)
    {
        var lying = session.QueryPlacedItems();
        Assert.AreEqual(1, lying.Count, $"{what} lies on the tile");
        Assert.AreEqual((SessionItemType.Gold, new Arcanum.Simulation.Movement.CellCoord(40, 40)), (lying[0].Kind.Type, lying[0].Cell), what);
    }

    [TestMethod]
    [DataRow(SessionInsertVerdict.NoRoom)]
    [DataRow(SessionInsertVerdict.TooHeavy)]
    public void A_purchase_pays_a_merchant_with_no_pile_through_the_grid_check_and_the_refused_pile_lies_on_the_ground(SessionInsertVerdict verdict)
    {
        using var session = Session();
        var bought = Barter(session, _ => verdict).Buy("axe");
        Assert.IsTrue(bought.Moved, bought.Text);
        Assert.AreEqual(1000 - 720, session.QueryGold(), "the hero paid");
        Assert.IsTrue(session.QueryNpcGold("merchant") is null or 0, "the new pile was refused: the coins do not reach the merchant");
        AssertPileLies(session, "the purchase's pile");
        using var fits = Session();
        Assert.IsTrue(Barter(fits, _ => SessionInsertVerdict.Accepted).Buy("axe").Moved);
        Assert.AreEqual(720, fits.QueryNpcGold("merchant"), "an accepted new pile holds the price");
    }

    [TestMethod]
    public void A_merchant_that_already_holds_a_pile_takes_the_payment_by_a_plain_add_with_no_check()
    {
        using var session = Session(pile: 100);
        var bought = Barter(session, _ => SessionInsertVerdict.NoRoom).Buy("axe");
        Assert.IsTrue(bought.Moved, bought.Text);
        Assert.AreEqual(820, session.QueryNpcGold("merchant"), "NT1: a destination pile grows by a plain add");
    }

    [TestMethod]
    public void A_merchant_the_host_cannot_describe_keeps_the_diagnostic_check_for_the_payment()
    {
        using var session = Session();
        Assert.IsTrue(Barter(session, null).Buy("axe").Moved);
        Assert.AreEqual(720, session.QueryNpcGold("merchant"));
        using var nullCheck = Session();
        var barter = new AreaBarter(nullCheck, new AreaInventoryHost([]) { NpcGridInsertCheck = _ => null }, Data(), new AreaBarterMerchant("merchant", "Smith", 100, false, false, Data().BuyList(1), false), () => 50, _ => true, (entity, _) => entity);
        Assert.IsTrue(barter.Buy("axe").Moved);
        Assert.AreEqual(720, nullCheck.QueryNpcGold("merchant"), "the host answered null: the diagnostic check");
    }

    [TestMethod]
    public void The_open_moves_the_chests_coins_onto_a_merchant_with_no_pile_through_the_grid_check()
    {
        using var refused = Session(chestCoins: 50);
        var opened = Barter(refused, _ => SessionInsertVerdict.NoRoom, chest: true).Open();
        Assert.AreEqual(GameSessionDisposition.Changed, opened.Disposition, opened.Failure.ToString());
        Assert.IsTrue(refused.QueryNpcGold("merchant") is null or 0, "the merchant's new pile was refused");
        AssertPileLies(refused, "the open's pile");
        using var accepted = Session(chestCoins: 50);
        Barter(accepted, _ => SessionInsertVerdict.Accepted, chest: true).Open();
        Assert.AreEqual(50, accepted.QueryNpcGold("merchant"));
    }

    [TestMethod]
    public void A_lost_bet_pays_a_merchant_with_no_pile_through_the_grid_check()
    {
        var checkedLoss = false;
        for (ulong seed = 0; seed < 600 && !checkedLoss; seed++)
        {
            using var session = Session(seed: seed);
            var barter = Barter(session, _ => SessionInsertVerdict.NoRoom, gambling: () => new SessionSkill(Skill.Gambling, 3, 3, 0, SkillTraining.None));
            barter.Open();
            if (session.QueryGamblingRoll()!.Value < 96) continue;
            var result = barter.Gamble("axe");
            Assert.IsTrue(result.Settled, result.Text);
            Assert.IsFalse(result.Won);
            Assert.AreEqual(1000 - result.Paid, session.QueryGold(), "the loss was charged");
            Assert.IsTrue(session.QueryNpcGold("merchant") is null or 0, "the refused new pile left the coins on the ground");
            AssertPileLies(session, "the lost bet's pile");
            checkedLoss = true;
        }
        Assert.IsTrue(checkedLoss, "a losing seed was found");
    }

    [TestMethod]
    public void A_service_fee_reaches_a_merchant_with_no_pile_through_the_grid_check()
    {
        using var session = Session();
        var barter = Barter(session, _ => SessionInsertVerdict.NoRoom);
        var service = new AreaItemService(barter, ItemServiceKind.Identify, () => null);
        var quoted = service.Click("kit:2");
        Assert.AreEqual(ItemServiceStatus.Quoted, quoted.Quote!.Value.Status, quoted.Text);
        var paid = service.Click("kit:2");
        Assert.AreEqual(AreaItemServiceAction.Done, paid.Action, paid.Text);
        Assert.AreEqual(1000 - quoted.Quote.Value.Price, session.QueryGold());
        Assert.IsTrue(session.QueryNpcGold("merchant") is null or 0, "the fee's new pile was refused");
        AssertPileLies(session, "the fee's pile");
    }
}
