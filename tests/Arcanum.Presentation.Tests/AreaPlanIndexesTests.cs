using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Arcanum.World.Tests;
using static Arcanum.World.Tests.AreaCompositionFixture;

namespace Arcanum.Presentation.Tests;

[TestClass]
public sealed class AreaPlanIndexesTests
{
    // ARC-RENDER-5115: the worker-built indexes are the ones the publication would build, handed over once.
    [TestMethod]
    public void PreparedIndexesAreTakenOnceAndMatchTheOnesBuiltAtPublication()
    {
        foreach (var item in Cases)
        {
            var plan = Create(item).Plan;
            AreaPlanIndexes.Prepare(plan); AreaPlanIndexes.Prepare(plan);
            var prepared = AreaPlanIndexes.For(plan);
            var built = AreaPlanIndexes.Build(plan);
            Assert.AreNotSame(prepared, AreaPlanIndexes.For(plan), item.Name); // handed over once; a second publication builds its own
            CollectionAssert.AreEqual(built.Flat, prepared.Flat, item.Name);
            Assert.AreEqual(built.FlatIndex.Count, prepared.FlatIndex.Count, item.Name);
            Assert.AreEqual(built.BodyIndex.CellCount, prepared.BodyIndex.CellCount, item.Name);
            CollectionAssert.AreEqual(built.FlatIndex.Candidates(-1e9, -1e9, 1e9, 1e9).ToArray(), prepared.FlatIndex.Candidates(-1e9, -1e9, 1e9, 1e9).ToArray(), item.Name);
            CollectionAssert.AreEqual(built.BodyIndex.Candidates(-1e9, -1e9, 1e9, 1e9).ToArray(), prepared.BodyIndex.Candidates(-1e9, -1e9, 1e9, 1e9).ToArray(), item.Name);
        }
    }

    // A window move re-spawns the plan after the load: the prepared indexes still serve it (same commands, same chart origin).
    [TestMethod]
    public void PreparedIndexesServeTheRespawnedPlanOfAWindowMove()
    {
        var plan = Create(Cases[0]).Plan;
        AreaPlanIndexes.Prepare(plan);
        var moved = plan.WithSpawn(new Arcanum.Simulation.Movement.CellCoord(3, 5));
        var taken = AreaPlanIndexes.For(moved);
        CollectionAssert.AreEqual(AreaPlanIndexes.Build(moved).Flat, taken.Flat);
        Assert.AreNotSame(taken, AreaPlanIndexes.For(moved)); // taken once
    }
}
