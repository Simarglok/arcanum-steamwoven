using Arcanum.Data.Content;
using Arcanum.Presentation.Scenario;
using Arcanum.Tests.Shared;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// ARC-SCRIPT-5362 (epic #4341, layer 2, slice 1): opt-in (<c>DAT_ROOT</c> = the game folder) check that every quest state the installed scripts and dialog files write has a setter a root can
/// reach; the known data facts are pinned (docs/workflow/completability-checks.md). Identifiers and counts only.
/// </summary>
[TestClass]
public sealed class QuestStateReachRealDataTests
{
    private const string Pins = "tests/Arcanum.Presentation.Tests/QuestStateReachRealDataTests.pins.txt";

    [TestMethod, TestCategory("RealData"), TestCategory("WholeInstall")]
    public void Every_written_quest_state_has_a_reachable_setter_but_the_pinned_ones()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in check; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var module = ModuleScripts.Read(stack);

        var report = QuestStateReach.Check(module);
        foreach (var line in module.Unread.Select(u => "unread: " + u).Concat(report.Rows).Concat(report.PinLines())) Console.WriteLine(line);
        // The inventory's own reading (docs/research/quest-dialog-scene-inventory.md): the maps without rules/map.patch, and no script line that only a dialog response of -N resumes at.
        var inventory = QuestStateReach.Check(ModuleScripts.Read(stack, mapPatch: false), followResumes: false).Counts.ToDictionary(c => c.Name, c => c.Value);
        foreach (var (name, value) in new[] { ("scripts", 2399), ("roots", 1809), ("quests", 156), ("quests-never-written", 1), ("dialog-writes-without-state", 2), ("quests-set-by-script", 117), ("script-writes", 161),
                     ("states-named-by-script", 150), ("states-named-by-dialog", 457) })
            Assert.AreEqual(value, inventory[name], $"{name} of the inventory");
        RealDataPins.Verify(Pins,
        [
            "ARC-SCRIPT-5362: quest state reachability on the installed 1.0.7.4 module; docs/workflow/completability-checks.md says what each line counts and why each finding is a data fact.",
            "Written by QuestStateReachRealDataTests with ARC_PINS_WRITE=1; identifiers and counts only.",
        ], report.PinLines());
    }
}
