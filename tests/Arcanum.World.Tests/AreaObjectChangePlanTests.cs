using System.Buffers.Binary;
using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>A script's destroy, kill and toggle state: the check before a run applies decides on one step or a refusal, and the apply only carries that step out. Invented rows and scripts; no original data (ARC-DEV-6088).</summary>
[TestClass]
public sealed class AreaObjectChangePlanTests
{
    private const int NpcType = 16, SceneryType = 3, GenericType = 14, TransformThenItem = 871, TransformThenKill = 872, OwnDestroy = 873, OffFlag = 0x2, Shaper = 1, Other = 2, Bush = 3, Lying = 6, Foreign = 7;
    private const byte Attachee = (byte)ScrFocusKind.Attachee, Triggerer = (byte)ScrFocusKind.Triggerer, Looped = (byte)ScrFocusKind.CurrentLoopedObject, Items = (byte)ScrFocusKind.EveryItemInVicinity;

    private static AreaObjectKey Key(int index, int map = 1) => new(new string('a', 64), map, AreaSourceKind.Mobile, 1, index, index * 100L, new string((char)('a' + index), 64), 100);
    private static ScrObjectRef Ref(int index, int map = 1) => new(map, "oid:" + Key(index).ObjectIdSha256);
    private static ScrObjectRef Pc => new(1, AreaScriptHost.PcCode);

    private static AreaObjectRecord Row(int index, int type, uint flags = 0, int point = ScrPoint.Dying, int script = 0)
    {
        var fields = new List<AreaFieldValue> { new(18, AreaPresence.Value, AreaValueOrigin.Instance, flags, [], null), new(21, AreaPresence.Value, AreaValueOrigin.Instance, 5000 + index, [], null) };
        if (script != 0) fields.Add(new(31, AreaPresence.Array, AreaValueOrigin.Instance, null, [new(point, [0, 0, script])], null));
        return new(Key(index), 0, type, 0, "p", "p", "r", "s", AreaScope.Core, null, 10 + index, 20, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [], fields, true, true, true);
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

    // The shaper turns itself into a critter in its first line, so every later request of its run waits for the finish: all are checked first, then all are applied.
    private static void WithHost(Action<GameSessionOwner, AreaUseScriptHost> test, Func<AreaScriptWorld, AreaScriptWorld>? tune = null, int script = TransformThenKill, uint otherFlags = 0, int itemDestroyScript = 0, bool hero = true)
    {
        var root = Directory.CreateTempSubdirectory("arc-dev-6088-");
        try
        {
            void Write(string relative, byte[] bytes)
            {
                var path = Path.Combine(root.FullName, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllBytes(path, bytes);
            }
            (int, (byte, int)[]) transform = (ScrCatalogue.Action.TransformObject, [((byte)ScrValueKind.Number, 27368)]);
            Write("tig.dat", AreaOwnerFixture.Dat());
            Write("modules/Syn.dat", AreaOwnerFixture.Dat());
            Write("scr/00871item.scr", Program(transform, (ScrCatalogue.Action.AssignObject, [(Attachee, 0), (Triggerer, 0)]), (ScrCatalogue.Action.LoopFor, [(Items, 0)]), (ScrCatalogue.Action.Destroy, [(Looped, 0)]), (ScrCatalogue.Action.Destroy, [(Looped, 0)]),
                (ScrCatalogue.Action.LoopEnd, []), (ScrCatalogue.Action.ReturnRunDefault, [])));
            Write("scr/00872kill.scr", Program(transform, (ScrCatalogue.Action.Kill, [(Triggerer, 0)]), (ScrCatalogue.Action.Kill, [(Triggerer, 0)]), (ScrCatalogue.Action.ReturnRunDefault, [])));
            Write("scr/00873own.scr", Program((ScrCatalogue.Action.ReturnRunDefault, [])));
            using var content = ScriptContent.Open(ContentMountPlan.Discover(root.FullName, "Syn").Plan!).Content!;
            using var session = hero ? ConversationSessionFixture.CreateWithHero() : ConversationSessionFixture.Create();
            var map = new AreaInventoryMap(1, new([], [new(Ref(Lying).Code, new(new(SessionItemType.Generic, 15006, 5006, 15067), 10, 0, 0, null, []), new CellCoord(16, 20))]),
                new Dictionary<string, AreaObjectRecord> { [Ref(Lying).Code] = Row(Lying, GenericType, point: ScrPoint.Destroy, script: itemDestroyScript) });
            if (hero)
            {
                var inventory = new AreaInventoryHost([map]);
                Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
                Assert.AreEqual(GameSessionDisposition.Changed, inventory.PickUp(session, Ref(Lying).Code).Disposition);
                Assert.AreEqual(GameSessionDisposition.Changed, session.DropHeroItem(session.Version, Ref(Lying).Code, new(new(SessionItemType.Generic, 15006, 5006, 15067), false, [])).Disposition);
            }
            var world = AreaScriptEmptyWorld.World with { PcCell = () => session.QueryActor().Cell, Critter = _ => true, Vitals = _ => new AreaScriptVitals(40, 40, 20, 20, 0) };
            test(session, new AreaUseScriptHost(session, 1, [Row(Shaper, NpcType, script: script), Row(Other, NpcType, otherFlags), Row(Bush, SceneryType)], [map], content, tune?.Invoke(world) ?? world));
        }
        finally { root.Delete(true); }
    }

    // Each kind on each sort of object it can change: allowed by the check, changed by the apply.
    [TestMethod]
    [DataRow(ScrObjectStateChange.Destroy, Other)]
    [DataRow(ScrObjectStateChange.Destroy, Bush)]
    [DataRow(ScrObjectStateChange.Destroy, Lying)]
    [DataRow(ScrObjectStateChange.Kill, 0)]
    [DataRow(ScrObjectStateChange.ToggleOff, Other)]
    [DataRow(ScrObjectStateChange.ToggleOff, Other, (uint)OffFlag)]
    [DataRow(ScrObjectStateChange.ToggleOff, Bush)]
    public void A_change_the_check_did_not_allow_is_not_made_and_an_allowed_one_is(ScrObjectStateChange change, int index, uint flags = 0) =>
        WithHost((session, host) =>
        {
            var request = new ScrObjectStateRequest(change, index == 0 ? Pc : Ref(index));
            var before = session.Version;
            Assert.IsFalse(host.ApplyObjectState(request, null), "no plan, no change");
            Assert.AreEqual(before, session.Version, "the session is untouched");
            Assert.AreEqual((true, null), host.ApplyMadeRequest(request));
            Assert.AreNotEqual(before, session.Version, "changed by the plan's step");
        }, otherFlags: flags);

    [TestMethod]
    public void Every_refusal_keeps_its_text_and_changes_nothing()
    {
        void Refused(ScrObjectStateChange change, ScrObjectRef obj, string text, Func<AreaScriptWorld, AreaScriptWorld>? tune = null, int itemDestroyScript = 0, bool hero = true) => WithHost((session, host) =>
        {
            var before = session.Version;
            Assert.AreEqual(text, host.ItemObjectStateRefusal([new(change, obj)]));
            Assert.AreEqual((true, text), host.ApplyMadeRequest(new(change, obj)));
            Assert.AreEqual(before, session.Version);
        }, tune, itemDestroyScript: itemDestroyScript, hero: hero);
        var (away, item) = (Ref(Foreign, 9), Ref(Lying).Code);
        Refused(ScrObjectStateChange.Destroy, Pc, "destroy of pc is not modelled (only an NPC, a scenery, a container, a trap object or a lying item of the shown map)");
        Refused(ScrObjectStateChange.Destroy, away, $"destroy of {away.Code} is not modelled (only an NPC, a scenery, a container, a trap object or a lying item of the shown map)");
        Refused(ScrObjectStateChange.Destroy, Ref(Lying), $"destroy of {item}, an item on the ground, runs its destroy script, which is not modelled", itemDestroyScript: OwnDestroy);
        Refused(ScrObjectStateChange.Kill, Pc, "kill of pc needs a hero", hero: false);
        Refused(ScrObjectStateChange.Kill, away, $"kill of {away.Code} is not modelled (only an NPC of the shown map)");
        Refused(ScrObjectStateChange.Kill, Ref(Bush), $"kill of {Ref(Bush).Code} is not modelled (only an NPC of the shown map)");
        Refused(ScrObjectStateChange.Kill, Ref(Other), $"kill of {Ref(Other).Code} needs its combat values", world => world with { Kill = null });
        Refused(ScrObjectStateChange.Kill, Ref(Other), $"kill of {Ref(Other).Code} needs its combat values", world => world with { Kill = _ => true, CanKill = _ => false });
        Refused(ScrObjectStateChange.ToggleOff, Pc, "toggle state of pc is not modelled (only an NPC of the shown map)");
        Refused(ScrObjectStateChange.ToggleOff, away, $"toggle state of {away.Code} is not modelled (only an NPC of the shown map)");
    }

    // The second kill was allowed before the first one took place; it is made as allowed and not asked again.
    [TestMethod]
    public void A_change_allowed_with_the_run_is_not_checked_again_when_its_turn_comes()
    {
        var killed = new List<string>();
        WithHost((session, host) =>
        {
            var ran = host.RunDying(Ref(Shaper).Code, Ref(Other), session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.IsNotNull(host.LastTransformed, "the kills waited for the finish behind the transform");
            CollectionAssert.AreEqual(new[] { Ref(Other).Code, Ref(Other).Code }, killed);
        }, world => world with { CanKill = _ => killed.Count == 0, Kill = obj => { killed.Add(obj.Code); return true; } });
    }

    [TestMethod]
    public void An_item_destroyed_twice_by_one_run_is_gone_after_the_first_and_marked_by_the_second() =>
        WithHost((session, host) =>
        {
            var ran = host.RunDying(Ref(Shaper).Code, Pc, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.IsNotNull(host.LastTransformed);
            Assert.IsTrue(session.IsItemDestroyed(Ref(Lying).Code));
            Assert.AreEqual(1L, session.QueryMapChange(new(1), MapChangeKey.ForEntity(Ref(Lying).Code, AreaUseScriptHost.DestroyedProperty)), "the stray record of today; none when #6115 is repaired");
        }, script: TransformThenItem);

    // The step of a transform is the run's own transform or the thrown item host's; one that reaches the plain plan is refused by name.
    [TestMethod]
    [DataRow(Other)]
    [DataRow(Bush)]
    public void A_transform_no_host_planned_is_refused_by_name_and_switches_nothing_off(int index) => WithHost((session, host) =>
    {
        var request = new ScrObjectStateRequest(ScrObjectStateChange.Transform, Ref(index), Value: 27368);
        var before = session.Version;
        var text = $"transform of {Ref(index).Code} into prototype 27368 was planned by no host";
        Assert.AreEqual(text, host.ItemObjectStateRefusal([request]));
        Assert.AreEqual((true, text), host.ApplyMadeRequest(request));
        Assert.IsFalse(host.ApplyObjectState(request, null));
        Assert.AreEqual(before, session.Version, "neither switched off nor changed");
    });

    // A run of another object inside a thrown item's run (its dying script) makes its own transform, and the requests behind it, as outside of one.
    [TestMethod]
    public void A_run_nested_in_a_thrown_item_s_run_makes_its_own_transform()
    {
        var killed = new List<string>();
        WithHost((session, host) =>
        {
            using var thrown = host.BeginThrownRun(Ref(Lying), new CellCoord(16, 20), _ => null, () => false, session.Rules.Scripts, AreaThrownItemScripts.Admission);
            var ran = host.RunDying(Ref(Shaper).Code, Ref(Other), session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.AreEqual(27368 + AreaPrototypeItems.PrototypeOffset, host.LastTransformed?.Prototype);
            Assert.IsTrue(AreaUseScriptHost.Destroyed(session, 1, Ref(Shaper).Code), "the old NPC is gone, not switched off");
            Assert.IsNull(session.QueryMapChange(new(1), MapChangeKey.ForEntity(Ref(Shaper).Code, AreaUseScriptHost.OffProperty)));
            CollectionAssert.AreEqual(new[] { Ref(Other).Code, Ref(Other).Code }, killed);
        }, world => world with { CanKill = _ => true, Kill = obj => { killed.Add(obj.Code); return true; } });
    }
}
