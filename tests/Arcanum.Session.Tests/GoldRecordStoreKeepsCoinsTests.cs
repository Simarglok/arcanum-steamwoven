using Arcanum.Data.Scripts;
using Arcanum.Scripting.Dialog;
using Arcanum.Scripting.Scr;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.InsertItemScriptTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

// ARC-SCRIPT-4510 (ledger IAT32; exe 0x464830, 0x464970, 0x461810): a gold pile move over a host that applies at a line changes its source first and then makes the destination pile. The gold record store (MaxGoldRecords) is a
// Steamwoven limit the original does not have (it always makes the object): when the new pile's get script fills the store, the pile is still made with its coins (the original has no such limit) instead of being refused with the coins gone.
// The probe runs when the get script's printed line is asked and fills the store with piles of another gold kind. Synthetic seeds, invented script numbers.
[TestClass]
public sealed class GoldRecordStoreKeepsCoinsTests
{
    private const int GetScript = 711;
    private static readonly SessionInsertCheck Accept = _ => SessionInsertVerdict.Accepted;
    private static readonly SessionItemKind OtherGold = new(SessionItemType.Gold, 7098, 3398, 33398);

    private sealed class GetHost : ISessionItemScriptHost
    {
        private readonly RemoveItemScriptTests.Host _inner;
        private readonly Action _probe;
        public GetHost(GameSessionOwner owner, Action probe)
        {
            _inner = new(owner);
            _probe = probe;
            _inner.Programs[GetScript] = Program(C(ScrCatalogue.Action.PrintLine, (Number, 1), (Number, 6)), C(ScrCatalogue.Action.ReturnRunDefault));
        }
        public SessionPrintedLine PrintedLine(int script, int line) { Probed = true; _probe(); return _inner.PrintedLine(script, line); }
        public SessionPrintedLine PrintedLineForNpc(int script, int line) { Probed = true; _probe(); return _inner.PrintedLineForNpc(script, line); }
        public bool Probed { get; private set; }
        public bool AppliesAtLine(int map) => true;
        public ScrSlot? Slot(ScrObjectRef attachee, int point) => point == SessionScriptPoint.Get ? new ScrSlot(GetScript, 0, 0) : null;
        public ScrScriptLookup Script(int number) => _inner.Script(number);
        public bool GlobalFlag(int index) => _inner.GlobalFlag(index);
        public int StoryState() => _inner.StoryState();
        public bool IsMonsterGenerator(ScrObjectRef attachee) => false;
        public ScrDialogState DialogState(ScrObjectRef attachee) => ScrDialogState.Normal;
        public ScrTrapCheck CheckTrapBeforeUse(ScrObjectRef triggerer, ScrObjectRef attachee) => ScrTrapCheck.NoTrap;
        public bool IsTrapObject(ScrObjectRef attachee) => false;
        public ScrObjectRef? Player() => _inner.Player();
        public ScrObjectRef? Leader(ScrObjectRef critter) => null;
        public bool IsJilted(ScrObjectRef critter) => false;
        public bool IsPc(ScrObjectRef critter) => _inner.IsPc(critter);
    }

    // A hero and three NPCs over a record store of the given size; the gold prototype carries the get script.
    private static GameSessionOwner Session(int records)
    {
        var owner = GameSessionOwner.Create(Descriptor() with { Hero = HeroStateTests.HalfElf(), Limits = new GameSessionLimits(maxGoldRecords: records) }).Owner!;
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, new(
            [new("a", SessionHolderKind.Npc, false, true, [], []), new("b", SessionHolderKind.Npc, false, true, [], []), new("c", SessionHolderKind.Npc, false, true, [], [])], [])).Failure);
        owner.AttachHolderCells(_ => new CellCoord(100, 200));
        return owner;
    }

    private static void ScriptGold(GameSessionOwner owner) =>
        owner.AttachItemScripts(prototype => prototype == SessionHeroGrid.GoldKind.Prototype ? new SessionPrototypeScript[] { new(SessionScriptPoint.Get, GetScript, 0, 0) } : null);

    [TestMethod]
    public void A_pile_move_between_npcs_keeps_the_coins_when_the_get_script_fills_the_record_store()
    {
        using var owner = Session(2);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.GiveGoldToNpcFromNothing(owner.Version, "a", 100, SessionHeroGrid.GoldKind, Accept).Disposition);
        ScriptGold(owner);
        var host = new GetHost(owner, () => { if (!owner.QueryNpcHasGoldPile("c")) owner.GiveGoldToNpcFromNothing(owner.Version, "c", 5, OtherGold, Accept); });
        var moved = owner.MoveGoldBetweenNpcs(owner.Version, "a", "b", 60, SessionHeroGrid.GoldKind, Accept, host);
        Assert.AreEqual(GameSessionDisposition.Changed, moved.Disposition);
        Assert.IsTrue(host.Probed, "the get script ran");
        Assert.AreEqual(40, owner.QueryNpcGold("a") ?? 0);
        Assert.AreEqual(60, owner.QueryNpcGold("b") ?? 0, "the new pile holds its coins");
    }

    [TestMethod]
    public void A_pile_move_that_empties_its_source_keeps_the_coins_when_the_get_script_fills_the_record_store()
    {
        using var owner = Session(1);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.GiveGoldToNpcFromNothing(owner.Version, "a", 100, SessionHeroGrid.GoldKind, Accept).Disposition);
        ScriptGold(owner);
        var host = new GetHost(owner, () => { if (!owner.QueryNpcHasGoldPile("c")) owner.GiveGoldToNpcFromNothing(owner.Version, "c", 5, OtherGold, Accept); });
        var moved = owner.MoveGoldBetweenNpcs(owner.Version, "a", "b", 100, SessionHeroGrid.GoldKind, Accept, host);
        Assert.AreEqual(GameSessionDisposition.Changed, moved.Disposition);
        Assert.IsTrue(host.Probed, "the get script ran");
        Assert.AreEqual(0, owner.QueryNpcGold("a") ?? 0);
        Assert.AreEqual(100, owner.QueryNpcGold("b") ?? 0);
    }

    [TestMethod]
    public void A_gift_of_the_heros_coins_keeps_them_when_the_get_script_fills_the_record_store()
    {
        using var owner = Session(1);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.GiveGoldToHero(owner.Version, 500).Disposition);
        ScriptGold(owner);
        var host = new GetHost(owner, () => { if (!owner.QueryNpcHasGoldPile("c")) owner.GiveGoldToNpcFromNothing(owner.Version, "c", 5, OtherGold, Accept); });
        var given = owner.GiveGoldToNpc(owner.Version, "b", 500, SessionHeroGrid.GoldKind, Accept, host);
        Assert.AreEqual(GameSessionDisposition.Changed, given.Disposition);
        Assert.IsTrue(host.Probed, "the get script ran");
        Assert.AreEqual(385, owner.QueryGold(), "the hero keeps its own 385");
        Assert.AreEqual(500, owner.QueryNpcGold("b") ?? 0);
    }

    [TestMethod]
    public void A_barter_opening_keeps_the_containers_coins_when_the_get_script_fills_the_record_store()
    {
        using var owner = GameSessionOwner.Create(Descriptor() with { Hero = HeroStateTests.HalfElf(), Limits = new GameSessionLimits(maxGoldRecords: 1) }).Owner!;
        var seed = MerchantStockStateTests.Seed(smithPile: false);
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, new([.. seed.Holders, new("c", SessionHolderKind.Npc, false, true, [], [])], seed.Items)).Failure);
        owner.AttachHolderCells(holder => new CellCoord(100, 200));
        var gold = new SessionItemKind(SessionItemType.Gold, 3200, 3200, 33200);
        owner.AttachItemScripts(prototype => prototype == gold.Prototype ? new SessionPrototypeScript[] { new(SessionScriptPoint.Get, GetScript, 0, 0) } : null);
        var host = new GetHost(owner, () => { if (!owner.QueryNpcHasGoldPile("c")) owner.GiveGoldToNpcFromNothing(owner.Version, "c", 5, OtherGold, Accept); });
        var opened = owner.OpenBarter(owner.Version, "smith", "chest", identify: false, gold, Accept, host);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None, 42), (opened.Disposition, opened.Failure, opened.Coins));
        Assert.IsTrue(host.Probed);
        Assert.AreEqual(42, owner.QueryNpcGold("smith") ?? 0, "the merchant's new pile holds every coin of the container");
    }
}
