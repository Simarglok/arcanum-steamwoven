using Arcanum.Data.Area;
using Arcanum.Data.Lighting;
using Arcanum.Session;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-MAGIC-1229 (FR-LIGHT-011, ledger IW2–IW5, LT10, LT14): the live light a lit eye candy (Illuminate, 65) keeps on its object while its run is shown. The light is not an object light of
// the map: the overlay host answers it from the shown runs (AreaEyeCandyHost.Lights), and the carried-light source of the lighting (TerrainViewerAreaLighting.cs, the lights that move with
// a creature) stands it where the object stands now, so the drawn glow and the darkness sampler (AreaCellLightLevel) see the same light and it follows its object. Not ready:
// a light ART number whose frame the map's lighting did not load (counted, logged once).
internal sealed partial class ViewerEyeCandy
{
    private readonly HashSet<int> _eyeCandyLightMissing = [];

    /// <summary>How many live eye candy lights the shown overlay runs keep now (0 without a host).</summary>
    internal int EyeCandyLightCount() => ShownEyeCandyHost?.Lights().Count() ?? 0;

    /// <summary>A signature of the live eye candy lights (owner, run, slot, art, colour; a queued cast shows its own in the run and slot of the one before it): it changes when a glow starts, ends or is replaced by another in the same frame (0 for none).</summary>
    internal int EyeCandyLightKey()
    {
        var hash = new HashCode(); var any = false;
        foreach (var light in ShownEyeCandyHost?.Lights() ?? []) { hash.Add(light.Owner); hash.Add(light.Handle); hash.Add(light.Slot); hash.Add(light.ArtNumber); hash.Add(light.Color); any = true; }
        return any ? hash.ToHashCode() | 1 : 0;
    }

    /// <summary>The live eye candy lights where their objects stand now, with the frames of their light ARTs: the hero's at its placement (with its offsets, as the hero's carried light), a map
    /// critter's at its cell with the shift of its pose (LT10), a created critter's at its cell. A light whose object is not here (a companion on another map) or whose ART frame was not loaded is left out.</summary>
    internal void AddEyeCandyLights(AreaLightingPlan lighting, AreaLocalLighting local, ActorDiagnosticPlacementInput placement, IReadOnlyDictionary<AreaObjectKey, AreaCritterPose> poses,
        IReadOnlySet<AreaObjectKey>? absent, Dictionary<int, StationaryLightFrame> frames, List<StationaryLight> lights, Func<long, long, int, int, bool> near)
    {
        if (ShownEyeCandyHost is not { } host || _scene.Session is not { } session) return;
        foreach (var lit in host.Lights())
        {
            var frame = (lit.ArtNumber == Arcanum.Data.Lighting.CarriedLightRules.ArtNumber ? lighting.CarriedFrame : null) ?? local.Field.Source.Frames.GetValueOrDefault(lit.ArtNumber) ?? local.CritterFrames.GetValueOrDefault(lit.ArtNumber);
            if (frame is null)
            {
                if (_eyeCandyLightMissing.Add(lit.ArtNumber)) GD.Print($"ARC-MAGIC-1229 eye-candy-light-art-missing number={lit.ArtNumber}");
                continue;
            }
            StationaryLight? stood = null;
            if (lit.Owner == SessionSpellCaster.Hero)
            {
                if (placement.MapX is { } x && placement.MapY is { } y)
                    stood = AreaEyeCandyLights.ToLight(lit, checked(local.Chart.OriginX + x), checked(local.Chart.OriginY + y), placement.InstanceOffsetX ?? 0, placement.InstanceOffsetY ?? 0, TerrainCanvas.ActorSentinel);
                else if (_client.HeroWorldCell() is { } cell) stood = AreaEyeCandyLights.ToLight(lit, cell.X, cell.Y, 0, 0, TerrainCanvas.ActorSentinel);
            }
            else if (_client.SpellCastMap?.Row(lit.Owner) is { } row)
            {
                // A companion that stands on another map takes its glow with it.
                if (absent?.Contains(row.Key) == true) continue;
                if (poses.TryGetValue(row.Key, out var pose) && row.WorldX is { } baseX && row.WorldY is { } baseY)
                {
                    // ARC-RENDER-5144: the pose is the shift from the body's T0 place, which has the map data's offset.
                    var offset = new AreaAiNpc(lit.Owner, row, default).MapOffset;
                    var (cx, cy, ox, oy) = AreaCritterLights.Stand(baseX, baseY, offset.X, offset.Y, pose);
                    stood = AreaEyeCandyLights.ToLight(lit, cx, cy, ox, oy, row.Key);
                }
                else if (EyeCandyCell(session, lit.Owner) is { } live)
                {
                    // ARC-RENDER-4881 (EC9 for map rows): the light sits at the row's art offsets like the art.
                    // ARC-RENDER-5144: a critter that never moved has its map data's offset, as with a pose.
                    var (lightX, lightY) = EyeCandyObjectOffset(lit.Owner, live) ?? (row.Type == 16 && row.WorldX == live.X && row.WorldY == live.Y ? new AreaAiNpc(lit.Owner, row, default).MapOffset : (0, 0));
                    stood = AreaEyeCandyLights.ToLight(lit, live.X, live.Y, lightX, lightY, row.Key);
                }
            }
            else if (EyeCandyCell(session, lit.Owner) is { } made) stood = AreaEyeCandyLights.ToLight(lit, made.X, made.Y, 0, 0, null);
            if (stood is not { } light || !near(light.X, light.Y, light.OffsetX, light.OffsetY)) continue;
            frames.TryAdd(lit.ArtNumber, frame);
            lights.Add(light);
        }
    }
}
