using Arcanum.Presentation;
using Arcanum.Presentation.Pad;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>The map of a town for the pad. Every order goes the way of a click on the original's window, which stands back while the pad draws the map.</summary>
internal sealed class ViewerPadTownMap(IViewerPadLandMapHost client, ViewerPadLandMap land) : ViewerPadMapNotes(client, AreaWorldMapKind.Town), IPadTownMapPort
{
    public PadTown? Town => View is { Kind: AreaWorldMapKind.Town, _town: { } show } view
        ? new(ObjectMark.Of(show), show.Plan.PictureWidth, show.Plan.PictureHeight, view.TownParty, show.Followers is { } followers ? AreaTownMapLayout.FollowerPixels(show.Plan.Info, followers()) : [], show.Waypoints.Items) : null;
    public string? AddPoint(long x, long y) => land.Posted(() => View?.ClickTown(x, y));
    public void RemovePoint(int index) => View?.RemoveTownPoint(index);
    public string? Walk() => land.Posted(() => View?.PressTravel());
    public void ShowLand() => View?.SetKind(AreaWorldMapKind.Map);

    // A method of its own: beside the locals of the drawing the canvas would share their closure, and the view would keep the town and its session.
    private static void Follow(AreaWorldMapArtView view, CanvasItem canvas) => view.PictureChanged = () => { if (GodotObject.IsInstanceValid(canvas)) canvas.QueueRedraw(); };

    /// <summary>Draws the open part of the page Map: the town's tiles, those not yet walked black or fading into it, else the land.</summary>
    /// <param name="scale">Pixels of the screen for one of the picture.</param>
    public void Draw(CanvasItem canvas, Rect2 box, PadBox source, double scale)
    {
        if (View is not { Kind: AreaWorldMapKind.Town, _town: { } town } view) { land.Draw(canvas, box, source, scale); return; }
        Follow(view, canvas);
        var (plan, columns, rows) = (town.Plan, town.Plan.Info.Columns, town.Plan.Info.Rows);
        view.TrimTownTextures();
        bool Revealed(int index) => town.CellRevealed(index) && view.TownFile(index);
        // Both edges of a tile fall on whole pixels, which its neighbour shares, so no gap shows between them.
        float X(double x) => box.Position.X + (float)Math.Round((x - source.X) * scale);
        float Y(double y) => box.Position.Y + (float)Math.Round((y - source.Y) * scale);
        for (var row = Math.Max(0, (int)(source.Y / plan.TileHeight)); row < rows && row * plan.TileHeight < source.Bottom; row++)
            for (var column = Math.Max(0, (int)(source.X / plan.TileWidth)); column < columns && column * plan.TileWidth < source.Right; column++)
            {
                var index = columns * row + column;
                var state = AreaTownMapLayout.State(plan.Entry.Whole, columns, rows, column, row, Revealed, out var corners);
                if (state == AreaTownMapTileState.Black || view.TownTexture(index) is not { } texture) continue;
                if (texture is HdInterfaceTexture hd) hd.ScaleSource = () => (float)scale;
                var from = new Vector2(X(column * plan.TileWidth), Y(row * plan.TileHeight));
                var whole = new Rect2(from, new Vector2(X((column + 1) * plan.TileWidth), Y((row + 1) * plan.TileHeight)) - from);
                var seen = whole.Intersection(box);
                if (seen.Size.X <= 0 || seen.Size.Y <= 0) continue;
                if (state == AreaTownMapTileState.Plain)
                {
                    var part = new Vector2(plan.TileWidth / whole.Size.X, plan.TileHeight / whole.Size.Y);
                    canvas.DrawTextureRectRegion(texture, seen, new((seen.Position - from) * part, seen.Size * part));
                    continue;
                }
                // As the original's window fades it: white at the corners beside walked tiles, black at the others, and what lies between them at the edge of the box.
                float Light(int bit) => (corners & bit) != 0 ? 1 : 0;
                Vector2[] at = [seen.Position, new(seen.End.X, seen.Position.Y), seen.End, new(seen.Position.X, seen.End.Y)];
                Vector2[] on = [.. at.Select(point => (point - from) / whole.Size)];
                Color[] ink = [.. on.Select(p => Mathf.Lerp(Mathf.Lerp(Light(8), Light(4), p.X), Mathf.Lerp(Light(1), Light(2), p.X), p.Y)).Select(light => new Color(light, light, light))];
                canvas.DrawPolygon(at, ink, on, texture is HdInterfaceTexture sharp ? sharp.DrawSource() : texture);
            }
    }
}
