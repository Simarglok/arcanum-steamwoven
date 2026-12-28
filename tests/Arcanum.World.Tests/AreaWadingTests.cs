using Arcanum.Data.Area;
using Arcanum.Data.Audio;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>Who wades after a change of place (0x444270 with 0x4D71A0), written into the session's object flags, and how a body is drawn that began or stopped (<see cref="AreaBodyStyleRules.Sink"/>). Invented places.</summary>
[TestClass]
public sealed class AreaWadingTests
{
    private const int Map = 1;
    private static readonly string Npc = "oid:" + new string('b', 64);
    private static readonly CellCoord Dry = new(10, 10), Wet = new(11, 10), Wet2 = new(12, 10), Unloaded = new(500, 500);

    private static bool? Sinkable(CellCoord cell) => cell == Unloaded ? null : cell == Wet || cell == Wet2;
    private static bool Wades(GameSessionOwner session, string entity, uint stored = 0) => AreaOverlayPartRules.Wades(AreaObjectFlags.Of(session, entity, stored));

    [TestMethod]
    public void The_hero_and_an_NPC_wade_from_the_step_into_the_water_to_the_step_out_of_it()
    {
        using var session = ConversationSessionFixture.Create();
        var wading = new AreaWading();
        bool Go(string who, CellCoord cell, CellCoord? placed = null) => wading.Follow(session, Map, [new(who, cell, placed)], _ => 0, Sinkable);
        foreach (var (who, placed) in new[] { (SessionSpellCaster.Hero, (CellCoord?)null), (Npc, Dry) })
        {
            Assert.IsFalse(Go(who, Dry, placed), $"{who} stands dry");
            Assert.IsTrue(Go(who, Wet, placed)); Assert.IsTrue(Wades(session, who), who);
            var before = session.Version.Revision;
            Assert.IsFalse(Go(who, Wet, placed)); Assert.IsFalse(Go(who, Wet2, placed), "from water to water");
            Assert.AreEqual(before, session.Version.Revision, "a look that changes nothing writes nothing");
            Assert.IsTrue(Go(who, Dry, placed)); Assert.IsFalse(Wades(session, who), who);
            Assert.IsTrue(session.QueryObjectFlags(who).IsEmpty, "dry as the data has it: no change is kept");
        }
    }

    [TestMethod]
    public void An_object_placed_here_is_asked_at_once_and_one_on_its_map_datas_tile_keeps_the_stored_flag_until_it_moves()
    {
        using var session = ConversationSessionFixture.Create();
        Assert.IsTrue(new AreaWading().Follow(session, Map, [new(SessionSpellCaster.Hero, Wet, null)], _ => 0, Sinkable), "the hero arrives in the water");
        var wading = new AreaWading();
        Assert.IsFalse(wading.Follow(session, Map, [new(Npc, Wet, Wet)], _ => 0, Sinkable), "no load of a map asks the tile");
        Assert.IsTrue(wading.Follow(session, Map, [new(Npc, Wet2, Wet)], _ => 0, Sinkable), "its first step does");
        Assert.IsTrue(new AreaWading().Follow(session, Map, [new(Npc, Dry, Wet)], _ => 0, Sinkable), "one that stands elsewhere when the map opens is asked");
        Assert.IsFalse(Wades(session, Npc));
    }

    [TestMethod]
    public void One_that_moved_and_is_put_back_on_its_map_datas_tile_is_asked_there_again()
    {
        foreach (var (home, away, stored) in new[] { (Dry, Wet, 0u), (Wet, Dry, AreaOverlayPartRules.Wading) })
            foreach (var mover in new[] { true, false })
            {
                using var session = ConversationSessionFixture.Create();
                var wading = new AreaWading(); var wet = home == Wet;
                bool Look(int map, WadingObject? it, CellCoord? stands) => wading.Follow(session, map, it is { } one ? [one] : [], _ => stored, Sinkable, _ => stands);
                WadingObject? Home() => mover ? new(Npc, home, home) : null;
                Assert.IsTrue(Look(Map + 1, new(Npc, away, null), null)); Assert.AreEqual(!wet, Wades(session, Npc, stored));
                Assert.IsFalse(Look(Map, null, null), "it is not here");
                Assert.IsTrue(Look(Map, Home(), home), $"sent home from another map, {home} mover={mover}"); Assert.AreEqual(wet, Wades(session, Npc, stored));
                Assert.IsTrue(session.QueryObjectFlags(Npc).IsEmpty, "as the data has it: no change is kept");
                Assert.IsTrue(Look(Map, new(Npc, away, home), home)); Assert.IsTrue(Look(Map, Home(), home), "put back on the shown map");
                Assert.AreEqual(wet, Wades(session, Npc, stored)); Assert.IsFalse(Look(Map, Home(), home));
            }
    }

    [TestMethod]
    public void A_stored_flag_is_lifted_on_dry_ground_and_the_flag_that_keeps_wading_holds_it()
    {
        using var session = ConversationSessionFixture.Create();
        const uint Stored = AreaOverlayPartRules.Wading;
        Assert.IsTrue(new AreaWading().Follow(session, Map, [new(Npc, Dry, Wet)], _ => Stored, Sinkable));
        Assert.IsFalse(Wades(session, Npc, Stored));
        Assert.IsNull(AreaWading.Next(Stored | AreaWading.KeepsWading, false), "left as it is: wading on dry ground");
        Assert.IsNull(AreaWading.Next(AreaWading.KeepsWading, true), "and dry in the water");
        Assert.AreEqual(true, AreaWading.Next(AreaOverlayPartRules.WalksOnWater, true), "walking on water hides the wading, the flag is written all the same");
        Assert.IsNull(AreaWading.Next(Stored, true)); Assert.IsNull(AreaWading.Next(0, false)); Assert.AreEqual(false, AreaWading.Next(Stored, false));
    }

    [TestMethod]
    public void A_tile_that_is_not_loaded_is_asked_again_and_another_map_begins_anew()
    {
        using var session = ConversationSessionFixture.Create();
        var wading = new AreaWading(); var loaded = false;
        bool Look(int map = Map) => wading.Follow(session, map, [new(SessionSpellCaster.Hero, Wet, null)], _ => 0, cell => loaded ? Sinkable(cell) : null);
        Assert.IsFalse(Look()); loaded = true;
        Assert.IsTrue(Look());
        session.WriteObjectFlag(session.Version, SessionSpellCaster.Hero, SessionObjectFlagField.Object, (int)AreaOverlayPartRules.Wading, false);
        Assert.IsFalse(Look(), "nobody moved"); Assert.IsTrue(Look(Map + 1), "the same tile on another map is a change of place");
    }

    [TestMethod]
    public void The_hosts_name_the_hero_the_moved_NPCs_and_the_created_critters()
    {
        using var session = ConversationSessionFixture.Create();
        var made = session.CreateObject(session.Version, SessionCreatedKind.Critter, 27408, new(Map), Wet).Object!;
        var movers = new AreaAiMovers();
        movers.Step(Npc, new AreaObjectKey(new string('a', 64), Map, AreaSourceKind.Mobile, 1, 1, 100, new string('b', 64), 100), Dry, Wet, 0, 400);
        CollectionAssert.AreEquivalent(new WadingObject[] { new(SessionSpellCaster.Hero, Dry, null), new(made.Entity, Wet, null), new(Npc, Dry, Dry) },
            AreaWading.Of(session, Map, Dry, null, movers, 100).ToArray(), "a walker stands on its old tile in the first half of a step");
        CollectionAssert.Contains(AreaWading.Of(session, Map, Dry, null, movers, 300).ToArray(), new WadingObject(Npc, Wet, Dry), "and on the new one in the second");
        CollectionAssert.AreEqual(new WadingObject[] { new(SessionSpellCaster.Hero, Dry, null) }, AreaWading.Of(session, Map, Dry, null, null, 0).ToArray(), "without the AI host only the hero is known");
    }

    [TestMethod]
    public void The_sinkable_tile_is_the_letter_s_of_its_name()
    {
        using var fixture = new AreaOwnerFixture();
        var snapshot = fixture.Owner.LoadStrict();
        var tile = snapshot.Terrain[0]; var at = new CellCoord((int)tile.WorldX, (int)tile.WorldY);
        TileSoundTable Names(string letter) => TileSoundTable.Parse(Enumerable.Range(0, 5).SelectMany(c => Enumerable.Range(0, c == 4 ? 1 : 64).Select(p => (Key: c * 100 + p, Name: $"tile/{letter}")))
            .ToDictionary(t => t.Key, t => t.Name)).Table!;
        Assert.AreEqual(true, AreaHeroGround.Sinkable(snapshot, at, Names("s")));
        Assert.AreEqual(false, AreaHeroGround.Sinkable(snapshot, at, Names("n")));
        Assert.IsNull(AreaHeroGround.Sinkable(snapshot, new(-5, -5), Names("s")), "no tile there: not known");
    }

    private static AreaDrawCommand Body(int phase = 4) => new(default, default!, null, new(0, 0, 40, 100), new(200, 300, 40, 100), false, false, phase, 0, 0, 0, 0, 255, false) { Hot = (20, 90) };

    [TestMethod]
    public void A_wading_body_stands_fifteen_pixels_lower_and_its_fifteen_lowest_drawn_rows_are_see_through_at_half_size_too()
    {
        var full = Body();
        var wades = AreaBodyStyleRules.Of((int)AreaOverlayPartRules.Wading, 0, false);
        var sunk = AreaBodyStyleRules.Apply(full, wades);
        Assert.AreEqual((new Arcanum.Data.Terrain.TerrainRect(200, 315, 40, 100), 15), (sunk.Destination, sunk.WadeRows));
        Assert.AreEqual(sunk, AreaBodyStyleRules.Apply(sunk, wades), "one the map data already put into the water is not lowered twice");
        var half = AreaBodyStyleRules.Apply(full, wades with { Shrunk = true });
        Assert.AreEqual((new Arcanum.Data.Terrain.TerrainRect(210, 345 + 15, 20, 50), 15), (half.Destination, half.WadeRows), "the drop and the rows are not halved");
        Assert.AreEqual(half, AreaBodyStyleRules.Apply(sunk, new(true, true, 255)), "nor for a body the data put into the water");
        Assert.AreEqual(half, AreaBodyStyleRules.Picked(full, wades with { Shrunk = true }), "it is picked where it is drawn (0x43D9F0)");
        Assert.AreEqual(100, AreaBodyStyleRules.Apply(Body(3), wades).WadeRows, "a flat body has its whole height in the water");
        var elemental = AreaBodyStyleRules.Apply(sunk, new(true, false, 255, Additive: true));
        Assert.AreEqual((315, 0, true), (elemental.Destination.Y, elemental.WadeRows, elemental.Additive), "an additive body is lowered and keeps its blend");
    }

    [TestMethod]
    public void A_body_leaves_the_water_when_its_flag_goes_or_when_it_walks_on_water()
    {
        var sunk = AreaBodyStyleRules.Sink(Body(), true); var data = AreaBodyStyleRules.Of((int)AreaOverlayPartRules.Wading, 0, true);
        foreach (var now in new[] { 0u, AreaOverlayPartRules.Wading | AreaOverlayPartRules.WalksOnWater })
            Assert.AreEqual(Body(), AreaBodyStyleRules.Apply(sunk, AreaBodyStyleRules.Delta(data, AreaBodyStyleRules.Of((int)now, 0, true))), $"{now:X}");
        Assert.AreEqual(AreaBodyStyle.Plain, AreaBodyStyleRules.Delta(AreaBodyStyle.Plain, AreaBodyStyleRules.Of((int)AreaOverlayPartRules.WalksOnWater, 0, true)));
    }

    /// <summary>What came to lie on a tile (a dropped, thrown or pushed item, a junk pile) wades by that tile, whatever its data stored; the flag that keeps the wading and an unknown tile leave the stored one.</summary>
    [TestMethod]
    [DataRow(0u, true, true), DataRow(0u, false, false), DataRow(AreaOverlayPartRules.Wading, false, false), DataRow(AreaOverlayPartRules.Wading, true, true)]
    [DataRow(AreaOverlayPartRules.Wading, null, true), DataRow(0u, null, false)]
    [DataRow(AreaWading.KeepsWading, true, false), DataRow(AreaWading.KeepsWading | AreaOverlayPartRules.Wading, false, true), DataRow(AreaOverlayPartRules.WalksOnWater, true, false)]
    public void What_lies_on_a_tile_is_drawn_in_the_water_by_that_tile(uint data, bool? sinkable, bool sunk)
    {
        foreach (var drawn in new[] { Body(3), AreaBodyStyleRules.Sink(Body(3), true) })
        {
            var lies = AreaWading.Lying(drawn, data, sinkable);
            Assert.AreEqual((sunk, sunk ? 315 : 300, sunk ? 100 : 0), (lies.Sunk, lies.Destination.Y, lies.WadeRows));
        }
        Assert.AreEqual(sunk ? 15 : 0, AreaWading.Lying(Body(), data, sinkable).WadeRows, "an upright body has its lowest rows in the water");
    }

    /// <summary>An effect on what lies on a tile is in the water exactly when the drawn body is, whatever the stored flags say; without a drawn body they hold.</summary>
    [TestMethod]
    [DataRow(0u), DataRow(AreaOverlayPartRules.Wading), DataRow(AreaOverlayPartRules.WalksOnWater), DataRow(AreaOverlayPartRules.Wading | AreaOverlayPartRules.WalksOnWater)]
    public void An_effect_is_in_the_water_with_the_drawn_body(uint stored)
    {
        const uint Shrunk = 0x80; const int TileAnchor = 300;
        foreach (var sunk in new[] { true, false })
        {
            var flags = AreaWading.OfDrawn(stored | Shrunk, AreaBodyStyleRules.Sink(Body(3), sunk));
            Assert.AreEqual((sunk, Shrunk), (AreaOverlayPartRules.Wades(flags), flags & Shrunk));
            Assert.AreEqual(sunk ? TileAnchor + 15 : TileAnchor, AreaOverlayPartRules.PlacePart(Body(3), 100, 100, flags & ~Shrunk, false, false).Destination.Y);
        }
        Assert.AreEqual(stored | Shrunk, AreaWading.OfDrawn(stored | Shrunk, null));
    }
}
