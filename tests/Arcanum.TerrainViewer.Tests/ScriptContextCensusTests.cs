using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>ARC-SCRIPT-3524: the census walker over synthetic scripts (the installed data is read by <see cref="ScriptTriggerCensusTests"/>, opt-in).</summary>
[TestClass]
public sealed class ScriptContextCensusTests
{
    private const int Unknown = 250;
    private static readonly byte Number = (byte)ScrValueKind.Number;

    private sealed record Line(int Condition, int Action, int[] Operands, int Other = 0, ScrValueKind First = ScrValueKind.Number)
    {
        public static Line Computed(int action, ScrValueKind kind, int index) => new(ScrCatalogue.Condition.True, action, [index], First: kind);
        public static Line Do(int action, params int[] operands) => new(ScrCatalogue.Condition.True, action, operands);
    }

    private static ScrProgram Program(params Line[] lines)
    {
        var bytes = new byte[64 + lines.Length * 132];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(52), lines.Length);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(56), lines.Length);
        for (var i = 0; i < lines.Length; i++)
        {
            var at = 64 + i * 132;
            System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(at), lines[i].Condition);
            System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(at + 44), lines[i].Action);
            for (var k = 0; k < lines[i].Operands.Length; k++)
            {
                bytes[at + 44 + 4 + k] = k == 0 ? (byte)lines[i].First : Number;
                System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(at + 44 + 12 + 4 * k), lines[i].Operands[k]);
            }
        }
        return ScrProgram.Read(bytes).Program ?? throw new InvalidOperationException("synthetic script unreadable");
    }

    private static ScriptContextCensus Census(Dictionary<int, ScrProgram> scripts) =>
        new(number => scripts.TryGetValue(number, out var program) ? new(program, false) : new(null, true));

    [TestMethod]
    public void A_call_script_target_runs_under_the_callers_set_and_a_call_in_under_the_deferred_call_set()
    {
        var census = Census(new()
        {
            [1] = Program(Line.Do(ScrCatalogue.Action.CallScript, 2, 1), Line.Do(ScrCatalogue.Action.CallScriptIn, 3, 0, 0, 0, 5), Line.Do(ScrCatalogue.Action.ReturnSkipDefault)),
            [2] = Program(Line.Do(ScrCatalogue.Action.DoNothing), Line.Do(ScrCatalogue.Action.ReturnSkipDefault)),
            [3] = Program(Line.Do(ScrCatalogue.Action.ReturnSkipDefault)),
        });
        census.Attachment(ScrPoint.Heartbeat, 1, null, 1);
        CollectionAssert.AreEquivalent(new[] { new ScriptContext("point 19", 1, 0), new ScriptContext("point 19", 2, 1), new ScriptContext("call", 3, 0) }, census.Walk().ToArray());
    }

    [TestMethod]
    public void A_dialog_action_starts_a_resume_context_on_the_next_line_and_a_call_after_it_is_followed_from_there()
    {
        var census = Census(new()
        {
            [1] = Program(Line.Do(ScrCatalogue.Action.DoNothing), Line.Do(ScrCatalogue.Action.Dialog, 10), Line.Do(ScrCatalogue.Action.CallScript, 2, 0)),
            [2] = Program(Line.Do(ScrCatalogue.Action.ReturnSkipDefault)),
        });
        census.Attachment(ScrPoint.Dialog, 1, null, 1);
        // The dialog action ends the run from line 0, so the call on line 2 is reached only from the resume.
        CollectionAssert.AreEquivalent(new[] { new ScriptContext("point 9", 1, 0), new ScriptContext("point 9", 1, 2), new ScriptContext("point 9", 2, 0) }, census.Walk().ToArray());
    }

    [TestMethod]
    public void A_dialog_action_in_a_host_that_does_not_admit_it_starts_no_resume()
    {
        var census = Census(new() { [1] = Program(Line.Do(ScrCatalogue.Action.Dialog, 10), Line.Do(ScrCatalogue.Action.ReturnSkipDefault)) });
        census.Attachment(SessionScriptPoint.Get, 14, null, 1);
        CollectionAssert.AreEqual(new[] { new ScriptContext("point " + SessionScriptPoint.Get, 1, 0) }, census.Walk().ToArray());
    }

    [TestMethod]
    public void Change_script_names_the_point_it_sits_on_an_item_use_has_its_own_kind_and_absent_and_trap_scripts_are_kept_apart()
    {
        var census = Census(new()
        {
            [1] = Program(Line.Do(ScrCatalogue.Action.ChangeScript, 0, ScrPoint.Dying, 4), Line.Do(ScrCatalogue.Action.CallScript, 99, 0)),
            [4] = Program(Line.Do(ScrCatalogue.Action.ReturnSkipDefault)),
            [5] = Program(Line.Do(ScrCatalogue.Action.ReturnSkipDefault)),
        });
        census.Attachment(ScrPoint.Use, 8, null, 5);
        census.Attachment(ScrPoint.Use, 1, null, 1);
        var contexts = census.Walk();
        CollectionAssert.Contains(contexts.ToArray(), new ScriptContext("item use", 5, 0));
        CollectionAssert.Contains(contexts.ToArray(), new ScriptContext("point 1", 1, 0));
        CollectionAssert.Contains(contexts.ToArray(), new ScriptContext("point 12", 4, 0));
        CollectionAssert.AreEqual(new[] { 99 }, census.Absent.ToArray());
    }

    [TestMethod]
    public void A_computed_goto_reaches_every_line_and_an_unknown_command_is_a_failing_line()
    {
        var program = Program(Line.Do(ScrCatalogue.Action.Goto, 2), Line.Do(Unknown), Line.Do(ScrCatalogue.Action.ReturnSkipDefault));
        CollectionAssert.AreEqual(new[] { 0, 2 }, ScrAdmission.ReachableLines(program, 0).ToArray());
        // ARC-SCRIPT-3527: a target kept in a counter can be any line.
        var computed = Program(Line.Computed(ScrCatalogue.Action.Goto, ScrValueKind.Counter, 0), Line.Do(ScrCatalogue.Action.ReturnSkipDefault), Line.Do(ScrCatalogue.Action.ReturnSkipDefault));
        CollectionAssert.AreEqual(new[] { 0, 1, 2 }, ScrAdmission.ReachableLines(computed, 0).ToArray());
        Assert.AreEqual(0, ScrAdmission.ReachableLines(program, 9).Count);
        var census = Census(new() { [1] = program, [2] = Program(Line.Do(Unknown)) });
        census.Attachment(ScrPoint.Use, 1, null, 1);
        census.Attachment(ScrPoint.Use, 1, null, 2);
        census.Walk();
        Assert.IsNull(census.FailingLine(new("point 1", 1, 0)), "the unknown command is on a line the run never reaches");
        Assert.AreEqual("UnknownAction", census.FailingLine(new("point 1", 2, 0)));
        Assert.AreEqual("unreadable", census.FailingLine(new("point 1", 77, 0)));
    }
}
