using System.Diagnostics;
using Arcanum.Data.Hd;
using Arcanum.Presentation.Pad;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// The parts of the kit as textures at the size of the window, so that a pixel of a part is a pixel of the screen. They are made once for a size and a theme, on a worker: the first ones and those of another theme are waited for, and while those for another size
/// are made the old ones are drawn larger or smaller. Needs no game and no page. Only the theme in use is held.
/// </summary>
internal sealed class PadKitPictures
{
    private const int MostTints = 16, TintedPixels = 128 * 128;

    /// <summary>A part brought to a size.</summary>
    internal sealed record Sized(PadPart Part, int Width, int Height, byte[] Rgba);
    private sealed record Made(string Theme, double Scale, PadKit? Kit, IReadOnlyList<Sized> Parts, double Milliseconds);

    private readonly Func<string, byte[]?> _read;
    private readonly Dictionary<string, (Texture2D Texture, Sized? Small)> _textures = new(StringComparer.Ordinal);
    private readonly Dictionary<(string Part, PadColour Tint), Texture2D> _tinted = [];
    private Task<Made>? _making;
    private (string Theme, double Scale) _asked;
    // The parts being made are those of another theme than the ones drawn.
    private bool _otherTheme;

    public PadKitPictures(Func<string, byte[]?>? read = null) => _read = read ?? PadKitFiles.Read;

    /// <summary>The kit whose parts can be drawn now; null: there is none, and everything is drawn plainly.</summary>
    public PadKit? Kit { get; private set; }

    /// <summary>How often textures were made: who drew with an earlier number draws again.</summary>
    public int Count { get; private set; }

    /// <summary>The bytes of the textures.</summary>
    internal long Bytes { get; private set; }

    /// <summary>The time the last ones took on the worker, and to hand them to the graphics card.</summary>
    internal (double Worker, double Upload) Milliseconds { get; private set; }

    /// <summary>Asks for the parts at so many pixels a unit, in the theme in use.</summary>
    /// <param name="ahead">Nothing is drawn with them yet, so the first ones are not waited for.</param>
    /// <returns><see cref="Count"/>.</returns>
    public int Fit(double scale, bool ahead = false)
    {
        var wanted = (PadKitFiles.Theme, scale);
        // Parts of another theme than the wanted one are no longer waited for.
        if (_asked != wanted && (_making is null || _asked.Theme != wanted.Theme))
        {
            (_otherTheme, _asked) = (Kit is { } drawn && drawn.Theme != wanted.Theme, wanted);
            _making = Task.Run(() => Make(wanted.Theme, scale));
        }
        // Without any yet the picture would be plain for a moment; and a theme the player chose is there in the next frame.
        if (_making is { } making && (making.IsCompleted || (Count == 0 || _otherTheme) && !ahead)) { _making = null; Take(Result(making)); }
        return Count;
    }

    // Whatever went wrong on the worker, the pad is drawn plainly and goes on.
    private Made Result(Task<Made> making)
    {
        try { return making.GetAwaiter().GetResult(); }
        catch (Exception error) { GD.PushWarning($"the gamepad's kit was not made: {error.Message}"); return new(_asked.Theme, _asked.Scale, null, [], 0); }
    }

    private Made Make(string theme, double scale)
    {
        var started = Stopwatch.GetTimestamp();
        var kit = PadKit.Read(theme, _read, GD.PushWarning);
        var parts = new System.Collections.Concurrent.ConcurrentBag<Sized>();
        if (kit is not null) Parallel.ForEach(kit.Parts, part => { if (At(kit, part, scale) is { } sized) parts.Add(sized); });
        return new(theme, scale, kit, [.. parts], Stopwatch.GetElapsedTime(started).TotalMilliseconds);
    }

    /// <summary>The part at so many pixels a unit; null, and told, when its picture cannot be read. Any thread may ask.</summary>
    internal static Sized? At(PadKit kit, PadPart part, double scale)
    {
        if (kit.Picture(part) is not { } png) return null;
        if (HdPng.Decode(png, 4L * PadPart.Master * PadPart.Master * 1024 * 1024).Image is not { } image) { kit.Lose(part.Name, "its picture was not read"); return null; }
        var (wide, high) = (PadPartPieces.Size(part.Width, scale), PadPartPieces.Size(part.Height, scale));
        return new(part, wide, high, PadPartSize.Brought(image.Rgba, image.Width, image.Height, wide, high));
    }

    private void Take(Made made)
    {
        var started = Stopwatch.GetTimestamp();
        _textures.Clear(); _tinted.Clear();
        (Kit, Bytes) = (made.Kit, 0);
        foreach (var part in made.Parts)
        {
            _textures[part.Part.Name] = (Texture(part, part.Rgba), part.Width * part.Height <= TintedPixels ? part : null);
            Bytes += part.Rgba.Length;
        }
        Count++;
        Milliseconds = (made.Milliseconds, Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        GD.Print($"ARC-GPAD-7027 pad kit theme={made.Theme} parts={_textures.Count} scale={made.Scale:0.###} made={Milliseconds.Worker:0} ms upload={Milliseconds.Upload:0.0} ms textures={Bytes / 1048576d:0.0} MB");
    }

    internal static ImageTexture Texture(Sized part, byte[] rgba) => ImageTexture.CreateFromImage(Image.CreateFromData(part.Width, part.Height, false, Image.Format.Rgba8, rgba));

    /// <summary>Draws the part of a mark over its place.</summary>
    /// <param name="strength">1: as it is, less: the more see-through.</param>
    public void Draw(CanvasItem canvas, PadMark mark, Rect2 place, Rect2? seen, double scale, float strength = 1)
    {
        if (mark.Part is not { } part || !_textures.TryGetValue(part.Name, out var kept)) return;
        var texture = kept.Texture;
        if (mark.Colour != PadPicture.White && kept.Small is { } small && !_tinted.TryGetValue((part.Name, mark.Colour), out texture!))
        {
            if (_tinted.Count >= MostTints) _tinted.Clear();
            _tinted[(part.Name, mark.Colour)] = texture = Texture(small, PadPartSize.Tinted(small.Rgba, mark.Colour));
        }
        static PadBox Box(Rect2 rect) => new(rect.Position.X, rect.Position.Y, rect.Size.X, rect.Size.Y);
        static Rect2 Rect(PadBox box) => new((float)box.X, (float)box.Y, (float)box.Width, (float)box.Height);
        var (box, shown) = (Box(place), seen is { } only ? Box(only) : (PadBox?)null);
        // A tinted part is a picture of its own.
        var hair = mark.Colour == PadPicture.White && Kit?.Hair(part.Name) is { } thin && PadHairlines.Fits(thin, box, scale) ? thin : null;
        if (hair is not null && mark.Ground is { } ground)
        {
            var line = hair.Pixels(scale);
            var (x, y, right, bottom) = (box.X + line, box.Y + line, box.Right - line, box.Bottom - line);
            if (shown is { } seenBox) (x, y, right, bottom) = (Math.Max(x, seenBox.X), Math.Max(y, seenBox.Y), Math.Min(right, seenBox.Right), Math.Min(bottom, seenBox.Bottom));
            if (right > x && bottom > y) canvas.DrawRect(Rect(new(x, y, right - x, bottom - y)), Color.Color8(ground.R, ground.G, ground.B));
        }
        else if (hair is null or { Own: > 0, Fade: 0 })
            foreach (var (from, to) in PadPartPieces.Lay(part, box, scale, texture.GetWidth(), texture.GetHeight(), shown, hair))
                canvas.DrawTextureRectRegion(texture, Rect(to), Rect(from), new Color(1, 1, 1, strength), clipUV: true);
        if (hair is null) return;
        Color Of(PadColour colour) => Color.Color8(colour.R, colour.G, colour.B, colour.A) with { A = colour.A / 255f * strength };
        foreach (var (at, top, bottom) in PadHairlines.Lay(hair, box, scale, shown))
        {
            var rect = Rect(at);
            if (top == bottom) { canvas.DrawRect(rect, Of(top)); continue; }
            canvas.DrawPolygon([rect.Position, new(rect.End.X, rect.Position.Y), rect.End, new(rect.Position.X, rect.End.Y)], [Of(top), Of(top), Of(bottom), Of(bottom)]);
        }
    }
}
