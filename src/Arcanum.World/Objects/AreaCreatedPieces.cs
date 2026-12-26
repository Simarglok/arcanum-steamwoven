using Arcanum.Data.Area;
using Arcanum.Data.Objects;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Traps;

namespace Arcanum.World;

/// <summary>
/// ARC-MAGIC-5460 (ledger CPB1): the world cells of one map that scenery the session created holds against a walk (the pieces of Wall of Force and Wall of Stone). The original's object step test (0x43FE00) reads the
/// live object list of a tile, where a created object lies like a map object: scenery, a container or a trap refuses the step unless it has <c>OF_NO_BLOCK</c>, and a destroyed or switched-off one is not listed. So
/// the object flags of the piece's prototype decide, never its number: Wall of Fire, clouds and fog hold no cell. The set is read again only when the session's created objects changed
/// (<see cref="GameSessionOwner.QueryCreatedObjectsStamp"/>), what the session recorded of the objects' standing did (<see cref="GameSessionOwner.ObjectStandingStamp"/>: a break; ARC-MAGIC-5489, a broken piece holds no cell in Steamwoven), the rule mode or the map changed or the prototypes became readable; the same instance answers otherwise, so the overlays built over it stay.
/// ARC-MAGIC-5490 (ledger CPB4, CPB6): the same reading keeps every created scenery that stands by its cell for the line of fire (<see cref="Sceneries"/>), whether or not it blocks a walk: the cover test reads its flags as a map scenery's.
/// </summary>
public sealed class AreaCreatedPieces
{
    private const int NotListed = 0x3, NoBlock = 0x400, ContainerType = 2, SceneryType = 3, TrapType = 17;
    private static readonly IReadOnlySet<CellCoord> None = new HashSet<CellCoord>();
    private static readonly IReadOnlyDictionary<CellCoord, IReadOnlyList<AreaObjectRecord>> NoSceneries = new Dictionary<CellCoord, IReadOnlyList<AreaObjectRecord>>();
    private sealed record Known(GameSessionOwner Session, (long Created, SessionObjectStandingStamp State, bool BrokenBlocks) Stamp, int Map, IReadOnlySet<CellCoord> Cells,
        IReadOnlyDictionary<CellCoord, IReadOnlyList<AreaObjectRecord>> Sceneries);
    private Known? _known;

    /// <summary>How often the set was read from the session (a test counts it).</summary>
    public int Reads { get; private set; }

    /// <summary>The blocking cells on <paramref name="map"/>; none without a session or before <paramref name="prototypes"/> can be read (then nothing is kept).</summary>
    public IReadOnlySet<CellCoord> Cells(GameSessionOwner? session, int map, Func<int, SessionSummonPrototype?>? prototypes) => Read(session, map, prototypes)?.Cells ?? None;

    /// <summary>
    /// ARC-MAGIC-5490: the created sceneries standing on <paramref name="map"/> by their cell, each as the row a line of fire reads (its session entity, cell and prototype's object flags), in the order they were made; one that is
    /// destroyed or switched off, a broken piece that is gone, a laid trap marker (no scenery) and a timed bomb's marker of a save made before ARC-TECHNOLOGY-5494 are left out. None without a session or before <paramref name="prototypes"/> can be read.
    /// </summary>
    public IReadOnlyDictionary<CellCoord, IReadOnlyList<AreaObjectRecord>> Sceneries(GameSessionOwner? session, int map, Func<int, SessionSummonPrototype?>? prototypes) =>
        Read(session, map, prototypes)?.Sceneries ?? NoSceneries;

    private Known? Read(GameSessionOwner? session, int map, Func<int, SessionSummonPrototype?>? prototypes)
    {
        if (session is null || prototypes is null) return null;
        var stamp = (session.QueryCreatedObjectsStamp(), session.ObjectStandingStamp, session.Rules.Navigation.BrokenPieceStillBlocks);
        if (_known is { } known && ReferenceEquals(known.Session, session) && known.Stamp == stamp && known.Map == map) return known;
        Reads++;
        HashSet<CellCoord>? cells = null;
        Dictionary<CellCoord, IReadOnlyList<AreaObjectRecord>>? sceneries = null;
        foreach (var made in session.QueryCreatedObjects(new SessionMapId(map)))
        {
            if (made.Kind != SessionCreatedKind.Scenery || prototypes(made.Prototype) is not { } facts || session.QueryCreatedPieceGone(made)) continue;
            if (Blocks(facts)) (cells ??= []).Add(made.Cell);
            if (facts.Type != SceneryType || (facts.ObjectFlags & NotListed) != 0 || OldBombMarker(made)) continue;
            var row = CreatedObjectRows.SceneryOfFlags(facts.ObjectFlags, made.Prototype, made.Entity, map, made.Cell.X, made.Cell.Y);
            sceneries ??= [];
            sceneries[made.Cell] = sceneries.TryGetValue(made.Cell, out var before) ? [.. before, row] : [row];
        }
        var value = cells ?? None;
        if (_known is { } last && ReferenceEquals(last.Session, session) && last.Map == map && last.Cells.SetEquals(value)) value = last.Cells;
        return _known = new(session, stamp, map, value, sceneries ?? NoSceneries);
    }

    // ARC-TECHNOLOGY-5494: a timed bomb's marker laid before its file was right names the basic number (4047 or 4049) in the save. File 4047 lets no shot through, while the original's marker costs 20: such an old one is on no line until its fuse ends.
    private static bool OldBombMarker(SessionCreatedObject made) =>
        (made.SpellFlags & SessionCreatedObject.SummonedFlag) == 0 && made.Prototype + AreaPrototypeItems.PrototypeOffset is TrapDeviceRules.MarkerOf176 or TrapDeviceRules.MarkerOf220;

    /// <summary>The object step test's answer for an object of this prototype on the tile stepped onto (0x43FE00).</summary>
    public static bool Blocks(SessionSummonPrototype prototype)
    {
        ArgumentNullException.ThrowIfNull(prototype);
        return prototype.Type is ContainerType or SceneryType or TrapType && (prototype.ObjectFlags & (NotListed | NoBlock)) == 0;
    }
}
