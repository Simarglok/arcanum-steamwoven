using System.Buffers.Binary;
using Arcanum.Data.Area;
using Arcanum.Data.Combat;
using Arcanum.Data.Content;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>ARC-SCRIPT-1481 (ledger VT1–VT6): the vitals commands of the use host's set (get hit points 107, get fatigue points 108, heal poison 128, and get stat of the poison level 24) over an invented content stack and map, for the PC (the session's
/// life) and an NPC of the shown map (the world's <see cref="AreaScriptWorld.Vitals"/>); the writes go to <see cref="AreaScriptWorld.ScriptHealLife"/>. The food use script 30282 itself is checked against the installed data in the opt-in test.</summary>
[TestClass]
public sealed class AreaVitalScriptTests
{
    private const byte Triggerer = 0, Attachee = 1, Local = 2, Number = 3, Extra = 12;
    private const int ReadScript = 811, PcScript = 812, NegativeScript = 813, PoisonScript = 814, EatScript = 815, KeepScript = 816, EatAndCountScript = 817, CountOnlyScript = 818, EatThenRatioScript = 819;

    private static AreaObjectKey Key(int index) => new(new string('a', 64), 1, AreaSourceKind.Mobile, 1, index, index * 100L, new string((char)('a' + index), 64), 100);
    private static AreaObjectRecord Row(int index, int type, int script)
    {
        var fields = new List<AreaFieldValue>
        {
            new(31, AreaPresence.Array, AreaValueOrigin.Instance, null, [new(ScrPoint.Use, [0, 0, script])], null),
            new(18, AreaPresence.Value, AreaValueOrigin.Instance, 0u, [], null),
        };
        return new(Key(index), 0, type, 0, "p", "p", "r", "s", AreaScope.Core, null, 10 + index, 20, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [], fields, true, true, true);
    }

    private readonly record struct Clause(int Type, params (byte Kind, int Value)[] Operands);
    private static (byte, int) N(int value) => (Number, value);
    private static (Clause, Clause, Clause) Do(Clause action) => (new(0), action, new(0));

    private static byte[] Program(params (Clause Condition, Clause OnTrue, Clause OnFalse)[] lines)
    {
        var bytes = new byte[64 + lines.Length * 132];
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(52), lines.Length);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(56), lines.Length);
        for (var line = 0; line < lines.Length; line++)
            foreach (var (offset, clause) in new[] { (0, lines[line].Condition), (44, lines[line].OnTrue), (88, lines[line].OnFalse) })
            {
                var slot = bytes.AsSpan(64 + line * 132 + offset, 44);
                BinaryPrimitives.WriteInt32LittleEndian(slot, clause.Type);
                for (var i = 0; i < clause.Operands.Length; i++) { slot[4 + i] = clause.Operands[i].Kind; BinaryPrimitives.WriteInt32LittleEndian(slot[(12 + 4 * i)..], clause.Operands[i].Value); }
            }
        return bytes;
    }

    private static void WithContent(Action<ScriptContent> test)
    {
        var root = Directory.CreateTempSubdirectory("arc-script-1481-");
        try
        {
            void Write(string relative, byte[] bytes)
            {
                var path = Path.Combine(root.FullName, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllBytes(path, bytes);
            }
            Write("tig.dat", AreaOwnerFixture.Dat());
            Write("modules/Syn.dat", AreaOwnerFixture.Dat());
            // 811: reads its attachee's hit points (L4 current, L5 maximum) and fatigue (L6, L7), adds the two currents into L0 and heals that much poison; then reads the poison level (stat 24) and heals that much more.
            Write("scr/00811read.scr", Program(
                Do(new(ScrCatalogue.Action.GetHitPoints, (Attachee, -1), (Local, 4), (Local, 5))),
                Do(new(ScrCatalogue.Action.GetFatiguePoints, (Attachee, -1), (Local, 6), (Local, 7))),
                Do(new(ScrCatalogue.Action.Add, (Local, 0), (Local, 4), (Local, 6))),
                Do(new(ScrCatalogue.Action.HealPoison, (Attachee, -1), (Local, 0))),
                Do(new(ScrCatalogue.Action.GetStat, N(24), (Attachee, -1), (Local, 1))),
                Do(new(ScrCatalogue.Action.HealPoison, (Attachee, -1), (Local, 1))),
                Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            // 812: the PC as the extra object (the use's target): the maximum hit points as the amount of a poison heal, then 3 points of fatigue.
            Write("scr/00812pc.scr", Program(
                Do(new(ScrCatalogue.Action.GetHitPoints, (Extra, -1), (Local, 4), (Local, 5))),
                Do(new(ScrCatalogue.Action.HealPoison, (Extra, -1), (Local, 5))),
                Do(new(ScrCatalogue.Action.HealFatigue, (Extra, -1), N(3))),
                Do(new(ScrCatalogue.Action.GetStat, N(24), (Extra, -1), (Local, 1))),
                Do(new(ScrCatalogue.Action.HealPoison, (Extra, -1), (Local, 1))),
                Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            // 813: a negative amount raises the poison level in the original (ARC-SCRIPT-1593): the life step is asked with the negative amount.
            Write("scr/00813negative.scr", Program(Do(new(ScrCatalogue.Action.HealPoison, (Extra, -1), N(-4))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            // 814: heal poison of the attachee by 6 only.
            Write("scr/00814poison.scr", Program(Do(new(ScrCatalogue.Action.HealPoison, (Attachee, -1), N(6))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            // 815: the food use script's tail: reads the target's hit points, destroys the item in use, heals 4 hit points and 7 poison of the target, and skips the default (as 30282 does).
            Write("scr/00815eat.scr", Program(
                Do(new(ScrCatalogue.Action.GetHitPoints, (Extra, -1), (Local, 4), (Local, 5))),
                Do(new(ScrCatalogue.Action.Destroy, (Attachee, -1))),
                Do(new(ScrCatalogue.Action.HealHitPoints, (Extra, -1), N(4))),
                Do(new(ScrCatalogue.Action.HealPoison, (Extra, -1), N(7))),
                Do(new(ScrCatalogue.Action.ReturnSkipDefault))));
            // 816: destroys the extra object, not the item in use.
            Write("scr/00816other.scr", Program(Do(new(ScrCatalogue.Action.Destroy, (Extra, -1))), Do(new(ScrCatalogue.Action.ReturnSkipDefault))));
            // 817: eats like 815 (without the heals), then raises counter 1 after the destroy (as 30282 does when the aptitude is 0 or below).
            Write("scr/00817count.scr", Program(
                Do(new(ScrCatalogue.Action.Destroy, (Attachee, -1))),
                Do(new(ScrCatalogue.Action.Assign, (0, 1), N(2))),
                Do(new(ScrCatalogue.Action.ReturnSkipDefault))));
            // 818 (ARC-SCRIPT-1594): raises counter 1 of its attachee and lets the use go on (a made item's slot write, no destroy).
            Write("scr/00818countonly.scr", Program(Do(new(ScrCatalogue.Action.Assign, (0, 1), N(2))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            // 819 (ARC-DEV-1591): like the installed food script, destroys the item in use and only then takes the magick-tech adjustment of 100 for that item and its user, and heals the target by the result.
            Write("scr/00819eatratio.scr", Program(
                Do(new(ScrCatalogue.Action.Destroy, (Attachee, -1))),
                Do(new(ScrCatalogue.Action.MagickTechAdjustment, N(100), (Attachee, 0), (Triggerer, 0), (Local, 1))),
                Do(new(ScrCatalogue.Action.HealHitPoints, (Extra, -1), (Local, 1))),
                Do(new(ScrCatalogue.Action.ReturnSkipDefault))));
            using var content = ScriptContent.Open(ContentMountPlan.Discover(root.FullName, "Syn").Plan!).Content!;
            test(content);
        }
        finally { root.Delete(true); }
    }

    private static AreaUseScriptHost Host(GameSessionOwner session, ScriptContent content, AreaScriptWorld world, params AreaObjectRecord[] shown) => new(session, 1, shown, [], content, world);

    private static AreaScriptWorld World(Func<string, AreaScriptVitals?>? vitals, Func<string, int, int, string>? heal, Func<Arcanum.Scripting.Scr.ScrObjectRef, int, bool>? healFatigue = null) =>
        new(() => null, _ => false, _ => null, () => null, HealFatigue: healFatigue, Vitals: vitals, ScriptHealLife: heal);

    [TestMethod]
    public void An_npcs_vitals_and_poison_level_feed_the_script_and_its_heal_poison_goes_to_the_life_step()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var npc = Row(1, 16, ReadScript);
            var healed = new List<(string Victim, int Fatigue, int Poison)>();
            var host = Host(session, content, World(code => code == AreaUseScriptHost.EntityId(npc) ? new AreaScriptVitals(4, 9, 2, 7, 11) : null,
                (victim, fatigue, poison) => { healed.Add((victim, fatigue, poison)); return "healed"; }), npc);
            var ran = host.RunUseScript(AreaUseScriptHost.EntityId(npc), null, null, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            // 4 hit points plus 2 fatigue (the currents), then the poison level 11 read as stat 24.
            CollectionAssert.AreEqual(new[] { (AreaUseScriptHost.EntityId(npc), 0, 6), (AreaUseScriptHost.EntityId(npc), 0, 11) }, healed);
            Assert.AreEqual("healed", host.LastHealLife);
        });
    }

    [TestMethod]
    public void The_pcs_vitals_come_from_the_session_life_and_the_pcs_fatigue_and_poison_heals_go_to_the_life_step_with_the_scheduler_id()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            var life = session.QueryHeroLife()!;
            var scenery = Row(2, 2, PcScript);
            var healed = new List<(string Victim, int Fatigue, int Poison)>();
            var host = Host(session, content, World(null, (victim, fatigue, poison) => { healed.Add((victim, fatigue, poison)); return "healed"; }), scenery);
            var pc = host.Pc;
            var ran = host.RunUseScript(AreaUseScriptHost.EntityId(scenery), pc, pc, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            var pcId = Arcanum.Simulation.Ai.AiSchedulerRules.Pc;
            // The unharmed hero's maximum hit points as the poison amount, 3 points of fatigue, then its poison level (0: nothing to heal).
            CollectionAssert.AreEqual(new[] { (pcId, 0, life.Status.MaxHitPoints), (pcId, 3, 0) }, healed);
        });
    }

    [TestMethod]
    public void A_heal_without_the_life_step_leaves_the_run_unapplied_and_a_vitals_question_about_another_object_fails_its_line()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            var negative = Row(3, 2, NegativeScript);
            var poison = Row(4, 2, PoisonScript);
            var door = Row(5, 3, ReadScript);
            var host = Host(session, content, World(null, (_, _, _) => "healed"), negative, poison, door);
            var pc = host.Pc;
            var none = Host(session, content, World(null, null), poison);
            Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, none.RunUseScript(AreaUseScriptHost.EntityId(poison), pc, pc, session.Rules.Scripts).Outcome, "no life step");
            // A door has no vitals the host knows: the asking line fails alone (ARC-SCRIPT-4058).
            Assert.IsTrue(host.RunUseScript(AreaUseScriptHost.EntityId(door), pc, pc, session.Rules.Scripts).Run!.Unanswered(), "a door's hit points");
        });
    }

    [TestMethod]
    public void A_negative_heal_poison_amount_goes_to_the_life_step_as_it_is_to_raise_the_level()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            var negative = Row(3, 2, NegativeScript);
            var healed = new List<(string Victim, int Fatigue, int Poison)>();
            var host = Host(session, content, World(null, (victim, fatigue, poison) => { healed.Add((victim, fatigue, poison)); return "healed"; }), negative);
            var pc = host.Pc;
            var ran = host.RunUseScript(AreaUseScriptHost.EntityId(negative), pc, pc, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            CollectionAssert.AreEqual(new[] { (Arcanum.Simulation.Ai.AiSchedulerRules.Pc, 0, -4) }, healed);
        });
    }

    private static AreaInventoryMap Food(int script, SessionItemType type = SessionItemType.Food) => new(1, new([], [new SessionSeedItem(Entity(6), new(new(type, 4060, 60, 160), 1, 0, 0, null, []), new CellCoord(16, 20))]),
        new[] { Row(6, 9, script) }.ToDictionary(row => Entity(row.Key.SourceIndex)));
    private static string Entity(int index) => "oid:" + Key(index).ObjectIdSha256;

    [TestMethod]
    public void An_item_that_destroys_itself_leaves_the_pcs_list_and_its_heals_go_to_the_life_step_while_it_skips_the_default()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            var items = Food(EatScript);
            var inventory = new AreaInventoryHost([items]);
            Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
            Assert.AreEqual(GameSessionDisposition.Changed, inventory.PickUp(session, Entity(6)).Disposition);
            var healed = new List<(string Victim, int Fatigue, int Poison)>();
            var hp = new List<(string Victim, int Amount)>();
            var world = new AreaScriptWorld(() => null, _ => false, _ => null, () => null, ScriptHeal: (victim, amount) => { hp.Add((victim, amount)); return "healed"; },
                ScriptHealLife: (victim, fatigue, poison) => { healed.Add((victim, fatigue, poison)); return "healed"; });
            var host = new AreaUseScriptHost(session, 2, [], [items], content, world);
            var ran = host.RunItemUse(1, Entity(6), session.Rules.Scripts, target: AreaScriptHost.PcCode);
            Assert.AreEqual((AreaScriptedUseOutcome.NoTeleport, ScrOutcome.SkipDefault), (ran.Outcome, ran.Run!.Outcome), ran.Detail);
            Assert.IsTrue(session.IsItemDestroyed(Entity(6)), "the food left the hero's list");
            var pcId = Arcanum.Simulation.Ai.AiSchedulerRules.Pc;
            CollectionAssert.AreEqual(new[] { (pcId, 4) }, hp);
            CollectionAssert.AreEqual(new[] { (pcId, 0, 7) }, healed);
        });
    }

    // ARC-SCRIPT-1594 (VT8): a food the session made for the hero (no object row, no origin map): its prototype's array holds the use script, and the host asks the prototype for the complexity.
    private static (AreaUseScriptHost Host, string Entity, GameSessionOwner Session, List<(string Victim, int Amount)> Healed) MadeFoodHost(ScriptContent content, int script, params SessionPrototypeScript[] extra)
    {
        var session = ConversationSessionFixture.CreateWithHero();
        var items = Food(EatScript);
        var inventory = new AreaInventoryHost([items]);
        Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
        session.AttachItemScripts(prototype => prototype == 4060 ? [new(ScrPoint.Use, script, 0, 0), .. extra] : null);
        var made = session.CreateItemForHero(session.Version, new(SessionItemType.Food, 4060, 60, 160), inventory.InsertCheck);
        Assert.AreEqual(GameSessionDisposition.Changed, made.Disposition, made.Failure.ToString());
        var entity = session.QueryMadeItems().Single().Entity;
        var hp = new List<(string Victim, int Amount)>();
        var world = new AreaScriptWorld(() => null, _ => false, _ => null, () => null, ScriptHeal: (victim, amount) => { hp.Add((victim, amount)); return "healed"; }, ScriptHealLife: (_, _, _) => "healed");
        return (new AreaUseScriptHost(session, 2, [], [items], content, world) { PrototypeComplexity = prototype => prototype == 4060 ? 30 : null }, entity, session, hp);
    }

    [TestMethod]
    public void A_made_food_runs_the_use_script_of_its_prototype_and_leaves_the_pcs_list_when_the_script_eats_it()
    {
        WithContent(content =>
        {
            var (host, entity, session, hp) = MadeFoodHost(content, EatScript);
            using var _ = session;
            // The origin map is whatever the caller names: a made item has none, and the host names it by the shown map.
            var ran = host.RunItemUse(1, entity, session.Rules.Scripts, target: AreaScriptHost.PcCode);
            Assert.AreEqual((AreaScriptedUseOutcome.NoTeleport, ScrOutcome.SkipDefault), (ran.Outcome, ran.Run!.Outcome), ran.Detail);
            Assert.IsTrue(session.IsItemDestroyed(entity), "the made food left the hero's list");
            CollectionAssert.AreEqual(new[] { (Arcanum.Simulation.Ai.AiSchedulerRules.Pc, 4) }, hp);
            Assert.AreEqual(0, session.QueryItemScriptSlots().Count, "a destroyed item keeps no slot");
        });
    }

    [TestMethod]
    public void A_made_food_script_that_destroys_the_item_still_reads_its_power_ratio_afterwards()
    {
        // ARC-DEV-1591 (ledger VT8, exe 0x43CCA0 and 0x461540): the original's destroy only marks the object and takes it out of the holder; the run's later action 91 reads its complexity, so the heal after it happens.
        WithContent(content =>
        {
            var (host, entity, session, hp) = MadeFoodHost(content, EatThenRatioScript);
            using var _ = session;
            var aptitude = session.QueryHeroScriptStat(GameSessionOwner.ScriptStatAptitude)!.Value;
            var ratio = Arcanum.Simulation.Equipment.EquipmentRules.EffectivePowerRatio(30, Math.Clamp(aptitude, Arcanum.Simulation.Equipment.EquipmentLimits.MinAptitude, Arcanum.Simulation.Equipment.EquipmentLimits.MaxAptitude));
            var ran = host.RunItemUse(1, entity, session.Rules.Scripts, target: AreaScriptHost.PcCode);
            Assert.AreEqual((AreaScriptedUseOutcome.NoTeleport, ScrOutcome.SkipDefault), (ran.Outcome, ran.Run!.Outcome), ran.Detail);
            Assert.IsTrue(session.IsItemDestroyed(entity), "the made food left the hero's list");
            CollectionAssert.AreEqual(new[] { (Arcanum.Simulation.Ai.AiSchedulerRules.Pc, (ratio * 100 + 50) / 100) }, hp);
        });
    }

    [TestMethod]
    public void A_made_items_slot_written_by_its_use_script_is_kept_by_the_session_with_the_rest_of_the_prototypes_array()
    {
        WithContent(content =>
        {
            var (host, entity, session, _) = MadeFoodHost(content, CountOnlyScript, new SessionPrototypeScript(SessionScriptPoint.Drop, 5, 0, 7));
            using var _ = session;
            Assert.AreEqual(0, session.QueryItemScriptSlots().Count, "nothing is copied before the first write");
            var ran = host.RunItemUse(1, entity, session.Rules.Scripts, target: AreaScriptHost.PcCode);
            Assert.AreEqual((AreaScriptedUseOutcome.NoTeleport, ScrOutcome.RunDefault), (ran.Outcome, ran.Run!.Outcome), ran.Detail);
            Assert.IsFalse(session.IsItemDestroyed(entity));
            var use = session.QueryItemScriptSlot(entity, SessionScriptPoint.Use)!;
            Assert.AreEqual(CountOnlyScript, use.Script);
            Assert.AreNotEqual(0u, use.Counters, "counter 1 was raised");
            Assert.AreEqual(new SessionItemScriptSlot(entity, SessionScriptPoint.Drop, 5, 0, 7), session.QueryItemScriptSlot(entity, SessionScriptPoint.Drop), "the first write copied the whole array");
            Assert.AreEqual(2, session.QueryItemScriptSlots().Count);
            // The same run again changes the counter once more; a slot equal to what the item reads changes nothing.
            Assert.AreEqual(GameSessionDisposition.NoChange, session.StoreItemScriptSlot(session.Version, use).Disposition);
            Assert.AreEqual(GameSessionDisposition.Rejected, session.StoreItemScriptSlot(session.Version, use with { Entity = "made:99" }).Disposition, "no such made item");
            Assert.AreEqual(GameSessionDisposition.Rejected, session.StoreItemScriptSlot(session.Version, use with { Point = 99 }).Disposition, "a point outside the store");
        });
    }

    [TestMethod]
    public void A_made_foods_power_ratio_comes_from_its_prototypes_complexity_and_an_item_nobody_holds_is_refused()
    {
        WithContent(content =>
        {
            var (host, entity, session, _) = MadeFoodHost(content, EatScript);
            using var _ = session;
            var item = new ScrObjectRef(2, entity);
            var aptitude = session.QueryHeroScriptStat(GameSessionOwner.ScriptStatAptitude)!.Value;
            var expected = Arcanum.Simulation.Equipment.EquipmentRules.EffectivePowerRatio(30, Math.Clamp(aptitude, Arcanum.Simulation.Equipment.EquipmentLimits.MinAptitude, Arcanum.Simulation.Equipment.EquipmentLimits.MaxAptitude));
            Assert.AreEqual(expected, host.PowerRatio(item, host.Pc));
            host.PrototypeComplexity = null;
            Assert.IsNull(host.PowerRatio(item, host.Pc), "no prototype source: the ratio is not known (the run stops as not modelled)");
            Assert.AreEqual(AreaScriptedUseOutcome.Refused, host.RunItemUse(1, "made:99", session.Rules.Scripts, target: AreaScriptHost.PcCode).Outcome, "neither a row nor a made item");
        });
    }

    [TestMethod]
    public void Without_the_use_target_the_extra_object_is_absent_and_a_destroy_of_another_object_is_not_modelled()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            var items = Food(EatScript);
            var inventory = new AreaInventoryHost([items]);
            Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
            Assert.AreEqual(GameSessionDisposition.Changed, inventory.PickUp(session, Entity(6)).Disposition);
            var world = new AreaScriptWorld(() => null, _ => false, _ => null, () => null, ScriptHeal: (_, _) => "healed", ScriptHealLife: (_, _, _) => "healed");
            var host = new AreaUseScriptHost(session, 2, [], [items], content, world);
            // No target: the extra object is none, the read of its hit points stops the run (the original reads a null handle's fields); nothing is destroyed.
            var none = host.RunItemUse(1, Entity(6), session.Rules.Scripts);
            Assert.AreEqual(ScrStop.MissingObject, none.Run!.Stop, none.Detail);
            Assert.IsFalse(session.IsItemDestroyed(Entity(6)));
            var other = Food(KeepScript);
            var otherInventory = new AreaInventoryHost([other]);
            using var second = ConversationSessionFixture.CreateWithHero();
            Assert.AreEqual(GameSessionFailure.None, otherInventory.Attach(second));
            Assert.AreEqual(GameSessionDisposition.Changed, otherInventory.PickUp(second, Entity(6)).Disposition);
            var secondHost = new AreaUseScriptHost(second, 2, [], [other], content, world);
            Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, secondHost.RunItemUse(1, Entity(6), second.Rules.Scripts, target: AreaScriptHost.PcCode).Outcome, "destroy of the extra object (the PC)");
            Assert.IsFalse(second.IsItemDestroyed(Entity(6)));
        });
    }

    // ARC-SCRIPT-1590 (VT8): the food an NPC (row 1, a human of the shown map 1) holds in its own list, row 6.
    private static (AreaInventoryMap Map, AreaObjectRecord Npc) NpcFood(int script, bool holds = true)
    {
        var npc = Row(1, 16, ReadScript);
        var food = Row(6, 9, script);
        var map = new AreaInventoryMap(1, new([new SessionSeedHolder(Entity(1), SessionHolderKind.Npc, false, false, [], holds ? [Entity(6)] : [])],
            [new SessionSeedItem(Entity(6), new(new(SessionItemType.Food, 4060, 60, 160), 1, 0, 0, null, []), holds ? null : new CellCoord(16, 20))]),
            new[] { npc, food }.ToDictionary(row => Entity(row.Key.SourceIndex)));
        return (map, npc);
    }

    [TestMethod]
    public void An_npc_that_eats_runs_the_use_script_as_the_triggerer_and_its_food_leaves_its_own_list()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var (map, npc) = NpcFood(EatScript);
            Assert.AreEqual(GameSessionFailure.None, new AreaInventoryHost([map]).Attach(session));
            var hp = new List<(string Victim, int Amount)>();
            var healed = new List<(string Victim, int Fatigue, int Poison)>();
            var world = new AreaScriptWorld(() => null, _ => false, _ => null, () => null, Vitals: code => code == Entity(1) ? new AreaScriptVitals(4, 9, 2, 7, 11) : null,
                ScriptHeal: (victim, amount) => { hp.Add((victim, amount)); return "healed"; }, ScriptHealLife: (victim, fatigue, poison) => { healed.Add((victim, fatigue, poison)); return "healed"; });
            var host = new AreaUseScriptHost(session, 1, [npc], [map], content, world);
            var ran = host.RunItemUse(1, Entity(6), session.Rules.Scripts, Entity(1), new(1, Entity(1)));
            Assert.AreEqual((AreaScriptedUseOutcome.NoTeleport, ScrOutcome.SkipDefault), (ran.Outcome, ran.Run!.Outcome), ran.Detail);
            Assert.IsTrue(session.IsItemDestroyed(Entity(6)), "the food left the NPC's list");
            Assert.IsFalse(session.QueryHolderItems(Entity(1))!.Any(item => item.Entity == Entity(6)), "ARC-SCRIPT-2537: the NPC's own item list lost the food");
            CollectionAssert.AreEqual(new[] { (Entity(1), 4) }, hp);
            CollectionAssert.AreEqual(new[] { (Entity(1), 0, 7) }, healed);
        });
    }

    [TestMethod]
    public void An_npcs_use_then_the_heros_use_on_one_host_leave_each_foods_own_list_with_no_stale_npc_user()
    {
        // ARC-SCRIPT-2537: RunItemUse assigns the item user on every entry (the hero's run has none), so the hero's use that follows an NPC's destroys the hero's food, not an NPC's. A stale NPC user would make the destroy go to an NPC list and refuse.
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            var npc = Row(1, 16, ReadScript);
            var map = new AreaInventoryMap(1, new([new SessionSeedHolder(Entity(1), SessionHolderKind.Npc, false, false, [], [Entity(6)])],
                [new SessionSeedItem(Entity(6), new(new(SessionItemType.Food, 4060, 60, 160), 1, 0, 0, null, []), null),
                 new SessionSeedItem(Entity(7), new(new(SessionItemType.Food, 4060, 60, 160), 1, 0, 0, null, []), new CellCoord(16, 20))]),
                new[] { npc, Row(6, 9, EatScript), Row(7, 9, EatScript) }.ToDictionary(row => Entity(row.Key.SourceIndex)));
            var inventory = new AreaInventoryHost([map]);
            Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
            Assert.AreEqual(GameSessionDisposition.Changed, inventory.PickUp(session, Entity(7)).Disposition);
            var world = new AreaScriptWorld(() => null, _ => false, _ => null, () => null, Vitals: code => code == Entity(1) ? new AreaScriptVitals(4, 9, 2, 7, 11) : null,
                ScriptHeal: (_, _) => "healed", ScriptHealLife: (_, _, _) => "healed");
            var host = new AreaUseScriptHost(session, 1, [npc], [map], content, world);
            Assert.AreEqual(ScrOutcome.SkipDefault, host.RunItemUse(1, Entity(6), session.Rules.Scripts, Entity(1), new(1, Entity(1))).Run!.Outcome);
            Assert.IsFalse(session.QueryHolderItems(Entity(1))!.Any(item => item.Entity == Entity(6)), "the NPC's food left its own list");
            Assert.IsFalse(session.IsItemDestroyed(Entity(7)), "the hero's food is still there");
            var ran = host.RunItemUse(1, Entity(7), session.Rules.Scripts, target: AreaScriptHost.PcCode);
            Assert.AreEqual((AreaScriptedUseOutcome.NoTeleport, ScrOutcome.SkipDefault), (ran.Outcome, ran.Run!.Outcome), ran.Detail);
            Assert.IsTrue(session.IsItemDestroyed(Entity(7)), "the hero's use destroyed the hero's food: the NPC user was reset");
        });
    }

    [TestMethod]
    public void An_npcs_use_is_refused_before_any_effect_for_a_user_that_is_no_npc_of_the_shown_map_or_food_its_list_does_not_hold()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var (map, npc) = NpcFood(EatScript, holds: false);
            Assert.AreEqual(GameSessionFailure.None, new AreaInventoryHost([map]).Attach(session));
            var hp = new List<(string, int)>();
            var world = new AreaScriptWorld(() => null, _ => false, _ => null, () => null, Vitals: code => code == Entity(1) ? new AreaScriptVitals(4, 9, 2, 7, 11) : null,
                ScriptHeal: (victim, amount) => { hp.Add((victim, amount)); return "healed"; }, ScriptHealLife: (_, _, _) => "healed");
            var host = new AreaUseScriptHost(session, 1, [npc], [map], content, world);
            Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, host.RunItemUse(1, Entity(6), session.Rules.Scripts, Entity(1), new(1, Entity(1))).Outcome, "the NPC does not hold the food");
            Assert.AreEqual(GameSessionFailure.ItemNotAvailable, session.NpcItemRemovalRefusal(Entity(1), Entity(6)));
            Assert.AreEqual(AreaScriptedUseOutcome.Refused, host.RunItemUse(1, Entity(6), session.Rules.Scripts, Entity(1), new(2, Entity(1))).Outcome, "an NPC of another map");
            Assert.AreEqual(AreaScriptedUseOutcome.Refused, host.RunItemUse(1, Entity(6), session.Rules.Scripts, Entity(1), new(1, Entity(9))).Outcome, "no row for the user");
            Assert.IsFalse(session.IsItemDestroyed(Entity(6)));
            Assert.AreEqual(0, hp.Count, "nothing healed");
        });
    }

    [TestMethod]
    public void An_item_the_session_will_not_destroy_is_refused_before_any_effect_is_applied()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            var items = Food(EatScript, SessionItemType.Weapon);
            var inventory = new AreaInventoryHost([items]);
            Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
            Assert.AreEqual(GameSessionDisposition.Changed, inventory.PickUp(session, Entity(6)).Disposition);
            Assert.AreEqual(GameSessionFailure.InventoryMismatch, session.UsedItemDestructionRefusal(Entity(6)));
            var healed = new List<(string, int, int)>();
            var hp = new List<(string, int)>();
            var world = new AreaScriptWorld(() => null, _ => false, _ => null, () => null, ScriptHeal: (victim, amount) => { hp.Add((victim, amount)); return "healed"; },
                ScriptHealLife: (victim, fatigue, poison) => { healed.Add((victim, fatigue, poison)); return "healed"; });
            var host = new AreaUseScriptHost(session, 2, [], [items], content, world);
            var ran = host.RunItemUse(1, Entity(6), session.Rules.Scripts, target: AreaScriptHost.PcCode);
            Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, ran.Outcome, ran.Detail);
            Assert.AreEqual(0, hp.Count + healed.Count, "no heal was applied before the refusal");
            Assert.IsFalse(session.IsItemDestroyed(Entity(6)));
        });
    }

    [TestMethod]
    public void A_counter_raised_after_the_self_destroy_is_not_written_as_a_map_change_of_the_gone_item()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            var items = Food(EatAndCountScript);
            var inventory = new AreaInventoryHost([items]);
            Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
            Assert.AreEqual(GameSessionDisposition.Changed, inventory.PickUp(session, Entity(6)).Disposition);
            var world = new AreaScriptWorld(() => null, _ => false, _ => null, () => null);
            var host = new AreaUseScriptHost(session, 2, [], [items], content, world);
            var ran = host.RunItemUse(1, Entity(6), session.Rules.Scripts);
            Assert.AreEqual((AreaScriptedUseOutcome.NoTeleport, ScrOutcome.SkipDefault), (ran.Outcome, ran.Run!.Outcome), ran.Detail);
            Assert.IsTrue(session.IsItemDestroyed(Entity(6)));
            Assert.IsFalse(session.QueryMapChanges(new SessionMapId(1)).Any(change => change.Key.Property == AreaUseScriptHost.CountersProperty), "no use.counters row for the destroyed item");
        });
    }

    [TestMethod]
    public void An_npc_target_of_the_use_is_the_extra_object_and_is_healed()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            var items = Food(EatScript);
            var inventory = new AreaInventoryHost([items]);
            Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
            Assert.AreEqual(GameSessionDisposition.Changed, inventory.PickUp(session, Entity(6)).Disposition);
            var npc = Row(1, 16, ReadScript);
            var npcCode = AreaUseScriptHost.EntityId(npc);
            var healed = new List<(string Victim, int Fatigue, int Poison)>();
            var hp = new List<(string Victim, int Amount)>();
            var world = new AreaScriptWorld(() => null, _ => false, _ => null, () => null, Vitals: code => code == npcCode ? new AreaScriptVitals(4, 9, 2, 7, 11) : null,
                ScriptHeal: (victim, amount) => { hp.Add((victim, amount)); return "healed"; }, ScriptHealLife: (victim, fatigue, poison) => { healed.Add((victim, fatigue, poison)); return "healed"; });
            var host = new AreaUseScriptHost(session, 1, [npc], [items], content, world);
            var ran = host.RunItemUse(1, Entity(6), session.Rules.Scripts, target: npcCode);
            Assert.AreEqual((AreaScriptedUseOutcome.NoTeleport, ScrOutcome.SkipDefault), (ran.Outcome, ran.Run!.Outcome), ran.Detail);
            Assert.IsTrue(session.IsItemDestroyed(Entity(6)));
            CollectionAssert.AreEqual(new[] { (npcCode, 4) }, hp);
            CollectionAssert.AreEqual(new[] { (npcCode, 0, 7) }, healed);
        });
    }

    [TestMethod, TestCategory("RealData")]
    public void No_installed_food_or_scroll_prototype_has_both_a_use_script_and_item_spells()
    {
        // ARC-SCRIPT-2537 (ledger VT11): the only way a use script that destroys its item could leave a spell run's source behind is a food or scroll whose default use (the spell cast and the spend) goes on after the destroy. No prototype has both a use script and spells.
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Fail("DAT_ROOT is required for the opt-in prototype census; this is not a synthetic pass.");
        var discovery = ContentMountPlan.Discover(root);
        Assert.AreEqual(ContentMountStatus.Ready, discovery.Status, discovery.Detail);
        var opened = ContentStack.Open(discovery.Plan!);
        Assert.AreEqual(ContentStackStatus.Ready, opened.Status, opened.Detail);
        var protos = ContentPrototypes.Open(opened.Stack!);
        int withScript = 0, withBoth = 0;
        foreach (var number in protos.Numbers)
        {
            if (CombatFieldReader.ReadPrototype(protos.Read, number).Fields is not { } fields || fields.Object.Type is not (9 or 10)) continue;
            var script = fields.Object.ScriptAttachments.Any(a => a.Point == ScrPoint.Use && a.Script > 0);
            var spells = fields.Item is { } item && item.Spells.Any(spell => spell != 10000);
            if (script) withScript++;
            if (script && spells) withBoth++;
        }
        Assert.AreEqual(7, withScript, "food prototypes with a use script (30282 on six, 2545 on one); no scroll has one");
        Assert.AreEqual(0, withBoth);
    }

    [TestMethod, TestCategory("RealData")]
    public void The_installed_food_use_script_30282_is_admitted_by_the_use_set_and_leaves_a_hero_at_full_health_alone()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Fail("DAT_ROOT is required for the opt-in food script check; this is not a synthetic pass.");
        var discovery = ContentMountPlan.Discover(root);
        Assert.AreEqual(ContentMountStatus.Ready, discovery.Status, discovery.Detail);
        var opened = ContentStack.Open(discovery.Plan!);
        Assert.AreEqual(ContentStackStatus.Ready, opened.Status, opened.Detail);
        using var content = ScriptContent.Over(opened.Stack!);
        var read = content.Script(30282);
        Assert.AreEqual(ScriptContentStatus.Read, read.Status, read.Detail);
        Assert.IsTrue(ScrAdmission.Admit(read.Program!, AreaUseScriptHost.Admission).IsAdmitted, "the use set admits the food script whole");
        Assert.IsFalse(ScrAdmission.Admit(read.Program!, ScrAdmissionSet.S38).IsAdmitted, "the earlier widest set refused it (get hit points, get fatigue points, heal poison)");
        // Mode 0 (counter 2 is 0: hit points only): a hero with all its hit points reads equal current and maximum and the script skips the default, eating nothing.
        using var session = ConversationSessionFixture.CreateWithHero();
        var food = Row(7, 9, 30282);
        var healed = new List<(string, int, int)>();
        var host = Host(session, content, World(null, (victim, fatigue, poison) => { healed.Add((victim, fatigue, poison)); return "healed"; }), food);
        var ran = host.RunUseScript(AreaUseScriptHost.EntityId(food), host.Pc, host.Pc, session.Rules.Scripts);
        Assert.AreEqual((AreaScriptedUseOutcome.NoTeleport, ScrOutcome.SkipDefault), (ran.Outcome, ran.Run!.Outcome), ran.Detail);
        Assert.AreEqual(0, healed.Count);
    }

    [TestMethod, TestCategory("RealData")]
    public void The_installed_food_script_reads_the_items_power_ratio_after_its_own_destroy_and_six_installed_foods_carry_it()
    {
        // ARC-DEV-1591 (ledger VT6, VT8): the pin of the smoke stage eat-food. The foods that carry script 30282 and their mode (counter 2: 0 hit points, 1 fatigue, 2 poison, 3 all three), and the order the stage depends on: the destroy of the item in use comes before action 91 on that item.
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Fail("DAT_ROOT is required for the opt-in food pin; this is not a synthetic pass.");
        var discovery = ContentMountPlan.Discover(root);
        Assert.AreEqual(ContentMountStatus.Ready, discovery.Status, discovery.Detail);
        var opened = ContentStack.Open(discovery.Plan!);
        Assert.AreEqual(ContentStackStatus.Ready, opened.Status, opened.Detail);
        var protos = ContentPrototypes.Open(opened.Stack!);
        var modes = new List<(int Prototype, int Mode)>();
        foreach (var number in protos.Numbers)
        {
            if (CombatFieldReader.ReadPrototype(protos.Read, number).Fields is not { } fields || fields.Object.Type != 9) continue;
            foreach (var attach in fields.Object.ScriptAttachments.Where(a => a.Point == ScrPoint.Use && a.Script == 30282)) modes.Add((number, (int)(attach.Counters >> 16 & 0xFF)));
        }
        CollectionAssert.AreEqual(new[] { (10094, 0), (10154, 0), (10155, 1), (10156, 1), (10157, 2), (10158, 3) }, modes.OrderBy(m => m.Prototype).ToArray());
        using var content = ScriptContent.Over(opened.Stack!);
        var read = content.Script(30282);
        Assert.AreEqual(ScriptContentStatus.Read, read.Status, read.Detail);
        int Line(int type) => read.Program!.Lines.Select((line, index) => (line, index)).First(x => x.line.OnTrue.Type == type).index;
        Assert.IsTrue(Line((int)ScrCatalogue.Action.Destroy) < Line((int)ScrCatalogue.Action.MagickTechAdjustment), "the script destroys the item in use before it reads the item's power ratio");
    }

    [TestMethod]
    public void The_use_set_holds_the_vitals_commands_and_the_ones_the_food_script_needs()
    {
        foreach (var action in new[] { ScrCatalogue.Action.GetHitPoints, ScrCatalogue.Action.GetFatiguePoints, ScrCatalogue.Action.HealPoison, ScrCatalogue.Action.HealHitPoints,
            ScrCatalogue.Action.HealFatigue, ScrCatalogue.Action.MagickTechAdjustment, ScrCatalogue.Action.PlayScriptEyeCandy, ScrCatalogue.Action.Destroy, ScrCatalogue.Action.GetStat })
            Assert.IsTrue(AreaUseScriptHost.Admission.Actions.Contains(action), $"action {action}");
        Assert.IsTrue(AreaUseScriptHost.Admission.IsSubsetOf(ScrAdmissionSet.Latest));
    }
}
