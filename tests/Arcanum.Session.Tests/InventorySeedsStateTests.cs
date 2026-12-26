using System.Runtime.CompilerServices;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.HeroStateTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

// Where the items of a session come from and where they go: the lists a map begins with, the moves between the hero, the holders and the ground, the junk piles, pools of blood and created objects with the
// numbers they got. What a save after such moves holds and what reading the lists costs. The hero is the half-elf fixture; entities, prototypes and numbers are invented.
[TestClass]
public sealed class InventorySeedsStateTests
{
    // The save of Moved() as the code before the own methods of InventoryDomain wrote it (save schema 115). A change of the save schema changes how this save is written
    // (the old text still loads through the upgrade): that change, and no other, writes it anew from Moved(). When the text differs without one, correct the code, not the file.
    private const string SavedText = "InventorySeedsBeforeOwnMethods.json";
    private const string Merchant = "merchant", Guard = "guard", Chest = "chest", Wolf = "oid:wolf";
    private static readonly CellCoord Heap = new(120, 210), Lone = new(130, 220);
    private static readonly SessionInsertCheck Accept = _ => SessionInsertVerdict.Accepted;
    private static readonly SessionItemKind Herb = new(SessionItemType.Food, 10094, 2500, 32500);

    private sealed class OpenMap : IDropMap
    {
        public CellCoord? Step(CellCoord from, int rotation) => new(from.X + rotation, from.Y);
        public DropPath Path(CellCoord from, CellCoord to, DropOwner who) => DropPath.None;
        public bool HasCritter(CellCoord cell) => false;
    }

    private static SessionSeedItem Item(string entity, SessionItemType type, int prototype, int location, CellCoord? cell = null) =>
        new(entity, new SessionItemFacts(new(type, prototype, 10, 20), 3, 2, location, null, []), cell);

    private static SessionMapInventorySeed Seed() => new(
        [
            new(Merchant, SessionHolderKind.Npc, false, false, [], ["ledger", "tall"]),
            new(Guard, SessionHolderKind.Npc, false, false, [], ["club", "coat"]),
            new(Chest, SessionHolderKind.Container, false, false, [], ["box", "bread"]),
        ],
        [
            Item("ledger", SessionItemType.Written, 5242, 7), Item("tall", SessionItemType.Generic, 5004, 40),
            Item("club", SessionItemType.Weapon, 3001, 1004), Item("coat", SessionItemType.Armor, 3006, 1006),
            Item("box", SessionItemType.Generic, 5001, 50), Item("bread", SessionItemType.Food, 5002, 0),
            Item("apple", SessionItemType.Food, 3600, -1, new(90, 200)), Item("gem", SessionItemType.Generic, 3601, -1, new(91, 200)), Item("rock", SessionItemType.Generic, 3602, -1, new(92, 200)),
        ]);

    private static string Done(InventoryMutationResult result)
    {
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (result.Disposition, result.Failure));
        return result.Item!;
    }

    private static SessionCreatedObject Made(SessionCreatedObjectResult result)
    {
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (result.Disposition, result.Failure));
        return result.Object!;
    }

    // The hero drops items onto one cell, takes one back, gives a kit item, a taken one and a made one away and gets one back; NPCs pick up and hand on; items are created, moved and destroyed;
    // scenery, three critters (a summoned one is destroyed and leaves its item on the ground, another one takes its item with it) and two pools of blood come, and one of each goes.
    private static GameSessionOwner Moved()
    {
        var owner = CreateWith(HalfElf());
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, Seed()).Failure);
        Done(owner.PickUpItem(owner.Version, "apple", Accept));
        foreach (var item in new[] { "kit:2", "apple", "kit:3" }) owner.PlaceHeroItem(item, Heap);
        Done(owner.LootItem(owner.Version, "junk:1", "apple", Accept));
        Done(owner.PickUpItem(owner.Version, "rock", Accept));
        owner.PlaceHeroItem("rock", Lone);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.MoveGroundItem(owner.Version, "rock", new(131, 220)).Disposition);
        Done(owner.GiveItemToNpc(owner.Version, Merchant, "kit:1", Accept));
        Done(owner.GiveItemToNpc(owner.Version, Merchant, "apple", Accept));
        Done(owner.TakeItemFromNpc(owner.Version, Merchant, "tall", Accept));
        Done(owner.TakeItemFromNpc(owner.Version, Merchant, "kit:1", Accept));
        Done(owner.PickUpItemByNpc(owner.Version, Guard, "gem", Accept));
        Done(owner.PickUpItemByNpc(owner.Version, Guard, "rock", Accept));
        Done(owner.HandItemBetweenNpcs(owner.Version, Merchant, Guard, "ledger", Accept));
        Done(owner.HandItemBetweenNpcs(owner.Version, Merchant, Guard, "apple", Accept));
        var herb = Done(owner.CreateGroundItem(owner.Version, Herb, Exterior, Lone, new OpenMap()));
        Done(owner.PickUpItem(owner.Version, herb, Accept));
        Done(owner.CreateGroundItem(owner.Version, Herb, Exterior, Lone, new OpenMap()));

        var gone = Made(owner.CreateObject(owner.Version, SessionCreatedKind.Scenery, 4100, Exterior, new(100, 200)));
        Made(owner.CreateObject(owner.Version, SessionCreatedKind.EyeCandy, 5200, Exterior, new(101, 200)));
        Assert.AreEqual(GameSessionDisposition.Changed, owner.DestroyCreatedObject(owner.Version, gone.Entity).Disposition);
        var wolf = Made(owner.CreateSummonedCritter(owner.Version, 28359, Exterior, new(102, 200), null, null)).Entity;
        var bear = Made(owner.CreateSummonedCritter(owner.Version, 28360, Exterior, new(103, 200), null, null)).Entity;
        Done(owner.AddItemToNpc(owner.Version, wolf, Herb, Accept));
        var boar = Made(owner.CreateCritterNear(owner.Version, 28361, Exterior, new(104, 200), new OpenMap())).Entity;
        Done(owner.AddItemToNpc(owner.Version, bear, Herb, Accept));
        Done(owner.AddItemToNpc(owner.Version, boar, Herb, Accept));
        foreach (var critter in new[] { bear, boar }) Assert.AreEqual(GameSessionDisposition.Changed, owner.DestroyCreatedObject(owner.Version, critter).Disposition);

        foreach (var npc in new[] { Merchant, Wolf })
        {
            var target = SessionLifeTarget.Critter(npc, new LifeFacts(), default);
            Assert.AreEqual(GameSessionDisposition.Changed, owner.Kill(owner.Version, target).Disposition);
            Assert.AreEqual(GameSessionDisposition.Changed, owner.LeaveBloodPool(owner.Version, npc, Exterior, new(105, 200), 12, -7, default).Disposition);
        }
        Assert.AreEqual(GameSessionDisposition.Changed, owner.Heal(owner.Version, SessionLifeTarget.Critter(Wolf, new LifeFacts(), default), new LifeHeal { Full = true, Resurrect = true }).Disposition);
        Done(owner.LootItem(owner.Version, Chest, "bread", Accept));
        owner.PlaceHeroItem("bread", Heap);
        Assert.AreEqual(GameSessionFailure.None, owner.DestroyItem(owner.Version, "gem", new(10, 0, 0, false)).Failure);
        Assert.AreEqual(GameSessionFailure.None, owner.DestroyItem(owner.Version, "kit:3", new(10, 0, 0, false)).Failure);
        return owner;
    }

    [TestMethod]
    public void A_save_from_before_the_state_was_closed_loads_and_is_written_again_as_it_was()
    {
        using var owner = Moved();
        var saved = owner.Capture();
        // The save holds what this file is about; an empty list would prove nothing.
        Assert.IsTrue(saved.Objects.BloodPools.Count == 1 && saved.Objects.LastPoolNumber == 2 && saved.Objects.Created.Count == 2 && saved.Objects.LastCreatedNumber == 5 && saved.Objects.LastJunkNumber == 1 && saved.Objects.JunkPiles.Single().Items.Count == 2, "piles, pools, created objects");
        Assert.AreEqual("given 3, placed 4, dropped 3, discarded 5", $"given {saved.Inventory.Given.Count}, placed {saved.Inventory.Placed.Count}, dropped {saved.Inventory.LastDrops.Count}, discarded {saved.Inventory.LastDiscardedMade}");
        var text = File.ReadAllText(Saved());
        Assert.AreEqual(text, GameSessionSnapshotCodec.Encode(saved), "the same acts end in the same save");
        using var restored = Restore(Decode(text));
        // The two dying critters are in the middle of a goal: a load sets the next step of each anew, which takes two numbers of the event queue. All else is the same text.
        Assert.AreEqual(text.Replace("\"nextSequence\":16,", "\"nextSequence\":18,"), GameSessionSnapshotCodec.Encode(restored.Capture()));
    }

    [TestMethod]
    public void A_refused_state_names_its_first_faulty_part()
    {
        using var owner = Moved();
        var sound = owner.Capture().Objects;
        const long Now = 1_000_000_000;
        GameSessionFailure Of(SessionJunkPile[]? piles = null, SessionBloodPool[]? pools = null, SessionCreatedObject[]? created = null, int junk = 1, int pool = 2, int made = 5)
        {
            Assert.AreEqual(GameSessionFailure.None, InventoryDomain.Restore(owner.Capture().Inventory, true, new(), new HashSet<string>(), out var inventory));
            var saved = new SessionObjectRecords(piles ?? [.. sound.JunkPiles], pools ?? [.. sound.BloodPools], junk, pool, null, null, created ?? [.. sound.Created], made);
            var failure = inventory.RestoreJunkPiles(saved.JunkPiles, new HashSet<string>());
            if (failure == GameSessionFailure.None) failure = inventory.RestoreBloodPools(saved.BloodPools, true, Now);
            if (failure == GameSessionFailure.None) failure = inventory.RestoreObjectMarks(saved);
            return failure != GameSessionFailure.None ? failure : inventory.RestoreCreatedObjects(saved, Now);
        }
        const GameSessionFailure Invalid = GameSessionFailure.InvalidSnapshot, TooMany = GameSessionFailure.BudgetExceeded;
        Assert.AreEqual(GameSessionFailure.None, Of());
        var (heap, blood, thing) = (sound.JunkPiles[0], sound.BloodPools[0], sound.Created[0]);
        Assert.AreEqual(Invalid, Of(piles: [heap, heap]));
        Assert.AreEqual(Invalid, Of(piles: [heap with { Cell = Lone }]), "its items lie elsewhere");
        Assert.AreEqual(TooMany, Of(piles: new SessionJunkPile[SessionJunkPile.MaxPiles + 1]));
        Assert.AreEqual(Invalid, Of(pools: [blood, blood]));
        Assert.AreEqual(TooMany, Of(pools: new SessionBloodPool[SessionBloodPool.MaxPools + 1]));
        Assert.AreEqual(Invalid, Of(created: [thing, thing]));
        Assert.AreEqual(TooMany, Of(created: new SessionCreatedObject[SessionCreatedObject.MaxObjects + 1]));
        foreach (var (junk, pool, made) in new[] { (-1, 2, 5), (1, -1, 5), (1, 2, -1) }) Assert.AreEqual(Invalid, Of(junk: junk, pool: pool, made: made));
    }

    [TestMethod]
    public void A_move_is_one_act_and_tells_who_weighs_the_load_before_it()
    {
        var inventory = new InventoryDomain();
        var told = new List<string>();
        inventory.WatchLoads(npc => told.Add($"{npc}:{inventory.AddedTo(npc).Count}"), item => told.Add($"{item}:{inventory.Taken.Contains(item)}"), stack => told.Add($"{stack.Entity}:{inventory.Ammo.ContainsKey(stack.Entity)}"));
        void Told(params string[] what) { CollectionAssert.AreEqual(what, told, string.Join(", ", told)); told.Clear(); }

        inventory.StartWithItem(new("kit:1", Herb), default);
        inventory.StartWithItem(new("kit:2", Herb), default);
        inventory.TakeFromMap(new SessionPcItem("apple", Exterior, Herb), new(3));
        Told("kit:1:False", "kit:2:False", "apple:False");

        // From the hero to an NPC, from it to the ground, from there to another NPC and into a container.
        inventory.GiveFromHero(Merchant, new("kit:1", Herb), container: false);
        inventory.RememberOrigin("kit:1", null);
        Told("merchant:0");
        Assert.AreEqual((Merchant, true, null), (inventory.NpcOf("kit:1"), inventory.Hero.IsGiven("kit:1"), inventory.Hero.PlaceOf("kit:1")));
        inventory.LayFromHolder(new("kit:1", Herb, SessionPlacedSource.Kit, null, Exterior, Heap));
        Told("merchant:1");
        Assert.AreEqual((null, false, HeroPlace.Placed), (inventory.NpcOf("kit:1"), inventory.Hero.IsGiven("kit:1"), inventory.Hero.PlaceOf("kit:1")));
        inventory.MoveOnGround(inventory.PlacedItem("kit:1")!, Lone);
        inventory.PickUpForNpc(inventory.PlacedItem("kit:1")!);
        inventory.AddToNpc(Guard, new("kit:1", Herb));
        Told("guard:0");
        Assert.AreEqual((Lone, new SessionGivenItem("kit:1", null)), (inventory.Hero.LastDrops["kit:1"], inventory.Hero.GivenOf("kit:1")));
        inventory.GiveFromHero(Chest, new("kit:2", Herb), container: true);
        Told();
        Assert.IsTrue(inventory.Lists.IsContainer(Chest));

        var apple = inventory.TakeFromHero("apple", Exterior, Heap);
        Assert.AreEqual((SessionPlacedSource.Pc, (SessionMapId?)Exterior, null), (apple.Source, apple.Origin, inventory.Hero.PlaceOf("apple")));
        inventory.LayOnGround(apple);
        inventory.LearnComplexity(apple, 9);
        Assert.AreEqual(9, inventory.PlacedItem("apple")!.Complexity);
        Assert.ThrowsExactly<InvalidOperationException>(() => inventory.TakeFromHero("apple", Exterior, Heap), "it is not in the pack");

        // From a list of the map's data: to the ground with its units, to another holder with its origin.
        inventory.LayInHolder(Guard, "cells", 4);
        inventory.LayFromMap(new("cells", Herb, SessionPlacedSource.Pc, Exterior, Exterior, Heap), new(1), new("cells", 2, 10));
        Told("cells:False", "cells:False");
        Assert.AreEqual((10, null, HeroPlace.Placed), (inventory.Ammo["cells"].Units, inventory.SlotsOf(Guard), inventory.Hero.PlaceOf("cells")));
        inventory.TakeFromMapForHolder("ledger", Exterior, new(2));
        Assert.AreEqual((Exterior, 2), (inventory.Hero.GivenOf("ledger")!.Value.Origin, inventory.Weights["ledger"].Weight));
        told.Clear();

        // A made item: into a list, better known, destroyed; its number stays used.
        inventory.MakeInHolder(Merchant, new("made:7", Herb), container: false);
        Told("merchant:0", "made:7:False");
        inventory.LearnComplexity(new SessionMadeItem("made:7", Herb), 5);
        Assert.AreEqual(5, inventory.AddedTo(Merchant).Single().Complexity);
        inventory.Destroy("made:7", keepScript: false);
        Told("merchant:1");
        inventory.ForgetDiscarded("made:7", 7);
        inventory.ForgetDiscarded("made:3", 3);
        Told("made:7:True");
        Assert.AreEqual((7, false), (inventory.LastDiscardedMade, inventory.Taken.Contains("made:7")));
        inventory.MakeOnGround(new("made:8", Herb, SessionPlacedSource.Created, null, Exterior, Heap));
        Assert.IsTrue(inventory.Taken.Contains("made:8") && inventory.Created == 1);

        // A pile: gathered, joined, laid out, left by a destroyed item; gone, its items stay.
        inventory.GatherPile(new("junk:1", Exterior, Heap, [new("apple", 0, 1, 1), new("cells", 1, 1, 1)]));
        inventory.JoinPile(inventory.Objects.Pile("junk:1")!, new("made:8", 2, 1, 1));
        inventory.ArrangePile(inventory.Objects.Pile("junk:1")!, [new("apple", 5), new("cells", 6), new("made:8", 7)]);
        CollectionAssert.AreEqual(new[] { 5, 6, 7 }, inventory.Objects.Pile("junk:1")!.Items.Select(item => item.Slot).ToArray());
        inventory.Destroy("cells", keepScript: true);
        Assert.AreEqual((2, 1, false, false), (inventory.Objects.PileItems, inventory.Weights["cells"].Weight, inventory.Ammo.ContainsKey("cells"), inventory.Hero.LastDrops.ContainsKey("cells")));
        inventory.LeavePile("made:8");
        inventory.ForgetJunkPile("junk:1");
        Assert.AreEqual((0, HeroPlace.Placed), (inventory.Objects.PileItems, inventory.Hero.PlaceOf("apple")));
    }

    [TestMethod]
    public void A_seed_knows_the_critters_the_session_created_and_the_rows_a_window_leaves_out()
    {
        var inventory = new InventoryDomain();
        var (here, there) = (Exterior, new SessionMapId(Exterior.RuntimeMap + 1));
        InventoryDomain.Seed Admit(SessionMapId map, SessionMapInventorySeed seed)
        {
            var admitted = InventoryDomain.Validate(seed)!;
            inventory.Complete(map, admitted);
            inventory.Attach(map, admitted);
            return admitted;
        }
        string[] Holders(SessionMapId map) => [.. inventory.Seeds[map].Source.Holders.Select(holder => holder.Entity)];
        SessionCreatedObject Critter(int number, SessionMapId map) => new("oid:critter:" + number, SessionCreatedKind.Critter, 28359, map, Heap, 0, 0, 0);

        inventory.RecordCreated(Critter(1, here));
        Assert.AreEqual(0, inventory.SeedGeneration, "no seed to join yet");
        Admit(here, Seed());
        Admit(there, new([], []));
        CollectionAssert.AreEqual(new[] { Merchant, Guard, Chest, "oid:critter:1" }, Holders(here), "after the map's own holders");
        inventory.RecordCreated(Critter(2, here));
        inventory.RecordCreated(new("scenery:3", SessionCreatedKind.Scenery, 4100, here, Heap, 0, 0, 0));
        Assert.AreEqual((3, 5), (inventory.SeedGeneration, Holders(here).Length), "two attached, one critter joined, scenery holds nothing");
        inventory.MoveCreatedCritter("oid:critter:1", there, Lone);
        Assert.AreEqual((5, there, 4), (inventory.SeedGeneration, inventory.Objects.CreatedObject("oid:critter:1")!.Map, Holders(here).Length));
        CollectionAssert.AreEqual(new[] { "oid:critter:1" }, Holders(there));
        inventory.LayInHolder("oid:critter:1", "made:1", 3);
        inventory.ForgetCreatedCritter("oid:critter:1");
        Assert.AreEqual((6, 0, null, null), (inventory.SeedGeneration, Holders(there).Length, inventory.SlotsOf("oid:critter:1"), inventory.Objects.CreatedObject("oid:critter:1")));
        inventory.ForgetCreated("scenery:3");
        Assert.AreEqual((6, 1), (inventory.SeedGeneration, inventory.Objects.Created.Count));

        // A window that lists nothing keeps the rows of what was taken or lies in a pile, not of the rest.
        inventory.TakeFromMap("ledger", new(3));
        inventory.GatherPile(new("junk:1", here, Heap, [new("gem", 0, 1, 1)]));
        var window = Admit(here, new([], []) { Window = true });
        CollectionAssert.AreEquivalent(new[] { "ledger", "gem" }, window.Items.Keys.ToArray());
        Assert.AreEqual((0, 1), (window.Source.Items.Count, window.Source.Holders.Count), "rows to ask, no items to show; the critter is there again");
        Assert.AreEqual(0, Admit(here, new([], [])).Items.Count, "a whole map's seed lists all it has");

        inventory.RecordCreated(Critter(4, here) with { Run = 8 });
        inventory.RecordCreated(Critter(5, here) with { Run = 9 });
        inventory.LetGoOfLostRuns(run => run == 9);
        Assert.AreEqual((null, 9), (inventory.Objects.CreatedObject("oid:critter:4")!.Run, inventory.Objects.CreatedObject("oid:critter:5")!.Run));
        inventory.LetGoOfRun(9);
        Assert.IsNull(inventory.Objects.CreatedObject("oid:critter:5")!.Run);
        foreach (var origin in new[] { SessionObjectOrigin.JunkPile, SessionObjectOrigin.BloodPool, SessionObjectOrigin.EyeCandy, SessionObjectOrigin.Made }) inventory.NumberGiven(origin, 10 + (int)origin);
        Assert.AreEqual((10 + (int)SessionObjectOrigin.JunkPile, 10 + (int)SessionObjectOrigin.BloodPool, 10 + (int)SessionObjectOrigin.EyeCandy, 0),
            (inventory.Objects.LastJunkNumber, inventory.Objects.LastPoolNumber, inventory.Objects.LastCreatedNumber, inventory.LastDiscardedMade));
    }

    [TestMethod]
    public void Nobody_can_change_the_seeds_through_the_view_of_them()
    {
        var inventory = new InventoryDomain();
        inventory.Attach(Exterior, InventoryDomain.Validate(Seed())!);
        ICollection<KeyValuePair<SessionMapId, InventoryDomain.Seed>> view = inventory.Seeds;
        var pair = view.Single();
        Assert.IsTrue(view.IsReadOnly && view.Contains(pair));
        Assert.ThrowsExactly<NotSupportedException>(() => view.Add(pair));
        Assert.ThrowsExactly<NotSupportedException>(() => view.Remove(pair));
        Assert.ThrowsExactly<NotSupportedException>(view.Clear);
        Assert.AreEqual(Exterior, inventory.Seeds.OrderBy(seed => seed.Key.RuntimeMap).Single().Key);
    }

    [TestMethod]
    public void Reading_the_lists_allocates_nothing()
    {
        var inventory = new InventoryDomain();
        inventory.Attach(Exterior, InventoryDomain.Validate(Seed())!);
        inventory.Attach(new(Exterior.RuntimeMap + 1), InventoryDomain.Validate(new([], []))!);
        Free("a row", () => inventory.Seeds.TryGetValue(Exterior, out var seed) && seed.Items.TryGetValue("ledger", out var row) && row.Facts.Weight == 3 && seed.HolderOf.TryGetValue("ledger", out var holder) && holder == Merchant);
        Free("a holder", () => inventory.Seeds.ContainsKey(Exterior) && inventory.Seeds[Exterior].Holders.ContainsKey(Guard) && inventory.Seeds.Count == 2 && inventory.SeedGeneration == 2);
        Free("every map", () => { var maps = 0; foreach (var (map, seed) in inventory.Seeds) if (seed.Holders.ContainsKey(Chest) == (map == Exterior)) maps++; return maps == 2; });
        Free("every seed", () => { var seeds = 0; foreach (var seed in inventory.Seeds.Values) if (!seed.Items.ContainsKey("sword")) seeds++; return seeds == 2; });
    }

    private static void Free(string what, Func<bool> read)
    {
        for (var i = 0; i < 100; i++) Assert.IsTrue(read(), what);
        GC.Collect(); // as in AllocationProbe of the World tests: waits out a background collection that would falsify the reading
        var seen = 0;
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 100; i++) if (read()) seen++;
        Assert.AreEqual((0L, 100), (GC.GetAllocatedBytesForCurrentThread() - before, seen), what);
    }

    private static string Saved([CallerFilePath] string here = "") => Path.Combine(Path.GetDirectoryName(here)!, "Fixtures", SavedText);
}
