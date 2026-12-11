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
        private readonly int[] _points;
        public GetHost(GameSessionOwner owner, Action probe, int point = SessionScriptPoint.Get, int? alsoPoint = null)
        {
            _inner = new(owner);
            _probe = probe;
            _points = alsoPoint is { } also ? [point, also] : [point];
            _inner.Programs[GetScript] = Program(C(ScrCatalogue.Action.PrintLine, (Number, 1), (Number, 6)), C(ScrCatalogue.Action.ReturnRunDefault));
        }
        public SessionPrintedLine PrintedLine(int script, int line) { Probed = true; _probe(); return _inner.PrintedLine(script, line); }
        public SessionPrintedLine PrintedLineForNpc(int script, int line) { Probed = true; _probe(); return _inner.PrintedLineForNpc(script, line); }
        public bool Probed { get; private set; }
        public bool AppliesAtLine(int map) => true;
        public ScrSlot? Slot(ScrObjectRef attachee, int point) => _points.Contains(point) ? new ScrSlot(GetScript, 0, 0) : null;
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

    private static void ScriptGold(GameSessionOwner owner, int point = SessionScriptPoint.Get) =>
        owner.AttachItemScripts(prototype => prototype == SessionHeroGrid.GoldKind.Prototype ? new SessionPrototypeScript[] { new(point, GetScript, 0, 0) } : null);

    private static void FillStore(GameSessionOwner owner)
    {
        if (!owner.QueryNpcHasGoldPile("c")) owner.GiveGoldToNpcFromNothing(owner.Version, "c", 5, OtherGold, Accept);
    }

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

    // ARC-SCRIPT-4537: the source pile's insert-item script runs before the destination's pile is recorded; when it fills the record store the move is refused with the coins still in the source (no reservation exists to keep them).
    [TestMethod]
    public void A_pile_move_whose_source_insert_item_script_fills_the_record_store_is_refused_with_the_coins_in_the_source()
    {
        using var owner = Session(2);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.GiveGoldToNpcFromNothing(owner.Version, "a", 100, SessionHeroGrid.GoldKind, Accept).Disposition);
        ScriptGold(owner, SessionScriptPoint.InsertItem);
        var host = new GetHost(owner, () => FillStore(owner), SessionScriptPoint.InsertItem);
        var moved = owner.MoveGoldBetweenNpcs(owner.Version, "a", "b", 60, SessionHeroGrid.GoldKind, Accept, host);
        Assert.IsTrue(host.Probed, "the insert-item script ran");
        Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.BudgetExceeded), (moved.Disposition, moved.Failure));
        Assert.AreEqual(100, owner.QueryNpcGold("a") ?? 0, "the coins stay in the source");
        Assert.IsFalse(owner.QueryNpcHasGoldPile("b"));
        Assert.AreEqual(5, owner.QueryNpcGold("c") ?? 0, "the script's own lines stay");
        Assert.AreEqual(0, owner.QueryPlacedItems().Count, "no pile lies on the ground");
    }

    [TestMethod]
    public void A_pile_move_that_empties_its_source_frees_a_record_for_the_new_pile_after_the_insert_item_script_filled_the_store()
    {
        using var owner = Session(2);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.GiveGoldToNpcFromNothing(owner.Version, "a", 100, SessionHeroGrid.GoldKind, Accept).Disposition);
        ScriptGold(owner, SessionScriptPoint.InsertItem);
        var host = new GetHost(owner, () => FillStore(owner), SessionScriptPoint.InsertItem);
        var moved = owner.MoveGoldBetweenNpcs(owner.Version, "a", "b", 100, SessionHeroGrid.GoldKind, Accept, host);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (moved.Disposition, moved.Failure));
        Assert.AreEqual((0, 100, 5), (owner.QueryNpcGold("a") ?? 0, owner.QueryNpcGold("b") ?? 0, owner.QueryNpcGold("c") ?? 0), "the emptied source's record goes, so the new pile is recorded");
    }

    [TestMethod]
    public void A_gift_of_the_heros_coins_is_refused_with_the_coins_kept_when_the_hero_pile_insert_item_script_fills_the_record_store()
    {
        using var owner = Session(1);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.GiveGoldToHero(owner.Version, 500).Disposition);
        ScriptGold(owner, SessionScriptPoint.InsertItem);
        var host = new GetHost(owner, () => FillStore(owner), SessionScriptPoint.InsertItem);
        var coins = owner.QueryGold();
        var given = owner.GiveGoldToNpc(owner.Version, "b", 100, SessionHeroGrid.GoldKind, Accept, host);
        Assert.IsTrue(host.Probed, "the insert-item script ran");
        Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.BudgetExceeded, coins), (given.Disposition, given.Failure, owner.QueryGold()));
        Assert.IsFalse(owner.QueryNpcHasGoldPile("b"));
    }

    [TestMethod]
    public void A_barter_opening_leaves_the_containers_pile_when_its_insert_item_script_fills_the_record_store()
    {
        using var owner = GameSessionOwner.Create(Descriptor() with { Hero = HeroStateTests.HalfElf(), Limits = new GameSessionLimits(maxGoldRecords: 1) }).Owner!;
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, new(
            [new("smith", SessionHolderKind.Npc, false, true, [], []), new("chest", SessionHolderKind.Container, false, false, [], ["gold-a", "gold-b"]), new("c", SessionHolderKind.Npc, false, true, [], [])],
            [new("gold-a", InventoryStateTests.Facts(SessionItemType.Gold, 3200, quantity: 30, scripts: SessionScriptPoint.InsertItem), null), new("gold-b", InventoryStateTests.Facts(SessionItemType.Gold, 3200, quantity: 12, scripts: SessionScriptPoint.InsertItem), null)])).Failure);
        owner.AttachHolderCells(holder => new CellCoord(100, 200));
        var gold = new SessionItemKind(SessionItemType.Gold, 3200, 3200, 33200);
        var host = new GetHost(owner, () => FillStore(owner), SessionScriptPoint.InsertItem);
        var opened = owner.OpenBarter(owner.Version, "smith", "chest", identify: false, gold, Accept, host);
        Assert.IsTrue(host.Probed, "the insert-item script ran");
        Assert.AreEqual((GameSessionFailure.BudgetExceeded, 0, 0), (opened.Failure, opened.Coins, opened.Piles), "no pile of the container moved");
        Assert.IsFalse(owner.QueryNpcHasGoldPile("smith"));
        Assert.IsFalse(owner.IsItemDestroyed("gold-a"), "the container's piles are not destroyed");
    }

    // ARC-SCRIPT-4537 / ARC-SCRIPT-4510 for the ammunition path (the same NewNpcEntry and UnitsRefusal): hero stack "made:1" of 20 units, the record store holding the seed stack's record and the hero's.
    private static readonly SessionItemKind Bullets = new(SessionItemType.Ammo, 7059, 3301, 33301);

    private static GameSessionOwner AmmoSession(int ammoRecords)
    {
        var owner = GameSessionOwner.Create(Descriptor() with { Hero = HeroStateTests.HalfElf(), Limits = new GameSessionLimits(maxAmmoRecords: ammoRecords) }).Owner!;
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, new(
            [new("a", SessionHolderKind.Npc, false, true, [], ["arrows"]), new("b", SessionHolderKind.Npc, false, true, [], []), new("c", SessionHolderKind.Npc, false, true, [], ["slugs"])],
            [new("arrows", InventoryStateTests.Facts(SessionItemType.Ammo, 3301, quantity: 30) with { AmmoType = 1 }, null), new("slugs", InventoryStateTests.Facts(SessionItemType.Ammo, 3302, quantity: 9) with { AmmoType = 2 }, null)])).Failure);
        owner.AttachHolderCells(_ => new CellCoord(100, 200));
        Assert.AreEqual("made:1", owner.TakeAmmoFromNpc(owner.Version, "a", "arrows", 20, Bullets, Accept).Item);
        return owner;
    }

    [TestMethod]
    public void A_new_ammunition_stack_keeps_its_units_when_the_get_script_fills_the_record_store()
    {
        using var owner = AmmoSession(3);
        owner.AttachItemScripts(prototype => prototype == Bullets.Prototype ? new SessionPrototypeScript[] { new(SessionScriptPoint.Get, GetScript, 0, 0) } : null);
        var host = new GetHost(owner, () => owner.SpendAmmo(owner.Version, new("c"), 2, 1));
        var given = owner.GiveAmmoToNpc(owner.Version, "b", "made:1", 5, Bullets, Accept, host);
        Assert.IsTrue(host.Probed, "the get script ran");
        Assert.AreEqual((GameSessionDisposition.Changed, "made:2"), (given.Disposition, given.Item));
        Assert.AreEqual((15, 5), (owner.QueryAmmo("made:1")!.Value.Units, owner.QueryAmmo("made:2")!.Value.Units), "the new stack holds its units");
    }

    [TestMethod]
    public void An_ammunition_move_whose_source_insert_item_script_fills_the_record_store_is_refused_with_the_units_in_the_source()
    {
        using var owner = AmmoSession(3);
        owner.AttachItemScripts(prototype => prototype == Bullets.Prototype ? new SessionPrototypeScript[] { new(SessionScriptPoint.InsertItem, GetScript, 0, 0) } : null);
        var host = new GetHost(owner, () => owner.SpendAmmo(owner.Version, new("c"), 2, 1), SessionScriptPoint.InsertItem);
        var given = owner.GiveAmmoToNpc(owner.Version, "b", "made:1", 5, Bullets, Accept, host);
        Assert.IsTrue(host.Probed, "the insert-item script ran");
        Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.BudgetExceeded, 20), (given.Disposition, given.Failure, owner.QueryAmmo("made:1")!.Value.Units));
        Assert.AreEqual(0, owner.QueryPlacedItems().Count);
    }

    // ARC-SCRIPT-4547 (ledger IAT32): the emptied source's remove-item (28) script runs inside the source's change, before the destination's pile is made; when it fills the record store (a seed source has no record of its own to free) the new pile's
    // record is held from before the change, so the coins are kept and the script's own pile is the one the full store refuses. "alsoGet" gives the new pile its get script too (the refusal after it was the loss of the coins).
    private static readonly SessionItemKind SeedGold = new(SessionItemType.Gold, 3200, 3200, 33200);

    private static GameSessionOwner SeedPileSession(int records, bool alsoGet)
    {
        var owner = GameSessionOwner.Create(Descriptor() with { Hero = HeroStateTests.HalfElf(), Limits = new GameSessionLimits(maxGoldRecords: records) }).Owner!;
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, new(
            [new("a", SessionHolderKind.Npc, false, true, [], ["gold-a"]), new("b", SessionHolderKind.Npc, false, true, [], []), new("c", SessionHolderKind.Npc, false, true, [], [])],
            [new("gold-a", InventoryStateTests.Facts(SessionItemType.Gold, 3200, quantity: 100, scripts: SessionScriptPoint.RemoveItem), null)])).Failure);
        owner.AttachHolderCells(_ => new CellCoord(100, 200));
        if (alsoGet) owner.AttachItemScripts(prototype => prototype == SeedGold.Prototype ? new SessionPrototypeScript[] { new(SessionScriptPoint.Get, GetScript, 0, 0) } : null);
        return owner;
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void A_pile_move_that_empties_a_seed_source_keeps_the_coins_when_its_remove_item_script_fills_the_record_store(bool alsoGet)
    {
        using var owner = SeedPileSession(1, alsoGet);
        var host = new GetHost(owner, () => FillStore(owner), SessionScriptPoint.RemoveItem, alsoGet ? SessionScriptPoint.Get : null);
        var moved = owner.MoveGoldBetweenNpcs(owner.Version, "a", "b", 100, SeedGold, Accept, host);
        Assert.IsTrue(host.Probed, "the remove-item script ran");
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (moved.Disposition, moved.Failure));
        Assert.AreEqual((0, 100), (owner.QueryNpcGold("a") ?? 0, owner.QueryNpcGold("b") ?? 0), "the new pile holds every coin");
        Assert.IsFalse(owner.QueryNpcHasGoldPile("c"), "the store was held for the new pile, so the script's pile is the one refused");
        Assert.AreEqual(1, owner.Capture().Inventory.Piles.Count, "the store stays within its limit");
        var next = owner.GiveGoldToNpcFromNothing(owner.Version, "c", 5, OtherGold, Accept);
        Assert.AreEqual(GameSessionFailure.BudgetExceeded, next.Failure, "the held slot does not outlive the move");
    }

    [TestMethod]
    public void A_gift_of_all_the_heros_coins_keeps_them_when_the_hero_pile_remove_item_script_fills_the_record_store()
    {
        using var owner = Session(1);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.GiveGoldToHero(owner.Version, 500).Disposition);
        ScriptGold(owner, SessionScriptPoint.RemoveItem);
        var host = new GetHost(owner, () => FillStore(owner), SessionScriptPoint.RemoveItem);
        var coins = owner.QueryGold();
        var given = owner.GiveGoldToNpc(owner.Version, "b", coins, SessionHeroGrid.GoldKind, Accept, host);
        Assert.IsTrue(host.Probed, "the remove-item script ran");
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None, 0, coins), (given.Disposition, given.Failure, owner.QueryGold(), owner.QueryNpcGold("b") ?? 0));
        Assert.IsFalse(owner.QueryNpcHasGoldPile("c"));
        Assert.AreEqual(1, owner.Capture().Inventory.Piles.Count);
    }

    [TestMethod]
    public void A_barter_opening_keeps_the_containers_coins_when_a_piles_remove_item_script_fills_the_record_store()
    {
        using var owner = GameSessionOwner.Create(Descriptor() with { Hero = HeroStateTests.HalfElf(), Limits = new GameSessionLimits(maxGoldRecords: 1) }).Owner!;
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, new(
            [new("smith", SessionHolderKind.Npc, false, true, [], []), new("chest", SessionHolderKind.Container, false, false, [], ["gold-a", "gold-b"]), new("c", SessionHolderKind.Npc, false, true, [], [])],
            [new("gold-a", InventoryStateTests.Facts(SessionItemType.Gold, 3200, quantity: 30, scripts: SessionScriptPoint.RemoveItem), null), new("gold-b", InventoryStateTests.Facts(SessionItemType.Gold, 3200, quantity: 12), null)])).Failure);
        owner.AttachHolderCells(holder => new CellCoord(100, 200));
        var host = new GetHost(owner, () => FillStore(owner), SessionScriptPoint.RemoveItem);
        var opened = owner.OpenBarter(owner.Version, "smith", "chest", identify: false, SeedGold, Accept, host);
        Assert.IsTrue(host.Probed, "the remove-item script ran");
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None, 42), (opened.Disposition, opened.Failure, opened.Coins));
        Assert.AreEqual(42, owner.QueryNpcGold("smith") ?? 0, "the merchant's new pile holds every coin of the container");
        Assert.IsFalse(owner.QueryNpcHasGoldPile("c"));
        Assert.AreEqual(1, owner.Capture().Inventory.Piles.Count);
    }

    [TestMethod]
    public void An_ammunition_move_that_empties_a_seed_stack_keeps_the_units_when_its_remove_item_script_fills_the_record_store()
    {
        var owner = GameSessionOwner.Create(Descriptor() with { Hero = HeroStateTests.HalfElf(), Limits = new GameSessionLimits(maxAmmoRecords: 1) }).Owner!;
        using var _ = owner;
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, new(
            [new("a", SessionHolderKind.Npc, false, true, [], ["arrows"]), new("c", SessionHolderKind.Npc, false, true, [], ["slugs"])],
            [new("arrows", InventoryStateTests.Facts(SessionItemType.Ammo, 3301, quantity: 30, scripts: SessionScriptPoint.RemoveItem) with { AmmoType = 1 }, null), new("slugs", InventoryStateTests.Facts(SessionItemType.Ammo, 3302, quantity: 9) with { AmmoType = 2 }, null)])).Failure);
        owner.AttachHolderCells(_ => new CellCoord(100, 200));
        var host = new GetHost(owner, () => owner.SpendAmmo(owner.Version, new("c"), 2, 1), SessionScriptPoint.RemoveItem);
        var taken = owner.TakeAmmoFromNpc(owner.Version, "a", "arrows", 30, Bullets, Accept, host);
        Assert.IsTrue(host.Probed, "the remove-item script ran");
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None, "made:1"), (taken.Disposition, taken.Failure, taken.Item));
        Assert.AreEqual(30, owner.QueryAmmo("made:1")!.Value.Units, "the new stack holds its units");
        Assert.AreEqual(1, owner.Capture().Inventory.Ammo.Count, "the store stays within its limit");
    }
}
