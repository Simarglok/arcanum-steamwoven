using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Clock;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in scenario (<c>DAT_ROOT</c>, the game folder; ledger R6960-1): a guard of the dungeon of Caladon (dialog 1667) is switched off by his heartbeat (script 1669) at nightfall. It comes while the hero walks up to speak to him.
/// </summary>
[TestClass]
public sealed class QuestScenarioSwitchedOffGuard6960RealDataTests
{
    private const int Guard = 1667;
    private static readonly CellCoord Post = new(102595, 116923);

    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Original, false)]
    [DataRow(RuleMode.Steamwoven, false)]
    [DataRow(RuleMode.Original, true)]
    [DataRow(RuleMode.Steamwoven, true)]
    public void A_guard_talks_by_day_and_not_when_night_switched_him_off_on_the_way(RuleMode mode, bool night)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root)
        {
            Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass.");
            return;
        }
        using var world = QuestWorld.Open(root, "Arcanum1-024-fixed", new CellCoord(Post.X + 14, Post.Y));
        Assert.AreNotEqual(GameSessionDisposition.Rejected, world.Session.SelectRules(mode));
        var guard = world.EntityOf(Guard);
        world.StartAi();
        world.Frames(5);
        Assert.IsFalse(world.IsOff(guard), $"by day he stands there, hour {world.Session.QueryClockSnapshot().Hour}");
        if (night)
        {
            var clock = world.Session.QueryClockSnapshot();
            Assert.AreEqual(ClockMutationDisposition.Changed, world.Session.AdvanceGameTime(clock.Token, ((23 - clock.Hour + 24) % 24) * 3_600_000L, ClockAdvanceReason.ExplicitWait).Disposition);
        }
        // The click's walk is about a dozen cells: his heartbeat comes before the hero does.
        Assert.IsTrue(world.TalkTo(Guard), "the talk request was answered");
        Assert.AreEqual(night, world.IsOff(guard));
        Assert.AreEqual(!night, world.Dialog.Open is not null, "a guard who is gone says nothing");
        Assert.AreEqual(night, world.Log.Events.Any(e => e.Event.Kind == "dialog-none"));
    }
}
