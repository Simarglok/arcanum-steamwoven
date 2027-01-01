using Arcanum.Presentation.Scenario;
using Arcanum.Scripting.Dialog;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>ARC-AI-5477 (0x412FD0, ledger DSH1, DSH5): the Thieves Cave giver of quest 1157 on the installed data, whose will-KOS script (2764) decides by the hero's race whether the talk opens. Opt-in: <c>DAT_ROOT</c>.</summary>
[TestClass]
public sealed class QuestScenarioHostileTalkRealDataTests
{
    private const string Cave = "thieves cave";
    private const int Giver = 2754;

    [TestMethod, TestCategory("RealData")]
    [DataRow("human-male", true)]
    [DataRow("half-orc-male", true)]
    [DataRow("dwarf-male", false)]
    [DataRow("halfling-male", false)]
    public void The_thieves_cave_giver_refuses_the_hero_its_script_calls_an_enemy(string hero, bool hostile)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, Cave, QuestWorld.MapStart(root, Cave), premade: hero);
        world.StartAi();
        var speaker = world.Speaker(Giver);
        var entity = world.EntityOf(Giver);
        var at = new CellCoord(checked((int)speaker.Row.WorldX!.Value), checked((int)speaker.Row.WorldY!.Value));
        Assert.IsTrue(new[] { (2, 0), (-2, 0), (0, 2), (0, -2), (3, 0), (-3, 0), (0, 3), (0, -3), (2, 2), (-2, -2) }.Any(d => world.Actions.Place(new(at.X + d.Item1, at.Y + d.Item2))), "a cell beside the NPC");
        Assert.AreEqual(hostile, world.Ai.HostileToHero(entity), hero);
        Assert.AreEqual(GameSessionDisposition.Changed, world.Session.ToggleHeroConcealment(world.Session.Version).Disposition);
        Assert.IsTrue(world.Session.IsConcealed(SessionCombatant.Hero), "setup: the hero sneaks");
        var start = world.Talk.Begin(speaker);
        Assert.AreEqual(AreaConversationStartStatus.Started, start.Status, start.Detail);
        Assert.AreEqual(hostile ? DialogEndKind.HostileRefusal : null, start.Conversation!.End?.Kind);
        Assert.AreEqual(hostile, start.Conversation.Options.Count == 0);
        Assert.AreEqual(hostile, world.Session.IsConcealed(SessionCombatant.Hero), "0x567460: the refused talk leaves the hero hidden, the opened one uncovers him");
        Assert.IsFalse(string.IsNullOrEmpty(start.Conversation.NpcLine?.Text), "the race line or the first line");
        Assert.IsTrue(world.Talk.EndReaction());
    }
}
