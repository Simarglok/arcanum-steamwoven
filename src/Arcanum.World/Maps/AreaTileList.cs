using Arcanum.Simulation;

namespace Arcanum.World;

/// <summary>
/// The order in which the original keeps the objects of one tile (the insert 0x4F20A0, ledger SO2 and R6271-2): what lies flat first, then what stands, from the back of the tile to the front. The pick that has no picture under
/// the pointer walks this list from its start.
/// </summary>
public static class AreaTileList
{
    /// <summary>What the insert reads of an object.</summary>
    /// <param name="Type">The object's type; a wall (0) and a portal (1) are placed by each other.</param>
    /// <param name="Flat">It lies flat (object flag 0x4): among the flat ones only the order of their coming counts.</param>
    /// <param name="Front">A flat scenery with scenery flag 0x200, which goes before all of the tile.</param>
    /// <param name="First">The lesser rank of its pixel offset (<see cref="AreaScenePlan.BodyRanks"/>).</param>
    /// <param name="Second">The greater rank, compared before it.</param>
    public readonly record struct Place(int Type, bool Flat, bool Front, int First, int Second);

    private const int Wall = 0, Portal = 1;

    /// <summary>The tile's list after <paramref name="arrivals"/> came to it one after another.</summary>
    public static IReadOnlyList<T> Ordered<T>(IReadOnlyList<T> arrivals, Func<T, Place> placeOf)
    {
        ArgumentNullException.ThrowIfNull(arrivals);
        ArgumentNullException.ThrowIfNull(placeOf);
        if (arrivals.Count < 2) return arrivals;
        var list = new List<(T Thing, Place Place)>(arrivals.Count);
        foreach (var thing in arrivals)
        {
            var place = placeOf(thing);
            list.Insert(IndexFor(list, place), (thing, place));
        }
        return [.. list.Select(entry => entry.Thing)];
    }

    [OriginalFunction(0x4F20A0, OriginalFunctionScope.Partial)]
    private static int IndexFor<T>(List<(T Thing, Place Place)> list, Place added)
    {
        for (var at = 0; at < list.Count; at++)
        {
            var other = list[at].Place;
            if (added.Flat)
            {
                if (!other.Flat || added.Front) return at;
                continue;
            }
            if (added.Type == Wall && other.Type == Portal) return at;
            if (added.Type == Portal && other.Type == Wall) return at + 1;
            if (!other.Flat && (added.Second < other.Second || added.Second == other.Second && added.First < other.First)) return at;
        }
        return list.Count;
    }
}
