using Arcanum.TerrainViewer.Core.Scenario;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>ARC-SCRIPT-4149: how a scenario step's events are compared (synthetic; the installed-data scenario is <see cref="QuestScenarioShroudedHillsRealDataTests"/>).</summary>
[TestClass]
public sealed class QuestRunnerTests
{
    private static QuestStep Step(int? defect, params QuestEvent[] expect) => new("step", _ => { }, expect, defect);

    [TestMethod]
    public void Only_the_kinds_the_expectation_names_are_compared_and_their_order_counts()
    {
        var said = new QuestEvent("said", "1324", "1324:380");
        var other = new QuestEvent("at", "1280", "1,2");
        Assert.IsTrue(QuestRunner.Compare(Step(null, said), [other, said, other]).Matches, "a kind not named is ignored");
        Assert.IsFalse(QuestRunner.Compare(Step(null, said), []).Matches, "a missing event fails");
        Assert.IsFalse(QuestRunner.Compare(Step(null, said, said), [said]).Matches, "a repeated event is counted");
        var a = new QuestEvent("reply", "1280", "2"); var b = new QuestEvent("reply", "1280", "53");
        Assert.IsFalse(QuestRunner.Compare(Step(null, a, b), [b, a]).Matches, "order counts");
        Assert.IsTrue(QuestRunner.Compare(Step(null, said), [new("said", "1568", "1568:3"), said]).Matches, "a line of another speaker is not the scenario's");
    }

    [TestMethod]
    public void A_bang_kind_forbids_any_event_of_that_kind()
    {
        var none = new QuestEvent("dialog-none", "1280", "ScriptEnded");
        var step = Step(null, none, new("!dialog-open", ""));
        Assert.IsTrue(QuestRunner.Compare(step, [none]).Matches);
        Assert.IsFalse(QuestRunner.Compare(step, [none, new("dialog-open", "1280")]).Matches);
    }

    [TestMethod]
    public void A_known_defect_step_fails_when_it_starts_to_match_so_its_marker_is_removed()
    {
        var event1 = new QuestEvent("at", "1", "x");
        Assert.IsFalse(QuestRunner.Compare(Step(4144, event1), []).Failed, "still differs: the known defect");
        Assert.IsTrue(QuestRunner.Compare(Step(4144, event1), [event1]).Failed, "now matches: remove the marker");
        Assert.IsTrue(QuestRunner.Compare(Step(null, event1), []).Failed);
    }
}
