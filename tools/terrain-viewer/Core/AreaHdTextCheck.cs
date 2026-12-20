using Arcanum.Presentation;
using Arcanum.Presentation.Hud;

namespace Arcanum.TerrainViewer.Core;

/// <summary>ARC-UI-4283 (AC4): what the layout check found for one role's texts in one rectangle, the original font beside the HD text font. A text <em>leaves its rectangle</em> when its wrap is not complete (a word wider than the rectangle),
/// when it takes more lines than the rectangle holds, or when a line's right end passes the width; a line's first glyph reaching left of the rectangle is an overhang.</summary>
public sealed record AreaHdTextRoleReport(string Role, int Width, int Rows, int Texts, int OriginalLeaving, int Leaving, int NewlyLeaving, int NoLongerLeaving, int OriginalLines, int Lines,
    int Overhangs, int WidestLine, int InkOver, double InkOverMax, int Squeezed, double MinScale, IReadOnlyList<string> Samples);

/// <summary>ARC-UI-4283 (AC4): lays texts out in a rectangle with the original font and with the HD text font and reports what leaves it. Godot-free: the fonts are <see cref="AreaArtFont"/>s, and the HD one gets its advances from
/// <see cref="AreaHdText.Source"/>.</summary>
public static class AreaHdTextCheck
{
    /// <summary>ARC-UI-4340: how a role breaks a text into lines with a font: the lines (each with its glyphs placed from its own left) and whether the whole text was placed. The roles pass the code their window uses.</summary>
    public delegate (IReadOnlyList<IReadOnlyList<(int X, AreaArtGlyph Glyph)>> Lines, bool Complete) LineLayout(AreaArtFont font, string text);

    /// <summary>The premade browser's wrap (the dialog replies, the logbook's and the schematic's texts).</summary>
    public static (IReadOnlyList<IReadOnlyList<(int X, AreaArtGlyph Glyph)>> Lines, bool Complete) WrapLayout(AreaArtFont font, string text, int width)
    {
        var lines = AreaPremadeBrowserArtLayout.Wrap(font, text, width, out var complete);
        return (lines, complete);
    }

    /// <summary>ARC-UI-4340: the message window's body text as the window places it, <see cref="AreaTextFontLayout.Place"/> in a rectangle of <paramref name="width"/> × <paramref name="height"/>; the text is complete when it fits.</summary>
    public static LineLayout MessageLayout(int lineHeight, int width, int height) => (font, text) =>
    {
        var placed = AreaTextFontLayout.Place(font, lineHeight, (0, 0, width, height), text);
        return (placed.Lines.Select(line => line.Glyphs).ToArray(), placed.Fits);
    };

    /// <summary>ARC-UI-4340: a text bubble's lines as the layer breaks them, <see cref="TextBubbleRules.Layout"/> with the original's glyph widths for both fonts, and draws them, each line laid out in
    /// the box (<see cref="TextBubbleRules.BoxSize"/>, the HD line squeezed into it); complete when no word was cut away (lines past the box height) and no line is wider than the box in the original's metrics.</summary>
    public static LineLayout BubbleLayout(int lineHeight) => (font, text) =>
    {
        var layout = TextBubbleRules.Layout(text, lineHeight, line => font.Measure(line, true).Width);
        var kept = layout.Lines.SelectMany(line => line.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries)).Count();
        var all = text.Split([' ', '\n'], StringSplitOptions.RemoveEmptyEntries).Length;
        var complete = kept == all && layout.Lines.All(line => font.Measure(line.Text, true).Width <= TextBubbleRules.BoxSize);
        return (layout.Lines.Select(line => font.Layout(line.Text, TextBubbleRules.BoxSize)).ToArray(), complete);
    };

    /// <summary>One text laid out in <paramref name="width"/> with <paramref name="font"/>: its lines, whether it leaves the rectangle (<paramref name="rows"/> 0: no height limit), the widest line's right end and whether a line starts left of it.</summary>
    public static (int Lines, bool Leaves, int Widest, bool Overhang, double InkOver, int Squeezed, double MinScale) Layout(AreaArtFont font, string text, int width, int rows) =>
        Layout(font, text, width, rows, (f, t) => WrapLayout(f, t, width));

    /// <summary>The same with the lines of <paramref name="layout"/> (ARC-UI-4340: the code the role's window uses).</summary>
    public static (int Lines, bool Leaves, int Widest, bool Overhang, double InkOver, int Squeezed, double MinScale) Layout(AreaArtFont font, string text, int width, int rows, LineLayout layout)
    {
        ArgumentNullException.ThrowIfNull(font);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(layout);
        var (lines, complete) = layout(font, text);
        var (widest, pen, ink) = (0, 0, 0);
        var overhang = false;
        var (squeezed, minScale) = (0, 1.0);
        foreach (var line in lines)
        {
            if (line.Count == 0) continue;
            // The break rule (0x535C40) lets a space that passes the width end its line, and a space draws nothing: the line's extent is its last glyph that is not one.
            var last = line.LastOrDefault(placed => placed.Glyph.Frame != ' ' - AreaArtFont.FirstFrameCharacter);
            if (last.Glyph.Frame != 0 || last.Glyph.Width != 0)
            {
                // The line's natural pen position of that glyph (the sum of the advances before it) against where it was laid: the fit scale.
                var natural = 0;
                for (var k = 0; k < line.Count; k++) { if (line[k].Glyph.Frame == last.Glyph.Frame && line[k].X == last.X) break; natural += line[k].Glyph.AdvanceU; }
                var laid = last.X * AreaArtGlyph.Fine + last.Glyph.Sub;
                if (natural > 0 && laid < natural - 1) { squeezed++; minScale = Math.Min(minScale, laid / (double)natural); }
                widest = Math.Max(widest, last.Glyph.RightU(last.X));
                pen = Math.Max(pen, last.X * AreaArtGlyph.Fine + last.Glyph.Sub + last.Glyph.AdvanceU);
                ink = Math.Max(ink, widest);
            }
            if (line[0].X + line[0].Glyph.OffsetX < 0) overhang = true;
        }
        return (lines.Count, !complete || rows > 0 && lines.Count > rows || pen > width * AreaArtGlyph.Fine, (pen + AreaArtGlyph.Fine - 1) / AreaArtGlyph.Fine, overhang,
            Math.Max(0, ink - width * AreaArtGlyph.Fine) / (double)AreaArtGlyph.Fine, squeezed, minScale);
    }

    /// <summary>The report for <paramref name="texts"/> in a rectangle <paramref name="width"/> wide that holds <paramref name="rows"/> lines (0: any number); at most <paramref name="samples"/> texts that newly leave it are named.</summary>
    public static AreaHdTextRoleReport Role(string role, IEnumerable<string> texts, AreaArtFont original, AreaArtFont hd, int width, int rows, int samples = 5) =>
        Role(role, texts, original, hd, width, rows, (f, t) => WrapLayout(f, t, width), samples);

    /// <summary>The report with the lines of <paramref name="layout"/> (ARC-UI-4340).</summary>
    public static AreaHdTextRoleReport Role(string role, IEnumerable<string> texts, AreaArtFont original, AreaArtFont hd, int width, int rows, LineLayout layout, int samples = 5)
    {
        ArgumentNullException.ThrowIfNull(texts);
        int count = 0, originalLeaving = 0, leaving = 0, newly = 0, no = 0, originalLines = 0, lines = 0, overhangs = 0, widest = 0, inkOver = 0, squeezed = 0;
        var inkOverMax = 0.0;
        var minScale = 1.0;
        var named = new List<string>();
        foreach (var text in texts)
        {
            if (string.IsNullOrEmpty(text)) continue;
            count++;
            var before = Layout(original, text, width, rows, layout);
            var after = Layout(hd, text, width, rows, layout);
            originalLines += before.Lines; lines += after.Lines;
            if (before.Leaves) originalLeaving++;
            if (after.Leaves) leaving++;
            if (!before.Leaves && after.Leaves)
            {
                newly++;
                if (named.Count < samples) named.Add($"{(text.Length > 60 ? text[..60] + "..." : text)} [{before.Lines}->{after.Lines} lines, widest {after.Widest}/{width}]");
            }
            if (before.Leaves && !after.Leaves) no++;
            if (after.Overhang) overhangs++;
            if (after.InkOver > 0) { inkOver++; inkOverMax = Math.Max(inkOverMax, after.InkOver); }
            widest = Math.Max(widest, after.Widest);
            squeezed += after.Squeezed; minScale = Math.Min(minScale, after.MinScale);
        }
        return new(role, width, rows, count, originalLeaving, leaving, newly, no, originalLines, lines, overhangs, widest, inkOver, Math.Round(inkOverMax, 2), squeezed, Math.Round(minScale, 3), named);
    }
}
