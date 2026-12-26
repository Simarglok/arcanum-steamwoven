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

    [TestMethod]
    public void A_refused_state_names_its_first_faulty_part()
    {
        using var owner = Handled();
        var sound = owner.Capture().Inventory;
        SessionInventoryState With(string[]? identified = null, SessionItemFieldRecord[]? fields = null, SessionHolderSlots[]? slots = null, SessionGeneratedContainer[]? filled = null, SessionNpcWear[]? worn = null,
            string[]? bodyArt = null, SessionItemScriptSlot[]? scripts = null, SessionAmmoRecord[]? ammo = null) => new(sound.Gold, [.. sound.Kit], [.. sound.Pc], [.. sound.Made], [.. sound.Npcs], [.. sound.Placed],
                ammo ?? [.. sound.Ammo], [.. sound.Given], [.. sound.Piles], scripts ?? [.. sound.ScriptSlots], [.. sound.Weights], identified ?? [.. sound.Identified], sound.LastDiscardedMade, null, filled ?? [.. sound.Generated],
                worn ?? [.. sound.NpcWorn])
            { ItemFields = fields ?? sound.ItemFields, HolderSlots = slots ?? sound.HolderSlots, NpcBodyArt = bodyArt ?? sound.NpcBodyArt };
        void Is(GameSessionFailure failure, SessionInventoryState saved, string? destroyed = null) =>
            Assert.AreEqual(failure, InventoryDomain.Restore(saved, true, new(), destroyed is null ? new HashSet<string>() : new HashSet<string> { destroyed }, out _));
        const GameSessionFailure None = GameSessionFailure.None, Invalid = GameSessionFailure.InvalidSnapshot, TooMany = GameSessionFailure.BudgetExceeded;
        Is(None, With());

        string[] badMarks = [.. sound.Identified.Reverse()], badBodyArt = [Chest];
        SessionItemFieldRecord[] badFields = [new("ledger", default)];
        SessionHolderSlots[] badSlots = [new(Chest, [])];
        SessionGeneratedContainer[] badFilled = [new(Exterior, Crate), new(Exterior, Crate)];
        SessionNpcWear[] badWorn = [new(Guard, [new(EquipmentSlot.Armor, "coat"), new(EquipmentSlot.Weapon, "club")])];
        SessionItemScriptSlot[] badScripts = [new("kit:1", ScrPoint.DialogOverride, 1, 0, 0)];
        Is(Invalid, With(identified: badMarks));
        Is(Invalid, With(fields: badFields));
        Is(Invalid, With(slots: badSlots));
        Is(Invalid, With(filled: badFilled));
        Is(Invalid, With(worn: badWorn));
        Is(Invalid, With(worn: [new(Guard, [new(EquipmentSlot.Armor, "coat")]), new(Merchant, [new(EquipmentSlot.Armor, "coat")])], bodyArt: []));
        Is(Invalid, With(bodyArt: badBodyArt));
        Is(Invalid, With(scripts: badScripts));
        foreach (var gone in new[] { "ledger", "plank", "coat" }) Is(Invalid, With(), destroyed: gone);

        // Each part is looked at before the next: a fault in it is named, not that the next one is too long.
        var fields = new SessionItemFieldRecord[SessionInventoryState.MaxItemFields + 1];
        var slots = new SessionHolderSlots[SessionInventoryState.MaxHolderSlots + 1];
        var filled = new SessionGeneratedContainer[SessionInventoryState.MaxGenerated + 1];
        var worn = new SessionNpcWear[SessionInventoryState.MaxNpcWorn + 1];
        var bodyArt = new string[SessionInventoryState.MaxNpcWorn + 1];
        var scripts = new SessionItemScriptSlot[SessionItemScripts.MaxStoredSlots + 1];
        var ammo = new SessionAmmoRecord[new GameSessionLimits().MaxAmmoRecords + 1];
        Is(TooMany, With(identified: new string[SessionInventoryState.MaxIdentified + 1], fields: badFields));
        Is(Invalid, With(identified: badMarks, fields: fields));
        Is(TooMany, With(fields: fields, slots: badSlots));
        Is(Invalid, With(fields: badFields, slots: slots));
        Is(TooMany, With(slots: slots, filled: badFilled));
        Is(Invalid, With(slots: badSlots, filled: filled));
        Is(TooMany, With(filled: filled, worn: badWorn));
        Is(Invalid, With(filled: badFilled, worn: worn));
        Is(TooMany, With(worn: worn, bodyArt: badBodyArt));
        Is(Invalid, With(worn: badWorn, bodyArt: bodyArt));
        Is(TooMany, With(bodyArt: bodyArt, scripts: badScripts));
        Is(Invalid, With(bodyArt: badBodyArt, scripts: scripts));
        Is(TooMany, With(scripts: scripts));
        Is(Invalid, With(scripts: badScripts, ammo: ammo));
    }

    [TestMethod]
    public void A_change_of_what_is_worn_laid_marked_or_scripted_is_one_act()
    {
        var inventory = new InventoryDomain();
        var given = new Dictionary<EquipmentSlot, string> { [EquipmentSlot.Armor] = "coat", [EquipmentSlot.Weapon] = "club" };
        inventory.Dress(Guard, given);
        given.Clear();
        CollectionAssert.AreEqual(new[] { "club", "coat" }, inventory.WornBy(Guard)!.Values.ToArray(), "a record of its own, by slot");
        Assert.AreEqual((1, 0), (inventory.DressedNpcs, inventory.NpcBodyArt.Count));
        var before = inventory.WornBy(Guard);
        inventory.Dress(Guard, new Dictionary<EquipmentSlot, string> { [EquipmentSlot.Armor] = "mail" }, newBodyArt: true);
        Assert.AreEqual(("mail", true), (inventory.WornBy(Guard)!.Values.Single(), inventory.NpcBodyArt.Contains(Guard)));
        inventory.UndoDress(Guard, before, hadBodyArt: false);
        Assert.AreEqual((2, 0), (inventory.WornBy(Guard)!.Count, inventory.NpcBodyArt.Count));
        inventory.Dress(Merchant, new Dictionary<EquipmentSlot, string>(), newBodyArt: true);
        inventory.UndoDress(Merchant, null, hadBodyArt: true);
        Assert.IsTrue(inventory.WornBy(Merchant) is null && inventory.NpcBodyArt.Contains(Merchant), "body art it had before stays");
        inventory.Unwear("coat");
        inventory.TakeOff(Guard, EquipmentSlot.Weapon);
        Assert.AreEqual(0, inventory.WornBy(Guard)!.Count, "it wears nothing, which is not the same as no record");

        inventory.ArrangeHolder(Chest, [new("box", 0), new("apple", 2)]);
        inventory.LayInHolder(Chest, "plank", 30);
        inventory.LayInHolder(Guard, "coat", 5);
        inventory.ForgetSlot("coat");
        Assert.AreEqual((3, null), (inventory.SlotsOf(Chest)!.Count, inventory.SlotsOf(Guard)));
        inventory.ArrangeHolder(Chest, [new("box", 4)]);
        Assert.AreEqual(new KeyValuePair<string, int>("box", 4), inventory.SlotsOf(Chest)!.Single(), "the new layout is the whole one");

        inventory.Identify("box");
        inventory.Identify(["box", "note"]);
        inventory.WriteStart("box", 7);
        inventory.FlipDisplay("box");
        inventory.FlipDisplay("note");
        inventory.FlipDisplay("note");
        inventory.KeepScriptSlots(new Dictionary<(string, int), ScrSlot> { [("box", 4)] = new(12, 0, 0), [("box", 1)] = new(11, 0, 0) });
        inventory.CopyMarks("box", "copy");
        Assert.AreEqual((3, 2, 4), (inventory.Identified.Count, inventory.ItemFields.Count, inventory.ScriptSlots.Count), "two turns of the note leave nothing");
        Assert.AreEqual((new SessionItemFieldWrites(7, true), 12), (inventory.ItemFields["copy"], inventory.ScriptSlots[("copy", 4)].Script));
        inventory.ForgetMarks("box");
        Assert.IsFalse(inventory.Identified.Contains("box") || inventory.ItemFields.ContainsKey("box") || inventory.SlotsOf(Chest) is not null);
        Assert.AreEqual(4, inventory.ScriptSlots.Count, "the last script of a deleted item still reads its slots");
        inventory.ForgetScriptSlots("box");
        Assert.IsTrue(inventory.ScriptSlots.Keys.All(key => key.Entity == "copy"));

        inventory.FillOnce(Exterior, Crate);
        inventory.FillOnce(Exterior, Crate);
        Assert.AreEqual(new SessionGeneratedContainer(Exterior, Crate), inventory.Generated.Single());
        inventory.LayInHolder(Merchant, "note", 1);
        inventory.ForgetHolder(Merchant);
        Assert.IsTrue(inventory.SlotsOf(Merchant) is null && !inventory.NpcBodyArt.Contains(Merchant));
    }

    [TestMethod]
    public void Reading_the_state_allocates_nothing()
    {
        using var owner = Handled();
        Assert.AreEqual(GameSessionFailure.None, InventoryDomain.Restore(owner.Capture().Inventory, true, new(), new HashSet<string>(), out var inventory));
        Free("worn", () => inventory.WornBy(Merchant) is { } worn && worn.TryGetValue(EquipmentSlot.Armor, out var armor) && armor == "kit:3" && inventory.WornBy(Chest) is null && inventory.CanDress(Chest));
        Free("body art", () => inventory.NpcBodyArt.Contains(Merchant) && inventory.DressedNpcs == 3);
        Free("slots", () => inventory.SlotsOf(Chest) is { } slots && slots.TryGetValue("plank", out var slot) && slot == 30 && inventory.CanLayIn(Guard));
        Free("filled once", () => inventory.Generated.Contains(new(Exterior, Crate)));
        Free("identified", () => inventory.Identified.Contains("ledger"));
        Free("fields", () => inventory.ItemFields.TryGetValue("ledger", out var fields) && fields.WrittenStart == 2140);
        Free("scripts", () => inventory.ScriptSlots.TryGetValue(("kit:1", SessionScriptPoint.WieldOn), out var script) && script.Script == 1202);
        // What is asked every frame of an NPC that is shown.
        Free("wear stamp", () => owner.QueryNpcWearStamp(Merchant) is not null);
        Free("item questions", () => owner.QueryItemIdentified("ledger") && owner.QueryItemFieldWrites("ledger").DisplayFlipped && owner.QueryContainerGenerated(Exterior, Crate));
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
