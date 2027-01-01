using Arcanum.Data.Area;
using Arcanum.Data.Terrain;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>What the wisps' glow asks the client. An answer is asked anew each time and never kept.</summary>
internal interface IWispGlowPort
{
    TerrainCanvas? Canvas { get; }
    AreaAiHost? AiHost { get; }
    AreaCompanionGroup? AreaCompanions { get; }
    /// <summary>Where the critters that left their place stand now, written into the caller's own dictionary.</summary>
    Dictionary<AreaObjectKey, AreaCritterPose> CritterPoses(Dictionary<AreaObjectKey, AreaCritterPose> poses);
}

// ARC-RENDER-2064 (FR-LIGHT-011, FR-LIGHT-013): the soft glow of the wisps (the glowing-orb creatures), a presentation difference of our own that shows only in the relit look of the HD
// graphics option (AreaRelight.Active); the Legacy lattice never gets it. The glow is keyed by the creature prototype (AreaWispGlows.Table), so every wisp of a kind on every map has it,
// and it stands where its creature stands: at the row's T0 cell, or at the pose of the AI host's mover or the companion group (the same poses the carried lights use, LT10, LT12), and it
// ends with a dead or gone critter. Nothing is written to the saved object data. Not ready: a wisp made at run time (a summoned critter) has no map row and no glow.
internal sealed class ViewerWispGlow(ViewerScene scene, IWispGlowPort client, ViewerBodies bodies)
{
    private readonly ViewerScene _scene = scene;
    private readonly IWispGlowPort _client = client;
    private readonly ViewerBodies _bodies = bodies;
    private AreaLoadResult? _rowsFor;
    private (int Outside, ObjectMark? Group) _rowsOf;
    private IReadOnlyList<(AreaObjectRecord Row, WispGlow Glow)> _rows = [];
    private Func<IReadOnlyList<AreaRelight.Light>>? _source;
    private readonly List<AreaRelight.Light> _lights = [];
    private readonly Dictionary<AreaObjectKey, AreaCritterPose> _poses = [];

    /// <summary>The wisps' glow in the relit look: on (the default); <c>ARC_RELIGHT_WISPS=off</c> takes it away for a comparison (the "before" of a capture) and <c>SetWispGlow</c> does the same for a smoke.</summary>
    internal static bool On { get; set; } = !string.Equals(OS.GetEnvironment("ARC_RELIGHT_WISPS"), "off", StringComparison.OrdinalIgnoreCase);
    /// <summary>The owner's tuning knob for the glow's strength: a factor on every kind's own strength (<c>ARC_RELIGHT_WISP_STRENGTH</c>, 1 by default).</summary>
    internal static float StrengthFactor { get; } = float.TryParse(OS.GetEnvironment("ARC_RELIGHT_WISP_STRENGTH"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var factor) && factor >= 0 ? factor : 1f;

    /// <summary>The wisps' glows for the relit look as lights in world pixels (what the canvas appends to the carried lights at each submission); none while no map is shown. ARC-RENDER-3127: the list is reused by the next call (the canvas copies it at once).</summary>
    internal IReadOnlyList<AreaRelight.Light> RelitLights()
    {
        if (!On || _scene.Area is not { } area || area.Lighting?.Local is not { } local) return [];
        // A creature that came in from outside the window, and a group built again, change the rows.
        var (outside, group) = (_bodies.OutsideCount, ObjectMark.Of(_client.AreaCompanions));
        if (!ReferenceEquals(_rowsFor, area) || _rowsOf.Outside != outside || !ReferenceEquals(_rowsOf.Group, group))
        { _rows = AreaWispGlows.Rows(area.Snapshot.Objects, AreaOutsideLights.Rows(_bodies.OutsideRows, _client.AreaCompanions)); _rowsFor = area; _rowsOf = (outside, group); }
        if (_rows.Count == 0) return [];
        var poses = _client.CritterPoses(_poses);
        var absent = _client.AreaCompanions?.Absent;
        var host = _client.AiHost is { } ai && ReferenceEquals(ai.Session, _scene.Session) ? ai : null;
        var entities = host is null ? null : Entities(host);
        var lights = _lights; lights.Clear();
        for (var index = 0; index < _rows.Count; index++)
        {
            var (row, glow) = _rows[index];
            if (absent?.Contains(row.Key) == true) continue;
            poses.TryGetValue(row.Key, out var pose);
            var stood = AreaWispGlows.Place(row, glow, poses.ContainsKey(row.Key) ? pose : null);
            var tile = TerrainGeometry.Project(checked((int)(stood.CellX - local.Chart.OriginX)), checked((int)(stood.CellY - local.Chart.OriginY)));
            var light = new AreaRelight.Light(tile.X + stood.OffsetX + 40f, tile.Y + stood.OffsetY + 20f - glow.Lift, glow.Radius,
                new Color(glow.Red / 255f * glow.Strength * StrengthFactor, glow.Green / 255f * glow.Strength * StrengthFactor, glow.Blue / 255f * glow.Strength * StrengthFactor), Arcanum.Data.Lighting.LightSourceKind.Magic, Glow: true);
            // The cheap test first: a wisp whose glow cannot reach the view costs no life query.
            if (!AreaRelight.ReachesView(light)) continue;
            if (entities is not null && entities.TryGetValue(row.Key, out var entity) && (host!.Gone(entity) || host.DeadCritter(entity))) continue;
            lights.Add(light);
        }
        return lights;
    }

    // The AI host's entity of each wisp row (built again when the host's scene or the group changes; a duplicate key keeps the first).
    private (AreaAiScene Scene, ObjectMark? Group)? _entitiesOf;
    private Dictionary<AreaObjectKey, string> _entities = [];
    private Dictionary<AreaObjectKey, string> Entities(AreaAiHost host)
    {
        var group = ObjectMark.Of(_client.AreaCompanions);
        if (_entitiesOf is { } of && ReferenceEquals(of.Scene, host.Scene) && ReferenceEquals(of.Group, group)) return _entities;
        var map = new Dictionary<AreaObjectKey, string>();
        foreach (var npc in AreaCompanionGroup.WithCarried(host.Scene.Npcs, _client.AreaCompanions)) map.TryAdd(npc.Row.Key, npc.Entity);
        _entitiesOf = (host.Scene, group); return _entities = map;
    }

    /// <summary>ARC-DEV-5503: a cleared scene forgets the wisps' rows and entities with the map and the AI scene they were read from. Only the next relit submission replaced them, so the retired map's
    /// load result (its frames with it) stayed alive until then, and for as long as the relit look was off.</summary>
    internal void Retire()
    {
        _rowsFor = null; _rowsOf = default; _rows = []; _entitiesOf = null; _entities = [];
    }

    /// <summary>Per frame: gives the canvas the wisps' glow source (a no-op once it has it).</summary>
    internal void Tick() => _client.Canvas?.SetAreaRelitExtra(_source ??= RelitLights);
}
