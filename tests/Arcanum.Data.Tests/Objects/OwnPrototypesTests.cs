using Arcanum.Data.Characters;
using Arcanum.Data.Combat;
using Arcanum.Data.Lighting;
using Arcanum.Data.Objects;
using Arcanum.Data.Tests.Characters;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Data.Tests.Objects;

/// <summary>The table of our own prototypes over synthetic installed files.</summary>
[TestClass]
public sealed class OwnPrototypesTests
{
    private const int Item = OwnPrototypes.ExplosiveDecoyItem, Creature = OwnPrototypes.ExplosiveDecoy, Spent = OwnPrototypes.ExplosiveDecoySpent;
    private const int ModelItem = 15136, ModelCreature = 27411, Grenade = 15152, Generic = 14, Npc = 16;
    private const int Lit = OwnPrototypes.IlluminatedDecoy, LitItem = OwnPrototypes.IlluminatedDecoyItem, FollowerItem = 15086, Follower = 28480, Lamp = 15090;

    private static Dictionary<int, byte[]> Installed() => new()
    {
        [Item] = PremadeHeroTests.Prototype(Item, Generic, new Dictionary<int, object> { [21] = 5600, [22] = 15171 }),
        [ModelItem] = PremadeHeroTests.Prototype(ModelItem, Generic, new Dictionary<int, object> { [21] = 5600, [22] = 15116, [31] = new Dictionary<int, int> { [7] = 29017, [8] = 29017 }, [36] = 0x80000, [59] = 0x20 }),
        [ModelCreature] = PremadeHeroTests.Prototype(ModelCreature, Npc, new Dictionary<int, object> { [21] = 6719, [22] = 27391, [31] = new Dictionary<int, int> { [9] = 29018 }, [36] = 0x24002000, [38] = new Dictionary<int, int> { [0] = 7, [17] = 5 }, [58] = 27391, [69] = 0x1000, [71] = 20, [74] = 340 }),
        [Grenade] = PremadeHeroTests.Prototype(Grenade, Generic),
        [LitItem] = PremadeHeroTests.Prototype(LitItem, Generic, new Dictionary<int, object> { [21] = 5600, [22] = 15170 }),
        [FollowerItem] = PremadeHeroTests.Prototype(FollowerItem, Generic, new Dictionary<int, object> { [21] = 5600, [22] = 15066, [31] = new Dictionary<int, int> { [7] = 1022, [8] = 1022 }, [36] = 0x80000, [59] = 0x20 }),
        [Follower] = PremadeHeroTests.Prototype(Follower, Npc, new Dictionary<int, object> { [21] = 6400, [22] = 28460, [31] = new Dictionary<int, int> { [9] = 1023 }, [38] = new Dictionary<int, int> { [0] = 13, [17] = 20 }, [71] = 2 }),
        [Lamp] = PremadeHeroTests.Prototype(Lamp, Generic, new Dictionary<int, object> { [36] = 0x1000 }),
    };

    private static Func<int, PrototypeFile> Lookup(Dictionary<int, byte[]> files) =>
        number => files.TryGetValue(number, out var bytes) ? new(PrototypeFileStatus.Found, bytes) : new(PrototypeFileStatus.Missing, null);

    private static ObjectWireRecord? Read(Dictionary<int, byte[]> files, int number) => PrototypeRecords.Read(Lookup(files), number, out var record) == PrototypeFileStatus.Found ? record : null;

    private static int Scripts(ObjectWireRecord record) => record.Fields[31].Elements.Count;

    [TestMethod]
    public void The_item_acts_as_its_model_and_keeps_its_own_name()
    {
        var item = Read(Installed(), Item)!;
        CollectionAssert.AreEqual(new[] { 7, 8 }, item.Fields[31].Elements.Select(e => e.Key).ToArray());
        Assert.IsTrue(item.Fields[31].Elements.All(e => e.Words[^1] == 29017), "the model's scripts");
        Assert.AreEqual((0x80000L, 0x20L, 15171L, Item), (item.Fields[36].Number!.Value, item.Fields[59].Number!.Value, item.Fields[22].Number!.Value, item.Own.Number!.Value));
        Assert.AreEqual(Creature, OwnPrototypes.Made(Lookup(Installed()), Item, ModelCreature), "its script makes our creature");
        Assert.AreEqual(ModelCreature, OwnPrototypes.Made(Lookup(Installed()), ModelItem, ModelCreature), "the model's item makes the model's");
        Assert.AreEqual(28480, OwnPrototypes.Made(Lookup(Installed()), Item, 28480), "another creature is left as it is");
    }

    /// <summary>The way back: our creature gives our item where its talk script names the model's; everything else is what the script names.</summary>
    [TestMethod]
    public void The_creature_goes_back_to_its_own_item()
    {
        var (lookup, taken) = (Lookup(Installed()), Installed());
        Assert.AreEqual((Item, LitItem), (OwnPrototypes.TakenBack(lookup, Creature, ModelItem), OwnPrototypes.TakenBack(lookup, Lit, FollowerItem)));
        Assert.AreEqual((ModelItem, FollowerItem), (OwnPrototypes.TakenBack(lookup, ModelCreature, ModelItem), OwnPrototypes.TakenBack(lookup, Follower, FollowerItem)), "the installed creatures");
        Assert.AreEqual((FollowerItem, ModelItem), (OwnPrototypes.TakenBack(lookup, Creature, FollowerItem), OwnPrototypes.TakenBack(lookup, Spent, ModelItem)), "another item, a spent creature");
        taken[Creature] = taken[ModelCreature];
        Assert.AreEqual(ModelItem, OwnPrototypes.TakenBack(Lookup(taken), Creature, ModelItem), "an installed file with our number is no creature of ours");
        taken = Installed();
        taken[Item] = taken[ModelItem];
        Assert.AreEqual(ModelItem, OwnPrototypes.TakenBack(Lookup(taken), Creature, ModelItem), "an item with a script of its own does not make our creature");
    }

    [TestMethod]
    [DataRow(Creature), DataRow(Spent)]
    public void The_creature_is_its_model_under_our_number_and_the_items_name(int number)
    {
        var fields = CombatFieldReader.ReadPrototype(Lookup(Installed()), number).Fields!;
        Assert.AreEqual((Npc, 6719, 15171, 15171, 340), (fields.Object.Type, fields.Object.Name, fields.Object.Description, fields.Npc!.UnknownDescription, fields.Npc.ExperienceWorth));
        Assert.AreEqual(number, CreatedObjectRows.Critter(Lookup(Installed()), number, "oid:critter:1", 1, 2, 3).Row!.PrototypeNumber);
    }

    [TestMethod]
    public void Only_the_unspent_creature_holds_a_charge()
    {
        var lookup = Lookup(Installed());
        Assert.AreEqual((Grenade, Spent), (OwnPrototypes.Creature(lookup, Creature)!.DeathCharge!.Value, OwnPrototypes.Creature(lookup, Creature)!.Spent!.Value));
        Assert.IsNull(OwnPrototypes.Creature(lookup, Spent)!.DeathCharge);
        Assert.IsNull(OwnPrototypes.Creature(lookup, ModelCreature));
        Assert.AreEqual(0, OwnPrototypes.Clashes(lookup).Count);
    }

    /// <summary>The Illuminated Decoy: the decoy's body with the ways of the following creature and the lamp's light, that never fights.</summary>
    [TestMethod]
    public void The_lit_creature_follows_as_its_follower_and_shines_as_its_lamp()
    {
        var lookup = Lookup(Installed());
        var item = Read(Installed(), LitItem)!;
        CollectionAssert.AreEqual(new long[] { 1022, 1022 }, item.Fields[31].Elements.Select(e => e.Words[^1]).ToArray(), "hit and miss");
        Assert.AreEqual((0x80000L, 0x20L, 15170L), (item.Fields[36].Number!.Value, item.Fields[59].Number!.Value, item.Fields[22].Number!.Value));
        Assert.AreEqual(Lit, OwnPrototypes.Made(lookup, LitItem, Follower));
        Assert.AreEqual(Follower, OwnPrototypes.Made(lookup, FollowerItem, Follower), "the follower's own item makes the follower");

        var made = Read(Installed(), Lit)!;
        long Number(int slot) => made.Fields[slot].Number!.Value;
        Assert.AreEqual((6400L, 15170L, 15170L, 340L, 2L), (Number(21), Number(22), Number(58), Number(74), Number(71)), "not the name 6719 the AI takes for a decoy");
        Assert.AreEqual(1023L, made.Fields[31].Elements.Single().Words[^1], "the follower's scripts");
        CollectionAssert.AreEqual(new long[] { 7, 20 }, new[] { 0, 17 }.Select(stat => made.Fields[38].Elements.Single(e => e.Key == stat).Words[0]).ToArray(), "the decoy's strength, the follower's Speed");
        Assert.AreEqual((0x2C002000L, 0x20001000L), (Number(36), Number(69)), "NO_FLEE and NO_ATTACK beside the model's flags");
        Assert.IsNull(OwnPrototypes.Creature(lookup, Lit)!.DeathCharge);

        var light = ObjectLightReader.CritterPrimary(CreatedObjectRows.Critter(lookup, Lit, "oid:critter:1", 1, 2, 3).Row!)!;
        Assert.AreEqual((CarriedLightRules.ArtNumber, CarriedLightRules.Color(CarriedLightSize.ExtraLarge), StationaryLightFlags.None), (light.ArtNumber, light.Color, light.Flags));
    }

    /// <summary>Without the follower, its item, the lamp or a light in it there is no creature, and the item stays what the data makes it.</summary>
    [TestMethod]
    [DataRow(FollowerItem), DataRow(Follower), DataRow(Lamp), DataRow(ModelCreature), DataRow(0)]
    public void Without_what_it_is_made_of_the_lit_creature_is_not_there(int missing)
    {
        var files = Installed();
        if (missing == 0) files[Lamp] = PremadeHeroTests.Prototype(Lamp, Generic); else files.Remove(missing);
        Assert.AreEqual(0, Read(files, LitItem)!.Fields[31].Elements.Count);
        Assert.AreEqual(Follower, OwnPrototypes.Made(Lookup(files), LitItem, Follower));
    }

    /// <summary>An item the player's data gives a script keeps it, and what that script makes.</summary>
    [TestMethod]
    public void An_item_with_a_script_of_its_own_is_left_alone()
    {
        var files = Installed();
        files[Item] = PremadeHeroTests.Prototype(Item, Generic, new Dictionary<int, object> { [31] = new Dictionary<int, int> { [7] = 29017 } });
        Assert.AreEqual((1, 0L), (Scripts(Read(files, Item)!), Read(files, Item)!.Fields[36].Number!.Value));
        Assert.AreEqual(ModelCreature, OwnPrototypes.Made(Lookup(files), Item, ModelCreature));
    }

    /// <summary>An installed file under one of our numbers is read as it is and named; our rows that need the number are then not there.</summary>
    [TestMethod]
    [DataRow(Creature), DataRow(Spent)]
    public void An_installed_prototype_of_our_number_is_not_replaced(int number)
    {
        var files = Installed();
        files[number] = PremadeHeroTests.Prototype(number, Npc, new Dictionary<int, object> { [22] = 77 });
        CollectionAssert.AreEqual(new[] { number }, OwnPrototypes.Clashes(Lookup(files)).ToArray());
        Assert.AreEqual(77L, Read(files, number)!.Fields[22].Number, "the installed file is read");
        Assert.IsNull(OwnPrototypes.Creature(Lookup(files), number), "it gets no charge of ours");
        Assert.AreEqual(0, Read(files, Item)!.Fields[31].Elements.Count, "the item stays what the data makes it");
        Assert.AreEqual(ModelCreature, OwnPrototypes.Made(Lookup(files), Item, ModelCreature));
    }

    [TestMethod]
    [DataRow(ModelItem), DataRow(ModelCreature)]
    public void Without_a_model_the_item_stays_what_the_data_makes_it(int missing)
    {
        var files = Installed();
        files.Remove(missing);
        Assert.AreEqual(0, Read(files, Item)!.Fields[31].Elements.Count);
    }

    [TestMethod]
    public void Our_numbers_lie_in_our_range_and_a_missing_one_stays_missing()
    {
        Assert.IsTrue(OwnPrototypes.Creatures.All(row => row.Number is >= OwnPrototypes.FirstNumber and <= OwnPrototypes.LastNumber && (row.DeathCharge is null) == (row.Spent is null)));
        Assert.AreEqual(PrototypeFileStatus.Missing, PrototypeRecords.Read(Lookup(Installed()), OwnPrototypes.LastNumber, out _));
    }

    /// <summary>A medallion of ours is its model with its own name, description and pictures; an installed file under its number is read instead.</summary>
    [TestMethod]
    public void A_named_item_is_its_model_with_its_own_name_and_pictures()
    {
        const int Model = 8075, Armor = 7, Number = OwnPrototypes.FirstMedallion + 5;
        var files = Installed();
        Assert.IsNull(Read(files, Number), "no model");
        files[Model] = PremadeHeroTests.Prototype(Model, Armor, new Dictionary<int, object> { [21] = 2800, [22] = 8055, [40] = 100 });
        var item = Read(files, Number)!;
        Assert.AreEqual((Number, Armor), (item.Own.Number!.Value, item.Type));
        CollectionAssert.AreEqual(new long[] { 1613201410, 2837, 30572, 1613201410, 1, 0, 1613205506, 1613205506, 50, 30572, 1613209602 }, new[] { 0, 21, 22, 23, 36, 40, 42, 44, 45, 47, 60 }.Select(slot => item.Fields[slot].Number!.Value).ToArray());
        Assert.AreEqual(2800L, Read(files, Model)!.Fields[21].Number, "the model stays");
        Assert.IsTrue(OwnPrototypes.NamedItems.Count == 16 && OwnPrototypes.NamedItems.Select(row => row.InventoryArt).Distinct().Count() == 16
            && OwnPrototypes.NamedItems.All(row => row.Number is >= OwnPrototypes.FirstNumber and <= OwnPrototypes.LastNumber));
        files[Number] = PremadeHeroTests.Prototype(Number, Armor, new Dictionary<int, object> { [22] = 77 });
        Assert.AreEqual(77L, Read(files, Number)!.Fields[22].Number);
        CollectionAssert.AreEqual(new[] { Number }, OwnPrototypes.Clashes(Lookup(files)).ToArray());
    }
}
