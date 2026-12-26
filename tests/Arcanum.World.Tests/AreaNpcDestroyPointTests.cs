using System.Buffers.Binary;
using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Objects;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-SCRIPT-2963 (ledger TD2, CC1, TZ98): a script's destroy (68) of a placed NPC of the shown map runs the NPC's destroy point (2) first, the NPC as the triggerer and the attachee. Answer 0 (skip default) keeps the NPC;
/// the point's own effects apply either way. Invented scripts of the shape of the installed 2932 (an NPC's call destroys itself) and 1257 (a point that sets a flag and answers run default).
/// </summary>
[TestClass]
public sealed class AreaNpcDestroyPointTests
{
    private const int DestroyScript = 831, PointGoes = 832, PointKeeps = 833, NpcType = 16, FlagGoes = 2961, FlagKeeps = 2962;
    private const byte Attachee = (byte)ScrFocusKind.Attachee;
    private static readonly (byte Kind, int Value)[] None = [];

    private static AreaObjectKey Key(int index) => new(new string('a', 64), 1, AreaSourceKind.Mobile, 1, index, index * 100L, new string((char)('a' + index), 64), 100);

    private static AreaObjectRecord Npc(int index, int point)
    {
        var fields = new List<AreaFieldValue>
        {
            new(18, AreaPresence.Value, AreaValueOrigin.Instance, 0u, [], null),
            new(31, AreaPresence.Array, AreaValueOrigin.Instance, null, [new(ScrPoint.Heartbeat, [0, 0, DestroyScript]), new(ScrPoint.Destroy, [0, 0, point])], null),
        };
        return new(Key(index), 0, NpcType, 0, "p", "p", "r", "s", AreaScope.Core, null, 10 + index, 20, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [], fields, true, true, true);
    }

    private static void WithContent(Action<ScriptContent> test)
    {
        var root = Directory.CreateTempSubdirectory("arc-script-2963-");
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
            Write("scr/00831destroy.scr", Program((ScrCatalogue.Action.Destroy, [(Attachee, 0)])));
            Write("scr/00832pointgoes.scr", Program((ScrCatalogue.Action.SetGlobalFlag, [((byte)ScrValueKind.Number, FlagGoes)]), (ScrCatalogue.Action.ReturnRunDefault, [])));
            Write("scr/00833pointkeeps.scr", Program((ScrCatalogue.Action.SetGlobalFlag, [((byte)ScrValueKind.Number, FlagKeeps)]), (ScrCatalogue.Action.ReturnSkipDefault, [])));
            using var content = ScriptContent.Open(ContentMountPlan.Discover(root.FullName, "Syn").Plan!).Content!;
            test(content);
        }
        finally { root.Delete(true); }
    }

    private static byte[] Program(params (int Action, (byte Kind, int Value)[] Operands)[] lines)
    {
        var bytes = new byte[64 + lines.Length * 132];
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(52), lines.Length);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(56), lines.Length);
        for (var line = 0; line < lines.Length; line++)
        {
            var slot = bytes.AsSpan(64 + line * 132 + 44, 44);
            BinaryPrimitives.WriteInt32LittleEndian(slot, lines[line].Action);
            for (var i = 0; i < lines[line].Operands.Length; i++) { slot[4 + i] = lines[line].Operands[i].Kind; BinaryPrimitives.WriteInt32LittleEndian(slot[(12 + 4 * i)..], lines[line].Operands[i].Value); }
        }
        return bytes;
    }

    private static AreaScriptWorld World() => AreaScriptEmptyWorld.World with { PcCell = () => new(12, 20) };

    [TestMethod]
    public void A_script_destroy_of_a_placed_npc_runs_its_destroy_point_and_goes_on_when_it_answers_run_default()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            var npc = Npc(1, PointGoes);
            var host = new AreaUseScriptHost(session, 1, [npc], [], content, World());
            var ran = host.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.IsTrue(host.GlobalFlag(FlagGoes), "the point ran first");
            Assert.IsTrue(AreaUseScriptHost.Destroyed(session, 1, AreaUseScriptHost.EntityId(npc)), "answer run default: the NPC is destroyed");
        });
    }

    [TestMethod]
    public void A_destroy_point_that_skips_the_default_keeps_the_npc_but_its_effects_apply()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            var npc = Npc(1, PointKeeps);
            var host = new AreaUseScriptHost(session, 1, [npc], [], content, World());
            var ran = host.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.IsTrue(host.GlobalFlag(FlagKeeps), "the point ran first");
            Assert.IsFalse(AreaUseScriptHost.Destroyed(session, 1, AreaUseScriptHost.EntityId(npc)), "answer skip default: the NPC stays");
        });
    }

    // ARC-MAGIC-5821 (DZ4, MG49): goal 32 on a living NPC, in both modes; on a dead one Steamwoven destroys too.
    [TestMethod]
    public void Goal_32_destroys_the_dead_and_only_in_the_original_the_living()
    {
        foreach (var (mode, dead, expected) in new[] { (RuleMode.Steamwoven, false, AreaGoalDestroyOutcome.Alive), (RuleMode.Steamwoven, true, AreaGoalDestroyOutcome.Destroyed),
            (RuleMode.Original, false, AreaGoalDestroyOutcome.Destroyed), (RuleMode.Original, true, AreaGoalDestroyOutcome.Destroyed) })
            WithContent(content =>
            {
                using var session = ConversationSessionFixture.CreateWithHero();
                session.SelectRules(mode);
                var npc = Npc(1, PointGoes);
                var id = AreaUseScriptHost.EntityId(npc);
                var host = new AreaUseScriptHost(session, 1, [npc], [], content, World());
                if (dead) Assert.AreEqual(GameSessionDisposition.Changed, session.Kill(session.Version, SessionLifeTarget.Critter(id, new() { HitPointPoints = 10, FatiguePoints = 10 }, LifeState.Unharmed)).Disposition);
                Assert.AreEqual(expected, host.DestroyByGoal(id).Outcome, $"{mode} dead={dead}");
                Assert.AreEqual(expected == AreaGoalDestroyOutcome.Destroyed, AreaUseScriptHost.Destroyed(session, 1, id));
                Assert.AreEqual(expected == AreaGoalDestroyOutcome.Destroyed, host.GlobalFlag(FlagGoes), "the destroy point runs with the destroy");
                if (expected == AreaGoalDestroyOutcome.Destroyed) Assert.AreEqual(AreaGoalDestroyOutcome.Gone, host.DestroyByGoal(id).Outcome, "a second time finds it gone");
            });
    }

    [TestMethod]
    public void Goal_32_leaves_an_npc_whose_destroy_point_answers_0_switched_off()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            session.SelectRules(RuleMode.Original);
            var npc = Npc(1, PointKeeps);
            var id = AreaUseScriptHost.EntityId(npc);
            var host = new AreaUseScriptHost(session, 1, [npc], [], content, World());
            Assert.AreEqual(AreaGoalDestroyOutcome.Kept, host.DestroyByGoal(id).Outcome);
            Assert.IsFalse(AreaUseScriptHost.Destroyed(session, 1, id));
            Assert.IsTrue(AreaUseScriptHost.SwitchedOff(session, 1, id));
        });
    }

    [TestMethod]
    public void Goal_32_destroys_a_door_a_scenery_a_container_and_a_trap()
    {
        WithContent(content =>
        {
            foreach (var (type, kind) in new[] { (1, DamageableObjectKind.Portal), (2, DamageableObjectKind.Container), (3, DamageableObjectKind.Scenery), (17, DamageableObjectKind.Trap) })
            {
                using var session = ConversationSessionFixture.CreateWithHero();
                var row = Npc(1, 0) with { Type = type };
                var id = AreaUseScriptHost.EntityId(row);
                var host = new AreaUseScriptHost(session, 1, [row], [], content, World());
                Assert.AreEqual(AreaGoalDestroyOutcome.Destroyed, host.DestroyByGoal(id).Outcome, $"type {type}");
                Assert.AreEqual(SessionObjectCondition.Destroyed, session.QueryObjectCondition(new(1), id, kind), $"type {type}");
                Assert.AreEqual(AreaGoalDestroyOutcome.Gone, host.DestroyByGoal(id).Outcome, $"type {type}");
            }
        });
    }

    // ARC-MAGIC-5821 (AC4): every item that lies on the ground goes, whatever laid it there; a held one does not.
    [TestMethod]
    public void Goal_32_destroys_an_item_on_the_ground_whatever_laid_it_there()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            var map = new SessionMapId(1);
            var kind = new SessionItemKind(SessionItemType.Generic, 15172, 7001, 15172);
            var facts = new SessionItemFacts(kind, 5, 0, -1, null, []);
            AreaObjectRecord[] rows = [.. new[] { 1, 2, 3, 4, 5, 6 }.Select(i => Npc(i, i == 5 ? PointKeeps : i == 1 ? PointGoes : 0) with { Type = 14 })];
            var ids = rows.Select(AreaUseScriptHost.EntityId).ToArray();
            string laid = ids[0], spilled = ids[1], dropped = ids[2], held = ids[3], vetoes = ids[4], taken = ids[5];
            Assert.AreEqual(GameSessionFailure.None, session.AttachMapInventory(map, new(
                [new("chest", SessionHolderKind.Container, false, false, [], [spilled]), new("npc:1", SessionHolderKind.Npc, false, false, [], [dropped, held])],
                [new(laid, facts, new(11, 20)), new(spilled, facts, null), new(dropped, facts, null), new(held, facts, null), new(vetoes, facts, new(12, 20)), new(taken, facts, new(13, 20))])).Failure);
            Assert.AreEqual(GameSessionDisposition.Changed, session.DamageObject(session.Version, new(map, "chest", new() { Kind = DamageableObjectKind.Container, Points = 10, Cell = new(14, 20) }), 30000).Disposition);
            Assert.AreEqual(GameSessionDisposition.Changed, session.SetMapChange(session.Version, map, MapChangeKey.ForEntity(dropped, GameSessionOwner.ItemDroppedProperty), GameSessionOwner.ItemDroppedValue(new(15, 20))).Disposition);
            Assert.AreEqual(GameSessionDisposition.Changed, session.PickUpItem(session.Version, taken, _ => SessionInsertVerdict.Accepted).Disposition);
            var made = session.CreateGroundItem(session.Version, kind, map, new CellCoord(16, 20), new OpenGround()).Item!;
            var host = new AreaUseScriptHost(session, 1, rows, [], content, World());

            foreach (var (item, how) in new[] { (laid, "laid by the map"), (spilled, "spilled by a broken container"), (dropped, "dropped by an NPC"), (made, "made by the session, with no row") })
            {
                Assert.AreEqual(AreaGoalDestroyOutcome.Destroyed, host.DestroyByGoal(item).Outcome, how);
                Assert.IsTrue(session.IsItemDestroyed(item), how);
                Assert.IsFalse(session.QueryMapInventory(map)!.Ground.Any(g => g.Item.Entity == item), how + ": off the ground");
                Assert.AreEqual(AreaGoalDestroyOutcome.Gone, host.DestroyByGoal(item).Outcome, how + ": a second time");
            }
            Assert.IsTrue(host.GlobalFlag(FlagGoes), "the item's destroy point ran");
            Assert.AreEqual(AreaGoalDestroyOutcome.Kept, host.DestroyByGoal(vetoes).Outcome);
            Assert.IsFalse(session.IsItemDestroyed(vetoes), "the point answered 0");
            foreach (var item in new[] { held, taken })
            {
                Assert.AreNotEqual(AreaGoalDestroyOutcome.Destroyed, host.DestroyByGoal(item).Outcome);
                Assert.IsFalse(session.IsItemDestroyed(item), "an item somebody holds is not on the ground");
            }
        });
    }

    private sealed class OpenGround : Arcanum.Simulation.Items.IDropMap
    {
        public CellCoord? Step(CellCoord from, int rotation) => from;
        public Arcanum.Simulation.Items.DropPath Path(CellCoord from, CellCoord to, Arcanum.Simulation.Items.DropOwner who) => new(0, 0, []);
        public bool HasCritter(CellCoord cell) => false;
    }

    // ARC-MAGIC-5821 (AC2): a companion of the hero on its home map and on another one, and a critter the session created.
    [TestMethod]
    public void Goal_32_destroys_a_companion_at_home_and_away_and_a_created_critter()
    {
        WithContent(content =>
        {
            foreach (var home in new[] { 1, 2 })
            {
                using var session = ConversationSessionFixture.CreateWithHero();
                var npc = Npc(1, 0) with { Key = Key(1) with { RuntimeMap = home } };
                var id = AreaUseScriptHost.EntityId(npc);
                var gone = new List<ScrObjectRef>();
                var facts = new SessionItemFacts(new(SessionItemType.Generic, 15172, 7001, 15172), 5, 0, -1, null, []);
                Assert.AreEqual(GameSessionFailure.None, session.AttachMapInventory(new(home), new([new(id, SessionHolderKind.Npc, false, false, [], ["bread", "relic"])], [new("bread", facts, null), new("relic", facts with { Invulnerable = true }, null)])).Failure);
                Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinLeader(session.Version, id, "npc:chief").Disposition);
                var world = World() with { Companions = () => [new(id, npc, home)], ObjectDestroyed = gone.Add, CritterCell = _ => new CellCoord(13, 21) };
                var host = new AreaUseScriptHost(session, 1, home == 1 ? [npc] : [], [], content, world);
                Assert.AreEqual(GameSessionDisposition.Changed, session.Kill(session.Version, SessionLifeTarget.Critter(id, new() { HitPointPoints = 10, FatiguePoints = 10 }, LifeState.Unharmed)).Disposition);
                Assert.AreEqual(AreaGoalDestroyOutcome.Destroyed, host.DestroyByGoal(id).Outcome, $"home {home}");
                Assert.IsTrue(AreaUseScriptHost.Destroyed(session, home, id), $"home {home}: destroyed in the records of its home map");
                Assert.IsNull(session.QueryLeader(id), $"home {home}: it left its leader");
                Assert.AreEqual(1, gone.Count, $"home {home}: the hosts are told once");
                Assert.IsTrue(session.QueryItemLies(new(1), "relic"), $"home {home}: the invulnerable thing lies on the shown map");
                Assert.IsFalse(session.QueryItemLies(new(1), "bread"), $"home {home}: the other went with it");
            }
            using var own = ConversationSessionFixture.CreateWithHero();
            var made = own.CreateObject(own.Version, SessionCreatedKind.Critter, 28359, new(1), new(12, 21)).Object!.Entity;
            var row = Npc(2, 0) with { WorldX = 12, WorldY = 21 };
            var created = new AreaUseScriptHost(own, 1, [], [], content, World() with { CreatedRow = entity => entity == made && own.QueryCreatedObject(made) is not null
                ? row with { Key = row.Key with { ObjectIdSha256 = CreatedObjectRows.KeyId(made) } } : null });
            Assert.AreEqual(GameSessionDisposition.Changed, own.Kill(own.Version, SessionLifeTarget.Critter(made, new(), default)).Disposition);
            Assert.AreEqual(AreaGoalDestroyOutcome.Destroyed, created.DestroyByGoal(made).Outcome);
            Assert.IsNull(own.QueryCreatedObject(made), "the created critter is deleted");
        });
    }

    // ARC-SCRIPT-2963 opt-in (DAT_ROOT): the installed destroy script 2932 (the call that dialog 2532 of the placed NPC of prototype 17262 defers) on an invented NPC row that carries the installed destroy point 1257.
    [TestMethod, TestCategory("RealData")]
    public void The_installed_script_2932_destroys_an_npc_with_the_installed_destroy_point_1257()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) { Assert.Inconclusive("DAT_ROOT is required for the opt-in check; this is not a synthetic pass."); return; }
        using var content = ConversationSessionFixture.Scripts(root);
        using var session = ConversationSessionFixture.CreateWithHero();
        var npc = Npc(1, 1257) with { EffectiveFields = [new(18, AreaPresence.Value, AreaValueOrigin.Instance, 0u, [], null), new(31, AreaPresence.Array, AreaValueOrigin.Instance, null, [new(ScrPoint.Heartbeat, [0, 0, 2932]), new(ScrPoint.Destroy, [0, 0, 1257])], null)] };
        var host = new AreaUseScriptHost(session, 1, [npc], [], content, World());
        var ran = host.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
        Console.WriteLine($"script 2932 with point 1257: outcome {ran.Outcome}, run {ran.Run?.Outcome}/{ran.Run?.Stop}, detail {ran.Detail}");
        Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
        Assert.IsTrue(AreaUseScriptHost.Destroyed(session, 1, AreaUseScriptHost.EntityId(npc)), "point 1257 answers run default: the NPC goes");
    }
}
