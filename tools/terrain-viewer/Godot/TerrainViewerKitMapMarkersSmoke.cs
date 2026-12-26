using System.Text.Json;
using Arcanum.Presentation;
using Arcanum.Simulation.Travel;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    private static readonly int[] StartMapMarkers = [141, 142, 143, 144, AreaWorldMapArtLayout.PartyArt, AreaWorldMapArtLayout.AreaArt, AreaWorldMapArtLayout.WaypointArt, AreaWorldMapArtLayout.NewAreaArt];

    /// <summary>
    /// ARC-UI-3338 (AC2, AC3): the world map's markers over the kit's background. The smoke's map is no start map, where the window shows neither the party nor a waypoint, so the window is given a map of its own on the start map, with a note of each type,
    /// a waypoint and a newly found area: every marker of the three views is the kit's part, centred on the art's box, at the art's size. The brass cover over the view's lower edge is the kit's part too. With <paramref name="withoutMarkers"/> (a set without the parts) the same markers and the cover are the arts, at the same
    /// boxes. With ARC_STEAMWOVEN_BIGBUTTONS=1 and ARC_AREA_BAR_CAPTURE=PREFIX each view is saved in the three looks (original, now = without the marker parts, after), with the drawn boxes in a JSON beside it.
    /// </summary>
    private async Task CheckKitMapMarkersAsync(string tag, Vector2I size, AreaGameBarPanel panel, AreaWorldMapArtView view, Func<int, Task> frames, Action<bool, string> require, Action? withoutMarkers, Action restore)
    {
        if (_worldMap is not { } own || _areaSession is not { } session) return;
        var data = own.Data;
        var (town, mapNotes, continentNotes) = (view._town, view._mapNotes, view._continentNotes);
        // Two areas near each other: one known, the other the newest found. The party stands below them and the waypoint near the party; many areas lie at the sea, where the travel rules rightly refuse a route, so the pair is the
        // nearest one with a place a route reaches (ARC-DEV-6160; the areas found by the sizes before move the choice on).
        WorldMapPixel PartyOf(WorldMapPixel known, WorldMapPixel found) => new((known.X + found.X) / 2, Math.Max(known.Y, found.Y) + 80);
        var refused = new List<string>();
        WorldMapPixel? WaypointOf(int a, int b, WorldMapPixel from)
        {
            foreach (var (dx, dy) in new[] { (70, 10), (-70, 10), (60, 40), (-60, 40), (0, 60), (40, 20), (-40, 20) })
            {
                var place = new WorldMapPixel(from.X + dx, from.Y + dy);
                // The rule the map's own click asks (AreaWorldMap.AddWaypoint), with the pair known as it will be; a probe of its own, so a refused pair is not discovered.
                var said = new WorldJourney(new WorldRoute(), data.TravelAreas, data.Width, WorldTravelGeometry.Pixel(WorldTravelGeometry.Location(from, data.Width), data.Width)).AddWaypoint(place, area => area == a || area == b || session.IsAreaKnown(area), own.Passes, session.Rules.Travel);
                if (said == TravelWaypointRefusal.None) return place;
                bool Open(WorldMapPixel pixel) => own.Passes(WorldTravelGeometry.Sector(WorldTravelGeometry.Location(pixel, data.Width)));
                refused.Add($"{a}-{b} at {dx},{dy}: {said} (party's sector {(Open(from) ? "open" : "closed")}, the place's {(Open(place) ? "open" : "closed")})");
            }
            return null;
        }
        var pairs = (from a in Enumerable.Range(1, data.TravelAreas.Count - 1) from b in Enumerable.Range(1, data.TravelAreas.Count - 1) where a != b && data.Areas.Areas[a].Name.Length > 0 && data.Areas.Areas[b].Name.Length > 0
            let p = WorldTravelGeometry.Pixel(data.TravelAreas[a].Location, data.Width) let q = WorldTravelGeometry.Pixel(data.TravelAreas[b].Location, data.Width)
            let far = Math.Max(Math.Abs(p.X - q.X), Math.Abs(p.Y - q.Y)) where far is >= 40 and <= 130 && Math.Min(p.X, p.Y) > 300 && Math.Max(p.X, p.Y) < 1700
            where !session.IsAreaKnown(b) orderby far, a, b select (Known: p, Found: q, A: a, B: b)).ToArray();
        var near = pairs.FirstOrDefault(pair => WaypointOf(pair.A, pair.B, PartyOf(pair.Known, pair.Found)) is not null);
        if (refused.Count > 0) GD.Print($"ARC-DEV-6160 {tag} waypoint places refused before the pair {near.A}-{near.B}: {string.Join("; ", refused)}");
        require(near.B > 0, $"[{tag}] one of the {pairs.Length} pairs of near areas with an area not found yet has a waypoint a route reaches");
        if (!session.IsAreaKnown(near.A)) session.DiscoverArea(session.Version, near.A);
        if (!session.IsAreaKnown(near.B)) session.DiscoverArea(session.Version, near.B);
        var party = PartyOf(near.Known, near.Found);
        var map = new AreaWorldMap(data, session, WorldTravelGeometry.Location(party, data.Width));
        var added = map.AddWaypoint(WaypointOf(near.A, near.B, party)!.Value);
        require(added == AreaWorldMapRefusal.None, $"[{tag}] the check's map takes the waypoint ({added})");
        GD.Print($"ARC-DEV-6160 {tag} markers of the areas {near.A} and {near.B}, {pairs.Length} pairs to choose from");
        AreaTownNotes Four(int x, int y, int step)
        {
            var notes = new AreaTownNotes();
            for (var type = 0; type < 4; type++) require(notes.AddByQuill(x + (type - 2) * step, y, "note " + type, type), $"[{tag}] the check's note {type} is added");
            return notes;
        }
        var (zoomedX, zoomedY) = ((int)party.X, (int)party.Y);
        var checkTown = town is { } t ? t with { Notes = Four(t.Plan.Info.Columns * t.Plan.TileWidth / 2, t.Plan.Info.Rows * t.Plan.TileHeight / 2, 40) } : null;
        try
        {
            view.Open(map, session.IsAreaKnown, checkTown, Four(zoomedX + 40, zoomedY + 70, 110), Four(zoomedX, zoomedY, 200));
            foreach (var (kind, name) in new[] { (AreaWorldMapKind.Map, "map"), (AreaWorldMapKind.Continent, "continent"), (AreaWorldMapKind.Town, "town") })
            {
                if (kind == AreaWorldMapKind.Town && !view.HasTown) { GD.Print($"ARC-UI-3338 {tag} no town map here (its markers not checked)"); continue; }
                view.SetKind(kind);
                view.Redraw();
                await frames(4);
                List<(int Art, Rect2 Box)> Drawn(bool kit, string set)
                {
                    require(view._markersDrawn.Count > 0, $"[{tag}] the {name} view draws markers ({set})");
                    require(view._coverFromKit == (kit && LookHolds(SteamwovenKitTable.MapCover)), $"[{tag}] the {name} view's brass cover is the {(kit ? "kit's part" : "art's frame")} ({set}; from the kit {view._coverFromKit})");
                    if (view._coverFromKit)
                    {
                        var place = SteamwovenKitTable.MapCoverPlace;
                        var wantedAt = new Rect2(place.X - AreaWorldMapArtLayout.View.X, place.Y - AreaWorldMapArtLayout.View.Y, place.Width, place.Height);
                        require(AreaKitFixtures.DrawnAt[SteamwovenKitTable.MapCover].IsEqualApprox(wantedAt), $"[{tag}] the {name} view's cover lies at {wantedAt} (got {AreaKitFixtures.DrawnAt[SteamwovenKitTable.MapCover]})");
                    }
                    foreach (var (art, fromKit, box) in view._markersDrawn)
                    {
                        require(SteamwovenKitTable.MapMarkers.TryGetValue(art, out var id), $"[{tag}] the {name} view's marker of art {art} has a kit part");
                        var wanted = kit && LookHolds(id!);
                        require(fromKit == wanted, $"[{tag}] the {name} view's marker of art {art} is the {(wanted ? "kit's part" : "art's frame")} ({set}; from the kit {fromKit})");
                        var units = SteamwovenKitTable.MapMarkerUnits[id!];
                        require(box.Size == new Vector2(units.Width, units.Height), $"[{tag}] the {name} view's marker of art {art} has the art's size {units}, got {box.Size}");
                    }
                    return [.. view._markersDrawn.Select(marker => (marker.Art, marker.Box))];
                }
                var laid = Drawn(true, "the kit");
                var arts = laid.Select(marker => marker.Art).ToHashSet();
                var expected = kind switch { AreaWorldMapKind.Map => StartMapMarkers.Where(art => art != AreaWorldMapArtLayout.WaypointArt || map.Waypoints.Count > 0), AreaWorldMapKind.Continent => [141, 142, 143, 144], _ => [141, 142, 143, 144, AreaWorldMapArtLayout.PartyArt] };
                require(arts.IsSupersetOf(expected), $"[{tag}] the {name} view draws the markers {string.Join(",", expected)} (drew {string.Join(",", arts.Order())})");
                if (kind == AreaWorldMapKind.Map)
                {
                    require(map.Waypoints.Count > 0, $"[{tag}] the check's map holds a waypoint");
                    // The picture itself: nothing lies over the waypoint's marker, and its box's centre is the part's colour.
                    var box = laid.Last(marker => marker.Art == AreaWorldMapArtLayout.WaypointArt).Box;
                    var at = view.WindowPointForSelfTest(AreaWorldMapArtLayout.View.X + box.GetCenter().X, AreaWorldMapArtLayout.View.Y + box.GetCenter().Y);
                    using var image = GetViewport().GetTexture().GetImage();
                    var seen = image.GetPixel((int)at.X, (int)at.Y);
                    require(KitLookCapture || Near(seen, KitGlyph), $"[{tag}] the waypoint's marker is the kit's part on the screen (got {seen})");
                }
                if (BigButtonsOn && size != default) await CaptureKitMapMarkersAsync(tag, size, panel, view, name, frames, require);
                if (withoutMarkers is not null)
                {
                    withoutMarkers();
                    panel.Relayout(); view.Redraw(); await frames(4);
                    require(view.KitBackgroundShown, $"[{tag}] a set without the map markers keeps the kit's map background");
                    require(Drawn(false, "a set without the markers").SequenceEqual(laid), $"[{tag}] the {name} view's arts stand at the boxes of the kit's parts");
                    restore();
                    panel.Relayout(); view.Redraw(); await frames(4);
                    Drawn(true, "the kit again");
                }
                GD.Print($"ARC-UI-3338 {tag} {name} view: {view._markersDrawn.Count(marker => marker.Kit)} of {laid.Count} markers from the kit, arts {string.Join(",", arts.Order())}");
            }
        }
        finally
        {
            session.ClearLastDiscoveredArea(session.Version);
            view.Open(own, session.IsAreaKnown, town, mapNotes, continentNotes);
            await frames(3);
        }
    }

    /// <summary>ARC-UI-3338: the view in the three looks (whole frames through the big buttons' capture) and the boxes of the markers of each look, in the view's units.</summary>
    private async Task CaptureKitMapMarkersAsync(string tag, Vector2I size, AreaGameBarPanel panel, AreaWorldMapArtView view, string name, Func<int, Task> frames, Action<bool, string> require)
    {
        var area = AreaWorldMapArtLayout.View;
        var boxes = new Dictionary<string, object>();
        var target = new BigButtonTarget("map", "markers-" + name, 0, new Rect2(area.X, area.Y, area.Width, area.Height), point => view.WindowPointForSelfTest(point.X, point.Y), _ => { }, (_, _) => { }, () => view.Redraw())
        {
            Margin = 0,
            Posed = async look =>
            {
                // "now": the kit without the marker parts, as a set that lacks them publishes.
                if (look == "now") foreach (var id in SteamwovenKitTable.MapMarkerUnits.Keys) AreaKitFixtures.Held.Remove(id);
                view.Redraw();
                await frames(3);
                require(view._markersDrawn.All(marker => marker.Kit == (look == "after" && SteamwovenKitTable.MapMarkers.TryGetValue(marker.Art, out var id) && LookHolds(id))), $"[{tag}] the {name} view's look {look} draws its markers from {(look == "after" ? "the kit" : "the arts")}");
                boxes[look] = view._markersDrawn.Select(marker => new { marker.Art, marker.Kit, Box = new[] { marker.Box.Position.X, marker.Box.Position.Y, marker.Box.Size.X, marker.Box.Size.Y } }).ToArray();
            },
        };
        await CaptureBigButtonStatesAsync(tag, size, panel, target, frames, require, ["idle"], whole: true);
        var capture = System.IO.Path.GetFullPath(System.Environment.GetEnvironmentVariable("ARC_AREA_BAR_CAPTURE")!);
        System.IO.File.WriteAllText($"{capture}-markers-{tag}-{name}.json", JsonSerializer.Serialize(boxes));
    }
}
