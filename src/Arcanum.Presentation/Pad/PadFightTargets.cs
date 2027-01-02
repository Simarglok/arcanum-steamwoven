using System.Globalization;

namespace Arcanum.Presentation.Pad;

/// <summary>Target 25: a tint, fine lines and a sheen inside the outline of the creature.</summary>
public sealed record PadFoilLook(PadFightMotion Motion, string Wash, double WashOpacity, PadFightHatch Hatch, PadFoilSheen Sheen, PadFoilGleam Gleam);
public sealed record PadFightHatch(double Step, double Width, double Opacity, string Colour = "");
/// <param name="Beast">How strong it is on a low creature.</param>
/// <param name="Stops">Place and opacity.</param>
public sealed record PadFoilSheen(string Colour, double Beast, double[][] Stops);
public sealed record PadFoilGleam(string Colour, double Opacity, double Width);

/// <summary>Target 26: a second, burnt shadow from the foot.</summary>
public sealed record PadBurntLook(PadFightMotion Motion, PadBurntLean Man, PadBurntLean Beast, double LengthFrom, string Burn, string Edge, double EdgeWidth, PadFightHatch Hatch, PadBurntFoot ClearFoot, PadBurntFoot ClearFootBeast);
public sealed record PadBurntLean(double Lean, double Flat);
/// <param name="From">The part of the ellipse that is wholly clear.</param>
public sealed record PadBurntFoot(double Rx, double Ry, double From);

/// <summary>Target 27: a small picture of the creature in the plate, and the creature itself lighter.</summary>
public sealed record PadTintypeLook(PadFightMotion Motion, double Brighter, PadTintypePicture Picture, string Light, double LightX, double LightY, double LightOpacity, double ChangeLight, string Back, double BackOpacity, double Sprite, double DevelopFrom);
public sealed record PadTintypePicture(double Width, double BoxWidth, double BoxHeight);

/// <summary>Target 28: the ground around the creature goes dark and it comes up in its own colours.</summary>
public sealed record PadDarkroomLook(PadFightMotion Motion, string Dark, double Outer, double Inner, string InnerColour, PadDarkOval Man, PadDarkOval Beast, double OverMarks, double Brighter, double DarkFrom);
/// <param name="Up">Its middle over the foot.</param>
public sealed record PadDarkOval(double Rx, double Ry, double InnerX, double InnerY, double Up);

/// <summary>Target 29: a blade from the plate to the foot of the creature.</summary>
public sealed record PadBladeLook(PadFightMotion Motion, double EnterBy, double ChangeBy, double Length, double Scale, double Angle, PadBladeTip Tip, double PlateGap, PadBladeShape Blade, PadBladeInPlate InPlate);
public sealed record PadBladeTip(double[] Man, double[] Beast);
public sealed record PadBladeInPlate(double Scale);
public sealed record PadBladeShape(string Edge, string Upper, double[] Groove, string Guard, string Stone, string StoneDark, PadBladeMetal Wood, PadBladeMetal Glass);
public sealed record PadBladeMetal(string Dark, string Steel, string Light, string Groove, string GripDark, string Grip, string Wire, string Guard, string GuardDark, string Pommel, string Shine);

/// <summary>
/// The shape of a creature as its own picture has it: the box of what is not clear, in units from its foot, y down. Everything a style needs of a creature comes from here and from the alpha itself, so it asks for no arms and no head.
/// </summary>
public sealed record PadFightFigure(double Left, double Top, double Right, double Bottom)
{
    // A picture with less than this in it shows nothing that could be marked.
    private const int LeastPixels = 40;
    private const double Least = 6, Most = 3;

    /// <summary>The man and the wolf the numbers of the table were made with.</summary>
    public static PadFightFigure Man { get; } = new(-15, -90, 16, 3);
    internal static PadFightFigure Beast { get; } = new(-17, -27, 19, 5);

    /// <summary>Wider than tall: it goes on four legs, crawls or is a heap.</summary>
    public bool Low => Width > Height;
    public double Width => Right - Left;
    public double Height => Bottom - Top;
    public double Half => Width / 2;
    public double Middle => (Left + Right) / 2;
    /// <summary>How high it stands over its foot.</summary>
    public double Tall => Math.Max(Least, -Top);
    private PadFightFigure Usual => Low ? Beast : Man;
    /// <summary>How many times wider it is than what the numbers were made with, for what lies around its foot.</summary>
    public double Grown => Math.Clamp(Width / Usual.Width, 1, Most);
    /// <summary>The same for its height, against a man's.</summary>
    public double Raised => Math.Clamp(Tall / Man.Tall, 1, Most);
    /// <summary>What it has over that on each side, and in height.</summary>
    public double Wider => Math.Max(0, Half - Usual.Half);
    public double Taller => Math.Max(0, Tall - Usual.Tall);

    /// <summary>The figure in a part of a picture; null when there is too little to see of it.</summary>
    /// <param name="rgba">The whole picture, <paramref name="stride"/> pixels wide.</param>
    /// <param name="foot">The foot in the part as it is drawn, turned over or not.</param>
    /// <param name="scale">Units for one pixel.</param>
    public static PadFightFigure? Of(ReadOnlySpan<byte> rgba, int stride, (int X, int Y, int Width, int Height) part, (bool X, bool Y) flip, (double X, double Y) foot, (double X, double Y) scale)
    {
        var (left, top, right, bottom, seen) = (int.MaxValue, int.MaxValue, -1, -1, 0);
        for (var y = 0; y < part.Height; y++)
            for (var x = 0; x < part.Width; x++)
                if (rgba[4 * ((part.Y + y) * stride + part.X + x) + 3] >= 128)
                {
                    seen++;
                    (left, top, right, bottom) = (Math.Min(left, x), Math.Min(top, y), Math.Max(right, x), Math.Max(bottom, y));
                }
        if (seen < LeastPixels) return null;
        if (flip.X) (left, right) = (part.Width - 1 - right, part.Width - 1 - left);
        if (flip.Y) (top, bottom) = (part.Height - 1 - bottom, part.Height - 1 - top);
        var figure = new PadFightFigure(left * scale.X - foot.X, top * scale.Y - foot.Y, (right + 1) * scale.X - foot.X, (bottom + 1) * scale.Y - foot.Y);
        return figure.Width < Least || figure.Height < Least ? null : figure;
    }
}

/// <summary>On which side of the creature the plate stands with the blade between them; in the plate when neither is free.</summary>
public enum PadBladeSide { InPlate, Right, Left }

/// <summary>The styles of the target: what is drawn for a creature, and the places that depend on its figure.</summary>
public static class PadFightTargets
{
    public const string Foil = "25", Burnt = "26", Tintype = "27", Darkroom = "28", Blade = "29";

    /// <summary>What a preview says of a creature without a usable picture.</summary>
    public const string NoPicture = "No usable picture of it: the blade points at its place";

    /// <summary>The style that is drawn for a creature, and what there is to say of it. The blade needs only a place, so it stands in where nothing can be taken from the picture.</summary>
    public static (string Style, string Says) Drawn(string style, PadFightFigure? figure) => figure is null && style != Blade ? (Blade, NoPicture) : (style, string.Empty);

    public static PadFightMotion MotionOf(PadFightTable table, string style)
    {
        ArgumentNullException.ThrowIfNull(table);
        return style switch { Burnt => table.Burnt.Motion, Tintype => table.Tintype.Motion, Darkroom => table.Darkroom.Motion, Blade => table.Blade.Motion, _ => table.Foil.Motion };
    }

    /// <summary>The two ovals of the darkness around a figure. A large one has as much dark ground beside it as a man has.</summary>
    public static PadDarkOval Oval(PadFightTable table, PadFightFigure figure)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(figure);
        var oval = figure.Low ? table.Darkroom.Beast : table.Darkroom.Man;
        var (wide, tall) = (figure.Wider, figure.Taller / 2);
        return new(oval.Rx + wide, oval.Ry + tall, oval.InnerX + wide, oval.InnerY + tall, oval.Up + tall);
    }

    /// <summary>How much of a mark of the ground, a friend or a leaf is left where the darkness over them is strongest.</summary>
    public static double LeftOfMarks(PadFightTable table)
    {
        ArgumentNullException.ThrowIfNull(table);
        return (1 - table.Darkroom.Outer * table.Darkroom.OverMarks) * (1 - table.Darkroom.Inner * table.Darkroom.OverMarks);
    }

    /// <summary>
    /// How much of the darkness is laid once more over a body before the target that is drawn so far itself (1: whole). What is seen through a faded wall lies in the darkness already, so the square:
    /// over a whole body it is all of it, over one that is hardly seen next to none.
    /// </summary>
    public static double MaskPart(double seen) => seen * seen;

    /// <summary>The same as <see cref="LeftOfMarks"/> for a mark that is seen through such a body.</summary>
    public static double LeftBehind(PadFightTable table, double seen) => LeftOfMarks(table) * (1 - (1 - LeftOfMarks(table)) * MaskPart(seen));

    /// <summary>The lean of the second shadow: its x and y for one unit of height.</summary>
    /// <param name="mirrored">Something stands close at its left.</param>
    public static (double X, double Y) Lean(PadFightTable table, PadFightFigure figure, double open, bool mirrored)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(figure);
        var (look, lean) = (table.Burnt, figure.Low ? table.Burnt.Beast : table.Burnt.Man);
        var length = look.LengthFrom + (1 - look.LengthFrom) * open;
        return (lean.Lean * length * (mirrored ? -1 : 1), lean.Flat * length);
    }

    /// <summary>What the second shadow covers when it lies there whole, in units from the foot. A plate leaves it free, from the first frame on, so it does not move while the shadow runs out.</summary>
    public static PadBox ShadowBox(PadFightTable table, PadFightFigure figure, bool mirrored)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(figure);
        var (x, y) = Lean(table, figure, 1, mirrored);
        var (left, right) = (figure.Left + Math.Min(figure.Top * x, figure.Bottom * x), figure.Right + Math.Max(figure.Top * x, figure.Bottom * x));
        var (top, bottom) = (Math.Min(figure.Top * y, figure.Bottom * y), Math.Max(figure.Top * y, figure.Bottom * y));
        var edge = table.Burnt.EdgeWidth;
        return new(left - edge, top - edge, right - left + 2 * edge, bottom - top + 2 * edge);
    }

    /// <summary>The blade at one side of a creature, in units from its foot: where its point and its hilt are, and its turn.</summary>
    /// <param name="figure">Null: nothing is known of it but its place.</param>
    public static (double X, double Y, double HiltX, double HiltY, double Turn) BladeAt(PadFightTable table, PadFightFigure? figure, bool right)
    {
        ArgumentNullException.ThrowIfNull(table);
        var look = table.Blade;
        var (tip, side, length) = (figure is { Low: true } ? look.Tip.Beast : look.Tip.Man, right ? 1 : -1, look.Length * look.Scale);
        var (x, y) = (side * (tip[0] + (figure?.Wider ?? 0)), tip[1]);
        return (x, y, x + side * length * Math.Cos(look.Angle), y - length * Math.Sin(look.Angle), right ? -look.Angle : Math.PI + look.Angle);
    }

    /// <summary>The blade as a stamp, its point where it is put.</summary>
    public static PadFightStamp BladeStamp(PadFightTable table, string theme, PadFightFigure? figure, bool right, PadFightPhase phase, double opacity)
    {
        ArgumentNullException.ThrowIfNull(table);
        var (look, at) = (table.Blade, BladeAt(table, figure, right));
        // While it opens or changes it comes out of the plate, which is a little along its own line.
        var back = (1 - phase.Open) * look.EnterBy + (1 - phase.Change) * look.ChangeBy;
        return new(BladeGlyph(table, theme), at.X + Math.Cos(at.Turn) * back, at.Y + Math.Sin(at.Turn) * back, at.Turn, look.Scale, opacity);
    }

    /// <summary>The blade with its point in the middle of the picture, or whole in a picture of its own for the plate.</summary>
    public static PadFightGlyph BladeGlyph(PadFightTable table, string theme, bool inPlate = false)
    {
        ArgumentNullException.ThrowIfNull(table);
        var shape = table.Blade.Blade;
        var metal = theme == PadThemes.Glass ? shape.Glass : shape.Wood;
        PadColour Ink(string name) => table.Colour(theme, name);
        static string Dot(double x, double y, double r) => string.Create(CultureInfo.InvariantCulture, $"M{x - r} {y}a{r} {r} 0 1 0 {2 * r} 0a{r} {r} 0 1 0 {-2 * r} 0Z");
        static string Across(double from, double to) => string.Create(CultureInfo.InvariantCulture, $"M{from} 0H{to}");
        var drawn = PadFightGlyph.Stroke(shape.Edge, Ink(metal.Dark), 3, 1) + PadFightGlyph.Fill(shape.Edge, Ink(metal.Steel)) + PadFightGlyph.Fill(shape.Upper, Ink(metal.Light))
            + PadFightGlyph.Stroke(Across(shape.Groove[0], shape.Groove[1]), Ink(metal.Groove), 1, 1) + PadFightGlyph.Stroke(Across(45, 61), Ink(metal.GripDark), 7, 1) + PadFightGlyph.Stroke(Across(45, 61), Ink(metal.Grip), 3.6, 1)
            + PadFightGlyph.Stroke("M50 -2L48 2M53 -2L51 2M56 -2L54 2", Ink(metal.Wire), 1.6, 1) + PadFightGlyph.Stroke(shape.Guard, Ink(metal.GuardDark), 3, 1) + PadFightGlyph.Fill(shape.Guard, Ink(metal.Guard))
            + PadFightGlyph.Fill(Dot(61, 0, 3), Ink(metal.Pommel)) + PadFightGlyph.Fill(Dot(60, -1, 1.6), Ink(metal.Shine)) + PadFightGlyph.Fill(Dot(45, 0, 3), Ink(shape.StoneDark)) + PadFightGlyph.Fill(Dot(45, -.5, 2), Ink(shape.Stone));
        // In the plate it hangs upright, so a narrow place is enough.
        return inPlate ? PadFightGlyph.Of(50, 56, $"<g transform=\"rotate(-60) scale({table.Blade.InPlate.Scale.ToString(CultureInfo.InvariantCulture)}) translate(-32 0)\">{drawn}</g>") : PadFightGlyph.Of(138, 26, drawn);
    }
}

/// <summary>The small picture of target 27: the creature lighter than it is in the world, over its own light silhouette and a soft glow.</summary>
public static class PadFightPortrait
{
    /// <summary>Its size in units.</summary>
    public const double Width = 50, Height = 56;

    /// <param name="sample">The colour of the creature at a place of its box, 0 to 1 from its upper left corner, as it is drawn.</param>
    /// <param name="finer">Pixels for one unit.</param>
    /// <returns>RGBA, not multiplied.</returns>
    public static byte[] Paint(PadFightTable table, string theme, PadFightFigure figure, Func<double, double, (double R, double G, double B, double A)> sample, PadFightPhase phase, int finer)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(figure);
        ArgumentNullException.ThrowIfNull(sample);
        var (look, wide, high) = (table.Tintype, (int)Width * finer, (int)Height * finer);
        var fit = Math.Min(look.Picture.BoxWidth / figure.Width, look.Picture.BoxHeight / figure.Height);
        var (light, back, ink) = (table.Colour(theme, look.Light), table.Colour(theme, look.Back), table.Colour(theme, "ink"));
        var (glow, undeveloped) = (Math.Min(1, look.LightOpacity * (1 + look.ChangeLight * (1 - phase.Change))), 1 - (look.DevelopFrom + (1 - look.DevelopFrom) * phase.Open));
        var pixels = new byte[4 * wide * high];
        for (var j = 0; j < high; j++)
            for (var i = 0; i < wide; i++)
            {
                var (x, y) = ((i + .5) / finer - Width / 2, (j + .5) / finer - Height / 2);
                var (r, g, b, a) = (0d, 0d, 0d, 0d);
                void Over(double red, double green, double blue, double part)
                {
                    var whole = part + a * (1 - part);
                    if (whole <= 0) return;
                    (r, g, b, a) = ((red * part + r * a * (1 - part)) / whole, (green * part + g * a * (1 - part)) / whole, (blue * part + b * a * (1 - part)) / whole, whole);
                }
                Over(light.R, light.G, light.B, glow * Math.Max(0, 1 - Math.Sqrt(x * x / (look.LightX * look.LightX) + y * y / (look.LightY * look.LightY))));
                var (u, v) = (x / (figure.Width * fit) + .5, y / (figure.Height * fit) + .5);
                if (u is >= 0 and < 1 && v is >= 0 and < 1 && sample(u, v) is { A: > 0 } seen)
                {
                    Over(back.R, back.G, back.B, seen.A * look.BackOpacity);
                    Over(seen.R * 255, seen.G * 255, seen.B * 255, seen.A * look.Sprite);
                    Over(ink.R, ink.G, ink.B, seen.A * undeveloped);
                }
                var at = 4 * (j * wide + i);
                (pixels[at], pixels[at + 1], pixels[at + 2], pixels[at + 3]) = ((byte)Math.Round(r), (byte)Math.Round(g), (byte)Math.Round(b), (byte)Math.Round(a * 255));
            }
        return pixels;
    }
}
