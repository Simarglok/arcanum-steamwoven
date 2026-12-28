using Arcanum.Data.Area;

namespace Arcanum.World;

/// <summary>Where a command stands in the draw order of a view: with the bodies by its own phase and ranks, or as an eye candy part of an object in one of the three places the original gives those (<see cref="AreaPartOrder"/>).</summary>
public enum AreaPartPlace { Body, UnderAll, BeforeOwner, OverAll }

/// <summary>
/// The draw order of eye candy parts among the bodies, as the object draw 0x43B390 numbers what it queues (ledger R6433-1 to R6433-4): underlays (field 8) from 0, under every flat and upright body of the view; flat bodies from
/// 200,000,000; upright bodies from 600,000,000 and in the same count each background part (field 7) right before its owner; foreground parts (field 6) from 700,000,000, over every body. Inside a range the scan of the view counts,
/// which is the order of the upright bodies (<see cref="AreaScenePlan.CompareUpright"/>). Of one owner the underlays are queued from place 0 up, the foreground and background parts from the highest place down to 0 (R6439-1), so the
/// part in place 0 lies on top.
/// </summary>
public sealed class AreaPartOrder
{
    private readonly AreaDrawCommand[] _under, _before, _over;

    /// <summary>The moved commands that are bodies.</summary>
    public IReadOnlyList<AreaDrawCommand> Bodies { get; }

    /// <summary>Tells the parts among <paramref name="moving"/> from the bodies; parts of equal ranks and one place keep the order they are given in.</summary>
    public AreaPartOrder(IReadOnlyList<AreaDrawCommand>? moving)
    {
        var all = moving ?? [];
        AreaDrawCommand[] In(AreaPartPlace place) => [.. all.Where(c => c.Place == place).Order(Comparer<AreaDrawCommand>.Create(CompareParts))];
        (_under, _before, _over) = (In(AreaPartPlace.UnderAll), In(AreaPartPlace.BeforeOwner), In(AreaPartPlace.OverAll));
        Bodies = _under.Length + _before.Length + _over.Length == 0 ? all : [.. all.Where(c => c.Place == AreaPartPlace.Body)];
    }

    // As their owners' bodies, so the parts of one owner stay together, then by the place.
    private static int CompareParts(AreaDrawCommand a, AreaDrawCommand b)
    {
        var owners = AreaScenePlan.CompareUpright(a with { Identity = a.PartOwner }, b with { Identity = b.PartOwner });
        return owners != 0 ? owners : a.Place == AreaPartPlace.UnderAll ? a.PartSlot.CompareTo(b.PartSlot) : b.PartSlot.CompareTo(a.PartSlot);
    }

    /// <summary>
    /// The whole order of a view: the terrain at the head of <paramref name="flat"/> (commands without an identity), the underlays, the flat bodies, the upright bodies of <paramref name="upright"/> with the background parts, the
    /// foreground parts. A background part whose owner lies flat comes before the upright bodies of its tile (the tile's list holds the flat ones first, R6355-7); one whose owner is not in the lists (outside the view) comes at its own ranks.
    /// </summary>
    public IEnumerable<AreaDrawCommand> Arrange(IEnumerable<AreaDrawCommand> flat, IReadOnlyList<AreaDrawCommand> upright)
    {
        ArgumentNullException.ThrowIfNull(flat); ArgumentNullException.ThrowIfNull(upright);
        if (_under.Length + _before.Length + _over.Length == 0) return flat.Concat(upright);
        var low = flat.ToArray();
        var terrain = low.TakeWhile(c => c.Identity is null).Count();
        return low.Take(terrain).Concat(_under).Concat(low.Skip(terrain)).Concat(_before.Length == 0 ? upright : WithBackgrounds(low, upright)).Concat(_over);
    }

    private List<AreaDrawCommand> WithBackgrounds(AreaDrawCommand[] flat, IReadOnlyList<AreaDrawCommand> upright)
    {
        var standing = upright.Select(c => c.Identity).ToHashSet();
        var lying = flat.Where(c => c.Identity is not null).Select(c => c.Identity).ToHashSet();
        // The parts that go before the body at an index of the upright list (its length: behind the last).
        var at = _before.ToLookup(part =>
        {
            var owned = standing.Contains(part.PartOwner); var flatOwner = !owned && lying.Contains(part.PartOwner);
            for (var i = 0; i < upright.Count; i++)
            {
                var body = upright[i];
                if (owned ? body.Identity == part.PartOwner
                    : flatOwner ? (body.MapY, body.MapX).CompareTo((part.MapY, part.MapX)) >= 0 : AreaScenePlan.CompareUpright(body, part) >= 0) return i;
            }
            return upright.Count;
        });
        var ordered = new List<AreaDrawCommand>(upright.Count + _before.Length);
        for (var i = 0; i <= upright.Count; i++)
        {
            ordered.AddRange(at[i]);
            if (i < upright.Count) ordered.Add(upright[i]);
        }
        return ordered;
    }
}
