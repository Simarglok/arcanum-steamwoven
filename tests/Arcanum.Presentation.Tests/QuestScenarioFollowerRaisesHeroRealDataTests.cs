using Arcanum.Data.Content;
using Arcanum.Data.Combat;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in ARC-COMBAT-6345 scenario (<c>DAT_ROOT</c>, the game folder): Virgil, given an installed item with the Resurrect spell, raises the dead hero by his own AI pass within the death screen's delay, and
/// the raised hero stands at once with no get-up (ledger R6321-1, 0x4B58C0).
/// </summary>
[TestClass]
public sealed class QuestScenarioFollowerRaisesHeroRealDataTests
{
    private const int Virgil = 1324, Resurrect = 64, Scroll = 11143;

    [TestMethod, TestCategory("RealData")]
    public void A_follower_with_a_resurrect_item_raises_the_dead_hero_who_stands_at_once()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, QuestScenarioWindowWalkRealDataTests.Map, new(92958, 82592));
        world.UseSpells();
        var hero = world.StartKnockdown();
        var follower = world.JoinSpeaker(Virgil);
        world.SpendOpeningHeartbeat(follower);
        world.StartAi();
        world.Frames(5);
        var session = world.Session;
        var prototypes = ContentPrototypes.Open(world.Stack);
        // The installed scroll of Resurrect (the only installed item with spell 64).
        var fields = CombatFieldReader.ReadPrototype(prototypes.Read, Scroll).Fields!;
        Assert.IsTrue(fields.Item!.Spells.Contains(Resurrect));
        var given = session.AddItemToNpc(session.Version, follower, new SessionItemKind(SessionItemType.Scroll, Scroll, fields.Object.Name, fields.Object.Description), _ => SessionInsertVerdict.Accepted);
        Assert.AreEqual(GameSessionFailure.None, given.Failure, "the follower took the scroll");

        session.Kill(session.Version, SessionLifeTarget.Hero);
        world.Frames(1);
        var frames = 1;
        // The death screen's 5 s are 100 frames; they start when the dying goal has ended, so this bound is the stricter one.
        for (; frames < 100 && session.QueryHeroLife()!.Status.IsDead; frames++) world.Frames(1);
        var trace = world.Ai.TraceOf(follower);
        Assert.IsFalse(session.QueryHeroLife()!.Status.IsDead, $"the follower raised the hero before the death screen: item={trace?.Item} perform={trace?.Perform}");
        // The raise may land after this frame's knockdown step: the next one shows it.
        world.Frames(1);
        Assert.AreEqual((AreaKnockdownStage.Standing, null), (hero.Stage, hero.Pose), $"the hero raised after {frames} frames stands at once");
        Assert.IsNull(world.Actions.Runs.DownRun);
        world.Frames(30);
        Assert.IsTrue(hero.Stage == AreaKnockdownStage.Standing && !hero.LyingDown && session.QueryHeroLife()!.Status.IsActive, "the raised hero stays on its feet and takes commands");
    }
}
