using Arcanum.Data.Content;
using Arcanum.Session.Launcher;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>The table of the HD fonts of the interface's places and the arithmetic of their pictures. (ARC-UI-6533)</summary>
[TestClass, DoNotParallelize]
public sealed class AreaHdFontPlacesTests
{
    [TestCleanup]
    public void Stop() => (AreaHdFontPlaces.Table, AreaHdFontPlaces.Chosen, AreaHdFontPlaces.Steps) = (AreaHdFontPlaces.Standard, new Dictionary<int, string>(), null);

    [TestMethod]
    [DataRow(327, "morpheus", "codex", 2.2f, 16)]
    [DataRow(27, "morpheus", "codex", 1.5f, 0)]
    [DataRow(171, "cloister-black", "codex", 1.5f, 16)]
    [DataRow(371, "caslon-antique", "codex", 2f, 16)]
    [DataRow(28, "eb-garamond", "codex", 1f, 0)]
    [DataRow(483, "eb-garamond", "codex", 1f, 0)]
    [DataRow(230, "codex", "original", 1.5f, 16)]
    [DataRow(301, "codex", "original", 1.5f, 16)]
    public void EveryPlaceHasTheOwnersFontAndItsFallback(int art, string font, string fallback, float redrawnGain, int hazeCut)
    {
        CollectionAssert.AreEqual(new[] { font, fallback }, AreaHdFontPlaces.Order(art).Select(variant => variant.Id).ToArray());
        var redrawn = AreaHdFontPlaces.For(art)!.Variant("codex")!;
        Assert.AreEqual((redrawnGain, hazeCut), (redrawn.Gain, redrawn.HazeCut));
    }

    // The table of #6532: the default first, the original's own font last.
    [TestMethod]
    [DataRow(27, "morpheus codex almendra-sc metamorphous modern-antiqua macondo-swash original")]
    [DataRow(327, "morpheus codex almendra-sc metamorphous modern-antiqua original")]
    [DataRow(171, "cloister-black codex halant-semibold unifraktur-cook medieval-sharp original")]
    [DataRow(230, "codex cantora-one farro-bold halant-bold original")]
    [DataRow(301, "codex fanwood-text fell-double-pica bellefair original")]
    [DataRow(371, "caslon-antique codex fell-double-pica goudy-bookletter caslon-condensed original")]
    [DataRow(28, "eb-garamond codex linden-hill milonga original")]
    [DataRow(483, "eb-garamond codex crimson-text libertinus original")]
    public void EveryPlaceOffersItsVariants(int art, string variants)
    {
        var place = AreaHdFontPlaces.For(art)!;
        Assert.AreEqual(variants, string.Join(' ', place.Variants.Select(variant => variant.Id)));
        Assert.AreEqual(place.Default, place.Variants[0].Id);
        Assert.IsTrue(place.Variants.Where(variant => variant.File is not null).All(variant => variant.OwnSteps));
        Assert.IsTrue(place.Variants.All(variant => !variant.OwnSpace || variant.Id == place.Default), "only a default keeps a word space narrower than the original's");
    }

    [TestMethod]
    public void EveryProjectFileIsUsed() => CollectionAssert.AreEquivalent(
        AreaHdFontPlaces.ProjectFiles.ToArray(), AreaHdFontPlaces.Standard.SelectMany(place => place.Variants).Select(variant => variant.File).OfType<AreaHdFontFile>().Distinct().ToArray());

    [TestMethod]
    public void TheLauncherStoresAPlacesFontAndItsDefaultAsNoChoice()
    {
        var screen = new LauncherScreen(LauncherSettingsCodec.Deserialize(null), GameFolderStartup.Resolve(LauncherSettings.Defaults, new(GameFolderPlatformKind.MacOS, "/nowhere", "/nowhere", null, null, _ => null)), LauncherShowReason.FirstRun);
        screen.SetHdPlaceFont(27, "metamorphous"); screen.SetHdPlaceFont(230, "original");
        Assert.AreEqual("27 metamorphous, 230 original", screen.Settings.HdPlaceFonts.ToString());
        screen.SetHdPlaceFont(27, "morpheus");
        Assert.AreEqual("230 original", screen.Settings.HdPlaceFonts.ToString());
        Assert.Throws<ArgumentOutOfRangeException>(() => screen.SetHdPlaceFont(229, "original"));
        Assert.Throws<ArgumentOutOfRangeException>(() => screen.SetHdPlaceFont(27, "bellefair"));
    }

    [TestMethod]
    public void TheTableIsWhole()
    {
        Assert.HasCount(8, AreaHdFontPlaces.Standard);
        foreach (var place in AreaHdFontPlaces.Standard)
        {
            Assert.IsNotNull(place.Variant(place.Default)); Assert.IsNotNull(place.Variant(place.Fallback));
            Assert.AreEqual(place.Variants.Count, place.Variants.Select(variant => variant.Id).Distinct().Count());
            foreach (var variant in place.Variants)
            {
                Assert.AreEqual(variant.Source == AreaHdFontSource.ProjectFile, variant.File is not null, $"{place.Art} {variant.Id}");
                Assert.AreEqual(variant.Source is AreaHdFontSource.ProjectFile or AreaHdFontSource.PackFile, variant.Em > 0, $"{place.Art} {variant.Id}");
                if (variant.File is { } file) CollectionAssert.Contains(AreaHdFontPlaces.ProjectFiles.ToArray(), file);
            }
        }
        Assert.IsNull(AreaHdFontPlaces.For(229), "the general text has its own choice");
        Assert.IsEmpty(AreaHdFontPlaces.Order(229).ToArray());
    }

    [TestMethod]
    public void AChosenVariantComesFirstAndAnUnknownOneLeavesTheDefault()
    {
        var version = AreaHdFontPlaces.Version;
        var other = new AreaHdFontVariant("other", "Other", AreaHdFontSource.PackFrames);
        AreaHdFontPlaces.Table = [AreaHdFontPlaces.For(27)! with { Variants = [.. AreaHdFontPlaces.For(27)!.Variants, other] }];
        AreaHdFontPlaces.Chosen = new Dictionary<int, string> { [27] = "other" };
        CollectionAssert.AreEqual(new[] { "other", "morpheus", "codex" }, AreaHdFontPlaces.Order(27).Select(variant => variant.Id).ToArray());
        Assert.IsGreaterThan(version, AreaHdFontPlaces.Version);
        AreaHdFontPlaces.Chosen = new Dictionary<int, string> { [27] = "gone", [28] = "other" };
        CollectionAssert.AreEqual(new[] { "morpheus", "codex" }, AreaHdFontPlaces.Order(27).Select(variant => variant.Id).ToArray());
        AreaHdFontPlaces.Chosen = new Dictionary<int, string> { [27] = "codex" };
        CollectionAssert.AreEqual(new[] { "codex", "morpheus" }, AreaHdFontPlaces.Order(27).Select(variant => variant.Id).ToArray());
    }

    private static AreaInterfaceFrame[] Frames(int count = 225) => [.. Enumerable.Range(0, count).Select(_ => new AreaInterfaceFrame(6, 10, new byte[6 * 10 * 4], 5))];

    [TestMethod]
    public void TheFramesOfAPlaceAreKnownByNumberAndByName()
    {
        var (byNumber, byName, other) = (Frames(), Frames(), Frames());
        AreaHdFontPlaces.Mark(byNumber, 371, null);
        AreaHdFontPlaces.Mark(byName, 0, @"art\interface\Garmond9Font.art");
        AreaHdFontPlaces.Mark(other, 229, "Flare12Font.art");
        Assert.AreEqual(371, AreaHdFontPlaces.ArtOf(byNumber));
        Assert.AreEqual(483, AreaHdFontPlaces.ArtOf(byName));
        Assert.IsNull(AreaHdFontPlaces.ArtOf(other));
    }

    private sealed class Wide(bool active) : IAreaHdTextSource
    {
        public bool Active => active;
        public AreaHdGlyphMetrics? Glyph(int frame) => frame == 'b' - 31 ? null : new(72, 72, 0, 5, 10);
    }

    [TestMethod]
    public void OnlyAPlacesFontWithItsOwnStepsChangesTheLayout()
    {
        var frames = Frames();
        AreaHdFontPlaces.Mark(frames, 28, null);
        var (font, plain) = (new AreaArtFont(frames), new AreaArtFont(frames, allowHd: false));
        Assert.AreEqual(plain.Glyph('a'), font.Glyph('a'), "no font is read");
        AreaHdFontPlaces.Steps = _ => new Wide(false);
        Assert.AreEqual(plain.Glyph('a'), font.Glyph('a'), "HD is off");
        AreaHdFontPlaces.Steps = asked => ReferenceEquals(asked, frames) ? new Wide(true) : null;
        Assert.AreEqual(72, font.Glyph('a')!.Value.AdvanceU);
        Assert.AreEqual(plain.Glyph('a'), font.Glyph('a', original: true), "the line breaks are the original's");
        Assert.AreEqual(plain.Glyph('b'), font.Glyph('b'), "a character the font lacks keeps the original's step");
        Assert.AreEqual(plain.Glyph('a'), plain.Glyph('a'));
        Assert.AreEqual(new AreaArtFont(Frames()).Glyph('a'), plain.Glyph('a'), "another font is left alone");
    }

    [TestMethod]
    public void TheHazeGoesAndTheStrokesStay()
    {
        Assert.AreEqual(0, AreaHdFontPictures.WithoutHaze(16, 16));
        Assert.AreEqual(16, AreaHdFontPictures.WithoutHaze(32, 16));
        Assert.AreEqual(48, AreaHdFontPictures.WithoutHaze(48, 16));
        Assert.AreEqual(255, AreaHdFontPictures.WithoutHaze(255, 16));
        Assert.AreEqual(5, AreaHdFontPictures.WithoutHaze(5, 0));
        for (var cover = 1; cover < 256; cover++) Assert.IsGreaterThanOrEqualTo(AreaHdFontPictures.WithoutHaze((byte)(cover - 1), 16), AreaHdFontPictures.WithoutHaze((byte)cover, 16));
    }

    private static AreaInterfaceFrame Bar(int column, int width, int top, int bottom)
    {
        var rgba = new byte[12 * 10 * 4];
        for (var y = top; y < bottom; y++) for (var x = column; x < column + width; x++) (rgba[(y * 12 + x) * 4], rgba[(y * 12 + x) * 4 + 3]) = (255, 255);
        return new(12, 10, rgba, 12);
    }

    [TestMethod]
    public void AGlyphIsMovedOntoTheOriginalsInk()
    {
        // The original's stroke lies on columns 5 and 6; the glyph's, two pixels wide too, starts at the pen: 5 pixels to go, 50 in its own.
        var cover = Enumerable.Repeat((byte)255, 20 * 60).ToArray();
        Assert.AreEqual(50, AreaHdFontPictures.InkShift(Bar(5, 2, 2, 8), cover, 20, 60, 0, 20, 10));
        Assert.AreEqual(47, AreaHdFontPictures.InkShift(Bar(5, 2, 2, 8), cover, 20, 60, 3, 20, 10), "where the glyph's picture starts is counted");
        Assert.AreEqual(0, AreaHdFontPictures.InkShift(Bar(5, 0, 2, 8), cover, 20, 60, 0, 20, 10), "no ink, no move");
    }

    [TestMethod]
    public void TheBaseLineIsUnderTheLetterX()
    {
        var frames = Frames();
        frames['x' - 31] = Bar(2, 3, 4, 8);
        Assert.AreEqual(8, AreaHdFontPictures.BaseLine(frames));
        Assert.AreEqual(10, AreaHdFontPictures.BaseLine(Frames()), "an empty x");
        Assert.AreEqual(10, AreaHdFontPictures.BaseLine(Frames(20)), "no x");
        Assert.AreEqual(0, AreaHdFontPictures.BaseLine([]));
    }

    [TestMethod]
    public void ASampleIsTheMeanOfItsAreaAndEmptyOutside()
    {
        var layer = Enumerable.Repeat((byte)200, 4 * 4 * 4).ToArray();
        CollectionAssert.AreEqual(AreaArtTextRules.AreaAverage(layer, 4, 4, 2, 2), AreaHdFontPictures.Sample(layer, 4, 4, 0, 0, 2, 2, 2, 2));
        var shifted = AreaHdFontPictures.Sample(layer, 4, 4, -1, 0, 2, 2, 3, 2);
        CollectionAssert.AreEqual(new byte[] { 100, 200, 100 }, new[] { shifted[0], shifted[4], shifted[8] }, "half a pixel lies outside on each side");
        Assert.Throws<ArgumentException>(() => AreaHdFontPictures.Sample(new byte[3], 1, 1, 0, 0, 1, 1, 1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => AreaHdFontPictures.Sample(new byte[4], 1, 1, 0, 0, 0, 1, 1, 1));
    }
}
