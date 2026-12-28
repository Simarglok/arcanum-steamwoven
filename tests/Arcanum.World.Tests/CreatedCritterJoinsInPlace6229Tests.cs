using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// The join 0x45DE90 writes neither the location nor the rotation: a critter the session created joins on the cell the AI host walked it to, in the facing it was turned to, each time it joins
/// (ARC-WORLD-6229; a map NPC's join is <see cref="AreaCompanionTests"/>'). Synthetic rows on invented cells.
/// </summary>
[TestClass]
public sealed class CreatedCritterJoinsInPlace6229Tests
{
    private const int Map = 1;
    private static readonly CellCoord Spot = new(10, 13), Next = new(10, 14), Beside = new(12, 13);

    /// <summary>A created critter on <see cref="Spot"/> with the companion group the viewer builds of it.</summary>
    private sealed class Pet : IDisposable
    {
        private readonly CreatedCritterLine5547Tests.World _world = new();
        private readonly AreaCompanionTemplate _template;

        public Pet()
        {
            Entity = _world.Make(Spot);
            Assert.AreEqual(ResidencyStatus.Open, Session.OpenResidency(new(Map), []).Status);
            var npc = _world.Host.Scene.Npcs.Single(n => n.Entity == Entity);
            var (other, _) = AreaAiHostLookupTests.Group(npc.Row.Key, Session);
            _template = other.Companions.Single().Template with { Created = true, Home = new(Map), HomeWorld = Spot, HomeOrigin = _world.Grid.Chart.ToChart(new(Spot.X, Spot.Y)) };
        }

        public string Entity { get; }
        public GameSessionOwner Session => _world.Session;
        public NeighborDirection MapFacing => _template.MapFacing;

        /// <summary>The AI host's record of a step or a turn.</summary>
        public void Walks(CellCoord to, NeighborDirection facing) =>
            Assert.AreEqual(GameSessionDisposition.Changed, Session.RecordNpcPlace(Session.Version, new(Map), Entity, to, facing).Disposition);

        public AreaCompanionGroup Joins()
        {
            Assert.AreEqual(GameSessionDisposition.Changed, Session.ForceJoinParty(Session.Version, Entity).Disposition);
            return Group();
        }

        public AreaCompanionGroup Group() =>
            AreaCompanionGroup.Create([_template], AreaAiHostRebindTests.Sector(0, 0), _world.Grid.Chart, Session, new(Map), SimulationTime.At(0));

        public void Leaves(AreaCompanionGroup group)
        {
            Assert.AreEqual(GameSessionFailure.None, group.Record(Session));
            Assert.AreEqual(GameSessionDisposition.Changed, Session.LeaveParty(Session.Version, Entity, new PartyLeave(Force: true)).Disposition);
        }

        public void Follows(AreaCompanionGroup group, CellCoord to) =>
            Assert.IsTrue(group.Companions.Single().Grid.Relocate(_world.Grid.Chart.ToChart(new(to.X, to.Y))), "it follows");

        public void Stands(AreaCompanionGroup group, CellCoord cell, NeighborDirection facing, string when)
        {
            var companion = group.Companions.Single();
            var at = _world.Grid.Chart.ToWorld(companion.Grid.State.CommittedCell);
            Assert.AreEqual((cell, facing), (new CellCoord((int)at.X, (int)at.Y), companion.Facing), when);
            Assert.AreEqual(cell, Session.QueryObject(Entity)?.Cell, "the object directory, " + when);
            Residency(cell, when);
        }

        /// <summary>The residency of the open map stands it there too.</summary>
        public void Residency(CellCoord cell, string when) =>
            Assert.AreEqual(cell, Session.QueryResidents(new(Map)).Residents.Single(r => r.Entity == Entity).Cell, "the residency, " + when);

        public void Dispose() => _world.Dispose();
    }

    private static NeighborDirection Turned(Pet pet, int by) => (NeighborDirection)(((int)pet.MapFacing + by) % 8);

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void One_that_walked_or_turned_joins_on_that_cell_in_that_facing(bool walked)
    {
        using var pet = new Pet();
        var (at, facing) = (walked ? Next : Spot, Turned(pet, 3));
        pet.Walks(at, facing);
        pet.Stands(pet.Joins(), at, facing, "at the join");
        pet.Stands(pet.Group(), at, facing, "the group built again");
    }

    [TestMethod]
    public void One_that_never_moved_joins_as_it_was_made()
    {
        using var pet = new Pet();
        pet.Stands(pet.Joins(), Spot, pet.MapFacing, "at the join");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void One_that_joins_again_stands_where_it_walked_since(bool backToItsFirstTile)
    {
        using var pet = new Pet();
        pet.Walks(Next, Turned(pet, 3));
        var group = pet.Joins();
        pet.Follows(group, Beside);
        pet.Leaves(group);
        Assert.AreEqual(Beside, pet.Session.QueryNpcPlace(pet.Entity)?.World, "it left there");
        var (at, facing) = backToItsFirstTile ? (Spot, pet.MapFacing) : (Next, Turned(pet, 5));
        pet.Walks(at, facing);
        pet.Residency(at, "on its own");
        pet.Stands(pet.Joins(), at, facing, "at the second join");
    }

    [TestMethod]
    public void The_place_the_host_records_takes_the_companions_cell_away_for_a_created_critter_only()
    {
        using var pet = new Pet();
        pet.Leaves(pet.Joins());
        const string mapNpc = "oid:somebody";
        foreach (var entity in new[] { pet.Entity, mapNpc })
            Assert.AreNotEqual(GameSessionDisposition.Rejected,
                pet.Session.SetMapChange(pet.Session.Version, new(Map), AreaCompanionPlacement.Key(entity), AreaCompanionPlacement.Encode(Beside, NeighborDirection.XPlus)).Disposition);
        pet.Walks(Next, NeighborDirection.YPlus);
        Assert.AreEqual(GameSessionDisposition.Changed, pet.Session.RecordNpcPlace(pet.Session.Version, new(Map), mapNpc, Next, NeighborDirection.YPlus).Disposition);
        Assert.IsNull(pet.Session.QueryMapChange(new(Map), AreaCompanionPlacement.Key(pet.Entity)));
        Assert.IsNotNull(pet.Session.QueryMapChange(new(Map), AreaCompanionPlacement.Key(mapNpc)));
        Assert.AreEqual(GameSessionDisposition.NoChange, pet.Session.RecordNpcPlace(pet.Session.Version, new(Map), pet.Entity, Next, NeighborDirection.YPlus).Disposition, "the same place again");
    }
}
