using Arcanum.Simulation.Movement;
using Arcanum.TerrainViewer.Core.Scenario;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>
/// Opt-in ARC-SCRIPT-4300 scenario (<c>DAT_ROOT</c>, the game folder): the herbalist Ristezze's talk (dialog script 1040, quest 1037) of owner reports 2026-12-06 19-31-08, 19-45-55 and 19-47-40
/// (#4187), driven headless through the viewer's hosts like the Shrouded Hills chain: the hero walks to him through the shop's door and talks from a cell beside him, the replies of the first talk accept the
/// quest and set its local flags (lf10, lf13, lf18), and a second talk hands him Bessie's shoe (name 5606) or the camera (name 5607) or both: the reply's hand-over resumes his script at line 8, 16 or 24, which
/// moves the item from him into his shop container and opens the follow-up node that completes the quest. A refused effect (the defect of #4187) shows as a <c>refused</c> event with the reason of the log and
/// the bug report. Ids only; no game text is read or printed. The one set-up is the two quest items, which the chain does not reach (they come from other quests): they are created for the hero as the opt-in
/// shop test does, after the first talk.
/// </summary>
[TestClass]
public sealed class QuestScenarioHerbalistRealDataTests
{
    private const int Herbalist = 1040, Quest = 1037, Boot = 5606, BootDescription = 30116, Camera = 5607, CameraDescription = 31182;
    private static readonly CellCoord TownArea = new(90226, 84176);

    /// <param name="Intelligence">The hero's intelligence: the dialog has a reply set for 5 and over and one for 4 and below (the low one hands over both items at once, line 24).</param>
    /// <param name="Accept">The first talk's replies by response id (the first the turn offers is chosen).</param>
    /// <param name="Hand">The second talk's replies.</param>
    private sealed record Variant(string Name, int Intelligence, int[] Accept, int[] Given, int[] Hand, int Line, int[] Moved, int? ExitLine);

    private static readonly Variant[] Variants =
    [
        new("camera", 8, [2, 17, 33, 105, 205, 354, 358], [Camera], [3, 37, 371], 8, [Camera], 15),
        new("boot", 8, [2, 17, 33, 105, 205, 354, 358], [Boot], [3, 38, 368], 16, [Boot], 23),
        new("both, camera first", 8, [2, 17, 33, 105, 205, 354, 358], [Boot, Camera], [3, 39, 375, 371], 8, [Camera], 15),
        new("both at once, low intelligence", 3, [6, 408, 419, 425, 441, 446, 453], [Boot, Camera], [7, 422], 24, [Boot, Camera], null),
    ];

    private static void Give(QuestWorld world, int name) => world.GiveItem(name, name == Boot ? BootDescription : CameraDescription);

    private static QuestStep[] Steps(Variant v) =>
    [
        new("#4187 the hero walks to the herbalist through the shop's door and the talk opens", world => { world.StartAi(); world.TalkTo(Herbalist); world.ProbeHeroBeside(Herbalist, 1); },
            [new("dialog-open", "1040"), new("hero-beside", "1040", "within 1")]),
        new("the first talk's replies accept the quest (local flags lf10, lf13 and lf18 are set by them)", world =>
        {
            world.Converse(v.Accept);
            world.ProbeQuest(Quest);
        }, [.. v.Accept.Select(id => new QuestEvent("reply", "1040", id.ToString())), new("dialog-end", "1040"), new("quest", "1037", "Accepted")]),
        new("set-up: the quest items the chain does not reach are given to the hero", world =>
        {
            foreach (var name in v.Given) Give(world, name);
        }, [.. v.Given.Select(name => new QuestEvent("item-given", name.ToString(), "hero"))]),
        new("a second talk to the herbalist", world => world.TalkTo(Herbalist), [new("dialog-open", "1040")]),
        new($"#4187 the hand-over ({v.Name}) resumes his script at line {v.Line}: the item moves into his stock, the follow-up node opens and the quest completes", world =>
        {
            world.Converse(v.Hand);
            world.ProbeRunCollected(Herbalist);
            foreach (var name in new[] { Boot, Camera }) world.ProbeItem(Herbalist, name);
            world.ProbeQuest(Quest);
        }, [new("resumed", "1040", $"line {v.Line} Started"), new("dialog-open", "1040"), new("!refused", "1040"),
            .. v.ExitLine is { } exit ? [new QuestEvent("resumed", "1040", $"line {exit} ScriptEnded")] : Array.Empty<QuestEvent>(),
            new("run-collected", "1040", "0 object states"),
            .. new[] { Boot, Camera }.Select(name => new QuestEvent("item", name.ToString(), v.Moved.Contains(name) ? "stock" : v.Given.Contains(name) ? "hero" : "none")), new("quest", "1037", "Completed")]),
    ];

    [TestMethod, TestCategory("RealData")]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    public void The_herbalist_takes_the_quest_items_into_his_stock_and_completes_the_quest(int variant)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var v = Variants[variant];
        using var world = QuestWorld.Open(root, "Arcanum1-024-fixed", TownArea, v.Intelligence);
        var results = QuestRunner.Run(world, Steps(v));
        Console.WriteLine($"ARC-SCRIPT-4300 herbalist scenario ({v.Name})\n" + QuestRunner.Report(results) + "\nlog:\n" + world.Log);
        var failed = results.Where(r => r.Failed).ToArray();
        Assert.AreEqual(0, failed.Length, "scenario steps failed:\n" + QuestRunner.Report(failed));
    }
}
