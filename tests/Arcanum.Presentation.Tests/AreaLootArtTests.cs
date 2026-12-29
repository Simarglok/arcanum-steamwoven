using Arcanum.Data.Area;
using Arcanum.Data.Characters;
using Arcanum.Data.Messages;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Equipment;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Arcanum.World.Tests;

namespace Arcanum.Presentation.Tests;

/// <summary>ARC-UI-052: the loot window's original layout (ledger IW26–IW32): the holder's grid and its scroll, the hit test, the press and
/// release of the holder's items, the boxes' refused art and the holder's image (no game data). ARC-UI-065: the steal window's frame, drops
/// and right releases (IW35–IW36).</summary>
[TestClass]
public sealed class AreaLootArtTests
{
    private static readonly SessionItemKind Kind = new(SessionItemType.Generic, 9000, 0, 0);

    private static AreaInventoryView View(params AreaLootGridItem[] loot) =>
        new([], "npc:1", "Body", []) { LootGrid = loot, Grid = [new AreaGridItem("own:1", 0, 1, 1, "Own")] };

    [TestMethod]
    public void TheContentsWindowOfMode4HasNoTakeAllNoTogglesForAContainerAndNoRightReleaseMove()
    {
        // ARC-RES-1327 (ledger XR16): Take all is mode 2's alone, the doll toggles are made for a body (mode 4 shows containers), and the right release moves nothing in mode 4.
        Assert.IsFalse(AreaLootArtLayout.TakeAllShown(AreaInventoryMode.Contents));
        var container = new AreaInventoryView([], "box", "Box", []) { Contents = true, HolderContainer = true, LootGrid = [new("loot:1", 0, 1, 1, "Ring", Kind)] };
        Assert.IsFalse(AreaLootArtLayout.TogglesShown(AreaInventoryMode.Contents, container));
        Assert.IsNull(AreaLootArtLayout.RightRelease(container, new AreaLootHit(null, null, 0, false), AreaInventoryMode.Contents));
        Assert.AreEqual(AreaRoundViewRelease.Close, AreaInventoryHole.Release(AreaInventoryMode.Contents, false), "a release in the round view closes it, as in every mode");
    }

    [TestMethod]
    public void TheLootArtsAreRead()
    {
        CollectionAssert.AreEqual(new[] { 234, 808, 348, 347 }, AreaLootArtLayout.ArtNumbers.ToArray());
        CollectionAssert.IsSubsetOf(AreaLootArtLayout.ArtNumbers.ToArray(), AreaInventoryArtContent.Numbers.ToArray());
        CollectionAssert.IsSubsetOf(AreaLootArtLayout.ImageNumbers.ToArray(), AreaInventoryArtContent.Numbers.ToArray());
        CollectionAssert.AllItemsAreUnique(AreaInventoryArtContent.Numbers.ToArray());
    }

    [TestMethod]
    public void TheHoldersGridIsTenByEightShownRowsFrom8And136WithItsScroll()
    {
        Assert.AreEqual(new AreaLootHit(null, null, 0, false), AreaLootArtLayout.HitTest(8, 136, 0, (0, 0)));
        Assert.AreEqual(new AreaLootHit(null, null, 79, false), AreaLootArtLayout.HitTest(8 + 319.9f, 136 + 255.9f, 0, (0, 0)));
        Assert.AreEqual(new AreaLootHit(null, null, 21, false), AreaLootArtLayout.HitTest(8 + 32, 136, 2, (0, 0)), "(row + scroll) × 10 + column");
        Assert.AreEqual(AreaLootHit.None, AreaLootArtLayout.HitTest(8 + 320, 136, 0, (0, 0)), "the scroll bar's column");
        Assert.AreEqual(AreaLootHit.None, AreaLootArtLayout.HitTest(8, 136 + 256, 0, (0, 0)), "below the eighth row");
        Assert.AreEqual(AreaLootHit.None, AreaLootArtLayout.HitTest(160, 200 - 70, 0, (0, 0)), "the hero's doll is not shown: no slot");
    }

    // ARC-UI-072 (B30, ledger WL4/IW29): the body's doll view.
    private static AreaInventoryView DollView(string? helmet, string? weapon) => new([], "npc:1", "Body", [])
    {
        Grid = [new AreaGridItem("own:1", 0, 1, 1, "Own")],
        BodyDoll = Enum.GetValues<Arcanum.Simulation.Equipment.EquipmentSlot>().Select(slot => slot switch
        {
            Arcanum.Simulation.Equipment.EquipmentSlot.Helmet when helmet is not null => new AreaDollSlot(slot, helmet, "Helmet"),
            Arcanum.Simulation.Equipment.EquipmentSlot.Weapon when weapon is not null => new AreaDollSlot(slot, weapon, "Dagger"),
            _ => new AreaDollSlot(slot, null, null),
        }).ToArray(),
    };

    [TestMethod]
    public void TheBodysDollHasNineSlotRectanglesFromTheTableAndHitsOnlyThemAndTheirLocationsAreTheWearSlots()
    {
        Assert.AreEqual(9, AreaLootArtLayout.BodySlotRects.Count);
        // The helmet's rectangle 157, 182, 42 × 42 and the boots' 156, 330, 42 × 42 (table 0x5CAE08).
        Assert.AreEqual(new AreaLootHit(null, null, 1000, false), AreaLootArtLayout.HitTest(157, 182, 0, (0, 0), doll: true));
        Assert.AreEqual(new AreaLootHit(null, null, 1000, false), AreaLootArtLayout.HitTest(157 + 41.9f, 182 + 41.9f, 0, (0, 0), doll: true));
        Assert.AreEqual(AreaLootHit.None, AreaLootArtLayout.HitTest(157 + 42, 182 + 10, 0, (0, 0), doll: true), "just right of the helmet");
        Assert.AreEqual(new AreaLootHit(null, null, 1008, false), AreaLootArtLayout.HitTest(160, 335, 0, (0, 0), doll: true));
        Assert.AreEqual(new AreaLootHit(null, null, 1004, false), AreaLootArtLayout.HitTest(100, 260, 0, (0, 0), doll: true), "the weapon's");
        // The grid is not there in the doll view: its first cell hits nothing, and Take all and the hero's side still hit.
        Assert.AreEqual(AreaLootHit.None, AreaLootArtLayout.HitTest(8, 136, 0, (0, 0), doll: true));
        Assert.IsTrue(AreaLootArtLayout.HitTest(AreaLootArtLayout.TakeAll.X + 1, AreaLootArtLayout.TakeAll.Y + 1, 0, (10, 10), doll: true).TakeAll);
        Assert.IsNotNull(AreaLootArtLayout.HitTest(AreaInventoryDrag.GridX + 4, AreaInventoryDrag.GridY + 4, 0, (0, 0), doll: true).Cell);
        // Without the doll view the same point is the grid's.
        Assert.AreEqual(new AreaLootHit(null, null, 2, false), AreaLootArtLayout.HitTest(8 + 64, 136, 0, (0, 0)));
    }

    [TestMethod]
    public void AWornItemOfTheDollPressesAsTheHoldersItemAndTakesOnTheHerosGrid()
    {
        var view = DollView("helm", "dagger");
        var held = AreaLootArtLayout.Press(view, AreaLootArtLayout.HitTest(100, 260, 0, (0, 0), doll: true));
        Assert.AreEqual(new AreaInventoryHeld("dagger", null, 0) { Partner = true }, held);
        Assert.IsNull(AreaLootArtLayout.Press(view, AreaLootArtLayout.HitTest(250, 192, 0, (0, 0), doll: true)), "an empty slot (ring 2)");
        Assert.AreEqual((int)Arcanum.Simulation.Equipment.EquipmentSlot.Ring2, AreaLootArtLayout.HitTest(250, 192, 0, (0, 0), doll: true).Location, "x 241 and up is ring 2");
        Assert.AreEqual((int)Arcanum.Simulation.Equipment.EquipmentSlot.Ring1, AreaLootArtLayout.HitTest(230, 192, 0, (0, 0), doll: true).Location, "x 220..240 is ring 1");
        var heroItem = new AreaInventoryHeld("hero-item", null, 0);
        Assert.AreEqual(new AreaInventoryDrop(AreaInventoryDropKind.Plant, heroItem, Slot: Arcanum.Simulation.Equipment.EquipmentSlot.Weapon),
            AreaLootArtLayout.Release(heroItem, AreaLootArtLayout.HitTest(100, 260, 0, (0, 0), doll: true), AreaInventoryMode.Steal), "a hero's item on a doll slot of the steal window is planted when the slot takes it");
        var drop = AreaLootArtLayout.Release(held!, AreaLootArtLayout.HitTest(AreaInventoryDrag.GridX + 4, AreaInventoryDrag.GridY + 4, 0, (0, 0), doll: true), AreaInventoryMode.Loot);
        Assert.AreEqual(AreaInventoryDropKind.Take, drop.Kind);
        Assert.AreEqual(AreaInventoryDropKind.PutBack, AreaLootArtLayout.Release(held!, AreaLootArtLayout.HitTest(160, 200, 0, (0, 0), doll: true), AreaInventoryMode.Loot).Kind,
            "released on the doll again: it goes back");
        Assert.AreEqual(AreaInventoryDropKind.Take, AreaLootArtLayout.RightRelease(view, AreaLootArtLayout.HitTest(160, 200, 0, (0, 0), doll: true), AreaInventoryMode.Loot)?.Kind);
    }

    [TestMethod]
    public void TheDollAndBagButtonsAreAtTheirPlacesInTheLootAndStealWindowsOfANonContainerAndTheirArtsAreOptional()
    {
        Assert.AreEqual(true, AreaLootArtLayout.ToggleHit(23, 108, (30, 20), (30, 20)));
        Assert.AreEqual(false, AreaLootArtLayout.ToggleHit(74 + 29, 108 + 19, (30, 20), (30, 20)));
        Assert.IsNull(AreaLootArtLayout.ToggleHit(23 + 30, 108, (30, 20), (30, 20)));
        Assert.IsNull(AreaLootArtLayout.ToggleHit(60, 108, (30, 20), (30, 20)));
        var body = DollView(null, null);
        Assert.IsTrue(AreaLootArtLayout.TogglesShown(AreaInventoryMode.Loot, body));
        Assert.IsTrue(AreaLootArtLayout.TogglesShown(AreaInventoryMode.Steal, body));
        Assert.IsFalse(AreaLootArtLayout.TogglesShown(AreaInventoryMode.Own, body));
        Assert.IsFalse(AreaLootArtLayout.TogglesShown(AreaInventoryMode.Barter, body));
        Assert.IsFalse(AreaLootArtLayout.TogglesShown(AreaInventoryMode.Loot, body with { HolderContainer = true }), "a container has no doll");
        CollectionAssert.AreEqual(new[] { 349, 338, 339 }, AreaLootArtLayout.DollArtNumbers.ToArray());
        CollectionAssert.IsSubsetOf(AreaLootArtLayout.DollArtNumbers.ToArray(), AreaInventoryArtContent.Numbers.ToArray());
        CollectionAssert.DoesNotContain(AreaLootArtLayout.ArtNumbers.ToArray(), 349, "the doll arts are optional: the grid view stays without them");
    }

    [TestMethod]
    public void TheHerosSideIsItsGridAndBoxesAndTakeAllIsTheButtonsArt()
    {
        Assert.AreEqual(new AreaLootHit(0, null, null, false), AreaLootArtLayout.HitTest(368, 8, 3, (0, 0)), "the hero's grid does not scroll");
        Assert.AreEqual(new AreaLootHit(null, AreaInventoryIcon.Drop, null, false), AreaLootArtLayout.HitTest(703, 344, 0, (0, 0)));
        Assert.AreEqual(new AreaLootHit(null, AreaInventoryIcon.Use, null, false), AreaLootArtLayout.HitTest(703, 290, 0, (0, 0)));
        Assert.AreEqual(new AreaLootHit(null, null, null, true), AreaLootArtLayout.HitTest(301, 47, 0, (60, 20)));
        Assert.AreEqual(AreaLootHit.None, AreaLootArtLayout.HitTest(301 + 60, 47, 0, (60, 20)));
    }

    [TestMethod]
    public void AnItemIsDrawnAtItsLocationAndCutToTheShownRows()
    {
        var item = new AreaLootGridItem("loot:1", 23, 1, 2, "Sword", Kind);
        Assert.AreEqual((8f + 96, 136f + 64, 32f, 64f), AreaLootArtLayout.ItemRect(item, 0));
        Assert.AreEqual((8f + 96, 136f, 32f, 32f), AreaLootArtLayout.ItemRect(item, 3), "its upper cell is scrolled away");
        Assert.IsNull(AreaLootArtLayout.ItemRect(item, 4));
        Assert.AreEqual((8f + 96, 136f + 32 * 7, 32f, 32f), AreaLootArtLayout.ItemRect(new AreaLootGridItem("loot:2", 73, 1, 2, "Staff", Kind), 0));
        Assert.IsTrue(AreaLootArtLayout.GridLocation(0) && AreaLootArtLayout.GridLocation(999));
        Assert.IsFalse(AreaLootArtLayout.GridLocation(1004) || AreaLootArtLayout.GridLocation(2001) || AreaLootArtLayout.GridLocation(-1));
        Assert.AreEqual((4, 88), (AreaLootArtLayout.ScrollMax(container: false), AreaLootArtLayout.ScrollMax(container: true)));
    }

    [TestMethod]
    public void AHoldersItemIsTakenOnTheHerosGridAndGoesBackElsewhere()
    {
        var view = View(new AreaLootGridItem("loot:1", 11, 1, 2, "Sword", Kind));
        var held = AreaLootArtLayout.Press(view, new AreaLootHit(null, null, 21, false));
        Assert.AreEqual(new AreaInventoryHeld("loot:1", null, 10) { Partner = true }, held, "its lower cell: the grab's offset");
        Assert.IsNull(AreaLootArtLayout.Press(view, new AreaLootHit(null, null, 12, false)));
        Assert.AreEqual(AreaInventoryDropKind.Take, AreaLootArtLayout.Release(held!, new AreaLootHit(5, null, null, false), AreaInventoryMode.Loot).Kind);
        Assert.AreEqual(AreaInventoryDropKind.PutBack, AreaLootArtLayout.Release(held!, new AreaLootHit(null, AreaInventoryIcon.Drop, null, false), AreaInventoryMode.Loot).Kind);
        Assert.AreEqual(AreaInventoryDropKind.PutBack, AreaLootArtLayout.Release(held!, new AreaLootHit(null, null, 30, false), AreaInventoryMode.Loot).Kind);
        Assert.AreEqual(AreaInventoryDropKind.PutBack, AreaLootArtLayout.Release(held!, AreaLootHit.None, AreaInventoryMode.Loot).Kind);
    }

    [TestMethod]
    public void TheHerosItemMovesAsInItsOwnWindowOrIntoTheHolder()
    {
        var view = View();
        var own = AreaLootArtLayout.Press(view, new AreaLootHit(0, null, null, false));
        Assert.AreEqual(new AreaInventoryHeld("own:1", null, 0), own);
        Assert.AreEqual(new AreaInventoryDrop(AreaInventoryDropKind.GridMove, own!, GridSlot: 7), AreaLootArtLayout.Release(own!, new AreaLootHit(7, null, null, false), AreaInventoryMode.Loot));
        Assert.AreEqual(AreaInventoryDropKind.DropToGround, AreaLootArtLayout.Release(own!, new AreaLootHit(null, AreaInventoryIcon.Drop, null, false), AreaInventoryMode.Loot).Kind);
        Assert.AreEqual(new AreaInventoryDrop(AreaInventoryDropKind.Give, own!, GridSlot: 3), AreaLootArtLayout.Release(own!, new AreaLootHit(null, null, 3, false), AreaInventoryMode.Loot), "ARC-UI-1925: the move into the holder, 0x575360");
    }

    [TestMethod]
    public void TheBoxesRefuseTheHoldersItem()
    {
        var partner = new AreaInventoryHeld("loot:1", null, 0) { Partner = true };
        var own = new AreaInventoryHeld("own:1", null, 0);
        Assert.AreEqual(348, AreaLootArtLayout.BoxArt(AreaInventoryIcon.Drop, partner, over: true));
        Assert.AreEqual(347, AreaLootArtLayout.BoxArt(AreaInventoryIcon.Use, partner, over: true));
        Assert.AreEqual(224, AreaLootArtLayout.BoxArt(AreaInventoryIcon.Drop, partner, over: false));
        Assert.AreEqual(225, AreaLootArtLayout.BoxArt(AreaInventoryIcon.Drop, own, over: true));
        Assert.AreEqual(342, AreaLootArtLayout.BoxArt(AreaInventoryIcon.Use, null, over: true));
    }

    [TestMethod]
    public void TheHoldersPortraitIsAPcsOrAnNpcTheObserverLeads()
    {
        // ARC-UI-1908 (IW27, chooser 0x553D10): a PC always takes its portrait; an NPC only when its leader chain reaches the PC and the stored number is not 0.
        Assert.AreEqual(1050, AreaLootArtLayout.HolderPortrait(16, true, 1050), "a led NPC with a portrait");
        Assert.IsNull(AreaLootArtLayout.HolderPortrait(16, true, null), "a led NPC without one takes the flag and race art");
        Assert.IsNull(AreaLootArtLayout.HolderPortrait(16, false, 1050), "a free NPC takes the art");
        Assert.AreEqual(1001, AreaLootArtLayout.HolderPortrait(15, false, 1001), "a PC");
        Assert.IsNull(AreaLootArtLayout.HolderPortrait(2, true, 1050), "a container has none");
        foreach (var type in new[] { 15, 16 })
            foreach (var number in new long[] { 1050, 0, -3 })
            {
                var row = new AreaObjectRecord(new(new string('a', 64), 1, AreaSourceKind.Mobile, 1, 3, 300, new string('b', 64), 100), 0, type, 0, "p", "p", "r", "s", AreaScope.Core,
                    null, 10, 20, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [], [new(AreaLootArtLayout.PortraitSlot, AreaPresence.Value, AreaValueOrigin.Prototype, number, [], null)], true, true, true);
                Assert.AreEqual(AreaPortraits.Stored(row), AreaLootArtLayout.StoredPortrait(row), $"the follower frames and the item windows read the same stored portrait (type {type}, {number})");
            }
        Assert.AreEqual((141, 36, 32, 32), AreaServiceArtLayout.PortraitRect, "modes 5 and 6: 0x4CE680 forces 32 by 32 at the art's corner");
    }

    [TestMethod]
    public void TheHostGivesAFollowersPortraitToTheItemWindows()
    {
        using var session = ConversationSessionFixture.Create(1);
        var led = "oid:" + new string('1', 64);
        var free = "oid:" + new string('2', 64);
        var container = "oid:" + new string('3', 64);
        var chained = "oid:" + new string('4', 64);
        var noPortrait = "oid:" + new string('5', 64);
        var pc = "oid:" + new string('6', 64);
        AreaObjectRecord Row(string entity, int type, long portrait) =>
            new(new(new string(entity[^1], 64), 1, AreaSourceKind.Mobile, 1, 3, 300, new string('b', 64), 100), 0, type, 0, "p", "p", "r", "s", AreaScope.Core,
                null, 10, 20, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [], [new(AreaLootArtLayout.PortraitSlot, AreaPresence.Value, AreaValueOrigin.Prototype, portrait, [], null)], true, true, true);
        var map = new AreaInventoryMap(1, new([new SessionSeedHolder(led, SessionHolderKind.Npc, false, false, [], []), new SessionSeedHolder(free, SessionHolderKind.Npc, false, false, [], []),
                new SessionSeedHolder(container, SessionHolderKind.Container, false, false, [], []), new SessionSeedHolder(chained, SessionHolderKind.Npc, false, false, [], []),
                new SessionSeedHolder(noPortrait, SessionHolderKind.Npc, false, false, [], [])], []), new Dictionary<string, AreaObjectRecord>
            { [chained] = Row(chained, 16, 1053), [noPortrait] = Row(noPortrait, 16, 0), [led] = Row(led, 16, 1050), [free] = Row(free, 16, 1051), [container] = Row(container, 2, 1052) });
        var host = new AreaInventoryHost([map]);
        Assert.IsNull(host.HolderPortrait(session, 1, led), "not led yet: the art");
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, led).Disposition);
        Assert.AreEqual(1050, host.HolderPortrait(session, 1, led), "led by the PC: its stored portrait");
        Assert.IsNull(host.HolderPortrait(session, 1, free), "a free NPC");
        Assert.IsNull(host.HolderPortrait(session, 1, chained), "an NPC led by no one");
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinLeader(session.Version, chained, led).Disposition);
        Assert.AreEqual(1053, host.HolderPortrait(session, 1, chained), "led by a follower of the PC: the chain reaches the PC (0x45DDA0 climbs every leader)");
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, noPortrait).Disposition);
        Assert.IsNull(host.HolderPortrait(session, 1, noPortrait), "a led NPC that stores portrait 0 takes the art");
        Assert.IsNull(host.HolderPortrait(session, 1, container), "a container");
        Assert.IsNull(host.HolderPortrait(session, 1, "oid:" + new string('9', 64)), "no row");
    }

    [TestMethod]
    public void TheHoldersImageIsItsKindFlagsRaceOrContainer()
    {
        Assert.AreEqual(375, AreaLootArtLayout.HolderImage(16, 0, 0, 0), "a human");
        Assert.AreEqual(378, AreaLootArtLayout.HolderImage(16, 0, 1, 0), "a dwarf");
        Assert.AreEqual(634, AreaLootArtLayout.HolderImage(16, 0, 11, 0));
        Assert.IsNull(AreaLootArtLayout.HolderImage(16, 0, 12, 0));
        Assert.AreEqual(384, AreaLootArtLayout.HolderImage(16, 0x4 | 0x8000, 0, 0), "undead first");
        Assert.AreEqual(383, AreaLootArtLayout.HolderImage(16, 0x8000 | 0x8, 0, 0));
        Assert.AreEqual(385, AreaLootArtLayout.HolderImage(16, 0x8 | 0x20000000, 0, 0));
        Assert.AreEqual(434, AreaLootArtLayout.HolderImage(16, 0x20000000, 0, 0));
        Assert.AreEqual(832, AreaLootArtLayout.HolderImage(2, 0, -1, 3023), "a junk pile");
        Assert.AreEqual(833, AreaLootArtLayout.HolderImage(2, 0, -1, 3056));
        Assert.AreEqual(435, AreaLootArtLayout.HolderImage(2, 0, -1, 3024));
        Assert.IsNull(AreaLootArtLayout.HolderImage(3, 0, 0, 0));
    }

    [TestMethod]
    public void AnItemWithoutALocationGoesToTheFirstFreePlaceAndWornItemsAreLeftOut()
    {
        var grid = AreaLootArtLayout.Arrange([
            new AreaLootGridItem("made:1", -1, 1, 1, "Made", Kind), new AreaLootGridItem("seed:1", 0, 2, 2, "Big", Kind),
            new AreaLootGridItem("worn:1", 1004, 1, 1, "Sword", Kind), new AreaLootGridItem("off:1", -1, 1, 3, "Staff", Kind),
            new AreaLootGridItem("odd:1", 2003, 1, 1, "Odd", Kind)]);
        CollectionAssert.AreEqual(new[] { "made:1", "seed:1", "off:1" }, grid.Select(item => item.Entity).ToArray());
        Assert.AreEqual(2, grid[0].Location, "right of the 2 × 2 item placed at 0");
        Assert.AreEqual(3, grid[2].Location);
        Assert.AreEqual(0, grid[1].Location);
    }

    [TestMethod]
    public void TheStealWindowIsTheLootFrameWithoutTakeAll()
    {
        Assert.IsTrue(AreaLootArtLayout.TakeAllShown(AreaInventoryMode.Loot));
        Assert.IsFalse(AreaLootArtLayout.TakeAllShown(AreaInventoryMode.Steal), "the button is made in mode 2 alone (IW30)");
        Assert.IsFalse(AreaLootArtLayout.TakeAllShown(AreaInventoryMode.Own));
        Assert.AreEqual(AreaInventoryHole.Corner(AreaInventoryMode.Loot), AreaInventoryHole.Corner(AreaInventoryMode.Steal));
        Assert.AreEqual(AreaInventoryHole.Art(AreaInventoryMode.Loot), AreaInventoryHole.Art(AreaInventoryMode.Steal));
    }

    [TestMethod]
    public void AStealWindowDropAcrossTheGridsIsATheftOrAPlant()
    {
        var view = View(new AreaLootGridItem("loot:1", 11, 1, 2, "Sword", Kind));
        var partner = AreaLootArtLayout.Press(view, new AreaLootHit(null, null, 11, false))!;
        var own = AreaLootArtLayout.Press(view, new AreaLootHit(0, null, null, false))!;
        Assert.AreEqual(AreaInventoryDropKind.Take, AreaLootArtLayout.Release(partner, new AreaLootHit(5, null, null, false), AreaInventoryMode.Steal).Kind,
            "the victim's item on the hero's grid: a theft (0x575180)");
        Assert.AreEqual(new AreaInventoryDrop(AreaInventoryDropKind.Plant, own, GridSlot: 3),
            AreaLootArtLayout.Release(own, new AreaLootHit(null, null, 3, false), AreaInventoryMode.Steal), "the hero's item on the victim's grid: a plant (0x575100)");
        Assert.AreEqual(AreaInventoryDropKind.PutBack, AreaLootArtLayout.Release(partner, new AreaLootHit(null, null, 30, false), AreaInventoryMode.Steal).Kind,
            "NOT READY: a move within the victim's grid");
        Assert.AreEqual(AreaInventoryDropKind.PutBack, AreaLootArtLayout.Release(partner, new AreaLootHit(null, AreaInventoryIcon.Use, null, false), AreaInventoryMode.Steal).Kind);
        Assert.AreEqual(AreaInventoryDropKind.GridMove, AreaLootArtLayout.Release(own, new AreaLootHit(7, null, null, false), AreaInventoryMode.Steal).Kind);
        Assert.AreEqual(AreaInventoryDropKind.DropToGround, AreaLootArtLayout.Release(own, new AreaLootHit(null, AreaInventoryIcon.Drop, null, false), AreaInventoryMode.Steal).Kind,
            "the hero's own item on the drop box drops as in mode 0");
    }

    [TestMethod]
    public void ARightReleaseMovesTheItemToTheOtherSide()
    {
        var view = View(new AreaLootGridItem("loot:1", 11, 1, 2, "Sword", Kind));
        var lower = new AreaLootHit(null, null, 21, false);
        Assert.AreEqual(new AreaInventoryDrop(AreaInventoryDropKind.Take, new AreaInventoryHeld("loot:1", null, 10) { Partner = true }),
            AreaLootArtLayout.RightRelease(view, lower, AreaInventoryMode.Steal));
        Assert.AreEqual(AreaInventoryDropKind.Take, AreaLootArtLayout.RightRelease(view, lower, AreaInventoryMode.Loot)!.Kind);
        Assert.AreEqual(new AreaInventoryDrop(AreaInventoryDropKind.Plant, new AreaInventoryHeld("own:1", null, 0)),
            AreaLootArtLayout.RightRelease(view, new AreaLootHit(0, null, null, false), AreaInventoryMode.Steal));
        Assert.AreEqual(new AreaInventoryDrop(AreaInventoryDropKind.Give, new AreaInventoryHeld("own:1", null, 0)), AreaLootArtLayout.RightRelease(view, new AreaLootHit(0, null, null, false), AreaInventoryMode.Loot), "ARC-UI-1925: the move into the holder");
        Assert.IsNull(AreaLootArtLayout.RightRelease(view, new AreaLootHit(null, null, 12, false), AreaInventoryMode.Steal), "no item");
        Assert.IsNull(AreaLootArtLayout.RightRelease(view, new AreaLootHit(null, AreaInventoryIcon.Drop, null, false), AreaInventoryMode.Steal));
        Assert.IsNull(AreaLootArtLayout.RightRelease(view, lower, AreaInventoryMode.Own), "the own window's right release is the use (IW5)");
    }
    [TestMethod]
    public void TheRatingBoxesLieUnderTheDollInsideTheFrameAndTheTooHeavyFillIsDarkRed()
    {
        // ARC-UI-1121 (IW29, IW41, IW43): the two numbers sit under the doll's lowest slot (the boots end at y 372 on the doll art; the boxes start at 354, inside the art's frame).
        foreach (var box in new[] { AreaLootArtLayout.DamageRatingBox, AreaLootArtLayout.ArmourRatingBox })
        {
            Assert.IsTrue(box.X >= 0 && box.X + box.Width <= 358 && box.Y >= AreaLootArtLayout.DollView.Y && box.Y + box.Height <= 400, $"{box} inside the 358 × 400 frame");
            Assert.AreEqual((22, 16), (box.Width, box.Height));
        }
        Assert.IsTrue(AreaLootArtLayout.DamageRatingBox.X + AreaLootArtLayout.DamageRatingBox.Width < AreaLootArtLayout.ArmourRatingBox.X, "the damage rating is left of the armour rating");
        Assert.AreEqual((0x40, 0, 0), AreaLootArtLayout.TooHeavyFill);
    }

    // ARC-UI-2444 (ledger PO10, 0x4CEB80): races 0 human, 2 elf; genders 0 female, 1 male. The first three letters of a portrait's text are its compatibility code.
    private static PortraitCatalogue Catalogue(string text)
    {
        var parsed = MesFile.Parse(System.Text.Encoding.Latin1.GetBytes(text));
        Assert.AreEqual(MesParseStatus.Parsed, parsed.Status);
        return PortraitCatalogue.Create(parsed.File!);
    }

    private static AreaObjectRecord Critter(int type, long portrait, char key = 'a', int race = 0, int gender = 1, bool stats = true)
    {
        var fields = new List<AreaFieldValue> { new(AreaLootArtLayout.PortraitSlot, AreaPresence.Value, AreaValueOrigin.Prototype, portrait, [], null) };
        if (stats) fields.Add(new(38, AreaPresence.Array, AreaValueOrigin.Prototype, null, [new(26, [gender]), new(27, [race])], null));
        return new(new(new string(key, 64), 1, AreaSourceKind.Mobile, 1, 3, 300, new string('b', 64), 100), 0, type, 0, "p", "p", "r", "s", AreaScope.Core,
            null, 10, 20, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [], fields, true, true, true);
    }

    [TestMethod]
    public void AnNpcShowingThePlayersPortraitShowsAnother()
    {
        var catalogue = Catalogue("{1000}{HUM1}{1001}{HUM2}{1002}{ELF1}{1003}{HUM3}{1004}{NPC1}");
        Assert.AreEqual(1001, AreaLootArtLayout.ShownPortrait(Critter(16, 1000), catalogue, 1000), "the next portrait the NPC's race and gender may take");
        Assert.AreEqual(1003, AreaLootArtLayout.ShownPortrait(Critter(16, 1001), catalogue, 1001), "the elf portrait between is skipped");
        Assert.AreEqual(1004, AreaLootArtLayout.ShownPortrait(Critter(16, 1003), catalogue, 1003), "the NPC code is allowed for an NPC");
        Assert.AreEqual(1003, AreaLootArtLayout.ShownPortrait(Critter(16, 1004), catalogue, 1004), "none after the last: the previous one");
    }

    [TestMethod]
    public void TheClashRuleLeavesEveryOtherPortraitAlone()
    {
        var catalogue = Catalogue("{1000}{HUM1}{1001}{HUM2}");
        Assert.AreEqual(1001, AreaLootArtLayout.ShownPortrait(Critter(16, 1001), catalogue, 1000), "a portrait that differs from the player's");
        Assert.AreEqual(1000, AreaLootArtLayout.ShownPortrait(Critter(15, 1000), catalogue, 1000), "a PC shows its raw portrait, one level deep");
        Assert.AreEqual(1000, AreaLootArtLayout.ShownPortrait(Critter(16, 1000), catalogue, 0), "the player's portrait 0 is none");
        Assert.AreEqual(1000, AreaLootArtLayout.ShownPortrait(Critter(16, 1000), catalogue, null), "no player portrait");
        Assert.AreEqual(1000, AreaLootArtLayout.ShownPortrait(Critter(16, 1000), null, 1000), "no catalogue (no game folder): nothing can be drawn, the stored number");
        Assert.AreEqual(1000, AreaLootArtLayout.ShownPortrait(Critter(16, 1000, race: 11), catalogue, 1000), "a race beyond the code table (the original reads past it)");
        Assert.AreEqual(1000, AreaLootArtLayout.ShownPortrait(Critter(16, 1000, stats: false), catalogue, 1000), "no stats field to decide the race");
        Assert.AreEqual(1000, AreaLootArtLayout.ShownPortrait(Critter(16, 1000, gender: 2), catalogue, 1000), "a gender beyond the code table");
        Assert.AreEqual(1001, AreaLootArtLayout.ShownPortrait(Critter(16, 1000, race: 0, gender: 1), catalogue, 1000), "stats present");
        Assert.IsNull(AreaLootArtLayout.ShownPortrait(Critter(16, 0), catalogue, 0), "a critter that stores none");
        Assert.IsNull(AreaLootArtLayout.ShownPortrait(Critter(2, 1000), catalogue, 1000), "not a critter");
    }

    [TestMethod]
    public void AnNpcWithNoOtherPortraitShowsNone()
    {
        // 0x4CEB80: next ?? previous ?? 0; the draw then takes the flag and race art.
        Assert.IsNull(AreaLootArtLayout.ShownPortrait(Critter(16, 1000), Catalogue("{1000}{HUM1}{1001}{ELF1}"), 1000));
        Assert.IsNull(AreaLootArtLayout.ShownPortrait(Critter(16, 1000, race: 2, gender: 0), Catalogue("{1000}{ELF1}"), 1000), "a lone portrait of its own code");
    }

    [TestMethod]
    public void TheHostShowsTheClashFreePortraitInTheItemWindows()
    {
        using var session = ConversationSessionFixture.CreateWithHero(portrait: 1050);
        Assert.AreEqual(1050, session.QueryHero()!.Portrait);
        var led = "oid:" + new string('1', 64);
        var map = new AreaInventoryMap(1, new([new SessionSeedHolder(led, SessionHolderKind.Npc, false, false, [], [])], []),
            new Dictionary<string, AreaObjectRecord> { [led] = Critter(16, 1050, '1') });
        var host = new AreaInventoryHost([map]);
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, led).Disposition);
        Assert.AreEqual(1050, host.HolderPortrait(session, 1, led), "no catalogue source: the stored portrait");
        host.PortraitCatalogueSource = () => Catalogue("{1050}{HUM1}{1051}{HUM2}");
        Assert.AreEqual(1051, host.HolderPortrait(session, 1, led), "a follower that stores the PC's own portrait shows the next one");
        host.PortraitCatalogueSource = () => Catalogue("{1050}{HUM1}");
        Assert.IsNull(host.HolderPortrait(session, 1, led), "none to take: the art decides");
    }

    [TestMethod]
    public void AWornPictureOnTheOtherPartysDollIsTwoThirdsOfItsSizeAroundTheOriginalsCentre()
    {
        static (float X, float Y, float Width, float Height) Place(EquipmentSlot slot, int width, int height) => AreaLootArtLayout.WornPlace(AreaLootArtLayout.BodySlotRects[slot], width, height);
        static void Near(double expected, double actual) => Assert.AreEqual(expected, actual, .001);

        // 24 x 90 is 16 x 60 whole pixels: x 73 + (63 - 16) / 2 = 96, y 223 + (85 - 60) / 2 = 235.
        var small = Place(EquipmentSlot.Weapon, 24, 90);
        Near(96, small.X); Near(235, small.Y); Near(16, small.Width); Near(60, small.Height);
        // 128 x 160 is 85 x 106 there: one more than the slot is wide, half of -1 is 0, so the centre is 136 + 42.5, 224 + 53.
        var full = Place(EquipmentSlot.Armor, 128, 160);
        Near(178.5, full.X + full.Width / 2); Near(277, full.Y + full.Height / 2); Near(256 / 3d, full.Width); Near(320 / 3d, full.Height);
        // The grid's own rule leaves this place as it is.
        var kept = AreaInventoryArtLayout.Place(full, 128, 160);
        Near(full.X, kept.X); Near(full.Y, kept.Y); Near(full.Width, kept.Width); Near(full.Height, kept.Height);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => AreaLootArtLayout.WornPlace((0, 0, 10, 10), 0, 5));
    }
}
