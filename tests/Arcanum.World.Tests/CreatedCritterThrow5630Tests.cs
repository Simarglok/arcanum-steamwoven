using System.Reflection;
using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-MAGIC-5630 (ledger TT6, TW11; 0x54ED30, 0x42AB90, 0x4B3C00): the hero's throw pressed on a critter the session created is a throw at that critter, as at a map NPC, whether or not it has walked;
/// a dead or destroyed one is not named, and a press on its tile names nobody. Synthetic rows on invented cells.
/// </summary>
[TestClass]
public sealed class CreatedCritterThrow5630Tests
{
    private const int Map = 1;
    private static readonly CellCoord From = new(10, 10), Spot = new(10, 13), Next = new(10, 14);

    // The host program as far as the naming asks it; every other ask answers the default.
    public class ThrowLive : DispatchProxy
    {
        internal CreatedCritterLine5547Tests.World World = null!;
        internal AreaObjectRecord[] Rows = [];
        internal string? Companion;
        internal int ShownMap = Map;
        protected override object? Invoke(MethodInfo? method, object?[]? args) => method!.Name switch
        {
            "get_Session" => World.Session,
            "get_Map" => ShownMap,
            "get_Rows" => Rows,
            "get_Combat" => World.Fixture.Combat,
            "HeroLineOfFire" => World.Line(),
            "IsCompanion" => Companion is { } led && World.Row(led).Key == (AreaObjectKey)args![0]!,
            // The hosts' test of a gone object asks the map's rows only (AreaObjectTargets.IsGone).
            "LiveCell" => World.Cell(AreaUseScriptHost.EntityId((AreaObjectRecord)args![1]!)),
            "CompanionsAt" => Array.Empty<AreaObjectRecord>(),
            "CritterDead" => AreaPcOverlay.CritterDead(World.Fixture.Combat, World.Session, (int)args![1]!, ((AreaObjectRecord)args[2]!).Key),
            _ => method.ReturnType.IsValueType && method.ReturnType != typeof(void) ? Activator.CreateInstance(method.ReturnType) : null,
        };
    }

    private sealed class Throw : IDisposable
    {
        public readonly CreatedCritterLine5547Tests.World World = new();
        public readonly ThrowLive Live;
        private readonly AreaProjectileFlights _flights;
        public Throw()
        {
            var live = DispatchProxy.Create<IProjectileLive, ThrowLive>();
            Live = (ThrowLive)(object)live;
            Live.World = World;
            _flights = new(live);
        }

        public (AreaCombatTarget? Target, bool Companion)? Struck(CellCoord tile, AreaObjectKey? pressed) => _flights.HeroThrowStruck(World.Session, From, tile, pressed);
        public string? Named(CellCoord tile, AreaObjectKey? pressed) => Struck(tile, pressed)?.Target?.Entity;
        /// <summary>The strike of a hit's flight at the critter as it leaves the tile; null when it flies on. An NPC's thrown item: its strike asks the host program for nothing.</summary>
        public ProjectileStrikeKind? Lands(AreaObjectRecord target, CellCoord at)
        {
            var projectile = new AreaProjectile
            {
                Shot = new(77), Owner = World.Session, Map = Map, Target = target, Destination = at, Art = null, Flight = ProjectileRules.Launch(From, at)!,
                State = new(true, false, 100), Thrower = AreaProjectileFlights.TrapShooterStandIn,
            };
            return _flights.CrossTile(projectile, new(at, new(at.X, at.Y + 1), 1), World.Session, World.Line()) == ProjectileCrossResult.Flies ? null : _flights.Ends[^1].Strike;
        }
        public AreaObjectRecord? Pressed(AreaObjectKey key) => _flights.PressedRow(World.Session, key);
        public void Dispose() => World.Dispose();
    }

    [TestMethod]
    public void A_throw_pressed_on_a_created_critter_names_it_as_one_on_a_map_npc_does()
    {
        using var thrown = new Throw();
        var npc = thrown.World.Fixture.RowA;
        thrown.Live.Rows = [npc];
        Assert.AreEqual(thrown.World.Fixture.A, thrown.Named(Spot, npc.Key), "a map NPC");

        var critter = thrown.World.Make(Spot);
        var key = thrown.World.Row(critter).Key;
        Assert.AreEqual(critter, thrown.Named(Spot, key));
        Assert.IsNotNull(thrown.Struck(Spot, key)!.Value.Target!.Build.Combat, "the throw rolls against its values");
        Assert.IsNull(thrown.Struck(Spot, null), "a press on its tile names nobody");
    }

    [TestMethod]
    public void It_is_named_during_and_after_its_first_step()
    {
        using var thrown = new Throw();
        var critter = thrown.World.Make(Spot);
        var key = thrown.World.Row(critter).Key;
        thrown.World.Step(critter, Next);
        Assert.AreEqual(critter, thrown.Named(Next, key));
        thrown.World.Host.Movers.Settle(1000);
        Assert.AreEqual(critter, thrown.Named(Next, key));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void A_dead_one_and_a_destroyed_one_are_not_named(bool walked)
    {
        using var thrown = new Throw();
        var at = walked ? Next : Spot;
        string[] made = [thrown.World.Make(Spot), thrown.World.Make(Spot)];
        if (walked) foreach (var critter in made) thrown.World.Step(critter, Next);
        AreaObjectKey dead = thrown.World.Row(made[0]).Key, ended = thrown.World.Row(made[1]).Key;
        Assert.AreEqual((made[0], made[1]), (thrown.Named(at, dead), thrown.Named(at, ended)));

        thrown.World.Kill(made[0]);
        Assert.IsNull(thrown.Struck(at, dead));
        Assert.IsNotNull(thrown.Pressed(dead), "its body is still what the press is on");

        Assert.AreEqual(GameSessionDisposition.Changed, thrown.World.Session.DestroyCreatedObject(thrown.World.Session.Version, made[1]).Disposition);
        Assert.AreEqual((null, null), (thrown.Struck(at, ended), thrown.Pressed(ended)), "ended, before the host's sync");
        thrown.World.Sync();
        Assert.AreEqual((null, null), (thrown.Struck(at, ended), thrown.Pressed(ended)));
    }

    [TestMethod]
    public void One_in_the_party_is_refused_as_a_companion_and_one_of_another_map_is_not_named()
    {
        using var thrown = new Throw();
        var critter = thrown.World.Make(Spot);
        var key = thrown.World.Row(critter).Key;
        thrown.Live.Companion = critter;
        Assert.AreEqual((null, true), thrown.Struck(Spot, key));
        thrown.Live.Companion = null;
        thrown.Live.ShownMap = Map + 1;
        Assert.IsNull(thrown.Struck(Spot, key));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void A_hit_in_flight_strikes_it_and_not_one_destroyed_meanwhile(bool walked)
    {
        using var thrown = new Throw();
        var at = walked ? Next : Spot;
        var critter = thrown.World.Make(Spot);
        if (walked) thrown.World.Step(critter, Next);
        var row = thrown.World.Row(critter);
        Assert.AreEqual(ProjectileStrikeKind.Target, thrown.Lands(row, at));
        Assert.AreEqual(GameSessionDisposition.Changed, thrown.World.Session.DestroyCreatedObject(thrown.World.Session.Version, critter).Disposition);
        Assert.AreNotEqual(ProjectileStrikeKind.Target, thrown.Lands(row, at), "before the host's sync");
    }
}
