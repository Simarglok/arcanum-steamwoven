using Arcanum.Data.Scripts;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Items;
using Arcanum.Session;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>ARC-SCRIPT-4471 (ledger IAT35): a critical hit's weapon break take-off and its destroy-weapon step with the shown map's use host answering: the weapon leaves its worn place first and wield off (25), remove item (28)
/// and, for the break, insert item (21) run at their lines, every effect group (the original's order, 0x43F1C0 → 0x464C80 → 0x466E00 → 0x467860, 0x466640, 0x43CCA0). On main the NPC's break take-off planned the runs before the item moved
/// and a destroyed worn weapon ran no removal scripts at all.</summary>
public sealed partial class AreaWorldObjectScriptTests
{
    private static ItemDurabilityResult BreakFor(GameSessionOwner session, string entity, bool destroy) => destroy
        ? session.DestroyItem(session.Version, entity, new(20, 0, 0, false), destroyPoint: true)
        : session.DamageItem(session.Version, entity, new(20, 0, 0, false), 20, destroyPoint: true, new HeldItemBreak(null));

    private static bool Worn(GameSessionOwner session) => session.QueryHolderItems(ThrowNpc)!.Single(held => held.Entity == Grenade).Facts.Worn;

    [TestMethod]
    public void An_npc_s_broken_weapon_is_taken_off_then_wield_off_and_remove_item_run_at_their_lines()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (items, combat, wearer) = NpcWieldingDagger(session, content, [(SessionScriptPoint.WieldOff, 961), (SessionScriptPoint.RemoveItem, 962)]);
            session.NpcWearerScripts = _ => wearer;
            var result = BreakFor(session, Grenade, destroy: false);
            Assert.AreEqual(ItemBreakStep.Broken, result.Break);
            Assert.AreEqual(HeroAlignmentStart - 100, session.QueryHeroStoredStat(19));
            Assert.IsTrue(items.GlobalFlag(AtLineFlag), "remove item read the alignment the wield-off run had applied");
            Assert.IsFalse(Worn(session), "the weapon is in the NPC's pack");
        });
    }

    [TestMethod]
    public void An_npc_s_broken_weapon_runs_insert_item_after_the_wield_off_lines_applied()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (items, combat, wearer) = NpcWieldingDagger(session, content, [(SessionScriptPoint.WieldOff, 961), (SessionScriptPoint.InsertItem, 962)]);
            session.NpcWearerScripts = _ => wearer;
            BreakFor(session, Grenade, destroy: false);
            Assert.AreEqual(HeroAlignmentStart - 100, session.QueryHeroStoredStat(19));
            Assert.IsTrue(items.GlobalFlag(AtLineFlag), "insert item read the alignment the wield-off run had applied");
            Assert.IsFalse(Worn(session));
        });
    }

    [TestMethod]
    public void An_npc_s_destroyed_weapon_runs_wield_off_then_remove_item_at_their_lines_before_it_is_deleted()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (items, combat, wearer) = NpcWieldingDagger(session, content, [(SessionScriptPoint.WieldOff, 961), (SessionScriptPoint.RemoveItem, 962)]);
            session.NpcWearerScripts = _ => wearer;
            var result = BreakFor(session, Grenade, destroy: true);
            Assert.AreEqual(ItemBreakStep.Deleted, result.Break);
            Assert.AreEqual(HeroAlignmentStart - 100, session.QueryHeroStoredStat(19));
            Assert.IsTrue(items.GlobalFlag(AtLineFlag), "remove item read the alignment the wield-off run had applied");
            Assert.IsTrue(session.IsItemDestroyed(Grenade));
        });
    }

    // The hero wields a sword whose scripts are the given points (as the critical drop test of IAT31 does).
    private static (AreaItemScriptHost Items, string Entity) HeroWieldingSword(GameSessionOwner session, ScriptContent content, params (int Point, int Script)[] scripts)
    {
        var kind = new SessionItemKind(SessionItemType.Weapon, 10073, 7013, 10073);
        AreaUseScriptHost host = null!;
        var items = new AreaItemScriptHost(session, [], content, shownScripts: () => host);
        host = new AreaUseScriptHost(session, 1, [], [], content, World()) { ItemScripts = items };
        session.AttachItemScripts(prototype => prototype == kind.Prototype ? [.. scripts.Select(s => new SessionPrototypeScript(s.Point, s.Script, 0, 0))] : null);
        var entity = session.NextObjectEntity(SessionObjectOrigin.Made)!;
        Assert.IsNotNull(session.CreateMadeItem(new(entity, kind, SessionCreatePlace.HeroList, new SessionItemWeight(1, 0, 0))));
        var sword = new EquipmentItem { Kind = EquipmentItemKind.Weapon, HitPoints = 20, MaxHitPoints = 20, Weapon = new EquipmentWeapon { Skill = CombatSkill.Melee, Damage = DamageRanges.None with { Normal = new(1, 2) }, SpeedFactor = 15 } };
        Assert.AreEqual(GameSessionDisposition.Changed, session.Equip(session.Version, entity, EquipmentSlot.Weapon,
            new SessionWearableItem(kind, [.. scripts.Select(s => s.Point)], false, sword), (_, _) => true, AcceptInsert, items).Disposition);
        session.HeroWearerScripts = () => items;
        return (items, entity);
    }

    [TestMethod]
    public void The_heros_broken_weapon_runs_wield_off_then_remove_item_then_insert_item_at_their_lines()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (items, entity) = HeroWieldingSword(session, content, (SessionScriptPoint.WieldOff, 961), (SessionScriptPoint.InsertItem, 962));
            Assert.IsFalse(items.GlobalFlag(AtLineFlag));
            var result = session.DamageItem(session.Version, entity, new(20, 0, 0, false), 20, destroyPoint: true, new HeldItemBreak(null));
            Assert.AreEqual(ItemBreakStep.Broken, result.Break);
            Assert.AreEqual(HeroAlignmentStart - 100, session.QueryHeroStoredStat(19));
            Assert.IsTrue(items.GlobalFlag(AtLineFlag), "insert item read the alignment the wield-off run had applied");
            Assert.AreEqual(0, session.QueryEquipment().Worn.Count);
        });
    }

    [TestMethod]
    public void The_heros_destroyed_weapon_runs_wield_off_then_remove_item_at_their_lines_before_it_is_deleted()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (items, entity) = HeroWieldingSword(session, content, (SessionScriptPoint.WieldOff, 961), (SessionScriptPoint.RemoveItem, 962));
            var result = session.DestroyItem(session.Version, entity, new(20, 0, 0, false), destroyPoint: true);
            Assert.AreEqual(ItemBreakStep.Deleted, result.Break);
            Assert.AreEqual(HeroAlignmentStart - 100, session.QueryHeroStoredStat(19));
            Assert.IsTrue(items.GlobalFlag(AtLineFlag), "remove item read the alignment the wield-off run had applied");
            Assert.IsTrue(session.IsItemDestroyed(entity));
            Assert.AreEqual(0, session.QueryEquipment().Worn.Count);
        });
    }
}
