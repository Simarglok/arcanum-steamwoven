using Arcanum.Data.Area;
using Arcanum.Data.Objects;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-MAGIC-5586 (ledger TB2, TB3, TB13; 0x4B71E0, 0x4B73A0, 0x440B40): the round's scan lists a critter the session created (a hostile summon, an encounter creature, a generator's copy) as it lists a
/// map NPC. The round runs over <see cref="AreaRoundScan"/> and the session, the calls the viewer and the quest kit make. Synthetic rows on invented cells.
/// </summary>
[TestClass]
public sealed class CreatedCritterRound5586Tests
{
    private const int Map = 1, Prototype = 28359, FlagsSlot = 18, Off = 0x2;

    /// <summary>One map with the hero, the map NPC A beside it, the AI host and the critters the session created.</summary>
    internal sealed class World : IDisposable
    {
        private readonly AreaAiHostRebindTests.Fixture _f;
        private readonly AreaCreatedCritters _created;
        private readonly AreaGridSession _grid;
        private readonly AreaSectorEntries _entries = new();

        public World(long flags = 0, AreaAiHostRebindTests.Fixture? fixture = null)
        {
            _f = fixture ?? AreaAiHostRebindTests.Open();
            _created = new(_f.Session, made => new(CreatedRowFailure.None, Flagged(AreaAiHostRebindTests.NpcWith(
                new("created", made.Map.RuntimeMap, AreaSourceKind.Mobile, null, 0, 0, CreatedObjectRows.KeyId(made.Entity), 0), made.Cell, (1, 1)), flags)));
            var steps = AreaAiHostRebindTests.Sector(0, 0);
            Host = _f.Build(_f.Scene(0, steps, [AreaAiHostRebindTests.NpcA(_f)]));
            _grid = new(steps, SimulationTime.At(0), StepDuration.Of(1), chart: Host.Scene.Chart, start: AreaAiHostRebindTests.HeroCell);
            Sync();
            Observe();
        }

        public AreaAiHost Host { get; }
        public GameSessionOwner Session => _f.Session;
        public string MapNpc => _f.A;
        public AreaCompanionGroup? Group { get; set; }
        public HashSet<AreaObjectKey> Removed { get; } = [];
        public SessionCombatRound Round => Session.QueryCombatRound() ?? throw new AssertFailedException("no round");
        public IAreaKnownObjects Known(int map) => _f.Inventory.Known(Session, map);
        public AreaCombatHost Fields => _f.Combat;
        public string[] InRound => [.. Round.Participants.Select(p => p.Entity ?? "hero")];

        public static CellCoord Near(int dx, int dy = 0) => new(AreaAiHostRebindTests.HeroCell.X + dx, AreaAiHostRebindTests.HeroCell.Y + dy);
        public string Make(CellCoord cell, bool sync = true)
        {
            var made = Session.CreateObject(Session.Version, SessionCreatedKind.Critter, Prototype, new(Map), cell);
            if (sync) Sync();
            return made.Object?.Entity ?? throw new AssertFailedException($"made {made.Failure}");
        }
        public void Sync() { _f.Inventory.Resolver.SetCreated(_created.Maps(new(Map))); Host.SyncCreated(_created.Npcs(new(Map))); }
        public void Destroy(string entity) => Assert.AreEqual(GameSessionDisposition.Changed, Session.DestroyCreatedObject(Session.Version, entity).Disposition);
        public void Kill(string entity) =>
            Assert.AreEqual(GameSessionDisposition.Changed, Session.Kill(Session.Version, SessionLifeTarget.Critter(entity, new LifeFacts(), default)).Disposition);
        public void Step(string entity, CellCoord to)
        {
            var npc = Host.Scene.Npcs.Single(n => n.Entity == entity);
            Host.Movers.Step(entity, npc.Row.Key, npc.Origin, to, 0, 100);
            Host.Movers.Settle(1000);
        }

        /// <summary>The record of sector entries as the host brings it up to now (ARC-MAGIC-5646).</summary>
        public AreaSectorEntries Observe(int map = Map)
        {
            _entries.Sync(Session, map, Hero, AreaRoundScan.Companions(_grid, Group).Select(c => (c.Entity, c.World)), Host);
            return _entries;
        }
        /// <summary>Where the record sees the hero (the scan's grid stays on its start cell).</summary>
        public CellCoord Hero { get; set; } = AreaAiHostRebindTests.HeroCell;
        public AreaObjectRecord MapRow => _f.RowA;
        public AreaObjectRecord? Row(string entity) => _created.Row(new(Map), entity);
        public IReadOnlyList<AreaScanCritter> Scan() => ScanWith(Observe());
        public IReadOnlyList<AreaScanCritter> ScanWith(AreaSectorEntries entries) => AreaRoundScan.Critters(_grid, _f.Contents, Removed, Group, Host, entries);
        public string[] Scanned => [.. Scan().Select(c => c.Combatant.Entity ?? "hero")];
        public SessionCombatantFacts? Facts(string entity) => AreaRoundScan.Facts(Session, _f.Combat, _f.Contents, Removed.Contains, entity);
        public AreaCombatWorld Combat => new(Map, Scan, Facts);
        public void Begin() => Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None),
            Session.StartCombatRound(Session.Version, Combat) is var begun ? (begun.Disposition, begun.Failure) : default);
        /// <summary>Ends the subturns up to the next round's first; returns who had one, in order.</summary>
        public string[] PlayRound()
        {
            var (turn, had) = (Round.Turn, new List<string>());
            while (Round.Turn == turn)
            {
                had.Add(Round.Actor.Entity ?? "hero");
                Assert.IsTrue(had.Count < 32, string.Join(",", had));
                End();
            }
            return [.. had];
        }
        public void End() => Assert.AreEqual(GameSessionFailure.None, Session.EndCombatTurn(Session.Version, Round.Actor, Combat).Failure);
        public World Reload() => new(fixture: _f.Reload());
        public void Dispose() => _f.Dispose();
    }

    private static void Same(string[] expected, string[] actual) => Assert.AreEqual(string.Join(", ", expected), string.Join(", ", actual));

    private static AreaObjectRecord Flagged(AreaObjectRecord row, long flags) =>
        row with { EffectiveFields = [.. row.EffectiveFields.Select(f => f.Slot == FlagsSlot ? f with { Number = flags } : f)] };

    /// <summary>ARC-WORLD-5877: the lookup by identity answers for a critter the session created: alive, dead, on its own map only, and gone once destroyed.</summary>
    [TestMethod]
    public void The_lookup_by_identity_knows_a_created_critter()
    {
        using var world = new World();
        var critter = world.Make(World.Near(3));
        var known = world.Known(Map);
        var row = known.Critter(critter);
        Assert.IsNotNull(row);
        Assert.AreEqual(critter, known.CritterOf(row.Key));
        Assert.AreEqual((World.Near(3), true, false), (known.Place(critter)?.Cell, known.StandsHere(critter), known.Gone(critter)));
        Assert.IsFalse(world.Known(Map + 1).StandsHere(critter), "it stands on its own map only");
        Assert.AreEqual(SessionCombatant.Critter(critter), AreaCompanionOrders.Target(world.Fields, world.Session, Map, row.Key), "an attack order takes it");
        world.Kill(critter);
        Assert.IsTrue(known.StandsHere(critter), "its body lies there");
        Assert.AreEqual(critter, world.Session.QueryCritterDeaths().Single().Entity);
        world.Destroy(critter);
        Assert.IsTrue(known.Gone(critter));
        Assert.IsFalse(known.StandsHere(critter));
    }

    [TestMethod]
    public void A_created_critter_that_nobody_attacked_gets_its_subturn_and_nothing_but_the_scan_gives_it_one()
    {
        using var world = new World();
        var critter = world.Make(World.Near(3));
        world.Begin();
        // The host follows the round and gives the first participant its subturn; no attack is made.
        world.Host.ObserveRound();
        AreaTurnBased.Step(world.Session, world.Combat, heroIdle: false, world.Host);
        CollectionAssert.Contains(world.InRound, critter);
        Assert.AreEqual(1, world.InRound.Count(e => e == critter));
    }

    [TestMethod]
    public void Created_critters_come_before_the_maps_own_npcs_of_their_sector_the_newest_first_and_the_hero_last()
    {
        using var world = new World();
        var first = world.Make(World.Near(3));
        var second = world.Make(World.Near(-3));
        world.Begin();
        Same(new[] { second, first, world.MapNpc, "hero" }, world.InRound);
        Same(new[] { second, first, world.MapNpc, "hero" }, world.PlayRound());
        Same(new[] { second, first, world.MapNpc, "hero" }, world.InRound);
    }

    [TestMethod]
    public void The_order_among_the_created_is_their_creation_though_the_hosts_list_reuses_a_dropped_ones_place()
    {
        using var world = new World();
        var gone = world.Make(World.Near(3));
        var kept = world.Make(World.Near(4));
        world.Destroy(gone); world.Sync();
        var late = world.Make(World.Near(5));
        CollectionAssert.AreEqual(new[] { late, kept, world.MapNpc }, world.Scanned.Where(e => e != "hero").Take(3).ToArray());
    }

    [TestMethod]
    public void It_is_listed_on_the_cell_it_stands_on_and_out_of_reach_it_is_not_in_the_round()
    {
        using var world = new World();
        var walker = world.Make(World.Near(3));
        world.Step(walker, World.Near(4));
        Assert.AreEqual(World.Near(4), world.Scan().Single(c => c.Combatant.Entity == walker).World);
        var far = world.Make(World.Near(-40));
        world.Begin();
        CollectionAssert.Contains(world.InRound, walker);
        CollectionAssert.DoesNotContain(world.InRound, far);
    }

    [TestMethod]
    public void One_created_in_the_middle_of_a_round_enters_with_the_next_round_at_its_head()
    {
        using var world = new World();
        world.Begin();
        var critter = world.Make(World.Near(3));
        CollectionAssert.DoesNotContain(world.InRound, critter);
        CollectionAssert.DoesNotContain(world.PlayRound(), critter);
        Assert.AreEqual((2, critter), (world.Round.Turn, world.InRound[0]));
        Assert.AreEqual(SessionCombatant.Critter(critter), world.Round.Actor);
    }

    [TestMethod]
    public void One_that_dies_on_anothers_turn_stays_listed_as_a_dead_map_npc_and_is_skipped()
    {
        using var world = new World();
        var living = world.Make(World.Near(3));
        var dead = world.Make(World.Near(4));
        world.Kill(dead);
        world.Kill(world.MapNpc);
        CollectionAssert.IsSubsetOf(new[] { dead, world.MapNpc }, world.Scanned);
        world.Begin();
        Assert.AreEqual(SessionCombatant.Critter(living), world.Round.Actor, "the dead at the head is skipped");
        Same(new[] { living, "hero" }, world.PlayRound());
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void One_whose_summon_ends_on_anothers_turn_loses_its_subturn_before_the_host_syncs_and_after(bool synced)
    {
        using var world = new World();
        var ends = world.Make(World.Near(3));
        var first = world.Make(World.Near(4));
        world.Begin();
        Same(new[] { first, ends, world.MapNpc, "hero" }, world.InRound);
        Assert.IsNotNull(world.Facts(ends));
        world.Destroy(ends);
        if (synced) world.Sync();
        Assert.IsNull(world.Facts(ends));
        CollectionAssert.DoesNotContain(world.Scanned, ends);
        Same(new[] { first, world.MapNpc, "hero" }, world.PlayRound());
    }

    [TestMethod]
    public void A_switched_off_one_is_neither_listed_nor_acts_until_it_is_switched_on()
    {
        using var world = new World(Off);
        var critter = world.Make(World.Near(3));
        CollectionAssert.DoesNotContain(world.Scanned, critter);
        Assert.IsNull(world.Facts(critter));
        Assert.AreNotEqual(GameSessionDisposition.Rejected, world.Session.WriteObjectFlag(world.Session.Version, critter, SessionObjectFlagField.Object, Off, false, true).Disposition);
        CollectionAssert.Contains(world.Scanned, critter);
        Assert.IsNotNull(world.Facts(critter));
    }

    [TestMethod]
    public void A_save_and_load_inside_the_round_keep_the_order_and_whose_turn_it_is_and_add_nobody()
    {
        using var world = new World();
        var first = world.Make(World.Near(3));
        var second = world.Make(World.Near(-3));
        world.Begin();
        world.End();
        Assert.AreEqual(SessionCombatant.Critter(first), world.Round.Actor);
        using var loaded = world.Reload();
        Assert.AreEqual(SessionCombatant.Critter(first), loaded.Round.Actor);
        Same(new[] { first, loaded.MapNpc, "hero" }, loaded.PlayRound());
        Same(new[] { second, first, loaded.MapNpc, "hero" }, loaded.InRound);
    }

    [TestMethod]
    public void One_in_the_party_is_the_groups_alone_though_the_host_still_holds_it()
    {
        using var world = new World();
        var summon = world.Make(World.Near(3));
        var (group, _) = AreaAiHostLookupTests.Group(new("created", Map, AreaSourceKind.Mobile, null, 0, 0, CreatedObjectRows.KeyId(summon), 0), world.Session);
        Assert.AreEqual(summon, group.Companions.Single().Entity);
        Assert.IsTrue(world.Host.Scene.Npcs.Any(n => n.Entity == summon), "the host's next sync drops it");
        world.Group = group;
        Assert.AreEqual(1, world.Scanned.Count(e => e == summon));
        Assert.AreNotEqual(World.Near(3), world.Scan().Single(c => c.Combatant.Entity == summon).World, "on the group's cell");
    }
}
