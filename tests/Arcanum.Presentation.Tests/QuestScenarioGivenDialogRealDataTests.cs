using Arcanum.Presentation.Scenario;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// The installed run that can give a dialog script to an NPC loaded without one (ledger R6449-1): the insert-item script 2103 on the lowest crematorium level hands the last critter of its vicinity to the deferred script 2975, whose
/// line 0 writes the dialog script 1358 on it. Here the deferred call runs for one of the undead that stand there; the talk with it is that NPC's own. Opt-in: <c>DAT_ROOT</c>; without it inconclusive.
/// </summary>
[TestClass]
public sealed class QuestScenarioGivenDialogRealDataTests
{
    private const int Deferred = 2975, Given = 1358, Item = 2103;
    private static readonly CellCoord ItemCell = new(65, 90);

    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Steamwoven)]
    [DataRow(RuleMode.Original)]
    public void The_npc_the_deferred_script_named_talks_as_itself(RuleMode mode)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, "crematorium-lev 3", ItemCell);
        world.UseRules(mode);
        world.StartAi();
        var rows = world.Area.Snapshot.Objects;
        Assert.IsTrue(rows.Any(o => o.EffectiveFields.Any(f => f.Slot == 31 && f.Elements.Any(e => e.Words is [_, _, Item]))), "the item is on the map");
        var undead = rows.Where(o => AreaGreeters.IsGreeter(o) && Math.Max(Math.Abs(o.WorldX!.Value - ItemCell.X), Math.Abs(o.WorldY!.Value - ItemCell.Y)) <= 10).ToArray();
        Assert.AreEqual(8, undead.Length, "the NPCs without a dialog script around the item");
        var entity = AreaConversationState.EntityId(undead[0]);
        var map = new SessionMapId(world.Talk.Map.RuntimeMap);

        Assert.IsTrue(world.Talk.RunCall(new(Deferred, 0, new(map, AreaScriptHost.PcCode), new(map, entity)), out var detail), detail);
        Assert.AreEqual(Given, world.Talk.Scripts.Slot(new ScrObjectRef(map.RuntimeMap, entity), ScrPoint.Dialog)?.Script);

        var start = world.Talk.Begin(world.Talk.PresentTalker(undead[0].Key, _ => true));
        Assert.AreEqual(AreaConversationStartStatus.Started, start.Status, start.Detail);
        Assert.AreEqual(entity, AreaConversationState.EntityId(start.Speaker!.Row));
        Assert.AreSame(start.Speaker, world.Talk.Speakers[start.Speaker.Index], "a place of its own among the speakers");
    }
}
