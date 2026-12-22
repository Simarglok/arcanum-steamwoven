using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>Opt-in ARC-WORLD-5360 scenario (<c>DAT_ROOT</c>, the game folder): the kit's session has the rules of the effects NPCs store, and a placed NPC's stored effects stay in its maxima, once, when a session effect joins its list.</summary>
[TestClass]
public sealed class QuestScenarioNpcStoredEffectsRealDataTests
{
    [TestMethod, TestCategory("RealData")]
    public void A_placed_npcs_stored_effects_keep_their_changes_when_the_session_adds_one()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, QuestScenarioWindowWalkRealDataTests.Map, new CellCoord(92958, 82592));
        var session = world.Session;
        Assert.IsNotNull(session.NpcEffectRules);
        var checkedNpcs = 0;
        foreach (var holder in world.Inventory.Map(world.MapNumber)!.Seed.Holders.Where(h => h.Kind == SessionHolderKind.Npc))
        {
            if (world.Combat.Build(world.MapNumber, holder.Entity).Combat is not { StoredEffects.Count: > 0 } npc || session.QueryNpcEffects(npc.Target) is not { Recorded: false } stored) continue;
            var maximum = session.QueryLife(npc.Target).View!.Status.MaxHitPoints;
            if (maximum == LifeRules.MaxHitPoints(npc.Facts, npc.Loaded.PoisonLevel)) continue; // no stored change of the maximum
            var slow = session.NpcEffectRules(158)!;
            Assert.AreEqual(GameSessionDisposition.Changed, session.AddNpcEffect(session.Version, npc.Target, slow, EffectCause.Item).Disposition);
            var held = session.QueryNpcEffects(npc.Target)!;
            Assert.IsTrue(held.Recorded);
            Assert.AreEqual(maximum, session.QueryLife(npc.Target).View!.Status.MaxHitPoints, "the stored changes stay, once");
            foreach (var rule in stored.Definitions) Assert.IsTrue(rule.SameAs(held.Definitions.Single(d => d.Number == rule.Number)));
            checkedNpcs++;
        }
        Console.WriteLine($"ARC-WORLD-5360 npcs-checked={checkedNpcs}");
        Assert.IsTrue(checkedNpcs > 0, "no NPC of the map stores an effect that changes its maximum");
    }
}
