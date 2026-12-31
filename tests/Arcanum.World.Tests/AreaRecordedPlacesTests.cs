using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>What a load is told of the creatures that walked: their places on every map, without those the party holds.</summary>
[TestClass]
public sealed class AreaRecordedPlacesTests
{
    [TestMethod]
    public void A_load_is_told_where_the_walked_npcs_stand_and_nothing_of_the_party_or_of_an_earlier_load()
    {
        using var session = ConversationSessionFixture.Create();
        var (home, other) = (new SessionMapId(1), new SessionMapId(2));
        foreach (var (entity, map, x) in new[] { ("oid:walker", home, 700), ("oid:led", home, 701), ("oid:elsewhere", other, 702) })
            Assert.AreEqual(GameSessionDisposition.Changed, session.RecordNpcPlace(session.Version, map, entity, new(x, 80), NeighborDirection.XPlus).Disposition, entity);
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, "oid:led").Disposition);

        var told = AreaRecordedPlaces.For(new TerrainViewerArguments(TerrainViewerMode.Area, "m", "r", "s", null, null, null, null, null, null), session);
        CollectionAssert.AreEquivalent(new Arcanum.Data.Area.AreaObjectPlace[] { new(1, "walker", 700, 80), new(2, "elsewhere", 702, 80) }, told.AreaMapPlaces!.ToArray());
        Assert.AreSame(session.Rules.Data, told.DataRules);
        CollectionAssert.AreEqual(told.AreaMapPlaces!.ToArray(), AreaRecordedPlaces.Of(session.Capture()).ToArray(), "a save says the same before it is restored");
        CollectionAssert.AreEqual(told.AreaMapPlaces!.ToArray(), AreaRecordedPlaces.For(told, null, told.AreaMapPlaces).AreaMapPlaces!.ToArray(), "a scene opened for a save is told the save's");

        var plain = AreaRecordedPlaces.For(told, null);
        Assert.IsNull(plain.AreaMapPlaces); Assert.IsNull(plain.DataRules);
    }
}
