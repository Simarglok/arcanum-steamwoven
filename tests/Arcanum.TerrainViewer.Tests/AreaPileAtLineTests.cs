using Arcanum.Data.Scripts;
using Arcanum.Session;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>ARC-SCRIPT-4449 (ledger IAT22, IAT26; exe 0x464830, 0x4658E0): the gold pile moves and the hero's fresh gold pile with the shown map's use host answering. The original runs the source pile's insert-item (21) before the pile is changed, then destroys an
/// emptied pile (its remove-item 28 runs once it left the holder); the new pile of a hero without gold runs its get (4) before the insert check and its insert-item (21) after the coins are in. Every effect group applies at its line, in action order, and a later
/// script reads what an earlier one did. On main the runs were planned: the earlier adjust was collected and the later read of it was refused.</summary>
public sealed partial class AreaWorldObjectScriptTests
{
    private static GameSessionOwner HeroWithGold(int gold)
    {
        var session = HeroAt(HeroAlignmentStart);
        Assert.AreEqual(GameSessionDisposition.Changed, session.TakeHeroGold(session.Version, session.QueryGold()).Disposition);
        if (gold > 0) Assert.AreEqual(GameSessionDisposition.Changed, session.GiveGoldToHero(session.Version, gold).Disposition);
        return session;
    }

    // An NPC with a made gold pile of the given coins (made before the pile scripts attach), and the pile's prototype scripts.
    private static (AreaItemScriptHost Items, string Npc) GoldNpcWith(GameSessionOwner session, ScriptContent content, int npcCoins, (int Point, int Script)[] pile)
    {
        AreaUseScriptHost host = null!;
        var items = new AreaItemScriptHost(session, [], content, shownScripts: () => host);
        host = new AreaUseScriptHost(session, 1, [], [], content, World()) { ItemScripts = items };
        Assert.AreEqual(GameSessionDisposition.Changed, session.AttachMapInventory(new(1), new SessionMapInventorySeed([new SessionSeedHolder("npc", SessionHolderKind.Npc, false, false, [], [])], [])).Disposition);
        if (npcCoins > 0) Assert.AreEqual(GameSessionDisposition.Changed, session.GiveGoldToNpcFromNothing(session.Version, "npc", npcCoins, SessionHeroGrid.GoldKind, AcceptInsert).Disposition);
        session.AttachItemScripts(prototype => prototype == SessionHeroGrid.GoldKind.Prototype ? [.. pile.Select(s => new SessionPrototypeScript(s.Point, s.Script, 0, 0))] : null);
        return (items, "npc");
    }

    [TestMethod]
    public void A_whole_gold_pile_given_runs_its_insert_item_before_the_move_and_its_remove_item_after_it_each_at_its_line()
    {
        WithContent(content =>
        {
            using var session = HeroWithGold(500);
            var (items, npc) = GoldNpcWith(session, content, 100, [(SessionScriptPoint.InsertItem, 961), (SessionScriptPoint.RemoveItem, 962)]);
            var given = session.GiveGoldToNpc(session.Version, npc, 500, SessionHeroGrid.GoldKind, AcceptInsert, items);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (given.Disposition, given.Failure));
            Assert.AreEqual(HeroAlignmentStart - 100, session.QueryHeroStoredStat(19), "the insert-item run adjusted at its line");
            Assert.IsTrue(items.GlobalFlag(AtLineFlag), "the remove-item run read the alignment the insert-item run had applied");
            Assert.AreEqual(0, session.QueryGold(), "the pile left the hero");
            Assert.AreEqual(600, (session.QueryNpcGold(npc) ?? 0), "it joined the merchant's pile");
            Assert.AreEqual(0, given.Scripts.Sum(run => run.Run.Effects.States.Count), "nothing was collected");
        });
    }

    [TestMethod]
    public void A_part_of_a_gold_pile_given_runs_only_its_insert_item_and_keeps_the_rest()
    {
        WithContent(content =>
        {
            using var session = HeroWithGold(500);
            var (items, npc) = GoldNpcWith(session, content, 100, [(SessionScriptPoint.InsertItem, 961), (SessionScriptPoint.RemoveItem, 962)]);
            var given = session.GiveGoldToNpc(session.Version, npc, 200, SessionHeroGrid.GoldKind, AcceptInsert, items);
            Assert.AreEqual(GameSessionFailure.None, given.Failure);
            Assert.AreEqual(HeroAlignmentStart - 100, session.QueryHeroStoredStat(19));
            Assert.IsFalse(items.GlobalFlag(AtLineFlag), "a pile that keeps coins is not removed");
            Assert.AreEqual(300, session.QueryGold());
            Assert.AreEqual(300, (session.QueryNpcGold(npc) ?? 0));
        });
    }

    [TestMethod]
    public void A_gold_pile_of_an_npc_taken_whole_runs_insert_item_then_remove_item_at_their_lines()
    {
        WithContent(content =>
        {
            using var session = HeroWithGold(50);
            var (items, npc) = GoldNpcWith(session, content, 100, [(SessionScriptPoint.InsertItem, 961), (SessionScriptPoint.RemoveItem, 962)]);
            var taken = session.TakeGoldFromNpc(session.Version, npc, 100, scripts: items);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (taken.Disposition, taken.Failure));
            Assert.AreEqual(HeroAlignmentStart - 100, session.QueryHeroStoredStat(19));
            Assert.IsTrue(items.GlobalFlag(AtLineFlag), "remove item read what insert item applied");
            Assert.AreEqual(150, session.QueryGold(), "the coins merged into the hero's pile");
            Assert.AreEqual(0, (session.QueryNpcGold(npc) ?? 0), "the pile is gone from the NPC");
            Assert.AreEqual(0, taken.Scripts.Sum(run => run.Run.Effects.States.Count), "nothing was collected");
        });
    }

    [TestMethod]
    public void A_hero_without_gold_gets_a_new_pile_whose_get_runs_before_the_insert_check_and_whose_insert_item_runs_after_the_coins_are_in()
    {
        WithContent(content =>
        {
            using var session = HeroWithGold(0);
            var (items, _) = GoldNpcWith(session, content, 0, [(SessionScriptPoint.Get, 961), (SessionScriptPoint.InsertItem, 962)]);
            var given = session.GiveGoldToHero(session.Version, 150, items);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (given.Disposition, given.Failure));
            Assert.AreEqual(150, session.QueryGold());
            Assert.AreEqual(HeroAlignmentStart - 100, session.QueryHeroStoredStat(19), "the get script adjusted at its line");
            Assert.IsTrue(items.GlobalFlag(AtLineFlag), "the insert-item run read what the get run applied");
            Assert.AreEqual(0, given.Scripts.Sum(run => run.Run.Effects.States.Count), "nothing was collected");
        });
    }

    [TestMethod]
    public void A_new_gold_pile_whose_insert_item_is_refused_after_an_applied_line_keeps_the_coins_and_the_line_IAD4()
    {
        WithContent(content =>
        {
            using var session = HeroWithGold(0);
            var (items, _) = GoldNpcWith(session, content, 0, [(SessionScriptPoint.InsertItem, 964)]);
            var given = session.GiveGoldToHero(session.Version, 150, items);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.ItemScriptUnsupported), (given.Disposition, given.Failure), "the queued slide is not an item event's");
            Assert.AreEqual(150, session.QueryGold(), "a script never undoes the move");
            Assert.AreEqual(HeroAlignmentStart - 50, session.QueryHeroStoredStat(19), "the adjust before the refused line applied");
        });
    }

    [TestMethod]
    public void A_barter_payment_runs_the_hero_pile_s_insert_item_at_its_line_and_merges_into_the_merchant_s_pile()
    {
        WithContent(content =>
        {
            using var session = HeroWithGold(500);
            var (items, npc) = GoldNpcWith(session, content, 100, [(SessionScriptPoint.InsertItem, 961)]);
            var ring = HeroMade(session);
            Assert.AreEqual(GameSessionDisposition.Changed, session.GiveItemToNpc(session.Version, npc, ring, AcceptInsert).Disposition);
            var bought = session.BarterBuy(session.Version, npc, ring, 1, 120, RingA, SessionHeroGrid.GoldKind, AcceptInsert, AcceptInsert, items);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (bought.Disposition, bought.Failure));
            Assert.AreEqual(HeroAlignmentStart - 100, session.QueryHeroStoredStat(19), "the payment's insert-item run adjusted at its line");
            Assert.AreEqual(380, session.QueryGold());
            Assert.AreEqual(220, (session.QueryNpcGold(npc) ?? 0), "the coins joined the merchant's pile");
            Assert.AreEqual(0, bought.Scripts.Sum(run => run.Run.Effects.States.Count), "nothing was collected");
        });
    }

    [TestMethod]
    public void A_gold_pile_run_refused_after_an_applied_line_before_the_move_keeps_the_line_and_makes_no_move_IE1()
    {
        WithContent(content =>
        {
            using var session = HeroWithGold(500);
            var (items, npc) = GoldNpcWith(session, content, 100, [(SessionScriptPoint.InsertItem, 964)]);
            var given = session.GiveGoldToNpc(session.Version, npc, 500, SessionHeroGrid.GoldKind, AcceptInsert, items);
            Assert.AreEqual(GameSessionFailure.ItemScriptUnsupported, given.Failure);
            Assert.AreEqual(500, session.QueryGold(), "the event ran before the pile changed and its refusal ends the call");
            Assert.AreEqual(HeroAlignmentStart - 50, session.QueryHeroStoredStat(19), "what applied stays");
        });
    }

    private static readonly SessionItemKind Bullets = new(SessionItemType.Ammo, 7059, 3301, 33301);

    [TestMethod]
    public void An_ammunition_stack_given_whole_runs_its_insert_item_before_the_move_and_its_remove_item_after_it_each_at_its_line()
    {
        WithContent(content =>
        {
            using var session = HeroWithGold(0);
            AreaUseScriptHost host = null!;
            var items = new AreaItemScriptHost(session, [], content, shownScripts: () => host);
            host = new AreaUseScriptHost(session, 1, [], [], content, World()) { ItemScripts = items };
            var facts = new SessionItemFacts(Bullets, 1, 0, 0, 40, []) { AmmoType = 3 };
            Assert.AreEqual(GameSessionDisposition.Changed, session.AttachMapInventory(new(1), new SessionMapInventorySeed([new SessionSeedHolder("npc", SessionHolderKind.Npc, false, false, [], ["arrows"])], [new SessionSeedItem("arrows", facts, null)])).Disposition);
            var stack = session.TakeAmmoFromNpc(session.Version, "npc", "arrows", 30, Bullets, AcceptInsert).Item!;
            session.AttachItemScripts(prototype => prototype == Bullets.Prototype ? [new SessionPrototypeScript(SessionScriptPoint.InsertItem, 961, 0, 0), new SessionPrototypeScript(SessionScriptPoint.RemoveItem, 962, 0, 0)] : null);
            var given = session.GiveAmmoToNpc(session.Version, "npc", stack, 30, Bullets, AcceptInsert, items);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (given.Disposition, given.Failure));
            Assert.AreEqual(HeroAlignmentStart - 100, session.QueryHeroStoredStat(19), "the insert-item run adjusted at its line");
            Assert.IsTrue(items.GlobalFlag(AtLineFlag), "the remove-item run read the alignment the insert-item run had applied");
            Assert.IsNull(session.QueryAmmo(stack), "the emptied stack is gone");
            Assert.AreEqual(40, session.QueryAmmo("arrows")!.Value.Units, "the units merged into the NPC's stack");
            Assert.AreEqual(0, given.Scripts.Sum(run => run.Run.Effects.States.Count), "nothing was collected");
        });
    }

    [TestMethod]
    public void The_source_pile_s_insert_item_runs_before_the_coins_leave_and_its_remove_item_after_the_hero_s_pile_was_changed()
    {
        WithContent(content =>
        {
            using var before = HeroWithGold(500);
            var (beforeItems, beforeNpc) = GoldNpcWith(before, content, 100, [(SessionScriptPoint.InsertItem, 971)]);
            Assert.AreEqual(GameSessionFailure.None, before.GiveGoldToNpc(before.Version, beforeNpc, 500, SessionHeroGrid.GoldKind, AcceptInsert, beforeItems).Failure);
            Assert.IsTrue(beforeItems.GlobalFlag(AtLineFlag), "insert item still saw the 500 coins (nothing is changed when it runs, 0x464830)");
            using var after = HeroWithGold(500);
            var (afterItems, afterNpc) = GoldNpcWith(after, content, 100, [(SessionScriptPoint.RemoveItem, 972)]);
            Assert.AreEqual(GameSessionFailure.None, after.GiveGoldToNpc(after.Version, afterNpc, 500, SessionHeroGrid.GoldKind, AcceptInsert, afterItems).Failure);
            Assert.IsTrue(afterItems.GlobalFlag(AtLineFlag), "remove item ran after the hero's pile was changed (inside the destroy)");
        });
    }
}
