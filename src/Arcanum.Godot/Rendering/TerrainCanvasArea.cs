using Arcanum.Presentation;
using Godot;
using Arcanum.Data.Area;
using Arcanum.Data.Lighting;
using Arcanum.Data.Terrain;
using Arcanum.World;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-RENDER-010: the applied hourly pair and the channel of every drawn visual.</summary>
public sealed record AreaAmbientView(AmbientPair Pair, IReadOnlyDictionary<AreaVisualKey, AreaAmbientChannel> Channels)
{
    /// <summary>ARC-RENDER-012 stationary lights of the shown map at this hour; null draws ambient only.</summary>
    public AreaLocalLightView? Local { get; init; }
    /// <summary>ARC-WORLD-017: the light of a moved companion body where it stands now (null for any other command);
    /// absent lights moved bodies by their T0 visual like the plan's.</summary>
    /// <summary>ARC-DEV-335: the second argument is the lighting with the critters' carried lights where they stand now (null: none), which the
    /// delegate lights the body by in place of the map's own.</summary>
    public Func<AreaDrawCommand, AreaLocalLighting?, AreaLitColors?>? Moving { get; init; }
}

/// <summary>ARC-RENDER-036: the covered-tile masks and roofs one submission drew (ARC-RENDER-022), for pixel observations.</summary>
public sealed record AreaVisibleCovers(IReadOnlyList<AreaDrawCommand> Masks, IReadOnlyList<AreaDrawCommand> Roofs)
{
    public static AreaVisibleCovers None { get; } = new(Array.Empty<AreaDrawCommand>(), Array.Empty<AreaDrawCommand>());
}

public partial class TerrainCanvas
{
    private AreaAmbientView? _areaAmbient;
    private IReadOnlyDictionary<AreaObjectKey, AreaWallFade>? _areaWallFades;
    private IReadOnlySet<AreaObjectKey>? _areaHidden;
    // ARC-WORLD-016: bodies drawn where their live actor stands (companions), replacing their T0 command.
    private IReadOnlyList<AreaDrawCommand>? _areaMoving;
    // The same commands, the eye candy parts told from the bodies.
    private AreaPartOrder _areaParts = new(null);
    private IReadOnlySet<AreaObjectKey?> _areaMovingKeys = new HashSet<AreaObjectKey?>();
    private int _areaMovingStamp;
    // ARC-WORLD-017: companions of this map standing on another one; their T0 body is not drawn.
    private IReadOnlySet<AreaObjectKey>? _areaAbsent;
    // ARC-RENDER-022: the roofs drawn after every body (unfilled blocks, with a faded block's corner alphas), the terrain
    // commands an unfaded roof covers (drawn again in black over the terrain: the original leaves them undrawn) and the
    // bodies a roof covers (not drawn).
    private IReadOnlyList<(AreaDrawCommand Command, Vector4? Corners)>? _areaRoofs;
    private IReadOnlyList<AreaDrawCommand>? _areaCoveredTiles;
    private IReadOnlySet<AreaObjectKey>? _areaCovered;
    // ARC-UI-057: the hovered object drawn a second time over itself (0x43C690), or null.
    private AreaObjectKey? _areaHighlight;
    private AreaHoverRingDraw? _areaRing;
    private AreaScenePlan? _area;
    private IReadOnlyDictionary<AreaFrameKey, DecodedAreaFrame>? _areaFrames;
    internal ActorDiagnosticPlacementInput? _areaActorPlacement;
    internal readonly List<AreaDrawItem> _areaItems = new();
    // Upper bound of items that may be shown: [_areaActive, Count) are hidden and
    // released. The pool is bounded by AreaPoolFloor / twice the visible count.
    internal int _areaActive;
    private const int AreaPoolFloor = 256;
    private const int AreaPoolTrimPerUpdate = 1024;
    private AreaUprightOrder? _areaUpright;
    // ARC-RENDER-3417: the same grid over the bodies, so a view orders only the bodies near it, not the whole map's.
    private AreaVisibilityIndex? _areaBodyIndex;
    // Non-upright commands (phase < 4) in plan order and a coarse grid over them, so a
    // moving view does not scan every command; the exact intersection test is unchanged.
    private AreaDrawCommand[] _areaFlat = Array.Empty<AreaDrawCommand>();
    private AreaVisibilityIndex? _areaIndex;
    private readonly AreaMappingCache _areaMappings = new();
    // Terrain drawn as pre-composed chunks when the plan admits it (exact under the
    // nearest rule; see docs/rendering/area-viewer.md); null keeps
    // per-command terrain items.
    private AreaTerrainChunks? _areaChunks;
    private readonly AreaChunkTextureCache _areaChunkTextures = new();
    private readonly Dictionary<AreaDrawCommand, AreaChunkPart> _areaChunkCommands = new(ReferenceEqualityComparer.Instance);
    private readonly List<AreaChunkPart> _areaChunkParts = new();
    internal bool AreaTerrainChunksEnabled { get; set; } = true;
    /// <summary>Terrain chunk items in the current submission, 0 when terrain is drawn per command.</summary>
    public int AreaChunkCount => Current(ref _areaChunkCount);
    public int AreaChunkLevel => Current(ref _areaChunkLevel);
    private int _areaChunkCount, _areaChunkLevel;
    internal long AreaChunkCreatedCount { get { EnsureAreaView(); return _areaChunkTextures.CreatedCount; } }
    internal long AreaChunkDisposedCount { get { EnsureAreaView(); return _areaChunkTextures.DisposedCount; } }
    /// <summary>Resident terrain chunk textures and their RGBA bytes.</summary>
    public int AreaChunkResidentCount { get { EnsureAreaView(); return _areaChunkTextures.Count; } }
    public long AreaChunkResidentBytes { get { EnsureAreaView(); return _areaChunkTextures.Bytes; } }
    /// <summary>Whether terrain can be drawn as chunks at all (plan admitted, not disabled).</summary>
    public bool AreaTerrainChunked => AreaTerrainChunksEnabled && _areaChunks is not null;

    internal static readonly AreaObjectKey ActorSentinel = new("controlled-session", 5051, AreaSourceKind.Mobile, null, int.MaxValue, 0, "controlled-session", 0);
    public Action<Exception>? AreaFailure { get; set; }
    public int AreaVisibleCount => Current(ref _areaVisibleCount);
    private int _areaVisibleCount;
    internal int AreaPoolCount { get { EnsureAreaView(); return _areaItems.Count; } }
    internal long AreaMappingCreatedCount { get { EnsureAreaView(); return _areaMappings.CreatedCount; } }
    /// <summary>Index rows resident in the shared cache (ARC-RENDER-032 smoke).</summary>
    internal int AreaMappingRows { get { EnsureAreaView(); return _areaMappings.Count; } }
    public int AreaCulledCount => (_area?.Commands.Count ?? 0) - AreaVisibleCount;
    public IReadOnlyList<AreaDrawCommand> AreaVisibleCommands => Current(ref _areaVisibleCommands);
    private IReadOnlyList<AreaDrawCommand> _areaVisibleCommands = Array.Empty<AreaDrawCommand>();
    /// <summary>ARC-RENDER-3417: the last submission's counts for the status line, which asks for no rebuild (it may run before the frame's camera update).</summary>
    internal (int Visible, int Culled, int Chunks, int ChunkLevel, int ResidentChunks, long ResidentBytes) AreaStatusCounts
        => (_areaVisibleCount, (_area?.Commands.Count ?? 0) - _areaVisibleCount, _areaChunkCount, _areaChunkLevel, _areaChunkTextures.Count, _areaChunkTextures.Bytes);
    private (Rect2 View, Transform2D Transform, ActorDiagnosticDrawCommand Actor,
        ActorDiagnosticPlacementInput Placement, bool ActorVisible, bool BodiesVisible, bool Chunks, int Moving, AreaObjectKey? Highlight, AreaHoverRingDraw? Ring, bool HideCritters, AreaShadowSettings? Shadows)? _areaView;

    /// <summary>ARC-UI-057 (ledger OH2, OH3): the hovered portal, container, scenery or item, drawn once more after the bodies and before the
    /// roofs, additive with the constant colour (200, 200, 200) and unlit, without its alpha modes (0x43C690 masks them off); null none.</summary>
    internal AreaObjectKey? AreaHighlight
    {
        get => _areaHighlight;
        set
        {
            if (_areaHighlight == value) return;
            _areaHighlight = value;
            RequestAreaView();
        }
    }
    /// <summary>The colour the highlight's source pixels are multiplied by before they are added.</summary>
    internal static readonly Color AreaHighlightColour = Color.Color8(AreaHoverWindow.HighlightLevel, AreaHoverWindow.HighlightLevel, AreaHoverWindow.HighlightLevel);
    internal AreaDrawCommand? _areaHighlightDrawn;

    /// <summary>ARC-UI-1117 (ledger OH2, OH4): the rings of the hovered critter or trap, drawn under every body (after the terrain) and over every
    /// body (before the roofs), additive and tinted by the ring colour; null none. The frames must be in the frame repository the area was published with.</summary>
    internal AreaHoverRingDraw? AreaRing
    {
        get => _areaRing;
        set
        {
            if (_areaRing == value) return;
            _areaRing = value;
            RequestAreaView();
        }
    }
    internal (AreaDrawCommand? Under, AreaDrawCommand? Over) _areaRingDrawn;
    internal readonly HoverRingPictures _ringPictures = new();

    public void PublishArea(AreaLoadResult area, ActorDiagnosticScenePlan actor, ActorDiagnosticPlacementInput placement, TerrainTextureCache textures)
        => PublishArea(area.Plan, area.Frames, actor, placement, textures);

    // Same production compositor, accepting the immutable numeric plan and
    // retained frame repository separately for independently authored fixtures.
    internal void PublishArea(AreaScenePlan plan, IReadOnlyDictionary<AreaFrameKey, DecodedAreaFrame> frames,
        ActorDiagnosticScenePlan actor, ActorDiagnosticPlacementInput placement, TerrainTextureCache textures)
    {
        // ARC-DEV-380: the canvas's own share of a publication (steps print as canvas.publish.NAME, the first view as canvas.view.NAME).
        // Only a publication of a new plan is timed; the others (a moved hero, a changed body) are per-frame.
        using var lap = PerfProbe.Enabled && (!ReferenceEquals(_area, plan) || !ReferenceEquals(_areaFrames, frames)) ? PerfProbe.Lap("canvas.publish") : null;
        lap?.Step("chunks");
        // ARC-RENDER-3417: another map, frame repository or texture cache is built at once; a republication of the same ones waits for the frame's rebuild.
        var replaced = !ReferenceEquals(_textures, textures) || !ReferenceEquals(_area, plan) || !ReferenceEquals(_areaFrames, frames);
        if (!ReferenceEquals(_textures, textures)) _areaView = null;
        if (!ReferenceEquals(_area, plan) || !ReferenceEquals(_areaFrames, frames))
        {
            _areaPerfView = true;
            var chunks = AreaTerrainChunks.TryCreate(plan, frames);
            _areaView = null; _areaChunkTextures.Clear(); _areaChunks = chunks; _areaChunkChannels.Clear(); _hdChunkQueries.Clear();
            if (_area is not null) ReleaseAreaHd(); // a map change releases the previous map's HD textures
        }
        lap?.Step("upright");
        // ARC-RENDER-5115: a new plan takes the indexes the load worker built (or builds them here when none were prepared).
        if (!ReferenceEquals(_area, plan) || _areaUpright is null || _areaIndex is null)
        {
            var indexes = AreaPlanIndexes.For(plan);
            _areaUpright = indexes.Upright; _areaBodyIndex = indexes.BodyIndex; _areaFlat = indexes.Flat; _areaIndex = indexes.FlatIndex;
        }
        lap?.Step("index");
        _plan = null; _staticPlan = null;
        _area = plan; _areaFrames = frames; _actorPlan = actor; _areaActorPlacement = placement; _textures = textures;
        lap?.Step("view");
        if (replaced) UpdateAreaVisible(); else { _areaViewHeld = false; RequestAreaView(); }
        QueueRedraw();
    }
    /// <summary>Applies a new ambient pair to every item from the next submission (null draws source
    /// pixels unlit). Only the per-item multiplier changes; plan, frames and index rows are reused.</summary>
    public void SetAreaAmbient(AreaAmbientView? ambient)
    {
        if (Equals(_areaAmbient, ambient)) return;
        if (!ReferenceEquals(_areaAmbient?.Channels, ambient?.Channels)) _areaChunkChannels.Clear();
        _areaAmbient = ambient; InvalidateAreaView();
    }
    /// <summary>ARC-RENDER-011: the wall check's fade of each wall from the next submission (null or absent = opaque).
    /// Only the per-item alpha changes; plan, order and index rows are reused.</summary>
    public void SetAreaWallFades(IReadOnlyDictionary<AreaObjectKey, AreaWallFade>? fades)
    {
        if (ReferenceEquals(_areaWallFades, fades)) return;
        _areaWallFades = fades; InvalidateAreaView();
    }
    /// <summary>ARC-UI-004: bodies no longer in the world (items the PC took) from the next submission; null = none.</summary>
    public void SetAreaHidden(IReadOnlySet<AreaObjectKey>? hidden)
    {
        if (ReferenceEquals(_areaHidden, hidden)) return;
        _areaHidden = hidden; InvalidateAreaView();
    }
    internal IReadOnlySet<AreaObjectKey>? AreaHidden => _areaHidden;

    /// <summary>ARC-WORLD-096: the union of the drawn rectangles of an object's T0 body in the published plan (canvas space), or null
    /// when the plan draws none for it (the restock's screen test, 0x43DFD0).</summary>
    internal Rect2? AreaBodyRect(AreaObjectKey key)
    {
        if (_area is null) return null;
        Rect2? union = null;
        foreach (var command in _area.Commands)
            if (command.Identity == key)
            {
                var rect = new Rect2(command.Destination.X, command.Destination.Y, command.Destination.Width, command.Destination.Height);
                union = union is { } sum ? sum.Merge(rect) : rect;
            }
        return union;
    }
    /// <summary>ARC-RENDER-022: the roof state from the next submission (null = no roofs).</summary>
    public void SetAreaRoofs(IReadOnlyList<(AreaDrawCommand Command, Vector4? Corners)>? roofs, IReadOnlyList<AreaDrawCommand>? coveredTiles,
        IReadOnlySet<AreaObjectKey>? coveredBodies)
    {
        if (ReferenceEquals(_areaRoofs, roofs) && ReferenceEquals(_areaCoveredTiles, coveredTiles) && ReferenceEquals(_areaCovered, coveredBodies)) return;
        _areaRoofs = roofs; _areaCoveredTiles = coveredTiles; _areaCovered = coveredBodies; InvalidateAreaView();
    }
    /// <summary>The faded walls under a faded roof (<see cref="AreaRoofWalls.LeftOut"/>), not drawn from the next submission, nor is the eye candy on them (null = none).</summary>
    public void SetAreaWallsLeftOut(IReadOnlySet<AreaObjectKey>? walls)
    {
        if (ReferenceEquals(_areaWallsLeftOut, walls)) return;
        _areaWallsLeftOut = walls; InvalidateAreaView();
    }
    private IReadOnlySet<AreaObjectKey>? _areaWallsLeftOut;
    /// <summary>ARC-RENDER-022: the frames of the roofs and covered-tile masks the last submission drew per item.</summary>
    public IReadOnlySet<AreaFrameKey> AreaVisibleRoofFrames => Current(ref _areaVisibleRoofFrames);
    private IReadOnlySet<AreaFrameKey> _areaVisibleRoofFrames = new HashSet<AreaFrameKey>();
    /// <summary>ARC-RENDER-036: what the last submission drew over <see cref="AreaVisibleCommands"/> outside that list: the
    /// covered-tile masks (over the terrain only) and the roofs (over everything), in draw order.</summary>
    public AreaVisibleCovers AreaVisibleCovers => Current(ref _areaVisibleCovers);
    private AreaVisibleCovers _areaVisibleCovers = AreaVisibleCovers.None;
    public int AreaVisibleRoofCount => Current(ref _areaVisibleRoofCount);
    private int _areaVisibleRoofCount;
    /// <summary>ARC-WORLD-016: moved body commands from the next submission (null or empty = every body at T0).</summary>
    public void SetAreaMovingBodies(IReadOnlyList<AreaDrawCommand>? moving)
    {
        if (moving is null or { Count: 0 } && _areaMoving is null or { Count: 0 }) return;
        if (_areaMoving is { } old && moving is { } next && old.SequenceEqual(next)) return;
        _areaMoving = moving; _areaParts = new(moving); _areaMovingKeys = (moving ?? []).Select(command => command.Identity).ToHashSet();
        if (_areaHeldLight.Count > _areaMovingKeys.Count + 1) _areaHeldLight.Prune(key => key == ActorSentinel || _areaMovingKeys.Contains(key));
        _areaMovingStamp++; InvalidateAreaView();
    }
    // ARC-MAGIC-045: the body styles the object flags a spell wrote ask for (don't-draw, invisible, translucent, shrunk), by body; the actor's own is applied to its marker.
    private IReadOnlyDictionary<AreaObjectKey, AreaBodyStyle>? _areaBodyStyles;
    private AreaBodyStyle? _actorBodyStyle;

    /// <summary>ARC-MAGIC-045: the bodies drawn other than the data says (<see cref="AreaBodyStyleRules"/>), and the actor's; an equal set changes nothing.</summary>
    public void SetAreaBodyStyles(IReadOnlyDictionary<AreaObjectKey, AreaBodyStyle>? styles, AreaBodyStyle? actor)
    {
        if (styles is { Count: 0 }) styles = null;
        if (actor == AreaBodyStyle.Plain) actor = null;
        var same = actor == _actorBodyStyle && (styles is null ? _areaBodyStyles is null : _areaBodyStyles is { } old && old.Count == styles.Count && styles.All(p => old.TryGetValue(p.Key, out var o) && o == p.Value));
        if (same) return;
        _areaBodyStyles = styles; _actorBodyStyle = actor;
        _areaMovingStamp++; InvalidateAreaView();
    }

    internal IReadOnlyDictionary<AreaObjectKey, AreaBodyStyle>? AreaBodyStyles => _areaBodyStyles;

    private bool _flatWadingLowestRows;
    /// <summary>Whether of a flat body in water only the lowest rows are drawn (<see cref="AreaFlatBodies"/>, the rule switch <c>FlatWadingShowsLowestRowsOnly</c>).</summary>
    internal bool FlatWadingLowestRows
    {
        get => _flatWadingLowestRows;
        set { if (_flatWadingLowestRows != value) { _flatWadingLowestRows = value; InvalidateAreaView(); } }
    }

    private bool _heroLiesFlat;
    /// <summary>Whether the hero's body lies flat, as a dead one does (<see cref="AreaHeroKnockdownHost.LiesFlat"/>): under everybody upright, and in water see-through as a whole.</summary>
    internal bool HeroLiesFlat
    {
        get => _heroLiesFlat;
        set { if (_heroLiesFlat != value) { _heroLiesFlat = value; InvalidateAreaView(); } }
    }

    // The style of a command's body: the actor marker's, or the body's by identity (null: as drawn).
    private AreaBodyStyle? BodyStyleOf(AreaDrawCommand command) =>
        command.Identity is not { } key ? null : key == ActorSentinel ? _actorBodyStyle : _areaBodyStyles is { } styles && styles.TryGetValue(key, out var style) ? style : null;

    /// <summary>A spell keeps the body from being drawn.</summary>
    internal bool AreaBodyUnseen(AreaDrawCommand command) => BodyStyleOf(command) is { Drawn: false };

    /// <summary>ARC-INPUT-5724: a body's command in the rectangle its run-time style draws it in, for the pick (<see cref="AreaBodyStyleRules.Picked"/>).</summary>
    internal AreaDrawCommand AreaPickedBody(AreaDrawCommand command) => BodyStyleOf(command) is { } style ? AreaBodyStyleRules.Picked(command, style) : command;

    /// <summary>ARC-WORLD-017: this map's companions that stand on another map, from the next submission (null = none).</summary>
    public void SetAreaAbsent(IReadOnlySet<AreaObjectKey>? absent)
    {
        if (absent is null or { Count: 0 } && _areaAbsent is null or { Count: 0 }) return;
        if (_areaAbsent is { } old && absent is { } next && old.SetEquals(next)) return;
        _areaAbsent = absent; InvalidateAreaView();
    }
    /// <summary>ARC-RENDER-018 smoke seam: one body left out of the next submissions (null = none), so the native blend
    /// observation can read the pixels beneath it.</summary>
    internal AreaObjectKey? AreaSmokeOmitted
    {
        get => _areaSmokeOmitted;
        set { if (_areaSmokeOmitted == value) return; _areaSmokeOmitted = value; InvalidateAreaView(); }
    }
    private AreaObjectKey? _areaSmokeOmitted;
    // ARC-RENDER-022: a body a roof covers is not drawn (the pick does not test the cover).
    internal bool AreaHiddenOf(AreaDrawCommand command) => command.Identity is { } key && (_areaHidden?.Contains(key) == true || _areaAbsent?.Contains(key) == true
        || key == _areaSmokeOmitted || _areaCovered?.Contains(key) == true || _areaWallsLeftOut is { Count: > 0 } left && (left.Contains(key) || command.PartOwner is { } owner && left.Contains(owner)));
    /// <summary>ARC-WORLD-037 smoke seam: whether a roof covers the body (it is then not drawn, as in the original).</summary>
    internal bool AreaRoofCovers(AreaObjectKey key) => _areaCovered?.Contains(key) == true;
    internal AreaWallFade AreaWallFadeOf(AreaDrawCommand command)
        => command.Identity is { } key && _areaWallFades is { } fades && fades.TryGetValue(key, out var fade) ? fade : AreaWallFade.None;
    // One ambient multiplier per chunk item: a chunk whose terrain is on one channel is one item; a mixed one
    // (ARC-RENDER-3438) is one item per channel, each texture holding the texels whose winning command is on that
    // channel, so every texel keeps the light of its per-command draw.
    private readonly Dictionary<(int X, int Y), AreaAmbientChannel[]> _areaChunkChannels = new();
    private static readonly AreaAmbientChannel[] UnlitChunk = [AreaAmbientChannel.Unlit];
    private AreaAmbientChannel[] AreaChunkChannels((int X, int Y) chunk)
    {
        if (_areaAmbient is not { } ambient) return UnlitChunk;
        if (!_areaChunkChannels.TryGetValue(chunk, out var known))
            _areaChunkChannels[chunk] = known = _areaChunks!.ChannelsIn(chunk, ambient.Channels);
        return known;
    }
    /// <summary>ARC-RENDER-3438: whether the last submission drew a chunk as channel layers.</summary>
    internal bool AreaChunkSplit => Current(ref _areaChunkSplit);
    private bool _areaChunkSplit;
    /// <summary>ARC-RENDER-3438 self-test seam: the chunk textures drawn by the last submission (more than the chunks when one is split).</summary>
    internal int AreaChunkItemCount { get { EnsureAreaView(); return _areaChunkParts.Count; } }
    // ARC-RENDER-012: terrain under a light lattice samples it per pixel; bodies take the source's object
    // colour (walls a two-end gradient), the actor its colour at the current placement.
    // ARC-RENDER-2298: Weight is the colour without the carried lights (null: the item's own colour), what the relit night weight reads; the carried lights are the relit look's own light list.
    // ARC-RENDER-5680: a moved body and the hero are lit at the offsets their colour was last sampled at, as the original keeps it inside a tile.
    internal readonly AreaHeldLight _areaHeldLight = new();
    private AreaDrawCommand HeldLight(AreaDrawCommand command)
    {
        if (command.Identity is not { } key || _areaAmbient is not { } ambient || (_areaCarriedNow ?? ambient.Local?.Lighting) is not { } lighting) return command;
        var (x, y) = _areaHeldLight.Offsets(key, command.MapX, command.MapY, command.StepOffsetX, command.StepOffsetY, lighting, ambient.Pair);
        return (x, y) == (command.StepOffsetX, command.StepOffsetY) ? command : command with { StepOffsetX = x, StepOffsetY = y };
    }
    internal ActorDiagnosticPlacementInput HeldLight(ActorDiagnosticPlacementInput placement)
    {
        if (placement.MapX is not { } cellX || placement.MapY is not { } cellY || _areaAmbient is not { } ambient || (_areaCarriedNow ?? ambient.Local?.Lighting) is not { } lighting) return placement;
        var (x, y) = _areaHeldLight.Offsets(ActorSentinel, checked(lighting.Chart.OriginX + cellX), checked(lighting.Chart.OriginY + cellY),
            placement.InstanceOffsetX ?? 0, placement.InstanceOffsetY ?? 0, lighting, ambient.Pair);
        return placement with { InstanceOffsetX = x, InstanceOffsetY = y };
    }
    private (Color Left, Color Right, AreaLatticeBinding? Lattice, AreaCarriedBinding? Carried, Color? Weight) AreaItemLight(AreaDrawCommand command, bool isActor)
    {
        static Color Lit(AmbientColor color) => new(color.R / 255f, color.G / 255f, color.B / 255f);
        // ARC-RENDER-5610 (0x442520, ledger BL2): an additive body, the hero's too, loses every colour mode: it is drawn unlit, whatever the light of its cell.
        if (command.Additive && command.Identity is not null) return (Colors.White, Colors.White, null, null, null);
        // ARC-WORLD-017: a moved companion body is lit where it stands, by its own visual (it may come from another map).
        if (!isActor && _areaAmbient?.Moving is { } moving && _areaMovingKeys.Contains(command.Identity) && HeldLight(command) is var held && moving(held, _areaCarriedNow) is { } lit)
        {
            // ARC-RENDER-4188 (review): with carried lights in the view the colour holds them, so the relit look's weight is the same body without them (ARC-RENDER-2298).
            var weight = _areaCarriedNow is not null && moving(held, null) is { } plain ? Lit(plain.Left) : (Color?)null;
            return (Lit(lit.Left), Lit(lit.Right), null, null, weight);
        }
        var ambient = AreaAmbientColor(command, isActor);
        if (_areaAmbient?.Local is not { } local) return (ambient, ambient, null, null, null);
        // ARC-DEV-335 (V7d): the carried lights of the critters stand where the critters stand now, so they are added at draw time to
        // the cached view's colour, not built into it.
        var pair = _areaAmbient.Pair;
        if (isActor)
        {
            var placement = HeldLight(_areaActorPlacement!);
            var plain = Lit(local.Actor(placement));
            var actor = _areaCarriedNow is { } carriedActor ? Lit(carriedActor.Actor(placement, pair)) : plain;
            return (actor, actor, null, null, plain);
        }
        if (command.Identity is not null)
        {
            if (!local.Bodies.TryGetValue(command.Visual, out var body)) throw new InvalidOperationException("AREA_LIGHT_BODY_REQUIRED");
            var plainBody = Lit(body.Left);
            if (_areaCarriedNow is { } carried && _areaAmbient.Channels.TryGetValue(command.Visual, out var channel))
                body = carried.AddCarried(command, command.Unlit ? AreaAmbientChannel.Unlit : channel, pair, body);
            return (Lit(body.Left), Lit(body.Right), null, null, plainBody);
        }
        // Terrain (tiles, facades, their chunks) is always on the indoor or outdoor channel.
        return (ambient, ambient, local.Lattice is { } lattice ? AreaLattice(lattice) : null, _areaCarriedBinding, null);
    }
    // ARC-DEV-335: the critters' carried lights as the view of the current submission (null: none), made from the hero's placement by the host.
    private Func<ActorDiagnosticPlacementInput, TerrainRect, AreaLocalLighting?>? _areaCarried;
    internal AreaLocalLighting? _areaCarriedNow;
    // The carried lights' lattice of the current submission, made once for all its terrain items.
    internal AreaCarriedBinding? _areaCarriedBinding;
    /// <summary>ARC-WORLD-1149: where the hero is drawn now, for the light a check reads at a cell (null: no area is shown).</summary>
    internal ActorDiagnosticPlacementInput? AreaActorPlacementNow => _areaActorPlacement;
    internal (StationaryLightLattice Lattice, byte[] Lighter, byte[] Darker, Vector2I Size, AreaCarriedBinding Binding)? _areaCarriedLattice;
    /// <summary>ARC-DEV-335 (V7d, ledger LT12): the lighting with the critters' carried lights, made from the hero's placement at each
    /// submission (the hero's light moves with it); null draws no carried light. The terrain, the bodies and the actor take it from the next
    /// submission.</summary>
    public void SetAreaCarried(Func<ActorDiagnosticPlacementInput, TerrainRect, AreaLocalLighting?>? carried)
    {
        if (ReferenceEquals(_areaCarried, carried)) return;
        _areaCarried = carried; _areaCarriedNow = null; _areaCarriedBinding = null; InvalidateAreaView();
    }
    private AreaCarriedBinding AreaCarried(StationaryLightLattice lattice)
    {
        if (_areaCarriedLattice is { } known && ReferenceEquals(known.Lattice, lattice)) return known.Binding;
        var (lighter, darker, bounds) = LatticeRows(lattice);
        // ARC-RENDER-3427: a walking light changes the lattice's columns and rows every few frames. The textures are larger than the lattice
        // and are made again only when it outgrows them or they are far larger than needed, so the terrain items keep their binding; the bounds go to the view state.
        var (width, height) = AreaCarriedTexels.Size(_areaCarriedLattice?.Size.X ?? 0, _areaCarriedLattice?.Size.Y ?? 0, bounds.Z, bounds.W);
        var size = new Vector2I(width, height);
        lighter = AreaCarriedTexels.Lay(lighter, bounds.Z, bounds.W, width, height);
        darker = AreaCarriedTexels.Lay(darker, bounds.Z, bounds.W, width, height);
        // The carried lattice is made again at every submission, mostly with the rows already shown.
        if (_areaCarriedLattice is { } shown && shown.Size == size)
        {
            Rewrite(shown.Binding.Lighter, size, shown.Lighter, lighter); Rewrite(shown.Binding.Darker, size, shown.Darker, darker);
            var kept = shown.Binding.Lattice == bounds ? shown.Binding : shown.Binding with { Lattice = bounds };
            _areaCarriedLattice = (lattice, lighter, darker, size, kept); return kept;
        }
        DisposeAreaCarried();
        var binding = new AreaCarriedBinding(LatticeTexture(size, lighter), LatticeTexture(size, darker), bounds);
        _areaCarriedLattice = (lattice, lighter, darker, size, binding); return binding;
    }
    private void DisposeAreaCarried()
    {
        if (_areaCarriedLattice is { } old) { old.Binding.Lighter.Dispose(); old.Binding.Darker.Dispose(); }
        _areaCarriedLattice = null;
    }
    private (StationaryLightLattice Lattice, byte[] Lighter, byte[] Darker, AreaLatticeBinding Binding)? _areaLattice;
    private AreaLatticeBinding AreaLattice(StationaryLightLattice lattice)
    {
        if (_areaLattice is { } known && ReferenceEquals(known.Lattice, lattice)) return known.Binding;
        var (lighter, darker, bounds) = LatticeRows(lattice);
        if (_areaLattice is { } shown && SameSize(shown.Binding.Lattice, bounds))
        {
            Rewrite(shown.Binding.Lighter, Nodes(bounds), shown.Lighter, lighter); Rewrite(shown.Binding.Darker, Nodes(bounds), shown.Darker, darker);
            var kept = shown.Binding.Lattice == bounds ? shown.Binding : shown.Binding with { Lattice = bounds };
            _areaLattice = (lattice, lighter, darker, kept); return kept;
        }
        DisposeAreaLattice();
        var binding = new AreaLatticeBinding(LatticeTexture(Nodes(bounds), lighter), LatticeTexture(Nodes(bounds), darker), bounds);
        _areaLattice = (lattice, lighter, darker, binding); return binding;
    }
    // Materials still holding the textures keep their own references; this drops the canvas's.
    private void DisposeAreaLattice()
    {
        if (_areaLattice is { } old) { old.Binding.Lighter.Dispose(); old.Binding.Darker.Dispose(); }
        _areaLattice = null;
    }
    // ARC-RENDER-3362: a lattice the shown textures hold (the map's: of exactly their size; the carried lights': ARC-RENDER-3427) is written into them (nothing where the rows are the same), so the binding stays and the terrain
    // items send nothing for it: a new pair of textures made every one of them (hundreds) send its light again, at every submission under a carried light.
    private static (byte[] Lighter, byte[] Darker, Vector4I Bounds) LatticeRows(StationaryLightLattice lattice) =>
        (lattice.Lighter.ToArray(), lattice.Darker.ToArray(), new(lattice.FirstColumn, lattice.FirstRow, lattice.Columns, lattice.Rows));
    private static bool SameSize(Vector4I shown, Vector4I next) => shown.Z == next.Z && shown.W == next.W;
    private static Vector2I Nodes(Vector4I bounds) => new(bounds.Z, bounds.W);
    private static Image LatticeImage(Vector2I size, byte[] rows) => Image.CreateFromData(size.X, size.Y, false, Image.Format.Rgba8, rows);
    private static ImageTexture LatticeTexture(Vector2I size, byte[] rows)
    {
        using HeldImage image = LatticeImage(size, rows);
        return ImageTexture.CreateFromImage(image);
    }
    private static void Rewrite(ImageTexture texture, Vector2I size, byte[] shown, byte[] next)
    {
        if (shown.AsSpan().SequenceEqual(next)) return;
        using HeldImage image = LatticeImage(size, next);
        texture.Update(image);
    }
    private Color AreaRoofLight()
    {
        if (_areaAmbient is not { } ambient) return Colors.White;
        var color = ambient.Pair.Outdoor;
        return new Color(color.R / 255f, color.G / 255f, color.B / 255f);
    }
    // The actor is a critter: outdoor channel (the source's palette callback), like other bodies.
    private Color AreaAmbientColor(AreaDrawCommand command, bool isActor)
    {
        if (_areaAmbient is not { } ambient) return Colors.White;
        var channel = isActor ? AreaAmbientChannel.Outdoor
            : _areaChunkCommands.TryGetValue(command, out var part) ? part.Channel
            : ambient.Channels.TryGetValue(command.Visual, out var found) ? found : throw new InvalidOperationException("AREA_AMBIENT_VISUAL_REQUIRED");
        var color = channel switch
        {
            AreaAmbientChannel.Outdoor => ambient.Pair.Outdoor,
            AreaAmbientChannel.Indoor => ambient.Pair.Indoor,
            _ => AmbientColor.Neutral,
        };
        return new Color(color.R / 255f, color.G / 255f, color.B / 255f);
    }
    /// <summary>ARC-RENDER-4188 smoke seam: the colour the last submission lights a body command with (left end).</summary>
    internal (Color Left, Color? Weight) AreaBodyColorForSmoke(AreaDrawCommand command) { EnsureAreaView(); var light = AreaItemLight(command, false); return (light.Left, light.Weight); }
    public override void _Process(double delta)
    {
        _areaViewFrame = Engine.GetProcessFrames();
        if (_area is null) { ProcessWorldHd(); return; }
        RebuildAreaView();
    }
    // ARC-RENDER-3417: the view is rebuilt once a frame, by this node's _Process, which runs after the viewer's own update has published the
    // frame's selection and set the camera. A publication that comes after it (a deferred call, a later node's update) queues a rebuild for
    // the same frame, so it is drawn no later than before. A read of the submission after a publication rebuilds first, unless another
    // input changed since: that one may belong to a plan not yet published (a map change binds the new map's light before its plan), so
    // the read then answers with the last submission.
    private ulong _areaViewFrame = ulong.MaxValue;
    private bool _areaViewStale, _areaViewQueued, _areaViewHeld;
    // _areaViewHeld: another input changed the view since the last publication, so a read answers with the last submission until the canvas's
    // own update rebuilds; a later highlight or ring change does not turn the read into a rebuild over a plan not yet published.
    internal void InvalidateAreaView() { _areaView = null; _areaViewStale = false; _areaViewHeld = true; QueueRedraw(); }
    /// <summary>ARC-RENDER-3417 self-test seam: the visible-view rebuilds made so far.</summary>
    internal long AreaRebuildCount { get; private set; }
    private void RequestAreaView()
    {
        if (_areaViewHeld) return;
        _areaViewStale = true;
        if (_areaViewQueued || _areaViewFrame != Engine.GetProcessFrames()) return;
        _areaViewQueued = true;
        Callable.From(RebuildQueuedAreaView).CallDeferred();
    }
    private void RebuildQueuedAreaView()
    {
        _areaViewQueued = false;
        if (IsInstanceValid(this)) RebuildAreaView();
    }
    internal void EnsureAreaView() { if (_areaViewStale) RebuildAreaView(); }
    internal void RebuildAreaView()
    {
        try { UpdateAreaVisible(); }
        catch (Exception error) { AreaFailure?.Invoke(error); }
    }
    internal T Current<T>(ref T submitted) { EnsureAreaView(); return submitted; }
    // ARC-DEV-380: set by a publication of a new plan; the first full view after it is timed (canvas.view.NAME).
    private bool _areaPerfView;
    /// <summary>ARC-RENDER-3063: the town-map render draws no critter body (NPCs and monsters, fallen ones included); scenery, doors and items stay.</summary>
    internal bool HideCritters { get => _hideCritters; set { if (_hideCritters == value) return; _hideCritters = value; InvalidateAreaView(); } }
    private bool _hideCritters;
    // ARC-RENDER-3416: the view's shared inputs, and which node's state each slot of a new submission takes.
    private readonly AreaViewState _areaViewState = new();
    private readonly AreaSlotAssignment<AreaSlotKey> _areaSlots = new();
    private readonly List<AreaSlotKey> _areaSlotKeys = new();
    private AreaItemState[] _areaStates = [];
    // Part tells the channel layers of one split chunk apart (they share their place).
    private readonly record struct AreaSlotKey(int Layer, AreaObjectKey? Identity, TerrainRect Place, AreaAmbientChannel? Part);
    private void MoveAreaStates()
    {
        var source = _areaSlots.Assign(_areaSlotKeys, _areaItems.Count);
        if (_areaStates.Length < _areaItems.Count) _areaStates = new AreaItemState[Math.Max(_areaItems.Count, 2 * _areaStates.Length)];
        for (var index = 0; index < _areaItems.Count; index++) _areaStates[index] = _areaItems[index].State;
        for (var index = 0; index < _areaItems.Count; index++) _areaItems[index].Use(_areaStates[source[index]]);
        Array.Clear(_areaStates); // no state is held here after its node is freed
    }
    private void UpdateAreaVisible()
    {
        if (!IsInsideTree() || _area is null || _areaFrames is null || _textures is null || _actorPlan is null || _areaActorPlacement is null) return;
        _areaViewHeld = false;
        _areaViewStale = false; // first, so a read made while rebuilding (a failure's status) asks for no second one
        var view = GetViewport().GetVisibleRect(); var inverse = GetViewport().GetCanvasTransform().AffineInverse();
        var state = (view, GetViewport().GetCanvasTransform(), _actorPlan.Current, _areaActorPlacement, _showActor, _showStatics, AreaTerrainChunksEnabled, _areaMovingStamp, _areaHighlight, _areaRing, HideCritters, _areaShadowSettings);
        // Pending HD frames that became ready rebind the same view (ARC-RENDER-014).
        if (_areaView == state && !HdRefreshDue()) { TrimAreaPool(); return; }
        // ARC-RENDER-3126: with the timing probe on, the rebuild's milliseconds (what a pushed lighting view costs at the next draw) are counted.
        var rebuildStart = PerfProbe.Enabled ? System.Diagnostics.Stopwatch.GetTimestamp() : 0L;
        AreaRebuildCount++;
        using var lap = _areaPerfView && PerfProbe.Enabled ? PerfProbe.Lap("canvas.view") : null;
        _areaPerfView = false;
        lap?.Step("cull");
        var a = inverse * view.Position; var b = inverse * view.End;
        var world = new Rect2(a, b - a).Abs();
        // ARC-DEV-335, ARC-DEV-353: the carried lights (the hero's, the critters') stand where their creatures stand in this submission; only the ones
        // that can reach the view (its rectangle widened by the largest light frame) are built, so a map's far lights stay out of the lattice.
        const int LightReach = 1024;
        _areaCarriedNow = _areaCarried?.Invoke(_areaActorPlacement, new TerrainRect(
            (int)Math.Floor(world.Position.X) - LightReach, (int)Math.Floor(world.Position.Y) - LightReach,
            (int)Math.Ceiling(world.Size.X) + 2 * LightReach, (int)Math.Ceiling(world.Size.Y) + 2 * LightReach));
        _areaCarriedBinding = _areaAmbient is { } shown && _areaCarriedNow?.CarriedLattice(shown.Pair) is { } carriedLattice ? AreaCarried(carriedLattice) : null;
        // A body its style lowers into the water (or lifts out of it) shows at the upper (lower) edge while its rectangle is still outside the view.
        int Shift(AreaDrawCommand command) => BodyStyleOf(command) is { } style && style.Wades != command.Sunk ? AreaOverlayPartRules.WadingShift : 0;
        bool Intersects(AreaDrawCommand command) => new Rect2(command.Destination.X, command.Destination.Y - (command.Sunk ? Shift(command) : 0), command.Destination.Width,
            command.Destination.Height + Shift(command)).Intersects(world);
        const int Water = AreaOverlayPartRules.WadingShift, Aside = AreaObjectShadows.ReachAside, Up = AreaObjectShadows.ReachUp;
        var near = _areaShadowSettings is null ? _areaBodyIndex!.Candidates(world.Position.X, world.Position.Y - Water, world.End.X, world.End.Y + Water)
            : AreaObjectShadows.Beside(_areaUpright!, _areaBodyIndex!.Candidates(world.Position.X - Aside, world.Position.Y - Up, world.End.X + Aside, world.End.Y + Up),
                world.Position.X, world.Position.Y - Water, world.End.X, world.End.Y + Water);
        var upright = _areaUpright!.With(_areaActorPlacement, _actorPlan.Current, ActorSentinel, _areaParts.Bodies, near);
        _areaShadowDraws = AreaShadowsNow(upright, world);
        var flat = _areaIndex!.Candidates(world.Position.X, world.Position.Y, world.End.X, world.End.Y);
        // ARC-RENDER-033: flat moved bodies (an item lying where no T0 body stood) join the flat commands in plan order.
        var flatCommands = flat.Select(index => _areaFlat[index]);
        var ordered = AreaFlatBodies.Order(flatCommands, _areaParts, _areaMovingKeys, upright, _heroLiesFlat ? ActorSentinel : null);
        var visible = ordered.Where(command => Intersects(command) && (command.Identity == ActorSentinel ? _showActor : command.Identity is null || (_showStatics && !AreaHiddenOf(command) && !(HideCritters && command.ArtClass is 2 or 12 or 13 or 14)))).ToArray();
        // ARC-MAGIC-045: a body a spell hid (don't-draw, invisible to the player) is not drawn; a translucent or shrunk one is drawn so (the original's draw list builder and blit set-up).
        if (_areaBodyStyles is not null || _actorBodyStyle is not null)
            visible = visible.Where(command => BodyStyleOf(command) is not { Drawn: false }).Select(command => BodyStyleOf(command) is { } style ? AreaBodyStyleRules.Apply(command, style) : command).ToArray();
        // The hovered object's second draw takes the whole body also where the body itself is cut (0x43C690 has no such cut).
        var whole = visible;
        if (_flatWadingLowestRows && visible.Any(AreaFlatBodies.Is)) visible = visible.Select(AreaFlatBodies.LowestRows).OfType<AreaDrawCommand>().ToArray();
        if (visible.Length > _area.Commands.Count + 1 + (_areaMoving?.Count ?? 0)) throw new InvalidOperationException("AREA_SUBMISSION_BUDGET");
        // Index rows used by this submission stay resident; rows from earlier views are
        // reused across pans or evicted under the shared 16 MiB cap. The original ART
        // repository is not re-decoded.
        _areaMappings.BeginSubmission();
        // Terrain chunks replace the visible terrain commands in the draw list only;
        // AreaVisibleCommands below keeps the per-command visibility.
        var draw = visible; _areaChunkCommands.Clear(); _areaChunkParts.Clear(); _areaChunkSplit = false; _areaChunkCount = 0; _areaChunkLevel = 0; var chunked = false;
        lap?.Step("chunks");
        if (AreaTerrainChunksEnabled && _areaChunks is not null)
        {
            var chunkRaster = AreaDrawItem.RasterTransform(GetViewport());
            var exact = ChunkLevel(chunkRaster);
            var chunks = _areaChunks.Intersecting(world.Position.X, world.Position.Y, world.Size.X, world.Size.Y).ToArray();
            // The textures of the view, one a chunk or one a channel of a mixed chunk, must fit the budget together.
            var fitting = AreaChunkLevels.For(chunks.Length, exact, chunkRaster.X.X);
            if (fitting is not null)
            {
                foreach (var chunk in chunks)
                {
                    var channels = AreaChunkChannels(chunk);
                    foreach (var channel in channels) _areaChunkParts.Add(new(chunk, channel, channels.Length > 1));
                }
                fitting = AreaChunkLevels.For(_areaChunkParts.Count, exact, chunkRaster.X.X);
            }
            if (fitting is { } level)
            {
                _areaChunkTextures.BeginSubmission();
                // Missing textures of this view are composed in parallel before the items acquire them.
                _areaChunkTextures.Prepare(_areaChunks, _areaChunkParts, level, _areaAmbient?.Channels);
                var chunkDraws = _areaChunkParts.Select(part => AreaTerrainChunks.Command(part.Chunk, level)).ToArray();
                for (var index = 0; index < chunkDraws.Length; index++) _areaChunkCommands.Add(chunkDraws[index], _areaChunkParts[index]);
                draw = chunkDraws.Concat(visible.Where(command => command.Identity is not null)).ToArray();
                _areaChunkSplit = _areaChunkParts.Any(part => part.Split);
                _areaChunkCount = chunks.Length; _areaChunkLevel = level; chunked = true;
            }
            else _areaChunkParts.Clear();
        }
        // Per-command terrain holds no chunk textures alongside its frame textures.
        if (!chunked) _areaChunkTextures.Clear();
        // ARC-RENDER-022: covered tiles are blacked out right after the terrain, roofs drawn after everything else.
        var masks = (_areaCoveredTiles ?? []).Where(Intersects).ToArray();
        var roofs = (_areaRoofs ?? []).Where(roof => Intersects(roof.Command)).ToArray();
        var terrainCount = draw.TakeWhile(command => command.Identity is null).Count();
        // ARC-UI-057: the hovered object's second draw follows every body (its blit is queued last, 0x43C9DE) and comes before the roofs.
        var highlight = _areaHighlight is { } lit && whole.LastOrDefault(command => command.Identity == lit) is { } body
            ? body with { Additive = true, Alpha = 255, Multiply = false, WadeRows = 0, Unlit = true } : null;
        _areaHighlightDrawn = highlight;
        // ARC-UI-1117 (OH4): the hovered critter's rings, the under one after the terrain and the underlays (blit order 99,999,999) and the over one after every body (0x7FFFFFFF).
        var ringBody = _areaRing is { } ring && whole.LastOrDefault(command => command.Identity == ring.Target) is { } target ? target : null;
        var ringUnder = ringBody is not null && _areaRing!.Under is { } underFrame ? AreaHoverRingRules.Command(ringBody, underFrame) : null;
        var ringOver = ringBody is not null && _areaRing!.Over is { } overFrame ? AreaHoverRingRules.Command(ringBody, overFrame) : null;
        _areaRingDrawn = (ringUnder, ringOver);
        // The target of the pad may be hidden behind other bodies: then its under ring lies over them, right under the over one.
        var raised = ringUnder is not null && _areaRing!.OverBodies;
        AreaDrawCommand[] ringLow = ringUnder is null || raised ? [] : [ringUnder], ringHigh = raised ? [ringUnder!] : [];
        var underlays = draw.Skip(terrainCount).TakeWhile(command => command.Place == AreaPartPlace.UnderAll).Count();
        var lying = draw.Skip(terrainCount + underlays).TakeWhile(command => command is { Place: AreaPartPlace.Body, Phase: < 4 }).Count();
        var standing = draw.Length - terrainCount - underlays - lying;
        draw = draw.Take(terrainCount).Concat(masks).Concat(draw.Skip(terrainCount).Take(underlays)).Concat(ringLow)
            .Concat(draw.Skip(terrainCount + underlays).Take(lying)).Concat(_areaShadowDraws.Select(shadow => shadow.Command)).Concat(draw.Skip(terrainCount + underlays + lying))
            .Concat(highlight is null ? Array.Empty<AreaDrawCommand>() : new[] { highlight }).Concat(ringHigh).Concat(ringOver is null ? Array.Empty<AreaDrawCommand>() : new[] { ringOver })
            .Concat(roofs.Select(roof => roof.Command)).ToArray();
        var layers = new AreaDrawLayers(terrainCount, masks.Length, underlays, ringLow.Length, lying, _areaShadowDraws.Count,
            standing, highlight is null ? 0 : 1, ringHigh.Length, ringOver is null ? 0 : 1, roofs.Length);
        DrawnLayers = layers;
        var (maskStart, maskEnd, roofStart, shadowStart, shadowEnd) = (layers.MaskStart, layers.MaskEnd, layers.RoofStart, layers.ShadowStart, layers.ShadowEnd);
        var (ringOverIndex, highlightIndex, ringUnderIndex) = (layers.RingOverIndex, layers.HighlightIndex, layers.RingUnderIndex);
        var ringTint = _areaRing is { } tint ? Color.Color8(tint.Colour.R, tint.Colour.G, tint.Colour.B) : Colors.White;
        _areaVisibleRoofFrames = masks.Concat(roofs.Select(roof => roof.Command)).Select(command => command.Frame).ToHashSet();
        // A roof faded out at all four corners leaves the pixels beneath it as they are.
        _areaVisibleCovers = new(Array.AsReadOnly(masks), Array.AsReadOnly(roofs.Where(roof => roof.Corners != Vector4.Zero).Select(roof => roof.Command).ToArray()));
        _areaVisibleRoofCount = roofs.Length;
        lap?.Step("upload");
        _textures.UploadAreaVisible(_areaFrames, draw.Where((command, index) => command.Identity != ActorSentinel
            && (!_areaChunkCommands.ContainsKey(command) || index >= maskStart && index < maskEnd)).Select(command => command.Frame).ToHashSet());
        var logical = visible; visible = draw;
        // ARC-RENDER-014: HD textures for characters and objects, after the Legacy set (every
        // fallback draws Legacy, so the Legacy visible set stays resident under both profiles).
        lap?.Step("hd");
        var hd = BindAreaHd(visible); var hdScale = HdActive ? ActiveHdSource.Scale : 1;
        if (HdActive) _ringPictures.Prepare();
        lap?.Step("items");
        while (_areaItems.Count < visible.Length)
        {
            var item = new AreaDrawItem { TextureFilter = TextureFilterEnum.Nearest, Mappings = _areaMappings, View = _areaViewState };
            AddChild(item); _areaItems.Add(item);
        }
        // ARC-RENDER-3416: each command takes the state it had in the previous submission, wherever it stood in the draw order.
        _areaSlotKeys.Clear();
        for (var index = 0; index < visible.Length; index++)
        {
            var command = visible[index];
            var layer = index >= maskStart && index < maskEnd ? 1 : index >= roofStart ? 2 : index == highlightIndex ? 3 : index == ringUnderIndex ? 4 : index == ringOverIndex ? 5 : index >= shadowStart && index < shadowEnd ? 6 + command.PartSlot : 0;
            _areaSlotKeys.Add(new(layer, layer >= 6 ? command.PartOwner : command.Identity, command.Identity is null && layer < 6 ? command.Destination : default,
                _areaChunkCommands.TryGetValue(command, out var drawnPart) && drawnPart.Split ? drawnPart.Channel : null));
        }
        MoveAreaStates();
        PlaceGroundMarks();
        // Hide only items that were shown by the previous submission.
        for (var index = visible.Length; index < _areaActive; index++)
        {
            var item = _areaItems[index];
            item.Hide(); item.FrameTexture = null; item.HdScale = 1; item.TexturePad = 0; item.LayerMask = null; item.ReleaseMapping();
        }
        // A hidden item beyond those may have been handed a state that a shown one held.
        for (var index = Math.Max(visible.Length, _areaActive); index < _areaItems.Count; index++)
            if (_areaItems[index].State.Prepared is not null) _areaItems[index].ReleaseMapping();
        _areaActive = visible.Length;
        // ARC-RES-1978: while the relit look is on, the carried lights stand where they stand now and the shaders read the merged list.
        AreaRelight.SetView(world);
        UploadRelightLights();
        var viewport = GetViewport(); var raster = AreaDrawItem.RasterTransform(viewport); var rasterSize = (Vector2I)viewport.GetVisibleRect().Size;
        _areaViewState.Write(raster, rasterSize, _areaCarriedBinding?.Lattice ?? Vector4I.Zero);
        for (var index = 0; index < visible.Length; index++)
        {
            var item = _areaItems[index];
            var command = visible[index];
            ImageTexture texture;
            var isActor = command.Identity == ActorSentinel;
            var mask = index >= maskStart && index < maskEnd; var roof = index >= roofStart;
            if (!mask && _areaChunkCommands.TryGetValue(command, out var chunkPart)) texture = _areaChunkTextures.Acquire(_areaChunks!, chunkPart, _areaChunkLevel);
            else if (!(isActor ? _textures.TryGet(_actorPlan.Current.TextureKey, out texture!) : _textures.TryGet(command.Frame, out texture!)))
                throw new InvalidOperationException("AREA_VISIBLE_TEXTURE_MISSING");
            // ARC-RENDER-3451: a composed chunk texture is padded; an HD one in its place is not.
            item.TexturePad = !mask && _areaChunkCommands.ContainsKey(command) ? AreaTerrainChunks.Apron : 0;
            // ARC-RENDER-3452: the HD texture of a mixed chunk is the whole chunk, so a channel layer cuts it to the texels its own Legacy texture draws.
            item.LayerMask = hd[index].Texture is not null && !mask && _areaChunkCommands.TryGetValue(command, out var layer) && layer.Split
                ? new AreaLayerMask(texture, layer.Channel == AreaChunkChannels(layer.Chunk)[0]) : null;
            if (hd[index].Texture is { } hdTexture) { texture = hdTexture; item.HdScale = hdScale; item.TexturePad = 0; } else item.HdScale = 1;
            // HD draws the rings by rule, in the place of the original's frames (ARC-UI-6872).
            if (HdActive && (index == ringUnderIndex || index == ringOverIndex) && _ringPictures.For(index == ringUnderIndex ? _areaRing!.Under : _areaRing!.Over, command) is { } drawnRing)
                (texture, command, item.HdScale) = (drawnRing.Texture, drawnRing.Command, AreaHoverRingDrawn.Scale);
            item.FrameTexture = texture; item.Command = command; item.Actor = isActor ? _actorPlan.Current : null; item.ShowGuide = _showActorGuides;
            // A roof is tinted by the outdoor light only (RF2); a covered tile's mask is black.
            if (mask) (item.Ambient, item.AmbientRight, item.Lattice, item.Carried, item.WeightAmbient) = (Colors.Black, Colors.Black, null, null, null);
            else if (roof) { var outdoor = AreaRoofLight(); (item.Ambient, item.AmbientRight, item.Lattice, item.Carried, item.WeightAmbient) = (outdoor, outdoor, null, null, null); }
            else if (index == highlightIndex) (item.Ambient, item.AmbientRight, item.Lattice, item.Carried, item.WeightAmbient) = (AreaHighlightColour, AreaHighlightColour, null, null, null);
            else if (index == ringUnderIndex || index == ringOverIndex) (item.Ambient, item.AmbientRight, item.Lattice, item.Carried, item.WeightAmbient) = (ringTint, ringTint, null, null, null);
            else if (command.Shadow) { var part = _areaShadowDraws[index - shadowStart].Strength / 255f; var taken = new Color(part, part, part); (item.Ambient, item.AmbientRight, item.Lattice, item.Carried, item.WeightAmbient) = (taken, taken, null, null, null); }
            else (item.Ambient, item.AmbientRight, item.Lattice, item.Carried, item.WeightAmbient) = AreaItemLight(command, isActor);
            // What the relit look treats the item as (read only while it is on): masks, the hover highlight and the rings stay as they were.
            item.RelightKind = mask || command.Shadow || index == highlightIndex || index == ringUnderIndex || index == ringOverIndex ? RelitSurfaceKind.None
                : roof ? RelitSurfaceKind.Roof : isActor ? RelitSurfaceKind.Critter : RelitTuning.KindOf(command.Identity is null, command.ArtClass);
            item.RoofCorners = roof ? roofs[index - roofStart].Corners : null;
            // The source drops every alpha mode for an additive (or sub/mul) object, and a constant-alpha body
            // replaces them with its own, so such a wall never fades (ARC-RENDER-018).
            item.WallFade = isActor || command.Additive || command.Unlit ? AreaWallFade.None : AreaWallFadeOf(command);
            item.Submit(command, raster, rasterSize);
        }
        TrimAreaPool();
        BodiesDrawn?.Invoke();
        _areaVisibleCommands = Array.AsReadOnly(logical.Where(command => command.Identity != ActorSentinel).ToArray());
        _areaVisibleCount = _areaVisibleCommands.Count;
        (_areaDrawnBodies, _areaDrawnView) = (Array.FindAll(logical, command => command.Identity is not null), world);
        _areaView = state;
        if (rebuildStart != 0) LightAnimationProbe.Shared.Rebuild(System.Diagnostics.Stopwatch.GetElapsedTime(rebuildStart).TotalMilliseconds);
    }
    // ARC-RES-1978: the carried lights as they stand now, merged with the map's, for the relit shaders (nothing while the relit look is off).
    private void UploadRelightLights()
    {
        if (!AreaRelight.Active) return;
        // No lighting shown (toggled off, or the area released): no lights either, so a stale list does not light the next view.
        if (_areaAmbient is not { } relitAmbient) { AreaRelight.ClearCarriedLights(); AreaRelight.ClearMapLights(); AreaRelight.Upload(); return; }
        // ARC-RENDER-2064: the wisps' glows ride with the carried lights, in the relit look only (the Legacy lattice never sees them).
        // ARC-RENDER-3127: filled light by light, so the per-frame call builds no sequence.
        AreaRelight.ClearCarriedLights();
        var carried = _areaCarriedNow?.CarriedPlacements;
        for (var index = 0; carried is not null && index < carried.Count; index++)
            if (AreaRelight.FromPlacement(carried[index].Light, carried[index].Rect, relitAmbient.Pair) is { } carriedLight) AreaRelight.AddCarriedLight(carriedLight);
        if (_areaRelitExtra?.Invoke() is { } extra)
            for (var index = 0; index < extra.Count; index++) AreaRelight.AddCarriedLight(extra[index]);
        AreaRelight.Upload();
    }
    private Func<IReadOnlyList<AreaRelight.Light>>? _areaRelitExtra;
    /// <summary>ARC-RENDER-2064: the relit lights that are not part of the Legacy lighting (the wisps' glows); read at each submission while the relit look is on.</summary>
    internal void SetAreaRelitExtra(Func<IReadOnlyList<AreaRelight.Light>>? source)
    {
        if (ReferenceEquals(_areaRelitExtra, source)) return;
        _areaRelitExtra = source; InvalidateAreaView();
    }
    /// <summary>ARC-RES-1978: the hero's current frame texture (null when none is shown).</summary>
    internal ImageTexture? HeroFrame() { EnsureAreaView(); return _areaItems.Take(_areaActive).FirstOrDefault(item => item.Visible && item.Actor is not null)?.FrameTexture; }
    /// <summary>ARC-RES-1978: the frame textures of the shown items with what the relit look treats them as (for the lab's real-frame checks).</summary>
    internal IEnumerable<(RelitSurfaceKind Kind, ImageTexture Texture)> RelightFrames()
    {
        EnsureAreaView();
        return _areaItems.Take(_areaActive).Where(item => item.Visible && item.FrameTexture is not null).Select(item => (item.RelightKind, item.FrameTexture!));
    }
    /// <summary>ARC-RES-1978: redraws the shown items after the relit look was switched (their shader program is picked at draw time), without a new submission.</summary>
    internal void RefreshRelight()
    {
        UploadRelightLights();
        for (var index = 0; index < _areaActive && index < _areaItems.Count; index++) _areaItems[index].QueueRedraw();
    }
    // A large view (Fit at minimum zoom) must not leave tens of thousands of hidden
    // nodes behind once the view shrinks. Every frame, still or moving, frees at most
    // AreaPoolTrimPerUpdate hidden items until max(floor, 2 x shown) remain, so one
    // zoom change does not stall a frame on node teardown.
    private void TrimAreaPool()
    {
        var keep = Math.Max(Math.Max(AreaPoolFloor, checked(2 * _areaActive)), _areaItems.Count - AreaPoolTrimPerUpdate);
        while (_areaItems.Count > keep)
        {
            var last = _areaItems.Count - 1; var item = _areaItems[last];
            _areaItems.RemoveAt(last); item.FrameTexture = null; RemoveChild(item); item.Free();
        }
    }
    // Level k >= 1 (texels 2^(k-1) mod 2^k only) is exact only at zoom 2^-k on both axes
    // with an integer raster origin; full-resolution chunks are exact at any zoom.
    private static int ChunkLevel(Transform2D transform)
    {
        var o = transform.Origin;
        if (transform.X.X != transform.Y.Y || MathF.Floor(o.X) != o.X || MathF.Floor(o.Y) != o.Y) return 0;
        for (var level = AreaTerrainChunks.MaxLevel; level >= 1; level--)
            if (transform.X.X == 1f / (1 << level)) return level;
        return 0;
    }
    private void ClearArea()
    {
        _heroLiesFlat = false; _areaShadowDraws = []; // what each critter was last drawn with stays: a hidden one keeps its shadow over a move of the map's window
        _area = null; _areaFrames = null; _areaActorPlacement = null; _areaIndex = null; _areaFlat = Array.Empty<AreaDrawCommand>(); _areaAmbient = null; _areaWallFades = null; _areaHidden = null; _areaMoving = null; _areaParts = new(null); _areaMovingKeys = new HashSet<AreaObjectKey?>(); _areaAbsent = null; _areaRoofs = null; _areaCoveredTiles = null; _areaCovered = null; _areaWallsLeftOut = null; DisposeAreaLattice(); DisposeAreaCarried(); _areaCarriedNow = null; _areaCarriedBinding = null; _areaHeldLight.Clear();
        _areaView = null; _areaViewStale = false; _areaViewHeld = false; _areaUpright = null; _areaBodyIndex = null; _areaActive = 0;
        // ARC-RENDER-1355: the hover ring's frames live in the repository of the scene just cleared; the viewer sets the ring again from the next scene's own repository.
        _areaRing = null;
        foreach (var item in _areaItems) { item.FrameTexture = null; RemoveChild(item); item.Free(); }
        _areaItems.Clear(); _areaSlots.Reset(); _areaVisibleCount = 0; _areaVisibleCommands = Array.Empty<AreaDrawCommand>(); _areaDrawnBodies = []; _areaVisibleCovers = AreaVisibleCovers.None;
        _areaMappings.Clear(); // after the items stopped sampling the rows
        _areaChunkTextures.Clear(); _areaChunks = null; _areaChunkCommands.Clear(); _areaChunkParts.Clear(); _areaChunkSplit = false; _areaChunkCount = 0; _areaChunkChannels.Clear();
        ReleaseAreaHd(); // after the items stopped sampling HD textures
    }
    public override void _ExitTree()
    {
        ClearArea();
        _areaViewState.Dispose(); // after the items that read it
        ReleaseHd(); _hdOwnedSource?.Dispose(); _hdOwnedSource = null;
        _ringPictures.Dispose();
    }
}
