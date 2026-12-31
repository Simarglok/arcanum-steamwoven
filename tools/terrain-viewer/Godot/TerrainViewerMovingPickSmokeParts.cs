using Arcanum.Data.Area;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerMovingPick.cs; the game names none of them.
public partial class ViewerToolsApp
{
    /// <summary>ARC-INPUT-1356 (smoke): over the opaque pixels of the body as the canvas draws it now, how many the pick answers for the body, for another object
    /// (drawn in front) and for nothing. A body that moves is picked where it is drawn at the frame the pointer is handled.</summary>
    private (int Opaque, int Picked, int Other, int None, Vector2? FirstNone) MovingPickCount(AreaObjectKey key, int step = 3)
    {
        if (_canvas?.AreaMovingDrawn?.FirstOrDefault(c => c.Identity == key) is not { } moving) return default;
        var drawn = _canvas.AreaPickedBody(moving);
        var transform = AreaDrawItem.RasterTransform(GetViewport()); var hud = _hud?.Rect; var frames = AreaFrames();
        var size = GetViewport().GetVisibleRect().Size;
        var left = Math.Max(0, (int)Math.Floor(transform.Origin.X + transform.X.X * drawn.Destination.X));
        var top = Math.Max(0, (int)Math.Floor(transform.Origin.Y + transform.Y.Y * drawn.Destination.Y));
        var right = Math.Min((int)size.X, (int)Math.Ceiling(transform.Origin.X + transform.X.X * (drawn.Destination.X + drawn.Destination.Width)));
        var bottom = Math.Min((int)size.Y, (int)Math.Ceiling(transform.Origin.Y + transform.Y.Y * (drawn.Destination.Y + drawn.Destination.Height)));
        int opaque = 0, picked = 0, other = 0, none = 0; Vector2? firstNone = null;
        for (var y = top; y < bottom; y += step)
        for (var x = left; x < right; x += step)
        {
            var p = new Vector2(x + .5f, y + .5f);
            if (hud?.HasPoint(p) == true || AreaAlphaAt(drawn, frames, transform, x, y) == 0) continue;
            opaque++;
            var hit = AreaObjectAtScreen(p, mask: 0);
            if (hit == key) picked++; else if (hit is null) { none++; firstNone ??= p; } else other++;
        }
        return (opaque, picked, other, none, firstNone);
    }
}
