using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.TerrainViewer.Core.Scenario;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>
/// Opt-in ARC-SCRIPT-4294 scenario (<c>DAT_ROOT</c>, the game folder): the NPC of the shown Shrouded Hills map whose heartbeat is script 2749 destroys itself by that heartbeat (its line 1 is a destroy), the case
/// of the owner's play check of 2026-12-05 (#4146: a destroyed NPC kept running its heartbeat, 746 asks in one session). After the destroy no heartbeat of it runs again, neither in the same run nor after the real
/// save and load of the session. Driven headless through the viewer's hosts like the other scenarios: the AI host's tick runs the heartbeat. Ids only; no game text is read or printed.
/// </summary>
[TestClass]
public sealed class QuestScenarioHalflingRealDataTests
{
    private const int Heartbeat = 2749, Dialog = 1278, Quest = 1059;
    // The replies that lead to the quest offer and take it (the first of the list the turn offers is chosen), then the exit.
    private static readonly int[] Accept = [2, 31, 48, 52, 58, 61, 73, 86, 91];
    private static readonly CellCoord BesideHim = new(90239, 84189);
    private static readonly CellCoord TownArea = new(90226, 84176);

    [TestMethod, TestCategory("RealData")]
    public void A_heartbeat_that_destroys_its_npc_runs_no_more_also_after_a_save_and_load()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var world = QuestWorld.Open(root, "Arcanum1-024-fixed", TownArea);
        QuestWorld? loaded = null;
        try
        {
            world.WatchHeartbeat(Heartbeat);
            var before = QuestRunner.Run(world,
            [
                new("the hero walks to the halfling, talks to him and accepts his quest 1059", w =>
                {
                    w.StartAi();
                    w.WalkTo(BesideHim, 1500);
                    w.TalkTo(Dialog);
                    w.Converse(Accept);
                    w.ProbeQuest(Quest);
                    w.ProbeDestroyed(Heartbeat);
                }, [new("dialog-open", "1278"), .. Accept.Select(id => new QuestEvent("reply", "1278", id.ToString())), new("dialog-end", "1278"), new("quest", "1059", "Accepted"), new("destroyed", "2749", "no")]),
                new("#4146 the quest is botched, his own heartbeat destroys him, once, and its AI tick goes with it", w =>
                {
                    w.SetQuest(Quest, SessionQuestState.Botched);
                    w.WaitUntil(() => w.IsDestroyed(Heartbeat));
                    w.Wait(1);
                    w.ProbeDestroyed(Heartbeat);
                    w.ProbeAiTick(Heartbeat);
                }, [new("quest-set", "1059", "Botched"), new("heartbeat-run", "2749"), new("destroyed", "2749", "yes"), new("ai-tick", "2749", "none")]),
                new("#4146 no heartbeat of the destroyed NPC runs again over the next minutes", w =>
                {
                    w.Wait(1200);
                    w.ProbeDestroyed(Heartbeat);
                    w.ProbeAiTick(Heartbeat);
                }, [new("!heartbeat-run", "2749"), new("destroyed", "2749", "yes"), new("ai-tick", "2749", "none")]),
            ]);
            loaded = world.SaveAndLoad();
            var after = QuestRunner.Run(loaded,
            [
                new("#4146 after a save and a load the destroyed NPC is still destroyed and no heartbeat of it runs", w =>
                {
                    w.ProbeDestroyed(Heartbeat);
                    w.StartAi();
                    w.Wait(1200);
                    w.ProbeDestroyed(Heartbeat);
                }, [new("destroyed", "2749", "yes"), new("!heartbeat-run", "2749"), new("destroyed", "2749", "yes")]),
            ]);
            Console.WriteLine("ARC-SCRIPT-4294 halfling scenario\n" + QuestRunner.Report(before.Concat(after)) + "\nheartbeat runs: " + world.Log.Of("heartbeat-run").Count + " before the load, " + loaded.Log.Of("heartbeat-run").Count + " after it\nlog:\n" + string.Join("\n", world.Log.Events.Where(e => e.Event.Kind != "heartbeat-run" && e.Event.Kind != "tile-script").Select(e => $"  [{e.Frame}] {e.Event}")));
            var failed = before.Concat(after).Where(r => r.Failed).ToArray();
            Assert.AreEqual(0, failed.Length, "scenario steps failed:\n" + QuestRunner.Report(failed));
        }
        finally { loaded?.Dispose(); world.Dispose(); }
    }

    private const int FirstHeartbeat = 1330, SecondHeartbeat = 1338;
    // The replies of the greeting the NPC's first heartbeat (script 1330) asks for once the hero comes near (the first of the list the turn offers is chosen).
    private static readonly int[] Greeting = [2, 14, 18, 39];
    private const int DocDialog = 1280;
    private static readonly CellCoord AwayFromHim = new(90238, 84176);

    /// <summary>
    /// ARC-SCRIPT-4312 (the second script of #4146): the placed NPC of the same window whose first heartbeat is script 1330 (dialog 1329, the greeting on the way to Doc Roberts) changes its own heartbeat to script 1338 once it
    /// has asked for that talk; 1338 destroys the NPC when the hero is far (its lines read the scroll distance, then line 6 is the destroy). The owner's play check of 2026-12-05 met it with the hero at 90238,84176. The hero
    /// reaches it as the game does: the click on Doc walks past it, the heartbeat asks for the talk, the hero then walks to the bank side of the town. No set-up. After the destroy no heartbeat of it runs again, in the same run and
    /// after the real save and load.
    /// </summary>
    [TestMethod, TestCategory("RealData")]
    public void A_heartbeat_changed_by_its_own_first_one_destroys_its_npc_once_also_after_a_save_and_load()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var world = QuestWorld.Open(root, "Arcanum1-024-fixed", TownArea);
        QuestWorld? loaded = null;
        try
        {
            world.WatchHeartbeat(SecondHeartbeat, FirstHeartbeat);
            var before = QuestRunner.Run(world,
            [
                new("the hero walks towards Doc, the NPC's first heartbeat asks for its greeting and changes the heartbeat to 1338", w =>
                {
                    w.StartAi();
                    w.TalkTo(DocDialog);
                    w.Converse(Greeting);
                    w.ProbeDestroyed(SecondHeartbeat);
                }, [new("heartbeat-talk", "1338", "1329:4"), new("dialog-open", "1329"), .. Greeting.Select(id => new QuestEvent("reply", "1329", id.ToString())), new("dialog-end", "1329"), new("destroyed", "1338", "no")]),
                new("#4146 the hero walks away, the NPC's own heartbeat 1338 destroys it, and its AI tick goes with it", w =>
                {
                    w.WalkTo(AwayFromHim, 1500);
                    w.WaitUntil(() => w.IsDestroyed(SecondHeartbeat));
                    w.Wait(1);
                    w.ProbeDestroyed(SecondHeartbeat);
                    w.ProbeAiTick(SecondHeartbeat);
                }, [new("destroyed", "1338", "yes"), new("ai-tick", "1338", "none")]),
                new("#4146 no heartbeat of the destroyed NPC runs again over the next minutes", w =>
                {
                    w.Wait(1200);
                    w.ProbeDestroyed(SecondHeartbeat);
                    w.ProbeAiTick(SecondHeartbeat);
                }, [new("!heartbeat-run", "1338"), new("destroyed", "1338", "yes"), new("ai-tick", "1338", "none")]),
            ]);
            loaded = world.SaveAndLoad();
            var after = QuestRunner.Run(loaded,
            [
                new("#4146 after a save and a load the destroyed NPC is still destroyed and no heartbeat of it runs", w =>
                {
                    w.ProbeDestroyed(SecondHeartbeat);
                    w.StartAi();
                    w.Wait(1200);
                    w.ProbeDestroyed(SecondHeartbeat);
                }, [new("destroyed", "1338", "yes"), new("!heartbeat-run", "1338"), new("destroyed", "1338", "yes")]),
            ]);
            Console.WriteLine("ARC-SCRIPT-4312 heartbeat 1338 scenario\n" + QuestRunner.Report(before.Concat(after)) + "\nheartbeat runs: " + world.Log.Of("heartbeat-run").Count + " before the load, " + loaded.Log.Of("heartbeat-run").Count + " after it");
            var failed = before.Concat(after).Where(r => r.Failed).ToArray();
            Assert.AreEqual(0, failed.Length, "scenario steps failed:\n" + QuestRunner.Report(failed));
        }
        finally { loaded?.Dispose(); world.Dispose(); }
    }
}
