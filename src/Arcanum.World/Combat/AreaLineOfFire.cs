using Arcanum.Data.Lighting;
using Arcanum.Session;
using System.Collections.ObjectModel;
using System.Runtime.CompilerServices;
using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

/// <summary>
/// ARC-COMBAT-012: the shown map as the original's line of fire reads it (<see cref="ILineOfFireMap{TObject}"/>, 0x4ADE00 and its step
/// cost 0x43FE00 with the projectile flags; ledger RA rows), in session (world) cells over the map's T0 step evidence, built like
/// <see cref="AreaDropMap"/>: the evidence's admitted tiles are the map, the walls' pieces are the step evidence's
/// (<see cref="AreaWallPieces"/>), doors and windows open or busted by the session, and the objects a projectile meets are the map's
/// rows (containers, scenery, projectiles, PCs, NPCs and traps: the original's mask 0x3801F; items on the ground are not in it) less
/// what the original's lists skip (destroyed or switched off at T0 or in the session) and less the T0 records of the companions, who
/// stand on their live cells instead.
/// </summary>
public sealed class AreaLineOfFire : ILineOfFireMap<AreaObjectRecord>
{
    internal const int ObjectFlagsSlot = 18;
    private const int WallType = 0, PortalType = 1, PcType = 15, NpcType = 16, SpellFlagsSlot = 19;
    private const uint DestroyedOrOff = 0x3, DestroyedFlag = 0x1, PassWalled = 0x100000, BustedArt = 0x200;
    // The original's object mask 0x3801F less walls and portals: containers, scenery, projectiles, PCs, NPCs and traps.
    private static readonly int[] MetTypes = [2, 3, 4, PcType, NpcType, 17];
    private static readonly (int X, int Y)[] Offsets = [(-1, -1), (-1, 0), (-1, 1), (0, 1), (1, 1), (1, 0), (1, -1), (0, -1)];

    private readonly AreaStepSnapshot _steps;
    private readonly Func<AreaObjectRecord, bool> _gone, _dead;
    private readonly Func<AreaObjectRecord, bool?> _portalOpen;
    private readonly IReadOnlySet<AreaObjectKey> _moved;
    private readonly Placed _rows;
    private readonly Dictionary<CellCoord, List<AreaObjectRecord>> _live = [];
    private readonly IReadOnlyDictionary<CellCoord, IReadOnlyList<AreaObjectRecord>>? _created;

    // ARC-RENDER-3362: what the rows alone give: the walls' and portals' pieces and the met objects by cell, in the rows' order. A host builds the map again every
    // frame, and walking the map's thousands of rows (and their fields) each time cost more than every question asked of it, so the part is made once per read-only
    // row list (a map snapshot's) and dies with it. What changes between two frames (the moved records, the live actors, the session's tests) is asked at the question.
    private sealed record Placed(Dictionary<(CellCoord, int), List<AreaObjectRecord>> Edges, Dictionary<CellCoord, List<AreaObjectRecord>> Objects);
    private static readonly ConditionalWeakTable<ReadOnlyCollection<AreaObjectRecord>, Placed> PlacedRows = [];

    /// <param name="steps">The map's step evidence (its admitted tiles are the map).</param>
    /// <param name="rows">The map's object rows; their world cells place them.</param>
    /// <param name="moved">T0 records the live overlay moved (the companions); the set must not change while the map is used.</param>
    /// <param name="liveActors">The rows of the companions, the walked NPCs and the created critters with the cells they stand on now, each once; several may share a cell (the hero, the attacker, is not one).</param>
    /// <param name="gone">Whether a row is destroyed or switched off in the session.</param>
    /// <param name="dead">Whether a critter row is dead in the session or its map data.</param>
    /// <param name="portalOpen">Whether a door or window is open or busted now; null when the session does not hold it (then its
    /// T0 ART decides).</param>
    /// <param name="created">ARC-MAGIC-5490: the sceneries the session created that stand on the map now, by cell (<see cref="AreaCreatedPieces.Sceneries"/>); null for none.</param>
    public AreaLineOfFire(AreaStepSnapshot steps, IEnumerable<AreaObjectRecord> rows, IReadOnlySet<AreaObjectKey> moved,
        IEnumerable<KeyValuePair<CellCoord, AreaObjectRecord>> liveActors, Func<AreaObjectRecord, bool> gone, Func<AreaObjectRecord, bool> dead,
        Func<AreaObjectRecord, bool?> portalOpen, IReadOnlyDictionary<CellCoord, IReadOnlyList<AreaObjectRecord>>? created = null)
    {
        _steps = steps ?? throw new ArgumentNullException(nameof(steps));
        ArgumentNullException.ThrowIfNull(rows);
        _moved = moved ?? throw new ArgumentNullException(nameof(moved));
        ArgumentNullException.ThrowIfNull(liveActors);
        _gone = gone ?? throw new ArgumentNullException(nameof(gone));
        _dead = dead ?? throw new ArgumentNullException(nameof(dead));
        _portalOpen = portalOpen ?? throw new ArgumentNullException(nameof(portalOpen));
        _rows = rows is ReadOnlyCollection<AreaObjectRecord> fixedRows ? PlacedRows.GetValue(fixedRows, Place) : Place(rows);
        _created = created;
        foreach (var (cell, row) in liveActors) Add(_live, cell, row);
    }

    private AreaLineOfFire(AreaLineOfFire map, IReadOnlySet<AreaObjectKey> without)
    {
        (_steps, _moved, _dead, _portalOpen, _rows, _created, _live) = (map._steps, map._moved, map._dead, map._portalOpen, map._rows, map._created, map._live);
        _gone = row => without.Contains(row.Key) || map._gone(row);
    }

    /// <summary>The same map as if these objects were not on it.</summary>
    public AreaLineOfFire Without(IReadOnlySet<AreaObjectKey> objects) => new(this, objects);

    private static Placed Place(IEnumerable<AreaObjectRecord> rows)
    {
        var placed = new Placed([], []);
        foreach (var row in rows)
        {
            if (row.WorldX is not { } x || row.WorldY is not { } y || (Flags(row, ObjectFlagsSlot) & (row.Type == NpcType || NightScenery.Is(row) ? DestroyedFlag : DestroyedOrOff)) != 0) continue;
            var cell = new CellCoord(checked((int)x), checked((int)y));
            if (row.Type is WallType or PortalType)
            {
                if (Art(row) is not { } art) continue;
                var key = (cell, AreaWallPieces.Edge(art));
                if (!placed.Edges.TryGetValue(key, out var pieces)) placed.Edges[key] = pieces = [];
                pieces.Add(row);
            }
            else if (MetTypes.Contains(row.Type)) Add(placed.Objects, cell, row);
        }
        return placed;
    }

    private static void Add(Dictionary<CellCoord, List<AreaObjectRecord>> into, CellCoord cell, AreaObjectRecord row)
    {
        if (!into.TryGetValue(cell, out var list)) into[cell] = list = [];
        list.Add(row);
    }

    /// <summary>0x4B8FF0: rotation 0..7; null off the map (here: off the step evidence).</summary>
    public CellCoord? Step(CellCoord from, int rotation)
    {
        if (rotation is < 0 or > 7) throw new ArgumentOutOfRangeException(nameof(rotation));
        var next = new CellCoord(from.X + Offsets[rotation].X, from.Y + Offsets[rotation].Y);
        return Contains(next) ? next : null;
    }

    public bool Contains(CellCoord tile) => _steps.IsAdmitted(new(tile.X, tile.Y));

    /// <summary>The walls and portals on the tile's edge: a wall by its piece (a pass-walled one by the cover test), a door or window
    /// open or busted passing and a closed one by the cover test.</summary>
    public IEnumerable<LineOfFirePiece<AreaObjectRecord>> Edge(CellCoord tile, int edge)
    {
        if (!_rows.Edges.TryGetValue((tile, edge), out var rows)) yield break;
        foreach (var row in rows)
        {
            if (_moved.Contains(row.Key) || _gone(row)) continue;
            var art = Art(row)!.Value;
            var kind = row.Type == PortalType
                ? (_portalOpen(row) ?? ((art & BustedArt) != 0 || ((art >> 14) & 31) != 0)) ? LineOfFirePieceKind.OpenPortal : LineOfFirePieceKind.ClosedPortal
                : AreaWallPieces.Kind(AreaWallPieces.Piece(art)) switch
                {
                    AreaWallPieceKind.Window => LineOfFirePieceKind.Window,
                    AreaWallPieceKind.Doorway => LineOfFirePieceKind.Doorway,
                    _ => (Flags(row, SpellFlagsSlot) & PassWalled) != 0 ? LineOfFirePieceKind.PassWalled : LineOfFirePieceKind.Solid,
                };
            yield return new(row, kind, Flags(row, ObjectFlagsSlot));
        }
    }

    public IEnumerable<LineOfFireObject<AreaObjectRecord>> Objects(CellCoord tile)
    {
        if (_rows.Objects.TryGetValue(tile, out var rows))
            foreach (var row in rows)
                if (!_moved.Contains(row.Key) && !_gone(row)) yield return Met(row);
        // A created scenery is on the tile's list like a map object (0x43FE00 does not ask how an object came).
        if (_created is not null && _created.TryGetValue(tile, out var created))
            foreach (var row in created) yield return Met(row);
        // A live actor stands on its cell now, whether or not its T0 record is a moved one.
        if (_live.TryGetValue(tile, out var live))
            foreach (var row in live)
                if (!_gone(row)) yield return Met(row);
    }

    /// <summary>ARC-MAGIC-5585 (ledger PF6): the living critters the session created that stand on the tile now, one in the party included (the caller lists the party itself).</summary>
    internal IEnumerable<AreaObjectRecord> LivingCreatedCritters(CellCoord tile)
    {
        if (!_live.TryGetValue(tile, out var live)) yield break;
        foreach (var row in live)
            if (row.Key.SourceSha256 == Arcanum.Data.Objects.CreatedObjectRows.Source && !_dead(row)) yield return row;
    }

    private LineOfFireObject<AreaObjectRecord> Met(AreaObjectRecord row) => new(row, row.Type is PcType or NpcType && _dead(row), Flags(row, ObjectFlagsSlot));

    private static uint? Art(AreaObjectRecord row) =>
        row.EffectiveFields.FirstOrDefault(f => f.Slot == 0 && f.Presence == AreaPresence.Value)?.Number is { } number ? unchecked((uint)number) : null;

    internal static uint Flags(AreaObjectRecord row, int slot) =>
        unchecked((uint)(row.EffectiveFields.FirstOrDefault(f => f.Slot == slot && f.Presence == AreaPresence.Value)?.Number ?? 0));
}

/// <summary>
/// ARC-DEV-4515 (viewer rules slice S3b): the shown map as the line of fire reads it now (ARC-COMBAT-012), assembled the same way for the viewer and the quest kit: the step evidence's tiles, the map's rows less what the session
/// destroyed or switched off, the sceneries it created (ARC-MAGIC-5490), the dead as the session and the map data know them, the doors' and windows' session state, the companions on their live cells, the NPCs the AI walked on theirs (ARC-WORLD-092) and the critters the session created, walked or not (ARC-MAGIC-5547).
/// </summary>
public static class AreaLineOfFireNow
{
    /// <summary>The line-of-fire map of the shown map; null without a hero grid, a session or the map's rows.</summary>
    public static AreaLineOfFire? Build(AreaGridSession? session, IReadOnlyList<AreaObjectRecord>? objects, GameSessionOwner? owner, AreaOccupancy? occupancy, AreaCompanionGroup? companions, AreaAiHost? ai,
        AreaObjectTargets? targets, AreaCombatHost? combat, int map, AreaPortals? portals,
        IReadOnlyDictionary<CellCoord, IReadOnlyList<AreaObjectRecord>> created)
    {
        if (session is null || objects is null || owner is null) return null;
        occupancy ??= AreaOccupancy.None;
        // Each actor once by its entity: several may lie or stand on one cell (a body a walker steps over), and each is on that tile's list.
        var live = new List<KeyValuePair<CellCoord, AreaObjectRecord>>();
        HashSet<string>? led = null;
        if (companions is { } group)
            foreach (var companion in group.Companions)
            {
                (led ??= new(StringComparer.Ordinal)).Add(companion.Entity);
                var (x, y) = group.WorldCell(companion.Speaker);
                live.Add(new(new(checked((int)x), checked((int)y)), companion.Speaker.Row));
            }
        // ARC-WORLD-092: the NPCs the AI walked stand on their cells now. ARC-MAGIC-5547 (ledger CPB6): a critter the session created has no map row, so it is listed from its creation on, walked or not,
        // until it is destroyed (the host drops it at its next sync) or switched off; the map rows' test (gone) does not know it. One that joined the party is the group's alone, for as long as the group holds it.
        if (ai is not null)
            foreach (var npc in ai.Scene.Npcs)
            {
                var made = npc.Entity.StartsWith(SessionCreatedObject.CritterPrefix, StringComparison.Ordinal);
                if (!made && !ai.Movers.IsMoved(npc.Entity)) continue;
                if (led?.Contains(npc.Entity) == true) continue;
                if (made && AreaCreatedCritters.Gone(owner, map, npc.Entity, npc.Row)) continue;
                live.Add(new(ai.Movers.CellOf(npc.Entity, npc.Origin), npc.Row));
            }
        var gone = targets?.Gone(owner) ?? new HashSet<AreaObjectKey>();
        return new(session.Snapshot, objects, occupancy.Moved, live, row => gone.Contains(row.Key), row => AreaPcOverlay.CritterDead(combat, owner, map, row.Key),
            row => portals is not null && portals.TryGet(row.Key, out var portal) && owner.QueryOpenable(portals.Openable(portal), portal.Baseline) is var state
                ? state.Open || (state.Flags & Arcanum.Simulation.Locks.LockRules.BustedBit) != 0 : null, created);
    }
}
