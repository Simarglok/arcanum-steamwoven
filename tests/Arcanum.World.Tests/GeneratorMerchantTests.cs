using System.Text;
using Arcanum.Data.Area;
using Arcanum.Data.Characters;
using Arcanum.Data.Combat;
using Arcanum.Data.Messages;
using Arcanum.Session;
using Arcanum.Scripting.GlobalFlags;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// The shop chest of a merchant a monster generator made (ledger GS5, R6391-1 to R6391-3; #6391) over an invented map: the copy uses the container its generator names (0x406010 copies field 0x126, 0x45F650 reads it), the chest restocks through
/// a living copy and not through the switched off generator (0x440B40), and a loaded save has it without a stored field.
/// </summary>
[TestClass]
public sealed class GeneratorMerchantTests
{
    private const int Axe = 4040, Critter = 17139;
    private static readonly SessionMapId Shown = new(1);

    private static AreaObjectKey Key(int index) => new(new string('a', 64), 1, AreaSourceKind.Mobile, 1, index, index * 100L, new string((char)('a' + index), 64), 100);
    private static string Entity(int index) => "oid:" + Key(index).ObjectIdSha256;
    private static readonly string Generator = Entity(0), Chest = Entity(1), Coins = Entity(2), Ware = Entity(3), OtherGenerator = Entity(4), Purse = Entity(5);

    private static AreaFieldValue Own(int slot, long number) => new(slot, AreaPresence.Value, AreaValueOrigin.Instance, number, [], null);

    // A generator as the installed ones are: off and invulnerable, with the NPC bit.
    private static readonly AreaFieldValue[] GeneratorMarks = [Own(18, 0x400002), Own(69, 0x80000)];

    private static AreaObjectRecord Row(int index, int type, long x, long y, params AreaFieldValue[] fields) =>
        new(Key(index), 0, type, 0, "p", "p", "r", "s", AreaScope.Core, null, x, y, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, fields, fields, true, true, true);

    // The generator at (100,100) names the chest five tiles off (source 5), which holds 30 coins and an axe; a second generator names none.
    private static AreaInventoryMap Map(AreaFieldValue[] marks, int purse = 0) => new(1, new(
            [new(Generator, SessionHolderKind.Npc, false, true, [], purse > 0 ? [Purse] : []), new(Chest, SessionHolderKind.Container, false, false, [], [Coins, Ware]), new(OtherGenerator, SessionHolderKind.Npc, false, false, [], [])],
            [new(Coins, new(new(SessionItemType.Gold, AreaBarterData.GoldPrototype, 4200, 34200), 10, 0, 0, 30, []), null), new(Ware, new(new(SessionItemType.Weapon, Axe, 4200, 34200), 10, 0, 0, null, []), null),
                .. purse > 0 ? [new SessionSeedItem(Purse, new(new(SessionItemType.Gold, AreaBarterData.GoldPrototype, 4200, 34200), 10, 0, 0, purse, []), null)] : Array.Empty<SessionSeedItem>()]),
        new[] { Row(0, 16, 100, 100, marks), Row(1, 2, 105, 100), Row(2, 8, 105, 100), Row(3, 5, 105, 100), Row(4, 16, 101, 101, GeneratorMarks), Row(5, 8, 100, 100) }.Where(row => purse > 0 || row.Key.SourceIndex != 5).ToDictionary(row => Entity(row.Key.SourceIndex)),
        substitutes: new Dictionary<string, AreaSubstituteContainer> { [Generator] = new(Chest, 5, new(105, 100)) },
        restock: new Dictionary<string, AreaRestockSeed> { [Chest] = new(5, 0x1) });

    private static CombatFields Item(SessionItemType type, int prototype) =>
        new(CombatFieldOrigin.Prototype, new CombatObjectFields((int)type, prototype, 0, 0, 3000, 33000, 0, 40, 0, 0, 4, [0, 0, 0, 0, 0], 0), new CombatItemFields(0, 10, 100, 0, 0, 0, 0, [], 0, 0, 0, 0), null, null, null, null, null, null);

    private static AreaBarterData Data()
    {
        static MesFile Mes(string text) => MesFile.Parse(Encoding.ASCII.GetBytes(text)).File!;
        return AreaBarterData.Create(Mes("{1}{A: 1,1}{2}{B: 1,1}{3}{C: 1,1}{4}{D: 1,1}{5}{Chest: 25,25 100,4020}"), Mes("{5}{4020}"), new Dictionary<int, CombatFields>
            { [Axe] = Item(SessionItemType.Weapon, Axe), [AreaBarterData.GoldPrototype] = Item(SessionItemType.Gold, AreaBarterData.GoldPrototype) });
    }

    private sealed class Screen : IAreaRestockScreen
    {
        public int? ShownMap => 1;
        public AreaPixelRect? GameWindow => new(0, 0, 800, 600);
        public (double Width, double Height) WindowSize => (800, 600);
        public AreaPixelRect? BodyRect(AreaObjectKey key) => null;
    }

    private sealed class NoStepMap : IDropMap
    {
        public CellCoord? Step(CellCoord from, int rotation) => null;
        public DropPath Path(CellCoord from, CellCoord to, DropOwner owner) => DropPath.None;
        public bool HasCritter(CellCoord cell) => false;
    }

    private sealed record Shop(GameSessionOwner Session, AreaInventoryHost Inventory, AreaRestockHost Restock)
    {
        /// <summary>Hands the session's created critters to the hosts, as the viewer's sync does.</summary>
        public void Sync() => Inventory.Resolver.SetCreated(new AreaCreatedCritters(Session, _ => new(PrototypeFileStatus.Missing, null),
            (entity, _) => Inventory.Map(1)!.TryGetRow(entity, out var row) ? row : null).Maps(Shown));

        /// <summary>One tick of a generator with a cap of <paramref name="cap"/>: the critter it made.</summary>
        public string Make(string generator, int slot, int cap = 5)
        {
            var made = Session.RunGenerator(Session.Version, new()
            {
                Entity = generator, Map = Shown, Cell = new(100, 100), Prototype = Critter, Rate = 3, DropMap = new NoStepMap(),
                Packed = new GeneratorSettings(GeneratorSettings.ByDay, slot, cap, 5, 0).Pack(),
            }).Made.Single().Entity;
            Sync();
            return made;
        }

        public void Kill(string npc) =>
            Assert.AreEqual(GameSessionDisposition.Changed, Session.Kill(Session.Version, SessionLifeTarget.Critter(npc, new LifeFacts(), default)).Disposition);
    }

    private static Shop Over(GameSessionOwner session, AreaFieldValue[]? marks = null, int purse = 0)
    {
        var inventory = new AreaInventoryHost([Map(marks ?? GeneratorMarks, purse)]);
        Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
        var shop = new Shop(session, inventory, new(session, inventory, Data(), new Screen()));
        shop.Sync();
        return shop;
    }

    private static AreaBarter Barter(Shop shop, string npc) => new(shop.Session, shop.Inventory, Data(), new AreaBarterMerchant(npc, "Merchant", 100, false, false, InventorySourceBuyList.Nothing, false)
        .WithSubstitute(shop.Inventory.Substitute(shop.Session, npc), shop.Inventory.HolderCell(shop.Session, npc)!.Value, Data()), () => 50, _ => true, (entity, _) => entity);

    [TestMethod]
    public void A_generator_made_merchant_trades_from_its_generators_chest()
    {
        using var session = ConversationSessionFixture.CreateWithHero(1);
        var shop = Over(session);
        var copy = shop.Make(Generator, 7);
        Assert.AreEqual(Chest, shop.Inventory.SubstituteContainer(session, copy));
        var barter = Barter(shop, copy);
        Assert.AreEqual((Chest, true), (barter.Merchant.Container, barter.Merchant.Deals(4020)), "the chest's buy list");
        Assert.AreEqual(GameSessionFailure.None, barter.Open()!.Failure);
        var view = barter.View();
        Assert.AreEqual(30, view.MerchantGold, "the chest's coins move to the merchant at the open");
        CollectionAssert.AreEqual(new[] { Ware }, view.Wares.Select(line => line.Entity).ToArray());
    }

    /// <summary>Ledger R6402: the copy lists its own copied 142 coins, but its gold handle names the generator's stack; the chest's 30 coins go where the handle points.</summary>
    [TestMethod]
    public void A_generator_made_merchants_gold_is_the_generators_stack_in_Original_and_its_own_in_Steamwoven()
    {
        foreach (var mode in new[] { RuleMode.Original, RuleMode.Steamwoven })
        {
            using var session = ConversationSessionFixture.CreateWithHero(1);
            session.SelectRules(mode);
            var shop = Over(session, purse: 142);
            var copy = shop.Make(Generator, 7);
            var barter = Barter(shop, copy);
            Assert.AreEqual(GameSessionFailure.None, barter.Open()!.Failure);
            Assert.AreEqual(172, barter.View().MerchantGold, mode.ToString());
            Assert.AreEqual(mode == RuleMode.Original ? 172 : 142, session.QueryNpcGold(Generator), $"{mode}: the generator's stack");
            shop.Kill(copy);
            Assert.AreEqual(mode == RuleMode.Original ? 142 : 172, session.QueryNpcInventory(copy).Where(item => item.Kind.Type == SessionItemType.Gold).Sum(item => session.QueryMapInventory(Shown)!.Holders.Single(holder => holder.Entity == copy).Items.Single(held => held.Entity == item.Entity).Facts.Quantity), $"{mode}: the coins on the body");
        }
    }

    [TestMethod]
    public void Only_a_copy_of_the_generator_that_names_the_chest_uses_it_and_only_within_its_reach_on_its_map()
    {
        using var session = ConversationSessionFixture.CreateWithHero(1);
        var shop = Over(session);
        var copy = shop.Make(Generator, 7);
        Assert.IsNull(shop.Inventory.SubstituteContainer(session, shop.Make(OtherGenerator, 8)), "its generator names none");
        var plain = session.CreateObject(session.Version, SessionCreatedKind.Critter, Critter, Shown, new(100, 100)).Object!.Entity;
        shop.Sync();
        Assert.IsNull(shop.Inventory.SubstituteContainer(session, plain), "no generator made it");
        shop.Inventory.NpcLiveCell = npc => npc == copy ? new(125, 100) : null;
        Assert.AreEqual(Chest, shop.Inventory.SubstituteContainer(session, copy), "20 tiles");
        shop.Inventory.NpcLiveCell = npc => npc == copy ? new(126, 100) : null;
        Assert.IsNull(shop.Inventory.SubstituteContainer(session, copy), "21 tiles");
        shop.Inventory.NpcLiveCell = null;
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, copy).Disposition);
        Assert.IsNull(shop.Inventory.SubstituteContainer(session, copy), "a led NPC has none (0x45F650)");
    }

    [TestMethod]
    public void The_chest_restocks_through_a_living_copy_and_never_through_the_switched_off_generator()
    {
        using var session = ConversationSessionFixture.CreateWithHero(1);
        var shop = Over(session);
        Assert.IsNull(shop.Restock.Merchant(Shown, Chest), "the generator is off: the original's list leaves it out (0x440B40)");
        var copy = shop.Make(Generator, 7);
        Assert.AreEqual(copy, shop.Restock.Merchant(Shown, Chest));
        Assert.AreEqual(GameSessionDisposition.Changed, AreaRestockHost.Schedule(session, shop.Inventory, Chest)?.Disposition);
        var pump = new FrameStep(session, new AreaEventWorld(() => new AreaCombatHost(shop.Inventory), () => null, restock: () => shop.Restock));
        var fired = pump.Jump(RestockRules.MaxDelayMs).Restocks.Single();
        Assert.AreEqual(RestockStep.RegenerateMerchantAndContainer, fired.Decision.Step);
        Assert.AreEqual((Chest, SessionRestockOutcome.Regenerated, 2, 25), (fired.Regenerations.Single().Holder, fired.Regenerations.Single().Outcome, fired.Regenerations.Single().Removed, fired.Regenerations.Single().Coins));
    }

    [TestMethod]
    [DataRow(null, true)]
    [DataRow(AreaUseScriptHost.OffProperty, false)]
    [DataRow(AreaUseScriptHost.DestroyedProperty, false)]
    public void A_merchant_of_the_map_restocks_its_chest_unless_a_script_switched_it_off_or_destroyed_it(string? property, bool found)
    {
        using var session = ConversationSessionFixture.CreateWithHero(1);
        var shop = Over(session, marks: []);
        if (property is not null)
            Assert.AreEqual(GameSessionDisposition.Changed, session.ApplyChanges(session.Version, null, [new(Shown, MapChangeKey.ForEntity(Generator, property), 1)]).Disposition);
        Assert.AreEqual(found ? Generator : null, shop.Restock.Merchant(Shown, Chest));
    }

    [TestMethod]
    public void Copies_share_the_chest_and_a_dead_one_blocks_its_restock_until_the_generator_makes_the_next()
    {
        using var session = ConversationSessionFixture.CreateWithHero(1);
        var shop = Over(session);
        var first = shop.Make(Generator, 7, cap: 1);
        shop.Kill(first);
        Assert.AreEqual(first, shop.Restock.Merchant(Shown, Chest), "a body is still listed: found dead, the chest does nothing (RK3)");
        Assert.AreEqual(RestockStep.None, RestockRules.Fire(shop.Restock.Facts(Shown, Chest)!.Value, shop.Restock.Facts(Shown, first)).Step);
        var second = shop.Make(Generator, 7, cap: 1);
        Assert.AreEqual((Chest, Chest), (shop.Inventory.SubstituteContainer(session, first), shop.Inventory.SubstituteContainer(session, second)), "one container, the stock is shared");
        Assert.AreEqual(second, shop.Restock.Merchant(Shown, Chest), "the newest is the first of its sector's list");
        CollectionAssert.AreEqual(new[] { Coins, Ware }, session.QueryMapHolder(Shown, Chest)!.Items.Select(item => item.Entity).ToArray(), "a death leaves the chest as it was");
    }

    [TestMethod]
    public void A_loaded_save_has_the_chest_without_a_new_game()
    {
        using var session = ConversationSessionFixture.CreateWithHero(1);
        var copy = Over(session).Make(Generator, 7);
        var saved = GameSessionSnapshotCodec.TryDecode(GameSessionSnapshotCodec.Encode(session.Capture())).Snapshot!;
        using var back = GameSessionOwner.Restore(saved, new(saved.Identity, saved.Clock.Profile, new OwnerEpoch(Guid.NewGuid()))).Owner!;
        var shop = Over(back);
        Assert.AreEqual(Chest, shop.Inventory.SubstituteContainer(back, copy));
        CollectionAssert.AreEqual(new[] { Ware }, Barter(shop, copy).View().Wares.Select(line => line.Entity).ToArray());
    }
}
