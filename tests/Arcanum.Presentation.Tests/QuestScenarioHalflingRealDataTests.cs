using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using System.Runtime.CompilerServices;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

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
    // ARC-AI-5567: he is a half-orc (base 50) and the kit's hero a half-elf, -10 in the race table (0x5B684C): at 40 he is met with the re -40 reply 3, not the re 41 reply 2; 26 leads to the same offer.
    private static readonly int[] Accept = [3, 26, 31, 48, 52, 58, 61, 73, 86, 91];
    private static readonly CellCoord BesideHim = new(90239, 84189);
    private static readonly CellCoord TownArea = new(90226, 84176);

    [TestMethod, TestCategory("RealData")]
    public void A_heartbeat_that_destroys_its_npc_runs_no_more_also_after_a_save_and_load()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var world = QuestWorld.Open(root, "Arcanum1-024-fixed", TownArea);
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
            var runsBefore = world.Log.Of("heartbeat-run").Count;
            world.SaveAndLoad(); // ARC-SCRIPT-4351: the world is kept, its hosts move to the loaded session
            var after = QuestRunner.Run(world,
            [
                new("#4146 after a save and a load the destroyed NPC is still destroyed and no heartbeat of it runs", w =>
                {
                    w.ProbeDestroyed(Heartbeat);
                    w.StartAi();
                    w.Wait(1200);
                    w.ProbeDestroyed(Heartbeat);
                }, [new("destroyed", "2749", "yes"), new("!heartbeat-run", "2749"), new("destroyed", "2749", "yes")]),
            ]);
            Console.WriteLine("ARC-SCRIPT-4294 halfling scenario\n" + QuestRunner.Report(before.Concat(after)) + "\nheartbeat runs: " + runsBefore + " before the load, " + (world.Log.Of("heartbeat-run").Count - runsBefore) + " after it\nlog:\n" + string.Join("\n", world.Log.Events.Where(e => e.Event.Kind != "heartbeat-run" && e.Event.Kind != "tile-script").Select(e => $"  [{e.Frame}] {e.Event}")));
            var failed = before.Concat(after).Where(r => r.Failed).ToArray();
            Assert.AreEqual(0, failed.Length, "scenario steps failed:\n" + QuestRunner.Report(failed));
        }
        finally { world.Dispose(); }
    }

    /// <summary>
    /// ARC-SCRIPT-4351 (AC1): a save and a load keeps the world and moves every host to the loaded session, so no host holds the replaced one: after the load, the AI host's start and some frames, the replaced session is
    /// collectable (the viewer's smoke checks the same with RETIRED_GENERATION_ALIVE). Opt-in with <c>DAT_ROOT</c>.
    /// </summary>
    [TestMethod, TestCategory("RealData")]
    public void A_load_keeps_the_world_and_leaves_no_host_holding_the_replaced_session()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var world = QuestWorld.Open(root, "Arcanum1-024-fixed", TownArea);
        try
        {
            world.StartAi();
            world.Wait(40);
            var replaced = LoadAndWatch(world);
            var kept = world.Session;
            Assert.IsTrue(Collected(replaced), "RETIRED_GENERATION_ALIVE: a host holds the replaced session right after the load");
            world.StartAi();
            world.Wait(40);
            Assert.AreSame(kept, world.Session, "the world keeps the loaded session");
            Assert.AreSame(kept, world.Driver.Session, "the frame driver is over the loaded session");
            Assert.AreSame(kept, world.Ai.Session, "the AI host is over the loaded session");
            Assert.IsTrue(Collected(replaced), "RETIRED_GENERATION_ALIVE: a host holds the replaced session after the AI host's start");
        }
        finally { world.Dispose(); }
    }

    private static bool Collected(WeakReference replaced) => !replaced.IsAlive || CollectOnce(replaced);

    private static bool CollectOnce(WeakReference replaced)
    {
        for (var attempt = 0; attempt < 3 && replaced.IsAlive; attempt++) { GC.Collect(); GC.WaitForPendingFinalizers(); }
        return !replaced.IsAlive;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference LoadAndWatch(QuestWorld world)
    {
        var replaced = new WeakReference(world.Session);
        world.SaveAndLoad();
        return replaced;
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
            var runsBefore = world.Log.Of("heartbeat-run").Count;
            world.SaveAndLoad(); // ARC-SCRIPT-4351: the world is kept, its hosts move to the loaded session
            var after = QuestRunner.Run(world,
            [
                new("#4146 after a save and a load the destroyed NPC is still destroyed and no heartbeat of it runs", w =>
                {
                    w.ProbeDestroyed(SecondHeartbeat);
                    w.StartAi();
                    w.Wait(1200);
                    w.ProbeDestroyed(SecondHeartbeat);
                }, [new("destroyed", "1338", "yes"), new("!heartbeat-run", "1338"), new("destroyed", "1338", "yes")]),
            ]);
            Console.WriteLine("ARC-SCRIPT-4312 heartbeat 1338 scenario\n" + QuestRunner.Report(before.Concat(after)) + "\nheartbeat runs: " + runsBefore + " before the load, " + (world.Log.Of("heartbeat-run").Count - runsBefore) + " after it");
            var failed = before.Concat(after).Where(r => r.Failed).ToArray();
            Assert.AreEqual(0, failed.Length, "scenario steps failed:\n" + QuestRunner.Report(failed));
        }
        finally { world.Dispose(); }
    }
}
