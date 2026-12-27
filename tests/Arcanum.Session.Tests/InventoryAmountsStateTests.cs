using System.Runtime.CompilerServices;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.HeroStateTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

// The hero's gold, the gold piles and ammunition stacks, the hero's grid and the weights, as one: what a save of them holds, what a refused save says and what reading them costs.
// The hero is the half-elf fixture with three heavy kit items; entities, prototypes and numbers are invented.
[TestClass]
public sealed class InventoryAmountsStateTests
{
    // The save of Traded() as the code before the own methods of InventoryDomain wrote it (save schema 115). A change of the save schema changes how this save is written
    // (the old text still loads through the upgrade): that change, and no other, writes it anew from Traded(). When the text differs without one, correct the code, not the file.
    private const string SavedText = "InventoryAmountsBeforeOwnMethods.json";
    private const string Smith = "smith", Miner = "miner";
    private static readonly SessionInsertCheck Accept = _ => SessionInsertVerdict.Accepted;
    private static readonly SessionItemKind Coins = new(SessionItemType.Gold, 9076, 3200, 33200), Bullets = new(SessionItemType.Ammo, 7059, 3301, 33301), Cells = new(SessionItemType.Ammo, 7060, 3302, 33302);

    private static SessionItemFacts Stack(SessionItemKind kind, int units, int? type = null) => new(kind, type is null ? 0 : 3, 0, 0, units, []) { AmmoType = type };

    private static SessionMapInventorySeed Seed() => new(
        [
            new(Smith, SessionHolderKind.Npc, false, false, [], ["smith-coins", "smith-cells"]),
            new(Miner, SessionHolderKind.Npc, false, false, [], []),
        ],
        [
            new("smith-coins", Stack(Coins, 90), null),
            new("smith-cells", Stack(Cells, 12, 2), null),
            new("bullets", Stack(Bullets, 30, 1), new CellCoord(101, 200)),
            new("more-bullets", Stack(Bullets, 8, 1), new CellCoord(102, 200)),
            new("anvil", new(new(SessionItemType.Generic, 5007, 10, 20), 75, 0, 0, null, []) { InventoryWidth = 2, InventoryHeight = 3 }, new CellCoord(103, 200)),
        ]);

    private static string Changed(InventoryMutationResult result)
    {
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (result.Disposition, result.Failure));
        return result.Item!;
    }

    // Coins paid both ways, dropped, picked up and lost; ammunition picked up, joined, spent, dropped, given and taken; a heavy item that moved in the grid and one that was given away.
    private static GameSessionOwner Traded()
    {
        var hero = HalfElf() with { Kit = [.. Kit.Select((item, index) => item with { Weight = new(20 + index, 0) })] };
        // The bound leaves no record to spare for a merge, so the two dropped piles below stay two, as they did when the save was written (ARC-WORLD-5774).
        var owner = GameSessionOwner.Create(Descriptor() with { Hero = hero, Limits = new(maxGoldRecords: 4) }).Owner!;
        owner.AttachItemWeights(prototype => prototype == Bullets.Prototype || prototype == Cells.Prototype ? new SessionItemWeight(3, 0) : null);
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, Seed()).Failure);

        Changed(owner.TakeGoldFromNpc(owner.Version, Smith, 40));
        Changed(owner.GiveGoldToNpc(owner.Version, Miner, 25, Coins, Accept));
        Changed(owner.GiveGoldToNpc(owner.Version, Miner, 5, Coins, Accept));
        Changed(owner.GiveGoldToNpcFromNothing(owner.Version, Smith, 7, Coins, Accept));
        Assert.AreEqual(GameSessionDisposition.Changed, owner.GiveGoldToHero(owner.Version, 11).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.TakeHeroGold(owner.Version, 6).Disposition);
        var dropped = Changed(owner.DropHeroGold(owner.Version, 100, Coins));
        Changed(owner.DropHeroGold(owner.Version, 20, Coins));
        Changed(owner.LootItem(owner.Version, owner.QueryJunkPiles().Single().Entity, dropped, Accept));

        Changed(owner.PickUpItem(owner.Version, "bullets", Accept));
        Changed(owner.PickUpItem(owner.Version, "more-bullets", Accept));
        Assert.AreEqual(33, owner.SpendAmmo(owner.Version, SessionAmmoHolder.Hero, 1, 5).UnitsAfter);
        Changed(owner.DropHeroAmmo(owner.Version, "bullets", 9, Bullets));
        Changed(owner.GiveAmmoToNpc(owner.Version, Miner, "bullets", 4, Bullets, Accept));
        Changed(owner.TakeAmmoFromNpc(owner.Version, Smith, "smith-cells", 5, Cells, Accept));

        Changed(owner.PickUpItem(owner.Version, "anvil", Accept));
        Assert.AreEqual(GameSessionDisposition.Changed, owner.MoveHeroItem(owner.Version, "anvil", 57, new(owner.QueryPcInventory().Single(item => item.Entity == "anvil").Kind, false, []), Accept).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.MoveHeroItem(owner.Version, SessionHeroGrid.GoldEntity, 40, new(SessionHeroGrid.GoldKind, false, []), Accept).Disposition);
        Changed(owner.GiveItemToNpc(owner.Version, Miner, "kit:2", Accept));
        return owner;
    }

    [TestMethod]
    public void A_save_from_before_the_state_was_closed_loads_and_is_written_again_as_it_was()
    {
        var text = File.ReadAllText(Saved());
        using (var owner = Traded()) Assert.AreEqual(text, GameSessionSnapshotCodec.Encode(owner.Capture()), "the same acts end in the same save");
        using var restored = Restore(Decode(text));
        Assert.AreEqual(text, GameSessionSnapshotCodec.Encode(restored.Capture()));
    }

    [TestMethod]
    public void A_refused_state_names_its_first_faulty_part()
    {
        using var owner = Traded();
        var sound = owner.Capture().Inventory;
        var gone = new HashSet<string>(StringComparer.Ordinal);
        SessionInventoryState With(int? gold = null, SessionGoldRecord[]? piles = null, SessionAmmoRecord[]? ammo = null, SessionItemWeightRecord[]? weights = null) => new(gold ?? sound.Gold,
            [.. sound.Kit], [.. sound.Pc], [.. sound.Made], [.. sound.Npcs], [.. sound.Placed], ammo ?? [.. sound.Ammo], [.. sound.Given], piles ?? [.. sound.Piles], weights: weights ?? [.. sound.Weights]);
        GameSessionFailure Items(SessionInventoryState saved, GameSessionLimits? limits = null, string? destroyed = null) =>
            InventoryDomain.Restore(saved, true, limits ?? new(), destroyed is null ? gone : new HashSet<string>(StringComparer.Ordinal) { destroyed }, out _);
        Assert.AreEqual(GameSessionFailure.None, Items(sound));
        Assert.AreEqual(GameSessionFailure.InvalidSnapshot, Items(With(gold: -1)));
        Assert.AreEqual(GameSessionFailure.InvalidSnapshot, Items(With(piles: [.. sound.Piles.Select(pile => pile with { Quantity = 0 })])), "an emptied pile is destroyed, never kept");
        Assert.AreEqual(GameSessionFailure.InvalidSnapshot, Items(With(piles: [.. sound.Piles.Reverse()])), "piles stand in order");
        Assert.AreEqual(GameSessionFailure.InvalidSnapshot, Items(sound, destroyed: "smith-coins"), "a deleted pile holds no coins");
        Assert.AreEqual(GameSessionFailure.InvalidSnapshot, Items(With(ammo: [.. sound.Ammo.Select(stack => stack with { AmmoType = 4 })])));
        Assert.AreEqual(GameSessionFailure.InvalidSnapshot, Items(With(ammo: [.. sound.Ammo.Where(stack => stack.Entity != "bullets")])), "the hero's stack has its units");
        Assert.AreEqual(GameSessionFailure.InvalidSnapshot, Items(With(weights: [new("nothing", new(5))])), "a weight is of an item the session keeps");
        Assert.AreEqual(GameSessionFailure.InvalidSnapshot, Items(With(weights: [new("anvil", default)])), "an item without weight has no row");

        // The piles come before the ammunition, the ammunition before the weights.
        var full = new GameSessionLimits(maxAmmoRecords: sound.Ammo.Count);
        SessionAmmoRecord[] tooMany = [.. sound.Ammo, .. sound.Ammo];
        Assert.AreEqual(GameSessionFailure.BudgetExceeded, Items(With(ammo: tooMany, weights: [new("nothing", new(5))]), full));
        Assert.AreEqual(GameSessionFailure.InvalidSnapshot, Items(With(piles: [new("smith-coins", 0)], ammo: tooMany), full));

        // The grid is looked at last, with what is worn and what lies on an item hotkey known.
        GameSessionFailure Grid(params SessionHeroGridItem[] cells)
        {
            Assert.AreEqual(GameSessionFailure.None, InventoryDomain.Restore(sound, true, new(), gone, out var inventory));
            return inventory.RestoreGrid(cells, new(), []);
        }
        SessionHeroGridItem anvil = new("anvil", 57, 2, 3), coins = new(SessionHeroGrid.GoldEntity, 40, 1, 1);
        Assert.AreEqual(GameSessionFailure.None, Grid(anvil, coins));
        Assert.AreEqual(GameSessionFailure.InvalidGrid, Grid(anvil, coins with { Slot = 58 }), "two items on one cell");
        Assert.AreEqual(GameSessionFailure.InvalidGrid, Grid(anvil, anvil with { Slot = 0 }), "one item on two places");
        Assert.AreEqual(GameSessionFailure.InvalidGrid, Grid(anvil with { Entity = "kit:2" }), "the item was given away");
    }

    [TestMethod]
    public void A_change_of_gold_stacks_cells_and_weights_is_one_act()
    {
        var inventory = new InventoryDomain();
        inventory.StartWithGold(50);
        inventory.GainGold(20);
        inventory.LoseGold(5);
        Assert.AreEqual(65, inventory.Gold);
        inventory.PayGoldOutOf(50, 8);
        Assert.AreEqual(42, inventory.Gold, "the count read before the script is written back");

        inventory.AddPile("pile", 9);
        Assert.AreEqual(12, inventory.PayIntoPile("pile", 9, 3));
        inventory.TakeFromPile("seed-pile", 90, 40);
        Assert.AreEqual((12, 50), (inventory.Piles["pile"], inventory.Piles["seed-pile"]));

        // Who weighs the load is told a stack before it changes, with the units it is about to hold.
        var told = new List<(int Now, int Next)>();
        inventory.WatchLoads(_ => { }, _ => { }, stack => told.Add((inventory.Ammo.TryGetValue(stack.Entity, out var now) ? now.Units : 0, stack.Units)));
        inventory.AddStack(new("cells", 2, 10));
        inventory.TakeUnits(inventory.Ammo["cells"], 4);
        inventory.JoinUnits(inventory.Ammo["cells"], 7);
        CollectionAssert.AreEqual(new[] { (0, 10), (10, 6), (6, 13) }, told);
        inventory.ForgetStack("cells");
        inventory.ForgetStack("pile");
        Assert.AreEqual((0, 1, 3), (inventory.Ammo.Count, inventory.Piles.Count, told.Count));

        inventory.LayInGrid(new("anvil", 3, 2, 3));
        inventory.LayInGrid(new("anvil", 57, 2, 3));
        Assert.AreEqual(57, inventory.Grid.Values.Single().Slot);
        inventory.LeaveGrid("anvil");
        Assert.AreEqual(0, inventory.Grid.Count);

        inventory.TakeFromMap("anvil", new(75));
        Assert.IsTrue(inventory.Taken.Contains("anvil"), "no seed shows it any more");
        inventory.TakeFromMap("feather", default);
        Assert.AreEqual("anvil", inventory.Weights.Single().Key, "what weighs nothing has no row");
        inventory.MarkSummoned("anvil");
        inventory.MarkSummoned("feather");
        Assert.AreEqual(new SessionItemWeight(75, SpellFlags: SessionItemWeight.SummonedSpellFlag, ItemFlags: SessionItemWeight.NoDropItemFlag), inventory.Weights["anvil"]);
        Assert.AreEqual(2, inventory.Weights.Count, "the mark keeps a row without weight");
        inventory.KeepScriptSlots(new Dictionary<(string, int), Arcanum.Scripting.Scr.ScrSlot> { [("anvil", 1)] = default, [("feather", 1)] = default });
        inventory.ForgetScriptsAndWeight("anvil");
        Assert.AreEqual(("feather", "feather"), (inventory.Weights.Single().Key, inventory.ScriptSlots.Single().Key.Entity));
    }

    [TestMethod]
    public void Reading_the_state_allocates_nothing()
    {
        using var owner = Traded();
        var saved = owner.Capture().Inventory;
        Assert.AreEqual(GameSessionFailure.None, InventoryDomain.Restore(saved, true, new(), new HashSet<string>(StringComparer.Ordinal), out var inventory));
        Assert.AreEqual(GameSessionFailure.None, inventory.RestoreGrid(saved.Grid, new(), []));
        var seen = 0;
        void Read()
        {
            for (var i = 0; i < 100; i++)
            {
                if (owner.QueryGold() == 380 && inventory.Gold == 380) seen++;
                if (inventory.Piles.TryGetValue("smith-coins", out var coins) && coins == 57 && inventory.Piles.Count == 3) seen++;
                if (inventory.Ammo.TryGetValue("bullets", out var stack) && stack.Units == 20 && inventory.Ammo["smith-cells"].Units == 7 && !inventory.Ammo.ContainsKey("anvil")) seen++;
                if (inventory.Grid.TryGetValue("anvil", out var cells) && cells.Slot == 57 && !inventory.Grid.ContainsKey("kit:2")) seen++;
                if (inventory.Weights.TryGetValue("anvil", out var weight) && weight.Weight == 75) seen++;
            }
        }
        Read();
        GC.Collect(); // as in AllocationProbe of the World tests: waits out a background collection that would falsify the reading
        var before = GC.GetAllocatedBytesForCurrentThread();
        Read();
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.AreEqual(1000, seen, "every read saw the items");
    }

    private static string Saved([CallerFilePath] string here = "") => Path.Combine(Path.GetDirectoryName(here)!, "Fixtures", SavedText);
}
