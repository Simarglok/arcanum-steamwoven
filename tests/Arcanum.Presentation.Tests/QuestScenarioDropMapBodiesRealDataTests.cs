using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in scenario of issue 6461 (<c>DAT_ROOT</c>, the game folder; ledger DC2, DC7): on the main map a townsman its AI walked, and a companion that followed the hero, each die off their map row. The drop map has the body on the tile
/// it lies on and not on its row's, and the gate lets a path end there. Ids and cells only.
/// </summary>
[TestClass]
public sealed class QuestScenarioDropMapBodiesRealDataTests
{
    private const int Virgil = 1324;

    private static QuestWorld? Open(CellCoord start)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is { Length: > 0 } root) return QuestWorld.Open(root, QuestScenarioWindowWalkRealDataTests.Map, start);
        Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass.");
        return null;
    }

    private static void Kill(QuestWorld world, string entity) =>
        Assert.AreEqual(GameSessionDisposition.Changed, world.Session.Kill(world.Session.Version, world.Combat.Build(world.Session, entity).Combat!.Target).Disposition);

    private static void Lies(QuestWorld world, CellCoord body, CellCoord row, string when)
    {
        var map = world.DropMap();
        Assert.IsTrue(map.HasCritter(body), $"the body is on its tile {when}");
        Assert.IsFalse(map.HasCritter(row), $"its row's tile is free {when}");
        var beside = Enumerable.Range(0, 8).Select(rotation => map.Step(body, rotation)).First(cell => cell is { } from && map.Path(body, from, DropOwner.Npc) != DropPath.None)!.Value;
        Assert.AreNotEqual(DropPath.None, map.Path(beside, body, DropOwner.Npc), $"the gate lets a path end on it {when}");
    }

    [TestMethod, TestCategory("RealData")]
    public void A_townsman_that_walked_and_died_is_on_the_tile_it_lies_on()
    {
        if (Open(new(90226, 84176)) is not { } opened) return;
        using var world = opened;
        world.StartAi();
        AreaAiMover? Walked() => world.Ai.Movers.All.Where(m => m.From is null && m.Cell != m.Origin && !world.Ai.MoverDead(m.Entity) && !world.DropMap().HasCritter(m.Origin)
            && world.Ai.CrittersOn(m.Cell).Count == 1).OrderBy(m => m.Entity, StringComparer.Ordinal).FirstOrDefault();
        for (var frame = 0; frame < 6000 && Walked() is null; frame += 20) world.Frames(20);
        var walker = Walked() ?? throw new AssertFailedException("an NPC of the town walked off its row's tile");
        Kill(world, walker.Entity);
        Console.WriteLine($"npc={walker.Entity[..12]} row={walker.Origin} body={walker.Cell}");
        Lies(world, walker.Cell, walker.Origin, "after its death");
        world.SaveAndLoad();
        Lies(world, walker.Cell, walker.Origin, "after a save and a load");
    }

    [TestMethod, TestCategory("RealData")]
    public void A_companion_that_followed_and_died_on_its_own_map_is_on_the_tile_it_lies_on()
    {
        if (Open(new(checked((int)QuestScenarioWindowWalkRealDataTests.Start.X), checked((int)QuestScenarioWindowWalkRealDataTests.Start.Y))) is not { } opened) return;
        using var world = opened;
        var entity = world.JoinSpeaker(Virgil);
        world.StartAi();
        world.NpcsAct = false;
        var route = AreaMapWalk.Plan(world.Launch, QuestScenarioWindowWalkRealDataTests.Start, QuestScenarioWindowWalkRealDataTests.SampleGoal, CancellationToken.None);
        world.WalkTo(new(checked((int)route.Cells[16].X), checked((int)route.Cells[16].Y)));
        AreaCompanion Member() => world.Group()!.Companions.Single(c => c.Entity == entity);
        for (var frame = 0; frame < 600 && Member().Grid.State.Phase != MovementPhase.Settled; frame++) world.Frames(1);
        var at = world.Chart.ToWorld(Member().Grid.State.CommittedCell);
        var (stands, row) = (new CellCoord(checked((int)at.X), checked((int)at.Y)), Member().Template.HomeWorld);
        Assert.AreNotEqual(row, stands, "it followed the hero");
        Kill(world, entity);
        world.BindFollowers();
        Assert.IsFalse(world.Group()!.Companions.Any(c => c.Entity == entity));
        Console.WriteLine($"companion row={row} body={stands} ai={world.Ai.Tile(entity)}");
        Lies(world, stands, row, "after its death");
        world.SaveAndLoad();
        world.BindFollowers();
        Lies(world, stands, row, "after a save and a load");
    }
}
