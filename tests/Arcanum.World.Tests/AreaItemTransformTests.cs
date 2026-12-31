using System.Buffers.Binary;
using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-SCRIPT-3942 (ledger TZ58-TZ61): a use run of the use-script host transforms the item in use. Synthetic rows and a synthetic script of the shape of the installed 1198
/// (toggle state of the target, transform the item, skip default); the installed script itself runs in the opt-in real-data test.
/// </summary>
[TestClass]
public sealed class AreaItemTransformTests
{
    private const int TransformScript = 821, DestroyScript = 822, DestroyRefusedScript = 823, DestroyKillScript = 824, DyingGuardScript = 825, NpcType = 16, GenericType = 14, NpcName = 6556, OldPrototype = 15087, NewPrototype = 15088, Operand = 15068;
    private const byte Attachee = (byte)ScrFocusKind.Attachee, Extra = (byte)ScrFocusKind.ExtraObject;

    private static AreaObjectKey Key(int index) => new(new string('a', 64), 1, AreaSourceKind.Mobile, 1, index, index * 100L, new string((char)('a' + index), 64), 100);
    private static string Entity(int index) => "oid:" + Key(index).ObjectIdSha256;

    private static AreaObjectRecord Row(int index, int type, int? script)
    {
        var fields = new List<AreaFieldValue> { new(18, AreaPresence.Value, AreaValueOrigin.Instance, 0u, [], null), new(21, AreaPresence.Value, AreaValueOrigin.Instance, NpcName, [], null) };
        if (script is { } use) fields.Add(new(31, AreaPresence.Array, AreaValueOrigin.Instance, null, [new(ScrPoint.Use, [0, 0, use])], null));
        return new(Key(index), 0, type, 0, "p", "p", "r", "s", AreaScope.Core, null, 10 + index, 20, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [], fields, true, true, true);
    }

    private static AreaInventoryMap Item(int script, SessionItemType type) => new(1, new([], [new SessionSeedItem(Entity(6), new(new(type, OldPrototype, 5609, 15067), 10, 0, 0, null, []), new CellCoord(16, 20))]),
        new Dictionary<string, AreaObjectRecord> { [Entity(6)] = Row(6, GenericType, script) });

    private static AreaPrototypeItem Made(params SessionPrototypeScript[] scripts) => new(new(SessionItemType.Generic, NewPrototype, 5610, 15068), 0x1234, new(50)) { Scripts = scripts };

    private static AreaScriptWorld World(Func<int, AreaPrototypeItem?> items) => AreaScriptEmptyWorld.World with { PcCell = () => new(12, 20), Item = items };

    private static void WithContent(Action<ScriptContent> test)
    {
        var root = Directory.CreateTempSubdirectory("arc-script-3942-");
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
            Write("scr/00821transform.scr", Program(
                (ScrCatalogue.Action.ToggleState, [(Extra, -1)]),
                (ScrCatalogue.Action.TransformObject, [((byte)ScrValueKind.Number, Operand)]),
                (ScrCatalogue.Action.ReturnSkipDefault, [])));
            Write("scr/00822destroy.scr", Program((ScrCatalogue.Action.Destroy, [(Attachee, 0)])));
            // ARC-SCRIPT-4372 (IAT19): 823, a local flag, the item in use destroys itself, a global flag (3), then a queue slide the host refuses.
            Write("scr/00823destroyrefused.scr", Program((ScrCatalogue.Action.SetLocalFlag, [((byte)ScrValueKind.Number, 0)]), (ScrCatalogue.Action.Destroy, [(Attachee, 0)]), (ScrCatalogue.Action.SetGlobalFlag, [((byte)ScrValueKind.Number, 2351)]), (ScrCatalogue.Action.QueueSlide, [((byte)ScrValueKind.Number, 1)]), (ScrCatalogue.Action.ReturnRunDefault, [])));
            // ARC-SCRIPT-4382: 824, the item in use destroys itself and then kills its extra object (the use target); 825, a dying script guarded by its own local flag 0 (run default when set, else set it).
            Write("scr/00824destroykill.scr", Program((ScrCatalogue.Action.Destroy, [(Attachee, 0)]), (ScrCatalogue.Action.Kill, [(Extra, -1)]), (ScrCatalogue.Action.ReturnRunDefault, [])));
            Write("scr/00825dyingguard.scr", Program((ScrCatalogue.Action.SetLocalFlag, [((byte)ScrValueKind.Number, 0)]), (ScrCatalogue.Action.ReturnRunDefault, [])));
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

    // The hero holds the item beside an NPC of the shown map, which is the use's target.
    private static (AreaUseScriptHost Host, AreaObjectRecord Npc) Setup(GameSessionOwner session, ScriptContent content, SessionItemType type, Func<int, AreaPrototypeItem?> items, SessionInsertCheck? insert = null)
    {
        var map = Item(TransformScript, type);
        var inventory = new AreaInventoryHost([map]);
        Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
        Assert.AreEqual(GameSessionDisposition.Changed, inventory.PickUp(session, Entity(6)).Disposition);
        var npc = Row(1, NpcType, null);
        return (new AreaUseScriptHost(session, 1, [npc], [map], content, World(items)) { InsertCheck = insert }, npc);
    }

    [TestMethod]
    public void The_target_toggles_and_the_item_in_use_becomes_the_new_item_in_the_heros_list()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            var (host, npc) = Setup(session, content, SessionItemType.Generic, number => number == Operand ? Made() : null);
            var ran = host.RunItemUse(1, Entity(6), session.Rules.Scripts, AreaUseScriptHost.EntityId(npc));
            Assert.AreEqual((AreaScriptedUseOutcome.NoTeleport, ScrOutcome.SkipDefault), (ran.Outcome, ran.Run!.Outcome), ran.Detail);
            Assert.IsFalse(ran.Detail.Contains("left out", StringComparison.Ordinal), ran.Detail);
            Assert.IsTrue(AreaUseScriptHost.NpcOff(session, 1, AreaUseScriptHost.EntityId(npc), 0), "the target is switched off");
            Assert.IsTrue(session.IsItemDestroyed(Entity(6)), "the old item is destroyed");
            var made = host.LastCreatedItem!.Value;
            Assert.AreEqual((GameSessionDisposition.Changed, SessionInsertVerdict.Accepted), (made.Disposition, made.Verdict), made.Failure.ToString());
            Assert.AreEqual(NewPrototype, session.QueryPrototypeItemKind(made.Item!)!.Value.Prototype);
            Assert.AreEqual(made.Item, session.QueryNamedItem(null, 5610)?.Entity, "the hero holds it");
            Assert.IsNull(session.QueryNamedItem(null, 5609), "the old one is gone");
            using var loaded = ConversationSessionFixture.SaveAndLoad(session);
            Assert.IsTrue(loaded.IsItemDestroyed(Entity(6)), "saved");
            Assert.AreEqual(NewPrototype, loaded.QueryPrototypeItemKind(made.Item!)!.Value.Prototype);
        });
    }

    // Review of #4372 (F2, F1): an item use that destroyed the item at its line, then a refused line: the later flag applied at its line, the item's own slot is not stored on the gone item (no orphan map change), and the run says it applied something.
    [TestMethod]
    public void An_item_use_refused_after_the_item_destroyed_itself_keeps_the_lines_and_stores_no_slot_on_the_gone_item()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            var map = Item(DestroyRefusedScript, SessionItemType.Food);
            var inventory = new AreaInventoryHost([map]);
            Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
            Assert.AreEqual(GameSessionDisposition.Changed, inventory.PickUp(session, Entity(6)).Disposition);
            var host = new AreaUseScriptHost(session, 1, [], [map], content, World(_ => null));
            var ran = host.RunItemUse(1, Entity(6), session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, ran.Outcome, ran.Detail);
            Assert.IsTrue(session.IsItemDestroyed(Entity(6)), "the item destroyed itself at its line: " + ran.Detail);
            Assert.IsTrue(host.GlobalFlag(2351), "the flag line after the destroy applied at its line");
            Assert.IsTrue(ran.AppliedAtLine);
            Assert.IsNull(session.QueryObjectChange(new SessionMapId(1), MapChangeKey.ForEntity(Entity(6), AreaUseScriptHost.SlotProperty(ScrPoint.Use, "lf"))), "no slot is stored on the destroyed item");
        });
    }

    // ARC-SCRIPT-4382 (review F3 of #4372): the item in use is the state of the item-use run itself; a dying script nested in it (the kill of its target) writes its own slot after the item destroyed itself.
    [TestMethod]
    public void A_dying_script_nested_in_an_item_use_stores_its_own_slot_after_the_item_destroyed_itself()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            var map = Item(DestroyKillScript, SessionItemType.Food);
            var inventory = new AreaInventoryHost([map]);
            Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
            Assert.AreEqual(GameSessionDisposition.Changed, inventory.PickUp(session, Entity(6)).Disposition);
            var npc = DyingRow(1, DyingGuardScript);
            AreaUseScriptHost? host = null;
            var world = World(_ => null) with { Kill = victim => { host!.RunDying(victim.Code, null, session.Rules.Scripts); return true; } };
            host = new AreaUseScriptHost(session, 1, [npc], [map], content, world);
            var ran = host.RunItemUse(1, Entity(6), session.Rules.Scripts, AreaUseScriptHost.EntityId(npc));
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.IsTrue(session.IsItemDestroyed(Entity(6)), "the item destroyed itself at its line");
            Assert.IsNotNull(session.QueryObjectChange(new SessionMapId(1), MapChangeKey.ForEntity(AreaUseScriptHost.EntityId(npc), AreaUseScriptHost.SlotProperty(ScrPoint.Dying, "lf"))), "the dying run's once-guard flag is stored on the NPC");
        });
    }

    private static AreaObjectRecord DyingRow(int index, int script)
    {
        var fields = new List<AreaFieldValue> { new(18, AreaPresence.Value, AreaValueOrigin.Instance, 0u, [], null), new(21, AreaPresence.Value, AreaValueOrigin.Instance, NpcName, [], null), new(31, AreaPresence.Array, AreaValueOrigin.Instance, null, [new(ScrPoint.Dying, [0, 0, script])], null) };
        return new(Key(index), 0, NpcType, 0, "p", "p", "r", "s", AreaScope.Core, null, 10 + index, 20, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [], fields, true, true, true);
    }

    [TestMethod]
    public void A_new_item_the_hero_cannot_take_lies_on_the_ground_and_the_old_one_is_gone()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            var (host, npc) = Setup(session, content, SessionItemType.Generic, _ => Made(), _ => SessionInsertVerdict.NoRoom);
            var ran = host.RunItemUse(1, Entity(6), session.Rules.Scripts, AreaUseScriptHost.EntityId(npc));
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.IsTrue(session.IsItemDestroyed(Entity(6)));
            var made = host.LastCreatedItem!.Value;
            Assert.AreEqual(SessionInsertVerdict.NoRoom, made.Verdict);
            Assert.IsTrue(session.QueryPlacedItems().Any(placed => placed.Entity == made.Item), "on the hero's tile");
            CollectionAssert.AreEqual(new[] { new SessionItemRefusalReceipt(GameSessionOwner.NoRoomMessage) }, session.TakeItemRefusalReceipts().ToArray(), "ARC-SCRIPT-3957: the refusal's message waits for the window");
        });
    }

    [TestMethod]
    [DataRow(SessionItemType.Food, false, false, DisplayName = "an item in use that is no generic item")]
    [DataRow(SessionItemType.Generic, true, false, DisplayName = "a new prototype with a get script")]
    [DataRow(SessionItemType.Generic, false, true, DisplayName = "no item prototype")]
    public void A_transform_the_host_cannot_make_refuses_the_run_and_keeps_the_lines_before_it(SessionItemType type, bool getScript, bool unknown)
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            var (host, npc) = Setup(session, content, type, _ => unknown ? null : getScript ? Made(new SessionPrototypeScript(SessionScriptPoint.Get, 1, 0, 0)) : Made());
            var ran = host.RunItemUse(1, Entity(6), session.Rules.Scripts, AreaUseScriptHost.EntityId(npc));
            Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, ran.Outcome, ran.Detail);
            StringAssert.Contains(ran.Detail, "transform of");
            Assert.IsFalse(session.IsItemDestroyed(Entity(6)));
            // ARC-SCRIPT-4372 (IAD4): the toggle line before the refused transform applied at its line.
            Assert.IsTrue(AreaUseScriptHost.NpcOff(session, 1, AreaUseScriptHost.EntityId(npc), 0), "the toggle before it applied at its line");
        });
    }

    // A combat point names its attachee as the item of the run too (for an item read by identity): its transform stays the critter's, not the item path.
    [TestMethod]
    public void A_combat_point_run_does_not_take_the_item_path()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            var npc = Row(1, NpcType, null) with { EffectiveFields = [new(31, AreaPresence.Array, AreaValueOrigin.Instance, null, [new(ScrPoint.CritterHits, [0, 0, TransformScript])], null)] };
            var host = new AreaUseScriptHost(session, 1, [npc], [], content, World(_ => Made()));
            var attacker = new ScrObjectRef(1, AreaUseScriptHost.EntityId(npc));
            var ran = host.RunCombatPoint(ScrPoint.CritterHits, attacker, host.Pc, host.Pc, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, ran.Outcome, ran.Detail);
            StringAssert.Contains(ran.Detail, "its hit points and fatigue are unknown", "the attachee is the creature it is, not the item in use");
        });
    }

    // ARC-SCRIPT-3959 (0x43CCA0 → 0x423FF0, 0x459740): a script destroy (68) of a placed NPC leaves none of its runs and tells the hosts.
    [TestMethod]
    public void A_script_destroy_of_a_placed_npc_ends_its_runs_and_tells_the_hosts()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            var npc = Row(1, NpcType, null) with { EffectiveFields = [new(31, AreaPresence.Array, AreaValueOrigin.Instance, null, [new(ScrPoint.Heartbeat, [0, 0, DestroyScript])], null)] };
            var gone = new List<string>();
            var host = new AreaUseScriptHost(session, 1, [npc], [], content, World(_ => null) with { ObjectDestroyed = obj => gone.Add(obj.Code) });
            var entity = AreaUseScriptHost.EntityId(npc);
            Assert.IsTrue(session.StartGoal(new(entity, GoalStarters.Walk, new GoalFrame(GoalType.MoveToTile)), new AnyStart()).Started);
            var ran = host.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.IsTrue(AreaUseScriptHost.Destroyed(session, 1, entity));
            Assert.AreEqual(0, session.QueryGoals().RunsOf(entity).Count(), "no run of the destroyed NPC is left");
            CollectionAssert.AreEqual(new[] { entity }, gone);
        });
    }

    private sealed class AnyStart : IGoalStartPorts
    {
        public bool GatePasses(GoalStartRequest request) => true;
        public bool Loading => false;
        public bool IsDestroyed(string owner) => false;
    }

    // ARC-SCRIPT-3942 opt-in (DAT_ROOT): the installed use script 1198 with the installed prototype 15088, run on an invented item row and an invented target NPC named as its target is (6556).
    [TestMethod, TestCategory("RealData")]
    public void The_installed_item_use_script_1198_toggles_its_target_and_transforms_the_item()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) { Assert.Inconclusive("DAT_ROOT is required for the opt-in check; this is not a synthetic pass."); return; }
        using var content = ConversationSessionFixture.Scripts(root);
        using var prototypes = new AreaPrototypeItems(ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!);
        using var session = ConversationSessionFixture.CreateWithHero();
        var map = Item(1198, SessionItemType.Generic);
        var inventory = new AreaInventoryHost([map]);
        Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
        Assert.AreEqual(GameSessionDisposition.Changed, inventory.PickUp(session, Entity(6)).Disposition);
        var npc = Row(1, NpcType, null);
        var host = new AreaUseScriptHost(session, 1, [npc], [map], content, World(prototypes.ScriptItem));
        var ran = host.RunItemUse(1, Entity(6), session.Rules.Scripts, AreaUseScriptHost.EntityId(npc));
        Console.WriteLine($"script 1198: outcome {ran.Outcome}, run {ran.Run?.Outcome}/{ran.Run?.Stop}, made {host.LastCreatedItem?.Item} {host.LastCreatedItem?.Verdict}, detail {ran.Detail}");
        Assert.AreEqual((AreaScriptedUseOutcome.NoTeleport, ScrOutcome.SkipDefault), (ran.Outcome, ran.Run!.Outcome), ran.Detail);
        Assert.IsFalse(ran.Detail.Contains("left out", StringComparison.Ordinal), ran.Detail);
        Assert.IsTrue(AreaUseScriptHost.NpcOff(session, 1, AreaUseScriptHost.EntityId(npc), 0));
        Assert.IsTrue(session.IsItemDestroyed(Entity(6)));
        Assert.AreEqual(NewPrototype, session.QueryPrototypeItemKind(host.LastCreatedItem!.Value.Item!)!.Value.Prototype);
    }

    // ARC-SCRIPT-3957 opt-in (DAT_ROOT): the installed 1198 for a hero who cannot take the new item leaves the weight refusal's receipt, and the installed item message file holds the three codes' lines.
    [TestMethod, TestCategory("RealData")]
    public void The_installed_use_script_1198_refused_for_weight_has_its_installed_message()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) { Assert.Inconclusive("DAT_ROOT is required for the opt-in check; this is not a synthetic pass."); return; }
        using var content = ConversationSessionFixture.Scripts(root);
        using var prototypes = new AreaPrototypeItems(ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!);
        using var session = ConversationSessionFixture.CreateWithHero();
        var map = Item(1198, SessionItemType.Generic);
        var inventory = new AreaInventoryHost([map]);
        Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
        Assert.AreEqual(GameSessionDisposition.Changed, inventory.PickUp(session, Entity(6)).Disposition);
        var npc = Row(1, NpcType, null);
        var host = new AreaUseScriptHost(session, 1, [npc], [map], content, World(prototypes.ScriptItem)) { InsertCheck = _ => SessionInsertVerdict.TooHeavy };
        var ran = host.RunItemUse(1, Entity(6), session.Rules.Scripts, AreaUseScriptHost.EntityId(npc));
        Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
        var receipt = session.TakeItemRefusalReceipts().Single();
        Assert.AreEqual(GameSessionOwner.TooHeavyMessage, receipt.Message);
        var (status, texts, detail) = AreaLevelTexts.Load(Path.Combine(root, "modules", "Arcanum.dat"));
        Assert.AreEqual(AreaLevelTextsStatus.Ready, status, detail);
        foreach (var number in new[] { GameSessionOwner.TooHeavyMessage, GameSessionOwner.NoRoomMessage, GameSessionOwner.TechnophobiaMessage })
            Assert.IsFalse(string.IsNullOrWhiteSpace(texts.Text(AreaLevelTexts.ItemPath, number)), $"item message {number}");
    }
}
