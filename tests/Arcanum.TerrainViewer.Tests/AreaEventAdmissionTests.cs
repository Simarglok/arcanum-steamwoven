using System.Buffers.Binary;
using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>ARC-SCRIPT-3892 (ledger TZ40–TZ43): the one set of the use host's NPC and object event points, and what a run under it applies or leaves unapplied.</summary>
[TestClass]
public sealed class AreaEventAdmissionTests
{
    private const byte Attachee = 1, Number = 3;
    private const int SlideScript = 860, DestroyScript = 861, CallerScript = 862, CalleeScript = 863, Flag = 2370;

    private readonly record struct Clause(int Type, params (byte Kind, int Value)[] Operands);
    private static (byte, int) N(int value) => (Number, value);

    private static byte[] Program(params Clause[] lines)
    {
        var bytes = new byte[64 + lines.Length * 132];
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(52), lines.Length);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(56), lines.Length);
        for (var line = 0; line < lines.Length; line++)
        {
            // Every line is unconditional: the zero condition is "true" and the false branch does nothing.
            var slot = bytes.AsSpan(64 + line * 132 + 44, 44);
            BinaryPrimitives.WriteInt32LittleEndian(slot, lines[line].Type);
            for (var i = 0; i < lines[line].Operands.Length; i++) { slot[4 + i] = lines[line].Operands[i].Kind; BinaryPrimitives.WriteInt32LittleEndian(slot[(12 + 4 * i)..], lines[line].Operands[i].Value); }
        }
        return bytes;
    }

    private static void WithContent(Action<ScriptContent> test)
    {
        var root = Directory.CreateTempSubdirectory("arc-script-3892-");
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
            var set = new Clause(ScrCatalogue.Action.SetGlobalFlag, N(Flag));
            var done = new Clause(ScrCatalogue.Action.ReturnRunDefault);
            Write("scr/00860slide.scr", Program(set, new(ScrCatalogue.Action.QueueSlide, N(1)), done));
            Write("scr/00861destroy.scr", Program(set, new(ScrCatalogue.Action.Destroy, (Attachee, -1)), done));
            Write("scr/00862caller.scr", Program(new(ScrCatalogue.Action.CallScript, N(CalleeScript), N(0)), done));
            Write("scr/00863callee.scr", Program(set, done));
            using var content = ScriptContent.Open(ContentMountPlan.Discover(root.FullName, "Syn").Plan!).Content!;
            test(content);
        }
        finally { root.Delete(true); }
    }

    private static AreaUseScriptHost Host(GameSessionOwner session, ScriptContent content, AreaObjectRecord npc) =>
        new(session, 1, [npc], [], content, new AreaScriptWorld(() => new CellCoord(12, 21), _ => false, _ => null, () => null));

    [TestMethod]
    public void The_event_set_is_the_interpreters_set_without_transform_and_get_skill()
    {
        var set = AreaUseScriptHost.EventAdmission;
        var latest = ScrAdmissionSet.Latest;
        CollectionAssert.AreEquivalent(new[] { ScrCatalogue.Action.TransformObject, ScrCatalogue.Action.GetSkill }, latest.Actions.Except(set.Actions).ToArray());
        Assert.IsTrue(set.Actions.IsSubsetOf(latest.Actions));
        Assert.IsTrue(set.Conditions.SetEquals(latest.Conditions) && set.FocusKinds.SetEquals(latest.FocusKinds) && set.ValueKinds.SetEquals(latest.ValueKinds));
        Assert.AreEqual(latest.CounterIndexWraps, set.CounterIndexWraps);
    }

    [TestMethod]
    public void An_event_run_that_queues_a_slide_is_left_unapplied_with_the_reason() => WithContent(content =>
    {
        using var session = ConversationSessionFixture.Create();
        var npc = AreaHeartbeatScriptTests.Row(1, 16, SlideScript);
        var host = Host(session, content, npc);
        var ran = host.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
        Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, ran.Outcome, ran.Detail);
        StringAssert.Contains(ran.Detail, "queue slide");
        Assert.IsFalse(host.GlobalFlag(Flag), "nothing of the run applied");
    });

    [TestMethod]
    public void A_heartbeat_that_destroys_its_own_npc_and_one_that_calls_a_script_apply() => WithContent(content =>
    {
        using (var session = ConversationSessionFixture.Create())
        {
            var npc = AreaHeartbeatScriptTests.Row(1, 16, DestroyScript);
            var host = Host(session, content, npc);
            var ran = host.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.IsTrue(host.GlobalFlag(Flag));
            Assert.IsTrue(AreaUseScriptHost.Destroyed(session, 1, AreaUseScriptHost.EntityId(npc)));
        }
        using (var session = ConversationSessionFixture.Create())
        {
            var npc = AreaHeartbeatScriptTests.Row(1, 16, CallerScript);
            var host = Host(session, content, npc);
            var ran = host.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.IsTrue(host.GlobalFlag(Flag), "the called script ran");
        }
    });
}
