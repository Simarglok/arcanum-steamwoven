using Arcanum.Presentation;

namespace Arcanum.TerrainViewer.Core;

/// <summary>ARC-UI-4283 (AC4): what the layout check found for one role's texts in one rectangle, the original font beside the HD text font. A text <em>leaves its rectangle</em> when its wrap is not complete (a word wider than the rectangle),
/// when it takes more lines than the rectangle holds, or when a line's right end passes the width; a line's first glyph reaching left of the rectangle is an overhang.</summary>
public sealed record AreaHdTextRoleReport(string Role, int Width, int Rows, int Texts, int OriginalLeaving, int Leaving, int NewlyLeaving, int NoLongerLeaving, int OriginalLines, int Lines,
    int Overhangs, int WidestLine, int InkOver, double InkOverMax, int Squeezed, double MinScale, IReadOnlyList<string> Samples);

/// <summary>ARC-UI-4283 (AC4): lays texts out in a rectangle with the original font and with the HD text font and reports what leaves it. Godot-free: the fonts are <see cref="AreaArtFont"/>s, and the HD one gets its advances from
/// <see cref="AreaHdText.Source"/>.</summary>
public static class AreaHdTextCheck
{
    /// <summary>One text laid out in <paramref name="width"/> with <paramref name="font"/>: its lines, whether it leaves the rectangle (<paramref name="rows"/> 0: no height limit), the widest line's right end and whether a line starts left of it.</summary>
    public static (int Lines, bool Leaves, int Widest, bool Overhang, double InkOver, int Squeezed, double MinScale) Layout(AreaArtFont font, string text, int width, int rows)
    {
        ArgumentNullException.ThrowIfNull(font);
        ArgumentNullException.ThrowIfNull(text);
        var lines = AreaPremadeBrowserArtLayout.Wrap(font, text, width, out var complete);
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
    public static AreaHdTextRoleReport Role(string role, IEnumerable<string> texts, AreaArtFont original, AreaArtFont hd, int width, int rows, int samples = 5)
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
            var before = Layout(original, text, width, rows);
            var after = Layout(hd, text, width, rows);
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
