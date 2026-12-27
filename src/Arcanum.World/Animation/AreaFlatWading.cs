using Arcanum.Data.Terrain;

namespace Arcanum.World;

/// <summary>
/// How a flat body in water is drawn (ledger R6282-5): a thing lying in a river, a dead critter. The plan holds it whole and see-through; the original draws less of it.
/// </summary>
public static class AreaFlatWading
{
    /// <summary>Whether the command is a flat body (not terrain, not upright) that stands in water.</summary>
    public static bool Is(AreaDrawCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        return command is { Identity: not null, Phase: 2 or 3, Sunk: true };
    }

    /// <summary>
    /// The command as the original draws it (0x43B390 with the clipping of its blitters 0x505EB0 and 0x521000): row d of the rectangle shows the picture's row d + height - 15, both counted as drawn, and what lies outside the picture is
    /// not drawn. So the lowest 15 rows stand at the top of the rectangle; a body lower than 15 rows loses its own upper ones, and one of 7 or fewer is not drawn (null). Any other command comes back as it is.
    /// The picture's rows are counted by the ratio of the drawn size to the picture's, where the original rounds the scale and the shrunk half one after the other: up to one row of the picture apart.
    /// </summary>
    public static AreaDrawCommand? LowestRows(AreaDrawCommand command)
    {
        if (!Is(command)) return command;
        var at = command.Destination; var from = command.Source;
        var above = at.Height - AreaScenePlan.WadingRows;
        // The rows drawn, counted in the rectangle.
        var top = Math.Max(0, -above); var bottom = Math.Min(at.Height, AreaScenePlan.WadingRows);
        if (bottom <= top) return null;
        int Row(int drawn) => (int)Math.Round((double)drawn * from.Height / at.Height, MidpointRounding.ToEven);
        var first = Math.Clamp(Row(top + above), 0, from.Height - 1);
        var last = Math.Clamp(Row(bottom + above), first + 1, from.Height);
        return command with
        {
            Source = new TerrainRect(from.X, from.Y + first, from.Width, last - first),
            Destination = new TerrainRect(at.X, checked(at.Y + top), at.Width, bottom - top),
            Hot = command.Hot is { } hot ? (hot.X, hot.Y - top) : null,
            WadeRows = command.WadeRows == 0 ? 0 : bottom - top,
        };
    }
}
