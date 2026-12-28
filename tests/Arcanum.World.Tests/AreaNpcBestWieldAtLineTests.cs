using Arcanum.Data.Area;
using Arcanum.Data.Characters;
using Arcanum.Data.Combat;
using Arcanum.Data.Scripts;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Items;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>ARC-SCRIPT-4485 (ledger IAT46; exe 0x4654F0 over the slots 1000 to 1008): an NPC's best-items wield (the AI gate's CHECK_WIELD and CHECK_WEAPON, the regeneration's wield) over the shown map's use host answering: each slot's move is made, then the
/// scripts of its moves run at their lines in the original's order, so a later script (of the same slot or of a later slot) reads what an earlier one did and a later slot's choice reads the values an earlier slot's scripts left. On main the runs were planned
/// (collected, then committed together), so a read of a flag an earlier run set refused the scripted move and nothing was worn. Invented content and items, no original data.</summary>
public sealed partial class AreaWorldObjectScriptTests
{
    private static readonly SessionItemKind NpcBladeA = new(SessionItemType.Weapon, 10091, 7021, 10091), NpcBladeB = new(SessionItemType.Weapon, 10092, 7022, 10092), NpcHelm = new(SessionItemType.Armor, 10093, 7023, 10093);
    private static readonly string BestNpc = AreaUseScriptHost.EntityId(ItemRow(20, NpcType)), BestA = AreaUseScriptHost.EntityId(ItemRow(21, 5)), BestB = AreaUseScriptHost.EntityId(ItemRow(22, 5)),
        BestHelm = AreaUseScriptHost.EntityId(ItemRow(23, 5));

    private sealed class BestWorld(AreaItemScriptHost items, SessionNpcWieldScripts wearer, Func<string, SessionWearableItem?> wear, SessionInsertCheck insert, SessionWearArtCheck art) : ISessionRestockWorld
    {
        public LifeFacts? CritterFacts(SessionMapId map, string entity) => null;
        public RestockHolder? RestockFacts(SessionMapId map, string entity) => entity == BestNpc ? new(RestockHolderKind.Npc, 1, false, false, 0, false) : null;
        public string? RestockMerchant(SessionMapId map, string container) => null;
        public bool Persistent(SessionMapId map, string item) => true;
        public SessionRestockSet RestockSet(int source) => new(SessionRestockSetStatus.Read, new RestockSet(0, 0, []));
        public SessionRestockItem? RestockItem(int basicPrototype) => null;
        public SessionItemKind RestockPileKind => new(SessionItemType.Gold, 9056, 3200, 33200);
        public SessionInsertCheck RestockInsertCheck(SessionMapId map, string holder) => insert;
        public ISessionItemScriptHost? ItemScripts(SessionMapId map) => items;
        public SessionNpcWielder? RestockWielder(SessionMapId map, string npc) =>
            new(new EquipmentWearer(), new EquipmentChooser { MeleeLevel = 10, BowLevel = 10 }, item => wear(item.Entity), (slot, item, _) => art(slot, item));
        public SessionNpcWieldScripts? NpcWieldScripts(SessionMapId map, string npc) => wearer;
    }

    private static SessionWearableItem BladeFacts(SessionItemKind kind, int max, params (int Point, int Script)[] scripts) => new(kind, [.. scripts.Select(s => s.Point)], false, Blade(max)) { Worth = max, IdentifiedFlag = true };

    private static SessionWearableItem HelmFacts(params (int Point, int Script)[] scripts) => new(NpcHelm, [.. scripts.Select(s => s.Point)], false,
        new EquipmentItem { Kind = EquipmentItemKind.Armor, Armor = new EquipmentArmor { Coverage = ArmorCoverage.Helmet, Sizes = ArmorSizes.Medium, AcAdjustment = 5 } }) { Worth = 50, IdentifiedFlag = true };

    // The NPC wears blade A (weapon slot) and carries the stronger blade B and a helmet, each with the given item scripts; the host's wear facts name the same points.
    private static (AreaItemScriptHost Items, BestWorld World, SessionLifeTarget Target) NpcWithBlades(GameSessionOwner session, ScriptContent content, (int Point, int Script)[] a, (int Point, int Script)[] b, (int Point, int Script)[] helm,
        SessionInsertCheck? insert = null, Func<int, EffectRule?>? effectRules = null, SessionWearArtCheck? art = null, string? spelled = null)
    {
        var npcRow = ItemRow(20, NpcType);
        var rows = new Dictionary<string, AreaObjectRecord> { [BestNpc] = npcRow, [BestA] = ItemRow(21, 5, a), [BestB] = ItemRow(22, 5, b), [BestHelm] = ItemRow(23, 5, helm) };
        var map = new AreaInventoryMap(1,
            new SessionMapInventorySeed([new SessionSeedHolder(BestNpc, SessionHolderKind.Npc, false, true, [], [BestA, BestB, BestHelm])],
                [new SessionSeedItem(BestA, new SessionItemFacts(NpcBladeA, 5, 0, (int)EquipmentSlot.Weapon, null, [.. a.Select(s => s.Point)]), null),
                 new SessionSeedItem(BestB, new SessionItemFacts(NpcBladeB, 5, 0, 0, null, [.. b.Select(s => s.Point)]), null),
                 new SessionSeedItem(BestHelm, new SessionItemFacts(NpcHelm, 5, 0, 1, null, [.. helm.Select(s => s.Point)]), null)]), rows);
        AreaUseScriptHost host = null!;
        var items = new AreaItemScriptHost(session, [map], content, effectRules, shownScripts: () => host);
        SessionLifeTarget? life = null;
        host = new AreaUseScriptHost(session, 1, [npcRow], [], content, effectRules is null ? World() : World() with { NpcEffectTarget = entity => entity == BestNpc ? life : null }) { ItemScripts = items };
        Assert.AreEqual(GameSessionDisposition.Changed, session.AttachMapInventory(new(1), map.Seed).Disposition);
        var stats = new int[28];
        for (var i = 0; i < 8; i++) stats[i] = 8;
        stats[17] = 1; stats[25] = 20;
        var fields = new CombatFields(CombatFieldOrigin.AreaObject, new CombatObjectFields(16, 17102, 0, 0, 0, 0, 0, 1, 2, 0, 4, [0, 0, 0, 0, 0], 0), null, null, null, null, null,
            new CombatCritterFields(0, 0, stats, new int[12], new int[4], new int[25], 0, 0, 0, 1, 0, 0),
            new CombatNpcFields(0, 0, 0, 0, 0, 0, 0, [new(0, 0), new(0, 0), new(0, 0), new(0, 0), new(0, 0)]));
        var build = SessionCritterCombat.From(BestNpc, fields, []);
        Assert.AreEqual(SessionCritterCombatFailure.None, build.Failure);
        life = build.Combat!.Target;
        var wearer = new SessionNpcWieldScripts(items, life, EightsStored());
        SessionWearableItem? Plain(string entity) => entity == BestA ? BladeFacts(NpcBladeA, 10, a) : entity == BestB ? BladeFacts(NpcBladeB, 30, b) : entity == BestHelm ? HelmFacts(helm) : null;
        SessionWearableItem? Wear(string entity) => Plain(entity) is { } facts ? facts with { HasItemSpells = entity == spelled } : null;
        return (items, new BestWorld(items, wearer, Wear, insert ?? (_ => SessionInsertVerdict.Accepted), art ?? ((_, _) => true)), life);
    }

    private static string? NpcWornIn(GameSessionOwner session, EquipmentSlot slot) => session.QueryNpcWorn(BestNpc)!.Worn.Where(worn => worn.Slot == slot).Select(worn => worn.Item).FirstOrDefault();

    [TestMethod]
    public void The_gate_s_weapon_rewield_wields_the_better_blade_and_its_wield_on_reads_the_occupant_s_wield_off_applied_at_its_line()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (items, world, _) = NpcWithBlades(session, content, [(SessionScriptPoint.WieldOff, 977)], [(SessionScriptPoint.WieldOn, 978)], []);
            var result = session.RewieldNpc(session.Version, BestNpc, allSlots: false, world);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (result.Disposition, result.Failure));
            Assert.AreEqual(BestB, NpcWornIn(session, EquipmentSlot.Weapon), "the stronger blade is wielded");
            var step = result.Steps.Single();
            Assert.AreEqual((EquipmentSlot.Weapon, BestA, BestB), (step.Slot, step.TakenOff, step.Wielded));
            Assert.IsTrue(items.GlobalFlag(2353), "the occupant's wield off applied");
            Assert.IsTrue(items.GlobalFlag(AtLineFlag), "the new blade's wield on read the flag the occupant's wield off had applied");
            CollectionAssert.AreEqual(new[] { (SessionScriptPoint.WieldOff, BestA), (SessionScriptPoint.WieldOn, BestB) }, result.Scripts.Select(run => (run.Point, run.Attachee)).ToArray());
        });
    }

    [TestMethod]
    public void An_occupant_that_fails_the_wear_check_is_taken_off_and_its_scripts_run_before_the_choice_of_the_slot()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            // The worn blade A has no art for the wearer: the original unwields it (wield off, 977) and chooses over what is left; the stronger blade B's wield on (978) reads the flag the take-off applied.
            var (items, world, _) = NpcWithBlades(session, content, [(SessionScriptPoint.WieldOff, 977)], [(SessionScriptPoint.WieldOn, 978)], [], art: (_, facts) => facts.Kind != NpcBladeA);
            var before = session.Version.Revision;
            var result = session.RewieldNpc(session.Version, BestNpc, allSlots: false, world);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (result.Disposition, result.Failure));
            Assert.AreEqual(BestB, NpcWornIn(session, EquipmentSlot.Weapon));
            var step = result.Steps.Single();
            Assert.AreEqual((EquipmentSlot.Weapon, BestA, BestB), (step.Slot, step.TakenOff, step.Wielded), "one step: the take-off, then the wield");
            Assert.IsTrue(items.GlobalFlag(AtLineFlag), "the wield on read the flag the take-off's wield off had applied");
            CollectionAssert.AreEqual(new[] { (SessionScriptPoint.WieldOff, BestA), (SessionScriptPoint.WieldOn, BestB) }, result.Scripts.Select(run => (run.Point, run.Attachee)).ToArray());
            Assert.IsTrue(session.Version.Revision > before);
        });
    }

    [TestMethod]
    public void A_wield_off_script_reads_the_npc_s_items_live_and_the_move_is_made_before_it()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            // 992 asks whether the NPC holds the blade named 7022: a planned run cannot answer it mid-move and gave the scripted swap up.
            var (items, world, _) = NpcWithBlades(session, content, [(SessionScriptPoint.WieldOff, 992)], [], []);
            var result = session.RewieldNpc(session.Version, BestNpc, allSlots: false, world);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (result.Disposition, result.Failure));
            Assert.AreEqual(BestB, NpcWornIn(session, EquipmentSlot.Weapon));
            Assert.IsTrue(items.GlobalFlag(AtLineFlag), "the wield off read the NPC's items as the world holds them");
        });
    }

    [TestMethod]
    public void The_gate_s_full_rewield_runs_the_helmet_s_wield_on_before_the_weapon_s_and_the_weapon_reads_it()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            // Slot 1000 (the helmet) is walked before slot 1004 (the weapon): the helmet's wield on sets the flag, the new blade's wield on reads it.
            var (items, world, _) = NpcWithBlades(session, content, [], [(SessionScriptPoint.WieldOn, 978)], [(SessionScriptPoint.WieldOn, 977)]);
            var result = session.RewieldNpc(session.Version, BestNpc, allSlots: true, world);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (result.Disposition, result.Failure));
            Assert.AreEqual(BestHelm, NpcWornIn(session, EquipmentSlot.Helmet));
            Assert.AreEqual(BestB, NpcWornIn(session, EquipmentSlot.Weapon));
            Assert.IsTrue(items.GlobalFlag(AtLineFlag), "the weapon's wield on read what the earlier slot's script applied");
            CollectionAssert.AreEqual(new[] { (SessionScriptPoint.WieldOn, BestHelm), (SessionScriptPoint.WieldOn, BestB) }, result.Scripts.Select(run => (run.Point, run.Attachee)).ToArray(), "slot order");
        });
    }

    [TestMethod]
    public void A_later_slot_s_choice_and_scripts_read_the_effect_an_earlier_slot_s_script_put_on_the_npc()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            // The helmet's wield on puts the strength effect on the NPC (975); the new blade's wield on reads the NPC's strength and sets the flag when it is 9 (976).
            var (items, world, life) = NpcWithBlades(session, content, [], [(SessionScriptPoint.WieldOn, 976)], [(SessionScriptPoint.WieldOn, 975)], effectRules: NpcStrengthRules);
            var result = session.RewieldNpc(session.Version, BestNpc, allSlots: true, world);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (result.Disposition, result.Failure));
            Assert.AreEqual(BestB, NpcWornIn(session, EquipmentSlot.Weapon), "the weapon choice after the helmet's script went on");
            Assert.AreEqual(1, session.QueryNpcEffects(life)!.Entries.Count(entry => entry.Number == NpcStrengthEffect), "the effect applied at its line");
            Assert.IsTrue(items.GlobalFlag(AtLineFlag), "the blade's wield on read the strength the helmet's effect gave");
        });
    }

    [TestMethod]
    public void A_refused_insert_check_puts_the_occupant_back_and_runs_its_wield_off_and_wield_on()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            var (items, world, _) = NpcWithBlades(session, content, [(SessionScriptPoint.WieldOn, 977), (SessionScriptPoint.WieldOff, 977)], [(SessionScriptPoint.WieldOn, 978)], [],
                insert: _ => SessionInsertVerdict.NoRoom);
            var result = session.RewieldNpc(session.Version, BestNpc, allSlots: false, world);
            Assert.IsNull(session.QueryNpcWorn(BestNpc), "nothing moved: the occupant is worn as the map's data has it");
            var step = result.Steps.Single();
            Assert.AreEqual((SessionInsertVerdict.NoRoom, (string?)null), (step.Verdict, step.Wielded));
            CollectionAssert.AreEqual(new[] { (SessionScriptPoint.WieldOff, BestA), (SessionScriptPoint.WieldOn, BestA) },
                result.Scripts.Select(run => (run.Point, run.Attachee)).ToArray(), "the occupant's wield off ran, and its wield on again when it went back");
        });
    }

    [TestMethod]
    public void A_regeneration_s_wield_applies_its_moves_at_their_lines_in_the_slot_order()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            // The occupant's wield off (992) asks what the NPC holds, which a planned run could not answer; the helmet's wield on (977) comes first in the slot order.
            var (items, world, _) = NpcWithBlades(session, content, [(SessionScriptPoint.WieldOff, 992)], [(SessionScriptPoint.WieldOn, 978)], [(SessionScriptPoint.WieldOn, 977)]);
            var result = session.RegenerateInventory(session.Version, BestNpc, world);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (result.Disposition, result.Regeneration!.Wield!.Failure));
            Assert.AreEqual(BestHelm, NpcWornIn(session, EquipmentSlot.Helmet));
            Assert.AreEqual(BestB, NpcWornIn(session, EquipmentSlot.Weapon));
            Assert.IsTrue(items.GlobalFlag(AtLineFlag), "the wield off read the NPC's items live and the weapon's wield on read the flag the helmet's wield on applied at its line");
        });
    }

    [TestMethod]
    public void A_wield_on_the_session_refuses_after_an_applied_line_keeps_the_blade_worn_and_the_walk_goes_on_IAD4()
    {
        WithContent(content =>
        {
            using var session = HeroAt(HeroAlignmentStart);
            // 964 adjusts the hero's alignment and then queues a slide the item event cannot apply: its run is refused after a line applied.
            var (_, world, _) = NpcWithBlades(session, content, [], [(SessionScriptPoint.WieldOn, 964)], [(SessionScriptPoint.WieldOn, 977)]);
            var result = session.RewieldNpc(session.Version, BestNpc, allSlots: true, world);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.ItemScriptUnsupported), (result.Disposition, result.Failure));
            Assert.AreEqual(BestB, NpcWornIn(session, EquipmentSlot.Weapon), "a script never undoes the move");
            Assert.AreEqual(BestHelm, NpcWornIn(session, EquipmentSlot.Helmet));
        });
    }
}
