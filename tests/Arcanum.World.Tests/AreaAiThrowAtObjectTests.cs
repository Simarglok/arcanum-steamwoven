using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Skills;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>ARC-COMBAT-6465 (ledger R6465-7): an NPC's thrown weapon hits the door or wall that stops its line of fire without a roll, strikes it where the flight meets it and lands there.</summary>
public sealed partial class AreaAiThrowTests
{
    // A wall is an edge piece of the blocker's tile, any other object stands on it.
    private sealed class ThingLine(AreaObjectRecord thing) : ILineOfFireMap<AreaObjectRecord>
    {
        private readonly Line _tiles = new(thing);
        public bool Contains(CellCoord tile) => _tiles.Contains(tile);
        public CellCoord? Step(CellCoord from, int rotation) => _tiles.Step(from, rotation);
        public IEnumerable<LineOfFirePiece<AreaObjectRecord>> Edge(CellCoord tile, int edge) => thing.Type == 0 && tile == VictimCell ? [new(thing, LineOfFirePieceKind.Solid, 0)] : [];
        public IEnumerable<LineOfFireObject<AreaObjectRecord>> Objects(CellCoord tile) => thing.Type != 0 ? _tiles.Objects(tile) : [];
    }

    private static AreaObjectRecord Thing(int type) => new(Key(7), 0, type, 9999, "p", "p", "r", "s", AreaScope.Core, null, VictimCell.X, VictimCell.Y,
        Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [], [], true, true, true);

    private static AreaObjectAttackTarget? ChestOf(AreaObjectRecord row) => row.Type != 2 ? null : new("sector:1:7", row, DamageableObjectKind.Container,
        new SessionObjectTarget(new SessionMapId(1), "sector:1:7", new SessionObjectBaseline
        {
            Kind = DamageableObjectKind.Container, Points = 60, Material = ObjectMaterial.Cloth, Cell = VictimCell,
            Openable = new SessionOpenableBaseline(Arcanum.Simulation.Locks.OpenableKind.Container, 0, 0, 0),
        }), null, null, null);

    [TestMethod]
    [DataRow(2)]
    [DataRow(0)]
    public void A_dagger_whose_line_a_chest_or_a_wall_stops_hits_it_without_a_roll(int type)
    {
        var row = Thing(type);
        for (ulong seed = 1; seed <= 25; seed++)
        {
            var launched = new List<(SessionShot Shot, CellCoord To, AreaObjectRecord? Thing)>();
            var (session, host, npc, dagger) = Open(seed: seed, lineOf: () => new ThingLine(row), objectTarget: ChestOf, launchAt: (_, shot, _, to, thing) => { launched.Add((shot, to, thing)); return true; });
            using var owned = session;
            Assert.IsTrue(host.ThrowItem(npc, dagger, HeroCell), host.TraceOf(npc)?.Throw);
            var thrown = host.DrainNotices().Single(n => n.Kind == AreaAiNoticeKind.Throw);
            Assert.AreEqual((AttackOutcome.Hit, (SkillCheck?)null), (thrown.Throw!.Attack!.Resolution!.Outcome, thrown.Throw.Attack.Resolution.AttackCheck));
            Assert.IsNull(thrown.Target, "no critter is struck");
            Assert.AreEqual((HeroCell, row), (launched.Single().To, launched[0].Thing), "the flight keeps the throw's tile and strikes the object on the way");
            var landed = host.LandShotOnObject(npc, launched[0].Shot, ChestOf(row), wall: type == 0, wallRow: row);
            Assert.AreEqual((GameSessionFailure.None, type == 2), (landed!.Failure, landed.Object is not null), "a wall takes nothing");
            Assert.AreEqual(GameSessionDisposition.Changed, session.LandThrownItem(session.Version, launched[0].Shot, VictimCell).Disposition);
        }
    }

    [TestMethod]
    public void A_dagger_the_host_cannot_fly_strikes_the_chest_at_once_and_lies_on_its_tile()
    {
        var (session, host, npc, dagger) = Open(lineOf: () => new ThingLine(Thing(2)), objectTarget: ChestOf, launchAt: (_, _, _, _, _) => false);
        using var owned = session;
        Assert.IsTrue(host.ThrowItem(npc, dagger, HeroCell), host.TraceOf(npc)?.Throw);
        Assert.IsTrue(session.QueryObject(ChestOf(Thing(2))!.Object!).Damage > 0, host.TraceOf(npc)?.Hit);
        Assert.AreEqual(0, session.QueryShotsInFlight().Count);
        Assert.AreEqual(VictimCell, session.QueryMapInventory(new SessionMapId(1))!.Ground.Single(ground => ground.Item.Entity == dagger).Cell);
    }

    [TestMethod]
    public void A_throw_past_an_object_the_host_cannot_damage_rolls_at_the_tile()
    {
        var (session, host, npc, dagger) = Open(lineOf: () => new ThingLine(Thing(2)), objectTarget: _ => null, launchAt: (_, _, _, _, thing) => { Assert.IsNull(thing); return true; });
        using var owned = session;
        Assert.IsTrue(host.ThrowItem(npc, dagger, HeroCell));
        Assert.IsNotNull(host.DrainNotices().Single(n => n.Kind == AreaAiNoticeKind.Throw).Throw!.Attack!.Resolution!.AttackCheck);
    }
}
