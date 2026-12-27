using Arcanum.Input;
using Arcanum.Presentation.Focus;
using Arcanum.Session;
using Arcanum.Simulation.Equipment;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>The pad's places in the inventory windows are the mouse's own hit regions: each is asked back through the window's hit test.</summary>
[TestClass]
public sealed class InventoryFocusTests
{
    private static readonly (int, int) Button = (30, 28);

    private static AreaInventoryView View(params (string Entity, int Slot, int Width, int Height)[] pack) => new([], null, null, [])
    {
        Grid = [.. pack.Select(item => new AreaGridItem(item.Entity, item.Slot, item.Width, item.Height, item.Entity))],
        Doll = [.. Enum.GetValues<EquipmentSlot>().Select(slot => new AreaDollSlot(slot, slot is EquipmentSlot.Weapon or EquipmentSlot.Armor or EquipmentSlot.Boots ? "worn:" + slot : null, null))],
    };

    private static readonly AreaInventoryView Pack = View(("sword", 0, 2, 4), ("potion", 2, 1, 1), ("rope", 13, 2, 2), ("key", 109, 1, 1));

    private static AreaInventoryView Loot(params (string Entity, int Location, int Width, int Height)[] items) => Pack with
    {
        Holder = "body", LootGrid = [.. items.Select(item => new AreaLootGridItem(item.Entity, item.Location, item.Width, item.Height, item.Entity, default!))], BodyDoll = Pack.Doll,
    };

    private static InventoryFocusState Own(AreaInventoryHeld? held = null) => new(Pack, AreaInventoryMode.Own) { Held = held, Arrange = Button };

    private static InventoryFocusState Side(AreaInventoryView view, AreaInventoryHeld? held = null, int scroll = 0) => new(view, AreaInventoryMode.Loot)
    {
        Held = held, Scroll = scroll, ScrollMax = 4, Arrange = Button, TakeAll = Button, Toggles = (Button, Button), HeroToggles = true, PartnerToggles = true,
    };

    private static readonly AreaInventoryHeld Hand = new("sword", null, 0);

    [TestMethod]
    public void EveryPlaceOfTheOwnWindowIsWhereTheMouseHitsIt()
    {
        foreach (var target in InventoryFocus.Map(Own()).Targets.Concat(InventoryFocus.Map(Own(Hand)).Targets))
        {
            var (x, y) = ((float)target.Point.X, (float)target.Point.Y);
            var hit = AreaInventoryDrag.HitTest(x, y);
            var name = target.Id.Split(':')[^1];
            var expected = target.Id switch
            {
                "hero:use-box" => hit.Icon == AreaInventoryIcon.Use,
                "hero:drop-box" => hit.Icon == AreaInventoryIcon.Drop,
                "hero:arrange" => AreaInventoryArtLayout.ArrangeHit(x, y, Button) && hit == AreaInventoryHit.None,
                "hero:weapon-lines" or "hero:armour-lines" => hit == AreaInventoryHit.None &&
                    AreaStatHotSpots.Hit(AreaInventoryMode.Own, false, false, x, y, default, default, (_, _, _) => false)?.Target == (name == "weapon-lines" ? AreaStatTarget.HeroWeapon : AreaStatTarget.HeroArmour),
                _ when target.Id.StartsWith("hero:slot:", StringComparison.Ordinal) => hit.Slot?.ToString() == name,
                _ when target.Id.StartsWith("hero:cell:", StringComparison.Ordinal) => hit.Cell?.ToString() == name,
                _ => AreaInventoryDrag.Press(Pack, hit) is { Offset: 0 } pressed && pressed.Entity == name,
            };
            Assert.IsTrue(expected, $"{target.Id} at {x}, {y} hits {hit}");
        }
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(true, true)]
    public void EveryPlaceOfTheLootWindowIsWhereTheMouseHitsIt(bool dolls, bool held)
    {
        var view = Loot(("ring", 0, 1, 1), ("robe", 35, 2, 3), ("boots", 90, 2, 2));
        var state = Side(view, held ? Hand : null, scroll: 3) with { HeroDoll = dolls, PartnerDoll = dolls };
        var map = InventoryFocus.Map(state);
        foreach (var target in map.Targets)
        {
            var (x, y) = ((float)target.Point.X, (float)target.Point.Y);
            var hit = AreaLootArtLayout.HitTest(x, y, state.Scroll, Button, dolls, dolls);
            var name = target.Id.Split(':')[^1];
            var stat = AreaStatHotSpots.Hit(AreaInventoryMode.Loot, dolls, dolls, x, y, default, default, (_, _, _) => false)?.Target;
            var expected = target.Id switch
            {
                "holder:take-all" => hit.TakeAll,
                "holder:doll" or "holder:bag" => AreaLootArtLayout.ToggleHit(x, y, Button, Button) == (name == "doll"),
                "hero:doll" or "hero:bag" => AreaHeroDollToggle.ToggleHit(x, y, Button, Button) == (name == "doll"),
                "hero:arrange" => AreaInventoryArtLayout.ArrangeHit(x, y, Button),
                "hero:weapon-lines" => stat == AreaStatTarget.HeroWeapon,
                "hero:armour-lines" => stat == AreaStatTarget.HeroArmour,
                "holder:weapon-lines" => stat == AreaStatTarget.PartnerWeapon,
                "holder:armour-lines" => stat == AreaStatTarget.PartnerArmour,
                "hero:use-box" => hit.Icon == AreaInventoryIcon.Use,
                "hero:drop-box" => hit.Icon == AreaInventoryIcon.Drop,
                _ when target.Id.StartsWith("hero:slot:", StringComparison.Ordinal) => hit.Slot?.ToString() == name,
                _ when target.Id.StartsWith("holder:slot:", StringComparison.Ordinal) => hit.Location is { } slot && ((EquipmentSlot)slot).ToString() == name,
                _ when target.Id.StartsWith("hero:cell:", StringComparison.Ordinal) => hit.Cell?.ToString() == name,
                _ when target.Id.StartsWith("holder:cell:", StringComparison.Ordinal) => hit.Location?.ToString() == name,
                _ => AreaLootArtLayout.Press(view, hit)?.Entity == name,
            };
            Assert.IsTrue(expected, $"{target.Id} at {x}, {y} hits {hit} {stat}");
        }
        Assert.AreEqual(held, map.Find("hero:drop-box") is not null, "the boxes take only an item in hand");
        Assert.AreEqual(held, map.Find("holder:take-all") is null, "a button takes no item");
    }

    [TestMethod]
    public void WithAnItemInHandEveryCellAndSlotIsAPlace()
    {
        var map = InventoryFocus.Map(Own(Hand));
        Assert.AreEqual(120 + 9 + 2, map.Targets.Count);
        CollectionAssert.AreEqual(new[] { InventoryFocus.Right, InventoryFocus.Left }, map.Sections.ToArray());
    }

    [TestMethod]
    public void AnItemThatIsLiftedLeavesThePadOnItsCellAndPutDownTakesItAgain()
    {
        var pad = new FocusNavigator();
        pad.Show(InventoryFocus.Map(Own()));
        pad.Focus("hero:item:rope");
        pad.Show(InventoryFocus.Map(Own(new("rope", null, 0))));
        Assert.AreEqual("hero:cell:13", pad.Current!.Id);
        pad.Show(InventoryFocus.Map(Own()));
        Assert.AreEqual("hero:item:rope", pad.Current.Id);
    }

    [TestMethod]
    public void EveryPlaceIsReachedByStepsAndShoulders()
    {
        var random = new Random(1378);
        for (var round = 0; round < 2000; round++)
        {
            var taken = new bool[120];
            var pack = new List<(string, int, int, int)>();
            for (var n = 0; n < 12; n++)
            {
                var (width, height, slot) = (random.Next(1, 4), random.Next(1, 5), random.Next(120));
                var cells = Enumerable.Range(0, width * height).Select(i => slot + i % width + i / width * 10).ToArray();
                if (slot % 10 + width > 10 || slot / 10 + height > 12 || cells.Any(cell => taken[cell])) continue;
                foreach (var cell in cells) taken[cell] = true;
                pack.Add(("item" + n, slot, width, height));
            }
            var map = InventoryFocus.Map(Own() with { View = View([.. pack]) });
            // A start in each section stands for the shoulders.
            var seen = new HashSet<string>(map.Sections.Select(section => map.Targets.First(target => target.Section == section).Id));
            var queue = new Queue<string>(seen);
            while (queue.TryDequeue(out var id))
                foreach (var direction in Enum.GetValues<FocusDirection>())
                    if (map.Neighbour(map.Find(id)!, direction) is { } next && seen.Add(next.Id)) queue.Enqueue(next.Id);
            CollectionAssert.AreEquivalent(map.Targets.Select(target => target.Id).ToArray(), seen.ToArray(), $"round {round}: {string.Join(" ", pack)}");
        }
    }

    [TestMethod]
    public void AStepBelowTheShownRowsScrollsToTheNextItem()
    {
        var state = Side(Loot(("ring", 0, 1, 1), ("robe", 92, 2, 3)));
        var map = InventoryFocus.Map(state);
        Assert.IsNull(map.Find("holder:item:robe"), "row 9 is hidden");
        Assert.AreEqual((4, "holder:item:robe"), InventoryFocus.Beyond(state, map, map.Find("holder:item:ring")!, FocusDirection.Down));
        Assert.IsNull(InventoryFocus.Beyond(state, map, map.Find("holder:item:ring")!, FocusDirection.Up));
        Assert.IsNull(InventoryFocus.Beyond(state, map, map.Find("hero:item:key")!, FocusDirection.Down), "the pack has no hidden rows");

        var down = state with { Scroll = 4 };
        map = InventoryFocus.Map(down);
        Assert.AreEqual((0, "holder:item:ring"), InventoryFocus.Beyond(down, map, map.Find("holder:item:robe")!, FocusDirection.Up));
    }

    [TestMethod]
    public void WithAnItemInHandAStepBelowTheShownRowsScrollsByOneRow()
    {
        var state = Side(Loot(), Hand, scroll: 3);
        var map = InventoryFocus.Map(state);
        Assert.AreEqual((4, "holder:cell:115"), InventoryFocus.Beyond(state, map, map.Find("holder:cell:105")!, FocusDirection.Down));
        Assert.AreEqual((2, "holder:cell:25"), InventoryFocus.Beyond(state, map, map.Find("holder:cell:35")!, FocusDirection.Up));
        Assert.IsNull(InventoryFocus.Beyond(state, map, map.Find("holder:cell:45")!, FocusDirection.Up));
        var end = state with { Scroll = 4 };
        map = InventoryFocus.Map(end);
        Assert.IsNull(InventoryFocus.Beyond(end, map, map.Find("holder:cell:115")!, FocusDirection.Down), "the last row");
    }

    [TestMethod]
    [DataRow(2, 0, 0, DisplayName = "a half hidden first row comes back")]
    [DataRow(0, 0, 0)]
    public void TheItemThePadStandsOnIsShownFromItsFirstCell(int scroll, int location, int expected)
    {
        var state = Side(Loot(("robe", location, 2, 4)), scroll: scroll);
        Assert.AreEqual(expected, InventoryFocus.ScrollFor(state, InventoryFocus.Map(state).Find("holder:item:robe")!));
    }
}
