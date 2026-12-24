using Arcanum.Simulation.Equipment;
using Arcanum.Session;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>ARC-SCRIPT-4496 (ledger IAT38, WB1, WB5; exe 0x465170, 0x464C50 → 0x464C80): the take-off branch of the hero's at-line best-wield. A worn item that fails the wear check comes off before the choice, which reads what the take-off's
/// scripts left; a refused take-off does not end the slot; the weapon slot with no choice is emptied; outside the weapon slot the worn item's worth is the bar to beat. Invented content and items, no original data.</summary>
public sealed partial class AreaWorldObjectScriptTests
{
    // The art lookup refuses blade A: the worn weapon then fails the wear check (the weapon slot asks it).
    private static readonly SessionWieldArtCheck NotBladeA = (_, item, _) => item.Kind != BladeA;

    private static void WearBladeA(GameSessionOwner session, Blades blades) => Assert.AreEqual(GameSessionDisposition.Changed,
        session.Equip(session.Version, blades.A, EquipmentSlot.Weapon, blades.FactsA, (_, _) => true, AcceptInsert, blades.Items).Disposition);

    [TestMethod]
    public void An_ineligible_weapon_is_taken_off_and_the_choice_reads_the_list_its_wield_off_left_ARC_SCRIPT_4496()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            // The wield off of blade A destroys the item named 7012, which is blade B.
            var blades = BladesWith(session, content, [(SessionScriptPoint.WieldOff, 967)], []);
            WearBladeA(session, blades);
            var result = session.WieldBestWeapon(session.Version, blades.Lookup, NotBladeA, AcceptInsert, null, blades.Items);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (result.Disposition, result.Failure), "blade B left the list the choice reads");
            Assert.IsTrue(session.IsItemDestroyed(blades.B));
            Assert.IsNull(Weapon(session), "blade A failed the wear check and nothing else is left to wield");
            var step = result.Steps.Single();
            Assert.AreEqual((blades.A, (string?)null), (step.TakenOff, step.Wielded));
        });
    }

    [TestMethod]
    public void A_refused_take_off_does_not_end_the_slot_and_the_choice_swaps_the_occupant_out_ARC_SCRIPT_4496()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var blades = BladesWith(session, content, [], []);
            WearBladeA(session, blades);
            // No room for the take-off; the swap has it (blade B left the pack first).
            var asked = 0;
            var result = session.WieldBestWeapon(session.Version, blades.Lookup, NotBladeA, _ => asked++ == 0 ? SessionInsertVerdict.NoRoom : SessionInsertVerdict.Accepted, null, blades.Items);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (result.Disposition, result.Failure));
            Assert.AreEqual(blades.B, Weapon(session));
            var step = result.Steps.Single();
            Assert.AreEqual((blades.A, blades.B, (SessionInsertVerdict?)SessionInsertVerdict.NoRoom), (step.TakenOff, step.Wielded, step.Verdict), "the refusal is recorded and the swap made");
        });
    }

    [TestMethod]
    public void With_no_weapon_to_choose_the_worn_weapon_that_passes_the_wear_check_is_taken_off_ARC_SCRIPT_4496()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var blades = BladesWith(session, content, [(SessionScriptPoint.WieldOff, 961)], []);
            // Blade A needs ammunition the hero lacks: it passes the wear check and scores nothing; blade B fails the check.
            var empty = blades.FactsA with { Item = blades.FactsA.Item with { Weapon = blades.FactsA.Item.Weapon! with { AmmoType = 1, AmmoConsumption = 1 } } };
            Assert.AreEqual(GameSessionDisposition.Changed, session.Equip(session.Version, blades.A, EquipmentSlot.Weapon, empty, (_, _) => true, AcceptInsert, blades.Items).Disposition);
            var result = session.WieldBestWeapon(session.Version, entity => entity == blades.A ? empty : blades.Lookup(entity), (_, item, _) => item.Kind != BladeB, AcceptInsert, null, blades.Items);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (result.Disposition, result.Failure));
            Assert.IsNull(Weapon(session), "no weapon was chosen: the slot is emptied");
            Assert.AreEqual(blades.A, result.Steps.Single().TakenOff);
            Assert.AreEqual(HeroAlignmentStart - 100, session.QueryHeroStoredStat(19), "its wield off ran");
        });
    }

    [TestMethod]
    public void Outside_the_weapon_slot_the_worn_item_s_worth_is_the_bar_the_choice_has_to_beat_ARC_SCRIPT_4496()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            AreaUseScriptHost host = null!;
            var items = new AreaItemScriptHost(session, [], content, shownScripts: () => host);
            host = new AreaUseScriptHost(session, 1, [], [], content, World()) { ItemScripts = items };
            SessionWearableItem Helmet(int name, int worth, out string entity)
            {
                var kind = new SessionItemKind(SessionItemType.Armor, 10090 + name, 7100 + name, 10090 + name);
                entity = session.NextObjectEntity(SessionObjectOrigin.Made)!;
                Assert.IsNotNull(session.CreateMadeItem(new(entity, kind, SessionCreatePlace.HeroList, new SessionItemWeight(1, 0, 0))));
                return new(kind, [], false, new EquipmentItem { Kind = EquipmentItemKind.Armor, Armor = new EquipmentArmor { Coverage = ArmorCoverage.Helmet } }) { Worth = worth, IdentifiedFlag = true };
            }

            var worn = Helmet(1, 30, out var first);
            var cheaper = Helmet(2, 20, out var second);
            Assert.AreEqual(GameSessionDisposition.Changed, session.Equip(session.Version, first, EquipmentSlot.Helmet, worn, (_, _) => true, AcceptInsert, items).Disposition);
            EquipBestResult Best(SessionWearableItem other) => session.EquipBest(session.Version, entity => entity == first ? worn : entity == second ? other : null, (_, _, _) => true, AcceptInsert, items);
            var kept = Best(cheaper);
            Assert.AreEqual((GameSessionDisposition.NoChange, first), (kept.Disposition, session.QueryEquipment().Worn.Single().Entity), "the cheaper helmet does not beat the worn one");
            var taken = Best(cheaper with { Worth = 40 });
            Assert.AreEqual((GameSessionDisposition.Changed, second), (taken.Disposition, session.QueryEquipment().Worn.Single().Entity), "a dearer one does");
        });
    }
}
