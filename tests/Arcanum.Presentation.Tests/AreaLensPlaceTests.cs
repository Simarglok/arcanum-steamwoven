using System.Text.Json;
using Arcanum.Presentation;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>ARC-UI-2714: the lens stands at its own place in the Original look and at the one common place with the generated interface.</summary>
[TestClass]
public sealed class AreaLensPlaceTests
{
    [TestCleanup]
    public void Restore() { AreaLensPlace.Unified = false; AreaLensPlace.Surface = null; }

    [TestMethod]
    public void The_Original_look_keeps_every_windows_own_place()
    {
        AreaLensPlace.Unified = false;
        Assert.AreEqual((11, 9), AreaInventoryHole.Corner(AreaInventoryMode.Own));
        Assert.AreEqual((16, 17), AreaInventoryHole.Corner(AreaInventoryMode.Barter));
        Assert.AreEqual((16, 17), AreaInventoryHole.Corner(AreaInventoryMode.Loot));
        Assert.AreEqual((12, 10), (AreaCharacterSheetArtLayout.Lens.X, AreaCharacterSheetArtLayout.Lens.Y));
        Assert.AreEqual((25, 24), (AreaLogbookArtLayout.Lens.X, AreaLogbookArtLayout.Lens.Y));
        Assert.AreEqual((25, 24), (AreaWorldMapArtLayout.Lens.X, AreaWorldMapArtLayout.Lens.Y));
        Assert.AreEqual((25, 24), (AreaReadingArtLayout.Lens.X, AreaReadingArtLayout.Lens.Y));
        Assert.AreEqual((50, 26), (AreaSchematicWindowLayout.RoundView.X, AreaSchematicWindowLayout.RoundView.Y));
    }

    [TestMethod]
    public void The_generated_interface_puts_every_lens_at_the_common_place_and_the_inventory_grid_stays_clear_of_it()
    {
        AreaLensPlace.Unified = true;
        var common = (AreaLensPlace.X, AreaLensPlace.Y);
        foreach (var mode in Enum.GetValues<AreaInventoryMode>()) Assert.AreEqual(common, AreaInventoryHole.Corner(mode), mode.ToString());
        Assert.AreEqual(common, (AreaCharacterSheetArtLayout.Lens.X, AreaCharacterSheetArtLayout.Lens.Y));
        Assert.AreEqual(common, (AreaLogbookArtLayout.Lens.X, AreaLogbookArtLayout.Lens.Y));
        Assert.AreEqual(common, (AreaWorldMapArtLayout.Lens.X, AreaWorldMapArtLayout.Lens.Y));
        Assert.AreEqual(common, (AreaReadingArtLayout.Lens.X, AreaReadingArtLayout.Lens.Y));
        Assert.AreEqual(common, (AreaSchematicWindowLayout.RoundView.X, AreaSchematicWindowLayout.RoundView.Y));
        // The place is the inventory window's own (its item grid starts at y 107 under the lens's bottom at y 98, which no lower lens would leave clear), and every other window's lens moves toward the corner only.
        Assert.AreEqual((11, 9), common);
        foreach (var legacy in new[] { (12, 10), (16, 17), (25, 24), (50, 26) }) Assert.IsTrue(legacy.Item1 >= AreaLensPlace.X && legacy.Item2 >= AreaLensPlace.Y, legacy.ToString());
    }

    /// <summary>ARC-UI-3101, ARC-UI-3296: a composed kit surface puts the lens (89 units, as everywhere) at its own circle, and the surface's spec opens that circle at the same place, so the ring part lies on the opening.</summary>
    [TestMethod]
    public void A_composed_surface_puts_the_lens_where_its_spec_opens_the_circle()
    {
        foreach (var (window, spec) in new[] { (SteamwovenKitWindow.Inventory, "ctx-inventory"), (SteamwovenKitWindow.Loot, "ctx-inventory"), (SteamwovenKitWindow.Barter, "ctx-inventory"), (SteamwovenKitWindow.BarterFollower, "ctx-inventory"), (SteamwovenKitWindow.Character, "ctx-character"), (SteamwovenKitWindow.Logbook, "ctx-logbook"), (SteamwovenKitWindow.Reading, "ctx-reading"), (SteamwovenKitWindow.Schematic, "ctx-schematic") })
        {
            var corner = AreaKitLens.CornerOf(window) ?? throw new AssertFailedException(window.ToString());
            using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(RepositoryRoot(), "tools", "steamwoven_ui", "zone_specs", spec + ".json")));
            var lens = document.RootElement.GetProperty("lens_holes").EnumerateArray().Single().EnumerateArray().Select(value => value.GetDouble()).ToArray();
            Assert.AreEqual((corner.X + AreaLensPlace.Side / 2.0) * SteamwovenKitTable.MasterPerUnit, lens[4], 0.001, spec + " centre x");
            Assert.AreEqual((corner.Y + AreaLensPlace.Side / 2.0) * SteamwovenKitTable.MasterPerUnit + AreaKitLens.SurfaceTop, lens[5], 0.001, spec + " centre y");
            // The opening is the ring's inner circle: 3.4 units of band lie between it and the ring's outer edge (the owner's choice of the thickness), and the ring part holds the whole of it.
            Assert.AreEqual(159.0, lens[6], spec);
            Assert.AreEqual((double)AreaKitLens.RingOuterMaster, lens[7], spec);
            Assert.IsTrue(lens[7] <= AreaKitLens.RingMaster / 2.0, spec);
        }
        Assert.IsNull(AreaKitLens.CornerOf(null), "no kit has no composed surface");

        AreaLensPlace.Unified = true;
        AreaLensPlace.Surface = AreaKitLens.CornerOf(SteamwovenKitWindow.WorldMap);
        Assert.AreEqual((25, 24, 89), AreaWorldMapArtLayout.Lens);
        Assert.IsTrue(AreaWorldMapArtLayout.LensContains(25, 24) && AreaWorldMapArtLayout.LensContains(113, 112));
        Assert.IsFalse(AreaWorldMapArtLayout.LensContains(24, 60) || AreaWorldMapArtLayout.LensContains(60, 23) || AreaWorldMapArtLayout.LensContains(114, 60));
        AreaLensPlace.Surface = AreaKitLens.CornerOf(SteamwovenKitWindow.Logbook);
        Assert.AreEqual((25, 24, 89), AreaLogbookArtLayout.Lens);
        AreaLensPlace.Surface = AreaKitLens.CornerOf(SteamwovenKitWindow.Schematic);
        Assert.AreEqual((50, 26, 89, 89), AreaSchematicWindowLayout.RoundView);
        AreaLensPlace.Surface = AreaKitLens.CornerOf(SteamwovenKitWindow.Inventory);
        var (left, top) = AreaInventoryHole.Corner(AreaInventoryMode.Own);
        Assert.IsTrue(top + AreaLensPlace.Side <= 107);
        Assert.IsTrue(AreaInventoryHole.Contains(AreaInventoryMode.Own, left + 88, top + 88));
        Assert.IsFalse(AreaInventoryHole.Contains(AreaInventoryMode.Own, left + 89, top));
    }

    /// <summary>The lens of a composed surface stands on the original's own lens hole of that window; the loot and barter windows stand at the inventory's place. (ARC-UI-5982)</summary>
    [TestMethod]
    public void A_composed_surfaces_lens_stands_on_the_originals_hole()
    {
        (int, int)? At(SteamwovenKitWindow window) => AreaKitLens.CornerOf(window);
        AreaLensPlace.Surface = null;
        AreaLensPlace.Unified = false;
        Assert.AreEqual(AreaInventoryHole.Corner(AreaInventoryMode.Own), At(SteamwovenKitWindow.Inventory));
        Assert.AreEqual((AreaCharacterSheetArtLayout.Lens.X, AreaCharacterSheetArtLayout.Lens.Y), At(SteamwovenKitWindow.Character));
        Assert.AreEqual((AreaLogbookArtLayout.Lens.X, AreaLogbookArtLayout.Lens.Y), At(SteamwovenKitWindow.Logbook));
        Assert.AreEqual((AreaReadingArtLayout.Lens.X, AreaReadingArtLayout.Lens.Y), At(SteamwovenKitWindow.Reading));
        Assert.AreEqual((AreaWorldMapArtLayout.Lens.X, AreaWorldMapArtLayout.Lens.Y), At(SteamwovenKitWindow.WorldMap));
        Assert.AreEqual((AreaSchematicWindowLayout.RoundView.X, AreaSchematicWindowLayout.RoundView.Y), At(SteamwovenKitWindow.Schematic));
        foreach (var window in new[] { SteamwovenKitWindow.Loot, SteamwovenKitWindow.Barter, SteamwovenKitWindow.BarterFollower }) Assert.AreEqual(At(SteamwovenKitWindow.Inventory), At(window), window.ToString());
    }

    /// <summary>ARC-UI-3296: one ring part for every lens, the filled one for art 367, centred on the lens square and 1:1 at the kit's 3.6 master px a unit.</summary>
    [TestMethod]
    public void The_ring_part_is_centred_on_the_lens_and_art_367_takes_the_filled_one()
    {
        foreach (var art in new[] { 198, 222, 231, 232, 233 }) Assert.AreEqual("hardware.lens_ring", AreaKitLens.RingPartOf(art), art.ToString());
        Assert.AreEqual("hardware.lens_ring_filled", AreaKitLens.RingPartOf(367));
        var (x, y, side) = AreaKitLens.RingRect(11, 9);
        Assert.AreEqual(378 / 3.6, side, 1e-9);   // ARC-UI-4388: the part is 378 px, the ring and its shadow
        Assert.AreEqual(11 + 44.5, x + side / 2, 1e-9);
        Assert.AreEqual(9 + 44.5, y + side / 2, 1e-9);
    }

    private static string RepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            if (Directory.Exists(Path.Combine(directory.FullName, "tools", "steamwoven_ui"))) return directory.FullName;
        throw new AssertFailedException("repository root not found");
    }
}
