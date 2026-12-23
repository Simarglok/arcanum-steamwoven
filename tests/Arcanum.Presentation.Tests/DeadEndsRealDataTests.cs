using Arcanum.Data.Content;
using Arcanum.Data.Fixes;
using Arcanum.Presentation.Scenario;
using Arcanum.Tests.Shared;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// ARC-SCRIPT-5364 (epic #4341, layer 2, slice 3): opt-in (<c>DAT_ROOT</c> = the game folder) dead-end report over the installed quests and dialog files; every known dead end is pinned with its verdict in
/// docs/workflow/completability-checks.md. Identifiers and counts only.
/// </summary>
[TestClass]
public sealed class DeadEndsRealDataTests
{
    private const string Pins = "tests/Arcanum.Presentation.Tests/DeadEndsRealDataTests.pins.txt";

    [TestMethod, TestCategory("RealData"), TestCategory("WholeInstall")]
    public void Every_dead_end_of_quests_and_dialog_records_is_a_pinned_one()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in check; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var data = DialogStageData.Installed(root, stack);
        var files = DialogWalk.Files(stack, data.Content!, DataFixProfile.Steamwoven);
        var report = DeadEnds.Check(ModuleScripts.Read(stack), files, DialogWalk.Check(files, data, stack: stack).Findings, Issue);
        foreach (var line in report.Rows.Concat(report.PinLines())) Console.WriteLine(line);
        RealDataPins.Verify(Pins,
        [
            "ARC-SCRIPT-5364: the dead ends of the installed 1.0.7.4 module's quests and dialog records; docs/workflow/completability-checks.md says what each line counts and gives each finding's verdict.",
            "Written by DeadEndsRealDataTests with ARC_PINS_WRITE=1; identifiers and counts only.",
        ], report.PinLines());
    }

    // The causes of docs/workflow/completability-checks.md, section "Dialog walk". A response into a record that stops has the cause of the record.
    private static string Issue(CompletabilityFinding finding)
    {
        var words = finding.Detail.Split(' ');
        if (finding.Kind != DialogWalk.ResponseBlocked) return "#5413";
        if (finding.Detail == "TargetUnsupported") return "#5412";
        return words is ["UnsupportedOperation", "at", _, "Action", var place, var code]
            ? (place, code) switch { ("0" or "1", "jo" or "uw") => "#5410", (not "0", "gf" or "lf" or "rp" or "re") => "#5411", _ => "#5413" } : "#5413";
    }
}
