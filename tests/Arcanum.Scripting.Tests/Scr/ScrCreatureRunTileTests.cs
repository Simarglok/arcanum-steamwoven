using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Scripting.Tests.Scr.ScrTestPrograms;
using Clause = Arcanum.Scripting.Tests.Scr.ScrTestPrograms.Clause;

namespace Arcanum.Scripting.Tests.Scr;

/// <summary>ARC-SCRIPT-4083 (ledger LLT4): a tile script whose computed jump lands one line before each of its run-to lines. The program is
/// invented in the shape of the installed one; only the script number is the installed one.</summary>
[TestClass]
public sealed class ScrCreatureRunTileTests
{
    private const byte Triggerer = 0;
    private static readonly ScrAdmissionSet Commands = new("test-run-tile", [ScrCatalogue.Condition.True],
        [ScrCatalogue.Action.DoNothing, ScrCatalogue.Action.Random, ScrCatalogue.Action.Multiply, ScrCatalogue.Action.Add, ScrCatalogue.Action.Goto, ScrCatalogue.Action.RunTo, ScrCatalogue.Action.ReturnSkipDefault],
        ScrAdmissionSet.S3.ValueKinds, ScrAdmissionSet.S3.FocusKinds);

    // Lines 2..5 draw, scale and jump; lines 6, 8 and 10 run the triggerer to a tile named by the line, each followed by a return.
    private static ScrProgram Tile(int scale = 2, int add = 5) => Program(
        Do(C(ScrCatalogue.Action.DoNothing)), Do(C(ScrCatalogue.Action.DoNothing)),
        Do(C(ScrCatalogue.Action.Random, N(0), N(2), (Local, 0))),
        Do(C(ScrCatalogue.Action.Multiply, (Local, 0), (Local, 0), N(scale))),
        Do(C(ScrCatalogue.Action.Add, (Local, 0), (Local, 0), N(add))),
        Do(C(ScrCatalogue.Action.Goto, (Local, 0))),
        Run(6), Do(C(ScrCatalogue.Action.ReturnSkipDefault)),
        Run(8), Do(C(ScrCatalogue.Action.ReturnSkipDefault)),
        Run(10), Do(C(ScrCatalogue.Action.ReturnSkipDefault)));

    private static (Clause, Clause, Clause) Run(int tile) => Do(C(ScrCatalogue.Action.RunTo, (Triggerer, 0), N(tile), N(tile)));

    private static ScrRunResult Walk(ScrRuleProfile rules, int draw, int number = 1779, ScrProgram? program = null)
    {
        var host = new ScrWorldTests.WorldHost(new FakeHost());
        host.Draws.Enqueue(draw);
        host.Inner.Scripts[number] = ScrScriptLookup.Of(program ?? Tile());
        return ScrDispatcher.RunTile(new(new ScrSlot(number, 0, 0), Npc), host, new() { Admission = Commands, Rules = rules });
    }

    private static int[] Tiles(ScrRunResult run) => run.Effects.ObjectStates.Where(s => s.Change == ScrObjectStateChange.RunTo).Select(s => s.Value).ToArray();

    [TestMethod]
    [DataRow(0, 6)]
    [DataRow(1, 8)]
    [DataRow(2, 10)]
    public void Steamwoven_lands_every_draw_on_its_run_to_line(int draw, int line)
    {
        var run = Walk(ScrRuleProfile.Steamwoven, draw);
        CollectionAssert.AreEqual(new[] { line }, Tiles(run));
        Assert.AreEqual((ScrStop.ReturnSkipDefault, (int?)(line + 1)), (run.Stop, run.StopLine));
    }

    [TestMethod]
    [DataRow(0, ScrStop.Budget, 5)]
    [DataRow(1, ScrStop.ReturnSkipDefault, 7)]
    [DataRow(2, ScrStop.ReturnSkipDefault, 9)]
    public void Original_runs_the_jump_as_computed_and_no_creature_runs(int draw, ScrStop stop, int line)
    {
        var run = Walk(ScrRuleProfile.Original, draw);
        Assert.AreEqual(0, Tiles(run).Length);
        Assert.AreEqual((stop, (int?)line), (run.Stop, run.StopLine));
    }

    [TestMethod]
    public void Another_script_number_or_program_shape_runs_as_written()
    {
        Assert.AreEqual(0, Tiles(Walk(ScrRuleProfile.Steamwoven, 1, number: 700)).Length, "another script");
        // Changed data: with + 4 the draw 1 jumps to line 6, the first run-to line, which the switch must not move.
        CollectionAssert.AreEqual(new[] { 6 }, Tiles(Walk(ScrRuleProfile.Steamwoven, 1, program: Tile(add: 4))), "changed data");
        // With × 3 the draw 0 still computes 5, a target the switch moves, but the shape is not the installed one: line 5 jumps to itself.
        var scaled = Walk(ScrRuleProfile.Steamwoven, 0, program: Tile(scale: 3));
        Assert.AreEqual((ScrStop.Budget, (int?)5, 0), (scaled.Stop, scaled.StopLine, Tiles(scaled).Length), "changed shape");
    }
}
