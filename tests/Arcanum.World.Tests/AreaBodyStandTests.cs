using Arcanum.Data.Area;
using Arcanum.Simulation.Movement;
using Arcanum.World;

namespace Arcanum.World.Tests;

// ARC-UI-5699 (ledger TB12): the one place a body, its eye candy and its floating text share.
[TestClass]
public sealed class AreaBodyStandTests
{
    [TestMethod]
    public void ABodyThatNeverMovedHasNoPlaceOfItsOwn() => Assert.IsNull(AreaBodyStand.Moved("npc", null, new AreaAiMovers(), 0));

    [TestMethod]
    public void AStandingOffsetIsThePlace()
    {
        var movers = new AreaAiMovers();
        movers.Restore("npc", AreaCompositionFixture.Body(0).Key, new(5, 5), new CellCoord(6, 5), NeighborDirection.XPlus, (8, -5), rest: (-20, 11));
        Assert.AreEqual((6L, 5L, -20, 11, (-20, 11)), AreaBodyStand.Moved("npc", null, movers, 0));
    }

    [TestMethod]
    public void TheMapOffsetIsThatOfFieldsThreeAndFour()
    {
        AreaFieldValue Field(int slot, long? value, AreaPresence presence = AreaPresence.Value) => new(slot, presence, AreaValueOrigin.Prototype, value, [], null);
        var body = AreaCompositionFixture.Body(0);
        Assert.AreEqual((8, -5), AreaBodyStand.MapOffset(body with { EffectiveFields = [Field(0, 7), Field(2, 8), Field(3, -5)] }));
        Assert.AreEqual((0, 0), AreaBodyStand.MapOffset(body with { EffectiveFields = [Field(2, long.MaxValue), Field(4, 9)] }));
    }

    [TestMethod]
    public void AskingForAWalkingBodyAllocatesNothing()
    {
        var movers = new AreaAiMovers();
        movers.Step("npc", AreaCompositionFixture.Body(0).Key, new(5, 5), new(6, 5), 1000, 500, mapOffset: (8, -5));
        _ = AreaBodyStand.Moved("npc", null, movers, 1100);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var now = 1000L; now < 1500; now++) _ = AreaBodyStand.Moved("npc", null, movers, now);
        Assert.AreEqual(before, GC.GetAllocatedBytesForCurrentThread());
    }
}
