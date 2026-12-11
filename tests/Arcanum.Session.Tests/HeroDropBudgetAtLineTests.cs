using Arcanum.Data.Scripts;
using Arcanum.Scripting.Dialog;
using Arcanum.Scripting.Scr;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.InsertItemScriptTests;
using static Arcanum.Session.Tests.InventoryStateTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

// ARC-SCRIPT-4518 (ledger IAT41; exe 0x464830, 0x4658E0, 0x578EA0): over a host that applies at a line the hero's whole gold pile or ammunition stack drop runs remove-item (28) at its lines first; a line that fills the hero's list leaves no room for the
// new pile or stack. The original has no such limit and loses no units, so the units stay in the source (the pile or stack is not deleted). Synthetic seeds, invented script numbers.
[TestClass]
public sealed class HeroDropBudgetAtLineTests
{
    private static readonly SessionInsertCheck Accept = _ => SessionInsertVerdict.Accepted;
    private static readonly SessionItemKind GoldPile = new(SessionItemType.Gold, 9076, 3200, 33200);
    private static readonly SessionItemKind Bullets = new(SessionItemType.Ammo, 7059, 3301, 33301);
    private static readonly SessionItemKind Trinket = new(SessionItemType.Generic, 2120, 1, 2);

    private static GameSessionOwner Hero(int heldLimit, bool ammo, bool scripted = true)
    {
        var owner = HeroStateTests.CreateWith(HeroStateTests.HalfElf(), new GameSessionLimits(maxPcItems: heldLimit));
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, Seed()).Failure);
        if (ammo)
        {
            var npcStack = owner.AddItemToNpc(owner.Version, "virgil", Bullets, Accept, (1, 30)).Item!;
            Assert.AreEqual("made:2", owner.TakeAmmoFromNpc(owner.Version, "virgil", npcStack, 30, Bullets, Accept).Item);
        }
        if (scripted) owner.AttachItemScripts(prototype => prototype == SessionHeroGrid.GoldPrototype || prototype == Bullets.Prototype ? new SessionPrototypeScript[] { new(SessionScriptPoint.RemoveItem, 701, 0, 0) } : null);
        return owner;
    }

    // The smallest list limit the hero fits in: the drop's own budget check passes with no scripts.
    private static int FittingLimit(bool ammo)
    {
        var last = "";
        for (var limit = 1; limit < 60; limit++)
        {
            try
            {
                using var probe = Hero(limit, ammo, false);
                var done = ammo ? probe.DropHeroAmmo(probe.Version, "made:2", 30, Bullets) : probe.DropHeroGold(probe.Version, 385, GoldPile);
                if (done.Failure == GameSessionFailure.None) return limit;
                last = done.Failure.ToString();
            }
            catch (AssertFailedException) { /* the limit is too small to build the hero */ }
        }
        throw new InvalidOperationException("no fitting limit " + last);
    }

    // The removal script prints a line; the host's answer to it fills the hero's list, as a line that made an item would (the lines apply in order, ledger IAT41).
    private sealed class FillingHost : ISessionItemScriptHost
    {
        private readonly NpcThrowScriptTests.Host _inner;
        private readonly GameSessionOwner _owner;
        public FillingHost(GameSessionOwner owner)
        {
            _owner = owner;
            _inner = new(owner) { AtLine = true };
            _inner.Programs[701] = Program(C(ScrCatalogue.Action.PrintLine, (Number, 1), (Number, 6)), C(ScrCatalogue.Action.ReturnRunDefault));
        }
        public bool Filled { get; private set; }
        public SessionPrintedLine PrintedLine(int script, int line)
        {
            if (!Filled)
            {
                Filled = true;
                Assert.AreEqual(GameSessionFailure.None, _owner.CreateItemForHero(_owner.Version, Trinket, Accept).Failure, "the line's item fills the list");
            }
            return _inner.PrintedLine(script, line);
        }
        public SessionPrintedLine PrintedLineForNpc(int script, int line) => _inner.PrintedLineForNpc(script, line);
        public bool AppliesAtLine(int map) => _inner.AppliesAtLine(map);
        public ScrSlot? Slot(ScrObjectRef attachee, int point) => _inner.Slot(attachee, point);
        public ScrScriptLookup Script(int number) => _inner.Script(number);
        public bool GlobalFlag(int index) => _inner.GlobalFlag(index);
        public int StoryState() => _inner.StoryState();
        public bool IsMonsterGenerator(ScrObjectRef attachee) => _inner.IsMonsterGenerator(attachee);
        public ScrDialogState DialogState(ScrObjectRef attachee) => _inner.DialogState(attachee);
        public ScrTrapCheck CheckTrapBeforeUse(ScrObjectRef triggerer, ScrObjectRef attachee) => _inner.CheckTrapBeforeUse(triggerer, attachee);
        public bool IsTrapObject(ScrObjectRef attachee) => _inner.IsTrapObject(attachee);
        public ScrObjectRef? Player() => _inner.Player();
        public ScrObjectRef? Leader(ScrObjectRef critter) => _inner.Leader(critter);
        public bool IsJilted(ScrObjectRef critter) => _inner.IsJilted(critter);
        public bool IsPc(ScrObjectRef critter) => _inner.IsPc(critter);
    }

    [TestMethod]
    public void A_whole_gold_pile_drop_whose_list_fills_at_its_removal_line_keeps_the_coins()
    {
        var limit = FittingLimit(false);
        using var owner = Hero(limit, false);
        var host = new FillingHost(owner);
        var dropped = owner.DropHeroGold(owner.Version, 385, GoldPile, host);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.BudgetExceeded), (dropped.Disposition, dropped.Failure));
        Assert.AreEqual(385, owner.QueryGold(), "the coins stay in the hero's pile");
        Assert.IsFalse(owner.QueryPlacedItems().Any(placed => placed.Kind == GoldPile), "no new pile");
    }

    [TestMethod]
    public void A_whole_ammunition_stack_drop_whose_list_fills_at_its_removal_line_keeps_the_stack()
    {
        var limit = FittingLimit(true);
        using var owner = Hero(limit, true);
        var host = new FillingHost(owner);
        var dropped = owner.DropHeroAmmo(owner.Version, "made:2", 30, Bullets, host);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.BudgetExceeded), (dropped.Disposition, dropped.Failure));
        Assert.IsFalse(owner.IsItemDestroyed("made:2"));
        Assert.AreEqual(30, owner.QueryAmmo("made:2")!.Value.Units, "the units stay in the hero's stack");
        Assert.IsFalse(owner.QueryPlacedItems().Any(placed => placed.Kind == Bullets), "no new stack");
    }
}
