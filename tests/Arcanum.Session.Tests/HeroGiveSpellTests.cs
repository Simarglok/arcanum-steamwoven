using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Magic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.HeroStateTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

// The item spells of a worn item the hero sells or hands away (ledger R6414-1: the transfer 0x461CA0 tests neither side) over the synthetic seed of InventoryStateTests.
[TestClass]
public sealed class HeroGiveSpellTests
{
    private const string Coat = "kit:2", Merchant = "merchant";
    private static readonly SessionInsertCheck Accept = _ => SessionInsertVerdict.Accepted;

    private sealed class Steps(GameSessionOwner owner) : ISessionItemTriggers
    {
        public List<string> Calls { get; } = [];
        public Action<string>? Ran { get; init; }
        public bool Supports(string item) => true;
        private SessionItemTriggerResult Note(string step, string item, string holder)
        {
            Calls.Add($"{step} {item} {holder} worn={owner.QueryEquipment().Worn.Any(worn => worn.Entity == item)}");
            Ran?.Invoke(step);
            return SessionItemTriggerResult.None;
        }
        public SessionItemTriggerResult Fire(uint eventMask, string item, string holder, string? other = null, SpellLocation tile = default, string? runOther = null) => Note("fire", item, holder);
        public SessionItemTriggerResult Withdraw(uint eventMask, string item, string holder) => Note(eventMask == ItemSpellTriggerRules.Unwear ? "unwear" : "drop", item, holder);
        public SessionItemTriggerResult Remove(string item, string holder) => Note("remove", item, holder);
        public SessionItemTriggerResult EndRuns(string item, string holder) => Note("end", item, holder);
    }

    private static readonly string[] WornSteps = [$"end {Coat} {SessionSpellCaster.Hero} worn=True", $"unwear {Coat} {SessionSpellCaster.Hero} worn=True", $"drop {Coat} {SessionSpellCaster.Hero} worn=False"];

    private static readonly EquipmentItem Vest = new() { Kind = EquipmentItemKind.Armor, Armor = new EquipmentArmor { Coverage = ArmorCoverage.Torso, Sizes = ArmorSizes.Medium } };

    private static GameSessionOwner Wearing(out Steps steps, Action<GameSessionOwner, string>? ran = null)
    {
        var owner = CreateWith(HalfElf());
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, InventoryStateTests.Seed()).Failure);
        steps = new Steps(owner) { Ran = step => ran?.Invoke(owner, step) };
        var worn = owner.Equip(owner.Version, Coat, EquipmentSlot.Armor, new(Kit[1].Kind, [], true, Vest), (_, _) => true, Accept, null, steps);
        Assert.AreEqual(GameSessionDisposition.Changed, worn.Disposition, $"{worn.Failure}");
        steps.Calls.Clear();
        return owner;
    }

    private static InventoryMutationResult Sell(GameSessionOwner owner, SessionInsertCheck? check = null) => owner.BarterSell(owner.Version, Merchant, Coat, 1, 5, default, check ?? Accept);

    [TestMethod]
    public void A_worn_item_sold_out_of_the_barter_window_ends_its_runs_and_fires_its_unwear()
    {
        using var owner = Wearing(out var steps);
        Assert.AreEqual(GameSessionFailure.ItemEffectUnsupported, Sell(owner).Failure, "without executors it stays worn");
        Assert.AreEqual(0, steps.Calls.Count);
        owner.StandingItemTriggers = () => steps;
        var gold = owner.QueryGold();
        var sold = Sell(owner);
        Assert.AreEqual(GameSessionDisposition.Changed, sold.Disposition, $"{sold.Failure}");
        CollectionAssert.AreEqual(WornSteps, steps.Calls, string.Join(", ", steps.Calls));
        Assert.AreEqual((3, gold + 5, 0), (sold.ItemSpells.Count, owner.QueryGold(), owner.QueryEquipment().Worn.Count));
        Assert.AreEqual(owner.Version, sold.Version);
        Assert.IsTrue(owner.QueryHolderItems(Merchant)!.Any(held => held.Entity == Coat));
    }

    [TestMethod]
    public void A_hand_over_makes_the_same_steps_through_the_callers_executors()
    {
        using var owner = Wearing(out var steps);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.GiveItemToNpc(owner.Version, Merchant, Coat, Accept, steps).Disposition);
        CollectionAssert.AreEqual(WornSteps, steps.Calls, string.Join(", ", steps.Calls));
    }

    // The lift of a throw is the same removal (0x466E00); its steps come after the move here.
    [TestMethod]
    public void A_worn_item_thrown_leaves_with_its_unwear_and_its_removal()
    {
        using var owner = Wearing(out var steps);
        var throwing = new SessionHeroThrow(Coat, new(Kit[1].Kind, false, []), owner.QueryActor().Cell);
        Assert.AreEqual(GameSessionFailure.ItemEffectUnsupported, owner.ThrowHeroItem(owner.Version, throwing).Failure, "without executors it stays worn");
        var thrown = owner.ThrowHeroItem(owner.Version, throwing with { ItemTriggers = steps });
        Assert.AreEqual(GameSessionDisposition.Changed, thrown.Disposition, $"{thrown.Failure}");
        CollectionAssert.AreEqual(new[] { $"unwear {Coat} {SessionSpellCaster.Hero} worn=False", $"remove {Coat} {SessionSpellCaster.Hero} worn=False" }, steps.Calls, string.Join(", ", steps.Calls));
        Assert.AreEqual(0, owner.QueryEquipment().Worn.Count);
    }

    // The dialog's refused hand-over (ledger TK2): destroyed (0x43CCA0) or taken out and laid on the NPC's cell (0x466E00, 0x466E50), both through the removal 0x467860.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void A_refused_hand_over_makes_the_steps_before_the_item_is_destroyed_or_laid_down(bool laid)
    {
        using var owner = Wearing(out var steps, (session, step) => Assert.IsTrue(session.QueryPlacedItems().Count == 0 && !session.IsItemDestroyed(Coat), step));
        var at = laid ? new Arcanum.Simulation.Movement.CellCoord(12, 34) : (Arcanum.Simulation.Movement.CellCoord?)null;
        var revision = owner.Version.Revision;
        Assert.AreEqual(GameSessionFailure.ItemEffectUnsupported, owner.SettleRefusedHandover(owner.Version, Coat, at).Failure, "without executors it stays worn");
        owner.StandingItemTriggers = () => steps;
        Assert.AreEqual(GameSessionFailure.DropTileUnfit, owner.SettleRefusedHandover(owner.Version, Coat, new(-1, 5)).Failure);
        Assert.AreEqual((0, revision), (steps.Calls.Count, owner.Version.Revision), "a refused settling runs no step");
        var settled = owner.SettleRefusedHandover(owner.Version, Coat, at);
        Assert.AreEqual(GameSessionDisposition.Changed, settled.Disposition, $"{settled.Failure}");
        CollectionAssert.AreEqual(WornSteps, steps.Calls, string.Join(", ", steps.Calls));
        Assert.AreEqual((3, 0, laid, laid ? 1 : 0), (settled.ItemSpells.Count, owner.QueryEquipment().Worn.Count, !owner.IsItemDestroyed(Coat), owner.QueryPlacedItems().Count));
        Assert.AreEqual(owner.Version, settled.Version);
    }

    [TestMethod]
    [DataRow("unwear")]
    [DataRow("drop")]
    public void A_step_that_takes_the_item_away_leaves_the_refused_hand_over_nothing_to_settle(string at)
    {
        using var owner = Wearing(out var steps, (session, step) => { if (step == at) session.DestroyObject(Coat); });
        owner.StandingItemTriggers = () => steps;
        Assert.AreEqual(GameSessionDisposition.Changed, owner.SettleRefusedHandover(owner.Version, Coat, new(12, 34)).Disposition);
        CollectionAssert.AreEqual(at == "drop" ? WornSteps : WornSteps[..2], steps.Calls, string.Join(", ", steps.Calls));
        Assert.AreEqual(0, owner.QueryPlacedItems().Count);
    }

    // A script's transfer and the loot window's give come to the same move; on the script path wield off 25 lies between the unwear and the drop, remove item 28 after it (R6414-1).
    [TestMethod]
    public void A_scripts_transfer_makes_the_steps_too()
    {
        using var owner = Wearing(out var steps);
        var host = new NoDropTransferStateTests.QuietHost(owner);
        int name = Kit[1].Kind.Name;
        Assert.AreEqual(GameSessionFailure.ItemEffectUnsupported, owner.QueryNamedItemTransfer(null, Merchant, name, host, Accept).Failure);
        owner.StandingItemTriggers = () => steps;
        Assert.AreEqual(GameSessionDisposition.Changed, owner.TransferNamedItem(owner.Version, null, Merchant, name, Accept, host).Disposition);
        CollectionAssert.AreEqual(WornSteps, steps.Calls, string.Join(", ", steps.Calls));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void The_steps_of_a_give_lie_between_its_scripts(bool container)
    {
        using var owner = CreateWith(HalfElf());
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, InventoryStateTests.Seed()).Failure);
        var log = new List<string>();
        var host = new BreakTakeOffTests.Host(log);
        var worn = owner.Equip(owner.Version, Coat, EquipmentSlot.Armor, new(Kit[1].Kind, [SessionScriptPoint.WieldOff, SessionScriptPoint.RemoveItem], true, Vest), (_, _) => true, Accept, host, host);
        Assert.AreEqual(GameSessionDisposition.Changed, worn.Disposition, $"{worn.Failure}");
        log.Clear();
        var given = container ? owner.GiveItemToContainer(owner.Version, "chest", Coat, Accept, host, host) : owner.GiveItemToNpc(owner.Version, Merchant, Coat, Accept, host, host);
        Assert.AreEqual(GameSessionDisposition.Changed, given.Disposition, $"{given.Failure}");
        CollectionAssert.AreEqual(new[] { $"end runs {Coat}", $"unwear {Coat} {SessionEventKinds.PlayerEntity} True", $"point {SessionScriptPoint.WieldOff}", $"drop spells {Coat} {SessionEventKinds.PlayerEntity}", $"point {SessionScriptPoint.RemoveItem}" }, log, string.Join(", ", log));
    }

    [TestMethod]
    public void An_unwear_that_puts_the_item_away_leaves_the_merchants_doll_as_it_was()
    {
        Steps? quiet = null;
        using var owner = Wearing(out var steps, (session, step) =>
        {
            if (step == "unwear" && session.QueryEquipment().Worn.Count > 0 && quiet is { } host) session.Unequip(session.Version, EquipmentSlot.Armor, Accept, null, host);
        });
        quiet = new Steps(owner);
        var sold = owner.BarterSellWorn(owner.Version, Merchant, Coat, EquipmentSlot.Armor, new(Kit[1].Kind, [], true, Vest), 5, default, Accept, triggers: steps);
        Assert.AreEqual(GameSessionFailure.StaleVersion, sold.Failure);
        Assert.IsNull(owner.QueryNpcWorn(Merchant), "no record made by the ended sale");
        CollectionAssert.DoesNotContain(steps.Calls, $"fire {Coat} {Merchant} worn=False");
    }

    [TestMethod]
    public void A_refused_sale_runs_no_step()
    {
        using var owner = Wearing(out var steps);
        owner.StandingItemTriggers = () => steps;
        var revision = owner.Version.Revision;
        Assert.AreEqual(GameSessionFailure.InsertRefused, Sell(owner, _ => SessionInsertVerdict.TooHeavy).Failure);
        Assert.AreEqual((0, revision), (steps.Calls.Count, owner.Version.Revision));
    }

    [TestMethod]
    public void An_unwear_that_puts_the_item_away_ends_the_sale_unpaid()
    {
        Steps? quiet = null;
        using var owner = Wearing(out var steps, (session, step) =>
        {
            if (step == "unwear" && session.QueryEquipment().Worn.Count > 0 && quiet is { } host) Assert.AreEqual(GameSessionDisposition.Changed, session.Unequip(session.Version, EquipmentSlot.Armor, Accept, null, host).Disposition);
        });
        quiet = new Steps(owner);
        owner.StandingItemTriggers = () => steps;
        var gold = owner.QueryGold();
        Assert.AreEqual(GameSessionFailure.StaleVersion, Sell(owner).Failure);
        Assert.AreEqual(gold, owner.QueryGold());
        Assert.IsFalse(owner.QueryHolderItems(Merchant)!.Any(held => held.Entity == Coat));
    }
}
