using Arcanum.Data.Area;
using Arcanum.Data.Objects;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-MAGIC-5547 (ledger CPB6; 0x43FE00, 0x4ADE00): a critter the session created is on the line of fire at its tile from its creation on, as a map NPC with its flags is, and once whether or not it has walked.
/// Synthetic rows on invented cells.
/// </summary>
[TestClass]
public sealed class CreatedCritterLine5547Tests
{
    private const int Map = 1, Prototype = 28359, FlagsSlot = 18, ShootThrough = 0x20, Off = 0x2;
    private static readonly CellCoord From = new(10, 10), Spot = new(10, 13), Next = new(10, 14), To = new(10, 18);
    private static readonly IReadOnlyDictionary<CellCoord, IReadOnlyList<AreaObjectRecord>> NoSceneries = new Dictionary<CellCoord, IReadOnlyList<AreaObjectRecord>>();

    private static AreaObjectRecord Flagged(AreaObjectRecord row, long flags) =>
        row with { EffectiveFields = [.. row.EffectiveFields.Select(f => f.Slot == FlagsSlot ? f with { Number = flags } : f)] };

    /// <summary>One map with a hero grid, its AI host and the critters the session created on it.</summary>
    internal sealed class World : IDisposable
    {
        private readonly AreaAiHostRebindTests.Fixture _f = AreaAiHostRebindTests.Open();
        private readonly AreaCreatedCritters _created;
        private readonly AreaGridSession _grid;
        public World(long flags = 0)
        {
            _created = new(_f.Session, made => new(CreatedRowFailure.None, Flagged(AreaAiHostRebindTests.NpcWith(
                new("created", made.Map.RuntimeMap, AreaSourceKind.Mobile, null, 0, 0, CreatedObjectRows.KeyId(made.Entity), 0), made.Cell, (1, 1)), flags)));
            var steps = AreaAiHostRebindTests.Sector(0, 0);
            var scene = _f.Scene(0, steps, [AreaAiHostRebindTests.NpcA(_f)]);
            Host = _f.Build(scene);
            _grid = new(steps, SimulationTime.At(0), StepDuration.Of(1), chart: scene.Chart, start: From);
        }

        public AreaAiHost Host { get; }
        public AreaGridSession Grid => _grid;
        public AreaAiHostRebindTests.Fixture Fixture => _f;
        public GameSessionOwner Session => _f.Session;
        public string Make(CellCoord cell)
        {
            var made = Session.CreateObject(Session.Version, SessionCreatedKind.Critter, Prototype, new(Map), cell);
            Sync();
            return made.Object?.Entity ?? throw new AssertFailedException($"made {made.Failure}");
        }
        public AreaObjectRecord Row(string entity) => Host.Scene.Npcs.Single(n => n.Entity == entity).Row;
        public CellCoord Cell(string entity) => Host.Movers.CellOf(entity, Host.Scene.Npcs.Single(n => n.Entity == entity).Origin);
        public void Sync() { _f.Inventory.Resolver.SetCreated(_created.Maps(new(Map))); Host.SyncCreated(_created.Npcs(new(Map))); }
        public void Step(string entity, CellCoord to)
        {
            var npc = Host.Scene.Npcs.Single(n => n.Entity == entity);
            Host.Movers.Step(entity, npc.Row.Key, npc.Origin, to, 0, 100);
        }
        public void Kill(string entity) =>
            Assert.AreEqual(GameSessionDisposition.Changed, Session.Kill(Session.Version, SessionLifeTarget.Critter(entity, new LifeFacts(), default)).Disposition);
        public AreaLineOfFire Line(AreaCompanionGroup? companions = null, params AreaObjectRecord[] rows) =>
            AreaLineOfFireNow.Build(_grid, rows, Session, null, companions, Host, null, _f.Combat, Map, null, NoSceneries) ?? throw new AssertFailedException("the map has a line");
        public string[] On(CellCoord tile) => [.. Line().Objects(tile).Select(met => AreaUseScriptHost.EntityId(met.Object))];
        public LineOfFireTrace<AreaObjectRecord> Trace(params AreaObjectRecord[] rows) => LineOfFireRules.Trace(From, 0, 0, To, Line(null, rows), Session.Rules.Combat);
        public void Dispose() => _f.Dispose();
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(ShootThrough)]
    public void A_created_critter_that_has_not_moved_meets_a_shot_as_a_map_npc_with_its_flags(int flags)
    {
        using var world = new World(flags);
        Assert.AreEqual((0, null), (world.Trace().Cost, world.Trace().Blocker), "the empty line");
        var map = world.Trace(Flagged(AreaAiHostRebindTests.NpcWith(new(new('c', 64), Map, AreaSourceKind.Mobile, 1, 5, 500, new('c', 64), 100), Spot, (1, 1)), flags));
        Assert.IsTrue(map.Cost > 0 || map.Blocker is not null, "the map NPC is met");

        var critter = world.Make(Spot);
        Assert.IsFalse(world.Host.Movers.IsMoved(critter), "it has not moved");
        CollectionAssert.AreEqual(new[] { critter }, world.On(Spot));
        var created = world.Trace();
        Assert.AreEqual((map.Cost, map.Blocker is null), (created.Cost, created.Blocker is null));
        if (created.Blocker is { } blocker) Assert.AreEqual(critter, AreaUseScriptHost.EntityId(blocker));
    }

    [TestMethod]
    public void It_is_listed_once_before_during_and_after_its_first_step_and_back_on_its_creation_cell()
    {
        using var world = new World();
        var critter = world.Make(Spot);
        CollectionAssert.AreEqual(new[] { critter }, world.On(Spot));

        world.Step(critter, Next);
        CollectionAssert.AreEqual(new[] { critter }, world.On(Next));
        Assert.AreEqual(0, world.On(Spot).Length, "its creation cell is free, during the step too");
        world.Host.Movers.Settle(1000);
        CollectionAssert.AreEqual(new[] { critter }, world.On(Next));

        world.Step(critter, Spot);
        world.Host.Movers.Settle(1000);
        Assert.IsFalse(world.Host.Movers.IsMoved(critter), "it stands on its creation cell again");
        CollectionAssert.AreEqual(new[] { critter }, world.On(Spot));
        Assert.AreEqual(0, world.On(Next).Length);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void A_dead_one_lets_the_shot_pass(bool walked)
    {
        using var world = new World();
        var critter = world.Make(Spot);
        if (walked) world.Step(critter, Next);
        Assert.IsNotNull(world.Trace().Blocker);
        world.Kill(critter);
        Assert.IsTrue(world.Line().Objects(walked ? Next : Spot).Single().DeadCritter);
        Assert.AreEqual((0, null), (world.Trace().Cost, world.Trace().Blocker));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void The_end_of_its_summon_takes_it_off_the_line_before_the_host_syncs_and_after(bool walked)
    {
        using var world = new World();
        var critter = world.Make(Spot);
        if (walked) world.Step(critter, Next);
        Assert.IsNotNull(world.Trace().Blocker, "it stands on the line until then");
        Assert.AreEqual(GameSessionDisposition.Changed, world.Session.DestroyCreatedObject(world.Session.Version, critter).Disposition);
        Assert.IsTrue(world.Host.Scene.Npcs.Any(n => n.Entity == critter), "the host still holds it");
        Assert.AreEqual((0, null), (world.Trace().Cost, world.Trace().Blocker));
        Assert.AreEqual(0, world.On(walked ? Next : Spot).Length);
        world.Sync();
        Assert.AreEqual(0, world.On(walked ? Next : Spot).Length);
    }

    [TestMethod]
    public void A_switched_off_one_is_on_no_line_until_it_is_switched_on()
    {
        using var world = new World(Off);
        var critter = world.Make(Spot);
        Assert.AreEqual(0, world.On(Spot).Length);
        Assert.AreNotEqual(GameSessionDisposition.Rejected, world.Session.WriteObjectFlag(world.Session.Version, critter, SessionObjectFlagField.Object, Off, false, true).Disposition);
        CollectionAssert.AreEqual(new[] { critter }, world.On(Spot));
    }

    [TestMethod]
    public void A_living_one_on_the_cell_of_a_walked_body_still_blocks()
    {
        using var world = new World();
        var body = world.Make(Spot);
        world.Step(body, Next);
        world.Kill(body);
        var living = world.Make(Next);
        CollectionAssert.AreEquivalent(new[] { body, living }, world.On(Next));
        Assert.AreEqual(living, AreaUseScriptHost.EntityId(world.Trace().Blocker!));
    }

    [TestMethod]
    public void A_map_npc_that_has_not_moved_is_the_map_rows_alone_and_one_in_the_party_is_the_groups_alone()
    {
        using var world = new World();
        var row = world.Fixture.RowA;
        var at = new CellCoord(checked((int)row.WorldX!.Value), checked((int)row.WorldY!.Value));
        Assert.AreEqual(1, world.Line(null, row).Objects(at).Count(), "a map row is not listed again by the host");

        // A companion the host still holds (its next sync drops it), walked by it before.
        var (group, session) = AreaAiHostLookupTests.Group();
        using var _ = session;
        var companion = group.Companions.Single();
        var (x, y) = group.WorldCell(companion.Speaker);
        var stands = new CellCoord(checked((int)x), checked((int)y));
        var host = world.Fixture.Build(world.Host.Scene with { Npcs = [new(companion.Entity, companion.Speaker.Row, stands)], Shared = world.Host.Scene.Shared with { Followers = null } });
        host.Movers.Step(companion.Entity, companion.Speaker.Row.Key, stands, new(stands.X, stands.Y + 1), 0, 100);
        var grid = new AreaGridSession(AreaAiHostRebindTests.Sector(0, 0), SimulationTime.At(0), StepDuration.Of(1), chart: host.Scene.Chart, start: From);
        var line = AreaLineOfFireNow.Build(grid, [], world.Session, null, group, host, null, world.Fixture.Combat, Map, null, NoSceneries)!;
        Assert.AreEqual((1, 0), (line.Objects(stands).Count(), line.Objects(new(stands.X, stands.Y + 1)).Count()));
    }
}
