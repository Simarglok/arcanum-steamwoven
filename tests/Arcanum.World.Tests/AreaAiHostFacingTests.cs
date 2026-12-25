using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-RENDER-5654: <see cref="AreaAiHost.FacingOf(string)"/> is the one answer to which way a critter faces: an NPC with no mover faces as its map data has it, for a push from its own tile (0x434E80: opposite to the facing),
/// a relocation (0x43E770 writes no rotation) and the sight (0x4AF260). Invented rows, no original data.
/// </summary>
[TestClass]
public sealed class AreaAiHostFacingTests
{
    private static readonly CellCoord Home = AreaAiRouteTests.NpcCell;

    // Art rotation 1 (x minus); the default the host answered before was 5 (x plus), its opposite.
    private static AreaObjectRecord Row(int rotation = 1) =>
        AreaAiRouteTests.Npc(0, [], 0, (1, 1), (1, 1)) is var row ? row with { EffectiveFields = [.. row.EffectiveFields.Where(f => f.Slot != 0), AreaAiRouteTests.Field(0, 0x20000000u | (uint)rotation << 11)] } : null!;

    private static CellCoord? PushedTo(AreaAiRouteTests.Scene scene)
    {
        var pushes = new AreaKnockbackHost(scene.Session, new AreaAiKnockbackBodies(() => scene.Host));
        Assert.IsTrue(pushes.Start(scene.Npc, scene.Host.Tile(scene.Npc)!.Value));
        return pushes.Active.Single().Destination;
    }

    [TestMethod]
    [DataRow(RuleMode.Original)]
    [DataRow(RuleMode.Steamwoven)]
    public void A_push_from_its_own_tile_sends_an_npc_that_never_moved_opposite_to_its_map_facing(RuleMode rules)
    {
        for (var rotation = 0; rotation < 8; rotation++)
        {
            var scene = AreaAiRouteTests.Open(Row(rotation), rules: rules);
            Assert.IsNull(scene.Host.Movers.Of(scene.Npc));
            var expected = Home;
            for (var i = 0; i < KnockbackRules.Distance; i++) expected = OriginalPathRequest.Neighbor(expected, (rotation + 4) % 8);
            Assert.AreEqual(expected, PushedTo(scene), $"rotation {rotation}");
        }
    }

    [TestMethod]
    public void A_push_from_its_own_tile_reads_the_facing_of_a_turned_and_of_a_loaded_npc()
    {
        var scene = AreaAiRouteTests.Open(Row());
        var npc = scene.Host.Scene.Npcs.Single();
        // A turn in place, with no walk.
        scene.Host.Movers.Face(npc.Entity, npc.Row.Key, npc.Origin, new(Home.X, Home.Y + 1));
        Assert.AreEqual(new CellCoord(Home.X, Home.Y - 4), PushedTo(scene), "turned to y plus");
        var loaded = AreaAiRouteTests.Open(Row());
        Assert.AreEqual(GameSessionFailure.None, loaded.Session.RecordNpcPlace(loaded.Session.Version, new SessionMapId(AreaAiRouteTests.Map), loaded.Npc, Home, NeighborDirection.YMinus).Failure);
        Assert.AreEqual((int)NeighborDirection.YMinus, loaded.Rebuild().PushRotation(loaded.Npc), "a recorded place");
    }

    [TestMethod]
    public void A_companion_answers_its_own_walks_facing()
    {
        var scene = AreaAiRouteTests.Open(Row(), companion: true, led: true);
        Assert.AreEqual(1, scene.Host.PushRotation(scene.Npc), "no walk to ask: its map data");
        scene.Walks.Stood = ((0, 0), NeighborDirection.YPlus);
        Assert.AreEqual(new CellCoord(Home.X, Home.Y - 4), PushedTo(scene));
    }

    // ARC-COMBAT-4127: a follower outside the companion group leaves the host's lists; its mover or its held row still answers.
    [TestMethod]
    public void A_follower_led_outside_the_group_keeps_its_facing()
    {
        var scene = AreaAiRouteTests.Open(Row());
        var npc = scene.Host.Scene.Npcs.Single();
        scene.Host.Reroster([], [scene.Npc]);
        Assert.AreEqual(0, scene.Host.Scene.Npcs.Count, "the host dropped it");
        Assert.AreEqual(NeighborDirection.XMinus, scene.Host.FacingOf(scene.Npc), "never moved");
        scene.Host.Movers.Face(npc.Entity, npc.Row.Key, npc.Origin, new(Home.X, Home.Y + 1));
        Assert.AreEqual(NeighborDirection.YPlus, scene.Host.FacingOf(scene.Npc), "turned");
    }

    [TestMethod]
    public void A_relocation_keeps_the_map_facing()
    {
        var teleported = AreaAiRouteTests.Open(Row());
        teleported.Host.PlaceTeleported(teleported.Npc, new(20, 20));
        Assert.AreEqual((new CellCoord(20, 20), NeighborDirection.XMinus), (teleported.Host.Movers.Of(teleported.Npc)!.Cell, teleported.Host.Movers.Of(teleported.Npc)!.Facing));
        var pulled = AreaAiRouteTests.Open(Row());
        Assert.AreEqual(GameSessionDisposition.Changed, pulled.Session.Kill(pulled.Session.Version, pulled.Combat!.Build(pulled.Session, pulled.Npc).Combat!.Target).Disposition);
        Assert.IsTrue(pulled.Host.PlaceBody(pulled.Npc, AreaAiRouteTests.HeroCell));
        Assert.AreEqual(NeighborDirection.XMinus, pulled.Host.Movers.Of(pulled.Npc)!.Facing);
    }

    private sealed class OpenMap : ILineOfFireMap<AreaObjectRecord>
    {
        public bool Contains(CellCoord tile) => tile is { X: >= 0 and < 200, Y: >= 0 and < 200 };
        public CellCoord? Step(CellCoord from, int rotation) => OriginalPathRequest.Neighbor(from, rotation) is var next && Contains(next) ? next : null;
        public IEnumerable<LineOfFirePiece<AreaObjectRecord>> Edge(CellCoord tile, int edge) => [];
        public IEnumerable<LineOfFireObject<AreaObjectRecord>> Objects(CellCoord tile) => [];
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void An_npc_and_a_companion_that_never_moved_see_the_way_they_are_drawn(bool companion)
    {
        foreach (var (dx, seen) in new[] { (-2, true), (2, false) })
        {
            var scene = AreaAiRouteTests.Open(Row(), hero: () => new(Home.X + dx, Home.Y), companion: companion, led: companion, adjust: (_, s) => s with { LineOfFire = () => new OpenMap(), HeroRotation = () => 5 });
            Assert.AreEqual(seen, scene.Host.See(scene.Npc, AiSchedulerRules.Pc).Perceived, $"the hero at x {dx}, the critter faces x minus");
        }
    }
}
