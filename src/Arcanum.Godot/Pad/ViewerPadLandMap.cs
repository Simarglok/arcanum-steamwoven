using Arcanum.Presentation;
using Arcanum.Presentation.Pad;
using Arcanum.Simulation.Travel;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>What <see cref="ViewerPadLandMap"/> asks of the client.</summary>
internal interface IViewerPadLandMapHost
{
    AreaWorldMap? LandMap { get; }
    bool LandMapTeleports { get; }
    /// <summary>What the map window itself wrote about the last order; null when nothing.</summary>
    string? LandMapNote { get; }
    /// <summary>The window of the original's map; null before it opened first.</summary>
    AreaWorldMapPanel? LandMapWindow { get; }
    void ChooseLandMapPlace(int area);
    void AddLandMapPoint(WorldMapPixel pixel);
    void RemoveLandMapPoint(int index);
    void TravelLandMap();
}

/// <summary>The map of the land for the pad. Every order goes the way of a click on the original's window, which stands back while the pad draws the map.</summary>
internal sealed class ViewerPadLandMap(IViewerPadLandMapHost client, Func<AreaMessageLog> log, Func<string, double, bool, double> measure) : IPadLandMapPort
{
    public AreaWorldMap? Map => client.LandMap;
    public bool Teleports => client.LandMapTeleports;
    public string? ChoosePlace(int area) => Told(() => client.ChooseLandMapPlace(area));
    public string? AddPoint(WorldMapPixel pixel) => Told(() => client.AddLandMapPoint(pixel));
    public string? RemovePoint(int index) => Told(() => client.RemoveLandMapPoint(index));
    public string? Travel() => Told(client.TravelLandMap);
    public double Measure(string text, double size, bool heavy) => measure(text, size, heavy);

    // The game's own message where it posts one, else what its window wrote.
    private string? Told(Action order)
    {
        var before = log().LastPosted;
        order();
        return log().LastPosted is { } told && !ReferenceEquals(told, before) ? told.Title : client.LandMapNote;
    }

    /// <summary>The original's window leaves the pictures of the land to the pad's canvas, or takes them back.</summary>
    public void StandBack(bool on) { if (client.LandMapWindow is { } window) window.ArtView.StandsBack = on; }

    // The tiles whose changes the canvas hears: a worker's sharper copy is drawn when it is ready, though no mark changed.
    private readonly HashSet<HdInterfaceTexture> _watched = [];

    /// <summary>Draws a part of the original's map, HD where that is on, into a box of whole pixels of the canvas. Before its pictures are read there is nothing to draw.</summary>
    /// <param name="scale">Pixels of the screen for one of the map.</param>
    public void Draw(CanvasItem canvas, Rect2 box, PadBox source, double scale)
    {
        if (client.LandMapWindow?.ArtView._look is not { } look) return;
        const int side = AreaWorldMapArtLayout.TileSize;
        // Both edges of a tile fall on whole pixels, which its neighbour shares, so no gap shows between them.
        float X(double x) => box.Position.X + (float)Math.Round((x - source.X) * scale);
        float Y(double y) => box.Position.Y + (float)Math.Round((y - source.Y) * scale);
        for (var row = (int)(source.Y / side); row < AreaWorldMapArtLayout.TileRows && row * side < source.Bottom; row++)
            for (var column = (int)(source.X / side); column < AreaWorldMapArtLayout.TileColumns && column * side < source.Right; column++)
            {
                var tile = look.Tiles[row * AreaWorldMapArtLayout.TileColumns + column];
                if (tile is HdInterfaceTexture hd)
                {
                    hd.ScaleSource = () => (float)scale;
                    if (_watched.Add(hd)) hd.Changed += () => { if (GodotObject.IsInstanceValid(canvas)) canvas.QueueRedraw(); };
                }
                var (from, to) = (new Vector2(X(column * side), Y(row * side)), new Vector2(X((column + 1) * side), Y((row + 1) * side)));
                var whole = new Rect2(from, to - from);
                var seen = whole.Intersection(box);
                if (seen.Size.X <= 0 || seen.Size.Y <= 0) continue;
                var part = new Vector2(side / whole.Size.X, side / whole.Size.Y);
                canvas.DrawTextureRectRegion(tile, seen, new((seen.Position - from) * part, seen.Size * part));
            }
    }
}
