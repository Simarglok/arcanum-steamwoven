using Arcanum.Data.Area;
using Arcanum.Data.Maps;
using Arcanum.Data.Traversal;

namespace Arcanum.World;

/// <summary>ARC-RENDER-3458: the lookups <see cref="AreaMapTransfers"/> reads (the use, tile and sector sites of a map's transitions and scripts, its beds and its sceneries by key).
/// They follow from the loaded snapshot, the map's transitions and the template sectors' scripts alone, so the load worker makes them (<see cref="AreaPublishPrepared"/>) and the main
/// thread's publication only takes them over. Never written after <see cref="Build"/>.</summary>
public sealed class AreaMapTransferTables
{
    private readonly AreaSnapshot _snapshot;
    private readonly MapTransitionSet _transitions;
    private readonly IEnumerable<MapPlacedScript>? _templateScripts;

    private AreaMapTransferTables(AreaSnapshot snapshot, MapTransitionSet transitions, IEnumerable<MapPlacedScript>? templateScripts)
        => (_snapshot, _transitions, _templateScripts) = (snapshot, transitions, templateScripts);

    internal Dictionary<AreaObjectKey, (MapTransitionSite Site, AreaObjectRecord Object)> Uses { get; private init; } = null!;
    internal Dictionary<AreaStepCell, MapTransitionSite> Cells { get; private init; } = null!;
    internal Dictionary<AreaObjectKey, (MapTransitionSite Site, AreaObjectRecord Object)> Scripted { get; private init; } = null!;
    internal Dictionary<AreaObjectKey, AreaObjectRecord> Beds { get; private init; } = null!;
    internal Dictionary<AreaObjectKey, AreaObjectRecord> Sceneries { get; private init; } = null!;
    internal Dictionary<AreaStepCell, MapPlacedScript> Tiles { get; private init; } = null!;
    internal Dictionary<WorldSectorCoordinate, MapPlacedScript> Sectors { get; private init; } = null!;
    internal int Exits { get; init; }
    internal int Unmatched { get; init; }

    /// <summary>Whether these tables were made for exactly these inputs (the same instances).</summary>
    public bool MadeFor(AreaSnapshot snapshot, MapTransitionSet transitions, IEnumerable<MapPlacedScript>? templateScripts)
        => ReferenceEquals(_snapshot, snapshot) && ReferenceEquals(_transitions, transitions) && ReferenceEquals(_templateScripts, templateScripts);

    /// <summary>Makes the lookups on the calling thread.</summary>
    public static AreaMapTransferTables Build(AreaSnapshot snapshot, MapTransitionSet transitions, IEnumerable<MapPlacedScript>? templateScripts)
    {
        ArgumentNullException.ThrowIfNull(snapshot); ArgumentNullException.ThrowIfNull(transitions);
        var uses = new Dictionary<AreaObjectKey, (MapTransitionSite Site, AreaObjectRecord Object)>();
        var cells = new Dictionary<AreaStepCell, MapTransitionSite>();
        var scripted = new Dictionary<AreaObjectKey, (MapTransitionSite Site, AreaObjectRecord Object)>();
        var beds = new Dictionary<AreaObjectKey, AreaObjectRecord>();
        var sceneries = new Dictionary<AreaObjectKey, AreaObjectRecord>();
        var tiles = new Dictionary<AreaStepCell, MapPlacedScript>();
        var sectors = new Dictionary<WorldSectorCoordinate, MapPlacedScript>();
        var unmatched = 0;
        var statics = snapshot.Objects.Where(o => o.Key.Kind == AreaSourceKind.Static && o.Key.Sector is not null)
            .ToDictionary(o => (o.Key.Sector!.Value, o.Key.SourceIndex));
        // A mobile has its own unique id; its record ordinal depends on the source (aggregate or editor files).
        var mobiles = snapshot.Objects.Where(o => o.Key.Kind == AreaSourceKind.Mobile).GroupBy(o => o.Key.ObjectIdSha256).ToDictionary(g => g.Key, g => g.First());
        // Per trigger the first site in chain length then line order; jump points before tile scripts, as the original
        // runs them on a tile change (TR3).
        foreach (var site in transitions.Unconditional.OrderBy(s => s.Trigger == MapTransitionTrigger.JumpPoint ? 0 : 1).ThenBy(s => s.Chain.Count).ThenBy(s => s.Line))
        {
            if (site.Trigger is MapTransitionTrigger.JumpPoint or MapTransitionTrigger.TileEntry)
            {
                cells.TryAdd(new(site.Location.X, site.Location.Y), site);
                continue;
            }
            if (site.Trigger != MapTransitionTrigger.Use || site.Object is not { } owner || owner.Type == AreaMapTransfers.PortalObjectType) continue;
            var row = owner.Sector is { } sector ? statics.GetValueOrDefault((sector.Id, owner.Index)) : mobiles.GetValueOrDefault(owner.OwnIdSha256);
            // The owner's own id digest must agree (sector objects with a null id share one digest, so the sector and ordinal decide).
            if (row is null || row.Key.ObjectIdSha256 != owner.OwnIdSha256 || row.WorldX is null || row.WorldY is null) { unmatched++; continue; }
            uses.TryAdd(row.Key, (site, row));
        }
        foreach (var bed in AreaBeds.Beds(snapshot.Objects))
            if (bed.WorldX is not null && bed.WorldY is not null) beds.TryAdd(bed.Key, bed);
        foreach (var site in transitions.Sites.Where(s => !s.Unconditional && s.Trigger == MapTransitionTrigger.Use && (s.Guards & ~AreaMapTransfers.ScriptDecides) == 0)
            .OrderBy(s => s.Chain.Count).ThenBy(s => s.Line))
        {
            if (site.Object is not { } owner || owner.Type == AreaMapTransfers.PortalObjectType) continue;
            var row = owner.Sector is { } sector ? statics.GetValueOrDefault((sector.Id, owner.Index)) : mobiles.GetValueOrDefault(owner.OwnIdSha256);
            if (row is null || row.Key.ObjectIdSha256 != owner.OwnIdSha256 || row.WorldX is null || row.WorldY is null || uses.ContainsKey(row.Key)) continue;
            scripted.TryAdd(row.Key, (site, row));
        }
        foreach (var row in snapshot.Objects)
            if (row.Type == AreaMapTransfers.SceneryObjectType && row.WorldX is not null && row.WorldY is not null) sceneries.TryAdd(row.Key, row);
        foreach (var placed in transitions.Placed.Concat(templateScripts ?? []))
            if (placed.Trigger == MapTransitionTrigger.TileEntry) tiles.TryAdd(new(placed.Location.X, placed.Location.Y), placed);
            else if (placed.Trigger == MapTransitionTrigger.SectorEntry) sectors.TryAdd(placed.Sector, placed);
        return new(snapshot, transitions, templateScripts)
        {
            Uses = uses, Cells = cells, Scripted = scripted, Beds = beds, Sceneries = sceneries, Tiles = tiles, Sectors = sectors,
            Exits = transitions.Unconditional.Count(), Unmatched = unmatched,
        };
    }
}
