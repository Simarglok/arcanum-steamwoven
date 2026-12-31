using Arcanum.Data.Area;
using Arcanum.Data.Objects;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Clock;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Residency;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// Ledger R6846-1 to R6846-3 (0x4AD200, 0x43E770, 0x444270; issue 6846): the forced step that sends an NPC to its place in a sector that is not loaded loads that sector, so the NPC goes on ticking, an encounter creature is not
/// destroyed, and the others of that sector get their first tick. Synthetic rows on a map of 8 × 8 sectors.
/// </summary>
[TestClass]
public sealed class SentHomeSector6846Tests
{
    private const int Map = AreaAiHostRebindTests.Map;
    private static readonly CellCoord Led = new(20, 40), Home = new(330, 10), Neighbour = new(340, 20);

    private sealed class OpenMap : IDropMap
    {
        public CellCoord? Step(CellCoord from, int rotation) => from;
        public DropPath Path(CellCoord from, CellCoord to, DropOwner owner) => DropPath.None;
        public bool HasCritter(CellCoord cell) => false;
    }

    private static bool? Loaded(AreaAiHostRebindTests.Fixture f, CellCoord cell) => f.Session.QuerySectorLoaded(new(Map), ResidentSector.Of(cell));

    private static IReadOnlyList<SessionAiTickFiring> Pass(AreaAiHostRebindTests.Fixture f, AreaAiHost host, long ms)
    {
        Assert.AreEqual(ClockMutationDisposition.Changed, f.Session.JumpClocks(f.Session.QueryClockSnapshot().Token, ms).Disposition);
        return f.Session.ProcessEvents(host).AiTicks;
    }

    // The hero is far from both places, B stands in the sector of the place, and no sector is loaded yet.
    private static (AreaAiHostRebindTests.Fixture Fixture, AreaAiHost Host, string Creature) Open(bool encounter)
    {
        var f = AreaAiHostRebindTests.Open(standpointA: (Home.X, Home.Y));
        var opened = AreaResidency.OpenWhole(f.Session, new(Map), new("test", new(MapResidentRowsStatus.Ready,
            [new(f.A, SessionResidentKind.Npc, Led), new(f.B, SessionResidentKind.Npc, Neighbour)], ""), new(8, 8)), null);
        Assert.AreEqual(ResidencyStatus.Open, opened!.Residency.Status, opened.Residency.Detail);
        var host = f.Build(f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [new(f.A, f.RowA, Led)], withChart: true) with { HeroCell = () => new(500, 500) });
        return (f, host, encounter ? Make(f, host) : f.A);
    }

    private static string Make(AreaAiHostRebindTests.Fixture f, AreaAiHost host)
    {
        var created = new AreaCreatedCritters(f.Session, made => new CreatedObjectRowResult(CreatedRowFailure.None,
            AreaAiHostRebindTests.NpcWith(new("created", made.Map.RuntimeMap, AreaSourceKind.Mobile, null, 0, 0, CreatedObjectRows.KeyId(made.Entity), 0), made.Cell, (Home.X, Home.Y))));
        var made = f.Session.CreateCritterNear(f.Session.Version, 28359, new(Map), Led, new OpenMap());
        Assert.AreEqual(GameSessionFailure.None, made.Failure);
        f.Inventory.Resolver.SetCreated(created.Maps(new(Map)));
        host.SyncCreated(created.Npcs(new(Map)));
        Assert.IsTrue(host.IsEncounterCreature(made.Object!.Entity));
        return made.Object.Entity;
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void One_sent_home_into_a_sector_that_is_not_loaded_lives_on_there_until_the_sector_is_dropped(bool encounter)
    {
        var (f, host, creature) = Open(encounter);
        using var _ = f;
        Assert.AreEqual(GameSessionFailure.None, f.Session.TouchSectors(f.Session.Version, new(Map), [Led]).Failure);
        Assert.AreEqual((true, false), (Loaded(f, Led), Loaded(f, Home)));
        var first = Pass(f, host, 1).Single(t => t.Entity == creature);
        Assert.IsTrue(first.WakeUp);
        Assert.AreEqual(Home, host.Tile(creature), host.TraceOf(creature)?.Route);
        Assert.AreEqual(true, Loaded(f, Home), "the move reads the tile it ends on, which loads its sector");
        Assert.AreEqual(1, f.Touched, "and the chart is told");
        Assert.AreEqual(AiTickNext.Delay, first.Tick!.Next, $"{first.Tick.Steps}");
        Assert.IsFalse(first.Tick.Steps.HasFlag(AiTickSteps.Destroyed));
        Assert.AreEqual(0, host.TakeDestroyedCreated().Count);
        Assert.AreEqual(false, f.Session.QueryAiTick(creature)!.Value.WakeUp, "one tick waits, without the mark: it is not sent home twice");
        Assert.AreEqual(true, f.Session.QueryAiTick(f.B)!.Value.WakeUp, "who stands in that sector gets a first tick");
        Assert.AreEqual(AiTickNext.Delay, Pass(f, host, 60_000).Single(t => t.Entity == creature).Tick!.Next, "it goes on while the sector is loaded");

        // 16 other sectors push it out of the cache: then an encounter creature is destroyed.
        Assert.AreEqual(GameSessionFailure.None, f.Session.TouchSectors(f.Session.Version, new(Map),
            [.. Enumerable.Range(0, 8).SelectMany(x => new[] { 4, 5 }.Select(y => new CellCoord(x * 64, y * 64)))]).Failure);
        Assert.AreEqual(false, Loaded(f, Home));
        var last = Pass(f, host, 60_000).Single(t => t.Entity == creature).Tick!;
        Assert.AreEqual((AiTickNext.None, encounter), (last.Next, last.Steps.HasFlag(AiTickSteps.Destroyed)));
        CollectionAssert.AreEqual(encounter ? new[] { creature } : [], host.TakeDestroyedCreated().ToArray());
    }

    /// <summary>Ledger R6846-5: the host that meets a made creature in a sector that is not loaded (after a load, a return) starts no tick, which would destroy it; the sector's load does.</summary>
    [TestMethod]
    public void One_met_in_a_sector_that_is_not_loaded_waits_for_the_sector()
    {
        var (f, host, creature) = Open(encounter: true);
        using var _ = f;
        Assert.IsNull(f.Session.QueryAiTick(creature));
        Pass(f, host, 60_000);
        Assert.AreEqual(0, host.TakeDestroyedCreated().Count);
        Assert.AreEqual(GameSessionFailure.None, f.Session.TouchSectors(f.Session.Version, new(Map), [Led]).Failure);
        Assert.IsNotNull(f.Session.QueryAiTick(creature));
    }

    /// <summary>Ledger R6846-5: one made in play beyond the loaded sectors loads the one it stands in, as its placing does in the original, and acts at once: it may be near the hero.</summary>
    [TestMethod]
    public void One_made_in_play_beyond_the_loaded_sectors_acts_at_once()
    {
        var (f, host, _) = Open(encounter: false);
        using var _1 = f;
        host.SyncCreated([]);
        var creature = Make(f, host);
        Assert.AreEqual(true, Loaded(f, Led));
        Assert.AreEqual(true, f.Session.QueryAiTick(creature)!.Value.WakeUp, "the fold's tick takes the place of the delayed one of its creation");
        var tick = Pass(f, host, 60_000).Single(t => t.Entity == creature).Tick!;
        Assert.AreEqual(AiTickNext.Delay, tick.Next, $"{tick.Steps}");
        Assert.AreEqual(0, host.TakeDestroyedCreated().Count);
    }

    /// <summary>The move counts as a use of a sector that is loaded already, as every read of the original does (RL2).</summary>
    [TestMethod]
    public void A_loaded_sector_is_only_made_the_youngest()
    {
        var (f, host, creature) = Open(encounter: false);
        using var _ = f;
        Assert.AreEqual(GameSessionFailure.None, f.Session.TouchSectors(f.Session.Version, new(Map), [Home, Led]).Failure);
        Pass(f, host, 1);
        Assert.AreEqual(Home, host.Tile(creature), host.TraceOf(creature)?.Route);
        var slots = f.Session.QuerySectors(new(Map))!.Slots;
        Assert.AreEqual(SectorCacheRules.SectorId(Home.X >> 6, Home.Y >> 6), slots.MaxBy(s => s.Age).Sector);
        Assert.AreEqual(2, slots.Length);
        Assert.IsFalse(f.Session.QueryAiTick(f.B)!.Value.WakeUp, "no second fold");
    }
}
