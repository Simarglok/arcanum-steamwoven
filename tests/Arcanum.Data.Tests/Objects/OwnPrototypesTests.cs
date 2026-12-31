using Arcanum.Data.Characters;
using Arcanum.Data.Combat;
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

    private static Dictionary<int, byte[]> Installed() => new()
    {
        [Item] = PremadeHeroTests.Prototype(Item, Generic, new Dictionary<int, object> { [21] = 5600, [22] = 15171 }),
        [ModelItem] = PremadeHeroTests.Prototype(ModelItem, Generic, new Dictionary<int, object> { [21] = 5600, [22] = 15116, [31] = new Dictionary<int, int> { [7] = 29017, [8] = 29017 }, [36] = 0x80000, [59] = 0x20 }),
        [ModelCreature] = PremadeHeroTests.Prototype(ModelCreature, Npc, new Dictionary<int, object> { [21] = 6719, [22] = 27391, [58] = 27391, [74] = 340 }),
        [Grenade] = PremadeHeroTests.Prototype(Grenade, Generic),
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
}
