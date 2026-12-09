using Arcanum.Simulation.Movement;
using Arcanum.TerrainViewer.Core.Scenario;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>
/// Opt-in ARC-SCRIPT-4149 scenario (<c>DAT_ROOT</c>, the game folder): the Shrouded Hills quest chain of the owner's play check of epic #3523, driven headless through the viewer's hosts over game time on the
/// installed data, compared with the key events the original produces, by ids (dialog script, line, reply and response numbers, cells), never by text. Each step is a defect the play check found: #4142
/// (Virgil's first town-entry line), #4143 (a talk whose script skips default opens no window), #4144 (Doc Roberts walks to the bank after the first talk although the party stands on the only way out).
/// ARC-SCRIPT-4293 (first slice) goes on to the start of the bank robbery: Doc's own house-exit tile scripts (script 1654, run for an NPC that steps on them) send him to the bank front, where the hero's
/// talk starts the robbery (script 1280 lines 16-21: quest 1060 accepted, Doc follows the hero).
/// </summary>
[TestClass]
public sealed class QuestScenarioShroudedHillsRealDataTests
{
    private const int Virgil = 1324, Doc = 1280;
    private static readonly CellCoord TownArea = new(90226, 84176), House = new(90208, 84148), BankFront = new(90240, 84183), OnlyWayOut = new(90214, 84152);
    // "At once": the walk out of the house took about 30 frames (1.5 s) and the whole way to the bank front about 600 frames (30 s) when written; the limits leave room for a slower route, not for a second talk.
    private static readonly CellCoord InTheBank = new(90247, 84175);
    private static readonly CellCoord[] Robbers = [new(90248, 84172), new(90250, 84174), new(90244, 84174)];
    private const int AtOnce = 300, ToTheBank = 900;
    // The robbery talk: the reply that agrees to throw in (the first of the list the turn offers), then the reply that sets off with no action of its own.
    private static readonly int[] RobberyReplies = [153, 154, 155, 266, 268];
    // The replies of Doc's first talk up to the agreement, by response id (the first of the list the turn offers is chosen).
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
        new("#4144 Doc leaves the house at once although the party stands on the only way out", world =>
        {
            world.WaitUntil(() => world.CellOf(world.EntityOf(Doc)) is { } at && Math.Max(Math.Abs(at.X - House.X), Math.Abs(at.Y - House.Y)) > 4, AtOnce);
            world.ProbeBeyond(Doc, House, 4);
        }, [new("at", "1280", "beyond 4 of 90208,84148")]),
        new("#4143 a second talk while he walks: the script skips default, no window opens", world => world.TalkTo(Doc), [new("said", "1280", "1280:193"), new("dialog-none", "1280", "ScriptEnded"), new("!dialog-open", "")]),
        new("Doc reaches the bank front (his house-exit tile script 1654 sends him there)", world =>
        {
            // The script's walk goes within one tile of the front.
            world.WaitUntil(() => world.CellOf(world.EntityOf(Doc)) is { } at && Math.Max(Math.Abs(at.X - BankFront.X), Math.Abs(at.Y - BankFront.Y)) <= 1, ToTheBank);
            world.ProbeNear(Doc, BankFront, 1);
            // The two tiles of his house exit he steps on: the first runs script 1654 (its flag stops it a second time), the second only passes.
        }, [new("tile-script", "1280", "90217,84154 NoTeleport"), new("tile-script", "1280", "90218,84155 NoTeleport"), new("at", "1280", "within 1 of 90240,84183")]),
        new("the hero talks to Doc at the bank front: the robbery talk opens", world => world.TalkTo(Doc), [new("dialog-open", "1280"), new("!said", "1280")]),
        new("the robbery talk (script 1280 lines 16-21): the quest is accepted and Doc follows the hero", world =>
        {
            world.Converse(RobberyReplies);
            world.ProbeQuest(1060);
            world.ProbeLeader(Doc);
        }, [new("reply", "1280", "153"), new("dialog-end", "1280"), new("resumed", "1280", "line 16 Started"), new("dialog-open", "1280"), new("reply", "1280", "266"), new("dialog-end", "1280"),
            new("resumed", "1280", "line 21 ScriptEnded"), new("quest", "1060", "Accepted"), new("leader", "1280", "pc")]),
        new("the robbery fight: the hero passes the bank doors, the robbers come, Virgil fights and their deaths set flag 2108", world =>
        {
            foreach (var cell in Robbers) if (world.EntityAt(cell) is { } robber) world.Name(robber, "robber");
            // Inside the bank the hero steps on the tile of script 1303, which sets flag 2124 (the robbery has begun) before script 1301's timer ends the quest.
            world.WalkTo(InTheBank, 600);
            world.WaitUntil(() => world.Flag(2108), 4000);
            world.ProbeFlag(2108);
        }, [new("tile-script", "pc", "90248,84177 ScriptEnded"), new("danger-hook", "1324", "13 RunDefault"), new("first-hit", "1324", "robber"), new("dying", "robber", "1323 RunDefault"),
            new("dying", "robber", "1323 RunDefault"), new("dying", "robber", "1323 RunDefault"), new("flag", "2108", "set")]),
        new("the fight is over: Virgil follows the hero and can be talked to", world => world.TalkTo(Virgil), [new("dialog-open", "1324")]),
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
