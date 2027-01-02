namespace Arcanum.Presentation.Pad;

/// <summary>
/// What code draws on the maps of the page Map, in the colours of the theme: the picture in its edge, the way, the marks of places, notes, points and people, the cursor, and the names, which are written on
/// the map itself over a soft light or dark place. Without the kit the same shapes stand there in plain colours.
/// </summary>
internal static class PadMapLook
{
    /// <summary>The roles of the marks: a point of the way, a note, somebody who follows the hero. A place has none.</summary>
    public const string Point = "map point", Note = "map note", Follower = "map follower";
    /// <summary>The roles of a name: dark on a light map, and light on a dark one.</summary>
    public const string Name = "map name", NameOnDark = "map name on dark";
    /// <summary>The free space beside a name.</summary>
    public const double NameSide = 4;
    private const double Soft = 10, Glow = 5, Dot = 6;

    public static bool IsName(PadElement element) => element.Role is Name or NameOnDark;

    private static (PadColour Accent, PadColour Bright, PadColour Ground, PadColour Frame, PadColour Text, PadColour Quiet) Colours(PadKit? kit) => kit is null
        ? (PadPicture.Light, PadPicture.Light, PadPicture.Dark, PadPicture.Light, PadPicture.Light, PadPicture.Dim)
        : (kit.Mark("ring", PadPicture.Light), kit.Ink("tab.marked"), kit.Mark("dial.ground", PadPicture.Dark), kit.Mark("dial.line", PadPicture.Border), kit.Ink("text"), kit.Ink("dim"));

    /// <summary>The ink of a name, and the light or dark it stands in.</summary>
    public static (PadColour Ink, PadColour Edge) NameColours(PadKit? kit, bool onDark) { var of = Colours(kit); return onDark ? (of.Text, of.Ground) : (of.Ground, of.Text); }

    private static PadBox Round(PadBox box, double size) => new(box.CentreX - size / 2, box.CentreY - size / 2, size, size);

    public static void Land(List<PadMark> marks, PadElement element, PadKit? kit)
    {
        marks.Add(new(PadMarkKind.Fill, element.Box, PadPicture.Dark));
        marks.Add(new(PadMarkKind.Land, element.Box, PadPicture.Light) { Source = element.Source });
        if (!PadDress.Lay(marks, kit, "cells", "", element.Box)) marks.Add(new(PadMarkKind.Frame, element.Box, PadPicture.Border, 2));
    }

    public static void Way(List<PadMark> marks, PadElement element, PadKit? kit)
    {
        var of = Colours(kit);
        marks.Add(new(PadMarkKind.Line, element.Box, of.Ground, 10));
        marks.Add(new(PadMarkKind.Line, element.Box, of.Accent, 5));
    }

    public static void Cursor(List<PadMark> marks, PadElement element, PadKit? kit)
    {
        var (of, box) = (Colours(kit), element.Box);
        var (x, y, half) = (box.CentreX, box.CentreY, box.Width / 2);
        foreach (var (colour, line) in new[] { (of.Ground, 7d), (of.Bright, 3d) })
        {
            marks.Add(new(PadMarkKind.Arc, Round(box, box.Width * .62), colour, line) { Sweep = 2 * Math.PI });
            foreach (var (a, b) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }) marks.Add(new(PadMarkKind.Line, new(x + a * half * .4, y + b * half * .4, a * half * .6, b * half * .6), colour, line));
        }
    }

    public static void Spot(List<PadMark> marks, PadElement element, PadMeasure measure, PadKit? kit)
    {
        var (of, box, chosen) = (Colours(kit), element.Box, element.Marked);
        // The hero and his people are wedges that point down at their places; everything else is round.
        if (element.Tail is not null)
        {
            marks.Add(new(PadMarkKind.Tail, new(box.X - 5, box.Y - 4, box.Width + 10, box.Height + 7), of.Ground));
            marks.Add(new(PadMarkKind.Tail, box, element.Role == Follower ? of.Quiet : of.Bright));
            return;
        }
        var point = element.Role == Point;
        marks.Add(new(PadMarkKind.Fill, box, chosen ? of.Accent : of.Ground, Radius: box.Width / 2));
        marks.Add(new(PadMarkKind.Frame, box, chosen ? of.Ground : point ? of.Accent : of.Frame, 3, Radius: box.Width / 2));
        if (element.Text.Length == 0) { if (!chosen) marks.Add(new(PadMarkKind.Fill, Round(box, Dot), of.Text, Radius: Dot / 2)); return; }
        var wide = measure(element.Text, element.TextSize, true);
        var ink = chosen ? of.Ground : element.Role == Note ? kit?.Of(PadPicture.Green) ?? PadPicture.Green : of.Text;
        marks.Add(new(PadMarkKind.Text, new(box.CentreX - wide / 2, box.CentreY - element.TextSize / 2, wide, element.TextSize), ink, element.TextSize, element.Text, true));
    }

    public static void Written(List<PadMark> marks, PadElement element, PadMeasure measure, PadKit? kit)
    {
        var (box, size, heavy) = (element.Box, element.TextSize, element.Heavy);
        var ((ink, edge), pitch) = (NameColours(kit, element.Role == NameOnDark), size * PadPicture.LinePitch);
        marks.Add(new(PadMarkKind.Fill, new(box.X, box.Y + 2, box.Width, box.Height - 4), edge with { A = 184 }, Radius: 8) { Soft = Soft });
        var lines = PadPicture.Lines(element.Text, box.Width - 2 * NameSide, size, heavy, Math.Max(1, (int)((box.Height - 2 * PadPicture.Margin + pitch - size) / pitch + .01)), measure);
        var y = box.CentreY - PadPicture.HeightOf(lines.Count, size) / 2;
        foreach (var line in lines)
        {
            var wide = measure(line, size, heavy);
            marks.Add(new(PadMarkKind.Text, new(box.CentreX - wide / 2, y, wide, size), ink, size, line, heavy) { Glow = (edge with { A = 150 }, Glow) });
            y += pitch;
        }
    }
}
