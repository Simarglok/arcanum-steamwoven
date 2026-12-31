using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// The bodies of the creatures that stand or lie in the shown window while their first cell is outside it (AreaOutsideBodies says which). They join the ground bodies, where the created critters have theirs, so the worn and monster
// bodies, the movers, the fallen poses, the light and the pick find them as they find those.
internal sealed partial class ViewerBodies
{
    private AreaOutsideBodies? _outside;
    // The frames the bodies were read into, which go with the shown map; a weak reference, so that a map left behind is not held.
    private WeakReference? _outsideOf;
    private readonly Dictionary<AreaObjectKey, AreaDrawCommand?> _outsideBodies = [];

    /// <summary>The rows of those creatures the last sync of the ground bodies named; none while that sync was another window's.</summary>
    internal IEnumerable<AreaObjectRecord> OutsideRows => _client.AreaOverlay is { } shown && ReferenceEquals(_outsideOf?.Target, shown.Frames) ? _outside!.Named.Select(one => one.Row) : [];

    /// <summary>How many they are; it only grows while a window is shown, so what was made of them is made again when it changes.</summary>
    internal int OutsideCount => _client.AreaOverlay is { } shown && ReferenceEquals(_outsideOf?.Target, shown.Frames) ? _outside!.Named.Count : 0;

    /// <summary>Adds those bodies to <paramref name="bodies"/>. The art of each is read once per shown window. Returns whether one is new.</summary>
    internal bool AddOutsideBodies(AreaLoadResult area, GameSessionOwner session, Dictionary<AreaObjectKey, AreaDrawCommand> bodies)
    {
        var frames = _client.AreaFrames();
        if (_outside is null || !ReferenceEquals(_outsideOf?.Target, frames)) { RetireOutsideBodies(); _outside = new(area.Snapshot); _outsideOf = new(frames); }
        var here = _outside.Here(session);
        if (here.Count == 0 || _outsideBodies.Count < here.Count && _client.ExtraArt() is null) return false;
        var added = false;
        foreach (var (entity, row) in here)
        {
            if (!_outsideBodies.TryGetValue(row.Key, out var body))
            {
                _outsideBodies[row.Key] = body = ReadOutsideBody(area, entity, row);
                added |= body is not null;
            }
            if (body is not null) bodies[row.Key] = body;
        }
        return added;
    }

    /// <summary>A cleared or replaced map forgets the creatures of its ring and their bodies.</summary>
    private void RetireOutsideBodies() { _outside = null; _outsideOf = null; _outsideBodies.Clear(); }

    // An art that does not read leaves the creature undrawn, said once for a window.
    private AreaDrawCommand? ReadOutsideBody(AreaLoadResult area, string entity, AreaObjectRecord row)
    {
        var load = ReadCritterArt(_client.CurrentArt(row)!.Value, area, _client.ExtraArt()!);
        GD.Print($"ARC-RENDER-6791 outside-body entity={entity} first-cell={row.WorldX},{row.WorldY} status={load.Status} detail={load.Detail}");
        if (load.Visual is not { } art || load.Pose is not { } pose) return null;
        var (command, visual) = AreaOutsideBodies.Body(area.Plan.Chart, row, art);
        ((AreaFrameOverlay)_client.AreaFrames()).Add(pose.Key, pose.Frame);
        _client.ExtraVisuals[visual.Key] = visual;
        return command with { Frame = pose.Key };
    }
}
