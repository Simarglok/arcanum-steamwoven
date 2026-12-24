using Arcanum.Session;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

/// <summary>
/// ARC-MAGIC-5460 (ledger CPB1): the world cells of one map that scenery the session created holds against a walk (the pieces of Wall of Force and Wall of Stone). The original's object step test (0x43FE00) reads the
/// live object list of a tile, where a created object lies like a map object: scenery, a container or a trap refuses the step unless it has <c>OF_NO_BLOCK</c>, and a destroyed or switched-off one is not listed. So
/// the object flags of the piece's prototype decide, never its number: Wall of Fire, clouds and fog hold no cell. The set is read again only when the session's created objects changed
/// (<see cref="GameSessionOwner.QueryCreatedObjectsStamp"/>), the recorded object state did (<see cref="GameSessionOwner.ObjectStateStamp"/>: a break; ARC-MAGIC-5489, a broken piece holds no cell in Steamwoven), the rule mode or the map changed or the prototypes became readable; the same instance answers otherwise, so the overlays built over it stay.
/// </summary>
public sealed class AreaCreatedPieces
{
    private const int NotListed = 0x3, NoBlock = 0x400, ContainerType = 2, SceneryType = 3, TrapType = 17;
    private static readonly IReadOnlySet<CellCoord> None = new HashSet<CellCoord>();
    private (GameSessionOwner Session, (long Created, SessionObjectStateStamp State, bool BrokenBlocks) Stamp, int Map, IReadOnlySet<CellCoord> Cells)? _known;

    /// <summary>How often the set was read from the session (a test counts it).</summary>
    public int Reads { get; private set; }

    /// <summary>The blocking cells on <paramref name="map"/>; none without a session or before <paramref name="prototypes"/> can be read (then nothing is kept).</summary>
    public IReadOnlySet<CellCoord> Cells(GameSessionOwner? session, int map, Func<int, SessionSummonPrototype?>? prototypes)
    {
        if (session is null || prototypes is null) return None;
        var stamp = (session.QueryCreatedObjectsStamp(), session.ObjectStateStamp, session.Rules.Navigation.BrokenPieceStillBlocks);
        if (_known is { } known && ReferenceEquals(known.Session, session) && known.Stamp == stamp && known.Map == map) return known.Cells;
        Reads++;
        HashSet<CellCoord>? cells = null;
        foreach (var made in session.QueryCreatedObjects(new SessionMapId(map)))
            if (made.Kind == SessionCreatedKind.Scenery && prototypes(made.Prototype) is { } facts && Blocks(facts) && !session.QueryCreatedPieceGone(made)) (cells ??= []).Add(made.Cell);
        var value = cells ?? None;
        if (_known is { } before && ReferenceEquals(before.Session, session) && before.Map == map && before.Cells.SetEquals(value)) value = before.Cells;
        _known = (session, stamp, map, value);
        return value;
    }

    /// <summary>The object step test's answer for an object of this prototype on the tile stepped onto (0x43FE00).</summary>
    public static bool Blocks(SessionSummonPrototype prototype)
    {
        ArgumentNullException.ThrowIfNull(prototype);
        return prototype.Type is ContainerType or SceneryType or TrapType && (prototype.ObjectFlags & (NotListed | NoBlock)) == 0;
    }
}
