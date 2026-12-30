using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Clock;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.World.Tests.AreaAiHostRebindTests;
using static Arcanum.World.Tests.CreatedCritterFlight5631Tests;

using FlightWorld = Arcanum.World.Tests.CreatedCritterFlight5631Tests.World;

namespace Arcanum.World.Tests;

/// <summary>
/// The body of a companion that died on its home map is an NPC of the AI host again and lies on the cell it died on (ledger CW11, 0x45DA20: the kill writes no location), in play and after a load, not on the
/// cell its map data stores it on. Synthetic rows on invented cells (ARC-COMBAT-6228).
/// </summary>
[TestClass]
public sealed class FallenCompanionCell6228Tests
{
    private static readonly CellCoord Stored = new(62, 10), Died = new(50, 15), Pulled = new(51, 16);

    private static void Changed(GameSessionDisposition disposition) => Assert.AreEqual(GameSessionDisposition.Changed, disposition);

    private static AreaAiHost Hosted(Fixture f, AreaAiNpc npc, bool led) => f.Build(SceneOf(f, npc, led));

    private static AreaAiScene SceneOf(Fixture f, AreaAiNpc npc, bool led)
    {
        // The roster the viewer and the quest kit give a scene: the party order still holds the dead companion, which nobody leads any more.
        var scene = f.Scene(0, Sector(0, 0), WorldAssembly.AiRoster(f.Session, f.Contents, led ? new HashSet<AreaObjectKey> { npc.Row.Key } : []));
        return led ? scene with { Shared = scene.Shared with { Followers = new AreaAiRouteTests.Walks(npc) } } : scene;
    }

    // The group's last word on a dead companion before it is built without it (AreaCompanionGroup.RecordFallen), and the host's scene without the companion.
    private static void DiesAndLeavesTheGroup(Fixture f, AreaAiHost host, AreaAiNpc npc, CellCoord at)
    {
        Changed(f.Session.Kill(f.Session.Version, SessionLifeTarget.Critter(npc.Entity, new LifeFacts(), default)).Disposition);
        Changed(f.Session.ApplyChanges(f.Session.Version, null, [.. AreaCompanionPlacement.Edits(npc.Entity, new(Map), npc.Origin, new(Map), at, NeighborDirection.YPlus)]).Disposition);
        Assert.AreEqual(1, host.Regroup(SceneOf(f, npc, led: false)));
    }

    private static (long? Companion, long? Walked) Recorded(GameSessionOwner session, string entity) =>
        (session.QueryMapChange(new(Map), AreaCompanionPlacement.Key(entity)), session.QueryMapChange(new(Map), SessionNpcPlacement.Key(entity)));

    [TestMethod]
    public void It_lies_where_it_died_in_play_and_after_a_load_and_later_where_it_was_pulled()
    {
        using var f = Open();
        var npc = NpcA(f);
        Changed(f.Session.ForceJoinParty(f.Session.Version, f.A).Disposition);
        var host = Hosted(f, npc, led: true);
        DiesAndLeavesTheGroup(f, host, npc, Died);
        Assert.AreEqual(Died, host.Tile(f.A), "in play");
        Assert.AreEqual(NeighborDirection.YPlus, host.Movers.Of(f.A)!.Facing);
        Assert.AreEqual(((long X, long Y))(Died.X, Died.Y), AreaLiveCell.Of(f.RowA, null, host), "whoever asks for the row's cell");

        using var loaded = f.Reload();
        var again = Hosted(loaded, npc, led: false);
        Assert.AreEqual(Died, again.Tile(f.A), "after a load");

        Assert.IsTrue(again.PlaceBody(f.A, Pulled));
        Assert.AreEqual((SessionNpcPlacement.Encode(Pulled, NeighborDirection.YPlus), (long?)null), Recorded(loaded.Session, f.A), "the companion's record is the one kept up to date");
        using var later = loaded.Reload();
        Assert.AreEqual(Pulled, Hosted(later, npc, led: false).Tile(f.A), "pulled, then a load");
    }

    // One that died exactly on its stored cell and facing has no companion cell until it is pulled; the session's residency says the same as the host (ARC-COMBAT-6537).
    [TestMethod]
    public void The_residency_has_one_that_died_on_its_stored_cell_where_it_was_pulled()
    {
        using var f = Open();
        var npc = NpcA(f);
        var opened = AreaResidency.OpenWhole(f.Session, new(Map), new("test", new(MapResidentRowsStatus.Ready, [new(f.A, SessionResidentKind.Npc, Stored)], ""), new(8, 8)), null);
        Assert.AreEqual(ResidencyStatus.Open, opened!.Residency.Status, opened.Residency.Detail);
        Changed(f.Session.ForceJoinParty(f.Session.Version, f.A).Disposition);
        var host = Hosted(f, npc, led: true);
        Changed(f.Session.Kill(f.Session.Version, SessionLifeTarget.Critter(f.A, new LifeFacts(), default)).Disposition);
        Assert.AreEqual(1, host.Regroup(SceneOf(f, npc, led: false)));
        Assert.AreEqual(((long?)null, (long?)null), Recorded(f.Session, f.A), "nothing recorded at the death");
        Assert.AreEqual(Stored, f.Session.QueryResidentNpcCell(new(Map), f.A, out _), "where it died");

        Assert.IsTrue(host.PlaceBody(f.A, Pulled));
        Assert.AreEqual((SessionNpcPlacement.Encode(Pulled, npc.MapFacing), (long?)null), Recorded(f.Session, f.A), "the pull is the companion's record (ARC-COMBAT-6696)");
        Assert.AreEqual(Pulled, host.Tile(f.A));
        Assert.AreEqual(Pulled, f.Session.QueryResidentNpcCell(new(Map), f.A, out _));
        Assert.AreEqual(Pulled, f.Session.QueryResidents(new(Map)).Residents.Single(r => r.Entity == f.A).Cell);
    }

    // One map number, two windows: the hero went on to the one without the body's row, in play or by a load, and the game day of its decay passes there (0x45EB50, ledger R6498-1; ARC-COMBAT-6696).
    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    public void One_that_died_on_its_stored_cell_and_was_pulled_decays_in_another_window(bool load, bool diedElsewhere)
    {
        using var f = Open();
        var npc = NpcA(f);
        var died = diedElsewhere ? Died : npc.Origin;
        Changed(f.Session.ForceJoinParty(f.Session.Version, f.A).Disposition);
        var host = Hosted(f, npc, led: true);
        if (diedElsewhere) DiesAndLeavesTheGroup(f, host, npc, Died);
        else
        {
            Changed(f.Session.Kill(f.Session.Version, SessionLifeTarget.Critter(f.A, new LifeFacts(), default)).Disposition);
            Assert.AreEqual(1, host.Regroup(SceneOf(f, npc, led: false)));
        }
        Assert.AreEqual(died, host.Tile(f.A));
        Assert.IsTrue(host.PlaceBody(f.A, Pulled));

        var own = new AreaInventoryMap(Map, f.Contents.Seed with { Window = true }, new Dictionary<string, AreaObjectRecord> { [f.A] = f.RowA, [f.B] = f.RowB });
        var shown = new AreaInventoryMap(Map, new([], []) { Window = true }, new Dictionary<string, AreaObjectRecord>());
        using var loaded = load ? f.Reload() : null;
        var session = loaded?.Session ?? f.Session;
        var inventory = new AreaInventoryHost([shown], records: new HomeWindow(own));
        Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
        inventory.AttachFallenHolders(session, Map);
        var combat = new AreaCombatHost(inventory, session: () => session);
        AreaAiHost? there = null;
        var events = new AreaEventWorld(() => combat, () => null, ai: () => there);
        there = new AreaAiHost(session, f.Scene(64, Sector(1, 0), []), events, new AreaCombatWorld(Map, () => [], _ => null));
        Assert.IsNull(there.BodyCell(new(Map), f.A), "the host of the other window does not hold it");

        Assert.AreEqual(ClockMutationDisposition.Changed, session.JumpClocks(session.QueryClockSnapshot().Token, BloodPoolRules.CritterDecayDelayMs).Disposition);
        var fired = session.ProcessEvents(events).BodyDecays.SingleOrDefault(decay => decay.Entity == f.A);
        Assert.AreEqual(SessionBodyDecayOutcome.Removed, fired?.Outcome);
        Assert.IsTrue(AreaUseScriptHost.Destroyed(session, Map, f.A));
        Assert.IsFalse(session.QueryBodyDecays().Any(decay => decay.Entity == f.A));
    }

    private sealed class HomeWindow(AreaInventoryMap window) : IMapRecordSource
    {
        public MapRecordsLoad Load(int runtimeMap, CancellationToken token) => new(null, "the shown window is given");
        public MapRecordsLoad LoadAround(int runtimeMap, string entity, CancellationToken token) => new(window, string.Empty);
    }

    [TestMethod]
    public void Only_a_living_follower_is_led_and_no_npc_of_the_host()
    {
        using var f = Open();
        Changed(f.Session.ForceJoinParty(f.Session.Version, f.A).Disposition);
        string[] Roster() => [.. WorldAssembly.AiRoster(f.Session, f.Contents, new HashSet<AreaObjectKey>()).Select(n => n.Entity)];
        CollectionAssert.AreEqual(new[] { f.B }, Roster());
        Changed(f.Session.Kill(f.Session.Version, SessionLifeTarget.Critter(f.A, new LifeFacts(), default)).Disposition);
        Assert.IsTrue(f.Session.QueryCompanion(f.A).LedByPc, "the party order keeps it");
        CollectionAssert.AreEqual(new[] { f.A, f.B }, Roster());
    }

    // The body of a companion of another map or window is found by its companion cell, never through the host (as after a load): the shown map's lookups by row do not know it is dead, so a host that held it would stop shots at it.
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void One_without_a_row_on_the_shown_map_leaves_the_host_dead_and_joins_it_alive(bool dies)
    {
        using var f = Open();
        var own = NpcA(f);
        var visitor = new AreaAiNpc("oid:" + new string('9', 64), NpcWith(new(new('9', 64), Map + 1, AreaSourceKind.Mobile, 1, 9, 900, new('9', 64), 100), Stored, (1, 1)), Stored);
        Changed(f.Session.ForceJoinParty(f.Session.Version, visitor.Entity).Disposition);
        var scene = f.Scene(0, Sector(0, 0), [own]);
        var host = f.Build(scene with { Shared = scene.Shared with { Followers = new AreaAiRouteTests.Walks(visitor) } });
        Changed(f.Session.ApplyChanges(f.Session.Version, null, [.. AreaCompanionPlacement.Edits(visitor.Entity, new(Map + 1), Stored, new(Map), Died, NeighborDirection.YPlus)]).Disposition);
        if (dies) Changed(f.Session.Kill(f.Session.Version, SessionLifeTarget.Critter(visitor.Entity, new LifeFacts(), default)).Disposition);
        Assert.AreEqual(dies ? 0 : 1, host.Regroup(scene));
        Assert.AreEqual(!dies, host.Scene.Npcs.Any(n => n.Entity == visitor.Entity));
        Assert.AreEqual(dies ? null : Died, host.Movers.Of(visitor.Entity)?.Cell);
    }

    [TestMethod]
    public void A_window_without_its_row_takes_the_body_from_the_host_and_one_with_it_gives_it_back()
    {
        using var f = Open();
        var npc = NpcA(f);
        Changed(f.Session.ForceJoinParty(f.Session.Version, f.A).Disposition);
        var host = Hosted(f, npc, led: true);
        DiesAndLeavesTheGroup(f, host, npc, Died);
        host.Rebind(f.Scene(64, Sector(1, 0), []));
        Assert.IsFalse(host.Scene.Npcs.Any(n => n.Entity == f.A));
        Assert.IsNull(host.Movers.Of(f.A));
        host.Rebind(SceneOf(f, npc, led: false));
        Assert.AreEqual(Died, host.Tile(f.A));
    }

    [TestMethod]
    public void A_created_companions_body_stays_the_hosts_though_the_scene_lists_no_created_critter()
    {
        using var f = Open();
        var made = f.Session.CreateObject(f.Session.Version, SessionCreatedKind.Critter, 28359, new(Map), Stored).Object!.Entity;
        var npc = new AreaAiNpc(made, FlightWorld.CreatedRow(made, Stored), Stored);
        Changed(f.Session.ForceJoinParty(f.Session.Version, made).Disposition);
        Changed(f.Session.ApplyChanges(f.Session.Version, null, [new(new(Map), AreaCompanionPlacement.Key(made), AreaCompanionPlacement.Encode(Died, NeighborDirection.XPlus))]).Disposition);
        var scene = f.Scene(0, Sector(0, 0), [NpcA(f)]);
        var host = f.Build(scene with { Shared = scene.Shared with { Followers = new AreaAiRouteTests.Walks(npc) } });
        Changed(f.Session.Kill(f.Session.Version, SessionLifeTarget.Critter(made, new LifeFacts(), default)).Disposition);
        Assert.AreEqual(1, host.Regroup(scene));
        Assert.IsTrue(host.Scene.Npcs.Any(n => n.Entity == made));
        // With ARC-WORLD-6229: the body lies on its death cell for a host built anew, and on the cell it is pulled to after it.
        Assert.AreEqual(Died, f.Build(f.Scene(0, Sector(0, 0), [npc])).Tile(made));
        Changed(f.Session.RecordNpcPlace(f.Session.Version, new(Map), made, Pulled, NeighborDirection.YPlus).Disposition);
        Assert.AreEqual(Pulled, f.Build(f.Scene(0, Sector(0, 0), [npc])).Tile(made));
    }

    [TestMethod]
    public void The_later_place_of_an_older_save_wins()
    {
        using var f = Open();
        Changed(f.Session.ApplyChanges(f.Session.Version, null,
        [
            .. AreaCompanionPlacement.Edits(f.A, new(Map), Stored, new(Map), Died, NeighborDirection.YPlus).Where(edit => edit.Value is not null),
            new(new(Map), SessionNpcPlacement.Key(f.A), SessionNpcPlacement.Encode(Pulled, NeighborDirection.XPlus)),
        ]).Disposition);
        Assert.AreEqual(Pulled, Hosted(f, NpcA(f), led: false).Tile(f.A));
    }

    [TestMethod]
    public void A_created_critter_and_an_npc_without_a_companion_cell_keep_the_hosts_record_only()
    {
        using var f = Open();
        var made = f.Session.CreateObject(f.Session.Version, SessionCreatedKind.Critter, 28359, new(Map), Stored).Object!.Entity;
        Changed(f.Session.ApplyChanges(f.Session.Version, null, [new(new(Map), AreaCompanionPlacement.Key(made), AreaCompanionPlacement.Encode(Died, NeighborDirection.XPlus))]).Disposition);
        Changed(f.Session.RecordNpcPlace(f.Session.Version, new(Map), made, Pulled, NeighborDirection.YPlus).Disposition);
        Changed(f.Session.RecordNpcPlace(f.Session.Version, new(Map), f.A, Pulled, NeighborDirection.YPlus).Disposition);
        var place = SessionNpcPlacement.Encode(Pulled, NeighborDirection.YPlus);
        Assert.AreEqual(((long?)null, (long?)place), Recorded(f.Session, made));
        Assert.AreEqual(((long?)null, (long?)place), Recorded(f.Session, f.A));
    }

    [TestMethod]
    public void An_arrow_in_flight_at_it_ends_on_the_body()
    {
        using var world = new FlightWorld();
        var f = world.Fixture;
        var npc = new AreaAiNpc(f.B, f.RowB, new((int)f.RowB.WorldX!.Value, (int)f.RowB.WorldY!.Value));
        Changed(world.Session.ForceJoinParty(world.Session.Version, f.B).Disposition);
        var host = Hosted(f, npc, led: true);
        (world.Cells[f.A], world.Cells[f.B]) = (From, To);
        var bow = world.Session.NextObjectEntity(SessionObjectOrigin.Made)!;
        Assert.IsNotNull(world.Session.CreateMadeItem(new(bow, Dagger, SessionCreatePlace.NpcList, new SessionItemWeight(1, 0, 0), Holder: f.A)));
        var shot = Shoot(world, f.A, bow, f.B);
        for (var tries = 0; tries < 300 && world.Session.QueryNpcShot(shot) is { Hit: false }; tries++) { world.Session.EndShot(shot); shot = Shoot(world, f.A, bow, f.B); }
        Assert.IsTrue(world.Session.QueryNpcShot(shot) is { Hit: true }, "a hit within the bounded run");
        Assert.IsTrue(Launch(world, f.A, f.B, shot, thrown: false), "launched");

        DiesAndLeavesTheGroup(f, host, npc, To);
        world.Cells.Remove(f.B);
        world.Standing = row => AreaLiveCell.Of(row, null, host) is var (x, y) ? new((int)x, (int)y) : null;
        world.Fly();
        var end = world.Flights.Ends.Single();
        Assert.AreEqual((shot, ProjectileStrikeKind.Target), (end.Shot, end.Strike));
    }
}
