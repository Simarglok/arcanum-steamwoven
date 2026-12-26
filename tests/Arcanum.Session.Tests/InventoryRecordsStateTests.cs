using System.Runtime.CompilerServices;
using Arcanum.Scripting.Scr;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Clock;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.HeroStateTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

// What the session records about single items and their holders, as one: what NPCs wear, the places an arrangement gave, the containers filled once, the identified marks, the fields and script slots scripts
// wrote. What a save of them holds, what a refused save says and what reading them costs. The hero is the half-elf fixture; entities, prototypes and numbers are invented.
[TestClass]
public sealed class InventoryRecordsStateTests
{
    // The save of Handled() as the code before the own methods of InventoryDomain wrote it (save schema 115). A change of the save schema changes how this save is written
    // (the old text still loads through the upgrade): that change, and no other, writes it anew from Handled(). When the text differs without one, correct the code, not the file.
    private const string SavedText = "InventoryRecordsBeforeOwnMethods.json";
    private const string Merchant = "merchant", Guard = "guard", Chest = "chest", Crate = "crate";
    private static readonly SessionInsertCheck Accept = _ => SessionInsertVerdict.Accepted;
    private static readonly SessionItemKind Coins = new(SessionItemType.Gold, 9076, 3200, 33200), Bread = new(SessionItemType.Food, 10094, 2500, 32500);
    private static readonly SessionWearableItem Torso = new(Kit[2].Kind, [], false, new() { Kind = EquipmentItemKind.Armor, Armor = new EquipmentArmor { Coverage = ArmorCoverage.Torso, AcAdjustment = 1 } });

    // A world that knows one container filled at its first look.
    private sealed class World : ISessionRestockWorld
    {
        public LifeFacts? CritterFacts(SessionMapId map, string entity) => null;
        public RestockHolder? RestockFacts(SessionMapId map, string entity) => entity == Crate ? new(RestockHolderKind.Container, 7, false, false, RestockRules.GeneratedOnceFlag, false) : null;
        public string? RestockMerchant(SessionMapId map, string container) => null;
        public bool Persistent(SessionMapId map, string item) => false;
        public SessionRestockSet RestockSet(int source) => new(SessionRestockSetStatus.Read, new(10, 10, [new(100, 1), new(100, 2)]));
        public SessionRestockItem? RestockItem(int basicPrototype) => new(new(SessionItemType.Generic, 9100 + basicPrototype, 2300 + basicPrototype, 32300 + basicPrototype));
        public SessionItemKind RestockPileKind => Coins;
        public SessionInsertCheck RestockInsertCheck(SessionMapId map, string holder) => Accept;
        public SessionGeneratedOnceFacts? GeneratedOnceFacts(SessionMapId map, string container) => new(1451, [(byte)'V', (byte)'i']);
    }

    private sealed class OpenMap : IDropMap
    {
        public CellCoord? Step(CellCoord from, int rotation) => new(from.X + rotation, from.Y);
        public DropPath Path(CellCoord from, CellCoord to, DropOwner who) => DropPath.None;
        public bool HasCritter(CellCoord cell) => false;
    }

    private static SessionSeedItem Item(string entity, SessionItemType type, int prototype, int location, int width = 1, int height = 1) =>
        new(entity, new SessionItemFacts(new(type, prototype, 10, 20), 3, 0, location, null, []) { InventoryWidth = width, InventoryHeight = height }, null);

    private static SessionMapInventorySeed Seed() => new(
        [
            new(Merchant, SessionHolderKind.Npc, false, false, [], ["ledger", "tall"]),
            new(Guard, SessionHolderKind.Npc, false, false, [], ["club", "coat", "ring"]),
            new(Chest, SessionHolderKind.Container, false, false, [], ["box", "apple", "plank"]),
            new(Crate, SessionHolderKind.Container, false, false, [], ["axe"]),
        ],
        [
            Item("ledger", SessionItemType.Written, 5242, 7), Item("tall", SessionItemType.Generic, 5004, 40, 1, 3),
            Item("club", SessionItemType.Weapon, 3001, 1004), Item("coat", SessionItemType.Armor, 3006, 1006), Item("ring", SessionItemType.Armor, 3002, 1001),
            Item("box", SessionItemType.Generic, 5001, 50, 2, 3), Item("apple", SessionItemType.Food, 5002, 0), Item("plank", SessionItemType.Generic, 5003, 33, 10),
            Item("axe", SessionItemType.Weapon, 2002, 0),
        ]);

    private static string Done(InventoryMutationResult result)
    {
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (result.Disposition, result.Failure));
        return result.Item!;
    }

    private static void Done(GameSessionMutationResult result) => Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (result.Disposition, result.Failure));

    // Lists laid out, a container filled once, items marked, written on and given scripts; armour sold onto the merchant (once refused), worn items handed on; two copies of the merchant with all of it, one of
    // them destroyed; one marked item destroyed.
    private static GameSessionOwner Handled()
    {
        var owner = CreateWith(HalfElf());
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, Seed()).Failure);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ArrangeHolderGrid(owner.Version, Chest).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ArrangeHolderGrid(owner.Version, Merchant).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.GenerateContainerOnce(owner.Version, Crate, new World()).Disposition);

        foreach (var item in new[] { "ledger", "apple", "coat" }) Done(owner.MarkItemIdentified(owner.Version, item));
        Done(owner.SetItemWrittenStart(owner.Version, "ledger", 2140));
        foreach (var item in new[] { "ledger", "club", "club", "apple" }) Done(owner.ToggleItemDisplay(owner.Version, item));
        var bread = Done(owner.AddItemToNpc(owner.Version, Merchant, Bread, Accept));
        Done(owner.StoreItemScriptSlot(owner.Version, new(bread, SessionScriptPoint.WieldOff, 1200, 3, 4)));
        Done(owner.StoreItemScriptSlot(owner.Version, new(bread, SessionScriptPoint.Get, 1201, 0, 0)));
        Done(owner.StoreItemScriptSlot(owner.Version, new("kit:1", SessionScriptPoint.WieldOn, 1202, 0, 9)));

        Assert.AreEqual(GameSessionFailure.InsertRefused, owner.BarterSellWorn(owner.Version, Merchant, "kit:3", EquipmentSlot.Armor, Torso, 0, default, _ => SessionInsertVerdict.TooHeavy).Failure);
        Assert.IsNull(owner.QueryNpcWorn(Merchant), "a refused sale dresses nobody");
        Done(owner.BarterSellWorn(owner.Version, Merchant, "kit:3", EquipmentSlot.Armor, Torso, 0, default, Accept, identify: true));
        Done(owner.HandItemBetweenNpcs(owner.Version, Guard, Merchant, "club", Accept));
        Done(owner.HandItemBetweenNpcs(owner.Version, Guard, Merchant, "ring", Accept));

        var made = owner.RunGenerator(owner.Version, new()
        {
            Entity = Merchant, Map = Exterior, Cell = new(100, 201), Prototype = 28359, Packed = new GeneratorSettings(GeneratorSettings.ByDay | GeneratorSettings.Group, 5, 2, 9, 0).Pack(), Rate = 3, DropMap = new OpenMap(),
        }).Made;
        Assert.AreEqual(2, made.Count);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.DestroyCreatedObject(owner.Version, made[1].Entity).Disposition);
        Assert.AreEqual(GameSessionFailure.None, owner.DestroyItem(owner.Version, "apple", new(10, 0, 0, false)).Failure);
        return owner;
    }

    [TestMethod]
    public void A_save_from_before_the_state_was_closed_loads_and_is_written_again_as_it_was()
    {
        var text = File.ReadAllText(Saved());
        using (var owner = Handled()) Assert.AreEqual(text, GameSessionSnapshotCodec.Encode(owner.Capture()), "the same acts end in the same save");
        using var restored = Restore(Decode(text));
        Assert.AreEqual(text, GameSessionSnapshotCodec.Encode(restored.Capture()));
    }

    private static string Saved([CallerFilePath] string here = "") => Path.Combine(Path.GetDirectoryName(here)!, "Fixtures", SavedText);
}
