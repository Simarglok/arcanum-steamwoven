using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.InsertItemScriptTests;
using static Arcanum.Session.Tests.InventoryStateTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

// An item with an insert-item script (point 21) enters a junk pile as any other item and its script runs there with the pile as the triggerer (0x466EF0 → 0x466640, 0x4617F0 → 0x461810 → 0x466640, ledger R5774-1).
// Synthetic seed, invented script: it schedules a call that names the triggerer and the attachee, and prints a line.
[TestClass]
public sealed class JunkPileInsertScriptTests
{
    private const int InsertScript = 721, RemoveScript = 722, Callee = 723;
    private static readonly CellCoord There = new(120, 210);
    private static readonly SessionInsertCheck Accept = _ => SessionInsertVerdict.Accepted;
    private static readonly SessionItemKind GoldPile = new(SessionItemType.Gold, 9076, 3200, 33200);
    private static readonly (byte, int) TriggererObject = ((byte)ScrFocusKind.Triggerer, 0), AttacheeObject = ((byte)ScrFocusKind.Attachee, 0);

    // A chest and a junk pile of the map's data, which the session holds as containers.
    private static readonly SessionSeedHolder[] Holders =
        [new("chest", SessionHolderKind.Container, false, false, [], []), new("heap", SessionHolderKind.Container, false, false, [], []) { JunkPile = true }];

    private static SessionItemFacts Coins(int count, params int[] scripts) => Facts(SessionItemType.Gold, GoldPile.Prototype, scripts: scripts) with { Kind = GoldPile, Quantity = count };

    // The hero holds the idol (scripted) and the cup; the rune (scripted) lies on the tile when asked for.
    private static (GameSessionOwner Owner, RemoveItemScriptTests.Host Host, List<string> Lines) Hero(bool rune = false, bool gold = false, bool standing = true, int[]? idol = null)
    {
        var owner = HeroStateTests.CreateWith(HeroStateTests.HalfElf());
        List<SessionSeedItem> items =
        [
            new("idol", Facts(SessionItemType.Generic, 5650, scripts: idol ?? [SessionScriptPoint.InsertItem]), new CellCoord(90, 200)),
            new("cup", Facts(SessionItemType.Generic, 5651), new CellCoord(91, 200)),
        ];
        if (rune) items.Add(new("rune", Facts(SessionItemType.Generic, 5652, scripts: SessionScriptPoint.InsertItem), There));
        if (gold) items.AddRange([new("coins", Coins(40), There), new("hoard", Coins(5, SessionScriptPoint.InsertItem), There)]);
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, new(Holders, items)).Failure);
        var host = new RemoveItemScriptTests.Host(owner);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.PickUpItem(owner.Version, "cup", Accept, host).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.PickUpItem(owner.Version, "idol", Accept, host).Disposition);
        foreach (var item in new[] { "idol", "rune", "hoard" }) host.Slots[(item, SessionScriptPoint.InsertItem)] = InsertScript;
        host.Slots[("idol", SessionScriptPoint.RemoveItem)] = RemoveScript;
        host.Programs[InsertScript] = Program(C(ScrCatalogue.Action.CallScriptIn, (Number, Callee), (Number, 1), TriggererObject, AttacheeObject, (Number, 15)),
            C(ScrCatalogue.Action.PrintLine, (Number, 1), (Number, 0)), C(ScrCatalogue.Action.ReturnSkipDefault));
        host.Programs[RemoveScript] = Program(C(ScrCatalogue.Action.PrintLine, (Number, 2), (Number, 0)), C(ScrCatalogue.Action.ReturnSkipDefault));
        var lines = new List<string>();
        if (standing) owner.StandingItemScripts = () => host;
        owner.ItemRunOutput = (messages, _) => lines.AddRange(messages.Select(message => message.Text));
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ApplyChanges(owner.Version, Start with { Cell = There }, []).Disposition);
        return (owner, host, lines);
    }

    private static InventoryMutationResult Drop(GameSessionOwner owner, string item, ISessionItemScriptHost? host = null, int[]? points = null)
    {
        var kind = owner.QueryPcInventory().Single(held => held.Entity == item).Kind;
        var dropped = owner.DropHeroItem(owner.Version, item, new(kind, false, points ?? []), host);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (dropped.Disposition, dropped.Failure));
        return dropped;
    }

    private static string Piled(GameSessionOwner owner) => string.Join(" ", owner.QueryJunkPiles().Single().Items.Select(item => item.Entity));

    // Each run left one call that names who triggered it and on what.
    private static string Runs(GameSessionOwner owner) => string.Join(" ", owner.QueryScriptCalls().Select(call => $"{call.Call.Attachee?.Entity}@{call.Call.Triggerer?.Entity}"));

    [TestMethod]
    public void A_dropped_item_makes_a_new_pile_and_its_script_runs_once_with_the_pile_as_the_triggerer()
    {
        var (owner, _, lines) = Hero();
        using var _ = owner;
        Drop(owner, "cup");
        Drop(owner, "idol");
        Assert.AreEqual(("cup idol", "idol@junk:1", 1), (Piled(owner), Runs(owner), lines.Count));
        Assert.AreEqual(2, owner.QueryItemDecays().Count, "it decays as the others");
    }

    [TestMethod]
    public void A_dropped_item_joins_the_pile_that_lies_there_and_its_script_runs_once()
    {
        var (owner, _, lines) = Hero();
        using var _ = owner;
        owner.PlaceHeroItem("kit:2", There);
        owner.PlaceHeroItem("kit:3", There);
        Drop(owner, "idol");
        Assert.AreEqual(("kit:2 kit:3 idol", "idol@junk:1", 1), (Piled(owner), Runs(owner), lines.Count));
        Drop(owner, "cup");
        Assert.AreEqual(1, lines.Count, "what enters later runs nothing of the idol's");
    }

    [TestMethod]
    public void A_lone_item_lies_loose_and_runs_nothing_until_a_drop_sweeps_it_into_a_new_pile()
    {
        var (owner, _, lines) = Hero();
        using var _ = owner;
        Drop(owner, "idol");
        Assert.AreEqual((0, 0), (owner.QueryJunkPiles().Count, lines.Count));
        Drop(owner, "cup");
        Assert.AreEqual(("idol cup", "idol@junk:1", 1), (Piled(owner), Runs(owner), lines.Count));
    }

    [TestMethod]
    public void The_scripts_of_swept_items_run_before_the_dropped_item_s()
    {
        var (owner, _, lines) = Hero(rune: true);
        using var _ = owner;
        Drop(owner, "idol");
        Assert.AreEqual(("rune idol", "rune@junk:1 idol@junk:1", 2), (Piled(owner), Runs(owner), lines.Count));
    }

    [TestMethod]
    public void The_remove_item_script_runs_before_the_item_enters_the_pile_and_its_insert_item_script_after()
    {
        var (owner, host, lines) = Hero(idol: [SessionScriptPoint.InsertItem, SessionScriptPoint.RemoveItem]);
        using var _ = owner;
        Drop(owner, "cup");
        var asked = new List<bool>();
        host.OnScript = () => asked.Add(owner.QueryJunkPiles().Any());
        var dropped = Drop(owner, "idol", host, [SessionScriptPoint.RemoveItem]);
        CollectionAssert.AreEqual(new[] { false, true }, asked.Distinct().ToArray(), "no pile stands while the item leaves the hero (0x466E00), then it is placed (0x466E50)");
        Assert.AreEqual((1, 1, "cup idol"), (dropped.Messages.Count, lines.Count, Piled(owner)));
    }

    [TestMethod]
    public void A_scripted_gold_pile_merges_as_other_gold_and_its_script_runs_before_it_is_destroyed()
    {
        var (owner, host, lines) = Hero(gold: true);
        using var _ = owner;
        var gone = new List<bool>();
        host.OnScript = () => gone.Add(owner.IsItemDestroyed("hoard"));
        Drop(owner, "cup");
        Assert.AreEqual(("coins cup", "hoard@junk:1", 1), (Piled(owner), Runs(owner), lines.Count));
        CollectionAssert.AreEqual(new[] { false }, gone.Distinct().ToArray(), "the script runs on a stack that still is");
        Assert.IsTrue(owner.IsItemDestroyed("hoard"));
        Assert.AreEqual(45, owner.QueryMapInventory(Exterior)!.JunkPiles.Single().Items.Single(item => item.Entity == "coins").Facts.Quantity);
    }

    [TestMethod]
    public void A_script_the_session_cannot_run_leaves_the_item_in_the_pile_and_refuses_nothing()
    {
        foreach (var way in new[] { "no host", "a command no host applies" })
        {
            var (owner, host, lines) = Hero(rune: true, gold: true, standing: way != "no host");
            using var _ = owner;
            host.Programs[InsertScript] = Program(C(ScrCatalogue.Action.Destroy, AttacheeObject), C(ScrCatalogue.Action.ReturnRunDefault));
            Drop(owner, "idol");
            Assert.AreEqual(("rune coins idol", 0), (Piled(owner), lines.Count), way);
            Assert.IsFalse(owner.IsItemDestroyed("idol") || owner.IsItemDestroyed("rune"), way);
            Assert.IsTrue(owner.IsItemDestroyed("hoard"), way);
            Assert.AreEqual(GameSessionFailure.None, owner.LootItem(owner.Version, "junk:1", "rune", Accept, new RemoveItemScriptTests.Host(owner)).Failure, $"{way}: the item can be taken out again");
        }
    }

    [TestMethod]
    public void A_script_that_takes_the_item_away_leaves_no_decay_and_no_item_behind()
    {
        var (owner, host, _) = Hero(rune: true);
        using var _ = owner;
        var ran = false;
        // The first of the two scripts destroys the item that is dropped, as a line of it could: its own script then has no item to run on.
        host.OnScript = () => { if (!ran) { ran = true; owner.DestroyObject("idol"); } };
        Drop(owner, "idol");
        Assert.AreEqual("rune@junk:1", Runs(owner));
        Assert.IsTrue(owner.IsItemDestroyed("idol"));
        CollectionAssert.AreEqual(new[] { "rune" }, owner.QueryItemDecays().Select(decay => decay.Entity).ToArray());
        Assert.AreEqual((0, "rune"), (owner.QueryJunkPiles().Count, owner.QueryMapInventory(Exterior)!.Ground.Single().Item.Entity), "the pile of one dissolved (JP4)");
    }

    [TestMethod]
    public void An_item_given_to_a_pile_of_the_map_decays_unless_its_own_script_destroys_or_moves_it()
    {
        foreach (var way in new[] { "stays", "destroyed", "to the hero" })
        {
            var (owner, host, _) = Hero();
            using var _ = owner;
            var kind = owner.QueryPcInventory().Single(held => held.Entity == "idol").Kind;
            var ran = 0;
            host.OnScript = () =>
            {
                if (ran++ > 0) return;
                if (way == "destroyed") owner.DestroyObject("idol");
                if (way == "to the hero") Assert.AreEqual(GameSessionFailure.None, owner.TransferNamedItem(owner.Version, "heap", null, kind.Name, Accept, host).Failure);
            };
            Assert.AreEqual(GameSessionFailure.None, owner.GiveItemToContainer(owner.Version, "heap", "idol", Accept, scripts: host).Failure, way);
            Assert.AreEqual((way == "stays" ? "idol" : "", way == "to the hero"), (Holds("heap"), owner.QueryPcInventory().Any(held => held.Entity == "idol")), way);
            Assert.IsTrue(ran > 0, way);
            Assert.AreEqual(way == "stays" ? "idol" : "", string.Join(" ", owner.QueryItemDecays().Select(decay => decay.Entity)), way);
            // The rule itself, not only its caller: no event for what lies in no pile, nor for what a chest holds.
            Assert.AreEqual(GameSessionFailure.None, owner.GiveItemToContainer(owner.Version, "chest", "cup", Accept).Failure, way);
            owner.ScheduleDecay("idol", Exterior);
            owner.ScheduleDecay("cup", Exterior);
            Assert.AreEqual(way == "stays" ? "idol" : "", string.Join(" ", owner.QueryItemDecays().Select(decay => decay.Entity)), way);
            string Holds(string holder) => string.Join(" ", owner.QueryHolderItems(holder)!.Select(item => item.Entity));
        }
    }

    [TestMethod]
    public void An_item_given_to_the_pile_in_the_loot_window_runs_its_script_there()
    {
        var (owner, host, lines) = Hero();
        using var _ = owner;
        owner.PlaceHeroItem("kit:2", There);
        owner.PlaceHeroItem("kit:3", There);
        var kind = owner.QueryPcInventory().Single(held => held.Entity == "idol").Kind;
        Assert.AreEqual(GameSessionFailure.None, owner.DropHeroItem(owner.Version, "idol", new(kind, false, [SessionScriptPoint.InsertItem]), host, intoPile: "junk:1").Failure);
        Assert.AreEqual(("kit:2 kit:3 idol", "idol@junk:1", 1), (Piled(owner), Runs(owner), lines.Count));
    }

    [TestMethod]
    public void The_item_released_by_a_dissolving_pile_runs_its_script_again_only_when_it_enters_another_pile()
    {
        var (owner, host, lines) = Hero();
        using var _ = owner;
        Drop(owner, "cup");
        Drop(owner, "idol");
        Assert.AreEqual(GameSessionFailure.None, owner.LootItem(owner.Version, "junk:1", "cup", Accept, host).Failure);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.CloseJunkPile(owner.Version, "junk:1").Disposition);
        Assert.AreEqual((0, 1), (owner.QueryJunkPiles().Count, lines.Count), "it lies loose again: no insertion");
        Drop(owner, "cup");
        Assert.AreEqual(("idol cup", 2), (Piled(owner), lines.Count), "swept into a new pile it runs once more");
    }

    [TestMethod]
    public void Coins_that_wait_for_their_script_are_lost_in_no_other_pile_the_script_leads_to()
    {
        var (owner, host, _) = Hero(rune: true, gold: true);
        using var _ = owner;
        var ran = false;
        // The rune's script destroys the rune, so the pile dissolves and drops the coins again while the scripted hoard, whose coins they took, still waits for its own script.
        host.OnScript = () => { if (!ran) { ran = true; owner.DestroyObject("rune"); } };
        Assert.AreEqual(GameSessionDisposition.Changed, owner.DropHeroGold(owner.Version, 10, GoldPile).Disposition);
        var view = owner.QueryMapInventory(Exterior)!;
        Assert.AreEqual(55, view.Ground.Select(lying => lying.Item).Concat(view.JunkPiles.SelectMany(pile => pile.Items)).Sum(item => item.Facts.Quantity ?? 0), "40, 5 and the 10 dropped");
        Assert.AreEqual((375, true), (owner.QueryGold(), owner.IsItemDestroyed("hoard")));
    }

    [TestMethod]
    public void An_item_of_a_destroyed_or_broken_container_that_a_script_destroyed_before_its_turn_is_not_laid_down()
    {
        foreach (var broken in new[] { false, true })
        {
            using var owner = HeroStateTests.CreateWith(HeroStateTests.HalfElf());
            SessionItemFacts Kept(int prototype, params int[] scripts) => Facts(SessionItemType.Generic, prototype, scripts: scripts) with { Invulnerable = true };
            Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, new([new("crate", SessionHolderKind.Container, false, false, [], ["a", "b", "c"])],
                [new("a", Kept(5650), null), new("b", Kept(5651, SessionScriptPoint.InsertItem), null), new("c", Kept(5652), null)])).Failure);
            var host = new RemoveItemScriptTests.Host(owner);
            host.Slots[("b", SessionScriptPoint.InsertItem)] = InsertScript;
            host.Programs[InsertScript] = Program(C(ScrCatalogue.Action.ReturnRunDefault));
            host.OnScript = () => { if (!owner.IsItemDestroyed("a")) owner.DestroyObject("a"); };
            owner.StandingItemScripts = () => host;
            var done = broken ? owner.DamageObject(owner.Version, ObjectDamageStateTests.Target("crate", Arcanum.Simulation.Combat.DamageableObjectKind.Container, with: b => b with { Cell = There }), 1000).Disposition : owner.DestroyMapContainer(owner.Version, Exterior, "crate", There, junkPile: false).Disposition;
            Assert.AreEqual(GameSessionDisposition.Changed, done);
            Assert.AreEqual((true, "c b"), (owner.IsItemDestroyed("a"), Piled(owner)), broken ? "broken" : "destroyed");
        }
    }
}
