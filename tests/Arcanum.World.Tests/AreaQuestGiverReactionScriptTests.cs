using System.Buffers.Binary;
using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>ARC-SCRIPT-5099 (ledger SQ17 step 3, IV18): a script run's set PC quest state reaches the quest giver (the run's attachee) as the dialog's QU does, over an invented content
/// stack and map (no original data). The reaction is a number the fake AI host keeps.</summary>
[TestClass]
public sealed class AreaQuestGiverReactionScriptTests
{
    private const byte Global = 1, Attachee = 1, Number = 3, Player = 21;
    private const int Accept = 830, Complete = 831, Both = 832;

    private readonly record struct Clause(int Type, params (byte Kind, int Value)[] Operands);
    private static (byte, int) N(int value) => (Number, value);
    private static (byte, int) G(int index) => (Global, index);
    private static (Clause, Clause, Clause) Do(Clause action) => (new(0), action, new(0));
    private static readonly Clause Run = new(ScrCatalogue.Action.ReturnRunDefault);
    private static Clause Adjust(int delta) => new(ScrCatalogue.Action.AdjustReaction, (Attachee, -1), (Player, 0), N(delta));
    private static Clause Quest(int quest, int state) => new(ScrCatalogue.Action.SetPcQuestState, (Player, 0), N(quest), N(state));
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

    private static AreaScriptWorld World(Reaction reaction, bool aiHost = true) => new(() => new Arcanum.Simulation.Movement.CellCoord(12, 21), _ => false, _ => null, () => null,
        ScriptReaction: aiHost ? (_, value, set) => { reaction.Deltas.Add(value); reaction.Value = set ? value : reaction.Value + value; return "ok"; } : null,
        StandardReaction: _ => reaction.Value);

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
            Write("scr/00830accept.scr", Program(Do(Quest(1005, 2)), Do(Run)));
            Write("scr/00831complete.scr", Program(Do(Quest(1005, 4)), Do(Run)));
            Write("scr/00832both.scr", Program(Do(Quest(1006, 2)), Do(Quest(1006, 4)), Do(Run)));
            using var content = ScriptContent.Open(ContentMountPlan.Discover(root.FullName, "Syn").Plan!).Content!;
            using var session = ConversationSessionFixture.Create();
            var npc = Npc(script);
            var reaction = new Reaction();
            test(session, new AreaUseScriptHost(session, 1, [npc], [], content, World(reaction, aiHost)), reaction, AreaUseScriptHost.EntityId(npc));
        }
        finally { root.Delete(true); }
    }

    [TestMethod]
    public void An_accepted_quest_lifts_the_attachees_reaction_to_41_once()
    {
        With(Accept, (session, host, reaction, npc) =>
        {
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, host.RunHeartbeat(Npc(Accept), ScrPoint.Heartbeat, session.Rules.Scripts).Outcome);
            Assert.AreEqual(SessionQuestState.Accepted, session.QueryQuest(1005)!.Value.Effective);
            CollectionAssert.AreEqual(new[] { 41 }, reaction.Deltas);
            Assert.AreEqual(41, reaction.Value);
            // The quest is not above its state now: nothing reaches the setter.
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, host.RunHeartbeat(Npc(Accept), ScrPoint.Heartbeat, session.Rules.Scripts).Outcome);
            CollectionAssert.AreEqual(new[] { 41 }, reaction.Deltas);
        });
    }

    [TestMethod]
    public void An_accepted_quest_leaves_a_reaction_already_41_or_more()
    {
        With(Accept, (session, host, reaction, npc) =>
        {
            reaction.Value = 50;
            host.RunHeartbeat(Npc(Accept), ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(SessionQuestState.Accepted, session.QueryQuest(1005)!.Value.Effective);
            Assert.AreEqual(0, reaction.Deltas.Count);
        });
    }

    [TestMethod]
    public void A_completed_quest_adds_10_to_the_attachees_reaction()
    {
        With(Complete, (session, host, reaction, npc) =>
        {
            host.RunHeartbeat(Npc(Complete), ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(SessionQuestState.Completed, session.QueryQuest(1005)!.Value.Effective);
            CollectionAssert.AreEqual(new[] { 10 }, reaction.Deltas);
            Assert.AreEqual(30, reaction.Value);
        });
    }

    [TestMethod]
    public void Accept_then_complete_in_one_run_changes_the_reaction_at_each_step()
    {
        With(Both, (session, host, reaction, npc) =>
        {
            host.RunHeartbeat(Npc(Both), ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(SessionQuestState.Completed, session.QueryQuest(1006)!.Value.Effective);
            CollectionAssert.AreEqual(new[] { 41, 10 }, reaction.Deltas);
            Assert.AreEqual(51, reaction.Value);
        });
    }

    [TestMethod]
    public void Without_an_ai_host_the_quest_still_changes_and_no_reaction_is_written()
    {
        With(Complete, (session, host, reaction, npc) =>
        {
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, host.RunHeartbeat(Npc(Complete), ScrPoint.Heartbeat, session.Rules.Scripts).Outcome);
            Assert.AreEqual(SessionQuestState.Completed, session.QueryQuest(1005)!.Value.Effective);
            Assert.AreEqual(0, reaction.Deltas.Count);
        }, aiHost: false);
    }

    /// <summary>ARC-SCRIPT-5099 reach (ledger SQ17, IV18): the installed scripts that set a PC quest to Accepted or Completed by literal state, so the giver step has installed cases; the pin file holds the counts.</summary>
    [TestMethod, TestCategory("RealData")]
    public void The_installed_scripts_that_accept_or_complete_a_quest_are_admitted_by_the_hosts_sets()
    {
        using var content = ScriptAdmissionPins.OpenInstalled();
        var sets = new (string Name, ScrAdmissionSet Set)[] { ("use host", AreaUseScriptHost.Admission), ("dialog talk host", AreaScriptHost.TalkAdmission) };
        static bool Sets(Arcanum.Data.Scripts.ScrClause c) => c.Type == ScrCatalogue.Action.SetPcQuestState && c.Kind(2) == (byte)ScrValueKind.Number && c.Value(2) is 2 or 4;
        var counts = ScriptAdmissionPins.Verify("tests/Arcanum.World.Tests/AreaQuestGiverReactionScriptTests.pins.txt", "a set PC quest state to Accepted or Completed by a literal state", content,
            program => program.Lines.Any(l => Sets(l.OnTrue) || Sets(l.OnFalse)), sets);
        Assert.IsTrue(counts["use host"] > 0, "the giver step has installed scripts to serve");
    }
}
