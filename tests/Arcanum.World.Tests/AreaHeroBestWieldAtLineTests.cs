using Arcanum.Data.Scripts;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Session;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>ARC-SCRIPT-4412 (ledger IAT38; exe 0x4654F0, 0x465170, 0x464C50 → 0x464C80, 0x464AE0): the hero's best-wield over the shown map's use host makes the original's moves one slot at a time (take-off, wield) and runs each
/// item script at its line, so a later script reads what an earlier one did, a refused check puts the items back with their insertion scripts and a refused run never undoes the move (IAD4). On main a scripted choice was
/// reported unsupported and nothing was worn. Invented content and items, no original data.</summary>
public sealed partial class AreaWorldObjectScriptTests
{
    private static readonly SessionItemKind BladeA = new(SessionItemType.Weapon, 10081, 7011, 10081), BladeB = new(SessionItemType.Weapon, 10082, 7012, 10082);

    private static EquipmentItem Blade(int max) => new()
    {
        Kind = EquipmentItemKind.Weapon,
        Weapon = new EquipmentWeapon { Skill = CombatSkill.Melee, Damage = DamageRanges.None with { Normal = new(max, max) } },
    };

    private sealed record Blades(AreaItemScriptHost Items, string A, string B, SessionWearableItem FactsA, SessionWearableItem FactsB)
    {
        internal SessionWearableLookup Lookup => entity => entity == A ? FactsA : entity == B ? FactsB : null;
    }

    // Blade A (the weaker) and B (the stronger) in the hero's pack, with the given item scripts.
    private static Blades BladesWith(GameSessionOwner session, ScriptContent content, (int Point, int Script)[] a, (int Point, int Script)[] b)
    {
        AreaUseScriptHost host = null!;
        var items = new AreaItemScriptHost(session, [], content, shownScripts: () => host);
        host = new AreaUseScriptHost(session, 1, [], [], content, World()) { ItemScripts = items };
        session.AttachItemScripts(prototype => prototype == BladeA.Prototype ? [.. a.Select(s => new SessionPrototypeScript(s.Point, s.Script, 0, 0))]
            : prototype == BladeB.Prototype ? [.. b.Select(s => new SessionPrototypeScript(s.Point, s.Script, 0, 0))] : null);
        string Make(SessionItemKind kind)
        {
            var entity = session.NextObjectEntity(SessionObjectOrigin.Made)!;
            Assert.IsNotNull(session.CreateMadeItem(new(entity, kind, SessionCreatePlace.HeroList, new SessionItemWeight(1, 0, 0))));
            return entity;
        }
        var (entityA, entityB) = (Make(BladeA), Make(BladeB));
        SessionWearableItem Facts(SessionItemKind kind, int max, (int Point, int Script)[] scripts) =>
            new(kind, [.. scripts.Select(s => s.Point)], false, Blade(max)) { Worth = 10 };
        return new(items, entityA, entityB, Facts(BladeA, 10, a), Facts(BladeB, 30, b));
    }

    private static EquipBestResult BestBlade(GameSessionOwner session, Blades blades, SessionInsertCheck insert) =>
        session.WieldBestWeapon(session.Version, blades.Lookup, (_, _, _) => true, insert, null, blades.Items);

    private static string? Weapon(GameSessionOwner session) => session.QueryEquipment().Worn.FirstOrDefault(worn => worn.Slot == EquipmentSlot.Weapon)?.Entity;

    [TestMethod]
    public void The_best_weapon_replaces_the_worn_one_and_its_wield_on_reads_the_occupant_s_wield_off_applied_at_its_line()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var blades = BladesWith(session, content, [(SessionScriptPoint.WieldOff, 961)], [(SessionScriptPoint.WieldOn, 962)]);
            Assert.AreEqual(GameSessionDisposition.Changed, session.Equip(session.Version, blades.A, EquipmentSlot.Weapon, blades.FactsA, (_, _) => true, AcceptInsert, blades.Items).Disposition);
            var result = BestBlade(session, blades, AcceptInsert);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (result.Disposition, result.Failure));
            Assert.AreEqual(blades.B, Weapon(session), "the stronger weapon is wielded");
            var step = result.Steps.Single();
            Assert.AreEqual((EquipmentSlot.Weapon, blades.A, blades.B, null), (step.Slot, step.TakenOff, step.Wielded, step.Unsupported));
            Assert.AreEqual(HeroAlignmentStart - 100, session.QueryHeroStoredStat(19), "the occupant's wield off applied once");
            Assert.IsTrue(blades.Items.GlobalFlag(AtLineFlag), "the new weapon's wield on read the alignment the occupant's wield off had applied");
            CollectionAssert.AreEqual(new[] { (SessionScriptPoint.WieldOff, blades.A), (SessionScriptPoint.WieldOn, blades.B) }, result.Scripts.Select(run => (run.Point, run.Attachee)).ToArray());
        });
    }

    [TestMethod]
    public void The_lines_and_eye_candy_the_wield_scripts_print_reach_the_host_in_the_order_the_moves_ran_them_ARC_SCRIPT_4495()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var blades = BladesWith(session, content, [(SessionScriptPoint.WieldOff, 990)], [(SessionScriptPoint.WieldOn, 991)]);
            Assert.AreEqual(GameSessionDisposition.Changed, session.Equip(session.Version, blades.A, EquipmentSlot.Weapon, blades.FactsA, (_, _) => true, AcceptInsert, blades.Items).Disposition);
            var result = BestBlade(session, blades, AcceptInsert);
            Assert.AreEqual(blades.B, Weapon(session));
            var show = AreaEquipBestShow.Of(result);
            CollectionAssert.AreEqual(new[] { AreaMessageEntry.Text(AreaMessageKind.Message, "The old blade fades."), AreaMessageEntry.Text(AreaMessageKind.Message, "The new blade hums.") }, show.Lines.ToArray(),
                "the take-off's line, then the wield's");
            CollectionAssert.AreEqual(new[] { 30, 31 }, show.EyeCandies.Select(request => request.Number).ToArray(), "the scripts' eye candy for the host to play, in the same order");
            Assert.AreEqual(0, AreaEquipBestShow.Of(session.WieldBestWeapon(session.Version, blades.Lookup, (_, _, _) => true, AcceptInsert, null, blades.Items)).Lines.Count, "a choice that moves nothing shows nothing");
        });
    }

    [TestMethod]
    public void A_refused_check_puts_both_weapons_back_with_the_scripts_of_both_insertions_run_again()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var blades = BladesWith(session, content, [(SessionScriptPoint.WieldOn, 966), (SessionScriptPoint.WieldOff, 961)], []);
            Assert.AreEqual(GameSessionDisposition.Changed, session.Equip(session.Version, blades.A, EquipmentSlot.Weapon, blades.FactsA, (_, _) => true, AcceptInsert, blades.Items).Disposition);
            Assert.AreEqual(HeroAlignmentStart + 10, session.QueryHeroStoredStat(19));
            var result = BestBlade(session, blades, RefuseInsert);
            Assert.AreEqual(blades.A, Weapon(session), "the occupant is worn again");
            var step = result.Steps.Single();
            Assert.AreEqual((SessionInsertVerdict.NoRoom, (string?)null), (step.Verdict, step.Wielded));
            Assert.AreEqual(HeroAlignmentStart + 10 - 100 + 10, session.QueryHeroStoredStat(19), "its wield off ran, then its wield on again");
        });
    }

    [TestMethod]
    public void A_wield_on_refused_after_an_applied_line_keeps_the_weapon_worn_and_the_line_IAD4()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var blades = BladesWith(session, content, [], [(SessionScriptPoint.WieldOn, 964)]);
            var result = BestBlade(session, blades, AcceptInsert);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.ItemScriptUnsupported), (result.Disposition, result.Failure), "the queued slide is not an item event's");
            Assert.AreEqual(blades.B, Weapon(session), "a script never undoes the move");
            Assert.AreEqual(blades.B, result.Steps.Single().Wielded);
            Assert.AreEqual(HeroAlignmentStart - 50, session.QueryHeroStoredStat(19), "the adjust before the refused line applied");
        });
    }

    [TestMethod]
    public void An_item_the_occupant_s_wield_off_destroys_is_not_wielded_and_the_occupant_goes_back()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var blades = BladesWith(session, content, [(SessionScriptPoint.WieldOff, 967)], []);
            Assert.AreEqual(GameSessionDisposition.Changed, session.Equip(session.Version, blades.A, EquipmentSlot.Weapon, blades.FactsA, (_, _) => true, AcceptInsert, blades.Items).Disposition);
            var result = BestBlade(session, blades, AcceptInsert);
            Assert.AreEqual(GameSessionFailure.ItemNotAvailable, result.Failure);
            Assert.IsTrue(session.IsItemDestroyed(blades.B), "the occupant's wield off destroyed the chosen weapon at its line");
            Assert.AreEqual(blades.A, Weapon(session), "the occupant is back in its slot");
            Assert.IsNull(result.Steps.SingleOrDefault()?.Wielded);
        });
    }

    [TestMethod]
    public void The_best_weapon_into_an_empty_slot_runs_wield_on_after_the_move_and_the_next_call_changes_nothing()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var blades = BladesWith(session, content, [], [(SessionScriptPoint.WieldOn, 966)]);
            var result = BestBlade(session, blades, AcceptInsert);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None, blades.B), (result.Disposition, result.Failure, Weapon(session)));
            Assert.AreEqual(HeroAlignmentStart + 10, session.QueryHeroStoredStat(19));
            var again = BestBlade(session, blades, AcceptInsert);
            Assert.AreEqual((GameSessionDisposition.NoChange, 0, HeroAlignmentStart + 10), (again.Disposition, again.Scripts.Count, session.QueryHeroStoredStat(19)), "the worn best weapon is chosen again and no script runs");
        });
    }

    [TestMethod]
    public void Without_a_host_that_applies_at_a_line_a_scripted_choice_is_still_reported_unsupported()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var blades = BladesWith(session, content, [], [(SessionScriptPoint.WieldOn, 966)]);
            var result = session.WieldBestWeapon(session.Version, blades.Lookup, (_, _, _) => true, AcceptInsert, null);
            Assert.AreEqual(blades.B, result.Steps.Single().Unsupported);
            Assert.IsNull(Weapon(session));
            Assert.AreEqual(HeroAlignmentStart, session.QueryHeroStoredStat(19));
        });
    }

    [TestMethod]
    public void The_best_items_of_every_slot_wear_a_scripted_ring_and_its_wield_on_applies_at_its_line()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (items, a, b) = RingsWith(session, content, [(SessionScriptPoint.WieldOn, 966)], [(SessionScriptPoint.WieldOn, 966)]);
            var result = session.EquipBest(session.Version, entity => entity == a.Entity ? a.Wearable : entity == b.Entity ? b.Wearable : null, (_, _, _) => true, AcceptInsert, items);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (result.Disposition, result.Failure));
            CollectionAssert.AreEquivalent(new[] { a.Entity, b.Entity }, session.QueryEquipment().Worn.Select(worn => worn.Entity).ToArray(), "each ring takes a ring slot");
            Assert.AreEqual(HeroAlignmentStart + 20, session.QueryHeroStoredStat(19), "each wield on applied once, at its line");
            Assert.AreEqual(2, result.Scripts.Count);
        });
    }

    [TestMethod]
    public void A_chosen_weapon_with_item_spells_is_named_unsupported_and_nothing_moves()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var blades = BladesWith(session, content, [], [(SessionScriptPoint.WieldOn, 966)]);
            var spelled = blades.FactsB with { HasItemSpells = true };
            var result = session.WieldBestWeapon(session.Version, entity => entity == blades.A ? blades.FactsA : entity == blades.B ? spelled : null, (_, _, _) => true, AcceptInsert, null, blades.Items);
            var step = result.Steps.Single();
            Assert.AreEqual((blades.B, GameSessionFailure.ItemEffectUnsupported), (step.Unsupported, step.Failure));
            Assert.AreEqual(HeroAlignmentStart, session.QueryHeroStoredStat(19), "no script ran");
        });
    }

    [TestMethod]
    public void The_start_best_wield_into_an_empty_weapon_slot_runs_its_wield_on_at_its_line()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var blades = BladesWith(session, content, [], [(SessionScriptPoint.WieldOn, 966)]);
            var result = session.WieldStartBest(session.Version, blades.Lookup, (_, _, _) => true, AcceptInsert, blades.Items);
            Assert.AreEqual((GameSessionDisposition.Changed, blades.B), (result.Disposition, Weapon(session)));
            Assert.AreEqual(HeroAlignmentStart + 10, session.QueryHeroStoredStat(19));
        });
    }
}
