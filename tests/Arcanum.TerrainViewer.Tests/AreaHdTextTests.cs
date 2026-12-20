using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>
/// ARC-UI-4283: the HD text font's layout in fine units (sixteenths of an original pixel) on synthetic glyph frames and a synthetic source: an original font lays out exactly as before, the text font while the source is active
/// takes the source's advances, fractions of a pixel are carried in the glyph, and the layout check reports what leaves its rectangle. The source is process-wide, so every test puts it back.
/// </summary>
[TestClass]
public sealed class AreaHdTextTests
{
    /// <summary>A font of 225 glyphs, each 6 wide with an advance of 5, 15 high.</summary>
    private static IReadOnlyList<AreaInterfaceFrame> Frames() =>
        Enumerable.Range(0, 225).Select(_ => new AreaInterfaceFrame(6, 15, new byte[6 * 15 * 4], 5)).ToArray();

    /// <summary>Every glyph advances 4.5 pixels (72 sixteenths) except the space, which advances 3 (48); the cell is advance rounded up, plus one pixel left of the pen for 'j'.</summary>
    private sealed class FakeSource(bool active = true) : IAreaHdTextSource
    {
        public bool Active { get; set; } = active;

        public AreaHdGlyphMetrics? Glyph(int frame) => (frame + AreaArtFont.FirstFrameCharacter) switch
        {
            < 32 or 0x7F => (AreaHdGlyphMetrics?)null,
            32 => new AreaHdGlyphMetrics(48, 48, 0, 3, 15),
            'j' => new AreaHdGlyphMetrics(72, 72, -1, 6, 15),
            _ => new AreaHdGlyphMetrics(72, 72, 0, 5, 15),
        };
    }

    private static void With(IAreaHdTextSource? source, Action body)
    {
        var before = AreaHdText.Source;
        AreaHdText.Source = source;
        try { body(); } finally { AreaHdText.Source = before; }
    }

    [TestMethod]
    public void AnUnmarkedFontIgnoresTheSource()
    {
        var frames = Frames();
        With(new FakeSource(), () =>
        {
            var font = new AreaArtFont(frames);
            Assert.AreEqual(5, font.Glyph('a')!.Value.Advance);
            Assert.AreEqual((11, 15), font.Measure("ab"));
            Assert.IsTrue(font.Layout("ab").All(placed => placed.Glyph.AdvanceFine < 0 && placed.Glyph.Sub == 0));
        });
    }

    [TestMethod]
    public void AMarkedFontWithoutAnActiveSourceLaysOutAsBefore()
    {
        var frames = Frames();
        AreaHdText.Mark(frames);
        var plain = new AreaArtFont(frames, allowHd: false).Layout("ab cd");
        With(null, () => CollectionAssert.AreEqual(plain.ToArray(), new AreaArtFont(frames).Layout("ab cd").ToArray()));
        With(new FakeSource(active: false), () => CollectionAssert.AreEqual(plain.ToArray(), new AreaArtFont(frames).Layout("ab cd").ToArray()));
    }

    [TestMethod]
    public void AMarkedFontWithAnActiveSourceTakesTheSourcesAdvancesInFineUnits()
    {
        var frames = Frames();
        AreaHdText.Mark(frames);
        With(new FakeSource(), () =>
        {
            var font = new AreaArtFont(frames);
            var placed = font.Layout("abcd");
            // 4.5 pixels a glyph: the pen is at 0, 4.5, 9, 13.5 pixels, as whole pixels and sixteenths.
            CollectionAssert.AreEqual(new[] { 0, 4, 9, 13 }, placed.Select(item => item.X).ToArray());
            CollectionAssert.AreEqual(new[] { 0, 8, 0, 8 }, placed.Select(item => item.Glyph.Sub).ToArray());
            // The last glyph counts its width: 3 advances of 4.5 plus 4.5 = 18 pixels.
            Assert.AreEqual((18, 15), font.Measure("abcd"));
            Assert.AreEqual(15, font.Glyph('a')!.Value.Height);
            Assert.AreEqual(72, font.Glyph('a')!.Value.AdvanceU);
        });
    }

    [TestMethod]
    public void ACharacterTheSourceLacksKeepsTheOriginalsGlyph()
    {
        var frames = Frames();
        AreaHdText.Mark(frames);
        With(new FakeSource(), () =>
        {
            var font = new AreaArtFont(frames);
            var control = font.Glyph('\u007F')!.Value;
            Assert.AreEqual(5, control.Advance);
            Assert.AreEqual(-1, control.AdvanceFine);
            Assert.AreEqual(80, control.AdvanceU);
        });
    }

    [TestMethod]
    public void TheWrapIsTheOriginalsAndTheHdLineIsFittedIntoIt()
    {
        var frames = Frames();
        AreaHdText.Mark(frames);
        With(new SourceWider(), () =>
        {
            var text = "xxxxxxxxxxx xxxx";
            // The original (advance 5, last glyph 6 wide): eleven glyphs and the space fit 60 pixels, the next word does not.
            var original = AreaPremadeBrowserArtLayout.Wrap(new AreaArtFont(frames, allowHd: false), text, 60, out var originalComplete);
            var hd = AreaPremadeBrowserArtLayout.Wrap(new AreaArtFont(frames), text, 60, out var complete);
            Assert.IsTrue(originalComplete && complete);
            CollectionAssert.AreEqual(original.Select(line => line.Count).ToArray(), hd.Select(line => line.Count).ToArray());
            // Eleven HD glyphs of 6 would end at 66 pixels: the line's pen positions are scaled so that its last glyph ends at most 2 pixels from the edge.
            var last = hd[0][10];
            Assert.IsTrue(last.Glyph.RightU(last.X) <= 58 * AreaArtGlyph.Fine);
            Assert.IsTrue(last.X < 60);
            Assert.AreEqual(0, hd[1][0].X);
        });
    }

    [TestMethod]
    public void TheOriginalsWrapIsUnchangedByTheFineUnits()
    {
        // 6-wide glyphs, advance 5, in a 40-pixel rectangle: the same break the pixel arithmetic gave (the last character counts its width).
        var font = new AreaArtFont(Frames());
        var lines = AreaPremadeBrowserArtLayout.Wrap(font, "abcdefg hijklmn", 40, out var complete);
        Assert.IsTrue(complete);
        Assert.AreEqual(2, lines.Count);
        Assert.AreEqual(8, lines[0].Count);
        Assert.AreEqual(35, lines[0][^1].X);
        Assert.IsTrue(lines.SelectMany(line => line).All(placed => placed.Glyph.Sub == 0 && placed.Glyph.AdvanceFine < 0));
    }

    [TestMethod]
    public void TheCheckSeesTheSameBreaksAsTheOriginalForTheHdFont()
    {
        var frames = Frames();
        AreaHdText.Mark(frames);
        // A text that the original cannot break (20 glyphs, no space, 100 pixels in 98) leaves with both fonts: the HD font uses the original's breaks.
        With(new FakeSource(), () =>
        {
            var report = AreaHdTextCheck.Role("test", [new string('a', 20), new string('b', 22), ""], new AreaArtFont(frames, allowHd: false), new AreaArtFont(frames), 98, 1);
            Assert.AreEqual(2, report.Texts);
            Assert.AreEqual(2, report.OriginalLeaving);
            Assert.AreEqual(2, report.Leaving);
            Assert.AreEqual(0, report.NewlyLeaving);
            Assert.AreEqual(0, report.NoLongerLeaving);
        });
    }

    [TestMethod]
    public void TheCheckReportsTheScaleAWiderHdLineNeeded()
    {
        var frames = Frames();
        AreaHdText.Mark(frames);
        With(new SourceWider(), () =>
        {
            // Eleven glyphs with no break: 56 pixels in the original, 66 with the wider HD advance, fitted into 60 - 2.
            var report = AreaHdTextCheck.Role("test", [new string('x', 11)], new AreaArtFont(frames, allowHd: false), new AreaArtFont(frames), 60, 1);
            Assert.AreEqual(0, report.OriginalLeaving);
            Assert.AreEqual(0, report.NewlyLeaving);
            Assert.AreEqual(1, report.Squeezed);
            Assert.IsTrue(report.MinScale is > 0.8 and < 0.95, report.MinScale.ToString());
            Assert.IsTrue(report.WidestLine <= 58, report.WidestLine.ToString());
        });
    }

    [TestMethod]
    public void AnOverhangLeftOfThePenIsReportedAtTheLinesStart()
    {
        var frames = Frames();
        AreaHdText.Mark(frames);
        With(new FakeSource(), () =>
        {
            var report = AreaHdTextCheck.Role("test", ["jab", "ab"], new AreaArtFont(frames, allowHd: false), new AreaArtFont(frames), 100, 0);
            Assert.AreEqual(1, report.Overhangs);
        });
    }

    /// <summary>Glyphs 6 pixels wide on an advance of 6: wider than the original's 5.</summary>
    private sealed class SourceWider : IAreaHdTextSource
    {
        public bool Active => true;
        public AreaHdGlyphMetrics? Glyph(int frame) => new AreaHdGlyphMetrics(96, 96, 0, 6, 15);
    }

    [TestMethod]
    public void BytesFromTheCp1252RangeMapToTheirCharacters()
    {
        Assert.AreEqual('…', AreaHdText.Cp1252(0x85));
        Assert.AreEqual('’', AreaHdText.Cp1252(0x92));
        Assert.AreEqual('—', AreaHdText.Cp1252(0x97));
        Assert.AreEqual('é', AreaHdText.Cp1252(0xE9));
        Assert.AreEqual('ï', AreaHdText.Cp1252(0xEF));
        Assert.AreEqual('A', AreaHdText.Cp1252('A'));
        // cp1252 leaves five bytes of the range undefined: they stay the control (no glyph).
        foreach (var undefined in new[] { 0x81, 0x8D, 0x8F, 0x90, 0x9D }) Assert.AreEqual((char)undefined, AreaHdText.Cp1252(undefined));
        for (var value = 0x80; value <= 0x9F; value++)
            Assert.IsTrue(AreaHdText.Cp1252(value) is >= ' ' || AreaHdText.Cp1252(value) == (char)value, $"byte {value:X2}");
    }

    [TestMethod]
    public void TheCp1252MapAgreesWithTheFrameworksEncodingForItsDefinedBytes()
    {
        System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
        var cp1252 = System.Text.Encoding.GetEncoding(1252);
        for (var value = 0x80; value <= 0x9F; value++)
        {
            var decoded = cp1252.GetString([(byte)value])[0];
            var mapped = AreaHdText.Cp1252(value);
            // .NET maps the undefined bytes to the same-numbered control; the table leaves them as they are too.
            Assert.AreEqual(decoded, mapped, $"byte {value:X2}");
        }
    }

    [TestMethod]
    public void TheTextFontArtIsRecognisedByNumberOrName()
    {
        Assert.IsTrue(AreaHdText.IsTargetArt(229, null));
        Assert.IsTrue(AreaHdText.IsTargetArt(0, "art/Flare12Font.art"));
        Assert.IsFalse(AreaHdText.IsTargetArt(230, "flare14font.art"));
        Assert.IsFalse(AreaHdText.IsTargetArt(27, null));
    }

    [TestMethod]
    public void ACentredReadingLineIsCentredByItsDrawnHdWidth()
    {
        var frames = Frames();
        AreaHdText.Mark(frames);
        var rect = new AreaReadingRect(10, 0, 100, 60);
        var original = AreaReadingFlow.Draw(new AreaArtFont(frames, allowHd: false), 1, "abcd", rect, true).Single();
        // The original's four glyphs end at 15 + 6 = 21 (break width 20): (100 - 20) / 2.
        Assert.AreEqual(10 + 40, original.X);
        With(new FakeSource(), () =>
        {
            // The HD pen is 4.5 pixels a glyph: the line draws 18 pixels wide, so it starts at (100 - 18) / 2, not at the original's 40.
            var hd = AreaReadingFlow.Draw(new AreaArtFont(frames), 1, "abcd", rect, true).Single();
            Assert.AreEqual(10 + 41, hd.X);
            Assert.AreEqual(10, AreaReadingFlow.Draw(new AreaArtFont(frames), 1, "abcd", rect, false).Single().X);
        });
    }

    [TestMethod]
    public void ASqueezedCentredLineIsCentredByTheSqueezedWidth()
    {
        var frames = Frames();
        AreaHdText.Mark(frames);
        With(new SourceWider(), () =>
        {
            var rect = new AreaReadingRect(0, 0, 60, 30);
            var line = AreaReadingFlow.Draw(new AreaArtFont(frames), 1, new string('x', 11), rect, true).Single();
            var last = line.Glyphs[^1];
            var pen = (last.X * AreaArtGlyph.Fine + last.Glyph.Sub + last.Glyph.AdvanceU) / AreaArtGlyph.Fine;
            Assert.AreEqual((60 - pen) / 2, line.X);
        });
    }

    [TestMethod]
    public void TheBubbleAndMessageRolesRunThroughTheCodeTheirWindowsUse()
    {
        var frames = Frames();
        AreaHdText.Mark(frames);
        With(new FakeSource(), () =>
        {
            var (original, hd) = (new AreaArtFont(frames, allowHd: false), new AreaArtFont(frames));
            var text = string.Join(' ', Enumerable.Repeat("abcdefgh", 12));
            // A bubble: the layout's own lines (the original's break), each as a line laid out in the box.
            var bubble = TextBubbleRules.Layout(text, 15, line => hd.Measure(line, true).Width);
            var viaCheck = AreaHdTextCheck.BubbleLayout(15)(hd, text);
            CollectionAssert.AreEqual(bubble.Lines.Select(line => hd.Layout(line.Text, TextBubbleRules.BoxSize).Count).ToArray(), viaCheck.Lines.Select(line => line.Count).ToArray());
            Assert.AreEqual(viaCheck.Lines.Count, AreaHdTextCheck.WrapLayout(original, text, 200).Lines.Count);
            // More than the box's thirteen lines: the layer cuts the rest, so the role must report the text as leaving.
            var long2 = string.Join(' ', Enumerable.Repeat("abcdefgh", 400));
            Assert.IsFalse(AreaHdTextCheck.BubbleLayout(15)(hd, long2).Complete);
            // A message text: the window's own placement; the rectangle's height cuts it.
            var rect = (0, 0, 100, 30);
            var placed = AreaTextFontLayout.Place(hd, 15, rect, text);
            var viaMessage = AreaHdTextCheck.MessageLayout(15, 100, 30)(hd, text);
            Assert.AreEqual(placed.Lines.Count, viaMessage.Lines.Count);
            Assert.AreEqual(placed.Fits, viaMessage.Complete);
            Assert.IsFalse(viaMessage.Complete);
            Assert.AreEqual(1, AreaHdTextCheck.Role("m", [text], original, hd, 100, 0, AreaHdTextCheck.MessageLayout(15, 100, 30)).Leaving);
        });
    }
}
