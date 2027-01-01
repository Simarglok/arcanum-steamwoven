using Arcanum.Data.Area;
using Arcanum.Data.Lighting;
using Arcanum.Data.Terrain;
using Arcanum.Simulation;

namespace Arcanum.World;

public enum AreaDisposition { TerrainTile, TerrainFacade, UprightBody, FlatBody, FlatUnderAll, OutsideScope, Suppressed }
public sealed record AreaCoverage(AreaObjectKey? Identity, AreaVisualKey? Visual, AreaDisposition Disposition, string Reason);
public sealed record AreaFrameKey(AreaEntryIdentity Entry, int Palette, int Group, int Frame,
    string Policy, string PayloadSha256, int ViewLength, string RgbaSha256)
{
    public static AreaFrameKey From(AreaVisualRecord visual) => new(visual.Entry,
        visual.EffectivePalette, visual.PhysicalGroup, visual.Frame,
        visual.Policy, visual.PayloadSha256, visual.ViewLength, visual.RgbaSha256);

    /// <summary>ARC-RENDER-3362: from the entry and the frame's numbers, without hashing the digests; equal keys still give one value.</summary>
    public override int GetHashCode() => HashCode.Combine(Entry, Palette, Group, Frame, ViewLength);
}
public sealed record AreaDrawCommand(AreaVisualKey Visual, AreaFrameKey Frame, AreaObjectKey? Identity,
    TerrainRect Source, TerrainRect Destination, bool FlipX, bool FlipY, int Phase, int MapX, int MapY,
    int FirstRank, int SecondRank, int Alpha, bool Additive)
{
    /// <summary>The ART class of the drawn art (raw art id &gt;&gt; 28; 1 = wall, as <see cref="AreaScenePlan.Hotspot"/>
    /// reads it). ARC-RENDER-014 binds HD for characters and objects, not walls.</summary>
    public int ArtClass { get; init; }

    /// <summary>ARC-MAGIC-045: the frame's hotspot as an offset inside <see cref="Destination"/> at the drawn size (set where a body is placed or re-placed from its frame, so a later shrink
    /// can scale the rectangle about it, <see cref="AreaBodyStyleRules"/>); null for a command that has none (a terrain tile, a body some seam moved without one).</summary>
    public (int X, int Y)? Hot { get; init; }

    /// <summary>ARC-RENDER-018: multiply blend (blit <c>0x40</c>): each opaque source pixel multiplies the colour
    /// beneath it; transparent pixels leave it unchanged.</summary>
    public bool Multiply { get; init; }

    /// <summary>The colour is taken off what lies beneath, down to black (blit <c>0x20</c>): an object's shadow (<see cref="AreaObjectShadows"/>). With <see cref="Multiply"/> a part of what lies beneath is taken off instead (Steamwoven).</summary>
    public bool Subtract { get; init; }

    /// <summary>ARC-RENDER-4992: the screen offset a moved body has left inside its present cell (the object's current pixel offsets, fields 3 and 4, on top of the visual's own),
    /// the sample point of its light (<see cref="AreaLocalLighting.Body(AreaDrawCommand, AreaAmbientChannel, AmbientPair, bool)"/>); 0 for a body at its T0 place.</summary>
    public int StepOffsetX { get; init; }

    /// <summary>The vertical part of <see cref="StepOffsetX"/>.</summary>
    public int StepOffsetY { get; init; }

    /// <summary>ARC-RENDER-018: drawn with the base palette, without ambient or stationary light (the original drops
    /// every colour mode of a multiply or constant-alpha body).</summary>
    public bool Unlit { get; init; }

    /// <summary>ARC-RENDER-018 wading: the bottom <see cref="WadeRows"/> destination rows are drawn at
    /// <see cref="AreaScenePlan.WadingAlpha"/>, which replaces every other alpha of those rows; 0 = not wading.
    /// Relative to <see cref="Destination"/>, so a moved command keeps its water line.</summary>
    public int WadeRows { get; init; }

    /// <summary>Whether <see cref="Destination"/> already holds the drop of an object that stands in water (<see cref="AreaBodyStyleRules.Sink"/>); true for an additive or multiply body too, which has no
    /// <see cref="WadeRows"/>.</summary>
    public bool Sunk { get; init; }

    /// <summary>The command's place in the view's order when it is an eye candy part (<see cref="AreaPartOrder"/>); its cell and ranks are its owner's then.</summary>
    public AreaPartPlace Place { get; init; }

    /// <summary>The object an eye candy part belongs to; null for every other command.</summary>
    public AreaObjectKey? PartOwner { get; init; }

    /// <summary>The place an eye candy part holds in its owner's list of that kind (<see cref="EyeCandyPlaces"/>); 0 for every other command.</summary>
    public int PartSlot { get; init; }

    /// <summary>True when the drawn pixels are not the source pixels over the destination (any blend, constant alpha
    /// or wading); pixel observations that expect source pixels skip such commands.</summary>
    public bool Blended => Additive || Multiply || Subtract || Alpha != 255 || WadeRows > 0;
}

/// <summary>ARC-RENDER-022: one roof block and the command that draws its frame (drawn after every body, when the block is
/// not filled; ledger RF1, RF2, RF7).</summary>
public sealed record AreaRoofDraw(AreaRoofRecord Roof, AreaDrawCommand Command);

/// <summary>One world chart and one stable immutable body policy. Body appearance
/// belongs to DATA009; footprint terrain cropping belongs to the established
/// diagnostic TerrainGeometry seam. No ART/resource lookup occurs here.</summary>
public sealed class AreaScenePlan
{
    private AreaScenePlan(TerrainRect bounds, IReadOnlyList<AreaDrawCommand> commands, IReadOnlyList<AreaCoverage> coverage, AreaChart chart,
        IReadOnlyList<AreaRoofDraw> roofs, IReadOnlyDictionary<AreaObjectKey, IReadOnlyList<AreaVisualRecord>> portalFrames,
        IReadOnlyDictionary<AreaObjectKey, IReadOnlyList<AreaVisualRecord>> sceneryFrames)
    {
        WorldBounds = bounds; Commands = commands; Coverage = coverage; Chart = chart; Roofs = roofs; PortalFrames = portalFrames;
        SceneryFrames = sceneryFrames;
    }
    /// <summary>ARC-WORLD-051: every frame of each drawn door or window whose ART has more than one, in frame order (its T0
    /// body visual among them), for the open and close steps at runtime.</summary>
    public IReadOnlyDictionary<AreaObjectKey, IReadOnlyList<AreaVisualRecord>> PortalFrames { get; }
    /// <summary>ARC-RENDER-035: every frame of each drawn scenery whose ART has more than one and that the area owner decoded
    /// for its animation loop, in frame order (its T0 body visual among them).</summary>
    public IReadOnlyDictionary<AreaObjectKey, IReadOnlyList<AreaVisualRecord>> SceneryFrames { get; }
    /// <summary>ARC-RENDER-022: the roof blocks of a whole map, outside <see cref="Commands"/> (they are neither terrain nor
    /// bodies); none for a pinned profile.</summary>
    public IReadOnlyList<AreaRoofDraw> Roofs { get; }
    /// <summary>The frames the plan draws: its commands' and its roofs'.</summary>
    public IEnumerable<AreaFrameKey> Frames => Commands.Select(command => command.Frame).Concat(Roofs.Select(roof => roof.Command.Frame))
        .Concat(PortalFrames.Values.SelectMany(frames => frames).Select(AreaFrameKey.From))
        .Concat(SceneryFrames.Values.SelectMany(frames => frames).Select(AreaFrameKey.From));
    /// <summary>The chart whose origin every projection and sort key of this plan is relative to.</summary>
    public AreaChart Chart { get; }
    /// <summary>ARC-RENDER-024: the same plan with its chart's spawn moved (a window move stands the actor where it walked
    /// meanwhile); every projection keeps the chart origin.</summary>
    public AreaScenePlan WithSpawn(Arcanum.Simulation.Movement.CellCoord spawn) => new(WorldBounds, Commands, Coverage, Chart with { Spawn = spawn }, Roofs, PortalFrames,
        SceneryFrames);
    public TerrainRect WorldBounds { get; }
    public IReadOnlyList<AreaDrawCommand> Commands { get; }
    public IReadOnlyList<AreaCoverage> Coverage { get; }
    public int DrawableBodies => Commands.Count(command => command.Identity is not null);
    public const int CameraOriginX = 92928;
    public const int CameraOriginY = 82560;

    public static AreaScenePlan Create(AreaSnapshot snapshot, AreaChart? chart = null)
        => Create(snapshot.Terrain, snapshot.Objects, snapshot.Visuals, chart, snapshot.Roofs, snapshot.SurroundTerrain, snapshot.SurroundObjects);

    // A value-input seam, also used by synthetic tests. It runs the complete
    // production disposition, placement and ordering rules, not pre-made draws.
    public static AreaScenePlan Create(IEnumerable<AreaTerrainRecord> terrain, IEnumerable<AreaObjectRecord> objects,
        IEnumerable<AreaVisualRecord> visuals, AreaChart? chart = null, IEnumerable<AreaRoofRecord>? roofs = null,
        IReadOnlyList<AreaTerrainRecord>? surroundTerrain = null, IReadOnlyList<AreaObjectRecord>? surroundObjects = null)
    {
        chart ??= AreaChart.Exterior;
        var catalog = visuals.ToDictionary(visual => visual.Key);
        // Each body's visual by its object (ARC-RENDER-019: a lookup, not a scan per body, so a
        // 43,219-object map plans in linear time). Two body visuals for one object stay an error.
        var bodyVisuals = new Dictionary<AreaObjectKey, AreaVisualRecord?>();
        foreach (var candidate in catalog.Values)
            if (candidate.Key.Object is { } owner && candidate.Key.Layer == AreaLayerKind.Body)
                bodyVisuals[owner] = bodyVisuals.ContainsKey(owner) ? null : candidate;
        var commands = new List<AreaDrawCommand>(); var coverage = new List<AreaCoverage>();
        foreach (var tile in terrain) Tile(tile);
        foreach (var body in objects) Body(body);
        if (commands.Count == 0) throw new InvalidOperationException("AREA_EMPTY_PLAN");
        // The map's own extent: the camera's edge does not move with what is drawn around it.
        var left = commands.Min(command => command.Destination.X); var top = commands.Min(command => command.Destination.Y);
        var right = commands.Max(command => checked(command.Destination.X + command.Destination.Width));
        var bottom = commands.Max(command => checked(command.Destination.Y + command.Destination.Height));
        // The generated sectors around a whole map are drawn by the same rules; the coverage counts the map's own records.
        var counted = coverage.Count;
        foreach (var tile in surroundTerrain ?? []) Tile(tile);
        foreach (var body in surroundObjects ?? []) Body(body);
        coverage.RemoveRange(counted, coverage.Count - counted);
        void Tile(AreaTerrainRecord tile)
        {
            if (tile.Scope != AreaScope.Core)
            { coverage.Add(new(null, tile.Key, AreaDisposition.OutsideScope, "DATA009TerrainScope")); return; }
            var visual = catalog[tile.SelectedVisual];
            var facade = tile.RawArt >> 28 != 0;
            var kind = facade ? TerrainKind.Facade : TerrainKind.Tile;
            var position = TerrainGeometry.Project(checked((int)(tile.WorldX - chart.OriginX)), checked((int)(tile.WorldY - chart.OriginY)));
            // Never clip to an individual sector: all nine sectors share the chart.
            var footprint = new TerrainRect(position.X + 1, position.Y, facade ? 80 : 78, 40);
            var source = new TerrainRect(0, 0, Math.Min(footprint.Width, visual.Width), Math.Min(40, visual.Height));
            var destination = new TerrainRect(footprint.X, footprint.Y, source.Width, source.Height);
            commands.Add(new(tile.Key, AreaFrameKey.From(visual), null, source, destination,
                kind == TerrainKind.Tile && (tile.RawArt & 0xC1) == 0xC1, false, facade ? 1 : 0,
                checked((int)tile.WorldX), checked((int)tile.WorldY), 0, 0, 255, false));
            coverage.Add(new(null, tile.Key, facade ? AreaDisposition.TerrainFacade : AreaDisposition.TerrainTile, "CoreTerrain"));
        }
        void Body(AreaObjectRecord body)
        {
            var visual = bodyVisuals.TryGetValue(body.Key, out var found)
                ? found ?? throw new InvalidOperationException("AREA_VISUAL_AMBIGUOUS") : null;
            if (body.Scope != AreaScope.Core)
            { coverage.Add(new(body.Key, visual?.Key, AreaDisposition.OutsideScope, "DATA009Scope")); return; }
            var state = State(body);
            if (state.Suppressed)
            { coverage.Add(new(body.Key, visual?.Key, AreaDisposition.Suppressed, state.Reason)); return; }
            // ARC-DATA-038: an object whose ART id names no ART (ledger NA1) has no body to draw.
            if (visual is null && body.EffectiveFields.SingleOrDefault(f => f.Slot == 0 && f.Presence == AreaPresence.Value)?.Number is { } art
                && Arcanum.Data.Area.AreaDataOwner.HasNoBody(body.Type, unchecked((uint)art)))
            { coverage.Add(new(body.Key, null, AreaDisposition.Suppressed, "NoArt")); return; }
            if (visual is null || body.WorldX is null || body.WorldY is null)
                throw new InvalidOperationException("AREA_VISUAL_REQUIRED");
            var phase = state.Flat ? state.UnderAll ? 2 : 3 : 4;
            var projected = TerrainGeometry.Project(checked((int)(body.WorldX.Value - chart.OriginX)), checked((int)(body.WorldY.Value - chart.OriginY)));
            int Sized(int value) => AreaBodyStyleRules.Sized(value, state.Scale, state.Shrunk);
            var width = Sized(visual.Width); var height = Sized(visual.Height);
            if (width <= 0 || height <= 0) throw new InvalidOperationException("AREA_BODY_SCALE");
            var (hotX, hotY) = Hotspot(visual);
            var hot = (X: Sized(hotX), Y: Sized(hotY));
            var destination = new TerrainRect(checked(projected.X + visual.ObjectOffsetX + 40 - hot.X), checked(projected.Y + visual.ObjectOffsetY + 20 - hot.Y), width, height);
            var ranks = BodyRanks(body.Type, visual.RawArt, visual.ObjectOffsetX, visual.ObjectOffsetY);
            commands.Add(AreaBodyStyleRules.Sink(new(visual.Key, AreaFrameKey.From(visual), body.Key, new(0, 0, visual.Width, visual.Height),
                destination, visual.Mirrored != state.FlipX, state.FlipY, phase, checked((int)body.WorldX.Value), checked((int)body.WorldY.Value),
                ranks.First, ranks.Second, state.Alpha, state.Additive)
            {
                Hot = hot,
                ArtClass = (int)(visual.RawArt >> 28), Multiply = state.Multiply, Unlit = state.Unlit,
            }, state.Wading));
            coverage.Add(new(body.Key, visual.Key, state.Flat ? state.UnderAll ? AreaDisposition.FlatUnderAll : AreaDisposition.FlatBody
                : AreaDisposition.UprightBody, "DATA009ResolvedBody"));
        }
        var ordered = commands.OrderBy(command => command.Phase).ThenBy(command => command.MapY).ThenBy(command => command.MapX)
            .ThenBy(command => command.SecondRank).ThenBy(command => command.FirstRank)
            .ThenBy(command => command.Identity?.Kind).ThenBy(command => command.Identity?.SourceIndex)
            .ThenBy(command => command.Identity?.Offset).ThenBy(command => command.Visual.SourceIndex).ToArray();
        // A roof block is drawn from its normalized tile's screen origin moved 120 left and 200 up, less the frame's hot spot
        // (a mirrored roof frame takes hot spot x 0); the original passes no object offset (ledger RF1, RF7).
        var roofDraws = new List<AreaRoofDraw>();
        foreach (var roof in roofs ?? [])
        {
            var visual = catalog[roof.Visual];
            var (x, y) = AreaRoofGrid.ScreenPosition(roof.BlockX, roof.BlockY, (tx, ty) =>
            {
                var projected = TerrainGeometry.Project(checked((int)(tx - chart.OriginX)), checked((int)(ty - chart.OriginY)));
                return (projected.X, projected.Y);
            });
            var (hotX, hotY, _) = AreaRoofGrid.HotSpot(visual);
            var (nx, ny) = AreaRoofGrid.Normalize(roof.BlockX, roof.BlockY);
            roofDraws.Add(new(roof, new(visual.Key, AreaFrameKey.From(visual), null, new(0, 0, visual.Width, visual.Height),
                new(checked((int)(x - hotX)), checked((int)(y - hotY)), visual.Width, visual.Height), visual.Mirrored, false, 5,
                checked((int)nx), checked((int)ny), 0, 0, 255, false) { ArtClass = 10 }));
        }
        // ARC-WORLD-051: the other frames of each drawn portal (the area owner decodes them for a portal ART of several frames).
        var drawn = commands.Where(command => command.Identity is not null && command.ArtClass == 3).Select(command => command.Identity!.Value).ToHashSet();
        var portalFrames = OtherFrames(AreaLayerKind.PortalFrame, drawn);
        // ARC-RENDER-035: the other frames of each drawn animated scenery (decoded on whole maps only).
        var bodies = commands.Where(command => command.Identity is not null).Select(command => command.Identity!.Value).ToHashSet();
        var sceneryFrames = OtherFrames(AreaLayerKind.SceneryFrame, bodies);
        return new(new(left, top, checked(right - left), checked(bottom - top)), Array.AsReadOnly(ordered), coverage.AsReadOnly(), chart,
            roofDraws.AsReadOnly(), portalFrames, sceneryFrames);
        Dictionary<AreaObjectKey, IReadOnlyList<AreaVisualRecord>> OtherFrames(AreaLayerKind layer, HashSet<AreaObjectKey> owners) =>
            catalog.Values.Where(v => v.Key.Layer == layer && v.Key.Object is { } owner && owners.Contains(owner))
                .GroupBy(v => v.Key.Object!.Value)
                .ToDictionary(g => g.Key, g => (IReadOnlyList<AreaVisualRecord>)Array.AsReadOnly(g.Append(bodyVisuals[g.Key]!)
                    .OrderBy(v => (int)((v.RawArt >> 14) & 31)).ToArray()));
    }

    /// <summary>
    /// ARC-WORLD-051: <paramref name="command"/> (the T0 body of the portal <paramref name="body"/>, drawn from
    /// <paramref name="visual"/>) with another frame of its ART, <paramref name="frame"/>: the same object, cell, order and
    /// blend, its destination placed from the frame's size and drawn hotspot (<see cref="Hotspot"/>) by the rule
    /// <see cref="Create"/> places a body with.
    /// </summary>
    public static AreaDrawCommand PortalFrame(AreaDrawCommand command, AreaObjectRecord body, AreaVisualRecord visual, AreaVisualRecord frame)
    {
        ArgumentNullException.ThrowIfNull(command); ArgumentNullException.ThrowIfNull(body); ArgumentNullException.ThrowIfNull(visual);
        ArgumentNullException.ThrowIfNull(frame);
        if (command.Identity != body.Key || command.Visual != visual.Key || visual.RawArt >> 28 != 3 || frame.Key.Object != body.Key)
            throw new ArgumentException("AREA_PORTAL_FRAME_BODY");
        return OtherFrame(command, body, visual, frame, 0, 0);
    }

    /// <summary>
    /// ARC-SCRIPT-1778 (ledger AD1): <paramref name="command"/> (the T0 body of the portal <paramref name="body"/>, drawn from <paramref name="visual"/>) with a frame of another door or window ART a script's change art
    /// number gave it, <paramref name="frame"/> (an extra-art frame, which belongs to no object): placed from the frame's size and drawn hotspot about the anchor the T0 body was placed from, as <see cref="PortalFrame"/> does.
    /// </summary>
    public static AreaDrawCommand PortalArtFrame(AreaDrawCommand command, AreaObjectRecord body, AreaVisualRecord visual, AreaVisualRecord frame)
    {
        ArgumentNullException.ThrowIfNull(command); ArgumentNullException.ThrowIfNull(body); ArgumentNullException.ThrowIfNull(visual);
        ArgumentNullException.ThrowIfNull(frame);
        if (command.Identity != body.Key || command.Visual != visual.Key || visual.RawArt >> 28 != 3 || frame.RawArt >> 28 != 3)
            throw new ArgumentException("AREA_PORTAL_FRAME_BODY");
        return OtherFrame(command, body, visual, frame, 0, 0);
    }

    /// <summary>
    /// ARC-RENDER-035: <paramref name="command"/> (the T0 body of the scenery <paramref name="body"/>, drawn from
    /// <paramref name="visual"/>) on another frame of its animation loop, <paramref name="frame"/>, with the object offset the
    /// loop's frame deltas moved it by (<paramref name="offsetX"/>, <paramref name="offsetY"/>, ledger AS6): placed as
    /// <see cref="PortalFrame"/> places a portal's frame.
    /// </summary>
    public static AreaDrawCommand SceneryFrame(AreaDrawCommand command, AreaObjectRecord body, AreaVisualRecord visual, AreaVisualRecord frame,
        int offsetX, int offsetY)
    {
        ArgumentNullException.ThrowIfNull(command); ArgumentNullException.ThrowIfNull(body); ArgumentNullException.ThrowIfNull(visual);
        ArgumentNullException.ThrowIfNull(frame);
        if (command.Identity != body.Key || command.Visual != visual.Key || body.Type != 3 || frame.Key.Object != body.Key)
            throw new ArgumentException("AREA_SCENERY_FRAME_BODY");
        return OtherFrame(command, body, visual, frame, offsetX, offsetY);
    }

    private static AreaDrawCommand OtherFrame(AreaDrawCommand command, AreaObjectRecord body, AreaVisualRecord visual, AreaVisualRecord frame,
        int offsetX, int offsetY)
    {
        var state = State(body);
        int Sized(int value) => AreaBodyStyleRules.Sized(value, state.Scale, state.Shrunk);
        var (hotX, hotY) = Hotspot(visual); var (frameX, frameY) = Hotspot(frame);
        var hot = (X: Sized(frameX), Y: Sized(frameY));
        var w = Sized(frame.Width); var h = Sized(frame.Height);
        if (w <= 0 || h <= 0) throw new InvalidOperationException("AREA_BODY_SCALE");
        var destination = new TerrainRect(checked(command.Destination.X + offsetX + Sized(hotX) - hot.X), checked(command.Destination.Y + offsetY + Sized(hotY) - hot.Y), w, h);
        return command with
        {
            // The visual key stays the body's (ambient channel, pick and wall check go by it); only the frame changes.
            Frame = AreaFrameKey.From(frame), Source = new(0, 0, frame.Width, frame.Height), Destination = destination,
            WadeRows = command.WadeRows == 0 ? 0 : command.Phase == 4 ? Math.Min(WadingRows, h) : h,
            Hot = hot,
        };
    }

    /// <summary>
    /// ARC-COMBAT-005: <paramref name="command"/> (the body of <paramref name="body"/> drawn from <paramref name="visual"/>) with
    /// another frame of a critter art, a fallen pose: the same object, visual key, cell, order and blend, its destination placed from
    /// the new frame's size and hotspot by the rule <see cref="Create"/> places a body with (scale and shrink of the object).
    /// </summary>
    public static AreaDrawCommand Repose(AreaDrawCommand command, AreaObjectRecord body, AreaVisualRecord visual, AreaFrameKey frame,
        int width, int height, int hotX, int hotY, int offsetX = 0, int offsetY = 0)
    {
        ArgumentNullException.ThrowIfNull(command); ArgumentNullException.ThrowIfNull(body); ArgumentNullException.ThrowIfNull(visual);
        ArgumentNullException.ThrowIfNull(frame);
        if (command.Identity != body.Key || command.Visual != visual.Key || visual.RawArt >> 28 is 1 or 3) throw new ArgumentException("AREA_REPOSE_BODY");
        if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        var state = State(body);
        int Sized(int value) => AreaBodyStyleRules.Sized(value, state.Scale, state.Shrunk);
        // The anchor (projection + object offset + 40, 20) the T0 command was placed from.
        var (ownX, ownY) = Hotspot(visual);
        var anchorX = checked(command.Destination.X + Sized(ownX));
        var anchorY = checked(command.Destination.Y + Sized(ownY));
        var hot = (X: Sized(hotX), Y: Sized(hotY));
        var w = Sized(width); var h = Sized(height);
        if (w <= 0 || h <= 0) throw new InvalidOperationException("AREA_BODY_SCALE");
        // ARC-RENDER-1781: <paramref name="offsetX"/> and <paramref name="offsetY"/> are the object offset a scenery's loop frame deltas moved it by (AS6).
        var destination = new TerrainRect(checked(anchorX - hot.X + offsetX), checked(anchorY - hot.Y + offsetY), w, h);
        return command with
        {
            Frame = frame, Source = new(0, 0, width, height), Destination = destination,
            WadeRows = command.WadeRows == 0 ? 0 : command.Phase == 4 ? Math.Min(WadingRows, h) : h,
            Hot = hot,
        };
    }

    /// <summary>
    /// ARC-RENDER-033: a body the T0 plan does not hold (an item lying where no T0 body stood), drawn from <paramref name="visual"/>
    /// at world cell (<paramref name="worldX"/>, <paramref name="worldY"/>) by the rule <see cref="Create"/> places a body with: no
    /// object offset, scale 100, no blend, upright (phase 4) unless <paramref name="flat"/> (phase 3).
    /// </summary>
    public static AreaDrawCommand Place(AreaChart chart, AreaObjectKey identity, AreaVisualRecord visual, long worldX, long worldY, bool flat)
    {
        ArgumentNullException.ThrowIfNull(chart); ArgumentNullException.ThrowIfNull(visual);
        if (visual.Width <= 0 || visual.Height <= 0 || visual.RawArt >> 28 is 1 or 3) throw new ArgumentException("AREA_PLACE_BODY");
        var projected = TerrainGeometry.Project(checked((int)(worldX - chart.OriginX)), checked((int)(worldY - chart.OriginY)));
        var (hotX, hotY) = Hotspot(visual);
        var destination = new TerrainRect(checked(projected.X + 40 - hotX), checked(projected.Y + 20 - hotY), visual.Width, visual.Height);
        var ranks = SameCellRanks(0, 0);
        return new(visual.Key, AreaFrameKey.From(visual), identity, new(0, 0, visual.Width, visual.Height), destination, visual.Mirrored, false,
            flat ? 3 : 4, checked((int)worldX), checked((int)worldY), ranks.First, ranks.Second, 255, false) { ArtClass = (int)(visual.RawArt >> 28), Hot = (hotX, hotY) };
    }

    /// <summary>
    /// ARC-MAGIC-054: <paramref name="command"/> (a body made by <see cref="Place"/>) drawn with the blend the object's blit flags choose, as the map's own bodies get it in <c>State</c>
    /// (the original's <c>object_setup_blit</c>, ARC-RENDER-018): additive (0x10) wins over multiply (0x40), which wins over constant alpha (0x100, <paramref name="blitAlpha"/>); each of these three is drawn
    /// unlit (ARC-RENDER-026); the mirror bits 0x1 and 0x2 flip the body across x and y. A created scenery has no serialized blit state, so its prototype's flags are the object's (a wall of fire's
    /// piece, prototype file 4051, is additive: its black frame background adds nothing instead of being painted over the ground). Any other bit draws nothing different.
    /// </summary>
    public static AreaDrawCommand WithBlend(AreaDrawCommand command, uint blit, int blitAlpha)
    {
        ArgumentNullException.ThrowIfNull(command);
        var additive = (blit & 0x10) != 0; var multiply = !additive && (blit & 0x40) != 0;
        var constant = !additive && !multiply && (blit & 0x100) != 0 && blitAlpha is >= 0 and <= 255;
        return command with
        {
            FlipX = command.FlipX != ((blit & 1) != 0), FlipY = (blit & 2) != 0,
            Alpha = constant ? blitAlpha : command.Alpha, Additive = additive, Multiply = multiply, Unlit = additive || multiply || constant,
        };
    }

    /// <summary>The object's own scale in percent, as its row stores it (the original's field 12): 100 without one, and for one <see cref="Create"/> refuses.</summary>
    public static int ScaleOf(AreaObjectRecord row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row.EffectiveFields.FirstOrDefault(field => field.Slot == 11 && field.Presence == AreaPresence.Value)?.Number is > 0 and <= 200 and var stored ? (int)stored : 100;
    }

    /// <summary>
    /// ARC-RENDER-5700: the stand body of the critter <paramref name="row"/> drawn from <paramref name="visual"/> at the row's cell, for a body the T0 plan does not hold (a critter the session created, an NPC on
    /// another body): placed as <see cref="Place"/> does, at the size of the row's object scale and shrunk flag and with its blend (<see cref="WithBlend"/>), as <see cref="Create"/> gives them to a map NPC's.
    /// <see cref="Repose"/> finds the anchor of a command by that same size, so an animation frame keeps both the size and the place of the stand. A scale <see cref="Create"/> refuses is drawn at 100.
    /// The pixel offset the visual names moves the body and ranks it, as <see cref="Create"/> does.
    /// </summary>
    /// <param name="flat">Whether the object lies flat (its flag 0x4), under everybody upright.</param>
    public static AreaDrawCommand PlaceRow(AreaChart chart, AreaObjectRecord row, AreaVisualRecord visual, bool flat = false)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (row.WorldX is not { } x || row.WorldY is not { } y) throw new ArgumentException("AREA_PLACE_ROW");
        long Field(int slot, long none) => row.EffectiveFields.FirstOrDefault(field => field.Slot == slot && field.Presence == AreaPresence.Value)?.Number ?? none;
        var full = Place(chart, row.Key, visual, x, y, flat);
        var ranks = SameCellRanks(visual.ObjectOffsetX, visual.ObjectOffsetY);
        var scale = ScaleOf(row);
        var shrunk = (Field(18, 0) & AreaBodyStyleRules.Shrunk) != 0;
        int Sized(int value) => AreaBodyStyleRules.Sized(value, scale, shrunk);
        var (hotX, hotY) = Hotspot(visual);
        var hot = (X: Sized(hotX), Y: Sized(hotY));
        var at = full.Destination;
        var sized = full with
        {
            Destination = new(checked(at.X + visual.ObjectOffsetX + hotX - hot.X), checked(at.Y + visual.ObjectOffsetY + hotY - hot.Y), Math.Max(1, Sized(at.Width)), Math.Max(1, Sized(at.Height))),
            Hot = hot, FirstRank = ranks.First, SecondRank = ranks.Second,
        };
        return AreaBodyStyleRules.Sink(WithBlend(sized, unchecked((uint)Field(8, 0)), (int)Field(10, 255)), AreaOverlayPartRules.Wades(unchecked((uint)Field(18, 0))));
    }

    /// <summary>
    /// ARC-UI-063 (PF11): <paramref name="command"/> (a body placed at full size by <see cref="Place"/>) drawn at <paramref name="percent"/> of its size
    /// around its hotspot, the way an object's scale field scales a body (width and height by the percent, the hotspot staying on the tile's
    /// centre): the object rectangle's own rounding (<see cref="AreaBodyStyleRules.Sized"/>, ledger R6290-1).
    /// </summary>
    public static AreaDrawCommand ScaledAboutHotspot(AreaDrawCommand command, AreaVisualRecord visual, int percent)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(visual);
        if (percent <= 0) throw new ArgumentOutOfRangeException(nameof(percent));
        if (percent == 100) return command;
        var (hotX, hotY) = Hotspot(visual);
        var at = command.Destination;
        int Sized(int value) => AreaBodyStyleRules.Sized(value, percent, false);
        var hot = (X: Sized(hotX), Y: Sized(hotY));
        return command with
        {
            Destination = new TerrainRect(checked(at.X + hotX - hot.X), checked(at.Y + hotY - hot.Y), Math.Max(1, Sized(at.Width)), Math.Max(1, Sized(at.Height))),
            Hot = hot,
        };
    }

    /// <summary>The drawn hotspot. Walls (art class 1, ARC-WORLD-009) and portals (class 3, doors and windows of
    /// whole maps, ARC-RENDER-017): rotations 0, 1, 6 and 7 move it 40 left and 20 down, then the flip bit mirrors
    /// it as width − x − 2 (research T7 and the pinned tig art.c 1235–1253). The pinned Crash Site profiles draw no
    /// portal. A critter, monster or unique NPC (classes 2, 12 and 13) in a facing of 1 to 3 is drawn mirrored and its
    /// hotspot with it, as width − x − 1 (ledger R6792-4, as <see cref="AreaBodyArt.Pose"/>); every other body uses its
    /// frame hotspot unchanged.</summary>
    public static (int X, int Y) Hotspot(AreaVisualRecord visual)
    {
        if (visual.RawArt >> 28 is 2 or 12 or 13 && visual.Mirrored) return (checked(visual.Width - visual.HotX - 1), visual.HotY);
        if (visual.RawArt >> 28 is not (1 or 3)) return (visual.HotX, visual.HotY);
        var rotation = (int)((visual.RawArt >> 11) & 7);
        var (x, y) = rotation is < 2 or > 5 ? (checked(visual.HotX - 40), checked(visual.HotY + 20)) : (visual.HotX, visual.HotY);
        return (visual.RawArt & 1) != 0 ? (checked(visual.Width - x - 2), y) : (x, y);
    }

    /// <summary>The integral local ordering coordinates of the original object
    /// footprint; C# integer division deliberately truncates toward zero.</summary>
    public static (int First, int Second) SameCellRanks(int offsetX, int offsetY)
    {
        // Pinned location.c:490-499 specifies a center-shifted inverse
        // offset rank, with TWO truncation points. This is not the ordinary
        // inverse isometric projection; odd and negative offsets differ.
        var horizontal = checked(offsetX - 40) / 2;
        var vertical = checked(2 * (offsetY / 2));
        return (checked(vertical - horizontal), checked(horizontal + vertical));
    }

    /// <summary>
    /// ARC-DEV-173: the same-cell ranks of an object as the original's tile list sorts it (insert 0x4F20A0, rank 0x4F2230, offset
    /// rank 0x4B93F0; read in the retail executable). A wall (type 0) or portal (type 1) ignores its offsets: its offset is
    /// (0, 19) for the ART rotations 2 to 5 (the walls on the near sides of a building, drawn after what stands on the tile) and
    /// (0, -20) for every other rotation (drawn before it); every other type ranks by its own offsets
    /// (<see cref="SameCellRanks"/>). <paramref name="rawArt"/> is the object's current art id.
    /// </summary>
    public static (int First, int Second) BodyRanks(int type, uint rawArt, int offsetX, int offsetY)
        => type is 0 or 1 ? SameCellRanks(0, ArtRotation(rawArt) is >= 2 and <= 5 ? 19 : -20) : SameCellRanks(offsetX, offsetY);

    /// <summary>The ART rotation of an art id (the original's 0x502880): none for the art classes 0, 5, 6, 8, 10 and 11, bits 9..11
    /// for the classes 9 and 14, bits 11..13 for every other class.</summary>
    [OriginalFunction(0x502880, OriginalFunctionScope.Full)]
    public static int ArtRotation(uint art) => (art >> 28) switch
    {
        0 or 5 or 6 or 8 or 10 or 11 => 0,
        9 or 14 => (int)((art >> 9) & 7),
        _ => (int)((art >> 11) & 7),
    };

    /// <summary>The upright bodies and the actor marker by one full stable sort: the tests' reference for <see cref="AreaUprightOrder"/>.</summary>
    internal static IReadOnlyList<AreaDrawCommand> UprightOrder(IEnumerable<AreaDrawCommand> commands,
        ActorDiagnosticPlacementInput placement, ActorDiagnosticDrawCommand actor, AreaObjectKey actorIdentity, AreaChart? chart = null)
    {
        var marker = ActorMarker(placement, actor, actorIdentity, chart ?? AreaChart.Exterior);
        return Array.AsReadOnly(commands.Where(command => command.Phase == 4).Append(marker).OrderBy(command => command.MapY)
            .ThenBy(command => command.MapX).ThenBy(command => command.SecondRank).ThenBy(command => command.FirstRank)
            .ThenBy(command => command.Identity?.Kind).ThenBy(command => command.Identity?.SourceIndex).ThenBy(command => command.Identity?.Offset).ToArray());
    }

    internal static AreaDrawCommand ActorMarker(ActorDiagnosticPlacementInput placement, ActorDiagnosticDrawCommand actor, AreaObjectKey actorIdentity, AreaChart chart)
    {
        var ranks = SameCellRanks(placement.InstanceOffsetX!.Value, placement.InstanceOffsetY!.Value);
        // ActorIdentity is a reserved session sentinel, never a DATA009 identity.
        // The hero is drawn at 100 %, so its rectangle has the size of its picture.
        return new AreaDrawCommand(default, default!, actorIdentity, new(0, 0, actor.Destination.Width, actor.Destination.Height), actor.Destination, actor.FlipX, false, 4,
            checked((int)(chart.OriginX + placement.MapX!.Value)), checked((int)(chart.OriginY + placement.MapY!.Value)), ranks.First, ranks.Second, 255, false)
        {
            // The anchor inside the rectangle, so a spell's shrink halves the hero's body about it as any other's (ARC-RENDER-5832).
            Hot = (checked((int)(actor.AnchorX - actor.Destination.X)), checked((int)(actor.AnchorY - actor.Destination.Y))),
        };
    }

    /// <summary>ARC-RENDER-033: the plan's order of two commands (phase first, then the upright order and the visual's index), as
    /// <see cref="Create"/> sorts them.</summary>
    public static int ComparePlan(AreaDrawCommand a, AreaDrawCommand b)
    {
        ArgumentNullException.ThrowIfNull(a); ArgumentNullException.ThrowIfNull(b);
        var c = a.Phase.CompareTo(b.Phase); if (c != 0) return c;
        c = CompareUpright(a, b); if (c != 0) return c;
        return a.Visual.SourceIndex.CompareTo(b.Visual.SourceIndex);
    }

    /// <summary>ARC-RENDER-033: <paramref name="flat"/> (commands in plan order) less the bodies <paramref name="movingKeys"/> name,
    /// with the flat ones of <paramref name="moving"/> (phase below 4) inserted in plan order.</summary>
    public static IReadOnlyList<AreaDrawCommand> WithMovingFlat(IEnumerable<AreaDrawCommand> flat, IReadOnlyList<AreaDrawCommand>? moving,
        IReadOnlySet<AreaObjectKey?> movingKeys)
    {
        ArgumentNullException.ThrowIfNull(flat); ArgumentNullException.ThrowIfNull(movingKeys);
        var list = flat.Where(command => command.Identity is null || !movingKeys.Contains(command.Identity)).ToList();
        foreach (var command in (moving ?? []).Where(command => command.Phase < 4))
        {
            int low = 0, high = list.Count;
            while (low < high)
            {
                var middle = low + (high - low) / 2;
                if (ComparePlan(list[middle], command) <= 0) low = middle + 1; else high = middle;
            }
            list.Insert(low, command);
        }
        return list;
    }

    /// <summary>The seven <see cref="UprightOrder"/> keys, in order.</summary>
    internal static int CompareUpright(AreaDrawCommand a, AreaDrawCommand b)
    {
        var c = a.MapY.CompareTo(b.MapY); if (c != 0) return c;
        c = a.MapX.CompareTo(b.MapX); if (c != 0) return c;
        c = a.SecondRank.CompareTo(b.SecondRank); if (c != 0) return c;
        c = a.FirstRank.CompareTo(b.FirstRank); if (c != 0) return c;
        c = Comparer<AreaSourceKind?>.Default.Compare(a.Identity?.Kind, b.Identity?.Kind); if (c != 0) return c;
        c = Comparer<int?>.Default.Compare(a.Identity?.SourceIndex, b.Identity?.SourceIndex); if (c != 0) return c;
        return Comparer<long?>.Default.Compare(a.Identity?.Offset, b.Identity?.Offset);
    }

    /// <summary>The destination rows a wading upright body draws at <see cref="WadingAlpha"/> (pinned object.c 765–825).</summary>
    public const int WadingRows = 15;
    /// <summary>The constant alpha of the wading rows; it replaces every other alpha mode of those rows.</summary>
    public const int WadingAlpha = 92;

    private sealed record BodyState(bool Suppressed, string Reason, bool Flat, bool UnderAll, int Scale, bool Shrunk, int Alpha, bool Additive,
        bool FlipX, bool FlipY, bool Multiply, bool Unlit, bool Wading);
    // Why an object's serialized flags leave it without a body; null when it is drawn.
    private static string? Suppression(AreaObjectRecord body, uint flags) => (flags & 0x1000) != 0 ? "ExteriorSectorInsertionRefusedByInventory"
        : (flags & AreaDataOwner.SuppressingFlags(body.Type, NightScenery.Is(body))) != 0 ? "BodySuppressedBySerializedState" : (flags & 0x200) != 0 ? "InvisibleNoDetectionObserver" : null;

    /// <summary>Whether the plan would draw a body for the row if its first cell were among the window's sectors: its flags do not suppress it and its art id names an art.</summary>
    internal static bool Drawn(AreaObjectRecord row)
    {
        ArgumentNullException.ThrowIfNull(row);
        long? Field(int slot) => row.EffectiveFields.FirstOrDefault(field => field.Slot == slot && field.Presence == AreaPresence.Value)?.Number;
        return Field(0) is { } art && !AreaDataOwner.HasNoBody(row.Type, unchecked((uint)art)) && Suppression(row, unchecked((uint)(Field(18) ?? 0))) is null;
    }

    private static BodyState State(AreaObjectRecord body)
    {
        long Field(int slot) => body.EffectiveFields.SingleOrDefault(field => field.Slot == slot && field.Presence == AreaPresence.Value)?.Number
            ?? throw new InvalidOperationException("AREA_MANDATORY_FIELD");
        var flags = unchecked((uint)Field(18)); var blit = unchecked((uint)Field(8));
        var reason = Suppression(body, flags) ?? "Eligible";
        var suppressed = reason != "Eligible";
        var scale = Field(11); var blitAlpha = Field(10);
        // ARC-RENDER-018, the original's blend choice (object_setup_blit, checked in the retail executable): additive
        // (0x10) wins over multiply (0x40), which wins over constant alpha (0x100); the serialized blit alpha is read
        // only by the constant-alpha branch. Any other blit bit (subtract, alpha modes, palettes) stays refused.
        var additive = (blit & 0x10) != 0; var multiply = !additive && (blit & 0x40) != 0;
        var constant = !additive && !multiply && (blit & 0x100) != 0;
        if (scale is <= 0 or > 200 || (blit & ~0x153u) != 0 || Field(9) != 0xFFFFFF
            || (constant ? blitAlpha is < 0 or > 255 : blitAlpha != 255))
            throw new InvalidOperationException("AREA_UNSUPPORTED_BODY_STATE");
        // Never silently approximate an unsupported source blend; a frozen body (OF_FROZEN) is drawn additive with a
        // constant colour before any blit blend is considered.
        if ((flags & 0x40) != 0) throw new InvalidOperationException("AREA_UNSUPPORTED_TRANSLUCENCY");
        if ((flags & 0x10000000) != 0) throw new InvalidOperationException("AREA_UNSUPPORTED_BODY_STATE");
        // Wading (OF_WADING without OF_WATER_WALKING) as serialized at T0.
        var wading = AreaOverlayPartRules.Wades(flags);
        return new(suppressed, reason, (flags & 0x4) != 0, body.Type == 3 && (Field(36) & 0x200) != 0,
            (int)scale, (flags & 0x80) != 0, constant ? (int)blitAlpha : 255, additive, (blit & 1) != 0, (blit & 2) != 0,
            // ARC-RENDER-026: an additive, multiply or constant-alpha body is drawn with the base palette, unlit (ledger BL1, BL2).
            multiply, additive || multiply || constant, wading);
    }
}

/// <summary><see cref="AreaScenePlan.UprightOrder"/> for one fixed command list: the
/// bodies are stably sorted once, and each call only inserts the actor marker after
/// every equal-key body, exactly where the stable sort of bodies + appended marker
/// places it. The result is identical to <c>UprightOrder</c>; it is not a new order.</summary>
public sealed class AreaUprightOrder
{
    private readonly AreaDrawCommand[] _bodies;
    private readonly AreaChart _chart;
    public AreaUprightOrder(IEnumerable<AreaDrawCommand> commands, AreaChart? chart = null)
    {
        ArgumentNullException.ThrowIfNull(commands);
        _chart = chart ?? AreaChart.Exterior;
        _bodies = commands.Where(command => command.Phase == 4).OrderBy(command => command.MapY)
            .ThenBy(command => command.MapX).ThenBy(command => command.SecondRank).ThenBy(command => command.FirstRank)
            .ThenBy(command => command.Identity?.Kind).ThenBy(command => command.Identity?.SourceIndex).ThenBy(command => command.Identity?.Offset).ToArray();
        BodyDestinations = Array.ConvertAll(_bodies, command => command.Destination);
    }

    /// <summary>ARC-RENDER-3417: the destination of each body in this order, for an index that answers which bodies a view may meet.</summary>
    public IReadOnlyList<TerrainRect> BodyDestinations { get; }

    /// <summary>Whether the body at an index of this order is drawn from the art of a critter, a monster or a unique NPC.</summary>
    public bool IsCritter(int index) => _bodies[index].ArtClass is 2 or 12 or 13;

    public IReadOnlyList<AreaDrawCommand> With(ActorDiagnosticPlacementInput placement, ActorDiagnosticDrawCommand actor, AreaObjectKey actorIdentity)
        => With(placement, actor, actorIdentity, _bodies);

    private IReadOnlyList<AreaDrawCommand> With(ActorDiagnosticPlacementInput placement, ActorDiagnosticDrawCommand actor, AreaObjectKey actorIdentity,
        ReadOnlySpan<AreaDrawCommand> bodies)
    {
        var marker = AreaScenePlan.ActorMarker(placement, actor, actorIdentity, _chart);
        var ordered = new AreaDrawCommand[bodies.Length + 1];
        var low = UpperBound(bodies, marker);
        bodies[..low].CopyTo(ordered); ordered[low] = marker;
        bodies[low..].CopyTo(ordered.AsSpan(low + 1));
        return Array.AsReadOnly(ordered);
    }

    /// <summary>ARC-WORLD-016: the same order with the bodies of <paramref name="moving"/>'s identities taken out of their
    /// T0 place and each moved command inserted after every body with an equal or smaller key, then the actor marker,
    /// exactly as a stable sort of the remaining bodies with the moved commands and the marker appended places them.
    /// <paramref name="near"/> (ascending indices into this order, ARC-RENDER-3417; null = every body) leaves the other T0 bodies out: what is
    /// returned keeps the order the whole list would have, so a view that filters by its rectangle gets the same commands from either.</summary>
    public IReadOnlyList<AreaDrawCommand> With(ActorDiagnosticPlacementInput placement, ActorDiagnosticDrawCommand actor, AreaObjectKey actorIdentity,
        IReadOnlyList<AreaDrawCommand>? moving, IReadOnlyList<int>? near = null)
    {
        ReadOnlySpan<AreaDrawCommand> bodies = _bodies;
        if (near is not null && near.Count < _bodies.Length)
        {
            var chosen = new AreaDrawCommand[near.Count];
            for (var i = 0; i < chosen.Length; i++) chosen[i] = _bodies[near[i]];
            bodies = chosen;
        }
        if (moving is null || moving.Count == 0) return With(placement, actor, actorIdentity, bodies);
        var keys = moving.Select(command => command.Identity).ToHashSet();
        // ARC-RENDER-035: a moved command whose key equals its T0 body's (an animated scenery on another frame) takes the T0
        // place when no other body or moved command shares that key, which is where the insertion below would put it; so a frame
        // change costs no insertion.
        var upright = moving.Where(command => command.Phase == 4).ToArray();
        var inPlace = upright.Where(command => command.Identity is not null)
            .GroupBy(command => command.Identity!.Value).Where(g => g.Count() == 1).Select(g => g.Single())
            .Where(command => upright.Count(other => AreaScenePlan.CompareUpright(other, command) == 0) == 1)
            .ToDictionary(command => command.Identity!.Value);
        var placed = new HashSet<AreaDrawCommand>(ReferenceEqualityComparer.Instance);
        var ordered = new AreaDrawCommand[bodies.Length + moving.Count + 1];
        var count = 0;
        for (var i = 0; i < bodies.Length; i++)
        {
            var body = bodies[i];
            if (!keys.Contains(body.Identity)) { ordered[count++] = body; continue; }
            if (body.Identity is { } identity && inPlace.TryGetValue(identity, out var moved) && AreaScenePlan.CompareUpright(body, moved) == 0
                && (i == 0 || AreaScenePlan.CompareUpright(bodies[i - 1], moved) < 0)
                && (i + 1 == bodies.Length || AreaScenePlan.CompareUpright(bodies[i + 1], moved) > 0))
            { ordered[count++] = moved; placed.Add(moved); }
        }
        foreach (var command in upright.Where(command => !placed.Contains(command))) Insert(ordered, ref count, command);
        Insert(ordered, ref count, AreaScenePlan.ActorMarker(placement, actor, actorIdentity, _chart));
        return Array.AsReadOnly(ordered[..count]);
    }

    private static void Insert(AreaDrawCommand[] ordered, ref int count, AreaDrawCommand command)
    {
        var at = UpperBound(ordered.AsSpan(0, count), command);
        Array.Copy(ordered, at, ordered, at + 1, count - at);
        ordered[at] = command; count++;
    }

    // Upper bound: the first entry that orders strictly after the command.
    private static int UpperBound(ReadOnlySpan<AreaDrawCommand> ordered, AreaDrawCommand command)
    {
        int low = 0, high = ordered.Length;
        while (low < high)
        {
            var middle = low + (high - low) / 2;
            if (AreaScenePlan.CompareUpright(ordered[middle], command) <= 0) low = middle + 1; else high = middle;
        }
        return low;
    }
}
