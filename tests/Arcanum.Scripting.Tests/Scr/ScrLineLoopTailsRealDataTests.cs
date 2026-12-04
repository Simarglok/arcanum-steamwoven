using Arcanum.Data.Content;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Scripting.Tests.Scr.ScrTestPrograms;

namespace Arcanum.Scripting.Tests.Scr;

/// <summary>ARC-SCRIPT-4063 (ledger LLT1–LLT4), opt-in on the installed original (DAT_ROOT = the game folder): the two tails of the per-line failure.
/// No installed line has a loop for as its false action, and the one script the bare host runs into the line budget (Original setting) is tile
/// script 1779, whose own computed goto lands one line before each run-to line; Steamwoven moves that jump (ARC-SCRIPT-4083, ledger LLT5).</summary>
[TestClass]
public sealed class ScrLineLoopTailsRealDataTests
{
    private const int CrashSiteTileScript = 1779, CreatureName = 6629;

    [TestMethod, TestCategory("RealData")]
    public void No_installed_line_has_a_loop_for_as_its_false_action()
    {
        using var stack = Open();
        int scripts = 0, onTrue = 0;
        var onFalse = new List<string>();
        foreach (var key in stack.Keys("scr/").Where(k => k.EndsWith(".scr", StringComparison.Ordinal) && k.Count(c => c == '/') == 1))
        {
            scripts++;
            foreach (var line in Read(stack, key).Lines)
            {
                if (line.OnTrue.Type == ScrCatalogue.Action.LoopFor) onTrue++;
                if (line.OnFalse.Type == ScrCatalogue.Action.LoopFor) onFalse.Add($"{key} line {line.Number} condition {line.Condition.Type}");
            }
        }
        Assert.AreEqual(2399, scripts);
        // The positive control: the same walk finds the installed loops, all of them true actions.
        Assert.AreEqual(520, onTrue);
        Assert.AreEqual(0, onFalse.Count, string.Join("; ", onFalse));
    }

    [TestMethod, TestCategory("RealData")]
    public void Tile_script_1779_reaches_its_run_to_lines_only_in_Steamwoven()
    {
        using var stack = Open();
        var program = Read(stack, stack.Keys("scr/").Single(k => k.StartsWith("scr/01779", StringComparison.Ordinal) && k.EndsWith(".scr", StringComparison.Ordinal)));
        Assert.AreEqual(0u, program.FileFlags & ScrCatalogue.FileFlag.AutoRemoving, "a budget end and a return then leave the slot alike");

        // The bare host's default set (S5) lacks the name condition of line 0, stop attacking of line 1 and random of line 2: local variable 0 stays 0,
        // lines 3 and 4 make it 5 and line 5 jumps to itself in the Original setting. Steamwoven lands on line 6 (ARC-SCRIPT-4083), whose run to S5 lacks.
        var bare = new FakeHost();
        bare.Scripts[CrashSiteTileScript] = ScrScriptLookup.Of(program);
        var missing = new[] { (0, ScrClauseSide.Condition, ScrCatalogue.Condition.IsNamed), (1, ScrClauseSide.OnTrue, ScrCatalogue.Action.StopAttacking), (2, ScrClauseSide.OnTrue, ScrCatalogue.Action.Random) };
        var failed = ScrDispatcher.RunTile(new(new ScrSlot(CrashSiteTileScript, 0, 0), Npc), bare, new() { Rules = ScrRuleProfile.Original });
        Assert.AreEqual((ScrStop.Budget, 5), (failed.Stop, failed.StopLine));
        CollectionAssert.AreEqual(missing, failed.LineFailures.Select(f => (f.Refusal.Line, f.Refusal.Side, f.Refusal.Type)).ToArray());
        var moved = ScrDispatcher.RunTile(new(new ScrSlot(CrashSiteTileScript, 0, 0), Npc), bare);
        Assert.AreEqual((ScrStop.ReturnSkipDefault, 7), (moved.Stop, moved.StopLine));
        CollectionAssert.AreEqual(missing.Append((6, ScrClauseSide.OnTrue, ScrCatalogue.Action.RunTo)).ToArray(), moved.LineFailures.Select(f => (f.Refusal.Line, f.Refusal.Side, f.Refusal.Type)).ToArray());

        // The viewer's use host runs every point with the whole interpreter set, which holds every command of the script; the run below
        // narrows it to the script's own commands, so the test host answers only what they ask. No line fails.
        Assert.IsTrue(ScrAdmission.Admit(program, ScrAdmissionSet.Latest).IsAdmitted);
        var own = new ScrAdmissionSet("test-1779", program.Lines.Select(l => l.Condition.Type).Distinct(),
            program.Lines.SelectMany(l => new[] { l.OnTrue.Type, l.OnFalse.Type }).Distinct(), ScrAdmissionSet.S3.ValueKinds, ScrAdmissionSet.S3.FocusKinds);
        var tiles = new[] { 6, 8, 10 }.ToDictionary(i => i, i => (program.Lines[i].OnTrue.Values[1], program.Lines[i].OnTrue.Values[2]));
        // Original: the draw 0 of random(0, 2) jumps to line 5 itself and the others to returns, so no run-to line is reached. Steamwoven reaches
        // the run-to line of each draw and returns after it (ledger LLT5).
        foreach (var (rules, draw, stop, line, runTo) in new[]
        {
            (ScrRuleProfile.Original, 0, ScrStop.Budget, 5, 0), (ScrRuleProfile.Original, 1, ScrStop.ReturnSkipDefault, 7, 0),
            (ScrRuleProfile.Original, 2, ScrStop.ReturnSkipDefault, 9, 0), (ScrRuleProfile.Steamwoven, 0, ScrStop.ReturnSkipDefault, 7, 6),
            (ScrRuleProfile.Steamwoven, 1, ScrStop.ReturnSkipDefault, 9, 8), (ScrRuleProfile.Steamwoven, 2, ScrStop.ReturnSkipDefault, 11, 10),
        })
        {
            var inner = new FakeHost();
            inner.Scripts[CrashSiteTileScript] = ScrScriptLookup.Of(program);
            var host = new Host(inner, draw);
            var run = ScrDispatcher.RunTile(new(new ScrSlot(CrashSiteTileScript, 0, 0), Npc), host, new() { Admission = own, Rules = rules });
            var label = $"{rules.Name} draw {draw}";
            Assert.AreEqual((stop, (int?)line, ScrOutcome.SkipDefault, 0), (run.Stop, run.StopLine, run.Outcome, run.LineFailures.Count), label);
            Assert.AreEqual((0, 2), host.Bounds, label);
            var expected = new List<ScrObjectStateRequest> { new(ScrObjectStateChange.StopAttacking, Npc) };
            if (runTo != 0) expected.Add(new(ScrObjectStateChange.RunTo, Npc, tiles[runTo].Item1, tiles[runTo].Item2));
            CollectionAssert.AreEqual(expected, run.Effects.ObjectStates.ToArray(), label);
            CollectionAssert.AreEqual(runTo == 0 ? Array.Empty<int>() : new[] { runTo }, run.Trace.Select(step => step.Line).Where(l => l is 6 or 8 or 10).ToArray(), label);
        }
    }

    private static ContentStack Open()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Fail("DAT_ROOT is required for the opt-in SCR line-loop check; this is not a synthetic pass.");
        var discovery = ContentMountPlan.Discover(root);
        Assert.AreEqual(ContentMountStatus.Ready, discovery.Status, discovery.Detail);
        var opened = ContentStack.Open(discovery.Plan!);
        Assert.AreEqual(ContentStackStatus.Ready, opened.Status, opened.Detail);
        return opened.Stack!;
    }

    private static ScrProgram Read(ContentStack stack, string key) => ScrProgram.Read(stack.Read(stack.Resolve(key).Winner!).Bytes!).Program!;

    private sealed class Host(FakeHost inner, int draw) : IScrHost, IScrWorldQueries, IScrObjectQueries
    {
        public (int Low, int High)? Bounds { get; private set; }
        public int Random(int low, int high) { Bounds = (low, high); return draw; }
        public ScrSlot? Slot(ScrObjectRef attachee, int point) => inner.Slot(attachee, point);
        public ScrScriptLookup Script(int number) => inner.Script(number);
        public bool GlobalFlag(int index) => inner.GlobalFlag(index);
        public int StoryState() => inner.StoryState();
        public bool IsMonsterGenerator(ScrObjectRef attachee) => inner.IsMonsterGenerator(attachee);
        public ScrDialogState DialogState(ScrObjectRef attachee) => inner.DialogState(attachee);
        public ScrTrapCheck CheckTrapBeforeUse(ScrObjectRef triggerer, ScrObjectRef attachee) => inner.CheckTrapBeforeUse(triggerer, attachee);
        public bool IsTrapObject(ScrObjectRef attachee) => inner.IsTrapObject(attachee);
        public ScrObjectRef? Player() => inner.Player();
        public ScrObjectRef? Leader(ScrObjectRef critter) => inner.Leader(critter);
        public bool IsJilted(ScrObjectRef critter) => inner.IsJilted(critter);
        public bool IsPc(ScrObjectRef critter) => inner.IsPc(critter);
        public IReadOnlyList<ScrObjectRef> SceneryInVicinity(ScrObjectRef centre) => [];
        public IReadOnlyList<ScrObjectRef> CrittersInVicinity(ScrObjectRef centre) => [];
        public (long X, long Y)? Location(ScrObjectRef obj) => null;
        public int NameOf(ScrObjectRef obj) => CreatureName;
        public bool IsMindControlled(ScrObjectRef obj) => false;
        public int QuestState(ScrObjectRef obj, int quest) => 0;
        public bool HoldsItemNamed(ScrObjectRef obj, int name) => false;
        public int? WieldedItemName(ScrObjectRef obj, int location) => null;
        public bool HasReputation(ScrObjectRef obj, int reputation) => false;
        public int? ObjectType(ScrObjectRef obj) => 16;
    }
}
