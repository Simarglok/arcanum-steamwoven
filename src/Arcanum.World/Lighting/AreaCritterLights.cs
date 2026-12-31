using Arcanum.Data.Area;
using Arcanum.Data.Lighting;
using Arcanum.Data.Terrain;
using Arcanum.Session;

namespace Arcanum.World;

/// <summary>
/// ARC-DEV-353: where a critter that left its T0 place stands now: the world cell it holds and the projected pixel shift of its continuous
/// anchor from its T0 anchor (the shift the moved body command carries, <see cref="AreaAiMovers.Commands"/>,
/// <see cref="AreaCompanionGroup.Commands"/>), before any walk frame changes its drawn rectangle.
/// </summary>
public readonly record struct AreaCritterPose(AreaObjectKey Key, long CellX, long CellY, int ShiftX, int ShiftY);

/// <summary>
/// ARC-DEV-353 (V7d second part, ledger LT10, LT12): a critter's light is its saved primary light (the original writes it from the worn
/// items when they change, EQ12) and it moves with the critter; the sector load builds it at the critter's T0 place, and every move of
/// the object moves its lights with it.
/// </summary>
public static class AreaCritterLights
{
    /// <summary>
    /// The critter's light where the critter stands: its saved light with the critter's cell, and the screen offsets that put the light the pose's
    /// shift away from where the sector load built it (<paramref name="pose"/> null: at its T0 place, as built).
    /// </summary>
    public static StationaryLight Place(ObjectLight light, AreaCritterPose? pose)
    {
        ArgumentNullException.ThrowIfNull(light);
        if (!light.Critter) throw new ArgumentException("Not a critter's light.", nameof(light));
        var flags = ObjectLightReader.FlagsAtLoad(light, 12);
        var (cellX, cellY, offsetX, offsetY) = Stand(light.X, light.Y, light.OffsetX, light.OffsetY, pose);
        var sector = new Arcanum.Data.Area.AreaSectorCoordinate(cellX >> 6, cellY >> 6).Packed;
        return new StationaryLight(sector, -1, cellX, cellY, offsetX, offsetY, flags, light.ArtId, light.Color, light.Object.ObjectIdSha256)
        { Owner = light.Object, Slot = light.Slot, SourceKind = light.SourceKind };
    }

    /// <summary>
    /// ARC-RENDER-5795 (0x467E80, ledger RM3d): the saved primary lights of the visitors of the shown map: the companions of <paramref name="npcs"/> (<see cref="AreaCompanionGroup.WithCarried"/>) that its
    /// <paramref name="scene"/> does not list, and the <paramref name="fallen"/> (<see cref="AreaInventoryHost.FallenStands"/>), so those whose light only the plan of their home map has. The light belongs to the object, so it comes along:
    /// a companion's at the cell and offsets its pose is counted from (<see cref="Place"/>), a dead one's where the body lies (<c>Lies</c>: no pose moves it). Left out are those whose light the session recalculated
    /// (<paramref name="recalculated"/>). A critter the session created (<paramref name="created"/>, <see cref="AreaAiHost.CreatedLit"/>) is in no map's plan either, so its light comes from its row, which
    /// has its prototype's or its generator's fields, and stands where it stands or lies (0x442260, ledger R5857-1, ARC-RENDER-5857). Those of the scene that are here while their first cell is outside the shown window
    /// (<paramref name="outside"/>, <see cref="AreaOutsideLights.Part"/>) are in no light of the window's plan and come from their rows too.
    /// </summary>
    public static IReadOnlyList<(ObjectLight Light, bool Lies)> Visitors(IReadOnlyList<AreaAiNpc> scene, IReadOnlyList<AreaAiNpc> npcs, IReadOnlyList<(AreaAiNpc Npc, int OffsetX, int OffsetY)> fallen,
        IReadOnlyList<AreaAiNpc> created, IEnumerable<string> recalculated, IReadOnlyList<AreaAiNpc>? outside = null)
    {
        ArgumentNullException.ThrowIfNull(scene); ArgumentNullException.ThrowIfNull(npcs); ArgumentNullException.ThrowIfNull(fallen); ArgumentNullException.ThrowIfNull(created); ArgumentNullException.ThrowIfNull(recalculated);
        // WithCarried hands the scene itself back when nobody is carried here.
        if (ReferenceEquals(scene, npcs) && fallen.Count == 0 && created.Count == 0 && outside is not { Count: > 0 }) return [];
        // The carried ones follow the scene's own there, so the scene is not walked: this runs at every revision of the session.
        var known = new HashSet<string>(recalculated, StringComparer.Ordinal);
        var lights = new List<(ObjectLight, bool)>();
        void Add(AreaAiNpc npc, int offsetX, int offsetY, bool lies)
        {
            if (!known.Add(npc.Entity) || ObjectLightReader.CritterPrimary(npc.Row) is not { } light) return;
            lights.Add((light with { X = npc.Origin.X, Y = npc.Origin.Y, OffsetX = offsetX, OffsetY = offsetY }, lies));
        }
        for (var i = scene.Count; i < npcs.Count; i++) Add(npcs[i], npcs[i].MapOffset.X, npcs[i].MapOffset.Y, false);
        foreach (var (npc, offsetX, offsetY) in fallen) Add(npc, offsetX, offsetY, true);
        // The movers keep the pose of a created critter that died on this map, so its body is stood by it as a map NPC's is.
        foreach (var npc in created) Add(npc, npc.MapOffset.X, npc.MapOffset.Y, false);
        foreach (var npc in outside ?? []) Add(npc, npc.MapOffset.X, npc.MapOffset.Y, false);
        return lights;
    }

    /// <summary>
    /// ARC-AI-1605 (ledger AW18, VBG9): the screen offset a walking critter has left inside its committed cell: the projected distance (the grid's 40 and 20 pixel steps, as <see cref="Stand"/> and the companions' pose project it)
    /// from the cell's centre to its continuous anchor, which the original keeps in the object's pixel offset (fields 3 and 4) while a step is under way and zeroes at the end of the walk. (0, 0) for a critter at rest. The
    /// anchor and the cell are in the same grid coordinates (an anchor at the cell's centre is the integer cell), so no chart conversion is needed.
    /// </summary>
    public static (int X, int Y) StepOffset(Arcanum.Simulation.Movement.ExactScalar anchorU, Arcanum.Simulation.Movement.ExactScalar anchorV, Arcanum.Simulation.Movement.CellCoord committed)
    {
        return StepOffset(GridActorMath.Seconds(anchorU) - committed.X, GridActorMath.Seconds(anchorV) - committed.Y);
    }

    /// <summary>The same from the anchor's distance to the committed cell in cells (<paramref name="du"/>, <paramref name="dv"/>).</summary>
    public static (int X, int Y) StepOffset(double du, double dv)
    {
        return ((int)Math.Round(40 * (dv - du), MidpointRounding.AwayFromZero), (int)Math.Round(20 * (du + dv), MidpointRounding.AwayFromZero));
    }

    /// <summary>
    /// ARC-MAGIC-1229: where something that sits at <paramref name="baseX"/>, <paramref name="baseY"/> with the screen offsets of its T0 place stands once its critter has the
    /// <paramref name="pose"/> (null: still at its T0 place): the pose's cell and the offsets that put it the pose's shift away from the T0 anchor. The light of an eye candy on a
    /// critter (<see cref="AreaEyeCandyLights"/>) moves with the critter the same way as the critter's own light (LT10).
    /// </summary>
    public static (long CellX, long CellY, int OffsetX, int OffsetY) Stand(long baseX, long baseY, int baseOffsetX, int baseOffsetY, AreaCritterPose? pose)
    {
        if (pose is not { } moved) return (baseX, baseY, baseOffsetX, baseOffsetY);
        // The light stands at its tile's screen point plus its offsets; a different cell moves the tile by the projection of the
        // cell difference, which the shift already includes, so the offsets take only what remains.
        var tile = TerrainGeometry.Project(checked((int)(moved.CellX - baseX)), checked((int)(moved.CellY - baseY)));
        var origin = TerrainGeometry.Project(0, 0);
        return (moved.CellX, moved.CellY, checked(baseOffsetX + moved.ShiftX - (tile.X - origin.X)), checked(baseOffsetY + moved.ShiftY - (tile.Y - origin.Y)));
    }
}
