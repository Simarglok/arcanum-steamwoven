using System.Globalization;
using Arcanum.Presentation.Pad;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// Draws stamps, small pictures that are made once for the size they are seen at, over a soft shadow and lines. Each tick, dash, sign or frond of the marks of a fight is one.
/// </summary>
internal sealed partial class PadFightStamps : Node2D
{
    // A picture is made larger than it is seen, as a tick may lie at any angle.
    private const double Finer = 2, Coarsest = .5, Finest = 8;
    // Made for the last look and size; a theme needs fewer than this.
    private const int MostMade = 128;
    private readonly Dictionary<PadFightGlyph, ImageTexture> _made = [];
    private string _look = string.Empty;
    private double _detail;
    private IReadOnlyList<PadFightStamp> _stamps = [];
    private IReadOnlyList<PadFightStroke> _lines = [];
    private PadFightShade? _shade;

    public PadFightStamps() => TextureFilter = TextureFilterEnum.Linear;

    /// <summary>True when the pictures are to be made anew: for another look, or for another number of pixels of the screen for a unit.</summary>
    public bool Sharpen(string look, double detail)
    {
        // Steps of a quarter, so that a zoom that glides does not make them in every frame.
        var step = Math.Clamp(Math.Ceiling(detail * 4) / 4, Coarsest, Finest);
        if (_look == look && _detail == step) return false;
        (_look, _detail) = (look, step);
        Forget();
        QueueRedraw();
        return true;
    }

    public void Show(IReadOnlyList<PadFightStamp> stamps, PadFightShade? shade = null, IReadOnlyList<PadFightStroke>? lines = null)
    {
        (_stamps, _shade, _lines) = (stamps, shade, lines ?? []);
        QueueRedraw();
    }

    private void Forget()
    {
        foreach (var texture in _made.Values) texture.Dispose();
        _made.Clear();
    }

    public override void _Draw()
    {
        if (_made.Count > MostMade) Forget();
        if (_shade is { } shade) Strip(shade);
        foreach (var line in _lines)
            DrawPolyline([.. line.Line.Select(point => new Vector2((float)point.X, (float)point.Y))], Color.Color8(line.Colour.R, line.Colour.G, line.Colour.B) with { A = (float)line.Opacity }, (float)line.Width, true);
        foreach (var stamp in _stamps)
        {
            if (Picture(stamp.Glyph) is not { } picture) continue;
            DrawSetTransform(new((float)stamp.X, (float)stamp.Y), (float)stamp.Turn, Vector2.One * (float)stamp.Scale);
            var size = new Vector2((float)stamp.Glyph.Width, (float)stamp.Glyph.Height);
            DrawTextureRect(picture, new(-size / 2, size), false, new(1, 1, 1, (float)stamp.Opacity));
        }
    }

    // Four rows of points along the line: outside, where the shadow is whole, and the same on the other side. One strip, so that no part of it lies over another.
    private void Strip(PadFightShade shade)
    {
        var line = shade.Line.Select(point => new Vector2((float)point.X, (float)point.Y)).ToArray();
        if (line.Length < 2) return;
        float[] rows = [(float)(shade.Width + shade.Soft) / 2, (float)(shade.Width - shade.Soft) / 2, (float)(shade.Soft - shade.Width) / 2, (float)-(shade.Width + shade.Soft) / 2];
        var (points, inks, indices) = (new Vector2[4 * line.Length], new Color[4 * line.Length], new List<int>());
        var ink = Color.Color8(shade.Colour.R, shade.Colour.G, shade.Colour.B);
        for (var i = 0; i < line.Length; i++)
        {
            var (before, after) = (i > 0 ? (line[i] - line[i - 1]).Normalized() : default, i < line.Length - 1 ? (line[i + 1] - line[i]).Normalized() : default);
            var aside = (before + after).Normalized().Orthogonal();
            for (var row = 0; row < 4; row++)
            {
                points[4 * i + row] = line[i] + aside * rows[row];
                inks[4 * i + row] = ink with { A = row is 1 or 2 && i > 0 && i < line.Length - 1 ? (float)shade.Opacity : 0 };
                if (i > 0 && row > 0) { var at = 4 * i + row; indices.AddRange([at - 5, at - 4, at, at - 5, at, at - 1]); }
            }
        }
        RenderingServer.CanvasItemAddTriangleArray(GetCanvasItem(), [.. indices], points, inks);
    }

    private ImageTexture? Picture(PadFightGlyph glyph)
    {
        if (_made.TryGetValue(glyph, out var made)) return made;
        using HeldImage image = new Image();
        if (image.Value.LoadSvgFromString(glyph.Svg, (float)(_detail * Finer)) is var error && error != Error.Ok)
        {
            GD.PushError(string.Create(CultureInfo.InvariantCulture, $"A mark of the fight is not drawn ({error})."));
            return null;
        }
        return _made[glyph] = ImageTexture.CreateFromImage(image);
    }
}
