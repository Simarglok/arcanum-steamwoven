using Arcanum.Presentation;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>Characters the original's one-byte fonts end before (ARC-UI-6678). The source is process-wide, so every test puts it back.</summary>
[TestClass, DoNotParallelize]
public sealed class AreaArtLettersTests
{
    private static IReadOnlyList<AreaInterfaceFrame> Frames() =>
        Enumerable.Range(0, 225).Select(_ => new AreaInterfaceFrame(6, 15, new byte[6 * 15 * 4], 5)).ToArray();

    // Every Cyrillic letter is 8 pixels wide with a step of 7.
    private sealed class Cyrillic : IAreaArtLetterSource
    {
        public List<bool> Asked { get; } = [];

        public AreaArtGlyph? Glyph(IReadOnlyList<AreaInterfaceFrame> frames, char character, bool original)
        {
            Asked.Add(original);
            return character is >= 'А' and <= 'я' ? new(character - AreaArtFont.FirstFrameCharacter, 8, 15, 7) : null;
        }
    }

    private static void With(IAreaArtLetterSource? source, Action body)
    {
        var before = AreaArtLetters.Source;
        AreaArtLetters.Source = source;
        try { body(); } finally { AreaArtLetters.Source = before; }
    }

    [TestMethod]
    public void A_mixed_name_keeps_the_fonts_own_glyphs_and_takes_the_others_from_the_source()
    {
        var font = new AreaArtFont(Frames());
        IReadOnlyList<(int X, AreaArtGlyph Glyph)> latin = [];
        With(null, () => { latin = font.Layout("Tarant "); Assert.AreEqual(font.Measure("Tarant "), font.Measure("Tarant мост"), "without a source the letters are left out"); });
        With(new Cyrillic(), () =>
        {
            var placed = font.Layout("Tarant мост");
            CollectionAssert.AreEqual(latin.ToArray(), placed.Take(7).ToArray());
            CollectionAssert.AreEqual(new[] { 35, 42, 49, 56 }, placed.Skip(7).Select(item => item.X).ToArray());
            Assert.AreEqual("Tarant мост", AreaArtGlyphs.TextOf(placed), "a kept line lays out again with its letters");
            Assert.AreEqual((56 + 8, 15), font.Measure("Tarant мост"));
            Assert.IsNull(font.Glyph('字'), "a letter the source lacks too is left out");
        });
    }

    [TestMethod]
    public void A_character_of_code_page_1252_is_the_originals_own_glyph()
    {
        var font = new AreaArtFont(Frames());
        With(new Cyrillic(), () =>
        {
            Assert.AreEqual(font.Glyph('\u0097'), font.Glyph('—'));
            Assert.AreEqual(font.Glyph('\u0092'), font.Glyph('’'));
            Assert.IsNull(AreaArtLetters.Byte('м'));
            Assert.IsNull(AreaArtLetters.Byte('\u0081'), "a byte the code page leaves undefined is no character above 255");
        });
    }

    [TestMethod]
    public void A_wrap_and_a_font_without_HD_ask_for_the_originals_metrics()
    {
        var frames = Frames();
        var source = new Cyrillic();
        With(source, () =>
        {
            new AreaArtFont(frames).Glyph('м');
            new AreaArtFont(frames).Glyph('м', original: true);
            new AreaArtFont(frames, allowHd: false).Glyph('м');
        });
        CollectionAssert.AreEqual(new[] { false, true, true }, source.Asked);
    }

    // The HD face alone has every letter, 9 pixels wide.
    private sealed class HdFace : IAreaHdTextSource
    {
        public bool Active => true;
        public AreaHdGlyphMetrics? Glyph(int frame) => new(9 * AreaArtGlyph.Fine, 9 * AreaArtGlyph.Fine, 0, 9, 15);
    }

    [TestMethod]
    public void The_HD_face_draws_its_own_letter_and_a_wrap_counts_one_only_it_has()
    {
        var frames = Frames();
        AreaHdText.Mark(frames);
        var before = AreaHdText.Source;
        AreaHdText.Source = new HdFace();
        try
        {
            With(new Cyrillic(), () =>
            {
                var font = new AreaArtFont(frames);
                Assert.AreEqual(9, font.Glyph('м')!.Value.Advance);
                Assert.AreEqual(7, font.Glyph('м', original: true)!.Value.Advance, "a line breaks where it breaks with HD off");
                Assert.AreEqual(9, font.Glyph('字', original: true)!.Value.Advance);
            });
        }
        finally { AreaHdText.Source = before; }
    }

    [TestMethod]
    public void The_software_draw_and_the_ink_test_take_a_line_with_such_a_letter()
    {
        var frames = Frames();
        With(new Cyrillic(), () =>
        {
            var font = new AreaArtFont(frames);
            var screen = new byte[40 * 15 * 4];
            AreaArtTextRules.Render(screen, 40, font, frames, "aм", 0, 0, (255, 255, 255), AreaArtTextBlend.Coverage);
            Assert.IsTrue(AreaArtTextRules.Inks(frames, font.Layout("м"), 3, 3));
            Assert.IsFalse(AreaArtTextRules.Inks(frames, font.Layout("м"), 9, 3));
        });
    }

    [TestMethod]
    public void The_height_of_the_capitals_counts_the_cover_of_their_top_row()
    {
        var frames = Frames().ToArray();
        var rgba = new byte[6 * 15 * 4];
        for (var row = 4; row < 12; row++) (rgba[row * 24], rgba[row * 24 + 3]) = (row == 4 ? (byte)51 : (byte)255, 255);
        frames['H' - AreaArtFont.FirstFrameCharacter] = new(6, 15, rgba, 5);
        Assert.AreEqual(7.2, AreaHdFontPictures.CapitalHeight(frames, 12)!.Value, .001);
        Assert.IsNull(AreaHdFontPictures.CapitalHeight(Frames(), 12), "a font without ink");
    }
}
