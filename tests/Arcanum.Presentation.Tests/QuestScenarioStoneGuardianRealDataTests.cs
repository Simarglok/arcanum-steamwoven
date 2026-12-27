using Arcanum.Presentation.Scenario;
using Arcanum.Scripting.GlobalFlags;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in scenario (<c>DAT_ROOT</c>, the game folder; ledger R6279-2): the stone guardians of Tulla. Their data holds them (stoned); once the global flag 2635 is set (the death script 2728 of a citizen of
/// Tulla sets it) their heartbeat script 2729 casts Disperse Magic on its own guardian and attacks. A guardian it freed acts and can be hurt.
/// </summary>
[TestClass]
public sealed class QuestScenarioStoneGuardianRealDataTests
{
    private const int Guardian = 27355, CitizenKilled = 2635;
    private static readonly CellCoord Court = new(28412, 31172);

    [TestMethod, TestCategory("RealData")]
    public void The_guardians_their_script_frees_come_for_the_hero_and_can_be_hurt()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, "Arcanum1-024-fixed", Court);
        world.UseSpells();
        world.StartAi();
        world.Frames(20);
        var session = world.Session;
        var stood = world.Area.Snapshot.Objects.Where(o => o.Type == 16 && o.PrototypeNumber == Guardian).Select(AreaConversationState.EntityId).Distinct()
            .Where(id => world.Ai.Tile(id) is not null).ToDictionary(id => id, id => world.Ai.Tile(id)!.Value, StringComparer.Ordinal);
        Assert.IsTrue(stood.Count > 0, "the court has guardians");
        Assert.IsTrue(stood.Keys.All(id => world.Ai.Stoned(id) && !world.Ai.Active(id)), "they stand as stone");

        session.Flags.Write(new(new(Guid.NewGuid()), session.Flags.Version, new(CitizenKilled), true));
        Assert.IsTrue(world.WaitUntil(() => stood.Any(g => !world.Ai.Stoned(g.Key) && world.Ai.Tile(g.Key) != g.Value), 600), "a freed guardian left its place");
        var freed = stood.Keys.Where(id => !world.Ai.Stoned(id)).ToArray();
        foreach (var id in freed)
        {
            Assert.IsTrue(world.Ai.Active(id), "a freed guardian can act");
            var build = world.Combat.Build(session, world.MapNumber, id).Combat!;
            var life = session.QueryLife(build.Target).View!;
            var conditions = session.Levelled(build).Combatant(life.Status, life.Record.State, session.Rules.Combat).Conditions;
            Assert.IsFalse(conditions.HasFlag(CombatantConditions.Stoned), "a blow takes a freed guardian's hit points (the damage step gives a stoned one none)");
        }
        Assert.IsTrue(freed.Any(id => session.QueryDanger(id) is { State: DangerState.CombatFocus, Focus: var focus } && focus == SessionCombatant.Hero), "one of them is after the hero");
    }
}
