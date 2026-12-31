using Arcanum.Data.Area;
using Arcanum.Data.Terrain;

namespace Arcanum.World;

/// <summary>
/// The flat bodies (object flag 0x4): a dead critter becomes one, and one in water, a corpse or a thing lying there, is held whole and see-through by the plan, while the original draws less of it (ledger R6355-1 to R6355-7).
/// </summary>
public static class AreaFlatBodies
{
    /// <summary>
    /// The body of a critter that lies dead: under everybody upright, over all that lies on its tile, its own pool of blood too. The original's setter of the flat flag (0x4430B0) takes the object out of the tile's list and puts it in again behind the flat
    /// ones already there, without a look at the ranks (0x4F20A0). What came to lie there later is drawn under it here, over it in the original.
    /// </summary>
    public static AreaDrawCommand LieFlat(AreaDrawCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        return command with { Phase = 3, SecondRank = int.MaxValue };
    }

    /// <summary>The body of a critter that was raised: upright again, as the raise takes the flat flag back (0x4B58C0, ledger R6355-5), also when its map data stores the flag.</summary>
    public static AreaDrawCommand StandUp(AreaDrawCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        return command with { Phase = 4 };
    }

    /// <summary>
    /// The draw order of a view: the flat commands (terrain first) with the flat bodies of <paramref name="moved"/> among them (<see cref="AreaScenePlan.WithMovingFlat"/>), then <paramref name="upright"/>, and the eye candy parts of
    /// <paramref name="moved"/> in their places (<see cref="AreaPartOrder.Arrange"/>). The body <paramref name="lying"/> names, the dead hero's, whose marker stands among the upright ones, is taken out of them and lies flat (<see cref="LieFlat"/>).
    /// </summary>
    public static IEnumerable<AreaDrawCommand> Order(IEnumerable<AreaDrawCommand> flat, AreaPartOrder moved, IReadOnlySet<AreaObjectKey?> movingKeys,
        IReadOnlyList<AreaDrawCommand> upright, AreaObjectKey? lying)
    {
        ArgumentNullException.ThrowIfNull(flat); ArgumentNullException.ThrowIfNull(moved); ArgumentNullException.ThrowIfNull(upright);
        var bodies = moved.Bodies;
        if (lying is { } key && upright.FirstOrDefault(command => command.Identity == key) is { } corpse)
        {
            upright = upright.Where(command => command.Identity != key).ToArray();
            bodies = [.. bodies, LieFlat(corpse)];
        }
        return moved.Arrange(bodies.Count > 0 ? AreaScenePlan.WithMovingFlat(flat, bodies, movingKeys) : flat, upright);
    }

    /// <summary>Whether the command is a flat body (not terrain, not upright) that stands in water.</summary>
    public static bool Is(AreaDrawCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        return command is { Identity: not null, Phase: 2 or 3, Sunk: true };
    }

    /// <summary>
    /// The command as the original draws it (0x43B390 with the clipping of its blitters 0x505EB0 and 0x521000): row d of the rectangle shows the picture's row d + height - 15, both counted as drawn, and what lies outside the picture is
    /// not drawn. So the lowest 15 rows stand at the top of the rectangle; a body lower than 15 rows loses as many of its lowest rows as it has fewer, and one of 7 or fewer is not drawn (null). Any other command comes back as it is.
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
