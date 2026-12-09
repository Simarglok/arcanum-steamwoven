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
}
