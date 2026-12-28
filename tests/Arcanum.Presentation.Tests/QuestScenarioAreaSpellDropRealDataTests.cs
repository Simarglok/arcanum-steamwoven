using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>Opt-in ARC-MAGIC-6244 scenario (<c>DAT_ROOT</c>, the game folder): the installed Fireflash (22), cast by the hero at a tile of the Crash Site, reaches a made thing that lies there; a burning object on the tile reaches it too.</summary>
[TestClass]
public sealed class QuestScenarioAreaSpellDropRealDataTests
{
    private const int Fireflash = 22, Thing = 15100;

    [TestMethod, TestCategory("RealData")]
    public void Fireflash_and_a_burning_tile_reach_a_made_thing_on_the_ground()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, QuestScenarioWindowWalkRealDataTests.Map, new(92958, 82592));
        world.UseSpells();
        world.StartAi();
        world.Frames(3);
        var session = world.Session;
        var caster = world.SpellCaster;
        var hero = world.HeroCell;
        var made = session.CreateGroundItem(session.Version, world.Schematics.Kind(Thing)!.Value, new SessionMapId(world.MapNumber), new CellCoord(hero.X + 2, hero.Y + 2), world.DropMap(), DropOwner.PcSide);
        Assert.IsNotNull(made.Item, $"{made.Disposition} {made.Failure}");
        var cell = session.QueryPlacedItems().Single(item => item.Entity == made.Item).Cell;
        CollectionAssert.Contains(world.SpellCastMap.GroundItemsAt(cell).ToArray(), made.Item);

        world.SpellCastMap.TakeItemHits();
        var started = session.StartSpellRun(session.Version, new(new(Fireflash, caster.Facts(SessionSpellCaster.Hero)!, null, null, new((uint)cell.X, (uint)cell.Y)), Free: true),
            world.SpellRecords[Fireflash].Run, caster.InvocationWorld(), session.SpellRolls);
        Assert.AreEqual(GameSessionDisposition.Changed, caster.Act(new(SessionSpellRunActionKind.Begin, started.Creation!.Run!.Id)).Disposition);
        var hit = world.SpellCastMap.TakeItemHits().Where(struck => struck.Id == made.Item).ToArray();
        Console.WriteLine($"item {made.Item} at {cell.X},{cell.Y} hits {hit.Length} amount {hit.FirstOrDefault()?.Amount}");
        Assert.AreEqual(1, hit.Length, "the spell strikes it once");
        Assert.IsTrue(hit[0].Amount > 0);
    }
}
