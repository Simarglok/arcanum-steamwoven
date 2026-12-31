using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Scripting.GlobalFlags;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Party;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-DEV-119 (MIG9 S5c): the AI host is the map's, not the window's. A window move gives the running host the next window's scene (<see cref="AreaAiHost.Rebind"/>):
/// its goal runs and movers stay, the NPCs of the window it left stay with it, the new window's rows and providers are used, a mover takes the new window's record key,
/// and a map with a loaded-sector chart places a resident anywhere on the map. A planned path touches the sectors it goes through (the corridor from the NPC to the goal),
/// at most <see cref="AreaAiHost.PathTouchLimit"/> unloaded ones. Invented sectors (64 × 64 open cells), no original data.
/// </summary>
[TestClass]
public sealed class AreaAiHostRebindTests
{
    internal const int Map = 1;
    internal static readonly CellCoord HeroCell = new(58, 12);
    private static readonly CellCoord CellA = new(62, 10), CellB = new(130, 10);
    private const string Profile = "arc-data-019-whole-map-original-rules-v1";

    private static AreaObjectKey Key(int index) => new(new string('a', 64), Map, AreaSourceKind.Mobile, 1, index, index * 100L, new string((char)('a' + index), 64), 100);
    private static string Entity(int index) => "oid:" + Key(index).ObjectIdSha256;
    internal static AreaFieldValue Field(int slot, long value) => new(slot, AreaPresence.Value, AreaValueOrigin.Instance, value, [], null);
    internal static AreaFieldValue Array(int slot, params long[] values) =>
        new(slot, AreaPresence.Array, AreaValueOrigin.Instance, null, [.. values.Select((value, key) => new AreaSparseElement(key, [value]))], null);
    internal static AreaFieldValue Empty(int slot) => new(slot, AreaPresence.Empty, AreaValueOrigin.Instance, null, [], null);
    private static long At(int x, int y) => ((long)y << 32) | (uint)x;

    // The human NPC of the route tests' fixture (no waypoints) standing on a cell, with a standpoint; the row's key is Key(keyIndex).
    private static AreaObjectRecord Npc(int keyIndex, CellCoord cell, (int X, int Y) standpoint) => NpcWith(Key(keyIndex), cell, standpoint);

    // ARC-DEV-359: the same NPC under any key (a created critter's row has its own).
    internal static AreaObjectRecord NpcWith(AreaObjectKey key, CellCoord cell, (int X, int Y) standpoint) =>
        new(key, 0, 16, 28359, "p", "p", "r", "s", AreaScope.Core, null, cell.X, cell.Y, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [],
        [
            Field(0, 0x60000000), Field(18, 0), Field(19, 0), Field(21, 1), Field(22, 2), Field(25, 0), Field(26, 20), Field(27, 0), Field(28, 0), Field(29, 4),
            Array(30), Empty(31),
            Field(36, 0), Field(37, 0), Array(38, 20, 20, 20, 20, 20, 20, 20, 20, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 20, 1, 0),
            Array(39, 0, 0, 0, 5, 0, 0, 0, 0, 0, 0, 0, 0), Array(40), Array(41), Field(42, 10), Field(43, 0), Field(44, 0), Field(45, 0), Empty(46), Empty(47),
            Field(57, 0), Field(61, 0), Field(63, 0), Field(69, 0), Field(71, 0), Field(74, 10), Field(75, 10), new(76, AreaPresence.Empty, AreaValueOrigin.Instance, null, [], null), Field(77, 0),
            Field(78, At(standpoint.X, standpoint.Y)), Field(79, At(standpoint.X, standpoint.Y)), Field(81, 0), Field(82, 0), Field(84, 0), Field(85, 0), Field(89, 0), Array(92),
        ], true, true, true);

    internal static AreaStepSnapshot Sector(long sx, long sy)
    {
        var terrain = new Dictionary<AreaStepCell, AreaStepTerrainEvidence>();
        for (var x = sx * 64; x < sx * 64 + 64; x++)
            for (var y = sy * 64; y < sy * 64 + 64; y++)
                terrain[new(x, y)] = new(new(x, y), 0, CardinalTraversalCoverage.Supported, CardinalTraversalDisposition.Open, AreaStepTerrainSource.TileName, "TEST");
        return new(new(AreaStepInputKind.Structural, Profile, [], $"sector-{sx}-{sy}"), 1, [(sx, sy)], terrain,
            new Dictionary<AreaStepCell, AreaStepObjectEvaluation[]>(), new Dictionary<AreaStepCell, AreaStepWallEdge[]>());
    }

    internal sealed class Fixture : IDisposable
    {
        public void Dispose() => Session.Dispose();
        public required GameSessionOwner Session { get; init; }
        public required AreaInventoryMap Contents { get; init; }
        public required AreaInventoryHost Inventory { get; init; }
        public required AreaCombatHost Combat { get; init; }
        public required AreaObjectRecord RowA { get; init; }
        public required AreaObjectRecord RowB { get; init; }
        /// <summary>The inventory host a load makes over the restored session, attached; null: one over <see cref="Contents"/> alone.</summary>
        public Func<GameSessionOwner, AreaInventoryHost>? Hosts { get; init; }
        public AreaStepSnapshot? Loaded { get; set; }
        public int Touched { get; set; }
        public AreaAiHost? Host { get; set; }
        public AreaEventWorld? Events { get; private set; }
        public string A => Entity(0);
        public string B => Entity(1);

        /// <summary>One window's scene: its chart origin, own evidence and the NPCs its rows hold; the loaded-sector chart when <paramref name="withChart"/>.</summary>
        public AreaAiScene Scene(long originX, AreaStepSnapshot own, IReadOnlyList<AreaAiNpc> npcs, bool withChart = false)
        {
            var empty = AreaAiEmptyScene.On(Map, new AreaChart(originX, 0, new(0, 0), "TEST") { MinimumCell = -64, MaximumCell = 127 }, own, npcs, Combat, () => HeroCell);
            return empty with
            {
                ShowsWindow = withChart, LoadedSteps = withChart ? () => Loaded : null, SectorsTouched = withChart ? () => Touched++ : null,
            };
        }

        /// <summary>A load: this session saved as text, decoded and restored, with hosts of its own over the same map rows.</summary>
        public Fixture Reload(Func<GameSessionSnapshot, GameSessionSnapshot>? edit = null)
        {
            var decoded = GameSessionSnapshotCodec.TryDecode(GameSessionSnapshotCodec.Encode(Session.Capture()));
            var snapshot = decoded.Snapshot ?? throw new AssertFailedException($"decode {decoded.Failure} {decoded.Path}");
            if (edit is not null) snapshot = edit(snapshot);
            var restored = GameSessionOwner.Restore(snapshot, new(snapshot.Identity, Session.QueryClockSnapshot().ProfileBinding, new(Guid.NewGuid()),
                Session.Limits, Session.Rules.Mode, Session.Experience, Session.Difficulty, Session.AutoLevel, null, Session.Reputations));
            var session = restored.Owner ?? throw new AssertFailedException($"restore {restored.Failure}");
            return Over(session, Contents, RowA, RowB, Hosts);
        }

        /// <summary>The hosts over <paramref name="session"/>.</summary>
        internal static Fixture Over(GameSessionOwner session, AreaInventoryMap contents, AreaObjectRecord rowA, AreaObjectRecord rowB, Func<GameSessionOwner, AreaInventoryHost>? hosts = null)
        {
            var inventory = hosts?.Invoke(session) ?? new AreaInventoryHost([contents]);
            if (hosts is null) Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
            return new() { Session = session, Contents = contents, Inventory = inventory, Combat = new AreaCombatHost(inventory, session: () => session), RowA = rowA, RowB = rowB, Hosts = hosts };
        }

        public AreaAiHost Build(AreaAiScene scene)
        {
            var events = Events = new AreaEventWorld(() => Combat, () => null, ai: () => Host);
            return Host = new AreaAiHost(Session, scene, events, new AreaCombatWorld(Map, () => [], _ => null));
        }
    }

    // A concealed NPC whose leader is not concealed. No call of the session makes it since ARC-COMBAT-4116 (a wait ends the concealment), but a save may hold it.
    internal static GameSessionSnapshot WithConcealedNpc(GameSessionSnapshot saved, string npc) => new(
        saved.SchemaVersion, saved.Identity, saved.Revision, saved.Clock, saved.Flags, saved.Actor, saved.Maps.ToArray(), saved.Story, saved.Party,
        saved.Hero, saved.Inventory, saved.Equipment, saved.Durability, saved.Schematics, saved.Effects, saved.Experience, saved.Advancement,
        saved.Random, saved.Life, saved.Reactions, saved.Combat, saved.CombatMode, new SessionConcealmentState(false, [npc]), saved.Danger, saved.Events, saved.Lighting, saved.Sound);

    internal static Fixture Open((int X, int Y)? standpointA = null, Func<AreaObjectRecord, AreaObjectRecord>? changeB = null,
        Func<SessionHeroDefinition, SessionHeroDefinition>? heroEdit = null, int? perceptionA = null,
        (SessionSeedHolder Holder, SessionSeedItem Item, AreaObjectRecord Row, AreaObjectRecord ItemRow)? extra = null, GameSessionLimits? limits = null)
    {
        var rowA = Npc(0, CellA, standpointA ?? (1, 1));
        // ARC-AI-1518: the NPC's eight primary stats (field 38) all this value, 20 unless asked.
        if (perceptionA is { } perception)
            rowA = rowA with { EffectiveFields = [.. rowA.EffectiveFields.Select(f => f.Slot == 38 ? f with { Elements = [.. f.Elements.Select(e => e.Key < 8 ? e with { Words = [perception] } : e)] } : f)] };
        var rowB = Npc(1, CellB, (1, 1));
        if (changeB is not null) rowB = changeB(rowB);
        var identity = new GlobalFlagIdentity(new WorldId(Guid.NewGuid()), new ModuleId(Guid.NewGuid()));
        var hero = new SessionHeroDefinition(16089, CharacterRace.Human, CharacterGender.Male, [8, 8, 8, 8, 8, 8, 8, 8, 0, 0], 1, 5, 0, null, null, 0, []);
        var created = GameSessionOwner.Create(new(ConversationSessionFixture.Clock, AreaStartingHero.NewGameFlags(identity, new OwnerEpoch(Guid.NewGuid()), null),
            new(new(Map), HeroCell, NeighborDirection.XPlus), Hero: heroEdit?.Invoke(hero) ?? hero, Limits: limits));
        var session = created.Owner ?? throw new AssertFailedException($"session {created.Failure}");
        var map = new AreaInventoryMap(Map, new([new(Entity(0), SessionHolderKind.Npc, false, false, [], []), new(Entity(1), SessionHolderKind.Npc, false, false, [], []), .. extra is { } more ? new[] { more.Holder } : []], extra is { } stocked ? [stocked.Item] : []),
            extra is { } added
                ? new Dictionary<string, AreaObjectRecord> { [Entity(0)] = rowA, [Entity(1)] = rowB, [added.Holder.Entity] = added.Row, [added.Item.Entity] = added.ItemRow }
                : new Dictionary<string, AreaObjectRecord> { [Entity(0)] = rowA, [Entity(1)] = rowB });
        var inventory = new AreaInventoryHost([map]);
        Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
        return new() { Session = session, Contents = map, Inventory = inventory, Combat = new AreaCombatHost(inventory, session: () => session), RowA = rowA, RowB = rowB };
    }

    internal static AreaAiNpc NpcA(Fixture f, AreaObjectRecord? row = null) => new(f.A, row ?? f.RowA, CellA);
    private static AreaAiNpc NpcB(Fixture f) => new(f.B, f.RowB, CellB);

    [TestMethod]
    public void The_critters_on_a_tile_are_the_hero_and_the_npcs_standing_on_it()
    {
        // ARC-DEV-144 (MIG13 S9c): the burning objects' victims.
        using var f = Open();
        var host = f.Build(f.Scene(0, Sector(0, 0), [NpcA(f)]));
        CollectionAssert.AreEqual(new[] { f.A }, host.CrittersOn(CellA).ToArray(), "the NPC on its own tile");
        CollectionAssert.AreEqual(new[] { AiSchedulerRules.Pc }, host.CrittersOn(HeroCell).Where(id => id == AiSchedulerRules.Pc).ToArray(), "the hero on its tile");
        Assert.AreEqual(0, host.CrittersOn(new CellCoord(-30, -30)).Count, "an empty tile");
    }

    [TestMethod]
    public void A_window_move_keeps_the_runs_the_movers_and_the_npcs_of_the_window_left()
    {
        using var f = Open();
        var host = f.Build(f.Scene(0, Sector(0, 0), [NpcA(f)]));
        host.PerformAttack(f.A, AiSchedulerRules.Pc);
        var run = host.RunOf(f.A);
        Assert.IsNotNull(run, "the attack starter gave the NPC a run: " + host.TraceOf(f.A)?.Perform);
        Assert.IsNull(host.Tile(f.B), "the first window holds no row of B");
        host.Perform(f.B);
        Assert.IsNull(host.RunOf(f.B), "an NPC no window has held yet is answered as unknown: no run, no failure");

        var second = f.Scene(64, AreaStepSnapshot.Union([Sector(1, 0), Sector(2, 0)]), [NpcB(f)]);
        host.Rebind(second);

        Assert.AreSame(run, host.RunOf(f.A), "the NPC's goal run is the map's: a window move does not end it");
        Assert.AreEqual(CellA, host.Tile(f.A), "the NPC of the window left is still known, where it stands");
        Assert.AreEqual(CellB, host.Tile(f.B), "the new window's NPC is known");
        CollectionAssert.AreEquivalent(new[] { f.A, f.B }, host.Scene.Npcs.Select(n => n.Entity).ToArray());
        Assert.AreEqual(second.Chart, host.Scene.Chart, "the chart, the evidence and the providers are the new window's");
        Assert.AreSame(second.Steps, host.Scene.Steps);
        var path = host.PlanPath(f.B, new(AiPathKind.ToTile, null, new CellCoord(140, 10), 0, false, false));
        Assert.IsNotNull(path, "B plans over the new window's evidence and chart");
        Assert.AreEqual(new CellCoord(140, 10), path.Steps[^1], "paths stay in world cells whatever the chart origin");
    }

    [TestMethod]
    public void A_mover_takes_the_record_key_of_the_window_that_holds_its_npc_again_and_keeps_its_cell()
    {
        using var f = Open(standpointA: (40, 40));
        var host = f.Build(f.Scene(0, Sector(0, 0), [NpcA(f)]));
        host.RunStandpoints(f.A);
        Assert.AreEqual(new CellCoord(40, 40), host.Tile(f.A), host.TraceOf(f.A)?.Route);
        Assert.AreEqual(Key(0), host.Movers.Of(f.A)!.Key);

        var other = Npc(5, CellA, (40, 40));
        host.Rebind(f.Scene(0, Sector(0, 0), [NpcA(f, other)]));
        Assert.AreEqual(Key(5), host.Movers.Of(f.A)!.Key, "the T0 record the overlay hides is the new window's");
        Assert.AreEqual(new CellCoord(40, 40), host.Tile(f.A), "where the NPC stands is the host's");
        Assert.IsTrue(host.Movers.Moved.Contains(Key(5)));
    }

    // ARC-COMBAT-4127: the hero's follower outside the companion group joins, waits and is free again while the host goes on.
    [TestMethod]
    public void A_follower_outside_the_group_joins_and_its_wait_runs_out_without_ending_another_npcs_run()
    {
        using var f = Open(standpointA: (40, 40));
        var host = f.Build(f.Scene(0, Sector(0, 0), [NpcA(f), NpcB(f)]));
        host.RunStandpoints(f.A);
        host.PerformAttack(f.B, AiSchedulerRules.Pc);
        var run = host.RunOf(f.B);
        Assert.IsNotNull(run, host.TraceOf(f.B)?.Perform);

        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.ForceJoinParty(f.Session.Version, f.A).Disposition);
        Assert.AreEqual(0, host.Reroster([NpcB(f)], [f.A]));
        CollectionAssert.AreEqual(new[] { f.B }, host.Scene.Npcs.Select(n => n.Entity).ToArray(), "the host runs no led follower outside the group");
        Assert.AreSame(run, host.RunOf(f.B), "the other NPC's run goes on");
        Assert.AreEqual(new CellCoord(40, 40), host.Movers.Of(f.A)!.Cell, "the follower stays where the host walked it");

        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.WaitParty(f.Session.Version, f.A, new PartyWaitFacts(0, PersuasionTraining.None, 10, false)).Disposition);
        host.ObserveLeaves();
        Assert.AreEqual(Arcanum.Simulation.Clock.ClockMutationDisposition.Changed, f.Session.JumpClocks(f.Session.QueryClockSnapshot().Token, 10).Disposition);
        var pass = f.Session.ProcessEvents(host);
        Assert.AreEqual(f.A, pass.Waits.Single().Entity, $"{pass.Failure}");
        run = host.RunOf(f.B);
        Assert.IsNotNull(run, host.TraceOf(f.B)?.Step);

        Assert.AreEqual(1, host.Reroster([NpcA(f), NpcB(f)], []));
        Assert.AreSame(run, host.RunOf(f.B), "a wait that runs out ends no run on the map");
        CollectionAssert.AreEquivalent(new[] { f.A, f.B }, host.Scene.Npcs.Select(n => n.Entity).ToArray());
        Assert.AreEqual(new CellCoord(40, 40), host.Tile(f.A), "the freed NPC is the host's again, where it stands");
    }

    // ARC-COMBAT-4136: a hero follower outside the companion group is a live critter of the map to another NPC's AI.
    [TestMethod]
    public void A_follower_outside_the_group_reads_as_alive_on_its_cell_to_another_npc()
    {
        using var f = Open(standpointA: (40, 40));
        var host = f.Build(f.Scene(0, Sector(0, 0), [NpcA(f), NpcB(f)]));
        host.RunStandpoints(f.A);
        Assert.IsNotNull(host.AiLifeTarget(f.A), "an NPC of the host");
        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.ForceJoinParty(f.Session.Version, f.A).Disposition);
        Assert.IsNull(host.AiLifeTarget(f.A), "led, not yet told to the host: the companions'");
        host.Reroster([NpcB(f)], [f.A]);
        host.ObserveLeaves();
        Assert.IsNull(host.Scene.Npcs.FirstOrDefault(n => n.Entity == f.A), "taken out of the NPCs");
        var life = host.AiLifeTarget(f.A);
        Assert.IsNotNull(life, "alive to another NPC");
        Assert.AreEqual(new CellCoord(40, 40), host.Tile(f.A), "on the cell where it stands");
        Assert.IsFalse(host.Knows(f.A), "its own pass is none of the host's");
        host.PerformAttack(f.B, f.A);
        var run = host.RunOf(f.B);
        Assert.IsNotNull(run, host.TraceOf(f.B)?.Perform);
        Assert.AreEqual(f.A, run.Bottom.Target, "the run's target is the follower");
    }

    [TestMethod]
    public void A_follower_outside_the_group_keeps_a_run_that_outlived_its_join_until_the_run_is_over()
    {
        using var f = Open();
        var host = f.Build(f.Scene(0, Sector(0, 0), [NpcA(f), NpcB(f)]));
        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.ForceJoinParty(f.Session.Version, f.A).Disposition);
        host.ObserveLeaves();
        host.PerformAttack(f.A, AiSchedulerRules.Pc);
        var run = host.RunOf(f.A);
        Assert.IsNotNull(run, host.TraceOf(f.A)?.Perform);

        host.Reroster([NpcB(f)], [f.A]);
        Assert.AreSame(run, host.RunOf(f.A), "the roster ends no run");
        Assert.AreEqual(2, host.Scene.Npcs.Count);

        host.OrderFacts(f.A).Interrupt!();
        Assert.IsNull(host.RunOf(f.A));
        host.ObserveLeaves();
        CollectionAssert.AreEqual(new[] { f.B }, host.Scene.Npcs.Select(n => n.Entity).ToArray(), "taken out once it runs nothing");
    }

    [TestMethod]
    public void A_walked_follower_outside_the_group_that_leaves_after_a_window_move_is_the_hosts_again_where_it_stands()
    {
        using var f = Open(standpointA: (40, 40));
        var host = f.Build(f.Scene(0, Sector(0, 0), [NpcA(f)]));
        host.RunStandpoints(f.A);
        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.ForceJoinParty(f.Session.Version, f.A).Disposition);
        host.Reroster([], [f.A]);

        host.Rebind(f.Scene(64, AreaStepSnapshot.Union([Sector(1, 0), Sector(2, 0)]), [NpcB(f)]) with { LedOut = [f.A] });
        CollectionAssert.AreEqual(new[] { f.B }, host.Scene.Npcs.Select(n => n.Entity).ToArray());

        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.LeaveParty(f.Session.Version, f.A, new PartyLeave(Force: true)).Disposition);
        Assert.AreEqual(1, host.Reroster([NpcB(f)], []));
        Assert.AreEqual(new CellCoord(40, 40), host.Tile(f.A), "the window holds no row of it: the host kept the one it had");
    }

    private sealed class Group(params AreaAiNpc[] members) : IAreaAiFollowers
    {
        public IReadOnlyList<AreaAiNpc> Npcs { get; } = members;
        public bool Step(string entity, CellCoord next, bool running, bool sneaking = false, bool passesCritters = false) => true;
        public void Face(string entity, CellCoord toward) { }
        public readonly List<CellCoord> Sent = [];
        public bool SendBeyond(GameSessionOwner session, string entity, CellCoord cell) { Sent.Add(cell); return true; }
    }

    // ARC-COMBAT-4135: a join into the companion group ends no run of another critter and leaves no host mover beside the companion's body; a leave gives the NPC back.
    [TestMethod]
    public void A_follower_entering_the_companion_group_ends_no_other_run_and_leaves_no_host_mover()
    {
        using var f = Open(standpointA: (40, 40));
        var host = f.Build(f.Scene(0, Sector(0, 0), [NpcA(f), NpcB(f)]));
        host.ScheduleTicks();
        host.RunStandpoints(f.A);
        host.PerformAttack(f.B, AiSchedulerRules.Pc);
        var run = host.RunOf(f.B);
        Assert.IsNotNull(run, host.TraceOf(f.B)?.Perform);
        Assert.IsNotNull(host.Movers.Of(f.A));

        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.ForceJoinParty(f.Session.Version, f.A).Disposition);
        Assert.AreEqual(0, host.Regroup(f.Scene(0, Sector(0, 0), [NpcB(f)]) with { Shared = AreaAiEmptyScene.Shared with { Followers = new Group(NpcA(f)) } }));
        CollectionAssert.AreEqual(new[] { f.A }, host.RunCompanions.ToArray());
        CollectionAssert.AreEqual(new[] { f.B }, host.Scene.Npcs.Select(n => n.Entity).ToArray());
        Assert.IsNull(host.Movers.Of(f.A), "the group draws its body");
        Assert.AreSame(run, host.RunOf(f.B), "no other run ends at a join");

        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.LeaveParty(f.Session.Version, f.A, new PartyLeave(Force: true)).Disposition);
        Assert.AreEqual(1, host.Regroup(f.Scene(0, Sector(0, 0), [NpcA(f), NpcB(f)])));
        Assert.AreEqual(0, host.RunCompanions.Count);
        CollectionAssert.AreEquivalent(new[] { f.A, f.B }, host.Scene.Npcs.Select(n => n.Entity).ToArray());
        Assert.AreSame(run, host.RunOf(f.B), "no other run ends at a leave");
    }

    // ARC-WORLD-6822: the heartbeat of a follower ends beyond the window (0x4AD4D0: its sector is not loaded and it is not caught up); back in the group he needs one again, as the callers schedule ticks for a count above 0.
    [TestMethod]
    public void A_follower_back_in_the_companion_group_without_a_tick_is_counted_and_gets_one()
    {
        using var f = Open(standpointA: (40, 40));
        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.ForceJoinParty(f.Session.Version, f.A).Disposition);
        var away = f.Scene(0, Sector(0, 0), [NpcB(f)]) with { LedOut = [f.A] };
        var back = f.Scene(0, Sector(0, 0), [NpcB(f)]) with { Shared = AreaAiEmptyScene.Shared with { Followers = new Group(NpcA(f)) } };
        var host = f.Build(away);
        host.ScheduleTicks();
        Assert.IsNull(f.Session.QueryAiTick(f.A), "the host does not run one beyond the window");

        Assert.AreEqual(1, host.Regroup(back));
        Assert.AreEqual(0, host.ScheduleTicks());
        var tick = f.Session.QueryAiTick(f.A);
        Assert.IsNotNull(tick, "his heartbeat goes on");

        Assert.AreEqual(0, host.Regroup(away));
        Assert.AreEqual(0, host.Regroup(back), "one whose tick still waits needs none");
        Assert.AreEqual(tick, f.Session.QueryAiTick(f.A));
    }

    [TestMethod]
    public void A_companion_that_leaves_the_group_with_no_row_in_the_scene_keeps_its_own_row()
    {
        using var f = Open(standpointA: (40, 40));
        var host = f.Build(f.Scene(0, Sector(0, 0), [NpcB(f)]) with { Shared = AreaAiEmptyScene.Shared with { Followers = new Group(NpcA(f)) } });
        CollectionAssert.AreEqual(new[] { f.A }, host.RunCompanions.ToArray());
        Assert.AreEqual(1, host.Regroup(f.Scene(0, Sector(0, 0), [NpcB(f)])));
        CollectionAssert.AreEquivalent(new[] { f.A, f.B }, host.Scene.Npcs.Select(n => n.Entity).ToArray());
    }

    private sealed class Ports : IGoalStartPorts
    {
        public bool GatePasses(GoalStartRequest request) => true;
        public bool Loading => false;
        public bool IsDestroyed(string owner) => false;
    }

    // The host's own bookkeeping asks for any run it steps, not for the main run: an NPC that only spreads out is not forgotten with its window.
    [TestMethod]
    [DataRow(GoalType.SpreadOut, true)]
    [DataRow(GoalType.EyeCandy, false)]
    public void A_window_move_keeps_an_npc_whose_only_run_is_a_spread_out(GoalType goal, bool kept)
    {
        using var f = Open();
        var host = f.Build(f.Scene(0, Sector(0, 0), [NpcA(f), NpcB(f)]));
        Assert.IsTrue(f.Session.StartGoal(new(f.A, GoalStarters.NoInterrupt, new GoalFrame(goal)), new Ports()).Started);
        host.Rebind(f.Scene(0, Sector(0, 0), [NpcB(f)]));
        Assert.AreEqual(kept, host.Scene.Npcs.Any(n => n.Entity == f.A));
    }

    [TestMethod]
    public void A_host_serves_one_map()
    {
        using var f = Open();
        var host = f.Build(f.Scene(0, Sector(0, 0), [NpcA(f)]));
        var elsewhere = f.Scene(0, Sector(0, 0), [NpcA(f)]) with { RuntimeMap = Map + 1 };
        Assert.Throws<ArgumentException>(() => host.Rebind(elsewhere));
        Assert.AreEqual(Map, host.Scene.RuntimeMap);
    }

    [TestMethod]
    public void A_resident_goes_home_anywhere_on_the_map_not_only_inside_the_windows_chart_or_the_loaded_sectors()
    {
        // The standpoint (150, 10) is in sector 2, past the window chart's cells (-64 to 127).
        using var window = Open(standpointA: (150, 10));
        var wholeMap = window.Build(window.Scene(0, AreaStepSnapshot.Union([Sector(0, 0), Sector(2, 0)]), [NpcA(window)]));
        wholeMap.RunStandpoints(window.A);
        Assert.AreEqual(CellA, wholeMap.Tile(window.A), "a map without a loaded-sector chart keeps a resident inside its chart");

        using var chart = Open(standpointA: (150, 10));
        chart.Loaded = AreaStepSnapshot.Union([Sector(0, 0), Sector(1, 0), Sector(2, 0)]);
        var host = chart.Build(chart.Scene(0, Sector(0, 0), [NpcA(chart)], withChart: true));
        host.RunStandpoints(chart.A);
        Assert.AreEqual(new CellCoord(150, 10), host.Tile(chart.A), host.TraceOf(chart.A)?.Route);

        using var unloaded = Open(standpointA: (150, 10));
        unloaded.Loaded = Sector(0, 0);
        var held = unloaded.Build(unloaded.Scene(0, Sector(0, 0), [NpcA(unloaded)], withChart: true));
        held.RunStandpoints(unloaded.A);
        // The forced step relocates to the standpoint with no test of the place (ledger WS6, R6844-2).
        Assert.AreEqual(new CellCoord(150, 10), held.Tile(unloaded.A), "a sector that is not loaded holds it too");
        Assert.AreEqual(new CellCoord(150, 10), unloaded.Session.QueryNpcPlace(unloaded.A)!.Value.World, "and the session has it there for the window that comes");
    }

    // The group has no body outside the window; only a script's teleport takes one of its members there.
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Only_a_script_takes_a_member_of_the_companion_group_out_of_the_window_not_its_day_or_night_place(bool loaded)
    {
        var place = new CellCoord(150, 10);
        using var f = Open(standpointA: (place.X, place.Y));
        f.Loaded = loaded ? AreaStepSnapshot.Union([Sector(0, 0), Sector(1, 0), Sector(2, 0)]) : Sector(0, 0);
        var group = new Group(NpcA(f));
        var host = f.Build(f.Scene(0, Sector(0, 0), [NpcB(f)], withChart: true) with { ShowsWindow = true, Shared = AreaAiEmptyScene.Shared with { Followers = group, Companions = () => [(f.A, NpcA(f).Row.Key, NpcA(f).Origin)] } });
        host.RunStandpoints(f.A);
        StringAssert.Contains(host.TraceOf(f.A)?.Route, loaded ? "refused the jump" : "not held", "its route's forced step was asked for and not made");
        Assert.AreEqual(0, group.Sent.Count, "the step of its day does not leave the window");

        host.PlaceTeleported(f.A, place);
        CollectionAssert.AreEqual(new[] { place }, group.Sent, "a script's teleport does");
    }

    // A session with a sector cache over a whole map of 8 × 8 sectors, the NPC's sector loaded.
    private static Fixture WithCache()
    {
        var f = Open();
        var opened = AreaResidency.OpenWhole(f.Session, new(Map), new("test", new(MapResidentRowsStatus.Ready, [new(f.A, SessionResidentKind.Npc, CellA)], ""), new(8, 8)), null);
        Assert.AreEqual(ResidencyStatus.Open, opened!.Residency.Status, opened.Residency.Detail);
        Assert.AreEqual(GameSessionFailure.None, f.Session.TouchSectors(f.Session.Version, new(Map), [CellA]).Failure);
        return f;
    }

    private static bool? Loaded(Fixture f, int sx, int sy) => f.Session.QuerySectorLoaded(new(Map), new(sx, sy));

    [TestMethod]
    public void A_planned_path_touches_the_sectors_it_goes_through_not_only_the_goals()
    {
        using var f = WithCache();
        var host = f.Build(f.Scene(0, Sector(0, 0), [NpcA(f)], withChart: true));
        Assert.IsNull(host.PlanPath(f.A, new(AiPathKind.ToTile, null, new CellCoord(200, 10), 0, false, false)), "the chart holds nothing of the sectors yet");
        Assert.AreEqual(true, Loaded(f, 1, 0), "the sector between the NPC and the goal is locked");
        Assert.AreEqual(true, Loaded(f, 2, 0));
        Assert.AreEqual(true, Loaded(f, 3, 0), "and the goal's");
        Assert.AreEqual(false, Loaded(f, 4, 0), "nothing beyond the goal");
        Assert.AreEqual(false, Loaded(f, 1, 1), "nor beside the line");
        Assert.AreEqual(1, f.Touched, "the chart is told once per plan");
        host.PlanPath(f.A, new(AiPathKind.ToTile, null, new CellCoord(200, 10), 0, false, false));
        Assert.AreEqual(1, f.Touched, "a corridor of loaded sectors touches nothing");
    }

    [TestMethod]
    public void A_long_path_loads_the_nearest_sectors_first_and_at_most_the_limit_at_once()
    {
        using var f = WithCache();
        var host = f.Build(f.Scene(0, Sector(0, 0), [NpcA(f)], withChart: true));
        var far = new AiPathRequest(AiPathKind.ToTile, null, new CellCoord(500, 10), 0, false, false);
        host.PlanPath(f.A, far);
        var loaded = Enumerable.Range(1, 7).Where(x => Loaded(f, x, 0) == true).ToArray();
        CollectionAssert.AreEqual(Enumerable.Range(1, AreaAiHost.PathTouchLimit).ToArray(), loaded, "the four nearest to the NPC");
        host.PlanPath(f.A, far);
        Assert.AreEqual(true, Loaded(f, 7, 0), "the next plan loads the rest of the corridor, the goal's sector included");
        Assert.AreEqual(2, f.Touched);
    }

    [TestMethod]
    public void An_npc_a_window_adds_stands_where_the_session_recorded_it_and_its_route_steps_run_once_a_window_holds_it()
    {
        using var f = Open();
        var host = f.Build(f.Scene(0, Sector(0, 0), [NpcA(f)]));
        host.RunStandpoints(f.B);
        Assert.IsNull(host.Tile(f.B), "no window has held B: the fold's wake-up step finds no row");
        Assert.AreEqual(GameSessionFailure.None, f.Session.RecordNpcPlace(f.Session.Version, new(Map), f.B, new CellCoord(140, 10), NeighborDirection.XPlus).Failure);
        host.Rebind(f.Scene(64, AreaStepSnapshot.Union([Sector(1, 0), Sector(2, 0)]), [NpcB(f)]));
        Assert.AreEqual(new CellCoord(140, 10), host.Tile(f.B), "the place the session holds, as a host built for the window would restore it");

        using var g = Open();
        var gate = g.Build(g.Scene(0, Sector(0, 0), [NpcA(g)]));
        gate.RunStandpoints(g.B);
        var standing = Npc(1, CellB, (135, 10));
        gate.Rebind(g.Scene(64, AreaStepSnapshot.Union([Sector(1, 0), Sector(2, 0)]), [new(g.B, standing, CellB)]));
        gate.RunStandpoints(g.B);
        Assert.AreEqual(new CellCoord(135, 10), gate.Tile(g.B), "the earlier miss was not kept: " + gate.TraceOf(g.B)?.Route);
    }

    [TestMethod]
    public void The_host_forgets_an_npc_that_stands_still_and_runs_nothing_when_its_window_is_left_and_takes_it_back_with_the_window()
    {
        using var f = Open();
        var host = f.Build(f.Scene(0, Sector(0, 0), [NpcA(f)]));
        var second = f.Scene(64, AreaStepSnapshot.Union([Sector(1, 0), Sector(2, 0)]), [NpcB(f)]);
        host.Rebind(second);
        Assert.IsNull(host.Tile(f.A), "A runs nothing and never moved: its row goes with its window");
        CollectionAssert.AreEqual(new[] { f.B }, host.Scene.Npcs.Select(n => n.Entity).ToArray());
        host.Rebind(f.Scene(0, Sector(0, 0), [NpcA(f)]));
        Assert.AreEqual(CellA, host.Tile(f.A));
        CollectionAssert.AreEqual(new[] { f.A }, host.Scene.Npcs.Select(n => n.Entity).ToArray());
    }

    [TestMethod]
    public void The_tick_of_a_forgotten_npc_measures_from_where_it_stands_and_runs_no_heartbeat_far_away()
    {
        using var f = WithCache();
        var heartbeats = 0;
        bool Heartbeat(AiScriptPoint point, string npc) { if (point == AiScriptPoint.Heartbeat && npc == f.A) heartbeats++; return true; }
        var host = f.Build(f.Scene(0, Sector(0, 0), [NpcA(f)], withChart: true) with { Shared = AreaAiEmptyScene.Shared with { Heartbeat = Heartbeat } });
        host.Rebind(f.Scene(64, AreaStepSnapshot.Union([Sector(1, 0), Sector(2, 0)]), [NpcB(f)], withChart: true) with { HeroCell = () => new(140, 10), Shared = AreaAiEmptyScene.Shared with { Heartbeat = Heartbeat } });
        Assert.IsNull(host.Tile(f.A), "the host holds no row of A");
        Assert.AreEqual(78, host.DistanceToPc(f.A), "A stands on its data cell");

        // The fold of A's sector (the open) queued its first tick.
        Assert.AreEqual(Arcanum.Simulation.Clock.ClockMutationDisposition.Changed, f.Session.JumpClocks(f.Session.QueryClockSnapshot().Token, 60_000).Disposition);
        var tick = f.Session.ProcessEvents(host).AiTicks.Single(t => t.Entity == f.A).Tick!;
        Assert.IsFalse(tick.Steps.HasFlag(AiTickSteps.Heartbeat), $"{tick.Steps}");
        Assert.AreEqual(0, heartbeats);
        Assert.AreEqual(AiTickNext.Delay, tick.Next);
        Assert.IsTrue(tick.DelayMs >= AiSchedulerRules.TickDelayMs(78), $"{tick.DelayMs}");

        // RL16: the far path of an NPC whose sector is no longer loaded schedules nothing; the next fold wakes it.
        EvictSectorZero(f);
        Assert.IsFalse(host.SectorLoaded(f.A));
        Assert.AreEqual(Arcanum.Simulation.Clock.ClockMutationDisposition.Changed, f.Session.JumpClocks(f.Session.QueryClockSnapshot().Token, 60_000).Disposition);
        var last = f.Session.ProcessEvents(host).AiTicks.Single(t => t.Entity == f.A).Tick!;
        Assert.AreEqual(AiTickNext.None, last.Next);
        Assert.IsNull(f.Session.QueryAiTick(f.A));
    }

    [TestMethod]
    public void A_forgotten_npc_away_on_another_map_is_far_and_unloaded_and_a_party_member_is_not_measured_from_its_walked_place()
    {
        using var f = WithCache();
        var host = f.Build(f.Scene(0, Sector(0, 0), [NpcA(f)], withChart: true));
        host.Rebind(f.Scene(64, AreaStepSnapshot.Union([Sector(1, 0), Sector(2, 0)]), [NpcB(f)], withChart: true));
        Assert.AreEqual(4, host.DistanceToPc(f.A));

        Assert.AreEqual(GameSessionFailure.None, f.Session.RecordNpcPlace(f.Session.Version, new(Map), f.A, new(100, 12), NeighborDirection.XPlus).Failure);
        Assert.AreEqual(42, host.DistanceToPc(f.A), "its walked place");
        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.ForceJoinParty(f.Session.Version, f.A).Disposition);
        Assert.AreEqual(new CellCoord(62, 10), f.Session.QueryResidentNpcCell(new(Map), f.A, out var away), "a member's walked place is not its place");
        Assert.IsFalse(away);

        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.SetMapChange(f.Session.Version, new(Map), MapChangeKey.ForEntity(f.A, EntityHomes.AwayProperty), Map + 1).Disposition);
        Assert.IsNull(f.Session.QueryResidentNpcCell(new(Map), f.A, out away));
        Assert.IsTrue(away);
        Assert.AreEqual(long.MaxValue, host.DistanceToPc(f.A));
        Assert.IsFalse(host.SectorLoaded(f.A));
    }

    // Loads 16 other sectors, so the least recent one (the NPC's, touched at the open) leaves the 16 slots.
    private static void EvictSectorZero(Fixture f) =>
        Assert.AreEqual(GameSessionFailure.None, f.Session.TouchSectors(f.Session.Version, new(Map),
            [.. Enumerable.Range(0, 8).SelectMany(x => new[] { 1, 2 }.Select(y => new CellCoord(x * 64, y * 64)))]).Failure);

    [TestMethod]
    public void The_runs_of_an_npc_whose_sector_was_evicted_wait_and_planning_does_not_load_its_own_sector()
    {
        using var f = WithCache();
        var host = f.Build(f.Scene(0, Sector(0, 0), [NpcA(f)], withChart: true));
        host.PerformAttack(f.A, AiSchedulerRules.Pc);
        Assert.IsNotNull(host.RunOf(f.A), host.TraceOf(f.A)?.Perform);
        EvictSectorZero(f);
        Assert.AreEqual(false, Loaded(f, 0, 0));
        // ARC-DEV-134: the run is a session run; its steps come due and wait a frame each while the sector is evicted (the passes here run no AI tick: the
        // NPC's heartbeat is not the subject).
        var steps = new FrameStep(f.Session, AreaAiTestSteps.NoAi) { GoalSteps = host };
        var handle = host.RunOf(f.A)!.Handle;
        var due = f.Session.QueryGoalStep(handle);
        steps.AdvanceHost(1000);
        Assert.IsTrue(f.Session.QueryGoalStep(handle) > due, "its steps came due and were queued again");
        Assert.AreEqual(0, host.TakeSteps(), "no step for an NPC that is not alive in the cache");
        Assert.IsNotNull(host.RunOf(f.A), "the run waits");
        host.PlanPath(f.A, new(AiPathKind.ToTile, null, new CellCoord(200, 10), 0, false, false));
        Assert.AreEqual(true, Loaded(f, 1, 0), "the corridor beyond the NPC's sector is touched");
        Assert.AreEqual(false, Loaded(f, 0, 0), "its own sector is the cache's to fold, not the planner's");
        Assert.AreEqual(GameSessionFailure.None, f.Session.TouchSectors(f.Session.Version, new(Map), [CellA]).Failure);
        steps.AdvanceHost(1000);
        Assert.IsTrue(host.TakeSteps() > 0, "the run goes on once the sector is loaded");
    }

    [TestMethod]
    public void A_map_without_a_loaded_chart_touches_nothing()
    {
        using var noChart = WithCache();
        var host = noChart.Build(noChart.Scene(0, Sector(0, 0), [NpcA(noChart)]));
        host.PlanPath(noChart.A, new(AiPathKind.ToTile, null, new CellCoord(200, 10), 0, false, false));
        Assert.AreEqual(false, Loaded(noChart, 1, 0), "a whole map reads its own evidence and touches nothing");
        Assert.AreEqual(0, noChart.Touched);
    }
}
