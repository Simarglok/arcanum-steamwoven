using Arcanum.Data.Area;
using Arcanum.Data.Combat;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>What a spell's pointer finds on the ground beside the map's own rows (ARC-MAGIC-5837): a dropped item with no row here, one whose row lies in a holder, and a junk pile the session made. Invented rows and cells, no original data.</summary>
[TestClass]
public sealed class AreaSpellDroppedItemTests
{
    private const int Points = 30;
    private static readonly SessionMapId Map1 = new(1);
    private static readonly SessionItemKind Kind = new(SessionItemType.Generic, 15172, 7001, 15172);

    private static AreaObjectKey Key(char id) => new(new string('a', 64), 1, AreaSourceKind.Mobile, 1, id - 'a', (id - 'a') * 100L, new string(id, 64), 100);

    // A row whose data puts it in a holder: the carried flag 0x1000.
    private static AreaObjectRecord Carried(char id)
    {
        AreaFieldValue[] fields = [new(18, AreaPresence.Value, AreaValueOrigin.Instance, SpellTargetObject.Inventory, [], null)];
        return new(Key(id), 0, 14, 15172, "p", "p", "r", "s", AreaScope.Core, null, 3, 3, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, fields, fields, true, true, true);
    }

    // A holder of the map: an NPC or a container.
    private static AreaObjectRecord Holder(char id, int type) => Carried(id) with { Type = type, DirectFields = [], EffectiveFields = [] };

    private static CombatFields Prototype(int number) => new(CombatFieldOrigin.AreaObject,
        new CombatObjectFields(14, number, 0, 0, 0, 0, 0, Points, 0, 0, 4, [0, 0, 0, 0, 0], 0),
        new CombatItemFields(0, 3, 1, 0, 0, 0, -1, [10000, 10000, 10000, 10000, 10000], 0, 0, CombatItemArt.ItemArtType << 28, 0), null, null, null, null, null, null);

    private sealed class NoLife : ISessionEventWorld
    {
        public LifeFacts? CritterFacts(SessionMapId map, string entity) => null;
    }

    private static (AreaSpellCastMap Map, SessionSpellCaster Caster) Cast(GameSessionOwner session, SessionMapInventorySeed seed, AreaObjectRecord[] rows, Dictionary<AreaObjectKey, string> drawn, Func<int, CombatFields?>? prototypes = null)
    {
        Assert.AreEqual(GameSessionFailure.None, session.AttachMapInventory(Map1, seed).Failure);
        var host = new AreaInventoryHost([new AreaInventoryMap(1, seed, rows.ToDictionary(AreaUseScriptHost.EntityId, StringComparer.Ordinal))]);
        var map = new AreaSpellCastMap(session, 1, AreaAiHostRebindTests.Sector(0, 0), rows, new AreaCombatHost(host, prototypes ?? Prototype), () => new CellCoord(8, 8), () => null, objects: _ => null)
            { DrawnEntityOfKey = drawn.GetValueOrDefault };
        return (map, new SessionSpellCaster(session, _ => new(null!, new(), default, [new SpellTargetArea(0)], []), map, new NoLife(), _ => null));
    }

    private static string Make(GameSessionOwner session, int x, int y) => session.CreateGroundItem(session.Version, Kind, Map1, new CellCoord(x, y), new OpenGround()).Item!;

    private static CellCoord? Cell(AreaItemHit hit) => hit.Lay is { WorldX: { } x, WorldY: { } y } row && AreaUseScriptHost.EntityId(row) == hit.Id ? new((int)x, (int)y) : null;

    private sealed class OpenGround : IDropMap
    {
        public CellCoord? Step(CellCoord from, int rotation) => from;
        public DropPath Path(CellCoord from, CellCoord to, DropOwner who) => new(0, 0, []);
        public bool HasCritter(CellCoord cell) => false;
    }

    [TestMethod]
    public void The_pointer_finds_an_item_with_no_row_here_and_a_spell_damages_it()
    {
        using var session = ConversationSessionFixture.CreateWithHero();
        var drawn = new Dictionary<AreaObjectKey, string>();
        var (map, caster) = Cast(session, new([], []), [], drawn);
        var made = Make(session, 9, 9);
        var cell = session.QueryPlacedItems().Single().Cell;
        Assert.IsNull(map.IdOf(Key('b')), "nothing is drawn under that key");
        drawn[Key('b')] = made;
        drawn[Key('c')] = "made:99";
        Assert.AreEqual(made, map.IdOf(Key('b')));
        Assert.IsNull(map.IdOf(Key('c')), "a body of another kind has no cast id");
        Assert.IsTrue(caster.PickTarget(SessionSpellCaster.Hero, 1, SpellUiRules.ObjectBit, made, null).Test.Passes);

        Assert.IsTrue(caster.ApplyScriptDamage(made, Points - 1, 0, unresistable: false).Applied);
        var hit = map.TakeItemHits().Single();
        Assert.AreEqual((made, (CellCoord?)cell, ItemBreakStep.None, Points - 1), (hit.Id, Cell(hit), hit.Item.Break, hit.Amount));
        Assert.IsTrue(caster.ApplyScriptDamage(made, 1, 0, unresistable: false).Applied);
        Assert.AreEqual(ItemBreakStep.Broken, map.TakeItemHits().Single().Item.Break, "at no hit points it breaks");
        Assert.IsTrue(caster.ApplyScriptDamage(made, Points, 0, unresistable: false).Applied);
        Assert.AreEqual((ItemBreakStep.Deleted, (CellCoord?)cell), (map.TakeItemHits().Single() is var last ? last.Item.Break : default, Cell(last)), "a broken one is deleted");
        Assert.IsNull(map.IdOf(Key('b')));
        Assert.IsFalse(caster.ApplyScriptDamage(made, 1, 0, unresistable: false).Applied);
    }

    [TestMethod]
    public void The_pointer_finds_an_item_whose_row_lies_in_a_holder_once_it_is_on_the_ground()
    {
        using var session = ConversationSessionFixture.CreateWithHero();
        AreaObjectRecord[] rows = [Carried('b'), Carried('c'), Carried('d'), Holder('e', 16), Holder('f', 2)];
        string dropped = AreaUseScriptHost.EntityId(rows[0]), spilled = AreaUseScriptHost.EntityId(rows[1]), warded = AreaUseScriptHost.EntityId(rows[2]), npc = AreaUseScriptHost.EntityId(rows[3]), chest = AreaUseScriptHost.EntityId(rows[4]);
        var facts = new SessionItemFacts(Kind, 5, 0, -1, null, []);
        var (map, caster) = Cast(session, new([new(npc, SessionHolderKind.Npc, false, false, [], [dropped]), new(chest, SessionHolderKind.Container, false, false, [], [spilled, warded])],
            [new(dropped, facts, null), new(spilled, facts, null), new(warded, facts with { Invulnerable = true }, null)]), rows, []);
        foreach (var row in rows[..3]) Assert.IsNull(map.IdOf(row.Key), "held: no object of the map");

        Assert.AreEqual(GameSessionDisposition.Changed, session.SetMapChange(session.Version, Map1, MapChangeKey.ForEntity(dropped, GameSessionOwner.ItemDroppedProperty), GameSessionOwner.ItemDroppedValue(new(5, 6))).Disposition);
        Assert.AreEqual((dropped, new SpellLocation(5, 6)), (map.IdOf(rows[0].Key), map.Object(dropped)!.Location));

        Assert.AreEqual(GameSessionDisposition.Changed, session.DamageObject(session.Version, new(Map1, chest, new() { Kind = DamageableObjectKind.Container, Points = 10, Cell = new(12, 6) }), 30000).Disposition);
        // The two spilled items lie in one junk pile now; its only item left after a destroy is laid on the tile again.
        Assert.IsNull(map.IdOf(rows[1].Key), "in a junk pile: no object of the map");
        Assert.AreEqual(GameSessionDisposition.Changed, session.DestroyLyingItem(session.Version, spilled).Disposition);
        Assert.AreEqual((warded, new SpellLocation(12, 6), SpellTargetObject.Invulnerable), (map.IdOf(rows[2].Key), map.Object(warded)!.Location, map.Object(warded)!.ObjectFlags));
        Assert.IsFalse(caster.PickTarget(SessionSpellCaster.Hero, 1, SpellUiRules.ObjectBit | SpellTargetRules.NotInvulnerable, warded, null).Test.Passes);
    }

    // An item the hero took and dropped is a placed one: its fields still say that it is invulnerable, and what magic resistance it has.
    [TestMethod]
    public void A_dropped_item_keeps_the_invulnerable_flag_and_the_magic_resistance_of_its_fields()
    {
        using var session = ConversationSessionFixture.CreateWithHero();
        var (map, caster) = Cast(session, new([], []), [], [], number => Prototype(number) with { Object = Prototype(number).Object with { Flags = SpellTargetObject.Invulnerable, Resistances = [0, 0, 0, 0, 40] } });
        var made = Make(session, 9, 9);
        Assert.AreEqual((SpellTargetObject.Invulnerable, 40), (map.Object(made)!.ObjectFlags, map.ObjectMagicResistance(made)));
        Assert.IsFalse(caster.PickTarget(SessionSpellCaster.Hero, 1, SpellUiRules.ObjectBit | SpellTargetRules.NotInvulnerable, made, null).Test.Passes);
        Assert.IsFalse(caster.ApplyScriptDamage(made, 500, 0, unresistable: true).Applied);
    }

    // R5837-1: a pile is a container like the map's own ones, and like them invulnerable.
    [TestMethod]
    public void The_pointer_finds_a_junk_pile_and_no_damage_reaches_it()
    {
        using var session = ConversationSessionFixture.CreateWithHero();
        var drawn = new Dictionary<AreaObjectKey, string>();
        AreaObjectRecord[] rows = [Carried('c'), Carried('d'), Holder('f', 2)];
        string first = AreaUseScriptHost.EntityId(rows[0]), second = AreaUseScriptHost.EntityId(rows[1]), chest = AreaUseScriptHost.EntityId(rows[2]);
        var facts = new SessionItemFacts(Kind, 5, 0, -1, null, []);
        var (map, caster) = Cast(session, new([new(chest, SessionHolderKind.Container, false, false, [], [first, second])], [new(first, facts, null), new(second, facts, null)]), rows, drawn);
        Assert.AreEqual(GameSessionDisposition.Changed, session.DamageObject(session.Version, new(Map1, chest, new() { Kind = DamageableObjectKind.Container, Points = 10, Cell = new(9, 9) }), 30000).Disposition);
        var pile = session.QueryJunkPiles().Single();
        CollectionAssert.AreEquivalent(new[] { first, second }, pile.Items.Select(item => item.Entity).ToArray());
        drawn[Key('b')] = pile.Entity;
        Assert.AreEqual(pile.Entity, map.IdOf(Key('b')));
        var found = map.Object(pile.Entity)!;
        Assert.AreEqual((SpellTargetObject.Container, new SpellLocation((uint)pile.Cell.X, (uint)pile.Cell.Y), JunkPileRules.ObjectFlags, JunkPileRules.ContainerFlags), (found.Type, found.Location, found.ObjectFlags, found.ContainerFlags));
        Assert.AreNotEqual(0, found.ObjectFlags & SpellTargetObject.Invulnerable);

        Assert.IsFalse(caster.ApplyScriptDamage(pile.Entity, 500, 0, unresistable: true).Applied);
        Assert.AreEqual((0, 0), (map.TakeObjectHits().Count, map.TakeItemHits().Count));
        Assert.AreEqual(2, session.QueryJunkPiles().Single().Items.Count);
    }

    // A row of the map's data that lies loose on a tile, and one that a holder carries, both with the fields of an item that takes damage.
    private static AreaObjectRecord Loose(char id, int x, int y) => Carried(id) with { WorldX = x, WorldY = y, EffectiveFields = AreaSpellCastItemDamageTests.Item(1, 0).EffectiveFields };
    private static AreaObjectRecord Held(char id) => Loose(id, 3, 3) with { EffectiveFields = [.. Loose(id, 3, 3).EffectiveFields.Select(field => field.Slot == 18 ? field with { Number = SpellTargetObject.Inventory } : field)] };

    private const int Everything = SpellUiRules.PickTileTypes, Containers = 1 << SpellTargetObject.Container;

    // What the two queries and the burn list on a tile; the square is asked with a tile around it, so an item listed on two tiles shows twice.
    private static void Lists(AreaSpellCastMap map, (int X, int Y) cell, string[] objects, string[] burning, string what)
    {
        var tile = new SpellLocation((uint)cell.X, (uint)cell.Y);
        CollectionAssert.AreEqual(objects, map.ObjectsAt(tile, Everything).Select(o => o.Id).ToArray(), what);
        CollectionAssert.AreEqual(objects, map.ObjectsInSquare(tile, 1, Everything).Where(o => o.Location == tile).Select(o => o.Id).ToArray(), what);
        CollectionAssert.AreEqual(burning, map.GroundItemsAt(new(cell.X, cell.Y)).ToArray(), what);
    }

    [TestMethod]
    public void A_tile_and_an_area_list_every_loose_item_whatever_its_row()
    {
        using var session = ConversationSessionFixture.CreateWithHero();
        AreaObjectRecord[] rows = [Loose('b', 5, 6), Held('c'), Held('d'), Holder('e', 16) with { WorldX = 1, WorldY = 1 }, Holder('f', 2) with { WorldX = 1, WorldY = 1 }];
        string own = AreaUseScriptHost.EntityId(rows[0]), dropped = AreaUseScriptHost.EntityId(rows[1]), spilled = AreaUseScriptHost.EntityId(rows[2]), npc = AreaUseScriptHost.EntityId(rows[3]), chest = AreaUseScriptHost.EntityId(rows[4]);
        var facts = new SessionItemFacts(Kind, 5, 0, -1, null, []);
        var (map, _) = Cast(session, new([new(npc, SessionHolderKind.Npc, false, false, [], [dropped]), new(chest, SessionHolderKind.Container, false, false, [], [spilled])],
            [new(own, facts, new CellCoord(5, 6)), new(dropped, facts, null), new(spilled, facts, null)]), rows, []);
        Lists(map, (5, 6), [own], [own], "the map's own item");

        Assert.AreEqual(GameSessionDisposition.Changed, session.SetMapChange(session.Version, Map1, MapChangeKey.ForEntity(dropped, GameSessionOwner.ItemDroppedProperty), GameSessionOwner.ItemDroppedValue(new(5, 6))).Disposition);
        Lists(map, (5, 6), [own, dropped], [own, dropped], "an item its data puts in an NPC's list, dropped beside the map's own");

        Assert.AreEqual(GameSessionDisposition.Changed, session.DamageObject(session.Version, new(Map1, chest, new() { Kind = DamageableObjectKind.Container, Points = 10, Cell = new(12, 6) }), 30000).Disposition);
        Lists(map, (12, 6), [spilled], [spilled], "an item its data puts in a chest that broke");

        var made = Make(session, 9, 9);
        var cell = session.QueryPlacedItems().Single().Cell;
        Lists(map, (cell.X, cell.Y), [made], [made], "an item with no row here");
        Assert.AreEqual(0, map.ObjectsAt(new((uint)cell.X, (uint)cell.Y), Containers).Count, "the type mask");
        Assert.AreEqual(4, map.ObjectsInSquare(new(8, 8), 8, Everything).Count(o => o.IsItem), "each once");
    }

    [TestMethod]
    public void An_item_a_push_moved_is_listed_once_where_it_lies_after_the_items_of_the_tile()
    {
        using var session = ConversationSessionFixture.CreateWithHero();
        AreaObjectRecord[] rows = [Loose('b', 5, 6), Loose('c', 7, 6), Holder('f', 2) with { WorldX = 7, WorldY = 6 }];
        string pushed = AreaUseScriptHost.EntityId(rows[0]), lying = AreaUseScriptHost.EntityId(rows[1]);
        var facts = new SessionItemFacts(Kind, 5, 0, -1, null, []);
        var (map, _) = Cast(session, new([new(AreaUseScriptHost.EntityId(rows[2]), SessionHolderKind.Container, false, false, [], [])], [new(pushed, facts, new CellCoord(5, 6)), new(lying, facts, new CellCoord(7, 6))]), rows, []);
        var chest = map.Id(rows[2]);
        Lists(map, (7, 6), [lying, chest], [lying], "an item lies under what stands");

        Assert.AreEqual(GameSessionDisposition.Changed, session.MoveGroundItem(session.Version, pushed, new(7, 6)).Disposition);
        Lists(map, (5, 6), [], [], "gone from the tile of its data");
        Lists(map, (7, 6), [lying, pushed, chest], [lying, pushed], "once, last of the items");
        Assert.AreEqual(new SpellLocation(7, 6), map.Object(pushed)!.Location);
    }

    [TestMethod]
    public void An_item_that_left_the_ground_or_is_off_is_listed_no_more()
    {
        using var session = ConversationSessionFixture.CreateWithHero();
        AreaObjectRecord[] rows = [Loose('b', 5, 6), Loose('c', 5, 6), Loose('d', 5, 6)];
        var ids = rows.Select(AreaUseScriptHost.EntityId).ToArray();
        var facts = new SessionItemFacts(Kind, 5, 0, -1, null, []);
        var (map, _) = Cast(session, new([], [.. ids.Select(id => new SessionSeedItem(id, facts, new CellCoord(5, 6)))]), rows, []);
        Lists(map, (5, 6), ids, ids, "all three");
        // No `held` is given to the map: the session alone says that the item is taken.
        Assert.AreEqual(GameSessionDisposition.Changed, session.PickUpItem(session.Version, ids[0], _ => SessionInsertVerdict.Accepted).Disposition);
        Lists(map, (5, 6), ids[1..], ids[1..], "taken");
        Assert.AreEqual(GameSessionDisposition.Changed, session.DestroyLyingItem(session.Version, ids[1]).Disposition);
        Lists(map, (5, 6), ids[2..], ids[2..], "destroyed");
        Assert.AreEqual(GameSessionDisposition.Changed, session.SetMapChange(session.Version, Map1, SessionItemOff.Key(ids[2]), 1).Disposition);
        Lists(map, (5, 6), [], [], "switched off by a script");
    }

    [TestMethod]
    public void A_junk_pile_the_session_made_is_listed_without_its_things_and_does_not_burn()
    {
        using var session = ConversationSessionFixture.CreateWithHero();
        AreaObjectRecord[] rows = [Loose('b', 5, 6), Held('c'), Held('d'), Holder('f', 2) with { WorldX = 1, WorldY = 1 }];
        string own = AreaUseScriptHost.EntityId(rows[0]), first = AreaUseScriptHost.EntityId(rows[1]), second = AreaUseScriptHost.EntityId(rows[2]), chest = AreaUseScriptHost.EntityId(rows[3]);
        var facts = new SessionItemFacts(Kind, 5, 0, -1, null, []);
        var (map, _) = Cast(session, new([new(chest, SessionHolderKind.Container, false, false, [], [first, second])], [new(own, facts, new CellCoord(5, 6)), new(first, facts, null), new(second, facts, null)]), rows, []);
        Assert.AreEqual(GameSessionDisposition.Changed, session.DamageObject(session.Version, new(Map1, chest, new() { Kind = DamageableObjectKind.Container, Points = 10, Cell = new(9, 9) }), 30000).Disposition);
        var pile = session.QueryJunkPiles().Single();
        Lists(map, (pile.Cell.X, pile.Cell.Y), [pile.Entity], [], "the pile alone");
        Assert.AreEqual(0, map.ObjectsAt(new((uint)pile.Cell.X, (uint)pile.Cell.Y), 0x7FE0).Count, "the type mask");
        // A push joins no pile (0x43E770): the item lies beside it, and before it in the list.
        Assert.AreEqual(GameSessionDisposition.Changed, session.MoveGroundItem(session.Version, own, pile.Cell).Disposition);
        Lists(map, (pile.Cell.X, pile.Cell.Y), [own, pile.Entity], [own], "a pushed item beside the pile");
    }

    [TestMethod]
    public void The_pointers_tile_answers_with_a_drop_the_view_draws_under_a_key_of_its_own()
    {
        using var session = ConversationSessionFixture.CreateWithHero();
        AreaObjectRecord[] rows = [Holder('e', 16) with { WorldX = 1, WorldY = 1 }];
        var npc = AreaUseScriptHost.EntityId(rows[0]);
        var (map, _) = Cast(session, new([new(npc, SessionHolderKind.Npc, false, false, [], [])], []), rows, []);
        var made = Make(session, 9, 9);
        var cell = session.QueryPlacedItems().Single().Cell;
        Assert.AreEqual(GameSessionFailure.None, session.WriteObjectFlag(session.Version, npc, SessionObjectFlagField.Object, SpellTargetObject.DontDraw, true, dataHas: false).Failure);
        AreaObjectKey? Pick() => AreaPointerPick.Settle(rows[0].Key, session, map, new((uint)cell.X, (uint)cell.Y), AreaPointerPick.PressMask, _ => true);
        Assert.IsNull(Pick(), "the view draws no such body");
        map.DrawnKeyOfEntity = entity => entity == made ? Key('b') : null;
        Assert.AreEqual(Key('b'), Pick());
    }

    // The data gives an item in a holder's list no cell; the view draws it under its own row's key once it is dropped.
    [TestMethod]
    public void The_pointers_tile_answers_with_a_drop_whose_row_has_no_cell()
    {
        using var session = ConversationSessionFixture.CreateWithHero();
        AreaObjectRecord[] rows = [Holder('e', 16) with { WorldX = 1, WorldY = 1 }, Held('c') with { WorldX = null, WorldY = null }];
        string npc = AreaUseScriptHost.EntityId(rows[0]), dropped = AreaUseScriptHost.EntityId(rows[1]);
        var (map, _) = Cast(session, new([new(npc, SessionHolderKind.Npc, false, false, [], [dropped])], [new(dropped, new SessionItemFacts(Kind, 5, 0, -1, null, []), null)]), rows, []);
        Assert.AreEqual(GameSessionDisposition.Changed, session.SetMapChange(session.Version, Map1, MapChangeKey.ForEntity(dropped, GameSessionOwner.ItemDroppedProperty), GameSessionOwner.ItemDroppedValue(new(5, 6))).Disposition);
        Assert.AreEqual(GameSessionFailure.None, session.WriteObjectFlag(session.Version, npc, SessionObjectFlagField.Object, SpellTargetObject.DontDraw, true, dataHas: false).Failure);
        Assert.AreEqual(rows[1].Key, AreaPointerPick.Settle(rows[0].Key, session, map, new(5, 6), AreaPointerPick.PressMask, _ => true));
    }

    [TestMethod]
    public void A_made_item_a_push_moved_comes_after_the_made_item_of_the_tile()
    {
        using var session = ConversationSessionFixture.CreateWithHero();
        var (map, _) = Cast(session, new([], []), [], []);
        string older = Make(session, 9, 9), newer = Make(session, 12, 9);
        var cell = session.QueryPlacedItems().Single(item => item.Entity == newer).Cell;
        Assert.AreEqual(GameSessionDisposition.Changed, session.MoveGroundItem(session.Version, older, cell).Disposition);
        CollectionAssert.AreEqual(new[] { newer, older }, map.ObjectsAt(new((uint)cell.X, (uint)cell.Y), Everything).Select(o => o.Id).ToArray());
    }
}
