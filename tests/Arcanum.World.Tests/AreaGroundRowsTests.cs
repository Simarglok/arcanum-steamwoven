using System.Text;
using Arcanum.Data.Characters;
using Arcanum.Data.Combat;
using Arcanum.Data.Messages;
using Arcanum.Data.StaticObjects;
using Arcanum.Session;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>The names of the things on the ground without a row of map data (ARC-WORLD-6672): each reads as the copy of its prototype it is in the original (0x441B60). The prototypes and texts are invented.</summary>
[TestClass]
public sealed class AreaGroundRowsTests
{
    private const int Sword = 6050, Charm = 15195, Statue = 20050, Missing = 9999;
    private static readonly CellCoord Cell = new(9, 9);
    private static readonly SessionItemKind SwordKind = new(SessionItemType.Weapon, Sword, 11, 100), CharmKind = new(SessionItemType.Generic, Charm, 12, 101);

    private static readonly ObjectDescriptionCatalog Catalog = ObjectDescriptionCatalog.Create(MesFile.Parse(Encoding.Latin1.GetBytes(
        "{100}{Synthetic Sword}{101}{Synthetic Charm}{102}{Strange Charm}{103}{Synthetic Pile}{104}{Synthetic Statue}")).File!);

    // A v119 prototype file whose int32 slots hold 0 but the given ones.
    private static PrototypeFile File(int number, int type, params (int Slot, int Value)[] values)
    {
        var bytes = new List<byte>();
        void I32(int value) => bytes.AddRange(BitConverter.GetBytes(value));
        void Id(int kind, int id) { I32(kind & 0xFFFF); I32(0); I32(id); bytes.AddRange(new byte[12]); }
        I32(119); Id(-1, 0); Id(1, number); I32(type);
        bytes.AddRange(new byte[4 * StaticObjectLoader.MaskWords(type)]);
        var kinds = StaticObjectLoader.FieldsFor(type);
        for (var slot = 0; slot < kinds.Length; slot++)
            if (kinds[slot] == StaticObjectLoader.WireKind.I32) I32(values.FirstOrDefault(pair => pair.Slot == slot).Value);
            else bytes.Add(0);
        return new(PrototypeFileStatus.Found, [.. bytes]);
    }

    private static PrototypeFile Files(int number) => number switch
    {
        Sword => File(Sword, 5, (ObjectDisplayName.DescriptionSlot, 100), (AreaHoverIndex.FlagsSlot, 4)),
        // A magickal item that nobody identified shows its unknown description.
        Charm => File(Charm, 14, (ObjectDisplayName.DescriptionSlot, 101), (ObjectDisplayName.ItemUnknownDescriptionSlot, 102), (ObjectDisplayName.ItemComplexitySlot, 5)),
        JunkPileRules.Prototype => File(JunkPileRules.Prototype, CombatFieldReader.ContainerType, (ObjectDisplayName.DescriptionSlot, 103)),
        Statue => File(Statue, 3, (ObjectDisplayName.DescriptionSlot, 104), (AreaHoverIndex.FlagsSlot, (int)AreaHoverIndex.ClickThroughFlag)),
        _ => new(PrototypeFileStatus.Missing, null),
    };

    private static string? Hovered(Arcanum.Data.Area.AreaObjectRecord row)
    {
        var index = new AreaHoverIndex([], [], Catalog);
        index.Admit(row);
        return index.Name(row.Key);
    }

    [TestMethod]
    public void AThingWithoutMapDataIsNamedAsTheCopyOfItsPrototypeItIs()
    {
        var rows = new AreaGroundRows(() => Files);
        var sword = rows.Item("made:1", SwordKind, 1, Cell);
        Assert.AreEqual((5, Sword, 9L, 9L), (sword.Type, sword.PrototypeNumber, sword.WorldX!.Value, sword.WorldY!.Value), "the prototype's type, not a generic item's");
        Assert.AreEqual("Synthetic Sword", Hovered(sword));
        Assert.AreEqual("Strange Charm", Hovered(rows.Item("made:2", CharmKind, 1, Cell)), "not identified: the unknown description");
        var pile = rows.JunkPile("junk:1", 1, Cell);
        Assert.AreEqual((CombatFieldReader.ContainerType, JunkPileRules.Prototype), (pile.Type, pile.PrototypeNumber));
        Assert.AreEqual("Synthetic Pile", Hovered(pile), "a pile is a container named by its prototype's description");
        var statue = rows.Scenery("scenery:1", Statue, 1, Cell)!;
        Assert.AreEqual("Synthetic Statue", Hovered(statue));
        Assert.IsTrue(AreaHoverIndex.ClickThrough(statue), "with its prototype's flags");
        Assert.IsNull(rows.Scenery("scenery:2", Sword, 1, Cell), "no scenery's prototype");
        // Drawn under a key of the scene, a script run on them still names the object the session has.
        foreach (var (row, entity) in new[] { (pile, "junk:1"), (statue, "scenery:1") })
        {
            var drawn = row with { Key = row.Key with { SourceSha256 = "placed", ObjectIdSha256 = new string('f', 64) } };
            Assert.AreEqual(entity, AreaUseScriptHost.EntityId(AreaGroundRows.Own(drawn, entity)));
        }
        Assert.AreSame(sword, AreaGroundRows.Own(sword, "made:1"));
    }

    [TestMethod]
    public void ARowIsKeptForItsPlaceAndReadAgainWithOtherContent()
    {
        var reads = 0;
        PrototypeFile Counted(int number) { reads++; return Files(number); }
        Func<int, PrototypeFile>? read = null;
        var rows = new AreaGroundRows(() => read);
        Assert.AreEqual("[weapon: FieldUnresolved]", Hovered(rows.Item("made:1", SwordKind, 1, Cell)), "no content is open");
        Assert.IsNull(rows.Scenery("scenery:1", Statue, 1, Cell));
        read = Counted;
        var first = rows.Item("made:1", SwordKind, 1, Cell);
        Assert.AreEqual("Synthetic Sword", Hovered(first), "the row made without content was not kept");
        Assert.AreSame(first, rows.Item("made:1", SwordKind, 1, Cell));
        Assert.AreEqual(1, reads);
        Assert.AreEqual(12, rows.Item("made:1", SwordKind, 1, new(12, 9)).WorldX, "it lies elsewhere now");
        Assert.AreEqual(2, rows.Item("made:1", SwordKind, 2, Cell).Key.RuntimeMap);
        Assert.AreEqual(14, rows.Item("made:1", CharmKind, 2, Cell).Type, "a script made another item of it");
        read = _ => new(PrototypeFileStatus.Missing, null);
        Assert.AreEqual("[generic item: FieldUnresolved]", Hovered(rows.Item("made:1", CharmKind, 2, Cell)), "another content");
    }

    private sealed class OpenMap : IDropMap
    {
        public CellCoord? Step(CellCoord from, int rotation) => from;
        public DropPath Path(CellCoord from, CellCoord to, DropOwner who) => new(0, 0, []);
        public bool HasCritter(CellCoord cell) => false;
    }

    [TestMethod]
    public void AMadeItemIsNamedByItsKindInEveryLineOfAWindow()
    {
        using var session = ConversationSessionFixture.Create();
        Assert.AreEqual(GameSessionFailure.None, session.AttachMapInventory(new(1), new SessionMapInventorySeed([], [])).Failure);
        var host = new AreaInventoryHost([]);
        var item = session.CreateGroundItem(session.Version, SwordKind, new(1), Cell, new OpenMap()).Item!;
        Assert.AreEqual("[unknown object]", host.Name(session, item, Catalog), "no row says anything of it");
        Assert.AreEqual("Synthetic Sword", host.ItemName(session, item, Catalog), "on the ground");
        Assert.AreEqual("[unknown object]", host.ItemName(session, "made:77", Catalog), "nobody has such an item");
    }

    [TestMethod]
    public void AStartingItemKeepsItsNameInAnotherHolder()
    {
        const string Npc = "oid:thief";
        using var session = ConversationSessionFixture.CreateWithHero(1, kit: [new(SwordKind), new(CharmKind)]);
        Assert.AreEqual(GameSessionFailure.None, session.AttachMapInventory(new(1), new SessionMapInventorySeed([new(Npc, SessionHolderKind.Npc, false, false, [], [])], [])).Failure);
        var host = new AreaInventoryHost([]);
        Assert.AreEqual("Synthetic Sword", host.ItemName(session, "kit:1", Catalog));
        Assert.AreEqual(GameSessionDisposition.Changed, session.GiveItemToNpc(session.Version, Npc, "kit:1", _ => SessionInsertVerdict.Accepted).Disposition);
        Assert.IsFalse(session.QueryHeroKit().Any(item => item.Entity == "kit:1"));
        Assert.AreEqual("Synthetic Sword", host.ItemName(session, "kit:1", Catalog), "planted on somebody");
    }

    private static CombatFields? Prototype(int number) => CombatFieldReader.ReadPrototype(Files, number).Fields;

    [TestMethod]
    public void TheLinesNameAMagickalItemAsThePointerDoesUntilItIsIdentified()
    {
        const string Npc = "oid:thief";
        using var session = ConversationSessionFixture.CreateWithHero(1, kit: [new(SwordKind), new(CharmKind)]);
        Assert.AreEqual(GameSessionFailure.None, session.AttachMapInventory(new(1), new SessionMapInventorySeed([new(Npc, SessionHolderKind.Npc, false, false, [], [])], [])).Failure);
        var host = new AreaInventoryHost([], prototypeFields: Prototype);
        var made = session.CreateGroundItem(session.Version, CharmKind, new(1), Cell, new OpenMap()).Item!;
        var rows = new AreaGroundRows(() => Files);
        var index = new AreaHoverIndex([], [], Catalog) { Identified = session.QueryItemIdentified };
        // The scene draws and picks the item under a key of its own, which does not say the entity.
        var lying = rows.Item(made, CharmKind, 1, Cell) is var row ? row with { Key = row.Key with { SourceSha256 = "placed", ObjectIdSha256 = new string('f', 64) } } : null!;
        index.Admit(lying, made);

        Assert.AreEqual("Strange Charm", index.Name(lying.Key));
        Assert.AreEqual("Strange Charm", host.ItemName(session, made, Catalog));
        Assert.AreEqual("Strange Charm", host.ItemName(session, "kit:2", Catalog), "one of the starting kit");
        Assert.AreEqual("Synthetic Sword", host.ItemName(session, "kit:1", Catalog), "nothing to identify");
        StringAssert.StartsWith(host.View(session, Catalog, 1).Pc.Single(line => line.Entity == "kit:2").Text, "Strange Charm");
        Assert.AreEqual("Strange Charm", host.ItemName(session, "oid:unknown", Catalog, CharmKind), "a ware of the kind the caller knows");

        Assert.AreEqual(GameSessionDisposition.Changed, session.MarkItemIdentified(session.Version, made).Disposition);
        Assert.AreEqual("Synthetic Charm", index.Name(lying.Key), "the name follows the mark while the item lies in view");
        Assert.AreSame(index.Name(lying.Key), index.Name(lying.Key));
        Assert.AreEqual("Synthetic Charm", host.ItemName(session, made, Catalog));
        Assert.AreEqual("Strange Charm", host.ItemName(session, "kit:2", Catalog), "the mark is of the one item");
        Assert.AreEqual(GameSessionDisposition.Changed, session.MarkItemIdentified(session.Version, "kit:2").Disposition);
        StringAssert.StartsWith(host.View(session, Catalog, 1).Pc.Single(line => line.Entity == "kit:2").Text, "Synthetic Charm");
    }

    [TestMethod]
    public void WhatTheSessionKeptOfAnItemGoesBeforeItsPrototype()
    {
        // A map's own magickal copy of a plain prototype, away from the map that holds its row.
        Assert.AreEqual("Strange Charm", AreaItemNames.Of(SwordKind, Prototype(Sword), new SessionItemWeight(5, Complexity: 3, UnknownDescription: 102), false, Catalog));
        Assert.AreEqual("Synthetic Sword", AreaItemNames.Of(SwordKind, Prototype(Sword), new SessionItemWeight(5, Complexity: 3, UnknownDescription: 102), true, Catalog));
        Assert.AreEqual("[weapon: unnamed]", AreaItemNames.Of(SwordKind, Prototype(Sword), new SessionItemWeight(5, Complexity: 3), false, Catalog), "no unknown description: its own name is not told");
        Assert.AreEqual("Synthetic Charm", AreaItemNames.Of(CharmKind, null, null, false, Catalog), "no prototype: its own description");
    }
}
