using Arcanum.Data.Scripts;
using Arcanum.Session;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Items;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>ARC-SCRIPT-4478 (ledger IAT34, exe 0x54DE50, 0x575770 → 0x575930, 0x466640): a throw whose lift left the hero inactive (the wield off of installed script 30077 damages the wielder) ends at the click: the lifted item is put back, a worn one into its
/// empty slot (wield on 24, then insert item 21), else the first pack cell that fits (21 only), else it stays on the tile; no get 4 and no throw script 6. On main the item stayed on the tile with the throw ended Changed.</summary>
public sealed partial class AreaWorldObjectScriptTests
{
    // The world whose script damage knocks the hero out; the hook's own work (more moves) is the caller's.
    private static AreaScriptWorld HeroKillingWorld(GameSessionOwner session, Action? also = null) =>
        World() with { ScriptDamage = (_, _, _, _) => { also?.Invoke(); Assert.AreEqual(GameSessionDisposition.Changed, session.Kill(session.Version, SessionLifeTarget.Hero).Disposition); return "damaged"; } };

    [TestMethod]
    public void A_worn_item_whose_wield_off_knocks_the_hero_out_is_worn_again_with_wield_on_then_insert_item_and_no_throw()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (items, a, _) = RingsWith(session, content, [(SessionScriptPoint.WieldOff, 973), (SessionScriptPoint.WieldOn, 961), (SessionScriptPoint.InsertItem, 979), (SessionScriptPoint.Throw, 966)], [], HeroKillingWorld(session));
            Assert.AreEqual(GameSessionDisposition.Changed, Wear(session, items, a, AcceptInsert).Disposition);
            Assert.AreEqual(HeroAlignmentStart - 100, session.QueryHeroStoredStat(19));
            Assert.IsFalse(items.GlobalFlag(AtLineFlag));
            var thrown = session.ThrowHeroItem(session.Version, ThrowOf(session, items, a.Entity, RingA, SessionScriptPoint.Throw));
            Assert.AreEqual(GameSessionDisposition.Changed, thrown.Disposition, thrown.Failure.ToString());
            Assert.AreEqual(GameSessionFailure.None, thrown.Failure);
            Assert.IsFalse(thrown.AtLocation, "nothing was thrown");
            Assert.AreEqual(a.Entity, session.QueryEquipment().Worn.Single().Entity, "the ring is in its slot again");
            Assert.AreEqual(HeroAlignmentStart - 200, session.QueryHeroStoredStat(19), "wield on ran, and not the throw script (+10)");
            Assert.IsTrue(items.GlobalFlag(AtLineFlag), "insert item read the alignment wield on had applied (100): wield on first, then insert item");
            Assert.IsFalse(Listed(session, a.Entity), "worn, not in the pack");
        });
    }

    // The slot the lifted ring left is taken again while its wield off runs (the hook wears a second ring there; then, when asked, a waiting ring takes the cell it leaves).
    private static (GameSessionOwner Session, AreaItemScriptHost Items, Ring A, Ring B) SlotTakenSetup(ScriptContent content, (int Point, int Script)[] a, bool fullGrid = false)
    {
        var session = HeroAt(HeroAlignmentStart);
        AreaItemScriptHost? items = null;
        Ring? b = null;
        Ring? waiting = null;
        var world = HeroKillingWorld(session, () =>
        {
            Assert.AreEqual(GameSessionDisposition.Changed, session.Equip(session.Version, b!.Entity, EquipmentSlot.Ring1, b.Wearable, (_, _) => true, AcceptInsert, items).Disposition);
            if (waiting is not null) Assert.AreEqual(GameSessionDisposition.Changed, session.ArrangeHeroGrid(session.Version, InventoryArrangeLayout.Horizontal).Disposition, "the waiting ring takes the cell the worn one left");
        });
        var made = RingsWith(session, content, a, [], world);
        (items, b) = (made.Items, made.B);
        Assert.AreEqual(GameSessionDisposition.Changed, Wear(session, items, made.A, AcceptInsert).Disposition);
        if (fullGrid)
        {
            for (var i = 0; i < 118; i++) MakeSecondRing(session);
            Assert.AreEqual(GameSessionDisposition.Changed, session.ArrangeHeroGrid(session.Version, InventoryArrangeLayout.Horizontal).Disposition);
            waiting = MakeSecondRing(session);
            Assert.AreEqual((120, 1), (session.QueryHeroGrid().Items.Count, session.QueryHeroGrid().Unplaced.Count), "the grid is full and one ring waits");
        }
        return (session, items, made.A, b);
    }

    private static Ring MakeSecondRing(GameSessionOwner session)
    {
        var entity = session.NextObjectEntity(SessionObjectOrigin.Made)!;
        Assert.IsNotNull(session.CreateMadeItem(new(entity, RingB, SessionCreatePlace.HeroList, new SessionItemWeight(1, 0, 0))));
        var item = new EquipmentItem { Kind = EquipmentItemKind.Armor, Armor = new EquipmentArmor { Coverage = ArmorCoverage.Ring } };
        return new(entity, new SessionWearableItem(RingB, [], false, item));
    }

    [TestMethod]
    public void A_worn_item_whose_slot_was_taken_goes_to_the_first_pack_cell_with_insert_item_only()
    {
        WithContent(content =>
        {
            var (session, items, a, b) = SlotTakenSetup(content, [(SessionScriptPoint.WieldOff, 973), (SessionScriptPoint.WieldOn, 961), (SessionScriptPoint.InsertItem, 966), (SessionScriptPoint.Get, 969)]);
            using var _ = session;
            Assert.AreEqual(HeroAlignmentStart - 100 + 10, session.QueryHeroStoredStat(19));
            var thrown = session.ThrowHeroItem(session.Version, ThrowOf(session, items, a.Entity, RingA));
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None, false), (thrown.Disposition, thrown.Failure, thrown.AtLocation), thrown.Failure.ToString());
            Assert.AreEqual(b.Entity, session.QueryEquipment().Worn.Single().Entity, "the slot holds the other ring");
            Assert.IsTrue(Listed(session, a.Entity), "the ring is in the pack");
            Assert.AreEqual(HeroAlignmentStart - 100 + 10 + 10, session.QueryHeroStoredStat(19), "insert item ran once; no wield on (-100) and no get (-100)");
        });
    }

    [TestMethod]
    public void A_worn_item_with_no_slot_and_no_pack_cell_stays_on_the_tile_without_a_script()
    {
        WithContent(content =>
        {
            var (session, items, a, _) = SlotTakenSetup(content, [(SessionScriptPoint.WieldOff, 973), (SessionScriptPoint.InsertItem, 966)], fullGrid: true);
            using var _ = session;
            var before = session.QueryHeroStoredStat(19);
            var thrown = session.ThrowHeroItem(session.Version, ThrowOf(session, items, a.Entity, RingA));
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None, false), (thrown.Disposition, thrown.Failure, thrown.AtLocation), thrown.Failure.ToString());
            Assert.IsFalse(Listed(session, a.Entity), "on the tile");
            Assert.AreEqual(before, session.QueryHeroStoredStat(19), "no script ran");
            Assert.AreEqual(1, session.QueryItemDecays().Count(decay => decay.Entity == a.Entity), "the tile fallback schedules the decay (0x466E50 → 0x468090)");
        });
    }

    [TestMethod]
    public void A_pack_item_whose_remove_item_knocks_the_hero_out_goes_back_to_its_old_cell_with_insert_item_and_no_throw_script()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (items, a, _) = RingsWith(session, content, [(SessionScriptPoint.RemoveItem, 973), (SessionScriptPoint.InsertItem, 966), (SessionScriptPoint.Throw, 961)], [], HeroKillingWorld(session));
            var ring = a.Entity;
            Assert.AreEqual(GameSessionDisposition.Changed, session.ArrangeHeroGrid(session.Version, InventoryArrangeLayout.Horizontal).Disposition);
            Assert.AreEqual(GameSessionDisposition.Changed, session.MoveHeroItem(session.Version, ring, 7, new SessionGridMoveItem(RingA, false, []), AcceptInsert, items).Disposition);
            Assert.AreEqual(7, session.QueryHeroGrid().Items.Single(held => held.Entity == ring).Slot);
            var cell = 7;
            var thrown = session.ThrowHeroItem(session.Version, ThrowOf(session, items, ring, RingA, SessionScriptPoint.RemoveItem, SessionScriptPoint.InsertItem, SessionScriptPoint.Throw));
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None, false), (thrown.Disposition, thrown.Failure, thrown.AtLocation), thrown.Failure.ToString());
            Assert.AreEqual(cell, session.QueryHeroGrid().Items.Single(held => held.Entity == ring).Slot, "the old cell, not the first free one");
            Assert.AreEqual(HeroAlignmentStart + 10, session.QueryHeroStoredStat(19), "insert item ran, the throw script (-100) did not");
        });
    }

    [TestMethod]
    public void A_press_on_an_object_puts_nothing_back_after_a_lift_that_left_the_hero_down()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (items, a, _) = RingsWith(session, content, [(SessionScriptPoint.WieldOff, 973), (SessionScriptPoint.WieldOn, 961), (SessionScriptPoint.InsertItem, 966)], [], HeroKillingWorld(session));
            Assert.AreEqual(GameSessionDisposition.Changed, Wear(session, items, a, AcceptInsert).Disposition);
            var before = session.QueryHeroStoredStat(19);
            var thrown = session.ThrowHeroItem(session.Version, ThrowOf(session, items, a.Entity, RingA) with { ObjectPress = true });
            Assert.IsFalse(thrown.ScriptDeclined, "no put-back");
            Assert.AreEqual(0, session.QueryEquipment().Worn.Count, "the ring is not worn again");
            Assert.IsFalse(Listed(session, a.Entity), "it stays on the tile");
            Assert.AreEqual(before, session.QueryHeroStoredStat(19), "no wield on and no insert item");
        });
    }

    // The world whose script damage knocks the hero out without killing it (fatigue gone, hit points left).
    private static AreaScriptWorld HeroKnockingOutWorld(GameSessionOwner session) =>
        World() with { ScriptDamage = (_, _, _, _) => { Assert.AreEqual(GameSessionDisposition.Changed, session.ApplyDamage(session.Version, SessionLifeTarget.Hero, new Arcanum.Simulation.Combat.LifeDamage { Fatigue = 10000 }).Disposition); return "damaged"; } };

    [TestMethod]
    public void A_press_on_an_object_after_a_lift_that_killed_the_hero_runs_no_throw_script_and_throws_nothing()
    {
        // ARC-SCRIPT-4483 (IAT41; 0x54ED30 → 0x54F25B): the dying goal 31 (priority 5) refuses the push of the throw goal 37, so script 6 never runs; the item stays on the tile (the original loses it).
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (items, a, _) = RingsWith(session, content, [(SessionScriptPoint.WieldOff, 973), (SessionScriptPoint.Throw, 966), (SessionScriptPoint.InsertItem, 961)], [], HeroKillingWorld(session));
            Assert.AreEqual(GameSessionDisposition.Changed, Wear(session, items, a, AcceptInsert).Disposition);
            var before = session.QueryHeroStoredStat(19);
            var thrown = session.ThrowHeroItem(session.Version, ThrowOf(session, items, a.Entity, RingA, SessionScriptPoint.Throw) with { ObjectPress = true });
            Assert.AreEqual((GameSessionDisposition.Changed, false, false), (thrown.Disposition, thrown.AtLocation, thrown.ScriptDeclined));
            Assert.AreEqual(before, session.QueryHeroStoredStat(19), "neither the throw script nor a put-back's scripts ran");
            Assert.IsFalse(Listed(session, a.Entity), "the item stays on the tile");
        });
    }

    [TestMethod]
    public void A_press_on_an_object_after_a_lift_that_knocked_the_hero_out_still_throws_with_script_6()
    {
        // The knock-down goal 62 (priority 3) is ended by the push's interrupt: goal 37 is pushed and nothing tests the hero again (exe 0x424070, 0x44D730, goal 37's nodes).
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (items, a, _) = RingsWith(session, content, [(SessionScriptPoint.WieldOff, 973), (SessionScriptPoint.Throw, 966)], [], HeroKnockingOutWorld(session));
            Assert.AreEqual(GameSessionDisposition.Changed, Wear(session, items, a, AcceptInsert).Disposition);
            var before = session.QueryHeroStoredStat(19);
            var thrown = session.ThrowHeroItem(session.Version, ThrowOf(session, items, a.Entity, RingA, SessionScriptPoint.Throw) with { ObjectPress = true });
            var life = session.QueryHeroLife()!.Value.Status;
            Assert.IsTrue(life.IsUnconscious && !life.IsDead, "knocked out, not dead");
            Assert.IsFalse(thrown.ScriptDeclined, "no put-back");
            Assert.AreNotEqual(before, session.QueryHeroStoredStat(19), "the throw script ran");
        });
    }

    [TestMethod]
    public void A_press_on_a_location_after_a_lift_that_knocked_the_hero_out_puts_the_item_back_without_script_6()
    {
        // The pre-fix behaviour a non-critter object press had (#4483): the same lift with a location press puts the item back.
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (items, a, _) = RingsWith(session, content, [(SessionScriptPoint.WieldOff, 973), (SessionScriptPoint.Throw, 966)], [], HeroKnockingOutWorld(session));
            Assert.AreEqual(GameSessionDisposition.Changed, Wear(session, items, a, AcceptInsert).Disposition);
            var thrown = session.ThrowHeroItem(session.Version, ThrowOf(session, items, a.Entity, RingA, SessionScriptPoint.Throw));
            Assert.IsTrue(thrown.ScriptDeclined, "put back at the click");
        });
    }
}
