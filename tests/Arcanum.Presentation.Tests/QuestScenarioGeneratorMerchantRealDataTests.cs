using Arcanum.Data.Combat;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Data.Characters;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in (<c>DAT_ROOT</c>, the game folder) replay of owner report 2026-12-27 20-17-42 (#6391): the generator of prototype 17139 in Shrouded Hills makes its herbalist, and the barter with the made critter shows the stock of the
/// chest the generator names. Counts only.
/// </summary>
[TestClass]
public sealed class QuestScenarioGeneratorMerchantRealDataTests
{
    private const int Herbalist = 17139;
    private static readonly CellCoord Beside = new(90216, 84110);

    [TestMethod, TestCategory("RealData")]
    public void The_generator_made_herbalist_offers_the_stock_of_her_chest()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required."); return; }
        using var world = QuestWorld.Open(root, "Arcanum1-024-fixed", Beside);
        world.StartAi();
        SessionCreatedObject? made = null;
        for (var second = 0; second < 60 && made is null; second++)
        {
            world.Frames(20);
            made = world.Session.QueryCreatedObjects(new(world.MapNumber)).FirstOrDefault(o => o.Kind == SessionCreatedKind.Critter && o.Prototype == Herbalist);
        }
        Assert.IsNotNull(made, "the generator made its critter");
        world.Frames(1);
        var data = AreaBarterData.Load(Path.Combine(root, "modules", "Arcanum.dat")).Data!;
        var row = world.Inventory.Resolver.Resolve(made.Entity).Record!.Row;
        var merchant = AreaBarterMerchant.From(made.Entity, "merchant", CombatFieldReader.Read(row).Fields!, data, world.Session)!
            .WithSubstitute(world.Inventory.Substitute(world.Session, made.Entity), world.Inventory.HolderCell(world.Session, made.Entity)!.Value, data);
        Assert.IsNotNull(merchant.Container);
        var chest = world.Session.QueryMapHolder(new(world.MapNumber), merchant.Container)!.Items;
        var barter = new AreaBarter(world.Session, world.Inventory, data, merchant, () => 50, _ => true, (entity, _) => entity);
        var before = barter.View().MerchantGold;
        Assert.AreEqual(GameSessionFailure.None, barter.Open()!.Failure);
        var view = barter.View();
        Console.WriteLine($"chest={chest.Count} wares={view.Wares.Count} gold={before}->{view.MerchantGold} buys={merchant.ContainerBuyList!.Status}");
        Assert.AreEqual((27, 1143, InventorySourceBuyStatus.Listed), (view.Wares.Count, view.MerchantGold - before, merchant.ContainerBuyList.Status));
    }
}
