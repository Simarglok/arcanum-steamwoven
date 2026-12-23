using System.Buffers.Binary;
using System.Text;
using Arcanum.Data;
using Arcanum.Data.Scripts;
using Arcanum.Presentation.Scenario;
using Arcanum.Tests.Shared;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>ARC-SCRIPT-5364: the dead-end report over synthetic scripts and dialog files (docs/workflow/completability-checks.md).</summary>
[TestClass]
public sealed class DeadEndsTests
{
    private const int Quest = 1500;

    /// <summary>A script: each line is a condition and an action with literal operands (the pc operand is a literal too), and the last line returns.</summary>
    private static ScrProgram Script(params (int Condition, int[] Tested, int Action, int[] Operands)[] lines)
    {
        (int Condition, int[] Tested, int Action, int[] Operands)[] all = [.. lines, (ScrCatalogue.Condition.True, [], ScrCatalogue.Action.ReturnSkipDefault, [])];
        var bytes = new byte[ScrProgram.HeaderBytes + all.Length * ScrProgram.LineBytes];
        void Word(int at, int value) => BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(at), value);
        void Clause(int at, int type, int[] operands)
        {
            Word(at, type);
            for (var k = 0; k < operands.Length; k++) { bytes[at + 4 + k] = (byte)ScrValueKind.Number; Word(at + 12 + 4 * k, operands[k]); }
        }
        Word(52, all.Length); Word(56, all.Length);
        for (var i = 0; i < all.Length; i++)
        {
            var at = ScrProgram.HeaderBytes + i * ScrProgram.LineBytes;
            Clause(at, all[i].Condition, all[i].Tested); Clause(at + ScrProgram.ClauseBytes, all[i].Action, all[i].Operands); Clause(at + 2 * ScrProgram.ClauseBytes, ScrCatalogue.Action.DoNothing, []);
        }
        return ScrProgram.Read(bytes).Program ?? throw new InvalidOperationException("synthetic script unreadable");
    }

    private static (int, int[], int, int[]) Sets(int state) => (ScrCatalogue.Condition.True, [], ScrCatalogue.Action.SetPcQuestState, [0, Quest, state]);
    private static (int, int[], int, int[]) SetsShared(int state) => (ScrCatalogue.Condition.True, [], ScrCatalogue.Action.SetGlobalQuestState, [Quest, state]);
    private static (int, int[], int, int[]) Reads(int state) => (ScrCatalogue.Condition.PcQuestState, [0, Quest, state], ScrCatalogue.Action.DoNothing, []);
    private static (int, int[], int, int[]) ReadsShared(int state) => (ScrCatalogue.Condition.GlobalQuestState, [Quest, state], ScrCatalogue.Action.DoNothing, []);

    private static DlgDocument Read(string text) => DlgReader.Read(Encoding.ASCII.GetBytes(text), new DlgReaderOptions { Mode = DlgReadMode.Original });
    private static string Npc(int id) => $"{{{id}}}{{n}}{{n}}{{}}{{}}{{}}{{}}";
    private static string Pc(int id, int response, string iq = "1", string condition = "", string action = "", string gender = "", string text = "r") => $"{{{id}}}{{{text}}}{{{gender}}}{{{iq}}}{{{condition}}}{{{response}}}{{{action}}}";

    private static CompletabilityReport Quests(Dictionary<int, ScrProgram> scripts, int[] roots, string? dialog = null) =>
        DeadEnds.Check(new(scripts, dialog is null ? new Dictionary<int, DlgDocument>() : new() { [10] = Read(dialog) }, roots.ToHashSet(), roots.ToHashSet(), new HashSet<int>(), []), [], [], _ => "");

    private static CompletabilityReport Dialog(string text, params CompletabilityFinding[] walk) =>
        DeadEnds.Check(new(new Dictionary<int, ScrProgram>(), new Dictionary<int, DlgDocument>(), new HashSet<int>(), new HashSet<int>(), new HashSet<int>(), []), [new("7", 7, Read(text))], walk, _ => "#1");

    private static string Found(CompletabilityReport report) => string.Join("; ", report.Findings.Select(f => $"{f.Kind} {f.Subject}={f.Detail}"));

    [TestMethod]
    public void A_quest_that_is_tested_and_never_written_is_a_dead_end()
    {
        Assert.AreEqual("quest-only-read 1500=scr 10", Found(Quests(new() { [10] = Script(Reads(2)) }, [10])));
        Assert.AreEqual("quest-only-read 1500=dlg 10", Found(Quests(new() { [10] = Script() }, [10], Npc(1) + Pc(2, 0, condition: "qa1500 2"))));
        Assert.AreEqual("", Found(Quests(new() { [10] = Script(Reads(2), Sets(2)) }, [10])));
    }

    [TestMethod]
    public void A_state_a_reachable_test_asks_for_and_no_reachable_setter_gives_is_a_dead_end_and_fails_the_pins()
    {
        Dictionary<int, ScrProgram> scripts = new() { [10] = Script(Reads(0), Reads(3), Sets(2)), [11] = Script(Sets(3)) };
        var good = Quests(scripts, [10, 11]);
        Assert.AreEqual("", Found(good));
        var bad = Quests(scripts, [10]);
        Assert.AreEqual("quest-state-never-written 1500:3=scr 10", Found(bad), "the setter is attached to nothing");
        CollectionAssert.Contains(RealDataPins.Differences(good.PinLines(), bad.PinLines()).ToArray(), "not pinned: quest-state-never-written 1500:3|scr 10");
        Assert.AreEqual("", Found(Quests(new() { [10] = Script(Sets(2)), [11] = Script(Reads(3)) }, [10])), "a test nothing runs asks for nothing");
    }

    [TestMethod]
    public void A_dialog_test_reads_at_least_and_at_most_and_a_missing_state_as_unknown()
    {
        string Test(string condition) => Found(Quests(new() { [10] = Script(Sets(2)) }, [10], Npc(1) + Pc(2, 0, condition: condition)));
        Assert.AreEqual("", Test("qa1500 1, qa1500 2, qb1500 1, qu1500"));
        Assert.AreEqual("quest-state-never-written 1500:3+=dlg 10", Test("qa1500 3"));
        Assert.AreEqual("quest-state-never-written 1500:1=dlg 10", Test("qu1500 1"));
        Assert.AreEqual("quest-state-never-written 1500:-1=dlg 10", Test("qb1500 -1"), "nothing is below unknown");
    }

    [TestMethod]
    public void The_game_wide_state_and_the_states_the_game_gives_itself_are_known()
    {
        Assert.AreEqual("", Found(Quests(new() { [10] = Script(Sets(4), ReadsShared(2), ReadsShared(4)) }, [10])), "the shared state starts accepted and follows the hero's completion");
        Assert.AreEqual("quest-state-never-written 1500:6 game-wide=scr 10", Found(Quests(new() { [10] = Script(Sets(4), ReadsShared(6)) }, [10])));
        Assert.AreEqual("quest-state-never-written 1500:5=scr 10", Found(Quests(new() { [10] = Script(Sets(4), Reads(5)) }, [10])));
        Assert.AreEqual("", Found(Quests(new() { [10] = Script(SetsShared(4), Sets(4), Reads(5)) }, [10])), "completed by another");
        Assert.AreEqual("", Found(Quests(new() { [10] = Script(SetsShared(6), Sets(4), Reads(6)) }, [10])), "botched for everyone");
    }

    [TestMethod]
    public void Records_that_only_lead_to_each_other_have_no_way_out()
    {
        var report = Dialog(Npc(1) + Pc(2, 10) + Npc(10) + Pc(11, 1) + Npc(20) + Pc(21, 1) + Pc(22, 0));
        Assert.AreEqual("dialog-no-way-out 7:1=all; 2 to 10; dialog-no-way-out 7:10=all; 11 to 1", Found(report));
        Assert.AreEqual(3, report.Counts.Single(c => c.Name == "dialog-records").Value);
        Assert.AreEqual("dialog-no-way-out 7:1=all; 2 to 99", Found(Dialog(Npc(1) + Pc(2, 99))), "a record that is not there");
    }

    [TestMethod]
    public void Intelligence_gender_and_the_five_places_decide_which_hero_can_leave()
    {
        Assert.AreEqual("dialog-no-way-out 7:1=IQ 5-20; 2 to 1, 3 to ", Found(Dialog(Npc(1) + Pc(2, 1) + Pc(3, 0, iq: "-4"))));
        Assert.AreEqual("dialog-no-way-out 7:1=female all; 2 to 1, 3 to ", Found(Dialog(Npc(1) + Pc(2, 1) + Pc(3, 0, gender: "1"))));
        var five = Npc(1) + string.Concat(Enumerable.Range(2, 5).Select(id => Pc(id, 1)));
        Assert.AreEqual(1, Dialog(five + Pc(7, 0)).Findings.Count, "the sixth reply is never shown");
        Assert.AreEqual("", Found(Dialog(Npc(1) + Pc(2, 1, condition: "gf2 1") + Pc(3, 1, condition: "gf1 1"))), "with no reply to offer the talk ends by the game's farewell");
        var conditional = Npc(1) + string.Concat(Enumerable.Range(2, 5).Select(id => Pc(id, 1, condition: "gf1 1")));
        Assert.AreEqual(1, Dialog(conditional + Pc(7, 1)).Findings.Count, "the sixth reply stands when the five conditions fail, so there is no farewell");
        Assert.AreEqual("", Found(Dialog(conditional + Pc(7, 0))));
        Assert.AreEqual(1, Dialog(Npc(1) + Pc(2, 1) + Pc(3, 0, text: "u: 12")).Findings.Count, "the repair service is never offered");
    }

    [TestMethod]
    public void Operations_windows_script_lines_and_players_records_lead_where_the_game_goes()
    {
        foreach (var way in new[] { Pc(3, 1, action: "gf1 1, fl 9"), Pc(3, 1, action: "co"), Pc(3, 1, action: "jo 1 99"), Pc(3, 1, action: "uw 300"), Pc(3, 1, text: "b:"), Pc(3, -2), Pc(3, 1, action: "jo 0 20") + Npc(20) + Pc(21, 0) })
            Assert.AreEqual("", Found(Dialog(Npc(1) + Pc(2, 1) + way)), way);
        Assert.AreEqual(2, Dialog(Npc(1) + Pc(3, 0, action: "jo 0 20") + Npc(20) + Pc(21, 1)).Findings.Count, "a join goes to its node, not to the response");
        Assert.AreEqual(1, Dialog(Npc(1) + Pc(2, 0, action: "et 1 1")).Findings.Count, "a teacher who agrees goes on at the node");
        Assert.AreEqual("", Found(Dialog(Npc(1) + Pc(2, 1, action: "jo 0 1, fl 9"))), "the last transfer counts");
        Assert.AreEqual("", Found(Dialog(Npc(1) + Pc(2, 21) + Npc(20) + Pc(21, 1))), "a player's record is said as a line and nothing is left to offer");
    }

    [TestMethod]
    public void An_exit_on_a_condition_is_counted_and_is_no_finding()
    {
        int Count(string text)
        {
            var report = Dialog(text);
            Assert.AreEqual("", Found(report));
            return report.Counts.Single(c => c.Name == "dialog-records-exit-only-on-condition").Value;
        }
        Assert.AreEqual(1, Count(Npc(1) + Pc(2, 1) + Pc(3, 0, condition: "gf1 1")));
        Assert.AreEqual(0, Count(Npc(1) + Pc(2, 1) + Pc(3, 0)));
    }

    [TestMethod]
    public void A_record_only_blocked_replies_lead_out_of_is_a_defect_with_its_issue()
    {
        var text = Npc(1) + Pc(2, 10) + Npc(10) + Pc(11, 0);
        Assert.AreEqual("", Found(Dialog(text)));
        Assert.AreEqual("dialog-no-way-out-steamwoven 7:1=all; #1 blocks 11; dialog-no-way-out-steamwoven 7:10=all; #1 blocks 11",
            Found(Dialog(text, new CompletabilityFinding(DialogWalk.ResponseBlocked, "7:11", "UnsupportedOperation"))));
        Assert.AreEqual("", Found(Dialog(text, new CompletabilityFinding("response-stops", "7:11", "x"))), "a talk that stops is over");
    }
}
