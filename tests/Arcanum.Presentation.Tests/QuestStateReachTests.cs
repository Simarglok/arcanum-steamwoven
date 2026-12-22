using System.Buffers.Binary;
using System.Text;
using Arcanum.Data;
using Arcanum.Data.Scripts;
using Arcanum.Presentation.Scenario;
using Arcanum.Tests.Shared;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>ARC-SCRIPT-5362: the generated quest state check over synthetic scripts and dialog files.</summary>
[TestClass]
public sealed class QuestStateReachTests
{
    private const int Quest = 1500;

    /// <summary>One line: the action when the condition holds and the one when it does not; every operand is a literal number.</summary>
    private sealed record Line(int Condition, (int Type, int[] Operands) Then, (int Type, int[] Operands) Else);

    private static Line Do(int action, params int[] operands) => new(ScrCatalogue.Condition.True, (action, operands), (ScrCatalogue.Action.DoNothing, []));
    private static Line SetQuest(int state) => Do(ScrCatalogue.Action.SetGlobalQuestState, Quest, state);
    private static Line End() => Do(ScrCatalogue.Action.ReturnSkipDefault);

    private static ScrProgram Program(params Line[] lines)
    {
        var bytes = new byte[ScrProgram.HeaderBytes + lines.Length * ScrProgram.LineBytes];
        void Word(int at, int value) => BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(at), value);
        Word(52, lines.Length); Word(56, lines.Length);
        for (var i = 0; i < lines.Length; i++)
        {
            var at = ScrProgram.HeaderBytes + i * ScrProgram.LineBytes;
            Word(at, lines[i].Condition);
            Clause(at + ScrProgram.ClauseBytes, lines[i].Then); Clause(at + 2 * ScrProgram.ClauseBytes, lines[i].Else);
        }
        return ScrProgram.Read(bytes).Program ?? throw new InvalidOperationException("synthetic script unreadable");

        void Clause(int at, (int Type, int[] Operands) clause)
        {
            Word(at, clause.Type);
            for (var k = 0; k < clause.Operands.Length; k++) { bytes[at + 4 + k] = (byte)ScrValueKind.Number; Word(at + 12 + 4 * k, clause.Operands[k]); }
        }
    }

    /// <summary>A dialog file whose NPC line, not a player's reply, holds the response number.</summary>
    private static DlgDocument NpcResponse(int response) =>
        DlgReader.Read(Encoding.ASCII.GetBytes($"{{1}}{{n}}{{}}{{}}{{}}{{{response}}}{{}}\n"), new DlgReaderOptions { Mode = DlgReadMode.Original });

    /// <summary>A dialog file: one NPC line and one reply with the given response and action.</summary>
    private static DlgDocument Dialog(int response, string action) =>
        DlgReader.Read(Encoding.ASCII.GetBytes($"{{1}}{{n}}{{}}{{}}{{}}{{}}{{}}\n{{2}}{{r}}{{}}{{1}}{{}}{{{response}}}{{{action}}}\n"), new DlgReaderOptions { Mode = DlgReadMode.Original });

    private static ModuleScripts Module(Dictionary<int, ScrProgram> scripts, int[] roots, Dictionary<int, DlgDocument>? dialogs = null, int[]? placed = null, int[]? overrides = null) =>
        new(scripts, dialogs ?? [], roots.ToHashSet(), (placed ?? roots).ToHashSet(), (overrides ?? []).ToHashSet(), []);

    private static string Findings(CompletabilityReport report) => string.Join(';', report.Findings.Select(f => $"{f.Subject}={f.Detail}"));

    [TestMethod]
    public void A_state_only_an_unattached_script_sets_is_a_finding_and_fails_the_pins()
    {
        Dictionary<int, ScrProgram> scripts = new() { [10] = Program(SetQuest(2), End()), [11] = Program(SetQuest(4), End()) };
        var good = QuestStateReach.Check(Module(scripts, [10, 11]));
        Assert.AreEqual("", Findings(good));
        var bad = QuestStateReach.Check(Module(scripts, [10]));
        Assert.AreEqual("1500:4=scr 11", Findings(bad));
        CollectionAssert.AreEqual(new[] { "quest 1500: 2 <- scr 10; 4 <- NONE, unreached scr 11" }, bad.Rows.ToArray());
        var differences = RealDataPins.Differences(good.PinLines(), bad.PinLines());
        Assert.IsTrue(differences.Contains("not pinned: quest-state-unreachable 1500:4|scr 11"), string.Join('\n', differences));
        Assert.AreEqual(0, RealDataPins.Differences(bad.PinLines(), bad.PinLines()).Count, "a pinned finding passes");
    }

    [TestMethod]
    public void Calls_gotos_loops_and_both_arms_are_followed_and_dead_lines_are_not()
    {
        var dead = Program(Do(ScrCatalogue.Action.Goto, 2), SetQuest(1), End());
        Assert.AreEqual("1500:1=scr 10", Findings(QuestStateReach.Check(Module(new() { [10] = dead }, [10]))));

        // A call enters the callee at its line: line 0 of script 11 stays unreached.
        Dictionary<int, ScrProgram> calls = new() { [10] = Program(Do(ScrCatalogue.Action.CallScript, 11, 1), End()), [11] = Program(SetQuest(1), SetQuest(2), End()) };
        Assert.AreEqual("1500:1=scr 11", Findings(QuestStateReach.Check(Module(calls, [10]))));

        // The else arm of a real condition counts; the else arm of an always-true line never runs.
        (int, int[]) set = (ScrCatalogue.Action.SetGlobalQuestState, [Quest, 3]);
        var other = (ScrCatalogue.Action.DoNothing, Array.Empty<int>());
        Assert.AreEqual("", Findings(QuestStateReach.Check(Module(new() { [10] = Program(new Line(ScrCatalogue.Condition.GlobalQuestState, other, set)) }, [10]))));
        Assert.AreEqual("1500:3=scr 10", Findings(QuestStateReach.Check(Module(new() { [10] = Program(new Line(ScrCatalogue.Condition.True, other, set)) }, [10]))));

        // A loop over nobody goes on after its end.
        var loop = Program(Do(ScrCatalogue.Action.LoopFor), Do(ScrCatalogue.Action.ReturnSkipDefault), Do(ScrCatalogue.Action.LoopEnd), SetQuest(5));
        Assert.AreEqual("", Findings(QuestStateReach.Check(Module(new() { [10] = loop }, [10]))));
    }

    [TestMethod]
    public void A_dialog_setter_needs_an_entry_on_a_map_and_a_response_resumes_its_script()
    {
        Dictionary<int, ScrProgram> scripts = new() { [10] = Program(Do(ScrCatalogue.Action.Dialog, 1), End(), SetQuest(4), End()) };
        Dictionary<int, DlgDocument> dialogs = new() { [10] = Dialog(-2, "qu 1500 2") };
        Assert.AreEqual("", Findings(QuestStateReach.Check(Module(scripts, [10], dialogs))));
        Assert.AreEqual("1500:4=scr 10", Findings(QuestStateReach.Check(Module(scripts, [10], dialogs), followResumes: false)), "the inventory's reading");
        Assert.AreEqual("1500:4=scr 10", Findings(QuestStateReach.Check(Module(scripts, [10], new() { [10] = NpcResponse(-2) }))), "an NPC line's number is no reply");
        Assert.AreEqual("1500:2=dlg 10", Findings(QuestStateReach.Check(Module(scripts, [10], dialogs, placed: []))), "a root no map holds opens no dialog");
        Assert.AreEqual("1500:4=scr 10", Findings(QuestStateReach.Check(Module(scripts, [], dialogs, overrides: [10]))), "the override point names the file");
    }

    [TestMethod]
    public void A_quest_only_read_and_a_write_without_a_state_are_counted_not_found()
    {
        Dictionary<int, ScrProgram> scripts = new() { [10] = Program(End()) };
        var report = QuestStateReach.Check(Module(scripts, [10], new() { [10] = Dialog(0, "qu 1501, qa 1502 3") }));
        var counts = report.Counts.ToDictionary(c => c.Name, c => c.Value);
        Assert.AreEqual((1, 1, 1, 0), (counts["quests"], counts["quests-never-written"], counts["dialog-writes-without-state"], report.Findings.Count));
    }
}
