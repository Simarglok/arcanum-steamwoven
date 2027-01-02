using Arcanum.Data.Area;
using Arcanum.Data.Terrain;
using Arcanum.Presentation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// What the last submission drew over a body, the hero and what the pointer goes through among it: the ring of the pad's target asks it.
public partial class TerrainCanvas
{
    // The bodies of the last submission in the order they were drawn, the hero too, without the terrain, and the part of the map it showed.
    private AreaDrawCommand[] _areaDrawnBodies = [];
    private Rect2 _areaDrawnView;

    /// <summary>
    /// The bodies drawn over the object in the last submission hide its whole picture inside the view; the hero is <see cref="ActorSentinel"/>. False for one that was not drawn. What is seen through hides nothing: an additive, multiplied or
    /// translucent body, a faded wall, the rows of a body that stand in water and the parts of eye candy. What a drawn roof covers is not seen either, but a roof alone hides nothing here. It rebuilds nothing.
    /// </summary>
    internal bool AreaBodyHidden(AreaObjectKey key) => AreaBodyCovered(key) == true;

    /// <summary>The player sees some of the object on the screen now: the last submission drew it inside the view and <see cref="AreaBodyHidden"/> does not hold.</summary>
    internal bool AreaBodyOpen(AreaObjectKey key) => AreaBodyCovered(key) == false;

    // Null for one that was not drawn inside the view.
    private bool? AreaBodyCovered(AreaObjectKey key)
    {
        var at = Array.FindLastIndex(_areaDrawnBodies, command => command.Identity == key && command.Place == AreaPartPlace.Body);
        if (at < 0) return null;
        var body = _areaDrawnBodies[at];
        var rect = Rect(body);
        if (!rect.Intersects(_areaDrawnView)) return null;
        var over = new List<AreaDrawCommand>();
        for (var i = at + 1; i < _areaDrawnBodies.Length; i++)
            if (_areaDrawnBodies[i] is { Place: AreaPartPlace.Body, Additive: false, Multiply: false, Alpha: 255 } other && other.Identity != key && Rect(other).Intersects(rect) && AreaWallFadeOf(other) == AreaWallFade.None) over.Add(other);
        if (over.Count == 0) return false;
        var roofs = _areaVisibleCovers.Roofs.Where(roof => Rect(roof).Intersects(rect)).ToList();
        var box = rect.Intersection(_areaDrawnView);
        return PadRingCover.Hidden(new((int)Math.Floor(box.Position.X), (int)Math.Floor(box.Position.Y), (int)Math.Ceiling(box.End.X), (int)Math.Ceiling(box.End.Y)),
            (x, y) => AreaBodyOpaque(body, x, y), (x, y) => over.Exists(other => y < other.Destination.Y + other.Destination.Height - other.WadeRows && AreaBodyOpaque(other, x, y)),
            (x, y) => roofs.Exists(roof => AreaBodyOpaque(roof, x, y)));

        static Rect2 Rect(AreaDrawCommand command) => new(command.Destination.X, command.Destination.Y, command.Destination.Width, command.Destination.Height);
    }

    // The body's picture has a pixel on that pixel of the map's picture. The hero's frames are the texture cache's, all others the map's.
    private bool AreaBodyOpaque(AreaDrawCommand command, int x, int y)
    {
        TerrainRect at = command.Destination, from = command.Source;
        if (x < at.X || y < at.Y || x >= at.X + at.Width || y >= at.Y + at.Height) return false;
        byte[] rgba; int width;
        if (command.Identity == ActorSentinel)
        {
            if (_actorPlan is null || _textures?.TryGetActorHd(_actorPlan.Current.TextureKey, out _, out rgba!) != true) return false;
            width = from.Width;
        }
        else if (_areaFrames?.TryGetValue(command.Frame, out var frame) == true) (rgba, width) = (frame.Rgba, frame.Width);
        else return false;
        var column = new AreaNearestAxis(0, 1, at.X, at.Width, from.X, from.Width, command.FlipX).SourceIndex(x);
        var line = new AreaNearestAxis(0, 1, at.Y, at.Height, from.Y, from.Height, command.FlipY).SourceIndex(y);
        return column >= 0 && line >= 0 && (line * width + column) * 4 + 3 is var alpha && alpha < rgba.Length && rgba[alpha] != 0;
    }
}
