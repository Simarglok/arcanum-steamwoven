using System.Reflection;
using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-MAGIC-5585 (ledger PF6; 0x4B2870, 0x4407C0): a missed shot or throw leaving a tile meets the living critters the session created on it as it meets a map NPC, each once, whether or not it has walked.
/// Each critter on the tile costs the crossing one stray roll, so the rolls of a crossing that strikes nothing count them. Synthetic rows on invented cells.
/// </summary>
[TestClass]
public sealed class CreatedCritterCrossing5585Tests
{
    private const int Map = 1;
    private static readonly CellCoord From = new(10, 10), Spot = new(10, 13), Next = new(10, 14), To = new(10, 18);

    // The host program as far as a crossing asks it; every other ask answers the default.
    public class CrossingLive : DispatchProxy
    {
        internal CreatedCritterLine5547Tests.World World = null!;
        internal AreaObjectRecord[] Rows = [];
        internal string? Companion;
        internal int ShownMap = Map;
        internal AreaObjectTargets? Targets;
        /// <summary>A companion that is no created critter: its row and the cell it stands on.</summary>
        internal (AreaObjectRecord Row, CellCoord Cell)? Follower;
        internal readonly Dictionary<AreaObjectKey, CellCoord> Walked = [];
        protected override object? Invoke(MethodInfo? method, object?[]? args) => method!.Name switch
        {
            "get_Session" => World.Session,
            "get_Map" => ShownMap,
            "get_Rows" => Rows,
            "LineOfFire" => World.Line(),
            "get_ObjectTargets" => Targets,
            "ScriptCodeOfCast" => args![0],
            "TakingDamageGoesOn" => Asks((string)args![0]!, (string?)args[1]),
            "IsCompanion" => Follower is { } follower && follower.Row.Key == (AreaObjectKey)args![0]! || Companion is { } led && World.Row(led).Key == (AreaObjectKey)args![0]!,
            "CompanionsAt" => Follower is { } follower ? follower.Cell == (CellCoord)args![0]! ? new[] { follower.Row } : [] : Companion is { } led && World.Cell(led) == (CellCoord)args![0]! ? new[] { World.Row(led) } : [],
            "LiveCell" => At((AreaObjectRecord)args![1]!),
            "NpcCell" => args![0] is AreaObjectRecord row ? Walked.TryGetValue(row.Key, out var walked) ? walked : new CellCoord((int)row.WorldX!.Value, (int)row.WorldY!.Value) : default,
            _ => method.ReturnType.IsValueType && method.ReturnType != typeof(void) ? Activator.CreateInstance(method.ReturnType) : null,
        };
        /// <summary>The victims whose taking-damage script was asked, with the attacker.</summary>
        internal readonly List<(string Victim, string? Attacker)> Asked = [];
        private object Asks(string victim, string? attacker) { Asked.Add((victim, attacker)); return true; }
        // Where a target that is there stands: a companion on its own cell, a created critter where its host has it, a map NPC where it walked.
        private CellCoord? At(AreaObjectRecord row) => row.Type is not (15 or 16) && Targets?.IsGone(World.Session, row.Key) == true ? null : Follower is { } led && led.Row.Key == row.Key ? led.Cell
            : row.Key.SourceSha256 == Arcanum.Data.Objects.CreatedObjectRows.Source ? World.Cell(AreaUseScriptHost.EntityId(row))
            : Walked.TryGetValue(row.Key, out var walked) ? walked : new((int)row.WorldX!.Value, (int)row.WorldY!.Value);
    }

    internal sealed class Shot : IDisposable
    {
        public readonly CreatedCritterLine5547Tests.World World = new();
        public readonly CrossingLive Live;
        private readonly AreaProjectileFlights _flights;
        public Shot()
        {
            var live = DispatchProxy.Create<IProjectileLive, CrossingLive>();
            Live = (CrossingLive)(object)live;
            Live.World = World;
            _flights = new(live);
        }

        public AreaProjectile Projectile(AreaObjectRecord? thrower = null, int map = Map) => new()
        {
            // An NPC's thrown item: its strike asks the host program for nothing.
            Shot = new(77), Owner = World.Session, Map = map, Target = AreaProjectileFlights.HeroRow, Destination = To, Art = null, Flight = ProjectileRules.Launch(From, To)!,
            State = new(false, false, 100), Thrower = thrower ?? AreaProjectileFlights.TrapShooterStandIn,
        };

        /// <summary>How many critters a shot leaving the tile meets: the stray rolls of the first crossing that strikes none; and whether a crossing before it struck one.</summary>
        public int Met(CellCoord tile, AreaObjectRecord? thrower = null)
        {
            for (var i = 0; i < 200; i++)
            {
                var projectile = Projectile(thrower);
                var before = Draws();
                if (_flights.CrossTile(projectile, new(tile, new(tile.X, tile.Y + 1), 1), World.Session, World.Line()) == ProjectileCrossResult.Flies) return (int)(Draws() - before);
                Assert.AreEqual(ProjectileStrikeKind.Stray, _flights.Ends[^1].Strike);
                Strays++;
            }
            throw new AssertFailedException("every crossing struck");
        }
        public int Strays { get; private set; }
        internal AreaProjectileFlights Flights => _flights;
        public Func<CellCoord, bool>? LineMap(int map) => _flights.LineMap(Projectile(map: map));
        // A roll of one value draws nothing.
        private long Draws() => World.Session.Roll("test.count", 1, 1).Roll!.Position;
        public void Dispose() => World.Dispose();
    }

    [TestMethod]
    public void A_created_critter_is_met_once_as_a_map_npc_is_before_during_and_after_its_first_step()
    {
        using var shot = new Shot();
        Assert.AreEqual(0, shot.Met(Spot), "an empty tile");
        shot.Live.Rows = [AreaAiHostRebindTests.NpcWith(new(new('c', 64), Map, AreaSourceKind.Mobile, 1, 5, 500, new('c', 64), 100), Spot, (1, 1))];
        Assert.AreEqual(1, shot.Met(Spot), "a map NPC");
        shot.Live.Rows = [];

        var critter = shot.World.Make(Spot);
        Assert.AreEqual((1, 0), (shot.Met(Spot), shot.Met(Next)));
        shot.World.Step(critter, Next);
        Assert.AreEqual((0, 1), (shot.Met(Spot), shot.Met(Next)));
        shot.World.Host.Movers.Settle(1000);
        Assert.AreEqual((0, 1), (shot.Met(Spot), shot.Met(Next)));

        for (var i = 0; i < 60; i++) shot.Met(Next);
        Assert.IsTrue(shot.Strays > 0, "one crossing in three strikes it");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void A_dead_one_and_one_whose_summon_ended_are_not_met(bool walked)
    {
        using var shot = new Shot();
        var at = walked ? Next : Spot;
        string[] made = [shot.World.Make(Spot), shot.World.Make(Spot)];
        if (walked) foreach (var critter in made) shot.World.Step(critter, Next);
        Assert.AreEqual(2, shot.Met(at));
        shot.World.Kill(made[0]);
        Assert.AreEqual(1, shot.Met(at), "the dead one lets it pass");
        Assert.AreEqual(GameSessionDisposition.Changed, shot.World.Session.DestroyCreatedObject(shot.World.Session.Version, made[1]).Disposition);
        Assert.AreEqual(0, shot.Met(at), "ended, before the host's sync");
        shot.World.Sync();
        Assert.AreEqual(0, shot.Met(at));
    }

    [TestMethod]
    public void One_in_the_party_is_met_once()
    {
        using var shot = new Shot();
        shot.Live.Companion = shot.World.Make(Spot);
        Assert.AreEqual(1, shot.Met(Spot));
    }

    [TestMethod]
    public void The_thrower_is_not_met_by_its_own_item_but_its_neighbour_is()
    {
        using var shot = new Shot();
        // The launch holds a row of its own reading: equal, not the same object.
        var thrower = shot.World.Row(shot.World.Make(Spot)) with { };
        Assert.AreEqual(0, shot.Met(Spot, thrower));
        shot.World.Make(Spot);
        Assert.AreEqual(1, shot.Met(Spot, thrower));
    }

    [TestMethod]
    public void A_flight_of_another_map_crosses_nothing_here()
    {
        using var shot = new Shot();
        shot.World.Make(Spot);
        Assert.IsNotNull(shot.LineMap(Map));
        Assert.IsNull(shot.LineMap(Map + 1), "the host gives the flight up");
        shot.Live.ShownMap = Map + 1;
        Assert.IsNull(shot.LineMap(Map), "the map changed under it");
    }
}
