using System.Buffers.Binary;
using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.GlobalFlags;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-DEV-4746: the shared fight and item script hooks (<see cref="AreaScriptHooks"/>, the viewer's and the quest kit's) over the real use-script host: whether a script is asked at all and what its answer means.
/// Invented rows and two-line scripts: script 9x1 sets its flag and answers skip default, 9x2 sets its flag and runs the default. No original data.
/// </summary>
[TestClass]
public sealed class AreaScriptHooksCombatTests
{
    private const byte Number = 3, GlobalFlag = 4;
    private const int Npc = 16, WeaponType = 5, ArmourType = 7;

    private static AreaObjectKey Key(int index) => new(new string('a', 64), 1, AreaSourceKind.Mobile, 1, index, index * 100L, new string((char)('a' + index), 64), 100);

    private static AreaObjectRecord Row(int index, int type, params (int Point, int Script)[] attached)
    {
        var slots = attached.Select(a => new AreaSparseElement(a.Point, [0, 0, a.Script])).ToList();
        var fields = new List<AreaFieldValue>
        {
            new(31, AreaPresence.Array, AreaValueOrigin.Instance, null, slots, null),
            new(18, AreaPresence.Value, AreaValueOrigin.Instance, 0u, [], null),
        };
        return new(Key(index), 0, type, 0, "p", "p", "r", "s", AreaScope.Core, null, 10 + index, 20, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally,
            [], fields, true, true, true);
    }

    private static string Id(AreaObjectRecord row) => AreaUseScriptHost.EntityId(row);

    private static byte[] Program(int flag, int answer)
    {
        var bytes = new byte[64 + 2 * 132];
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(52), 2);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(56), 2);
        void Clause(int line, int type, params (byte Kind, int Value)[] operands)
        {
            var slot = bytes.AsSpan(64 + line * 132 + 44, 44);
            BinaryPrimitives.WriteInt32LittleEndian(slot, type);
            for (var i = 0; i < operands.Length; i++) { slot[4 + i] = operands[i].Kind; BinaryPrimitives.WriteInt32LittleEndian(slot[(12 + 4 * i)..], operands[i].Value); }
        }
        Clause(0, ScrCatalogue.Action.Assign, (GlobalFlag, flag), (Number, 1));
        Clause(1, answer);
        return bytes;
    }

    private static int Skip(int flag) => 900 + flag * 2 - 1;
    private static int Default(int flag) => 900 + flag * 2;
    private static int FlagOf(int flag, bool skip) => 2400 + flag * 2 - (skip ? 1 : 0);

    private sealed class Live(GameSessionOwner session, AreaUseScriptHost host, params AreaObjectRecord[] shown) : IScriptHooksLive
    {
        public List<string> Traces { get; } = [];
        public List<string> Misses { get; } = [];
        public int Talks;
        public GameSessionOwner? Session => session;
        public int Map => 1;
        public AreaUseScriptHost? Use => host;
        public AreaObjectRecord? RowOf(string npc) => MapRowOf(npc);
        public AreaObjectRecord? MapRowOf(string entity) => shown.FirstOrDefault(r => Id(r) == entity);
        public int Takes;
        public AreaScriptedUse Taken(AreaUseScriptHost use, AreaScriptedUse ran) { Takes++; return ran; }
        public AreaScriptedUse Awarded(AreaUseScriptHost use, AreaScriptedUse ran) => ran;
        public AreaDialogFlow Flow => null!;
        public bool ConversationOpen => false;
        public string CastCode(string castId) => castId;
        public void Trace(string? once, string line) => Traces.Add(line);
        public void Forget(string once) { }
        public void WeaponMissScripts(IReadOnlyList<int> points, ScrObjectRef weapon, ScrObjectRef attacker, ScrObjectRef victim, string label) => Misses.Add($"{weapon.Code} {victim.Code} {string.Join(",", points)}");
        public void QueueTalk(AreaScriptedUse ran) => Talks++;
        public void HeartbeatStarting(string npc, int point, int script) { }
        public void HeartbeatTalk(string npc, int point, AreaScriptedUse ran, ScrDialogStart talk, bool dropped) { }
        public void HeartbeatStates(string npc, int point, AreaScriptedUse ran) { }
        public void HeartbeatSkipped(string npc, int point, AreaScriptedUse ran) { }
        public void CombatScriptRan(string npc, int point, AreaScriptedUse ran) { }
        public void DyingRan(SessionDyingRequest request, AreaScriptedUse ran, bool stops) { }
        public void DangerHookRan(SessionDangerHook hook, int point, AreaScriptedUse ran) { }
        public int? HomeMapOf(string opener) => null;
        public void UnlockRan(string entity, string opener, AreaScriptedUse ran) { }
        public Func<ScrTeleport, string?>? DoorTeleportRefusal(AreaObjectRecord door, bool hero) => null;
        public void DoorScriptRan(AreaObjectRecord door, ScrObjectRef opener, bool hero, AreaScriptedUse ran, bool stops) { }
    }

    // The hooks over a fresh session whose shown map holds the rows; scripts 901..910 are written as flags 1..5, odd numbers skip default.
    private static void With(AreaObjectRecord[] shown, Action<AreaScriptHooks, Live, Func<int, bool>> test)
    {
        var root = Directory.CreateTempSubdirectory("arc-dev-4746-");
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
            for (var flag = 1; flag <= 5; flag++)
            {
                Write($"scr/{Skip(flag):D5}skip.scr", Program(FlagOf(flag, true), ScrCatalogue.Action.ReturnSkipDefault));
                Write($"scr/{Default(flag):D5}default.scr", Program(FlagOf(flag, false), ScrCatalogue.Action.ReturnRunDefault));
            }
            using var content = ScriptContent.Open(ContentMountPlan.Discover(root.FullName, "Syn").Plan!).Content!;
            using var session = ConversationSessionFixture.Create();
            var host = new AreaUseScriptHost(session, 1, shown, [], content, new AreaScriptWorld(() => null, _ => false, _ => null, () => null));
            var live = new Live(session, host, shown);
            test(new AreaScriptHooks(live), live, flag => session.Flags.Read(new(new(Guid.NewGuid()), session.FlagVersion, new FlagId(flag))).Value == true);
        }
        finally { root.Delete(true); }
    }

    [TestMethod]
    public void The_start_and_end_combat_hook_runs_the_slot_once_for_every_triggerer_and_takes_nothing_for_an_npc_without_one()
    {
        var scripted = Row(1, Npc, (ScrPoint.StartCombat, Default(1)), (ScrPoint.EndCombat, Skip(2)));
        var bare = Row(2, Npc);
        With([scripted, bare], (hooks, live, flag) =>
        {
            hooks.CombatScript(AiScriptPoint.StartCombat, Id(bare), "pc");
            hooks.CombatScript(AiScriptPoint.EndCombat, "oid:nobody", null);
            Assert.AreEqual(0, live.Takes, "no slot: one early-out, nothing taken");
            hooks.CombatScript(AiScriptPoint.StartCombat, Id(scripted), "pc");
            Assert.IsTrue(flag(FlagOf(1, false)), "the hero as the triggerer");
            hooks.CombatScript(AiScriptPoint.EndCombat, Id(scripted), Id(bare));
            Assert.IsTrue(flag(FlagOf(2, true)), "an NPC as the triggerer");
            hooks.CombatScript(AiScriptPoint.StartCombat, Id(scripted), null);
            Assert.AreEqual(3, live.Takes);
        });
    }

    [TestMethod]
    public void A_catching_thief_script_that_skips_the_default_stops_the_consequences_and_the_hero_victim_has_none()
    {
        var stops = Row(1, Npc, (AreaUseScriptHost.CatchingThiefPoint, Skip(1)));
        var goes = Row(2, Npc, (AreaUseScriptHost.CatchingThiefPoint, Default(2)));
        var bare = Row(3, Npc);
        With([stops, goes, bare], (hooks, live, flag) =>
        {
            Assert.IsTrue(hooks.CatchingThief("pc", Id(bare)), "the hero has no script");
            Assert.IsTrue(hooks.CatchingThief(Id(bare), Id(stops)), "no script at the point");
            Assert.IsFalse(flag(FlagOf(1, true)));
            Assert.IsFalse(hooks.CatchingThief(Id(stops), Id(bare)));
            Assert.IsTrue(flag(FlagOf(1, true)));
            Assert.IsTrue(hooks.CatchingThief(Id(goes), Id(bare)));
            Assert.IsFalse(hooks.GuardCatchingThief(Id(stops), "pc", "door-1"), "a guard witness the script leaves out");
            Assert.IsTrue(hooks.GuardCatchingThief(Id(goes), Id(bare), "door-1"));
            Assert.IsTrue(hooks.GuardCatchingThief(Id(bare), "pc", "door-1"));
        });
    }

    [TestMethod]
    public void The_caught_thief_and_leader_killing_scripts_run_and_their_answers_change_nothing()
    {
        var thief = Row(1, Npc, (AreaUseScriptHost.CaughtThiefPoint, Skip(1)));
        var follower = Row(2, Npc, (ScrPoint.LeaderKilling, Skip(2)));
        var dead = Row(3, Npc);
        With([thief, follower, dead], (hooks, live, flag) =>
        {
            hooks.CaughtThief(Id(thief), "pc");
            Assert.IsTrue(flag(FlagOf(1, true)));
            hooks.LeaderKilling(new(Id(dead), 2, Id(follower)));
            Assert.IsFalse(flag(FlagOf(2, true)), "another map than the shown one runs nothing");
            hooks.LeaderKilling(new(Id(dead), 1, Id(follower)));
            Assert.IsTrue(flag(FlagOf(2, true)));
        });
    }

    [TestMethod]
    public void A_will_kos_script_vetoes_on_skip_default_and_one_that_runs_the_default_lets_the_evaluation_go_on()
    {
        var vetoes = Row(1, Npc, (ScrPoint.WillKos, Skip(1)));
        var goes = Row(2, Npc, (ScrPoint.WillKos, Default(2)));
        var bare = Row(3, Npc);
        With([vetoes, goes, bare], (hooks, live, flag) =>
        {
            Assert.IsFalse(hooks.WillKos(Id(vetoes), "pc"));
            Assert.IsTrue(hooks.WillKos(Id(goes), "pc"));
            Assert.IsTrue(hooks.WillKos(Id(bare), "pc"));
            Assert.IsTrue(hooks.WillKos("oid:nobody", "pc"));
        });
    }

    [TestMethod]
    public void The_taking_damage_and_raise_scripts_refuse_on_skip_default_and_the_hero_has_neither()
    {
        var refuses = Row(1, Npc, (ScrPoint.TakingDamage, Skip(1)), (ScrPoint.Raise, Skip(2)));
        var allows = Row(2, Npc, (ScrPoint.TakingDamage, Default(3)), (ScrPoint.Raise, Default(4)));
        With([refuses, allows], (hooks, live, flag) =>
        {
            Assert.IsTrue(hooks.TakingDamageGoesOn(SessionSpellCaster.Hero, Id(refuses)));
            Assert.IsTrue(hooks.RaiseGoesOn(SessionSpellCaster.Hero, null));
            Assert.IsFalse(hooks.TakingDamageGoesOn(Id(refuses), SessionSpellCaster.Hero));
            Assert.IsTrue(hooks.TakingDamageGoesOn(Id(allows), null));
            Assert.IsFalse(hooks.RaiseGoesOn(Id(refuses), SessionSpellCaster.Hero));
            Assert.IsTrue(hooks.RaiseGoesOn(Id(allows), Id(refuses)));
        });
    }

    [TestMethod]
    public void A_drop_script_answers_run_default_or_skip_default_and_another_map_is_not_modelled()
    {
        var keeps = Row(1, WeaponType, (ScrPoint.Drop, Skip(1)));
        var drops = Row(2, WeaponType, (ScrPoint.Drop, Default(2)));
        var holder = Row(3, Npc);
        With([keeps, drops, holder], (hooks, live, flag) =>
        {
            Assert.AreEqual(SessionDropScriptAnswer.NotModelled, hooks.ItemDrop(new(Id(keeps), 1, Id(holder), 2)));
            Assert.IsFalse(flag(FlagOf(1, true)));
            Assert.AreEqual(SessionDropScriptAnswer.SkipDefault, hooks.ItemDrop(new(Id(keeps), 1, Id(holder), 1)));
            Assert.AreEqual(SessionDropScriptAnswer.RunDefault, hooks.ItemDrop(new(Id(drops), 1, SessionSpellCaster.Hero, 1)));
            Assert.IsTrue(flag(FlagOf(2, false)));
        });
    }

    [TestMethod]
    public void An_npc_hit_runs_the_weapon_hit_critical_and_critter_hits_scripts_and_a_hero_hit_runs_no_critter_hits()
    {
        var weapon = Row(1, WeaponType, (ScrPoint.Hit, Default(1)), (ScrPoint.CriticalHit, Default(2)));
        var attacker = Row(2, Npc, (ScrPoint.CritterHits, Default(3)));
        var victim = Row(3, Npc);
        With([weapon, attacker, victim], (hooks, live, flag) =>
        {
            hooks.HitScripts(SessionSpellCaster.Hero, Id(victim), new(Id(weapon), Critical: false, Projectile: false));
            Assert.IsTrue(flag(FlagOf(1, false)));
            Assert.IsFalse(flag(FlagOf(2, false)), "no critical hit");
            Assert.IsFalse(flag(FlagOf(3, false)), "the hero has no critter-hits script");
            hooks.HitScripts(Id(attacker), Id(victim), new(Id(weapon), Critical: true, Projectile: false));
            Assert.IsTrue(flag(FlagOf(2, false)));
            Assert.IsTrue(flag(FlagOf(3, false)));
        });
    }

    [TestMethod]
    public void A_missed_swing_asks_only_the_weapons_miss_scripts()
    {
        var weapon = Row(1, WeaponType, (ScrPoint.Hit, Default(1)));
        var attacker = Row(2, Npc, (ScrPoint.CritterHits, Default(3)));
        var victim = Row(3, Npc);
        With([weapon, attacker, victim], (hooks, live, flag) =>
        {
            hooks.HitScripts(Id(attacker), Id(victim), new(Id(weapon), Critical: false, Projectile: false, Miss: true));
            var points = AreaShotEndScripts.Points(destination: false, critical: false, weapon: true, thrownByHero: false);
            CollectionAssert.AreEqual(new[] { $"{Id(weapon)} {Id(victim)} {string.Join(",", points)}" }, live.Misses);
            Assert.IsFalse(flag(FlagOf(1, false)) || flag(FlagOf(3, false)));
        });
    }

    [TestMethod]
    public void A_critical_damage_step_runs_each_worn_armour_pieces_critical_script()
    {
        var helmet = Row(1, ArmourType, (ScrPoint.CriticalHit, Default(1)));
        var boots = Row(2, ArmourType, (ScrPoint.CriticalHit, Skip(2)));
        var attacker = Row(3, Npc);
        var victim = Row(4, Npc);
        With([helmet, boots, attacker, victim], (hooks, live, flag) =>
        {
            hooks.ArmourScripts(Id(attacker), Id(victim), new(DamageRecipient.Target, [Id(helmet), Id(boots)]));
            Assert.IsTrue(flag(FlagOf(1, false)));
            Assert.IsTrue(flag(FlagOf(2, true)));
        });
    }

    [TestMethod]
    public void The_use_component_and_an_npcs_item_use_run_the_targets_use_script()
    {
        var target = Row(1, Npc, (ScrPoint.Use, Default(1)));
        var food = Row(2, WeaponType, (ScrPoint.Use, Skip(2)));
        With([target, food], (hooks, live, flag) =>
        {
            Assert.IsFalse(hooks.UseScriptOfCast(SessionSpellCaster.Hero));
            Assert.IsTrue(hooks.UseScriptOfCast(Id(target)));
            Assert.IsTrue(flag(FlagOf(1, false)));
            Assert.AreEqual(1, live.Talks);
            Assert.IsFalse(hooks.NpcItemUse(Id(target), Id(food), "pc"), "the script skipped the default");
            Assert.IsTrue(flag(FlagOf(2, true)));
        });
    }

    [TestMethod]
    public void An_npc_item_use_is_traced_when_the_run_applied_and_goes_on_without_a_script_when_the_run_is_refused()
    {
        // ARC-SCRIPT-2537 (the viewer's AiItemUseScript is this call): a refused run is a gap of the model, so the use goes on and nothing is traced; an applied run is traced once.
        var user = Row(1, Npc);
        var food = Row(2, WeaponType, (ScrPoint.Use, Skip(2)));
        var plain = Row(3, WeaponType, (ScrPoint.Use, Default(3)));
        With([user, food, plain], (hooks, live, flag) =>
        {
            Assert.IsTrue(hooks.NpcItemUse(Id(user), "oid:" + new string('f', 64), "pc"), "an item the host does not know: the use goes on");
            Assert.AreEqual(0, live.Traces.Count, "a refused run leaves no item-use trace");
            Assert.IsTrue(hooks.NpcItemUse(Id(user), Id(plain), "pc"), "run default: the use goes on");
            Assert.IsFalse(hooks.NpcItemUse(Id(user), Id(food), "pc"), "skip default: the use stops");
            Assert.AreEqual(2, live.Traces.Count(t => t.Contains("ARC-SCRIPT-1590 item-use npc=")), string.Join("|", live.Traces));
        });
    }
}
