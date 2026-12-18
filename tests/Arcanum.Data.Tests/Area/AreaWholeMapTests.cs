using Arcanum.Data.Area;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Data.Tests.Area.AreaIdentityTests;

namespace Arcanum.Data.Tests.Area;

/// <summary>ARC-DATA-019 whole-map plans on synthetic fixtures: every sector file is core,
/// no context ring, roofs do not block, and ART is read with the original's leniency. ARC-DATA-036: the same
/// rules hold for every plan; a townmap-component plan gives the same results.</summary>
[TestClass]
public sealed class AreaWholeMapTests
{
    private const long Start = 67108865, Diagonal = 134217730, Far = 335544325;

    [TestMethod]
    public void All_sectors_selection_takes_every_sector_file_and_no_ring()
    {
        using var f = new Fixture([(Start, []), (Diagonal, []), (Far, [])], resourceEntries: Resources(), selection: AreaSectorSelection.AllSectors);
        var s = f.Owner.LoadStrict();
        Assert.AreEqual(3, s.Reconciliation.CoreSectors);
        Assert.AreEqual(0, s.Reconciliation.ContextPresent);
        Assert.AreEqual(0, s.Reconciliation.ContextMissing);
        Assert.IsTrue(s.Sectors.All(row => row.Scope == AreaScope.Core && row.Present));
        Assert.AreEqual("arc-data-019-whole-map-original-rules-v1", s.Profile);
    }

    [TestMethod]
    public void A_roof_list_stays_in_the_sector_record_on_every_plan()
    {
        var module = Dat(("maps/test/67108865.sec", RoofedSector()));
        using (var townmap = new Fixture([(Start, [])], moduleBytes: module))
            Assert.AreEqual(0, townmap.Owner.LoadStrict().Sectors.Single(s => s.Scope == AreaScope.Core).RoofDiscriminator);
        using var whole = new Fixture([(Start, [])], moduleBytes: module, resourceEntries: Resources(), selection: AreaSectorSelection.AllSectors);
        var snapshot = whole.Owner.LoadStrict();
        Assert.AreEqual(0, snapshot.Sectors.Single().RoofDiscriminator);
    }

    [TestMethod]
    public void A_whole_map_reads_its_roof_blocks_with_their_pieces_state_and_frames()
    {
        // Slot 0: roof 0, piece 0. Slot 17 (block x 4..7, y 4..7): roof 1, frame 0 mirrored (piece 9), filled and faded.
        var words = Enumerable.Repeat(uint.MaxValue, 256).ToArray();
        words[0] = 10u << 28; words[17] = (10u << 28) | (1u << 19) | 0x2000 | 0x1000 | 1;
        var snapshot = Complete(Roofed(words));
        Assert.AreEqual(2, snapshot.Roofs.Count);
        var first = snapshot.Roofs.Single(r => r.Slot == 0);
        Assert.AreEqual((64L, 64L, 0, false, false), (first.BlockX, first.BlockY, first.Piece, first.Fill, first.Fade));
        var second = snapshot.Roofs.Single(r => r.Slot == 17);
        Assert.AreEqual((68L, 68L, 9, true, true), (second.BlockX, second.BlockY, second.Piece, second.Fill, second.Fade));
        var visual = snapshot.Visuals.Single(v => v.Key == second.Visual);
        Assert.AreEqual((AreaLayerKind.Roof, 4096 + 17, true, 0, words[17] & ~0x3000U), (visual.Key.Layer, visual.Key.SourceIndex, visual.Mirrored, visual.Frame, visual.LookupArt));
        Assert.AreEqual(new AreaRoofShades(255, 200, 80), snapshot.RoofShades);
        // A townmap-component plan that binds the roof tables reads the same roofs.
        using var townmap = Roofed(words, AreaSectorSelection.TownmapComponent);
        Assert.AreEqual(2, Complete(townmap).Roofs.Count);
    }

    [TestMethod]
    public void A_roof_word_outside_the_admitted_shape_is_refused_for_its_slot()
    {
        foreach (var bad in new[] { 9u << 28, (10u << 28) | (9u << 14), (10u << 28) | (4u << 14) | 1, (10u << 28) | 0x40, (10u << 28) | (7u << 19) })
        {
            var words = Enumerable.Repeat(uint.MaxValue, 256).ToArray(); words[5] = bad;
            var report = Roofed(words).Owner.Inspect();
            Assert.IsTrue(report.Issues.Any(i => i.SourceIndex == 4096 + 5), bad.ToString("x"));
        }
    }

    private static Fixture Roofed(uint[] words, AreaSectorSelection selection = AreaSectorSelection.AllSectors)
    {
        var resources = new (string, byte[])[] { ("tile.mes", Tile), ("facade.mes", Facade), ("scenery.mes", Scenery),
            ("roofname.mes", "{0}{r0}{1}{r1}"u8.ToArray()), ("roofshade.mes", "{0}{255}{1}{ 200x}{2}{80}"u8.ToArray()),
            ("art/tile/stonebse0a.art", Art()), ("art/roof/r0.art", Art()), ("art/roof/r1.art", Art()) };
        return new Fixture([(Start, [])], moduleBytes: Dat(("maps/test/67108865.sec", RoofedSector(words))), resourceEntries: resources,
            mappingRoles: [AreaMappingRole.Tile, AreaMappingRole.Facade, AreaMappingRole.Scenery, AreaMappingRole.Roof, AreaMappingRole.RoofShade], selection: selection);
    }

    [TestMethod]
    public void Art_with_a_tail_is_read_from_its_own_extent_on_every_plan()
    {
        // ARC-DATA-036: bytes after the last frame are no part of the ART; the frame is read from the ART's own extent.
        var tailed = Resources(Art(), [.. Art(), 0]);
        var record = Record(Id(2, 11));
        foreach (var selection in new[] { AreaSectorSelection.AllSectors, AreaSectorSelection.TownmapComponent })
        {
            using var f = new Fixture([(Start, [record])], resourceEntries: tailed, selection: selection);
            var snapshot = f.Owner.LoadStrict();
            Assert.IsTrue(snapshot.Objects.Single().SchemaReady);
            var visual = snapshot.Visuals.Single(v => v.Key.Object is not null);
            Assert.AreEqual(("original-art-extent-v1", Art().Length, Art().Length + 1), (visual.Policy, visual.ViewLength, (int)visual.Entry.DecodedBytes), selection.ToString());
        }
    }

    [TestMethod]
    public void Original_tile_names_take_three_characters_when_no_slash_ends_the_name()
    {
        var entries = new SortedDictionary<int, string> { [0] = "Dn1 3", [100] = "grs/b", [200] = "abc", [300] = "xyz", [400] = "end" };
        Assert.AreEqual("Dn1", Arcanum.Data.Terrain.TerrainLoader.TileNames.Parse(entries, originalNames: true).Name(0, true, true));
        Assert.AreEqual("grs", Arcanum.Data.Terrain.TerrainLoader.TileNames.Parse(entries, originalNames: true).Name(0, false, true));
        Assert.AreEqual("Dn1 3", Arcanum.Data.Terrain.TerrainLoader.TileNames.Parse(entries).Name(0, true, true));
        entries[0] = "ab";
        Assert.ThrowsExactly<Arcanum.Data.Terrain.TerrainFormatException>(() => Arcanum.Data.Terrain.TerrainLoader.TileNames.Parse(entries, originalNames: true));
    }

    [TestMethod]
    public void A_whole_map_draws_doors_and_windows_from_the_portal_names()
    {
        const uint door = (3u << 28) | (55u << 19) | (3u << 11) | (1u << 10) | 1u; // door 55, rotation 3, mirrored
        foreach (var (aid, file) in new[] { (door, "art/portal/door1.art"), (door | 0x200, "art/portal/dooD1.art"), ((3u << 28) | (54u << 19), "art/portal/wind1.art") })
        {
            var resources = new (string, byte[])[] { ("tile.mes", Tile), ("facade.mes", Facade), ("scenery.mes", Scenery),
                ("portal.mes", "2028 door light wood\r\n{55}{door1.art 2028}\r\n{1055}{wind1.art 2036}\r\n"u8.ToArray()),
                ("art/tile/stonebse0a.art", Art()), (file, Art()) };
            using var f = new Fixture([(Start, [TypedRecord(1)])], extraPrototype: PortalPrototype(aid), resourceEntries: resources,
                mappingRoles: [AreaMappingRole.Tile, AreaMappingRole.Facade, AreaMappingRole.Scenery, AreaMappingRole.Portal], selection: AreaSectorSelection.AllSectors);
            var snapshot = Complete(f);
            var portal = snapshot.Objects.Single(o => o.Type == 1);
            var visual = snapshot.Visuals.Single(v => v.Key.Object == portal.Key);
            Assert.AreEqual(0, visual.PhysicalGroup);
            Assert.AreEqual((aid & 1) != 0, visual.Mirrored);
        }
        // A townmap-component plan that binds the portal names draws it too; a plan without them admits no portal.
        var plain = new (string, byte[])[] { ("tile.mes", Tile), ("facade.mes", Facade), ("scenery.mes", Scenery),
            ("portal.mes", "{55}{door1.art 2028}"u8.ToArray()), ("art/tile/stonebse0a.art", Art()), ("art/portal/door1.art", Art()) };
        using (var townmap = new Fixture([(Start, [TypedRecord(1)])], extraPrototype: PortalPrototype(door), resourceEntries: plain,
            mappingRoles: [AreaMappingRole.Tile, AreaMappingRole.Facade, AreaMappingRole.Scenery, AreaMappingRole.Portal]))
            Assert.AreEqual(1, Complete(townmap).Visuals.Count(v => v.RawArt >> 28 == 3));
        using var unnamed = new Fixture([(Start, [TypedRecord(1)])], extraPrototype: PortalPrototype(door), resourceEntries: plain[..3].Concat(plain[4..]).ToArray(),
            mappingRoles: [AreaMappingRole.Tile, AreaMappingRole.Facade, AreaMappingRole.Scenery]);
        Assert.IsTrue(unnamed.Owner.Inspect().Issues.Any(i => i.Code == AreaErrorCode.UnsupportedVersionOrSchema));
    }

    [TestMethod]
    public void A_portal_with_an_unadmitted_flag_bit_is_refused()
    {
        var resources = new (string, byte[])[] { ("tile.mes", Tile), ("facade.mes", Facade), ("scenery.mes", Scenery),
            ("portal.mes", "{55}{door1.art 2028}"u8.ToArray()), ("art/tile/stonebse0a.art", Art()), ("art/portal/door1.art", Art()) };
        foreach (var bit in new uint[] { 0x2, 0x40, 0x100 })
        {
            using var f = new Fixture([(Start, [TypedRecord(1)])], extraPrototype: PortalPrototype((3u << 28) | (55u << 19) | (1u << 10) | bit), resourceEntries: resources,
                mappingRoles: [AreaMappingRole.Tile, AreaMappingRole.Facade, AreaMappingRole.Scenery, AreaMappingRole.Portal], selection: AreaSectorSelection.AllSectors);
            Assert.IsTrue(f.Owner.Inspect().Issues.Any(i => i.Code == AreaErrorCode.UnsupportedArtClassOrState), bit.ToString("x"));
        }
    }

    [TestMethod]
    public void A_whole_map_draws_a_scroll_like_any_ground_item()
    {
        var resources = new (string, byte[])[] { ("tile.mes", Tile), ("facade.mes", Facade), ("scenery.mes", Scenery),
            ("item_ground.mes", "{0}{scroll.art}"u8.ToArray()), ("art/tile/stonebse0a.art", Art()), ("art/item/scroll.art", Art()) };
        using var f = new Fixture([(Start, [TypedRecord(10, maskWords: 4)])], extraPrototype: ScrollPrototype(), resourceEntries: resources,
            mappingRoles: [AreaMappingRole.Tile, AreaMappingRole.Facade, AreaMappingRole.Scenery, AreaMappingRole.ItemGround], selection: AreaSectorSelection.AllSectors);
        var snapshot = Complete(f);
        var scroll = snapshot.Objects.Single(o => o.Type == 10);
        Assert.IsTrue(snapshot.Visuals.Any(v => v.Key.Object == scroll.Key));
    }

    [TestMethod]
    public void A_dont_draw_overlay_is_still_refused_but_destroyed_objects_are_not_checked()
    {
        // Don't-draw (0x100) plus an active overlay flag (0x8000): the original still draws the overlay.
        using (var f = new Fixture([(Start, [TypedRecord(17)])], extraPrototype: HiddenTrapPrototype(0x100 | 0x8000), resourceEntries: Resources(),
            selection: AreaSectorSelection.AllSectors))
            Assert.IsTrue(f.Owner.Inspect().Issues.Any(i => i.Code == AreaErrorCode.UnsupportedArtClassOrState));
        using var destroyed = new Fixture([(Start, [TypedRecord(17)])], extraPrototype: HiddenTrapPrototype(0x1 | 0x8000), resourceEntries: Resources(),
            selection: AreaSectorSelection.AllSectors);
        Assert.IsTrue(destroyed.Owner.Inspect().IsComplete);
    }

    [TestMethod]
    public void A_dont_draw_trap_keeps_its_body_for_the_consumers_to_hide_until_it_is_spotted()
    {
        // ARC-RENDER-4881: every installed trap is stored don't-draw (0x100), which the spot mark clears; the area data keeps its body, a destroyed or off trap has none.
        using var f = new Fixture([(Start, [TypedRecord(17)])], extraPrototype: HiddenTrapPrototype(), resourceEntries: Resources(),
            mappingRoles: [AreaMappingRole.Tile, AreaMappingRole.Facade, AreaMappingRole.Scenery], selection: AreaSectorSelection.AllSectors);
        var snapshot = Complete(f);
        var trap = snapshot.Objects.Single(o => o.Type == 17);
        Assert.AreEqual(AreaDisposition.BodyEligibleConditionally, trap.Disposition);
        Assert.IsTrue(snapshot.Visuals.Any(v => v.Key.Object == trap.Key));
        using var destroyed = new Fixture([(Start, [TypedRecord(17)])], extraPrototype: HiddenTrapPrototype(0x101), resourceEntries: Resources(),
            mappingRoles: [AreaMappingRole.Tile, AreaMappingRole.Facade, AreaMappingRole.Scenery], selection: AreaSectorSelection.AllSectors);
        var gone = Complete(destroyed);
        Assert.AreEqual(AreaDisposition.BodySuppressedBySerializedState, gone.Objects.Single(o => o.Type == 17).Disposition);
        Assert.IsFalse(gone.Visuals.Any(v => v.Key.Object?.Equals(gone.Objects.Single(o => o.Type == 17).Key) == true));
    }

    private static AreaSnapshot Complete(Fixture fixture)
    {
        var report = fixture.Owner.Inspect();
        Assert.IsTrue(report.IsComplete, string.Join("; ", report.Issues));
        return report.Snapshot!;
    }

    /// <summary>A type-1 prototype: 36 common slots then the portal group (six numbers, two arrays).</summary>
    private static byte[] PortalPrototype(uint aid) => TypedPrototype(1, 44, [1, 5, 6, 7, 15, 16, 17, 30, 31, 34, 35, 42, 43], aid, flags: 0);
    /// <summary>A type-17 trap prototype (36 common slots, short group of three numbers and two
    /// arrays) whose object flags hide it: don't-draw (0x100) by default, as every installed trap.</summary>
    private static byte[] HiddenTrapPrototype(uint flags = 0x100) => TypedPrototype(17, 41, [1, 5, 6, 7, 15, 16, 17, 30, 31, 34, 35, 39, 40], 0x40000000, flags);
    /// <summary>A type-10 scroll prototype: 36 common slots, the item group (23) and the short
    /// group (5), four mask words. Item ART 0x60000000 is item_ground key 0.</summary>
    private static byte[] ScrollPrototype() => TypedPrototype(10, 64, [1, 5, 6, 7, 15, 16, 17, 30, 31, 34, 35, 37, 57, 58, 62, 63], 0x60000000, flags: 0, maskWords: 4);

    /// <summary>An instance of prototype 7002 that overrides only its location (slot 1).</summary>
    private static byte[] TypedRecord(int type, int maskWords = 3)
    {
        using var s = new MemoryStream(); I32(s, 119); s.Write(Id(1, 7002)); s.Write(Id(2, 11)); I32(s, type);
        s.Write(new byte[] { 1, 0 }); I32(s, 2); for (var word = 1; word < maskWords; word++) I32(s, 0); s.WriteByte(1); I64(s, 0); return s.ToArray();
    }

    private static byte[] TypedPrototype(int type, int fields, int[] optional, uint aid, uint flags, int maskWords = 3)
    {
        using var s = new MemoryStream(); I32(s, 119); s.Write(Id(-1)); s.Write(Id(1, 7002)); I32(s, type);
        for (var word = 0; word < maskWords; word++) I32(s, 0);
        for (var field = 0; field < fields; field++)
        {
            if (optional.Contains(field)) s.WriteByte(0);
            else I32(s, field == 0 ? unchecked((int)aid) : field == 11 ? 100 : field == 18 ? (int)flags : 0);
        }
        return s.ToArray();
    }

    private static readonly byte[] Tile = System.Text.Encoding.ASCII.GetBytes("{0}{stone/}{100}{stone/}{200}{stone/}{300}{stone/}{400}{end/}");
    private static readonly byte[] Facade = System.Text.Encoding.ASCII.GetBytes("{0}{fixture}");
    private static readonly byte[] Scenery = System.Text.Encoding.ASCII.GetBytes("{0}{fixture.art}");

    /// <summary>The fixture's resources with tile names written the way a whole map reads them
    /// (a name ends at '/'; without one only its first three characters count).</summary>
    private static (string, byte[])[] Resources(byte[]? tile = null, byte[]? scenery = null) =>
        [("tile.mes", Tile), ("facade.mes", Facade), ("scenery.mes", Scenery), ("art/tile/stonebse0a.art", tile ?? Art()), ("art/scenery/fixture.art", scenery ?? Art())];

    /// <summary>As <see cref="AreaIdentityTests.Sector"/> (format 3, townmap 2, no objects) with a roof list.</summary>
    private static byte[] RoofedSector(uint[]? words = null)
    {
        using var s = new MemoryStream(); I32(s, 0); s.Write(new byte[16384]); I32(s, 0);
        foreach (var word in words ?? new uint[256]) I32(s, unchecked((int)word));
        I32(s, 0xAA0003);
        I32(s, 0); s.Write(new byte[12]); I32(s, 2); s.Write(new byte[20]); I32(s, 0); return s.ToArray();
    }
}
