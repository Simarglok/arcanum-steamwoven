using System.Security.Cryptography;
using System.Text;
using Arcanum.Data.Area;

namespace Arcanum.Data.Traversal;

/// <summary>
/// Owned whole-core step evidence at the new-game initial state T0, with no source retention or query-time I/O.
/// Admission is the declared sector set only (owner decision: the nine Crash Site core sectors; the cave
/// profile admits its single sector); a step whose
/// destination or diagonal shoulder leaves it is Unsupported, like a map edge. State after T0 (AI, scripts,
/// saves) is outside this profile.
/// </summary>
public sealed class AreaStepSnapshot
{
    private static readonly (int Dx, int Dy)[] Deltas = [(-1, -1), (-1, 0), (-1, 1), (0, 1), (1, 1), (1, 0), (1, -1), (0, -1)];
    private readonly HashSet<(long X, long Y)> _sectors;
    private readonly IReadOnlyDictionary<AreaStepCell, AreaStepTerrainEvidence> _terrain;
    private readonly IReadOnlyDictionary<AreaStepCell, AreaStepObjectEvaluation[]> _objects;
    private readonly IReadOnlyDictionary<AreaStepCell, AreaStepWallEdge[]> _walls;

    internal AreaStepSnapshot(AreaStepInputIdentity identity, long epoch, IEnumerable<(long X, long Y)> admittedSectors,
        IReadOnlyDictionary<AreaStepCell, AreaStepTerrainEvidence> terrain, IReadOnlyDictionary<AreaStepCell, AreaStepObjectEvaluation[]> objects,
        IReadOnlyDictionary<AreaStepCell, AreaStepWallEdge[]>? walls = null)
    {
        InputIdentity = identity; EvidenceEpoch = epoch; DeclaredContext = CardinalTraversalRules.DeclaredContext();
        _sectors = admittedSectors.ToHashSet(); _terrain = terrain; _objects = objects; _walls = walls ?? new Dictionary<AreaStepCell, AreaStepWallEdge[]>();
        WallEdges = _walls.Values.Sum(w => w.Length);
        AdmittedSectors = Array.AsReadOnly(_sectors.OrderBy(s => s.Y).ThenBy(s => s.X).ToArray());
        TerrainBlockedCells = terrain.Values.Count(t => t.Disposition == CardinalTraversalDisposition.Blocked);
        TerrainUnknownCells = terrain.Values.Count(t => t.Coverage != CardinalTraversalCoverage.Supported);
        ObjectBlockerCells = objects.Count(o => o.Value.Any(e => e.Disposition == CardinalTraversalDisposition.Blocked));
        UnknownObjects = objects.Values.Sum(o => o.Count(e => e.Coverage != CardinalTraversalCoverage.Supported));
        UnknownEdges = new System.Collections.ObjectModel.ReadOnlyDictionary<string, int>(_walls.Values.SelectMany(w => w)
            .Select(e => e.Rule switch
            {
                AreaStepEdgeRule.Unknown => e.Reason ?? "EDGE_RULE_UNKNOWN",
                AreaStepEdgeRule.Leaving when e.Reason != AreaStepInspector.LockedLeavingOnlyReason => e.Reason ?? "EDGE_RULE_UNKNOWN",
                AreaStepEdgeRule.Leaving when LeavingTiles(e) is null => "PORTAL_LEAVING_TILE_UNRESOLVED",
                AreaStepEdgeRule.Legacy when e.Opening => "WALL_OPENING_PIECE_UNSUPPORTED",
                _ => null,
            }).OfType<string>().GroupBy(r => r).OrderBy(g => g.Key, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count()));
    }

    /// <summary>
    /// ARC-DEV-118 (MIG9 S5b, K1 §3.5): the evidence of several disjoint sets of sectors as one snapshot that admits their union, so a step
    /// between two of them is assessed as the evidence of a window holding both would (every verdict reads the cells' terrain, the objects
    /// on the cells and the wall edges of the cells, which a sector's own evidence already holds: nothing in it depends on a neighbouring
    /// sector). The parts must share the area profile and input kind and admit no sector twice, and share an epoch unless <paramref name="epoch"/> gives the union its own (the parts' evidence is epoch-free: a window's carries its load's generation, a sector read's another); the union's evidence
    /// digest names the parts' digests in sector order, so a request made on one union is refused by another.
    /// </summary>
    public static AreaStepSnapshot Union(IReadOnlyList<AreaStepSnapshot> parts, long? epoch = null)
    {
        ArgumentNullException.ThrowIfNull(parts);
        if (parts.Count == 0) throw new ArgumentException("AREA_STEP_UNION_EMPTY", nameof(parts));
        var first = parts[0];
        var sectors = new HashSet<(long X, long Y)>();
        var terrain = new Dictionary<AreaStepCell, AreaStepTerrainEvidence>();
        var objects = new Dictionary<AreaStepCell, AreaStepObjectEvaluation[]>();
        var walls = new Dictionary<AreaStepCell, AreaStepWallEdge[]>();
        var sources = new List<AreaStepSourceIdentity>();
        foreach (var part in parts)
        {
            ArgumentNullException.ThrowIfNull(part);
            if (part.InputIdentity.Kind != first.InputIdentity.Kind || part.InputIdentity.AreaProfile != first.InputIdentity.AreaProfile || (epoch is null && part.EvidenceEpoch != first.EvidenceEpoch))
                throw new ArgumentException("AREA_STEP_UNION_MIXED", nameof(parts));
            foreach (var sector in part._sectors)
                if (!sectors.Add(sector)) throw new ArgumentException("AREA_STEP_UNION_SECTOR_TWICE", nameof(parts));
            foreach (var (cell, value) in part._terrain) terrain.Add(cell, value);
            foreach (var (cell, value) in part._objects) objects.Add(cell, value);
            foreach (var (cell, value) in part._walls) walls.Add(cell, value);
            foreach (var source in part.InputIdentity.Sources)
                if (!sources.Any(known => known.Role == source.Role && known.Length == source.Length && known.Sha256 == source.Sha256)) sources.Add(source);
        }
        var digest = new StringBuilder("AREA_STEP_UNION_V1");
        foreach (var part in parts.OrderBy(p => p._sectors.Min(s => (s.Y, s.X))).ThenBy(p => p.EvidenceSha256, StringComparer.Ordinal)) digest.Append('|').Append(part.EvidenceSha256);
        var evidence = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(digest.ToString()))).ToLowerInvariant();
        return new(new(first.InputIdentity.Kind, first.InputIdentity.AreaProfile, sources, evidence), epoch ?? first.EvidenceEpoch, sectors, terrain, objects, walls);
    }

    /// <summary>
    /// ARC-DEV-118: the evidence of the <paramref name="sectors"/> of this snapshot that it admits, as a snapshot of its own (the cells, objects and wall
    /// edges of those sectors only), so a window's evidence can be held sector by sector and joined again (<see cref="Union"/>). A sector this snapshot
    /// does not admit is left out; no sector left is an <see cref="ArgumentException"/>. The restriction's evidence digest names this snapshot's and the sectors.
    /// </summary>
    public AreaStepSnapshot Restrict(IEnumerable<(long X, long Y)> sectors)
    {
        ArgumentNullException.ThrowIfNull(sectors);
        var kept = sectors.Where(_sectors.Contains).ToHashSet();
        if (kept.Count == 0) throw new ArgumentException("AREA_STEP_RESTRICT_EMPTY", nameof(sectors));
        bool In(AreaStepCell cell) => kept.Contains((cell.X >> 6, cell.Y >> 6));
        var digest = new StringBuilder("AREA_STEP_RESTRICT_V1|").Append(EvidenceSha256);
        foreach (var (x, y) in kept.OrderBy(sector => sector.Y).ThenBy(sector => sector.X)) digest.Append('|').Append(x).Append(',').Append(y);
        var evidence = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(digest.ToString()))).ToLowerInvariant();
        return new(new(InputIdentity.Kind, InputIdentity.AreaProfile, InputIdentity.Sources, evidence), EvidenceEpoch, kept,
            _terrain.Where(pair => In(pair.Key)).ToDictionary(pair => pair.Key, pair => pair.Value),
            _objects.Where(pair => In(pair.Key)).ToDictionary(pair => pair.Key, pair => pair.Value),
            _walls.Where(pair => In(pair.Key)).ToDictionary(pair => pair.Key, pair => pair.Value));
    }

    public string ProfileId => AreaStepRules.ProfileId;
    public AreaStepInputIdentity InputIdentity { get; }
    public string EvidenceSha256 => InputIdentity.EvidenceSha256;
    public long EvidenceEpoch { get; }
    public CardinalTraversalContext DeclaredContext { get; }
    public IReadOnlyList<(long X, long Y)> AdmittedSectors { get; }
    /// <summary>Every object evaluation, for checks over a whole snapshot.</summary>
    internal IEnumerable<AreaStepObjectEvaluation> ObjectEvaluations => _objects.Values.SelectMany(list => list);
    public int AdmittedCells => _terrain.Count;
    public int TerrainBlockedCells { get; }
    public int TerrainUnknownCells { get; }
    public int ObjectBlockerCells { get; }
    public int UnknownObjects { get; }
    /// <summary>ARC-RENDER-027: the wall and portal edges whose rule a step cannot settle from the T0 evidence (every step across
    /// them is Unknown, or every step but a leaving one), by reason: an unresolved portal's flags, an unlock script, an hour
    /// lock (<c>PORTAL_LOCK_DEPENDS_ON_HOUR</c>), a leaving-only lock whose tiles cannot be read
    /// (<c>PORTAL_LEAVING_TILE_UNRESOLVED</c>), an unsupported opening piece.</summary>
    public IReadOnlyDictionary<string, int> UnknownEdges { get; }
    /// <summary>Walls registered as tile-edge components (each blocks one edge, never its tile).</summary>
    public int WallEdges { get; }
    public bool IsAdmitted(AreaStepCell cell) => _sectors.Contains((cell.X >> 6, cell.Y >> 6));
    /// <summary>The owned terrain verdict of one admitted cell, or null outside the admitted area.</summary>
    public AreaStepTerrainEvidence? Terrain(AreaStepCell cell) => IsAdmitted(cell) && _terrain.TryGetValue(cell, out var evidence) ? evidence : null;

    public AreaStepRequest Request(AreaStepCell from, AreaStepCell to, CardinalTraversalDirection direction) =>
        new(ProfileId, EvidenceSha256, EvidenceEpoch, from, to, direction, DeclaredContext);

    public AreaStepAssessment Assess(AreaStepRequest request) => Assess(request, null);

    /// <summary>ARC-WORLD-051: the assessment with the runtime passage of the doors and windows the caller lists (by object
    /// key) in place of their T0 edge rules; an <see cref="AreaPortalPassage.Unresolved"/> or unlisted portal keeps its T0 rule. A
    /// portal whose T0 evaluation is Unknown has no edge and stays a gap whatever its passage.</summary>
    public AreaStepAssessment Assess(AreaStepRequest request, IReadOnlyDictionary<AreaObjectKey, AreaPortalPassage>? portals)
    {
        ArgumentNullException.ThrowIfNull(request);
        var denial = Validate(request);
        if (denial is not null) return Result(request, CardinalTraversalCoverage.Unsupported, null, denial, null, null, null);
        if (request.Context.PathFlags == 0x1000)
            return Result(request, CardinalTraversalCoverage.Unknown, null, "PATH_BRANCH_UNAVAILABLE", null, null, [new("PATH_BRANCH_UNAVAILABLE")]);

        // ARC-AI-4625: a route plan assesses every step it looks at, so the evidence lists are made only when something goes in them
        // and no query or delegate is built per step.
        List<AreaStepGap>? gaps = null; List<AreaStepObjectEvidence>? objects = null;
        var terrain = _terrain[request.To];
        if (terrain.Coverage != CardinalTraversalCoverage.Supported) (gaps ??= []).Add(new(terrain.ReasonCode, request.To));
        void Collect(AreaStepCell cell, AreaStepObjectRole role)
        {
            if (!_objects.TryGetValue(cell, out var evaluations)) return;
            foreach (var evaluation in evaluations)
            {
                (objects ??= []).Add(new(evaluation, role));
                if (evaluation.Coverage != CardinalTraversalCoverage.Supported) (gaps ??= []).Add(new(evaluation.Reason, cell, evaluation.Key, role));
            }
        }
        // Object-only legs: both diagonal shoulders and the final cell. Shoulder terrain is never consulted.
        var direction = (int)request.Direction;
        if ((direction & 1) == 0)
        {
            Collect(Neighbor(request.From, (direction + 7) % 8), AreaStepObjectRole.CounterClockwiseShoulder);
            Collect(Neighbor(request.From, direction + 1), AreaStepObjectRole.ClockwiseShoulder);
        }
        Collect(request.To, AreaStepObjectRole.Destination);

        // Wall legs: a cardinal step crosses one edge; a diagonal step checks both L-shaped paths
        // around it (counter-clockwise then clockwise, and clockwise then counter-clockwise), four legs.
        AreaObjectKey? wallBlocker = null, windowJump = null;
        // The source tile's walls and portals take part in leaving it: an Unknown one there is a gap.
        if (_objects.TryGetValue(request.From, out var source))
            foreach (var evaluation in source)
                if (evaluation.ObjectType is 0 or 1 && evaluation.Coverage != CardinalTraversalCoverage.Supported)
                    (gaps ??= []).Add(new(evaluation.Reason, request.From, evaluation.Key));
        List<AreaObjectKey>? crossed = null;
        // A leg's edges: the cell's own on the edge, then the next cell's on the opposite edge.
        void Leg(AreaStepCell cell, int edge, bool diagonal)
        {
            if (_walls.TryGetValue(cell, out var here))
                foreach (var t0 in here)
                    if (t0.Edge == edge) Edge(t0, cell, diagonal);
            if (_walls.TryGetValue(Neighbor(cell, edge), out var there))
                foreach (var t0 in there)
                    if (t0.Edge == (edge + 4) % 8) Edge(t0, cell, diagonal);
        }
        void Edge(AreaStepWallEdge t0, AreaStepCell cell, bool diagonal)
        {
            var wall = Runtime(t0);
            // A whole map's portal keeps its raw rotation (a wall never does); each is named once, in leg order.
            if (wall.RawRotation >= 0 && !(crossed ??= []).Contains(wall.Key)) crossed.Add(wall.Key);
            switch (wall.Rule)
            {
                case AreaStepEdgeRule.Legacy when wall.Opening: (gaps ??= []).Add(new("WALL_OPENING_PIECE_UNSUPPORTED", wall.Cell, wall.Key)); break;
                case AreaStepEdgeRule.Legacy or AreaStepEdgeRule.Block: wallBlocker ??= wall.Key; break;
                case AreaStepEdgeRule.Unknown: (gaps ??= []).Add(new(wall.Reason ?? "EDGE_RULE_UNKNOWN", wall.Cell, wall.Key)); break;
                case AreaStepEdgeRule.WindowJump when diagonal: wallBlocker ??= wall.Key; break;
                // ARC-WORLD-021: a critter walker jumps a window on a cardinal step (research ARC-RES-047 W1–W3);
                // a window portal on the same edge still decides through its own rule.
                case AreaStepEdgeRule.WindowJump: windowJump ??= wall.Key; break;
                // ARC-RES-049: a locked portal that only a step leaving a building opens.
                case AreaStepEdgeRule.Leaving:
                    switch (LeavingStepOpens(wall, wall.Cell == cell, request.From))
                    {
                        case true: break;
                        case false when wall.Reason == AreaStepInspector.LockedLeavingOnlyReason: wallBlocker ??= wall.Key; break;
                        case false: (gaps ??= []).Add(new(wall.Reason ?? "EDGE_RULE_UNKNOWN", wall.Cell, wall.Key)); break;
                        case null: (gaps ??= []).Add(new("PORTAL_LEAVING_TILE_UNRESOLVED", wall.Cell, wall.Key)); break;
                    }
                    break;
            }
        }
        if ((direction & 1) == 1) Leg(request.From, direction, false);
        else
        {
            int ccw = (direction + 7) % 8, cw = direction + 1;
            Leg(request.From, ccw, true); Leg(Neighbor(request.From, ccw), cw, true);
            Leg(request.From, cw, true); Leg(Neighbor(request.From, cw), ccw, true);
        }

        if (terrain.Disposition == CardinalTraversalDisposition.Blocked)
            return Result(request, CardinalTraversalCoverage.Supported, CardinalTraversalDisposition.Blocked, "DESTINATION_TERRAIN_BLOCKED", terrain, objects, gaps, windowJump: windowJump, portals: crossed);
        if (wallBlocker is not null)
            return Result(request, CardinalTraversalCoverage.Supported, CardinalTraversalDisposition.Blocked, "WALL_EDGE_BLOCKED", terrain, objects, gaps, wallBlocker, portals: crossed);
        if (objects is not null)
            foreach (var blocker in objects)
                if (blocker.Disposition == CardinalTraversalDisposition.Blocked)
                    return Result(request, CardinalTraversalCoverage.Supported, CardinalTraversalDisposition.Blocked,
                        blocker.Role == AreaStepObjectRole.Destination ? "DESTINATION_OBJECT_BLOCKER" : "SHOULDER_OBJECT_BLOCKER", terrain, objects, gaps,
                        windowJump: windowJump, portals: crossed);
        // The window stays named on a step a host overlay may still open (ARC-WORLD-021).
        if (gaps is not null) return Result(request, CardinalTraversalCoverage.Unknown, null, "REQUIRED_EVIDENCE_UNAVAILABLE", terrain, objects, gaps, windowJump: windowJump, portals: crossed);
        return windowJump is not null
            ? Result(request, CardinalTraversalCoverage.Supported, CardinalTraversalDisposition.Open, "WINDOW_JUMP", terrain, objects, gaps, windowJump: windowJump, portals: crossed)
            : Result(request, CardinalTraversalCoverage.Supported, CardinalTraversalDisposition.Open, "COMPLETE_NONBLOCKING_EVIDENCE", terrain, objects, gaps, portals: crossed);
        AreaStepWallEdge Runtime(AreaStepWallEdge wall) => portals is null || wall.RawRotation < 0 || !portals.TryGetValue(wall.Key, out var passage) ? wall : passage switch
        {
            AreaPortalPassage.Open => wall with { Rule = AreaStepEdgeRule.Pass, Reason = "PORTAL_RUNTIME_OPEN" },
            AreaPortalPassage.LeavingOnly => wall with { Rule = AreaStepEdgeRule.Leaving, Reason = AreaStepInspector.LockedLeavingOnlyReason },
            AreaPortalPassage.Blocked => wall with { Rule = AreaStepEdgeRule.Block, Reason = "PORTAL_RUNTIME_BLOCKED" },
            _ => wall,
        };
    }

    // The lists are this step's own and go to the assessment without a copy.
    private AreaStepAssessment Result(AreaStepRequest request, CardinalTraversalCoverage coverage, CardinalTraversalDisposition? disposition,
        string reason, AreaStepTerrainEvidence? terrain, List<AreaStepObjectEvidence>? objects, List<AreaStepGap>? gaps, AreaObjectKey? wall = null,
        AreaObjectKey? windowJump = null, List<AreaObjectKey>? portals = null) =>
        new(request, InputIdentity, EvidenceEpoch, coverage, disposition, reason, terrain, objects, gaps, wall, windowJump, portals, owned: true);

    private static AreaStepCell Neighbor(AreaStepCell cell, int direction) => new(cell.X + Deltas[direction].Dx, cell.Y + Deltas[direction].Dy);

    /// <summary>ARC-RES-049, read in the original 1.0.7.4 executable (research verification ledger): a closed locked
    /// portal opens for the walking player only when both of its open attempts on the step call it leaving a building.
    /// Each attempt compares the portal's tile P with Q, the tile one step along the portal's raw ART rotation (not the
    /// edge), and leaves when the first of the pair is indoor and the second is not; it exchanges P and Q when its
    /// direction is opposite the rotation or next to opposite. The traversal attempt passes the leg's edge direction, so
    /// it exchanges them exactly when the leg enters P from across; the door or window goal passes the direction from
    /// the walker's tile to P, which is 5 on P itself, so a portal of raw rotation 0..2 is tested in reverse there and
    /// the two attempts never agree. Null when a tile is outside the evidence or not tile or facade art.</summary>
    /// <summary>Whether the portal's tile and the tile beyond it along its rotation are indoor; null when the rotation does not
    /// match the edge or either tile's type cannot be read (every step across the portal is then a gap).</summary>
    private (bool Portal, bool Other)? LeavingTiles(AreaStepWallEdge portal)
    {
        var rotation = portal.RawRotation;
        if (rotation is < 0 or > 7 || (rotation | 1) != portal.Edge) return null;
        return Indoor(Terrain(portal.Cell)) is { } portalIndoor && Indoor(Terrain(Neighbor(portal.Cell, rotation))) is { } otherIndoor
            ? (portalIndoor, otherIndoor) : null;
    }

    /// <summary>ARC-AI-4169 (ledger LV1, LV4): whether the open attempt of a walker standing on <paramref name="walker"/>, the portal's tile or a neighbour of it, counts as leaving a
    /// building through <paramref name="portal"/>; false when the portal has no edge here or its tiles are unresolved.</summary>
    public bool LeavesThroughPortal(AreaObjectKey portal, AreaStepCell walker)
    {
        foreach (var edge in _walls.Values.SelectMany(edges => edges))
        {
            if (edge.Key != portal || LeavingTiles(edge) is not var (portalIndoor, otherIndoor)) continue;
            if (Math.Max(Math.Abs(edge.Cell.X - walker.X), Math.Abs(edge.Cell.Y - walker.Y)) > 1) return false;
            return Leaves(edge.RawRotation, DirectionTo(walker, edge.Cell), portalIndoor, otherIndoor);
        }
        return false;
    }

    private static int DirectionTo(AreaStepCell walker, AreaStepCell portal) =>
        walker == portal ? 5 : Array.IndexOf(Deltas, (Math.Sign(portal.X - walker.X), Math.Sign(portal.Y - walker.Y)));

    private static bool Leaves(int rotation, int direction, bool portalIndoor, bool otherIndoor) =>
        (direction + 4) % 8 == rotation || (direction + 5) % 8 == rotation || (direction + 3) % 8 == rotation
            ? otherIndoor && !portalIndoor
            : portalIndoor && !otherIndoor;

    private bool? LeavingStepOpens(AreaStepWallEdge portal, bool legStartsOnPortal, AreaStepCell walker)
    {
        var rotation = portal.RawRotation;
        if (LeavingTiles(portal) is not var (portalIndoor, otherIndoor)) return null;
        var traversal = Leaves(rotation, legStartsOnPortal ? portal.Edge : (portal.Edge + 4) % 8, portalIndoor, otherIndoor);
        // The walker stands on the step's source, the portal's tile or one of its neighbours (every leg touches it).
        var goal = Leaves(rotation, DirectionTo(walker, portal.Cell), portalIndoor, otherIndoor);
        return traversal && goal;
    }

    /// <summary>The original's tile type: tile art is indoor when bit 8 is clear, facade art when bit 25 is clear.</summary>
    private static bool? Indoor(AreaStepTerrainEvidence? terrain) => terrain?.RawArt is not { } raw ? null : (raw >> 28) switch
    {
        0 => ((raw >> 8) & 1) == 0,
        11 => ((raw >> 25) & 1) == 0,
        _ => null,
    };

    private string? Validate(AreaStepRequest r)
    {
        if (r.ProfileId != ProfileId) return "PROFILE_UNSUPPORTED";
        if (r.EvidenceSha256 != EvidenceSha256) return "EVIDENCE_IDENTITY_MISMATCH";
        if (r.EvidenceEpoch != EvidenceEpoch) return "EPOCH_MISMATCH";
        if ((uint)r.Direction >= 8) return "DIRECTION_UNSUPPORTED";
        // Admission first: admitted cells are bounded, so the deltas below cannot overflow.
        if (!IsAdmitted(r.From)) return "SOURCE_OUTSIDE_ADMITTED_AREA";
        if (!IsAdmitted(r.To)) return "DESTINATION_OUTSIDE_ADMITTED_AREA";
        var dx = r.To.X - r.From.X; var dy = r.To.Y - r.From.Y;
        if (dx == 0 && dy == 0) return "SAME_CELL_UNSUPPORTED";
        if (dx is < -1 or > 1 || dy is < -1 or > 1) return "NONADJACENT_UNSUPPORTED";
        if (dx != Deltas[(int)r.Direction].Dx || dy != Deltas[(int)r.Direction].Dy) return "DIRECTION_MISMATCH";
        var c = r.Context;
        if (c.ContextId != DeclaredContext.ContextId || c.ActorKind != 15 || c.CurrentArtClass != 2 || c.SpellFlags != 0 ||
            (c.PathFlags != 0 && c.PathFlags != 0x1000) || c.Polymorph || c.Editor ||
            c.ActorState != CardinalTraversalActorState.OrdinaryGround || c.SupplementalRegistryCount != 0) return "CONTEXT_UNSUPPORTED";
        // Shoulders of an admitted diagonal lie in the same sector rectangle hull; checked anyway, never assumed.
        if (((int)r.Direction & 1) == 0 && (!IsAdmitted(Neighbor(r.From, ((int)r.Direction + 7) % 8)) || !IsAdmitted(Neighbor(r.From, (int)r.Direction + 1))))
            return "SHOULDER_OUTSIDE_ADMITTED_AREA";
        return null;
    }
}
