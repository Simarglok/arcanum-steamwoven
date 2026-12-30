using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// Ledger R6739-1 to R6739-3: a foe that is only heard through a wall. Under Steamwoven a leaderless NPC answers it when its attack comes to a blow (there is a way round) and stays calm when there is
/// none; under the Original rules it never answers. Invented field and NPCs (the rebind tests' fixture), no original data: A at (62, 10), B on the other side of a wall at x = 60.
/// </summary>
[TestClass]
public sealed class AreaAiFoeBehindWallTests
{
    private const int WallX = 60;
    private static readonly CellCoord Beside = new(59, 10);

    // The wall for the lines of sight and fire: every tile of the column but the gap.
    private sealed class Walled(AreaObjectRecord wall, int? gap, bool low) : ILineOfFireMap<AreaObjectRecord>
    {
        private readonly AreaAiHostSneakTests.OpenMap _open = new();
        public bool Contains(CellCoord tile) => _open.Contains(tile);
        public CellCoord? Step(CellCoord from, int rotation) => _open.Step(from, rotation);
        public IEnumerable<LineOfFirePiece<AreaObjectRecord>> Edge(CellCoord tile, int edge) => [];
        public IEnumerable<LineOfFireObject<AreaObjectRecord>> Objects(CellCoord tile) => !low && tile.X == WallX && tile.Y != gap ? [new(wall, false, 0)] : [];
    }

    // The same wall for the steps.
    private static AreaStepSnapshot Steps(int? gap)
    {
        var terrain = new Dictionary<AreaStepCell, AreaStepTerrainEvidence>();
        for (var x = 0; x < 64; x++)
            for (var y = 0; y < 64; y++)
                terrain[new(x, y)] = new(new(x, y), 0, CardinalTraversalCoverage.Supported, x == WallX && y != gap ? CardinalTraversalDisposition.Blocked : CardinalTraversalDisposition.Open, AreaStepTerrainSource.TileName, "TEST");
        return new(new(AreaStepInputKind.Structural, "arc-data-019-whole-map-original-rules-v1", [], "walled"), 1, [(0, 0)], terrain, new Dictionary<AreaStepCell, AreaStepObjectEvaluation[]>(), new Dictionary<AreaStepCell, AreaStepWallEdge[]>());
    }

    private static (AreaAiHostRebindTests.Fixture Fixture, AreaAiHost Host) Stage(int? gap, RuleMode rules = RuleMode.Steamwoven, bool low = false)
    {
        var f = AreaAiHostRebindTests.Open(changeB: row => row with { WorldX = Beside.X, WorldY = Beside.Y });
        if (rules != RuleMode.Steamwoven) f.Session.SelectRules(rules);
        var scene = f.Scene(0, Steps(gap), [AreaAiHostRebindTests.NpcA(f), new AreaAiNpc(f.B, f.RowB, Beside)]);
        scene = scene with { HeroCell = () => new(5, 60), LineOfFire = () => new Walled(f.RowB with { Key = f.RowB.Key with { SourceIndex = 99 }, Type = 0 }, gap, low), Shared = scene.Shared with { Parameters = AreaAiFollowerTests.CalmTable() } };
        var host = f.Build(scene);
        var asked = f.Session.SetDangerState(f.Session.Version, new() { Entity = f.B, State = DangerState.CombatFocus, Target = SessionCombatant.Critter(f.A) });
        Assert.AreEqual(DangerState.CombatFocus, f.Session.QueryDanger(f.B).State, $"B is after A: {asked.Failure}");
        Assert.IsTrue(host.Hear(f.A, f.B, Loudness.Normal).Perceived, "A hears B");
        Assert.AreEqual(low, host.SeeToward(f.A, f.B).Perceived, "and sees it only over something low");
        return (f, host);
    }

    [TestMethod]
    public void A_foe_heard_behind_a_wall_with_no_way_round_is_left_alone()
    {
        var (f, host) = Stage(gap: null);
        using var _ = f;
        Assert.IsFalse(AiExecutorRules.AttackPossible(host.AttackFacts(f.B, f.A)), "B cannot strike either");
        host.UpdateDanger(f.A);
        Assert.AreEqual(DangerState.None, host.ReadDanger(f.A), host.TraceOf(f.A)?.Danger);
    }

    [TestMethod]
    public void A_foe_heard_behind_a_wall_with_a_way_round_is_fought()
    {
        var (f, host) = Stage(gap: 14);
        using var _ = f;
        host.UpdateDanger(f.A);
        Assert.AreEqual(DangerState.CombatFocus, host.ReadDanger(f.A), host.TraceOf(f.A)?.Danger);
        Assert.AreEqual(f.B, host.Danger(f.A).Focus);
    }

    /// <summary>Water or a low fence: no way on foot, but a clear line, over which a caster or a shooter fights.</summary>
    [TestMethod]
    public void A_foe_with_a_clear_line_and_no_way_to_it_is_fought()
    {
        var (f, host) = Stage(gap: null, low: true);
        using var _ = f;
        Assert.IsFalse(AiExecutorRules.InReach(host.Reach(f.A, f.B)), "out of reach of a blow");
        host.UpdateDanger(f.A);
        Assert.AreEqual(f.B, host.Danger(f.A).Focus, host.TraceOf(f.A)?.Danger);
    }

    [TestMethod]
    public void Under_the_original_rules_a_leaderless_npc_answers_neither()
    {
        foreach (var gap in new int?[] { null, 14 })
        {
            var (f, host) = Stage(gap, RuleMode.Original);
            using var _ = f;
            host.UpdateDanger(f.A);
            Assert.AreEqual(DangerState.None, host.ReadDanger(f.A), $"gap {gap}: {host.TraceOf(f.A)?.Danger}");
        }
    }
}
