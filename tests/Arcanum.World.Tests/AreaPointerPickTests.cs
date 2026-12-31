using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Magic;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>The pointer's target test behind the screen pick (0x4F28A0, 0x4F2D20): a hidden body is refused unless it sleeps, and the pointer's tile answers instead. Invented NPCs, no original data.</summary>
[TestClass]
public sealed class AreaPointerPickTests
{
    private static readonly SpellLocation TileOfA = new(62, 10), TileOfB = new(130, 10), Bare = new(20, 20);

    private static AreaSpellCastMap Map(AreaAiHostRebindTests.Fixture f, params AreaObjectRecord[] before) => new(f.Session, AreaAiHostRebindTests.Map, AreaAiHostRebindTests.Sector(0, 0), [.. before, f.RowA, f.RowB], f.Combat, () => AreaAiHostRebindTests.HeroCell, () => null);

    private static void Write(AreaAiHostRebindTests.Fixture f, string entity, SessionObjectFlagField field, int mask, bool on) =>
        Assert.AreEqual(GameSessionFailure.None, f.Session.WriteObjectFlag(f.Session.Version, entity, field, mask, on, dataHas: false).Failure);

    private static void Hide(AreaAiHostRebindTests.Fixture f, string entity, bool on) => Write(f, entity, SessionObjectFlagField.Object, SpellTargetObject.DontDraw, on);

    [TestMethod]
    public void A_hidden_body_is_refused_for_the_objects_of_the_pointers_tile()
    {
        using var f = AreaAiHostRebindTests.Open();
        var map = Map(f);
        AreaObjectKey? Pick(SpellLocation? tile, Func<AreaObjectKey, bool>? passable = null) => AreaPointerPick.Settle(f.RowA.Key, f.Session, map, tile, AreaPointerPick.PressMask, passable ?? (_ => true));

        Assert.AreEqual(f.RowA.Key, Pick(TileOfB), "a drawn body is what the pointer is on, whatever its tile holds");
        Hide(f, f.A, true);
        Assert.IsNull(Pick(Bare), "nothing on the tile: a press goes to the ground");
        Assert.IsNull(Pick(null), "no tile under the pointer");
        Assert.IsNull(Pick(TileOfA), "the body is on its own tile's list and is refused there again");
        Assert.AreEqual(f.RowB.Key, Pick(TileOfB), "the tile's object is taken without its picture being under the pointer");
        Assert.IsNull(Pick(TileOfB, key => key != f.RowB.Key), "an object the pick sees through is not taken");
        Assert.IsNull(Pick(new((uint)AreaAiHostRebindTests.HeroCell.X, (uint)AreaAiHostRebindTests.HeroCell.Y)), "the hero is not taken");
        Hide(f, f.B, true);
        Assert.IsNull(Pick(TileOfB), "a hidden object of the tile is refused too");
        Hide(f, f.A, false);
        Assert.AreEqual(f.RowA.Key, Pick(Bare), "shown again");
    }

    [TestMethod]
    public void A_hidden_sleeper_and_an_invisible_body_pass()
    {
        using var f = AreaAiHostRebindTests.Open();
        var map = Map(f);
        Hide(f, f.A, true);
        Write(f, f.A, SessionObjectFlagField.Critter, SpellTargetObject.Sleeping, true);
        Assert.AreEqual(f.RowA.Key, AreaPointerPick.Settle(f.RowA.Key, f.Session, map, Bare, AreaPointerPick.HoverMask, _ => true), "the sleeper in a bed");
        Write(f, f.A, SessionObjectFlagField.Critter, SpellTargetObject.Sleeping, false);
        Assert.IsNull(AreaPointerPick.Settle(f.RowA.Key, f.Session, map, Bare, AreaPointerPick.HoverMask, _ => true), "awake and hidden");
        Write(f, f.B, SessionObjectFlagField.Object, AreaBodyStyleRules.Invisible, true);
        Assert.AreEqual(f.RowB.Key, AreaPointerPick.Settle(f.RowB.Key, f.Session, map, Bare, AreaPointerPick.HoverMask, _ => true), "the target test does not ask for invisible");
    }

    [TestMethod]
    public void Nothing_found_or_nothing_known_changes_nothing()
    {
        using var f = AreaAiHostRebindTests.Open();
        Hide(f, f.A, true);
        Assert.IsNull(AreaPointerPick.Settle(null, f.Session, Map(f), Bare, AreaPointerPick.PressMask, _ => true), "bare ground");
        Assert.IsNull(AreaPointerPick.Settle(null, f.Session, null, TileOfB, AreaPointerPick.PressMask, _ => true), "no map of objects and no picture");
        Assert.AreEqual(f.RowA.Key, AreaPointerPick.Settle(f.RowA.Key, f.Session, null, Bare, AreaPointerPick.PressMask, _ => true), "no map of objects");
        Assert.AreEqual(f.RowA.Key, AreaPointerPick.Settle(f.RowA.Key, null, Map(f), Bare, AreaPointerPick.PressMask, _ => true), "no session");
    }

    [TestMethod]
    public void A_press_steps_over_a_wall_of_the_tile_and_the_hover_out_of_combat_does_not()
    {
        using var f = AreaAiHostRebindTests.Open();
        var wall = f.RowB with { Key = new(new string('a', 64), AreaAiHostRebindTests.Map, AreaSourceKind.Mobile, 1, 7, 700, new string('e', 64), 100), Type = AreaHoverIndex.WallType };
        var map = Map(f, wall);
        Hide(f, f.A, true);
        AreaObjectKey? Pick(ulong mask) => AreaPointerPick.Settle(f.RowA.Key, f.Session, map, TileOfB, mask, _ => true);
        Assert.AreEqual(f.RowB.Key, Pick(AreaPointerPick.PressMask), "the mask of a press names no wall");
        Assert.AreEqual(wall.Key, Pick(AreaPointerPick.HoverMask), "the hover's mask has no such bit");
        AreaObjectKey? On(ulong mask) => AreaPointerPick.Settle(wall.Key, f.Session, map, TileOfA, mask, _ => true);
        Hide(f, f.A, false);
        Assert.AreEqual(f.RowA.Key, On(AreaPointerPick.PressMask), "the picture of a wall leaves a press to the pointer's tile");
        Assert.AreEqual(wall.Key, On(AreaPointerPick.HoverMask), "and the hover names it");
    }

    [TestMethod]
    public void With_no_picture_under_the_pointer_its_tile_answers()
    {
        using var f = AreaAiHostRebindTests.Open();
        var map = Map(f);
        AreaObjectKey? Pick(SpellLocation? tile, Func<AreaObjectKey, bool>? passable = null) => AreaPointerPick.Settle(null, f.Session, map, tile, AreaPointerPick.PressMask, passable ?? (_ => true));
        Assert.AreEqual(f.RowB.Key, Pick(TileOfB));
        Assert.IsNull(Pick(null), "no tile under the pointer");
        Assert.IsNull(Pick(TileOfB, _ => false), "an object the pick sees through");
        Hide(f, f.B, true);
        Assert.IsNull(Pick(TileOfB), "hidden and awake");
    }

    [TestMethod]
    public void Out_of_combat_mode_the_hero_ends_the_search_of_his_tile()
    {
        using var f = AreaAiHostRebindTests.Open();
        var at = AreaAiHostRebindTests.HeroCell;
        // The portal's offset puts it before or behind who stands in the middle of the tile, by the rotation of its art.
        AreaObjectRecord Door(int rotation) => Standing(f, 1, 1, [(0, (3L << 28) | ((long)rotation << 11))]) with { WorldX = at.X, WorldY = at.Y };
        AreaObjectKey? Pick(AreaObjectRecord door, bool heroEnds) => AreaPointerPick.Settle(null, f.Session, Map(f, door), new((uint)at.X, (uint)at.Y), AreaPointerPick.PressMask, _ => true, heroEnds);
        var (behind, before) = (Door(0), Door(3));
        Assert.AreEqual(behind.Key, Pick(behind, true), "it comes before him");
        Assert.IsNull(Pick(before, true), "he comes before it");
        Assert.AreEqual(before.Key, Pick(before, false), "in combat mode he is stepped over");
    }

    [TestMethod]
    public void The_tile_is_searched_from_what_lies_flat_and_from_its_back()
    {
        using var f = AreaAiHostRebindTests.Open();
        AreaObjectRecord At(int index, int type, params (int, long)[] fields) => Standing(f, index, type, fields) with { WorldX = 20, WorldY = 20 };
        var near = At(1, 2, (2, 0), (3, 10)); var far = At(2, 2, (2, 0), (3, -10)); var flat = At(3, 3, (18, 0x4)); var under = At(4, 3, (18, 0x4), (36, 0x200)); var through = At(5, 3, (18, 0x804), (36, 0x200));
        var map = Map(f, near, far, flat, under, through);
        CollectionAssert.AreEqual(new[] { through, under, flat, far, near }.Select(map.Id).ToArray(), map.ObjectsAt(Bare, SpellUiRules.PickTileTypes).Select(o => o.Id).ToArray());
        AreaObjectKey? Pick(params AreaObjectRecord[] spared) => AreaPointerPick.Settle(null, f.Session, map, Bare, AreaPointerPick.HoverMask, key => spared.All(row => row.Key != key));
        Assert.AreEqual(under.Key, Pick(), "a click-through object is stepped over");
        Assert.AreEqual(flat.Key, Pick(under));
        Assert.AreEqual(far.Key, Pick(under, flat), "the object at the back, not the first of the map's rows");
    }

    // A row of its own beside the fixture's NPCs, with these fields.
    private static AreaObjectRecord Standing(AreaAiHostRebindTests.Fixture f, int index, int type, (int Slot, long Number)[] fields) => f.RowB with
    {
        Key = new(new string('a', 64), AreaAiHostRebindTests.Map, AreaSourceKind.Mobile, 1, 70 + index, 700 + index, new string((char)('0' + index), 64), 100), Type = type,
        EffectiveFields = [.. fields.Select(field => new AreaFieldValue(field.Slot, AreaPresence.Value, default, field.Number, [], null))],
    };
}
