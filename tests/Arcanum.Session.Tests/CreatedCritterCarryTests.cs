using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

/// <summary>
/// ARC-MAGIC-050 (FM1, FM3, FM12, ledger TI12): a critter the session created that follows the PC is carried by the PC's change of place like any other follower: the original moves
/// each object whole, so the created critter's record is on the destination map at the arrival cell afterwards (one revision with the move), it is a holder of the destination's
/// seed, a critter ordered to wait or one that does not follow stays on its map, and the move is saved with the objects section. Invented prototype numbers, maps and cells only.
/// </summary>
[TestClass]
public sealed class CreatedCritterCarryTests
{
    private static SessionCreatedObject MadeCritter(GameSessionOwner owner, SessionMapId map, CellCoord cell)
    {
        var made = owner.CreateObject(owner.Version, SessionCreatedKind.Critter, 17087, map, cell);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (made.Disposition, made.Failure));
        return made.Object!;
    }

    [TestMethod]
    public void A_following_created_critter_is_an_object_of_the_destination_after_the_move()
    {
        using var owner = Create();
        var pet = MadeCritter(owner, Exterior, new(101, 200));
        var stayer = MadeCritter(owner, Exterior, new(102, 200));
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinParty(owner.Version, pet.Entity).Disposition);
        var list = owner.QueryTransferMoveList(new());
        CollectionAssert.AreEqual(new[] { pet.Entity }, list.Travelling.ToArray());
        var revision = owner.Version.Revision;
        var arrival = new CellCoord(10, 20);
        var moved = owner.ApplyChanges(owner.Version, new ActorPlacement(Cave, arrival, NeighborDirection.XPlus), [], list);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (moved.Disposition, moved.Failure));
        Assert.AreEqual(revision + 1, owner.Version.Revision, "one revision for the move and the object");
        Assert.AreEqual(pet with { Map = Cave, Cell = arrival }, owner.QueryCreatedObject(pet.Entity), "the same object, the same number, on the destination");
        CollectionAssert.AreEqual(new[] { pet }.Select(p => p with { Map = Cave, Cell = arrival }).ToArray(), owner.QueryCreatedObjects(Cave).ToArray());
        CollectionAssert.AreEqual(new[] { stayer }, owner.QueryCreatedObjects(Exterior).ToArray(), "a critter that does not follow stays on its map");
        // Back again: the move goes both ways, and the creation order is kept.
        var back = owner.ApplyChanges(owner.Version, new ActorPlacement(Exterior, new(5, 5), NeighborDirection.XPlus), [], owner.QueryTransferMoveList(new()));
        Assert.AreEqual(GameSessionDisposition.Changed, back.Disposition);
        CollectionAssert.AreEqual(new[] { pet.Entity, stayer.Entity }, owner.QueryCreatedObjects(Exterior).Select(o => o.Entity).ToArray(), "the creation order is kept (the pet was made first)");
        Assert.AreEqual(0, owner.QueryCreatedObjects(Cave).Count);
    }

    // It joined in the frame the hero leaves the map in: no companion group names its arrival, and the cell it walked to is one of the map it left.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void A_walked_critter_arrives_with_the_hero_unless_the_step_names_its_place(bool named)
    {
        using var owner = Create();
        var pet = MadeCritter(owner, Exterior, new(101, 200));
        Assert.AreEqual(GameSessionDisposition.Changed, owner.RecordNpcPlace(owner.Version, Exterior, pet.Entity, new(103, 204), NeighborDirection.YPlus, (3, 4)).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinParty(owner.Version, pet.Entity).Disposition);
        CellCoord arrival = new(10, 20), own = new(11, 20);
        MapChangeEdit[] edits = named ? [new(Cave, SessionNpcPlacement.Key(pet.Entity), SessionNpcPlacement.Encode(own, NeighborDirection.XPlus))] : [];
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ApplyChanges(owner.Version, new ActorPlacement(Cave, arrival, NeighborDirection.XPlus), edits, owner.QueryTransferMoveList(new())).Disposition);
        Assert.AreEqual(named ? own : null, owner.QueryNpcPlace(pet.Entity)?.World);
        Assert.AreEqual((Cave, named ? own : arrival), (owner.QueryObject(pet.Entity)!.Map, owner.QueryObject(pet.Entity)!.Cell));
        Assert.IsNull(owner.QueryNpcOffset(pet.Entity), "the offset stays behind too");
    }

    [TestMethod]
    public void The_moved_critter_is_a_holder_of_the_destinations_seed_and_not_of_the_sources()
    {
        using var owner = Create();
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, new([], [])).Failure);
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Cave, new([], [])).Failure);
        var pet = MadeCritter(owner, Exterior, new(101, 200));
        string[] Holders(SessionMapId map) => owner.QueryMapInventory(map)!.Holders.Select(holder => holder.Entity).ToArray();
        CollectionAssert.AreEqual(new[] { pet.Entity }, Holders(Exterior));
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinParty(owner.Version, pet.Entity).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ApplyChanges(owner.Version, new ActorPlacement(Cave, new(10, 20), NeighborDirection.XPlus), [], owner.QueryTransferMoveList(new())).Disposition);
        CollectionAssert.AreEqual(Array.Empty<string>(), Holders(Exterior));
        CollectionAssert.AreEqual(new[] { pet.Entity }, Holders(Cave));
    }

    [TestMethod]
    public void A_created_critter_ordered_to_wait_or_not_following_stays_and_a_same_map_step_moves_nothing()
    {
        using var owner = Create();
        var pet = MadeCritter(owner, Exterior, new(101, 200));
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinParty(owner.Version, pet.Entity).Disposition);
        // The hero's step inside the map moves no object.
        var same = owner.ApplyChanges(owner.Version, new ActorPlacement(Exterior, new(50, 60), NeighborDirection.XPlus), [], owner.QueryTransferMoveList(new()));
        Assert.AreEqual(GameSessionDisposition.Changed, same.Disposition);
        Assert.AreEqual(pet, owner.QueryCreatedObject(pet.Entity));
        // A follower the move list orders to wait stays (the unconscious ones, FM2).
        var waiting = owner.QueryTransferMoveList(new() { NoFatigue = entity => entity == pet.Entity });
        CollectionAssert.AreEqual(Array.Empty<string>(), waiting.Travelling.ToArray());
        var left = owner.ApplyChanges(owner.Version, new ActorPlacement(Cave, new(1, 1), NeighborDirection.XPlus), [], waiting);
        Assert.AreEqual(GameSessionDisposition.Changed, left.Disposition);
        Assert.AreEqual(pet, owner.QueryCreatedObject(pet.Entity), "it waits on the map the PC left");
    }

    [TestMethod]
    public void The_carried_records_count_against_the_destinations_budget_and_a_refusal_changes_nothing()
    {
        // ARC-SCRIPT-4634: the critter's records go with it in the same step, so they are part of the step's budget check.
        using var owner = Create(new GameSessionLimits(maxChangesPerMap: 2));
        var pet = MadeCritter(owner, Exterior, new(101, 200));
        var flags = MapChangeKey.ForEntity(pet.Entity, "dialog.lf");
        Assert.AreEqual(GameSessionDisposition.Changed, owner.SetMapChange(owner.Version, Exterior, flags, 4).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.SetMapChange(owner.Version, Cave, MapChangeKey.ForSector(1, "test.mark"), 1).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinParty(owner.Version, pet.Entity).Disposition);
        var version = owner.Version;
        // On the cave: its own record, the flags and the step's teleport map of the critter make three.
        var moved = owner.ApplyChanges(owner.Version, new ActorPlacement(Cave, new(10, 20), NeighborDirection.XPlus), [], owner.QueryTransferMoveList(new()));
        Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.BudgetExceeded), (moved.Disposition, moved.Failure));
        Assert.AreEqual(version, owner.Version);
        Assert.AreEqual(pet, owner.QueryCreatedObject(pet.Entity));
        Assert.AreEqual(Exterior, owner.QueryObjectRecordMap(flags));
        Assert.AreEqual(4, owner.QueryMapChange(Exterior, flags));
    }

    // ARC-SCRIPT-4634: one value per key after the move, recorded on the destination; the step's own edit of the key is the newest.
    private static readonly SessionMapId Third = new(81);

    private static (GameSessionOwner Owner, SessionCreatedObject Pet, MapChangeKey Mark) Marked(GameSessionLimits? limits = null)
    {
        var owner = Create(limits);
        var pet = MadeCritter(owner, Exterior, new(101, 200));
        var mark = MapChangeKey.ForEntity(pet.Entity, "test.mark");
        Assert.AreEqual(GameSessionDisposition.Changed, owner.SetMapChange(owner.Version, Exterior, mark, 5).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinParty(owner.Version, pet.Entity).Disposition);
        return (owner, pet, mark);
    }

    private static void MoveToCave(GameSessionOwner owner, params MapChangeEdit[] edits)
    {
        var moved = owner.ApplyChanges(owner.Version, new ActorPlacement(Cave, new(10, 20), NeighborDirection.XPlus), edits, owner.QueryTransferMoveList(new()));
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (moved.Disposition, moved.Failure));
    }

    private static long?[] Rows(GameSessionOwner owner, MapChangeKey key) => [owner.QueryMapChange(Exterior, key), owner.QueryMapChange(Cave, key), owner.QueryMapChange(Third, key)];

    [TestMethod]
    public void A_steps_update_of_a_per_map_key_on_the_source_lands_on_the_destination()
    {
        var (owner, _, mark) = Marked();
        using (owner)
        {
            MoveToCave(owner, new MapChangeEdit(Exterior, mark, 7));
            CollectionAssert.AreEqual(new long?[] { null, 7, null }, Rows(owner, mark));
        }
    }

    [TestMethod]
    public void A_steps_write_on_the_destination_wins_and_the_old_source_row_goes()
    {
        var (owner, _, mark) = Marked();
        using (owner)
        {
            MoveToCave(owner, new MapChangeEdit(Cave, mark, 7));
            CollectionAssert.AreEqual(new long?[] { null, 7, null }, Rows(owner, mark));
        }
    }

    [TestMethod]
    public void A_steps_removal_returns_the_key_to_its_baseline_everywhere()
    {
        var (owner, _, mark) = Marked();
        using (owner)
        {
            MoveToCave(owner, new MapChangeEdit(Exterior, mark, null));
            CollectionAssert.AreEqual(new long?[] { null, null, null }, Rows(owner, mark));
        }
    }

    [TestMethod]
    public void The_steps_last_edit_of_a_key_wins_even_when_it_repeats_the_stored_value()
    {
        var (owner, _, mark) = Marked();
        using (owner)
        {
            // B = 7, then A = 5 (the stored value): the newest is 5.
            MoveToCave(owner, new MapChangeEdit(Cave, mark, 7), new MapChangeEdit(Exterior, mark, 5));
            CollectionAssert.AreEqual(new long?[] { null, 5, null }, Rows(owner, mark));
        }
    }

    [TestMethod]
    public void A_write_aimed_at_another_map_lands_where_the_critter_stands_and_the_carry_counts_it_once()
    {
        // Two slots a map: the cave takes the mark and the step's teleport map of the critter, each once.
        var (owner, pet, mark) = Marked(new GameSessionLimits(maxChangesPerMap: 2));
        using (owner)
        {
            Assert.AreEqual(GameSessionDisposition.Changed, owner.SetMapChange(owner.Version, Third, mark, 6).Disposition);
            CollectionAssert.AreEqual(new long?[] { 6, null, null }, Rows(owner, mark), "one object, one place: the write lands on the map it stands on");
            MoveToCave(owner);
            CollectionAssert.AreEqual(new long?[] { null, 6, null }, Rows(owner, mark));
            Assert.AreEqual(2, owner.QueryMapChanges(Cave).Count);
            Assert.AreEqual(Cave, owner.QueryObjectRecordMap(MapChangeKey.ForEntity(pet.Entity, "npc.teleport")));
            // On the cave, a write that still names the map it left lands on the cave.
            Assert.AreEqual(GameSessionDisposition.Changed, owner.SetMapChange(owner.Version, Exterior, mark, 8).Disposition);
            CollectionAssert.AreEqual(new long?[] { null, 8, null }, Rows(owner, mark));
        }
    }

    [TestMethod]
    public void A_removal_naming_another_map_removes_the_critters_one_row_during_a_move_and_alone()
    {
        var (owner, pet, mark) = Marked();
        using (owner)
        {
            var flags = MapChangeKey.ForEntity(pet.Entity, "dialog.lf");
            Assert.AreEqual(GameSessionDisposition.Changed, owner.SetMapChange(owner.Version, Exterior, flags, 4).Disposition);
            // In the step: a removal of the object field naming an empty third map removes its one record (it is not carried).
            MoveToCave(owner, new MapChangeEdit(Third, flags, null));
            Assert.IsNull(owner.QueryObjectRecordMap(flags));
            CollectionAssert.AreEqual(new long?[] { null, 5, null }, Rows(owner, mark));
            // Alone: a removal of the per-map key naming the map it left removes its row on the cave.
            Assert.AreEqual(GameSessionDisposition.Changed, owner.ClearMapChange(owner.Version, Exterior, mark).Disposition);
            CollectionAssert.AreEqual(new long?[] { null, null, null }, Rows(owner, mark));
        }
    }

    [TestMethod]
    public void A_write_aimed_at_a_roomy_map_is_checked_against_the_full_map_the_critter_stands_on()
    {
        // One slot a map: the exterior is full with the mark; the third map is empty.
        var (owner, pet, _) = Marked(new GameSessionLimits(maxChangesPerMap: 1));
        using (owner)
        {
            var other = MapChangeKey.ForEntity(pet.Entity, "test.other");
            var version = owner.Version;
            var alone = owner.SetMapChange(owner.Version, Third, other, 1);
            Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.BudgetExceeded), (alone.Disposition, alone.Failure));
            // The same in a batch (the item scripts' and traps' edits go through the same placed batch for their check and their commit).
            var batch = owner.ApplyChanges(owner.Version, null, [new MapChangeEdit(Third, other, 1)]);
            Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.BudgetExceeded), (batch.Disposition, batch.Failure));
            Assert.AreEqual(version, owner.Version);
            Assert.AreEqual(0, owner.QueryMapChanges(Third).Count);
        }
    }

    [TestMethod]
    public void Edits_of_a_critter_spelling_the_session_does_not_hold_are_kept_on_every_map_they_name()
    {
        using var owner = Create();
        var mark = MapChangeKey.ForEntity("oid:critter:99", "test.mark");
        Assert.IsNull(owner.QueryCreatedObject("oid:critter:99"));
        var batch = owner.ApplyChanges(owner.Version, null, [new MapChangeEdit(Exterior, mark, 1), new MapChangeEdit(Cave, mark, 2)]);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (batch.Disposition, batch.Failure));
        CollectionAssert.AreEqual(new long?[] { 1, 2, null }, Rows(owner, mark));
    }

    [TestMethod]
    public void An_ordinary_batch_and_a_transfer_without_created_travellers_pass_through_unchanged_without_allocating()
    {
        var (owner, pet, _) = Marked();
        using (owner)
        {
            IReadOnlyList<MapChangeEdit> edits =
            [
                new MapChangeEdit(Exterior, MapChangeKey.ForEntity("oid:12", "test.mark"), 3),
                new MapChangeEdit(Exterior, MapChangeKey.ForEntity("oid:critter:99", "test.mark"), 4),
                new MapChangeEdit(Cave, MapChangeKey.ForEntity("oid:13", "test.mark"), null),
            ];
            var travelling = new HashSet<string>(StringComparer.Ordinal) { "oid:12", "oid:critter:99" };
            IReadOnlyCollection<string> listed = new[] { "oid:13", pet.Entity };
            // Warm up (JIT, the dictionary lookups), then measure.
            owner.PlaceCreatedCritterEdits(edits);
            owner.CarryCreatedCritterRecords(edits, travelling, Cave);
            owner.CarryCreatedCritterRecords(edits, listed, Exterior);
            var before = GC.GetAllocatedBytesForCurrentThread();
            var placed = owner.PlaceCreatedCritterEdits(edits);
            var carried = owner.CarryCreatedCritterRecords(edits, travelling, Cave);
            var staying = owner.CarryCreatedCritterRecords(edits, listed, Exterior);
            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.AreEqual(0L, allocated);
            Assert.AreSame(edits, placed);
            Assert.AreSame(edits, carried);
            Assert.AreSame(edits, staying, "a created critter already on the destination leaves nothing to carry");
        }
    }

    [TestMethod]
    public void The_moved_critter_is_saved_on_its_new_map()
    {
        using var owner = Create();
        var pet = MadeCritter(owner, Exterior, new(101, 200));
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinParty(owner.Version, pet.Entity).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ApplyChanges(owner.Version, new ActorPlacement(Cave, new(10, 20), NeighborDirection.XPlus), [], owner.QueryTransferMoveList(new())).Disposition);
        using var back = Restore(Decode(GameSessionSnapshotCodec.Encode(owner.Capture())));
        Assert.AreEqual(pet with { Map = Cave, Cell = new(10, 20) }, back.QueryCreatedObject(pet.Entity));
        Assert.AreEqual(0, back.QueryCreatedObjects(Exterior).Count);
    }
}
