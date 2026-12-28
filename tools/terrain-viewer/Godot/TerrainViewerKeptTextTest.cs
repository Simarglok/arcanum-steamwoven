using Arcanum.Presentation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public static partial class TerrainViewerSelfTest
{
    /// <summary>An HD text font of flat numbers: every glyph 5.5 original pixels wide where the synthetic original's is 8.</summary>
    private sealed class FlatHdText : IAreaHdTextSource
    {
        public bool Active => InterfaceHd.Enabled;
        public AreaHdGlyphMetrics? Glyph(int frame) => new(88, 80, 0, 6, 15);
    }

    /// <summary>The texts that stay on screen while the player switches HD: the open logbook, a dialog's replies and its message, the message box, an open book and a hint. After the switch each is laid out with the widths of the
    /// glyphs that draw now, as a text shown afresh would be. (ARC-UI-4339)</summary>
    private static async Task AssertKeptTextsFollowTheHdSwitchAsync(Node host)
    {
        static void Require(bool value, string why) { if (!value) throw new InvalidOperationException("ARC-UI-4339 kept texts self-test: " + why); }
        const string text = "Seek the old mine by the river";
        var frames = Enumerable.Range(0, 224).Select(_ => new AreaInterfaceFrame(8, 15, new byte[8 * 15 * 4], 8)).ToArray();
        AreaHdText.Mark(frames);
        var face = new AreaArtFontFace(frames);
        var fonts = new AreaTextFonts(face, face);
        var (source, pack, enabled) = (AreaHdText.Source, InterfaceHd.Pack, InterfaceHd.Enabled);
        var pixel = ImageTexture.CreateFromImage(Image.CreateEmpty(4, 4, false, Image.Format.Rgba8));
        var root = new Control { Size = new(800, 600) };
        host.AddChild(root);
        try
        {
            InterfaceHd.Configure(null, false);
            AreaHdText.Source = new FlatHdText();
            var book = new AreaLogbookArtView();
            var box = new AreaDialogBoxView();
            var hint = new AreaArtTextBlock();
            var reading = new AreaReadingArtView();
            var dialog = new AreaConversationPanel();
            foreach (var node in new Node[] { book, box, hint, reading, dialog }) root.AddChild(node);
            book.SetArt(new Dictionary<int, Texture2D[]>(), fonts);
            book.Render(new(AreaLogbookTab.Rumors, [new(1, 0, "January 1", null, text, AreaLogbookStyle.Plain)], false, null));
            box.SetArt(new(pixel, new[] { AreaDialogBoxLayout.AcceptArt, AreaDialogBoxLayout.CancelArt }.ToDictionary(art => art, _ => (IReadOnlyList<Texture2D>)[pixel, pixel, pixel]), face, 15));
            box.Show(text, AreaDialogBoxKind.YesNo, (100, 100));
            hint.Set([new(face, 15, AreaTextFontLayout.Block(face.Font, 15, text + "\n" + text).Placement.Lines, 0, 0, (255, 255, 255))]);
            reading.SetArt(new Dictionary<int, Texture2D[]> { [1] = [pixel] }, new Dictionary<int, AreaArtFontFace> { [AreaReadingArtLayout.NoteFont] = face });
            var document = new AreaReadingArtDocument(Arcanum.Data.Written.WrittenSubtype.Book, 1, false, [], [new(text, 0, false)], [], text);
            reading.Render(new(document.Subtype, 1, [], "", "", 0, 1, null, null, Art: document));
            dialog.SetFonts(fonts);
            dialog.Open("Virgil", null, text);
            dialog.AddReplyRow("Reply1", text, false, () => { });
            var reply = root.FindChildren("*", owned: false).OfType<AreaArtParagraph>().Last(paragraph => paragraph.Text.Contains(text) && paragraph.Items.Count > 0);
            await Frames(2);
            (string Name, Func<IReadOnlyList<(int X, AreaArtGlyph Glyph)>> Line)[] shown =
            [
                ("the logbook", () => book._wrapped[0][0]), ("the message box", () => box._lines[0]), ("a hint", () => hint.Items[0].Lines[1].Glyphs),
                ("a book's page", () => reading.LinesForSelfTest()[0].Glyphs), ("a dialog's paragraph", () => reply.Items[0].Lines[0].Glyphs),
            ];
            foreach (var on in new[] { false, true, false })
            {
                InterfaceHd.Configure(null, on);
                await Frames(2);
                foreach (var (name, line) in shown)
                {
                    var glyphs = line();
                    Require(glyphs.Count > 5, name + " shows its text");
                    Require(glyphs.All(placed => placed.Glyph.AdvanceFine >= 0 == on), $"{name} has the glyphs of the look with HD {(on ? "on" : "off")}");
                    Require(glyphs.Select(placed => placed.X * AreaArtGlyph.Fine + placed.Glyph.Sub).SequenceEqual(face.Font.Layout(AreaArtGlyphs.TextOf(glyphs)).Select(placed => placed.X * AreaArtGlyph.Fine + placed.Glyph.Sub)),
                        $"{name} is laid out with these glyphs' own widths (HD {(on ? "on" : "off")})");
                }
            }
        }
        finally
        {
            root.QueueFree();
            AreaHdText.Source = source;
            InterfaceHd.Configure(pack, enabled);
        }
        GD.Print("ARC-UI-4339 self-test PASS kept texts follow the HD switch");
        async Task Frames(int count) { for (var i = 0; i < count; i++) await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame); }
    }
}
