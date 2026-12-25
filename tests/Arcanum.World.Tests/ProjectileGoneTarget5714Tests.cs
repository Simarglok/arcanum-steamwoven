using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-MAGIC-5714 (ledger PF16; 0x4B2870, 0x4B4390): a shot decided a hit whose target is switched off or destroyed while it flies. Original strikes a switched-off one and ends without damage on a destroyed one;
/// Steamwoven lets the shot fly on; both alike for a companion, a map NPC and a created critter. Synthetic rows on invented cells.
/// </summary>
[TestClass]
public sealed class ProjectileGoneTarget5714Tests
{
    public enum Kind { Companion, VisitingCompanion, MapNpc, Created }
    private const int Map = 1, OtherMap = 9, FlagsSlot = 18, Off = 0x2;
    private static readonly CellCoord From = new(10, 10), Spot = new(10, 13), Next = new(10, 14), Near = new(10, 12);

    private sealed class Flight : IDisposable
    {
        public readonly CreatedCritterCrossing5585Tests.Shot Shot = new();
        public readonly AreaObjectRecord Row;
        public readonly string Entity;
        private readonly AreaProjectileFlights _flights;
        private readonly AreaProjectile _projectile;
        private readonly int _home;

        public Flight(Kind kind, RuleMode mode)
        {
            Session.SelectRules(mode);
            _home = kind == Kind.VisitingCompanion ? OtherMap : Map;
            if (kind == Kind.Created) Row = Shot.World.Row(Shot.World.Make(Spot));
            else
            {
                var row = AreaAiHostRebindTests.NpcWith(new(new('c', 64), _home, AreaSourceKind.Mobile, 1, 5, 500, new('d', 64), 100), Spot, (1, 1));
                Row = row with { EffectiveFields = [.. row.EffectiveFields.Select(f => f.Slot == FlagsSlot ? f with { Number = 0 } : f)] };
                if (kind != Kind.VisitingCompanion) Shot.Live.Rows = [Row];
                Shot.Live.Targets = new(Map, Shot.Live.Rows, new Dictionary<AreaObjectKey, (string, SessionOpenableBaseline)>(), null);
                if (kind != Kind.MapNpc) Shot.Live.Follower = (Row, Spot);
            }
            Entity = AreaUseScriptHost.EntityId(Row);
            _flights = Shot.Flights;
            _projectile = new()
            {
                Shot = new(77), Owner = Session, Map = Map, Target = Row, Destination = Spot, Art = null, Flight = ProjectileRules.Launch(From, Spot)!,
                State = new(true, false, 100), Thrower = AreaProjectileFlights.TrapShooterStandIn,
            };
        }

        private GameSessionOwner Session => Shot.World.Session;
        /// <summary>What the shot does on leaving the tile: null when it flies on, else the strike and whether it ended on a destroyed target (which is named by its entity; the strike of an NPC's thrown item names the row).</summary>
        public (ProjectileStrikeKind Strike, bool NoDamage)? Leaves(CellCoord tile) =>
            _flights.CrossTile(_projectile, new(tile, new(tile.X, tile.Y + 1), 1), Session, Shot.World.Line()) == ProjectileCrossResult.Flies ? null
                : (_flights.Ends[^1].Strike, _flights.Ends[^1].Struck == Entity);

        public void SwitchOff() => Assert.AreEqual(GameSessionDisposition.Changed,
            Session.WriteObjectFlag(Session.Version, Entity, SessionObjectFlagField.Object, Off, true, dataHas: false).Disposition);
        public void Destroy() => Assert.AreEqual(GameSessionDisposition.Changed, (SessionCreatedObject.KindOf(Entity) == SessionCreatedKind.Critter
            ? Session.DestroyCreatedObject(Session.Version, Entity).Disposition
            : Session.ApplyChanges(Session.Version, null, [new(new(_home), MapChangeKey.ForEntity(Entity, AreaUseScriptHost.DestroyedProperty), 1)]).Disposition));
        public void Move(CellCoord to)
        {
            if (SessionCreatedObject.KindOf(Entity) == SessionCreatedKind.Critter) Shot.World.Step(Entity, to);
            else { Shot.Live.Walked[Row.Key] = to; if (Shot.Live.Follower is not null) Shot.Live.Follower = (Row, to); }
        }
        public void SendAway() => Assert.AreEqual(GameSessionDisposition.Changed,
            Session.ApplyChanges(Session.Version, null, [new(new(Map), AreaCompanionPlacement.MapKey(Entity), OtherMap)]).Disposition);
        public void Dispose() => Shot.Dispose();
    }

    public static IEnumerable<object[]> Every => from kind in Enum.GetValues<Kind>() from mode in Enum.GetValues<RuleMode>() select new object[] { kind, mode };

    [TestMethod]
    [DynamicData(nameof(Every))]
    public void A_target_that_is_there_is_struck_and_one_that_stepped_aside_is_not(Kind kind, RuleMode mode)
    {
        using var stays = new Flight(kind, mode);
        Assert.AreEqual((ProjectileStrikeKind.Target, false), stays.Leaves(Spot));
        using var moves = new Flight(kind, mode);
        moves.Move(Next);
        Assert.IsNull(moves.Leaves(Spot));
    }

    [TestMethod]
    [DynamicData(nameof(Every))]
    public void A_target_switched_off_in_flight_is_struck_in_original_only(Kind kind, RuleMode mode)
    {
        using var flight = new Flight(kind, mode);
        Assert.IsNull(flight.Leaves(new(10, 12)));
        flight.SwitchOff();
        Assert.AreEqual(mode == RuleMode.Original ? (ProjectileStrikeKind.Target, false) : null, flight.Leaves(Spot));
    }

    [TestMethod]
    [DynamicData(nameof(Every))]
    public void A_target_destroyed_in_flight_ends_the_shot_without_damage_in_original_only(Kind kind, RuleMode mode)
    {
        using var flight = new Flight(kind, mode);
        // It walked before it was destroyed: the original's record keeps that location, while our host may forget it.
        flight.Move(Near);
        Assert.IsNull(flight.Leaves(new(10, 11)));
        flight.Destroy();
        if (kind == Kind.Created) flight.Shot.World.Sync();
        flight.Shot.Live.Walked.Clear();
        Assert.AreEqual(mode == RuleMode.Original ? (ProjectileStrikeKind.Target, true) : null, flight.Leaves(Near));
    }

    [TestMethod]
    [DataRow(RuleMode.Steamwoven, false)]
    [DataRow(RuleMode.Original, false)]
    [DataRow(RuleMode.Original, true)]
    public void A_map_npc_sent_to_another_map_in_flight_is_not_struck(RuleMode mode, bool off)
    {
        using var flight = new Flight(Kind.MapNpc, mode);
        if (off) flight.SwitchOff();
        flight.SendAway();
        Assert.IsNull(flight.Leaves(Spot));
    }
}
