using Arcanum.Presentation.Scenario;
using Arcanum.Scripting.Dialog;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in scenario (<c>DAT_ROOT</c>, the game folder): Stringy Pete let go. The end of his talk (script 1110, line 11) defers call 2960, which destroys him two seconds later; his script opens a talk again at once when the
/// hero speaks to him in that time, so the window is open when he goes.
/// </summary>
[TestClass]
public sealed class QuestScenarioTalkEndsWithItsNpc6948RealDataTests
{
    private const int Pete = 1110, LetGoLine = 11;

    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Original)]
    [DataRow(RuleMode.Steamwoven)]
    public void The_second_talk_with_a_released_Pete_ends_when_he_vanishes(RuleMode mode)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root)
        {
            Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass.");
            return;
        }
        using var world = QuestWorld.Open(root, "Arcanum1-024-fixed", new CellCoord(43698, 85848));
        Assert.AreNotEqual(GameSessionDisposition.Rejected, world.Session.SelectRules(mode));
        world.StartAi();
        world.Frames(5);
        var pete = world.Speaker(Pete);
        Assert.AreEqual(AreaConversationStartStatus.ScriptEnded, world.Talk.Resume(pete, new DialogScriptLine(LetGoLine)).Status);

        Assert.IsTrue(world.TalkTo(Pete));
        Assert.IsNotNull(world.Dialog.Open, "he talks again before the call is due");
        Assert.IsFalse(world.CanSpeak.Destroyed(pete));
        Assert.IsTrue(world.WaitUntil(() => world.CanSpeak.Destroyed(pete), 100), "call 2960 destroyed him");

        Assert.IsNull(world.Dialog.Open, "the window closed in the frame he went");
        Assert.IsNull(world.Dialog.Flow.Speaker);
        Assert.IsNull(world.Talk.ReactionOpen);
        Assert.IsTrue(world.Log.Events.Any(e => e.Event.Kind == "dialog-gone"));
        Assert.IsFalse(world.Log.Events.Any(e => e.Event.Kind == "resumed"), "his script is not asked to go on");
    }
}
