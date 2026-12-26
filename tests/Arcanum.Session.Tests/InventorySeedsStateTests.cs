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

    private static string Saved([CallerFilePath] string here = "") => Path.Combine(Path.GetDirectoryName(here)!, "Fixtures", SavedText);
}
