using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>The shapes of the empty places of the body for the pad's canvas: the window's own covers without the ground and the lines of cells that are painted into them.</summary>
internal sealed class ViewerPadShapes
{
    // Darker than Ground nothing is seen, from Full on all of it. The lines are bluish, the shapes are grey.
    private const int Ground = 9, Full = 30, Bluish = 4, Near = 8;
    private readonly Dictionary<int, (Texture2D Cover, Texture2D Shape)> _shapes = [];

    /// <param name="art">The number of the cover (<see cref="AreaInventoryArtLayout.Covers"/>).</param>
    public Texture2D? Of(AreaInventoryArtLook? look, int art)
    {
        // The one of the HD interface, else the original's.
        if ((AreaKitFixtures.Layer(SteamwovenKitTable.SlotCovers[art])?.Texture ?? look?.Art.GetValueOrDefault(art)) is not { } cover) return null;
        if (_shapes.TryGetValue(art, out var known) && ReferenceEquals(known.Cover, cover)) return known.Shape;
        var shape = InterfaceHd.LegacyImage(cover) is { } image ? ImageTexture.CreateFromImage(Alone(image)) : cover;
        _shapes[art] = (cover, shape);
        return shape;
    }

    private static Image Alone(Image image)
    {
        if (image.IsCompressed()) image.Decompress();
        image.ClearMipmaps(); image.Convert(Image.Format.Rgba8);
        var (wide, high, from) = (image.GetWidth(), image.GetHeight(), image.GetData());
        var to = (byte[])from.Clone();
        bool Line(int at) => from[at + 2] - from[at] >= Bluish;
        for (var y = 0; y < high; y++)
            for (var x = 0; x < wide; x++)
            {
                var (at, source) = ((y * wide + x) * 4, (y * wide + x) * 4);
                // Under a line lies what is nearest beside it.
                for (var far = 1; Line(source) && far <= Near; far++)
                    foreach (var (i, j) in new[] { (x - far, y), (x + far, y), (x, y - far), (x, y + far), (x - far, y - far), (x + far, y + far) })
                        if (i >= 0 && j >= 0 && i < wide && j < high && !Line((j * wide + i) * 4)) { source = (j * wide + i) * 4; break; }
                var light = Line(source) ? 0 : from[source + 1];
                for (var i = 0; i < 3; i++) to[at + i] = from[source + i];
                to[at + 3] = (byte)(from[source + 3] * Math.Clamp(light - Ground, 0, Full - Ground) / (Full - Ground));
            }
        return Image.CreateFromData(wide, high, false, Image.Format.Rgba8, to);
    }
}
