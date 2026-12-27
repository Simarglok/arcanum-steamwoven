using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in scenario (<c>DAT_ROOT</c>, the game folder; ledger R6288-1 to R6288-3) of an attacker diagonally beside its target: at the Crash Site Virgil strikes past a thing on a side tile in both rule modes, and at the corner of a
/// town house an NPC steps to a free cell and strikes under Steamwoven and stands under Original.
/// </summary>
[TestClass]
public sealed class QuestScenarioAttackCornerRealDataTests
{
    private static readonly CellCoord CrashSite = new(92958, 82592), TownArea = new(90226, 84176);

    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Steamwoven)]
    [DataRow(RuleMode.Original)]
    public void A_companion_diagonally_beside_its_target_strikes(RuleMode mode)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, QuestScenarioWindowWalkRealDataTests.Map, CrashSite);
        world.Session.SelectRules(mode);
        var companion = world.JoinSpeaker(1324);
        world.SpendOpeningHeartbeat(companion);
        world.StartAi();
        world.Frames(3);
        var host = world.Ai;
        var (enemy, start) = Beside(world, companion);
        Assert.IsTrue(Attack(world, companion, enemy), $"{mode}, past a thing on the side tile: {host.TraceOf(companion)?.Step}");
        Assert.AreEqual(start, host.Tile(companion), $"{mode}: from where he stood");
    }

    // The companion and the nearest other living NPC, put diagonally beside each other past a thing on the side tile.
    private static (string Enemy, CellCoord Start) Beside(QuestWorld world, string companion)
    {
        var host = world.Ai;
        var followers = host.Scene.Shared.Followers!;
        var beside = new CellCoord(92981, 82591);
        var enemy = world.Session.QueryMapInventory(new(world.MapNumber))!.Holders
            .Where(h => h.Kind == SessionHolderKind.Npc && !h.Dead && h.Entity != companion && host.Tile(h.Entity) is not null)
            .OrderBy(h => AiExecutorRules.Distance(host.Tile(h.Entity)!.Value, beside)).ThenBy(h => h.Entity, StringComparer.Ordinal).First().Entity;
        var start = new CellCoord(92982, 82592);
        host.InterruptAnimations(companion);
        host.PlaceTeleported(enemy, beside);
        Assert.IsTrue(followers.Jump(companion, start));
        return (enemy, start);
    }

    /// <summary>The same place with a spell (ledger R6294-1, R6294-2): neither the AI's cast check nor the check of the cast itself is stopped by the thing on the side tile.</summary>
    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Steamwoven)]
    [DataRow(RuleMode.Original)]
    public void A_companion_diagonally_beside_its_target_casts(RuleMode mode)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, QuestScenarioWindowWalkRealDataTests.Map, CrashSite);
        world.UseSpells();
        world.Session.SelectRules(mode);
        var companion = world.JoinSpeaker(1324);
        world.SpendOpeningHeartbeat(companion);
        world.StartAi();
        world.Frames(3);
        var (enemy, start) = Beside(world, companion);
        var line = world.Ai.LineOfFire(companion, enemy);
        Assert.IsTrue(line.Blocker is null || line.Blocker == enemy, $"{mode}: the AI's line is stopped by {line.Blocker}");
        const int harm = 55;
        var cast = world.SpellCaster.CastByAi(companion, harm, enemy, null);
        Assert.IsNotNull(cast.RunId, $"{mode}: {cast.Outcome} {cast.Run?.Failure} {cast.Run?.Creation?.Check?.Refusal}");
        Assert.AreEqual(start, world.Ai.Tile(companion));
    }

    // One attack, to its end: whether it struck.
    private static bool Attack(QuestWorld world, string attacker, string target)
    {
        var host = world.Ai;
        var before = host.TraceOf(attacker)?.Hit;
        host.PerformAttack(attacker, target);
        for (var frame = 0; frame < 400 && host.TraceOf(attacker)?.Hit == before && host.RunOf(attacker) is { Bottom.Goal: GoalType.Attack or GoalType.AttemptAttack }; frame++) world.Frames(1);
        return host.TraceOf(attacker)?.Hit != before;
    }

    // The walls of a town's houses: an NPC put diagonally beside another with a house corner between them.
    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Steamwoven)]
    [DataRow(RuleMode.Original)]
    public void An_npc_at_the_corner_of_a_house_steps_free_and_strikes_only_in_Steamwoven(RuleMode mode)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, QuestScenarioWindowWalkRealDataTests.Map, TownArea);
        world.StartAi();
        world.Frames(3);
        var host = world.Ai;
        var npcs = world.Session.QueryMapInventory(new(world.MapNumber))!.Holders.Where(h => h.Kind == SessionHolderKind.Npc && !h.Dead && host.Tile(h.Entity) is not null && host.Active(h.Entity))
            .OrderBy(h => AiExecutorRules.Distance(host.Tile(h.Entity)!.Value, world.HeroCell)).ThenBy(h => h.Entity, StringComparer.Ordinal).Take(2).Select(h => h.Entity).ToArray();
        var (attacker, target) = (npcs[0], npcs[1]);
        void Stand((CellCoord Npc, CellCoord At) corner)
        {
            host.InterruptAnimations(attacker);
            host.InterruptAnimations(target);
            host.PlaceTeleported(target, corner.Npc);
            host.PlaceTeleported(attacker, corner.At);
        }

        // The corner is looked for under Steamwoven, which knows the way; it is then the same in both modes.
        var corner = Corners(host, world.HeroCell).FirstOrDefault(c =>
        {
            Stand(c);
            return host.AttackFacts(attacker, target) is { ForeignBlocker: true, NoPathToTarget: false }
                && host.PlanPath(attacker, new AiPathRequest(AiPathKind.Attack, target, null, 1, false, false)) is { Steps.Length: <= 3 };
        });
        Assert.AreNotEqual(default, corner, "a wall corner with a free cell near it");
        world.Session.SelectRules(mode);
        Stand(corner);
        // In a fight the peaceful day of the NPC does not break into its attack.
        Assert.AreEqual(GameSessionDisposition.Changed, world.Session.SetDangerState(world.Session.Version, new SessionDangerRequest { Entity = attacker, State = DangerState.CombatFocus, Target = SessionCombatant.Critter(target) }).Disposition);
        Assert.AreEqual(mode == RuleMode.Steamwoven, Attack(world, attacker, target), $"{mode} at {corner}: {host.TraceOf(attacker)?.Step}");
        Assert.AreEqual(mode == RuleMode.Original, host.Tile(attacker) == corner.At, $"{mode}: {corner.At} to {host.Tile(attacker)}");
    }

    // Near the hero: more than 30 tiles away an NPC's AI tick stops what it does.
    private static IEnumerable<(CellCoord Npc, CellCoord At)> Corners(AreaAiHost host, CellCoord centre)
    {
        var map = host.Scene.LineOfFire()!;
        for (var y = centre.Y - 25; y <= centre.Y + 25; y++)
            for (var x = centre.X - 25; x <= centre.X + 25; x++)
                foreach (var (dx, dy) in new[] { (-1, -1), (1, 1), (-1, 1) })
                {
                    CellCoord at = new(x, y), npc = new(x + dx, y + dy);
                    if (map.Contains(at) && map.Contains(npc) && LineOfFireRules.ReachTrace(at, 0, 0, npc, map, CombatAnomalyProfile.Steamwoven).Blocker is not null) yield return (npc, at);
                }
    }
}
