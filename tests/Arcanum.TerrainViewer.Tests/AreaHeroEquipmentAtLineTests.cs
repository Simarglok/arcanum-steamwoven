using Arcanum.Data.Characters;
using Arcanum.Data.Scripts;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Equipment;
using Arcanum.Session;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>ARC-SCRIPT-4395 (ledger IAT23): the hero's equip, swap, rolled-back swap and take-off with the shown map's use host answering: the move is made first and each script of it runs at its line, every effect group applied as it
/// runs (the original's order, 0x464AE0, 0x4677B0, 0x467CB0), so a later script reads what an earlier one did and a refused script never undoes the move (IAD4). On main the runs were planned: the earlier adjust was collected with the overlay that
/// stops a later get stat, and a refusal applied nothing.</summary>
public sealed partial class AreaWorldObjectScriptTests
{
    private static readonly SessionItemKind RingA = new(SessionItemType.Armor, 10071, 7011, 10071), RingB = new(SessionItemType.Armor, 10072, 7012, 10072);
    private static readonly SessionInsertCheck AcceptInsert = _ => SessionInsertVerdict.Accepted, RefuseInsert = _ => SessionInsertVerdict.NoRoom;

    private sealed record Ring(string Entity, SessionWearableItem Wearable);

    private static (AreaItemScriptHost Items, Ring A, Ring B) RingsWith(GameSessionOwner session, ScriptContent content, (int Point, int Script)[] a, (int Point, int Script)[] b, AreaScriptWorld? world = null,
        Func<int, EffectRule?>? effects = null)
    {
        // The use host's own item host (the one a script's destroy item named runs the item events through) is the same standing one.
        AreaUseScriptHost host = null!;
        var items = new AreaItemScriptHost(session, [], content, effects, shownScripts: () => host);
        host = new AreaUseScriptHost(session, 1, [], [], content, world ?? World()) { ItemScripts = items };
        session.AttachItemScripts(prototype => prototype == RingA.Prototype ? [.. a.Select(s => new SessionPrototypeScript(s.Point, s.Script, 0, 0))]
            : prototype == RingB.Prototype ? [.. b.Select(s => new SessionPrototypeScript(s.Point, s.Script, 0, 0))] : null);
        Ring Make(SessionItemKind kind, (int Point, int Script)[] scripts)
        {
            var entity = session.NextObjectEntity(SessionObjectOrigin.Made)!;
            Assert.IsNotNull(session.CreateMadeItem(new(entity, kind, SessionCreatePlace.HeroList, new SessionItemWeight(1, 0, 0))));
            var item = new EquipmentItem { Kind = EquipmentItemKind.Armor, Armor = new EquipmentArmor { Coverage = ArmorCoverage.Ring } };
            return new(entity, new SessionWearableItem(kind, [.. scripts.Select(s => s.Point)], false, item));
        }
        return (items, Make(RingA, a), Make(RingB, b));
    }

    private static EquipmentMutationResult Wear(GameSessionOwner session, AreaItemScriptHost items, Ring ring, SessionInsertCheck insert) =>
        session.Equip(session.Version, ring.Entity, EquipmentSlot.Ring1, ring.Wearable, (_, _) => true, insert, items);

    [TestMethod]
    [DataRow(true), DataRow(false)]
    public void A_wield_on_adds_a_race_cause_effect_at_its_line_between_two_item_effects(bool shownMap)
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            // Rules without stat changes, as effects 240, 245 and 237 of the installed data have none for the race cause one (245).
            static EffectRule? Rules(int number) => number is 237 or 240 or 245 ? new(number, true, [new(EffectAttributeKind.Resistance, number == 245 ? 2 : 0, EffectChangeOperator.Add, -5)]) : null;
            var (items, a, _) = RingsWith(session, content, [(SessionScriptPoint.WieldOn, 998)], [], effects: Rules);
            if (!shownMap) items = new AreaItemScriptHost(session, [], content, Rules);
            var worn = Wear(session, items, a, AcceptInsert);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (worn.Disposition, worn.Failure), string.Join("; ", worn.Scripts.Select(run => run.Run.Stop)));
            CollectionAssert.AreEqual(new[] { new SessionEffect(240, EffectCause.Item), new SessionEffect(245, EffectCause.Race), new SessionEffect(237, EffectCause.Item) },
                session.QueryHeroEffects()!.Effects.ToArray());
        });
    }

    [TestMethod]
    public void A_swap_removes_the_occupant_first_so_the_new_item_s_wield_on_reads_the_occupant_s_wield_off_applied_at_its_line()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (items, a, b) = RingsWith(session, content, [(SessionScriptPoint.WieldOff, 961)], [(SessionScriptPoint.WieldOn, 962)]);
            Assert.AreEqual(GameSessionDisposition.Changed, Wear(session, items, a, AcceptInsert).Disposition);
            var swapped = Wear(session, items, b, AcceptInsert);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None, a.Entity), (swapped.Disposition, swapped.Failure, swapped.Displaced));
            Assert.AreEqual(HeroAlignmentStart - 100, session.QueryHeroStoredStat(19));
            Assert.IsTrue(items.GlobalFlag(AtLineFlag), "the wield on read 200: the occupant's wield off had applied");
            Assert.AreEqual(b.Entity, session.QueryEquipment().Worn.Single().Entity);
            Assert.AreEqual(0, swapped.Scripts.Sum(run => run.Run.Effects.States.Count), "nothing was collected");
        });
    }

    [TestMethod]
    public void A_wield_on_refused_after_an_applied_line_leaves_the_item_worn_and_keeps_the_line_IAD4()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (items, a, _) = RingsWith(session, content, [(SessionScriptPoint.WieldOn, 964)], []);
            var worn = Wear(session, items, a, AcceptInsert);
            Assert.AreEqual(GameSessionDisposition.Changed, worn.Disposition);
            Assert.AreEqual(GameSessionFailure.ItemScriptUnsupported, worn.Failure, "the queued slide is not an item event's");
            Assert.AreEqual(a.Entity, session.QueryEquipment().Worn.Single().Entity, "a script never undoes the move");
            Assert.AreEqual(HeroAlignmentStart - 50, session.QueryHeroStoredStat(19), "the adjust before the refused line applied");
        });
    }

    [TestMethod]
    public void A_refused_occupant_goes_back_with_the_scripts_of_both_insertions_run_again()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (items, a, b) = RingsWith(session, content, [(SessionScriptPoint.WieldOn, 966), (SessionScriptPoint.WieldOff, 961)], []);
            Assert.AreEqual(GameSessionDisposition.Changed, Wear(session, items, a, AcceptInsert).Disposition);
            Assert.AreEqual(HeroAlignmentStart + 10, session.QueryHeroStoredStat(19));
            var refused = Wear(session, items, b, RefuseInsert);
            Assert.IsTrue(refused.RolledBack);
            Assert.AreEqual(GameSessionDisposition.Changed, refused.Disposition);
            Assert.AreEqual(SessionInsertVerdict.NoRoom, refused.Verdict);
            Assert.AreEqual(a.Entity, session.QueryEquipment().Worn.Single().Entity, "the occupant is worn again");
            Assert.AreEqual(HeroAlignmentStart + 10 - 100 + 10, session.QueryHeroStoredStat(19), "its wield off ran, then its wield on again");
        });
    }

    [TestMethod]
    public void A_wield_on_reads_the_hero_s_vitals_over_the_move_already_made()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (items, a, _) = RingsWith(session, content, [(SessionScriptPoint.WieldOn, 963)], []);
            var worn = Wear(session, items, a, AcceptInsert);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (worn.Disposition, worn.Failure), "the vitals question is no longer refused as a mid-move one");
            Assert.IsTrue(items.GlobalFlag(AtLineFlag));
        });
    }

    [TestMethod]
    public void A_take_off_runs_wield_off_then_remove_item_at_their_lines_after_the_item_left_its_slot()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (items, a, _) = RingsWith(session, content, [(SessionScriptPoint.WieldOff, 961), (SessionScriptPoint.RemoveItem, 962)], []);
            Assert.AreEqual(GameSessionDisposition.Changed, Wear(session, items, a, AcceptInsert).Disposition);
            var off = session.Unequip(session.Version, EquipmentSlot.Ring1, AcceptInsert, items);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (off.Disposition, off.Failure));
            Assert.AreEqual(HeroAlignmentStart - 100, session.QueryHeroStoredStat(19));
            Assert.IsTrue(items.GlobalFlag(AtLineFlag), "remove item read the alignment wield off had applied");
            Assert.AreEqual(0, session.QueryEquipment().Worn.Count);
        });
    }

    [TestMethod]
    public void A_rewield_runs_the_worn_item_with_wield_off_then_wield_on_applied_at_their_lines()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (items, a, _) = RingsWith(session, content, [(SessionScriptPoint.WieldOff, 961), (SessionScriptPoint.WieldOn, 962)], []);
            Assert.AreEqual(GameSessionDisposition.Changed, Wear(session, items, a, AcceptInsert).Disposition);
            Assert.AreEqual(HeroAlignmentStart, session.QueryHeroStoredStat(19), "wearing ran wield on only: 962 read 300 and set nothing");
            Assert.IsFalse(items.GlobalFlag(AtLineFlag));
            // What a point write leaves for the rewield (0x465530) is the hero as the write stored it: the walk of the wear slots then runs at its lines.
            var (failure, runs) = session.RewieldHeroAtLine(items);
            Assert.AreEqual(GameSessionFailure.None, failure);
            Assert.AreEqual(2, runs!.Runs.Count, "wield off, then wield on");
            Assert.AreEqual(HeroAlignmentStart - 100, session.QueryHeroStoredStat(19), "wield off applied once (a rewield runs it before wield on)");
            Assert.IsTrue(items.GlobalFlag(AtLineFlag), "wield on read the alignment wield off had applied");
        });
    }

    [TestMethod]
    public void An_item_the_occupant_s_wield_off_destroys_is_not_put_into_the_slot_and_the_occupant_goes_back()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (items, a, b) = RingsWith(session, content, [(SessionScriptPoint.WieldOff, 967)], []);
            Assert.AreEqual(GameSessionDisposition.Changed, Wear(session, items, a, AcceptInsert).Disposition);
            var swapped = Wear(session, items, b, AcceptInsert);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.ItemNotAvailable), (swapped.Disposition, swapped.Failure), $"destroyed={session.IsItemDestroyed(b.Entity)}");
            Assert.IsTrue(session.IsItemDestroyed(b.Entity), "the occupant's wield off destroyed the item at its line");
            Assert.AreEqual(a.Entity, session.QueryEquipment().Worn.Single().Entity, "the occupant is back in its slot; no worn entry for the destroyed item");
        });
    }

    [TestMethod]
    public void The_sheet_a_replayed_rewield_run_wrote_stays_unless_a_later_write_changes_the_same_value()
    {
        using var session = HeroAt(HeroAlignmentStart);
        var sheet = AdvancementDomain.HeroSheet(session.QueryHero()!);
        var after = sheet with { Level = sheet.Level + 1, Stats = sheet.Stats.SetItem(0, sheet.Stats[0] + 1) };
        var final = sheet with { Stats = sheet.Stats.SetItem(1, sheet.Stats[1] + 2), UnspentPoints = sheet.UnspentPoints + 3 };
        var merged = AdvancementDomain.LayBack(sheet, after, final);
        Assert.AreEqual(sheet.Level + 1, merged.Level, "the run's level stays");
        Assert.AreEqual(sheet.Stats[0] + 1, merged.Stats[0], "the run's stat stays");
        Assert.AreEqual(sheet.Stats[1] + 2, merged.Stats[1], "a later write's stat is laid back");
        Assert.AreEqual(sheet.UnspentPoints + 3, merged.UnspentPoints);
    }

    [TestMethod]
    public void A_take_off_released_on_a_chosen_grid_cell_lands_there_after_its_scripts_ran()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (items, a, _) = RingsWith(session, content, [(SessionScriptPoint.WieldOff, 961)], []);
            Assert.AreEqual(GameSessionDisposition.Changed, Wear(session, items, a, AcceptInsert).Disposition);
            var off = session.Unequip(session.Version, EquipmentSlot.Ring1, AcceptInsert, items, gridSlot: 7);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (off.Disposition, off.Failure));
            Assert.AreEqual(7, session.QueryHeroGrid().Items.Single(item => item.Entity == a.Entity).Slot, "the cell the player released it on, not the first free one");
        });
    }
}
