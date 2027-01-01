using Arcanum.Data.Area;
using Arcanum.Data.Terrain;
using Arcanum.World;

namespace Arcanum.TerrainViewer;

/// <summary>A body as it is drawn on the map, without its light, in the original's pixels: RGBA as it faces.</summary>
internal sealed record BodyFigure(byte[] Rgba, int Width, int Height)
{
    /// <summary>A frame as a command or a pose draws it.</summary>
    internal static BodyFigure Of(DecodedAreaFrame frame, TerrainRect from, bool flipX, bool flipY = false)
    {
        var rgba = new byte[4 * from.Width * from.Height];
        for (var y = 0; y < from.Height; y++)
            for (var x = 0; x < from.Width; x++)
            {
                var (column, line) = (from.X + (flipX ? from.Width - 1 - x : x), from.Y + (flipY ? from.Height - 1 - y : y));
                if (column >= 0 && line >= 0 && column < frame.Width && line < frame.Height) frame.Rgba.AsSpan(4 * (line * frame.Width + column), 4).CopyTo(rgba.AsSpan(4 * (y * from.Width + x)));
            }
        return new(rgba, from.Width, from.Height);
    }
}

// The picture of one body as it is drawn now, for a page that shows who somebody is.
public partial class TerrainCanvas
{
    /// <summary>The frame of the hero, or that of the command of another body; null: there is none.</summary>
    internal BodyFigure? FigureOf(AreaObjectKey key, AreaDrawCommand? known)
    {
        if (key == ActorSentinel) return _actorPlan is { } hero && _textures?.TryGetActorHd(hero.Current.TextureKey, out var query, out var rgba) == true ? new(rgba, query.Legacy.Width, query.Legacy.Height) : null;
        return known is not null && _areaFrames?.TryGetValue(known.Frame, out var frame) == true ? BodyFigure.Of(frame, known.Source, known.FlipX, known.FlipY) : null;
    }
}
