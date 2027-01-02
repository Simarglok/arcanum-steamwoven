using Arcanum.Presentation.Pad;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>The pictures of the character's page that are neither of the kit nor of a thing: who the sheet is of, the signs of magick and technology (<see cref="PadAptitude"/>), and the drawing of a schematic.</summary>
/// <param name="button">The picture of an interface art by its number.</param>
/// <param name="faces">Its own, so that a fight clears none of them.</param>
internal sealed class ViewerPadSheetPictures(ViewerScene scene, Func<int, Texture2D?> button, ViewerPadFaces faces, ViewerPadDrawings drawings)
{
    // The signs are drawn no larger than this at 1920 × 1080.
    private const int SignUnits = 60;
    // The page asks for its portrait every frame; after so many seconds without that it was away.
    private const double Away = .5;

    private readonly Dictionary<string, (object Of, int Pixels, Texture2D Made)> _signs = new(StringComparer.Ordinal);
    private object? _game;
    private string? _face;
    private double _shown;

    /// <summary>Null for the name of another picture, and while there is none.</summary>
    public Texture2D? Picture(string name, double now, double scale)
    {
        if (PadFaces.Read(name) is not null)
        {
            object? game = scene.Session is { } session ? ObjectMark.Of(session) : null;
            // A picture painted from a body shows what it wears: another sheet, or the same one opened again, paints it anew.
            if (!Equals(game, _game) || name != _face || Math.Abs(now - _shown) > Away) { faces.Clear(); (_game, _face) = (game, name); }
            _shown = now;
            faces.Step(now, scale);
            return faces.Picture(name);
        }
        if (drawings.Picture(name, scale) is { } drawing) return drawing;
        if (PadAptitude.ArtOf(name) is not { } art || button(art) is not { } plate) return null;
        var (pixels, source) = (Math.Max(1, (int)Math.Round(SignUnits * scale)), (plate as HdInterfaceTexture)?.DrawnSource() ?? plate);
        if (_signs.TryGetValue(name, out var known) && ReferenceEquals(known.Of, source) && known.Pixels == pixels) return known.Made;
        if (PixelsOf(plate) is not { } seen || PadAptitude.Cut(name, seen.Rgba, seen.Width, seen.Height, pixels) is not { } cut) return null;
        using HeldImage image = Image.CreateFromData(pixels, pixels, false, Image.Format.Rgba8, cut);
        var made = ImageTexture.CreateFromImage(image);
        _signs[name] = (source, pixels, made);
        return made;
    }

    internal static (byte[] Rgba, int Width, int Height)? PixelsOf(Texture2D button)
    {
        if (button is HdInterfaceTexture own) return own.DrawnPixels();
        if (button.GetImage() is not { } read) return null;
        using HeldImage image = read;
        if (image.Value.IsCompressed()) image.Value.Decompress();
        image.Value.Convert(Image.Format.Rgba8);
        return (image.Value.GetData(), image.Value.GetWidth(), image.Value.GetHeight());
    }
}
