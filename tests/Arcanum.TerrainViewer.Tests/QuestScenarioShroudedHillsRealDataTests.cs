using Arcanum.Simulation.Movement;
using Arcanum.TerrainViewer.Core.Scenario;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>
/// Opt-in ARC-SCRIPT-4149 scenario (<c>DAT_ROOT</c>, the game folder): the Shrouded Hills quest chain of the owner's play check of epic #3523, driven headless through the viewer's hosts over game time on the
/// installed data, compared with the key events the original produces, by ids (dialog script, line, reply and response numbers, cells), never by text. Each step is a defect the play check found: #4142
/// (Virgil's first town-entry line), #4143 (a talk whose script skips default opens no window), #4144 (Doc Roberts walks to the bank after the first talk although the party stands on the only way out).
/// </summary>
[TestClass]
public sealed class QuestScenarioShroudedHillsRealDataTests
{
    private const int Virgil = 1324, Doc = 1280;
    private static readonly CellCoord TownArea = new(90226, 84176), Bank = new(90218, 84155), OnlyWayOut = new(90214, 84152);
    // The replies of Doc's first talk up to the agreement, by response id (the first one a turn offers is chosen).
    // "At once": the walk took about 90 frames (4.5 s) when written; the limit leaves room for a slower route, not for a second talk.
    private const int AtOnce = 300;
    private static readonly int[] DocReplies = [2, 53, 55, 58, 64, 385, 361, 79, 91, 98, 100, 113, 115, 118, 120];

    internal static QuestStep[] Steps() =>
    [
        new("#4142 entering the town: Virgil's new-sector script runs and he says his first-visit line", world =>
        {
            world.AddCompanion(Virgil);
            world.StartAi();
            world.Arrive();
            world.WaitUntil(() => world.Log.Of("said").Any(e => e.Subject == "1324"), 600);
        }, [new("new-sector", "1324", "script 1568 NoTeleport"), new("said", "1324", "1324:380")]),
        new("the hero walks to Doc Roberts and talks: the dialog opens", world => world.TalkTo(Doc), [new("dialog-open", "1280")]),
        new("#4144 the first talk to the agreement; the hero stands on the only way out of the house", world =>
            world.Converse(DocReplies, beforeReply: pick => { if (pick == 113) world.Place(OnlyWayOut); }),
            [new("reply", "1280", "2"), new("reply", "1280", "53"), new("reply", "1280", "58"), new("reply", "1280", "64"), new("reply", "1280", "79"), new("reply", "1280", "91"),
             new("reply", "1280", "98"), new("dialog-end", "1280"), new("resumed", "1280", "line 32 Started"), new("dialog-open", "1280"), new("reply", "1280", "113"),
             new("dialog-end", "1280"), new("resumed", "1280", "line 30 ScriptEnded")]),
        new("#4144 Doc walks to the bank post at once", world =>
        {
            // The script's walk goes near the tile (range 3).
            world.WaitUntil(() => world.CellOf(world.EntityOf(Doc)) is { } at && Math.Max(Math.Abs(at.X - Bank.X), Math.Abs(at.Y - Bank.Y)) <= 3, AtOnce);
            world.ProbeNear(Doc, Bank, 3);
        }, [new("at", "1280", "within 3 of 90218,84155")]),
        new("#4143 a second talk: the script skips default, no window opens", world => world.TalkTo(Doc), [new("said", "1280", "1280:193"), new("dialog-none", "1280", "ScriptEnded"), new("!dialog-open", "")]),
    ];

    [TestMethod, TestCategory("RealData")]
    public void The_Shrouded_Hills_chain_runs_as_the_original_does()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, "Arcanum1-024-fixed", TownArea);
        var results = QuestRunner.Run(world, Steps());
        Console.WriteLine("ARC-SCRIPT-4149 scenario\n" + QuestRunner.Report(results) + "\nlog:\n" + world.Log);
        var failed = results.Where(r => r.Failed).ToArray();
        Assert.AreEqual(0, failed.Length, "scenario steps failed:\n" + QuestRunner.Report(failed));
    }
}
