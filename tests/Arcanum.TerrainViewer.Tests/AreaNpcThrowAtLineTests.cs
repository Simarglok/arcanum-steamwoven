using Arcanum.Data.Area;
using Arcanum.TerrainViewer.Core;
using Arcanum.Data.Combat;
using Arcanum.Data.Scripts;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>ARC-SCRIPT-4451 (ledger IAT31): an NPC's throw and a critical's item drop with the shown map's use host answering: the item leaves the NPC first and the removal and throw scripts run at their lines, every effect group in action order
/// (the original's order, 0x42AB90 → 0x4B3C00 → 0x466E00 → 0x467860, 0x441980, 0x461AB0); a throw script that declines gives the item back through the NPC's pickup. On main the runs were planned before the item moved: the earlier adjust was
/// collected and the later read of it refused.</summary>
public sealed partial class AreaWorldObjectScriptTests
{
    private static readonly string ThrowNpc = AreaUseScriptHost.EntityId(ItemRow(7, NpcType)), Grenade = AreaUseScriptHost.EntityId(ItemRow(8, GenericType));

    // An object row whose script attachment array holds the given (point, script) elements.
    private static AreaObjectRecord ItemRow(int index, int type, params (int Point, int Script)[] scripts)
    {
        var fields = new List<AreaFieldValue>
        {
            new(31, AreaPresence.Array, AreaValueOrigin.Instance, null, [.. scripts.Select(s => new Arcanum.Data.Area.AreaSparseElement(s.Point, [0, 0, s.Script]))], null),
            new(18, AreaPresence.Value, AreaValueOrigin.Instance, 0u, [], null),
        };
        return new(Key(index), 0, type, 0, "p", "p", "r", "s", AreaScope.Core, null, 10 + index, 20, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [], fields, true, true, true);
    }
    private static readonly SessionItemKind GrenadeKind = new(SessionItemType.Generic, 5640, 6640, 35640);

    private static SessionCritterCombat NpcCombat(string entity)
    {
        var stats = new int[28];
        for (var i = 0; i < 8; i++) stats[i] = 8;
        stats[17] = 1; stats[25] = 20;
        var fields = new CombatFields(CombatFieldOrigin.AreaObject,
            new CombatObjectFields(16, 17102, 0, 0, 0, 0, 0, 1, 2, 0, 4, [0, 0, 0, 0, 0], 0), null, null, null, null, null,
            new CombatCritterFields(0, 0, stats, new int[12], new int[4], new int[25], 0, 0, 0, 1, 0, 0),
            new CombatNpcFields(0, 0, 0, 0, 0, 0, 0, [new(0, 0), new(0, 0), new(0, 0), new(0, 0), new(0, 0)]));
        return SessionCritterCombat.From(entity, fields).Combat!;
    }

    // The NPC holds a grenade whose scripts are the given points; its throw host is the use host's item host.
    private static (AreaItemScriptHost Items, SessionCritterCombat Combat, SessionNpcWieldScripts Wearer) NpcHoldingGrenade(GameSessionOwner session, ScriptContent content, (int Point, int Script)[] scripts)
    {
        var npcRow = ItemRow(7, NpcType);
        var map = new AreaInventoryMap(1,
            new SessionMapInventorySeed([new SessionSeedHolder(ThrowNpc, SessionHolderKind.Npc, false, true, [], [Grenade])],
                [new SessionSeedItem(Grenade, new SessionItemFacts(GrenadeKind, 5, 0, -1, null, [.. scripts.Select(s => s.Point)]), null)]),
            new Dictionary<string, AreaObjectRecord> { [ThrowNpc] = npcRow, [Grenade] = ItemRow(8, GenericType, scripts) });
        AreaUseScriptHost host = null!;
        var items = new AreaItemScriptHost(session, [map], content, shownScripts: () => host);
        host = new AreaUseScriptHost(session, 1, [npcRow], [], content, World()) { ItemScripts = items };
        Assert.AreEqual(GameSessionDisposition.Changed, session.AttachMapInventory(new(1), map.Seed).Disposition);
        var combat = NpcCombat(ThrowNpc);
        return (items, combat, new SessionNpcWieldScripts(items, combat.Target, new int[SessionCritterIndexedWrites.StatCount]));
    }

    private static SessionNpcThrow GrenadeThrow(GameSessionOwner session, SessionCritterCombat combat, SessionNpcWieldScripts wearer)
    {
        var hero = session.QueryActor().Cell;
        return new SessionNpcThrow(combat, Grenade, 3, new CellCoord(hero.X - 4, hero.Y), hero) { Scripts = wearer };
    }

    private static bool InNpcList(GameSessionOwner session) => session.QueryHolderItems(ThrowNpc)!.Any(held => held.Entity == Grenade);

    [TestMethod]
    public void An_npc_s_grenade_throw_lifts_the_item_then_runs_remove_item_and_the_throw_script_at_their_lines()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (items, combat, wearer) = NpcHoldingGrenade(session, content, [(SessionScriptPoint.RemoveItem, 961), (SessionScriptPoint.Throw, 962)]);
            var thrown = session.ThrowByNpc(session.Version, GrenadeThrow(session, combat, wearer));
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None, false), (thrown.Disposition, thrown.Failure, thrown.ScriptDeclined), thrown.Failure.ToString());
            Assert.AreEqual(HeroAlignmentStart - 100, session.QueryHeroStoredStat(19));
            Assert.IsTrue(items.GlobalFlag(AtLineFlag), "the throw script read the alignment the remove-item run had applied" + string.Join(",", thrown.Scripts.Select(r => $"{r.Point}:{r.Run.Outcome}")));
            Assert.IsFalse(InNpcList(session), "the item left the NPC's list");
            Assert.AreEqual(0, thrown.Scripts.Sum(run => run.Run.Effects.States.Count), "nothing was collected");
        });
    }

    [TestMethod]
    public void An_npc_s_declined_throw_applies_its_lines_and_takes_the_item_back_with_its_insert_item_after_the_insertion()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (items, combat, wearer) = NpcHoldingGrenade(session, content, [(SessionScriptPoint.Throw, 969), (SessionScriptPoint.InsertItem, 962)]);
            var thrown = session.ThrowByNpc(session.Version, GrenadeThrow(session, combat, wearer));
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None, true), (thrown.Disposition, thrown.Failure, thrown.ScriptDeclined), thrown.Failure.ToString());
            Assert.AreEqual(HeroAlignmentStart - 100, session.QueryHeroStoredStat(19), "the throw script's adjust applied at its line");
            Assert.IsTrue(items.GlobalFlag(AtLineFlag), "insert item read the alignment the throw script had applied");
            Assert.IsTrue(InNpcList(session), "the item is back in the NPC's list");
            Assert.AreEqual(0, thrown.Scripts.Sum(run => run.Run.Effects.States.Count), "nothing was collected");
        });
    }

    [TestMethod]
    public void An_npc_s_declined_throw_whose_get_script_refuses_leaves_the_item_on_the_ground()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (items, combat, wearer) = NpcHoldingGrenade(session, content, [(SessionScriptPoint.Throw, 969), (SessionScriptPoint.Get, 969), (SessionScriptPoint.InsertItem, 962)]);
            var thrown = session.ThrowByNpc(session.Version, GrenadeThrow(session, combat, wearer));
            Assert.IsTrue(thrown.ScriptDeclined);
            Assert.AreEqual(HeroAlignmentStart - 200, session.QueryHeroStoredStat(19), "the throw script and the get script each adjusted at their lines");
            Assert.IsFalse(InNpcList(session), "the get script refused: the item stays on the tile");
            Assert.IsFalse(items.GlobalFlag(AtLineFlag), "no insert item ran");
        });
    }

    [TestMethod]
    public void A_critical_s_npc_drop_runs_remove_item_at_its_line_after_the_item_left_the_list_and_the_next_read_sees_it()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (items, combat, wearer) = NpcHoldingGrenade(session, content, [(SessionScriptPoint.WieldOff, 961), (SessionScriptPoint.RemoveItem, 962)]);
            session.NpcWearerScripts = _ => wearer;
            var worn = new Dictionary<EquipmentSlot, SessionWearItem> { [EquipmentSlot.Weapon] = new(Grenade, new(1000, 0, 0, false)) };
            var steps = session.SpellWeaponDrop(combat.Target, worn, new CellCoord(session.QueryActor().Cell.X - 4, session.QueryActor().Cell.Y), null, out var failure);
            Assert.AreEqual(GameSessionFailure.None, failure);
            Assert.AreEqual(SessionCriticalStepOutcome.Dropped, steps.Single().Outcome);
            Assert.AreEqual(HeroAlignmentStart - 100, session.QueryHeroStoredStat(19));
            Assert.IsTrue(items.GlobalFlag(AtLineFlag), "remove item read the alignment the wield-off run had applied");
            Assert.IsFalse(InNpcList(session), "the item left the NPC's list");
        });
    }

    [TestMethod]
    public void A_critical_s_hero_drop_runs_wield_off_then_remove_item_at_their_lines_after_the_weapon_left_its_place()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var kind = new SessionItemKind(SessionItemType.Weapon, 10073, 7013, 10073);
            AreaUseScriptHost host = null!;
            var items = new AreaItemScriptHost(session, [], content, shownScripts: () => host);
            host = new AreaUseScriptHost(session, 1, [], [], content, World()) { ItemScripts = items };
            session.AttachItemScripts(prototype => prototype == kind.Prototype ? [new(SessionScriptPoint.WieldOff, 961, 0, 0), new(SessionScriptPoint.RemoveItem, 962, 0, 0)] : null);
            var entity = session.NextObjectEntity(SessionObjectOrigin.Made)!;
            Assert.IsNotNull(session.CreateMadeItem(new(entity, kind, SessionCreatePlace.HeroList, new SessionItemWeight(1, 0, 0))));
            var sword = new EquipmentItem { Kind = EquipmentItemKind.Weapon, HitPoints = 1000, MaxHitPoints = 1000, Weapon = new EquipmentWeapon { Skill = CombatSkill.Melee, Damage = DamageRanges.None with { Normal = new(1, 2) }, SpeedFactor = 15 } };
            Assert.AreEqual(GameSessionDisposition.Changed, session.Equip(session.Version, entity, EquipmentSlot.Weapon,
                new SessionWearableItem(kind, [SessionScriptPoint.WieldOff, SessionScriptPoint.RemoveItem], false, sword), (_, _) => true, AcceptInsert, items).Disposition);
            Assert.IsFalse(items.GlobalFlag(AtLineFlag));
            session.HeroWearerScripts = () => items;
            var worn = new Dictionary<EquipmentSlot, SessionWearItem> { [EquipmentSlot.Weapon] = new(entity, new(1000, 0, 0, false)) };
            var steps = session.SpellWeaponDrop(SessionLifeTarget.Hero, worn, null, null, out var failure);
            Assert.AreEqual(GameSessionFailure.None, failure);
            Assert.AreEqual(SessionCriticalStepOutcome.Dropped, steps.Single().Outcome);
            Assert.AreEqual(HeroAlignmentStart - 100, session.QueryHeroStoredStat(19));
            Assert.IsTrue(items.GlobalFlag(AtLineFlag), "remove item read the alignment the wield-off run had applied");
            Assert.AreEqual(0, session.QueryEquipment().Worn.Count, "the weapon left its place");
        });
    }

    // A wielded dagger of the NPC (weapon slot, DefaultThrows): its row holds the given scripts, the NPC's critter fields train throwing.
    private static (AreaItemScriptHost Items, SessionCritterCombat Combat, SessionNpcWieldScripts Wearer) NpcWieldingDagger(GameSessionOwner session, ScriptContent content, (int Point, int Script)[] scripts, Func<int, Arcanum.Data.Characters.EffectRule?>? effectRules = null, bool invulnerable = false)
    {
        var npcRow = ItemRow(7, NpcType);
        var kind = new SessionItemKind(SessionItemType.Weapon, 2001, 3001, 32001);
        var map = new AreaInventoryMap(1,
            new SessionMapInventorySeed([new SessionSeedHolder(ThrowNpc, SessionHolderKind.Npc, false, true, [], [Grenade])],
                [new SessionSeedItem(Grenade, new SessionItemFacts(kind, 5, 0, (int)EquipmentSlot.Weapon, null, [.. scripts.Select(s => s.Point)]) { Invulnerable = invulnerable }, null)]),
            new Dictionary<string, AreaObjectRecord> { [ThrowNpc] = npcRow, [Grenade] = ItemRow(8, 5, scripts) });
        AreaUseScriptHost host = null!;
        var items = new AreaItemScriptHost(session, [map], content, effectRules, shownScripts: () => host);
        // ARC-SCRIPT-4411: the use host puts an effect on the wearer through its life target when the test gives rules.
        SessionLifeTarget? life = null;
        host = new AreaUseScriptHost(session, 1, [npcRow], [], content, effectRules is null ? World() : World() with { NpcEffectTarget = entity => entity == ThrowNpc ? life : null }) { ItemScripts = items };
        Assert.AreEqual(GameSessionDisposition.Changed, session.AttachMapInventory(new(1), map.Seed).Disposition);
        var stats = new int[28];
        for (var i = 0; i < 8; i++) stats[i] = 8;
        stats[17] = 1; stats[25] = 20;
        var skills = new int[12];
        skills[(int)BasicCombatSkill.Throwing] = 5;
        var dagger = new CombatFields(CombatFieldOrigin.AreaObject, new CombatObjectFields(5, 5000, 0, 0, 0, 0, 0, 10, 0, 0, 4, [0, 0, 0, 0, 0], 0),
            new CombatItemFields(0, 15, 1, 0, 0, 0, (int)EquipmentSlot.Weapon, [10000, 10000, 10000, 10000, 10000], 0, 0, CombatItemArt.ItemArtType << 28, 0),
            new CombatWeaponFields(CombatWeaponFlags.DefaultThrows, CombatWeaponSkill.Melee, 0, 0, [new(2, 6), new(0, 0), new(0, 0), new(0, 0), new(0, 0)],
                [0, 0, 0, 0, 0], 10, 0, 1, 0, 0, 0, 10000, 0, 0, 0, 0, 0, 0, 0), null, null, null, null, null);
        var fields = new CombatFields(CombatFieldOrigin.AreaObject, new CombatObjectFields(16, 17102, 0, 0, 0, 0, 0, 1, 2, 0, 4, [0, 0, 0, 0, 0], 0), null, null, null, null, null,
            new CombatCritterFields(0, 0, stats, skills, new int[4], new int[25], 0, 0, 0, 1, 0, 0),
            new CombatNpcFields(0, 0, 0, 0, 0, 0, 0, [new(0, 0), new(0, 0), new(0, 0), new(0, 0), new(0, 0)]));
        var build = SessionCritterCombat.From(ThrowNpc, fields, [dagger]);
        Assert.AreEqual(SessionCritterCombatFailure.None, build.Failure);
        life = build.Combat!.Target;
        return (items, build.Combat!, new SessionNpcWieldScripts(items, build.Combat!.Target, new int[SessionCritterIndexedWrites.StatCount]));
    }

    [TestMethod]
    public void An_npc_s_wielded_weapon_thrown_at_a_location_runs_wield_off_remove_item_and_the_throw_script_at_their_lines_and_leaves_no_lift_behind()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (items, combat, wearer) = NpcWieldingDagger(session, content, [(SessionScriptPoint.WieldOff, 961), (SessionScriptPoint.RemoveItem, 966), (SessionScriptPoint.Throw, 962)]);
            var hero = session.QueryActor().Cell;
            var worn = new Dictionary<EquipmentSlot, SessionWearItem> { [EquipmentSlot.Weapon] = new(Grenade, new(20, 0, 0, false)) };
            var thrown = session.ThrowByNpc(session.Version, new SessionNpcThrow(combat, Grenade, 15, new CellCoord(hero.X - 4, hero.Y), hero) { ThrowerWorn = worn, Scripts = wearer });
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (thrown.Disposition, thrown.Failure), thrown.Failure.ToString());
            Assert.AreEqual(HeroAlignmentStart - 100 + 10, session.QueryHeroStoredStat(19), "wield off and remove item applied at their lines");
            Assert.IsFalse(items.GlobalFlag(AtLineFlag), "the throw script read 210, not 200");
            Assert.IsFalse(InNpcList(session), "the weapon left the NPC's list");
            Assert.AreEqual(3, thrown.Scripts.Count);
            // The lift's exemption ended with the throw: a wear check of the NPC that names the dropped weapon refuses it.
            Assert.AreEqual(GameSessionFailure.InvalidWear, session.ApplyArmorWear(session.Version, new SessionWearSide { Life = combat.Target, Worn = worn }).Failure);
        });
    }
}
