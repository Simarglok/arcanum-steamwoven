using System.Buffers.Binary;
using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>ARC-SCRIPT-4090 (ledger NSC1, NSC7, IAR1-IAR3): an object-point run of the use-script host applies its adjust reaction inside the action, over an invented content
/// stack and map (no original data). The reaction is a number the fake AI host keeps; the scripts store what their get reaction lines read into global variables.</summary>
[TestClass]
public sealed class AreaImmediateReactionScriptTests
{
    private const byte Global = 1, Attachee = 1, Number = 3, Player = 21;
    private const int Reads = 820, Order = 821, SetFirst = 822, LaterRefused = 823, Floats = 824, FloatsMore = 825;

    private readonly record struct Clause(int Type, params (byte Kind, int Value)[] Operands);
    private static (byte, int) N(int value) => (Number, value);
    private static (byte, int) G(int index) => (Global, index);
    private static (Clause, Clause, Clause) Do(Clause action) => (new(0), action, new(0));
    private static readonly Clause Run = new(ScrCatalogue.Action.ReturnRunDefault);
    private static Clause Adjust(int delta) => new(ScrCatalogue.Action.AdjustReaction, (Attachee, -1), (Player, 0), N(delta));
    private static Clause Read(int global) => new(ScrCatalogue.Action.GetReaction, (Attachee, -1), (Player, 0), G(global));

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

    // An NPC whose script sits on the dying, heartbeat and examine points.
    private static AreaObjectRecord Npc(int script)
    {
        var slots = new[] { ScrPoint.Examine, ScrPoint.Dying, ScrPoint.Heartbeat }.Select(point => new AreaSparseElement(point, [0, 0, script])).ToArray();
        var fields = new List<AreaFieldValue> { new(31, AreaPresence.Array, AreaValueOrigin.Instance, null, slots, null), new(18, AreaPresence.Value, AreaValueOrigin.Instance, 0u, [], null) };
        var key = new AreaObjectKey(new string('a', 64), 1, AreaSourceKind.Mobile, 1, 1, 100L, new string('b', 64), 100);
        return new(key, 0, 16, 0, "p", "p", "r", "s", AreaScope.Core, null, 11, 20, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [], fields, true, true, true);
    }

    private sealed class Reaction { public int Value = 20; public readonly List<int> Deltas = []; }

    private static AreaScriptWorld World(Reaction reaction, bool aiHost = true) => AreaScriptEmptyWorld.World with { PcCell = () => new Arcanum.Simulation.Movement.CellCoord(12, 21),
        ScriptReaction = aiHost ? (_, value, set) => { reaction.Deltas.Add(value); reaction.Value = set ? value : reaction.Value + value; return "ok"; } : null,
        StandardReaction = _ => reaction.Value };

    private static void With(int script, Action<GameSessionOwner, AreaUseScriptHost, Reaction, string> test, bool aiHost = true)
    {
        var root = Directory.CreateTempSubdirectory("arc-script-4090-");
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
            // The installed shape (2866 through 1961 line 29): adjust, then read, then branch on the read.
            Write("scr/00820reads.scr", Program(Do(Adjust(-5)), Do(Read(5)),
                (new(ScrCatalogue.Condition.LessOrEqual, G(5), N(15)), new(ScrCatalogue.Action.SetGlobalFlag, N(7)), new(0)), Do(Run)));
            Write("scr/00821order.scr", Program(Do(Read(5)), Do(Adjust(-5)), Do(Read(6)), Do(Adjust(-3)), Do(Read(7)), Do(Run)));
            Write("scr/00822set.scr", Program(Do(new(ScrCatalogue.Action.SetReaction, (Attachee, -1), (Player, 0), N(60))), Do(Adjust(-15)), Do(Run)));
            // A queue slide (131) refuses the run whole at this point.
            Write("scr/00823refused.scr", Program(Do(Adjust(-5)), Do(new(ScrCatalogue.Action.SetGlobalFlag, N(8))), Do(new(ScrCatalogue.Action.QueueSlide, N(1))), Do(Run)));
            // ARC-SCRIPT-3208: a float line whose DLG action string changes the reaction, and one whose string does more.
            Write("scr/00824floats.scr", Program(Do(new(ScrCatalogue.Action.FloatLine, N(1), (Attachee, -1))), Do(Run)));
            Write("dlg/00824floats.dlg", System.Text.Encoding.Latin1.GetBytes("{1}{Acted.}{}{}{}{}{re -5}\n"));
            Write("scr/00825more.scr", Program(Do(new(ScrCatalogue.Action.SetGlobalFlag, N(9))), Do(new(ScrCatalogue.Action.FloatLine, N(1), (Attachee, -1))), Do(Run)));
            Write("dlg/00825more.dlg", System.Text.Encoding.Latin1.GetBytes("{1}{Acted.}{}{}{}{}{re -5, gf 5 1}\n"));
            using var content = ScriptContent.Open(ContentMountPlan.Discover(root.FullName, "Syn").Plan!).Content!;
            using var session = ConversationSessionFixture.Create();
            var npc = Npc(script);
            var reaction = new Reaction();
            test(session, new AreaUseScriptHost(session, 1, [npc], [], content, World(reaction, aiHost)), reaction, AreaUseScriptHost.EntityId(npc));
        }
        finally { root.Delete(true); }
    }

    [TestMethod]
    public void A_floated_lines_reaction_change_runs_through_the_ai_host_and_the_line_floats()
    {
        // ARC-SCRIPT-3208 (FL7): the use host runs a float line's reaction string with the floated NPC.
        With(Floats, (session, host, reaction, npc) =>
        {
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, host.RunHeartbeat(Npc(Floats), ScrPoint.Heartbeat, session.Rules.Scripts).Outcome);
            CollectionAssert.AreEqual(new[] { -5 }, reaction.Deltas);
            Assert.AreEqual("Acted.", host.TakeFloats().Single().Text);
        });
    }

    [TestMethod]
    public void A_floated_string_that_does_more_than_a_reaction_change_leaves_the_use_run_unapplied()
    {
        With(FloatsMore, (session, host, reaction, npc) =>
        {
            Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, host.RunHeartbeat(Npc(FloatsMore), ScrPoint.Heartbeat, session.Rules.Scripts).Outcome);
            Assert.AreEqual(0, reaction.Deltas.Count);
            Assert.IsFalse(host.GlobalFlag(5));
            Assert.AreEqual(0, host.TakeFloats().Count);
        });
    }

    [TestMethod]
    public void A_floated_reaction_change_without_an_ai_host_leaves_the_run_unapplied()
    {
        With(Floats, (session, host, reaction, npc) =>
        {
            Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, host.RunHeartbeat(Npc(Floats), ScrPoint.Heartbeat, session.Rules.Scripts).Outcome);
            Assert.AreEqual(0, host.TakeFloats().Count);
        }, aiHost: false);
    }

    [TestMethod]
    public void A_dying_run_reads_the_reaction_its_earlier_line_changed()
    {
        With(Reads, (session, host, reaction, npc) =>
        {
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, host.RunDying(npc, null, session.Rules.Scripts).Outcome);
            Assert.AreEqual(15, session.QueryGlobalVariable(5));
            Assert.IsTrue(host.GlobalFlag(7), "the branch after the read sees the change");
            CollectionAssert.AreEqual(new[] { -5 }, reaction.Deltas, "applied once");
        });
    }

    [TestMethod]
    public void Every_change_lands_between_the_lines_around_it()
    {
        With(Order, (session, host, reaction, npc) =>
        {
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, host.RunDying(npc, null, session.Rules.Scripts).Outcome);
            CollectionAssert.AreEqual(new[] { 20, 15, 12 }, new[] { 5, 6, 7 }.Select(session.QueryGlobalVariable).ToArray());
            CollectionAssert.AreEqual(new[] { -5, -3 }, reaction.Deltas);
        });
    }

    [TestMethod]
    public void A_heartbeat_run_applies_the_change_between_its_lines_too()
    {
        With(Order, (session, host, reaction, npc) =>
        {
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, host.RunHeartbeat(Npc(Order), ScrPoint.Heartbeat, session.Rules.Scripts).Outcome);
            // ARC-SCRIPT-4093 (IAT7): as the dying run's above; the heartbeat kept the change collected before.
            CollectionAssert.AreEqual(new[] { 20, 15, 12 }, new[] { 5, 6, 7 }.Select(session.QueryGlobalVariable).ToArray());
            CollectionAssert.AreEqual(new[] { -5, -3 }, reaction.Deltas);
        });
    }

    [TestMethod]
    public void An_adjust_after_a_collected_set_of_the_same_npc_is_not_applied_ahead_of_it()
    {
        With(SetFirst, (session, host, reaction, npc) =>
        {
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, host.RunDying(npc, null, session.Rules.Scripts).Outcome);
            CollectionAssert.AreEqual(new[] { 60, -15 }, reaction.Deltas);
            Assert.AreEqual(45, reaction.Value);
        });
    }

    [TestMethod]
    public void A_change_applied_at_its_action_stays_when_the_rest_of_the_run_is_refused()
    {
        With(LaterRefused, (session, host, reaction, npc) =>
        {
            Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, host.RunDying(npc, null, session.Rules.Scripts).Outcome);
            CollectionAssert.AreEqual(new[] { -5 }, reaction.Deltas);
            Assert.IsTrue(host.GlobalFlag(8), "the flag line before the refused slide applied at its line (IAD4)");
        });
    }

    [TestMethod]
    public void Without_an_ai_host_the_run_is_left_unapplied_whole()
    {
        With(Reads, (session, host, reaction, npc) =>
        {
            Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, host.RunDying(npc, null, session.Rules.Scripts).Outcome);
            Assert.AreEqual(0, reaction.Deltas.Count);
            Assert.IsFalse(host.GlobalFlag(7));
        }, aiHost: false);
    }

    [TestMethod]
    public void An_examine_probe_applies_nothing()
    {
        With(Reads, (session, host, reaction, _) =>
        {
            Assert.IsNotNull(host.ProbeExamine(Npc(Reads), session.Rules.Scripts));
            Assert.AreEqual(0, reaction.Deltas.Count);
        });
    }
}
