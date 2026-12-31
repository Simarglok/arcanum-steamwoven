using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-RENDER-4167 (ledger BA1, BA2): an NPC of the shown map whose body armour is no longer the one its map data wears, or that its map data holds dead and that was raised, is drawn with the art the original writes then (AreaNpcWornArt), alive or dead: the body of
// that art stands in place of the plan's one, and the fallen, walk and armed poses are read from it. The session keeps no NPC art, so a loaded game derives it again.
internal sealed partial class ViewerBodies
{
    internal Dictionary<AreaObjectKey, AreaDrawCommand> _wornBodies = [];
    // The art id and the body it replaced of each body in the layer (an unchanged pair keeps its command and the moves' cycle).
    private readonly Dictionary<AreaObjectKey, (uint Art, AreaDrawCommand Base)> _wornBodiesFrom = [];
    private readonly Dictionary<uint, AreaCreatedCritterArtLoad> _wornArtLoads = [];

    /// <summary>A cleared or replaced map forgets the redressed bodies and the arts read for them.</summary>
    internal void RetireWornBodies()
    {
        foreach (var key in _wornBodies.Keys) _bodyCycles.Remove(key);
        _wornBodies = []; _wornBodiesFrom.Clear(); _wornArtLoads.Clear(); ForgetWornCompanions();
    }

    /// <summary>The plan's body of an NPC of the shown map (a created critter's: its ground body), before any other layer.</summary>
    internal AreaDrawCommand? PlanBody(AreaObjectKey key) =>
        _client.AreaOverlay is { } overlay && overlay.Bodies.TryGetValue(key, out var own) ? own : _client.GroundBodies.GetValueOrDefault(key);

    /// <summary>Brings the redressed bodies of the shown map up to date with what its NPCs wear. Cheap while nothing changed: one session query per NPC.</summary>
    internal void SyncWornBodies(AreaLoadResult area, GameSessionOwner session, IEnumerable<(AreaInventoryMap Map, SessionSeedHolder Holder)> holders)
    {
        if (_client.CombatHost is not { } combat) return;
        var found = new HashSet<AreaObjectKey>();
        foreach (var (map, holder) in holders)
        {
            if (holder.Kind != SessionHolderKind.Npc || !map.TryGetRow(holder.Entity, out var row)) continue;
            var art = AreaNpcWornArt.Changed(row, holder.Entity, session, item => combat.HeldItemFields(session, map.RuntimeMap, holder.Entity, item)?.Item?.UseArtFragment);
            if (art is not { } aid || PlanBody(row.Key) is not { } command || !_client.TryBodyVisual(command.Visual, out var was)) continue;
            if (AreaNpcWornArt.Raised(row, holder.Entity, session)) command = AreaFlatBodies.StandUp(command);
            found.Add(row.Key);
            if (_wornBodiesFrom.TryGetValue(row.Key, out var held) && held == (aid, command)) continue;
            if (!_wornArtLoads.TryGetValue(aid, out var load))
            {
                if (_client.ExtraArt() is not { } extra) { found.Remove(row.Key); continue; }
                _wornArtLoads[aid] = load = ReadCritterArt(aid, area, extra);
                GD.Print($"ARC-RENDER-4167 worn-art art=0x{aid:X8} status={load.Status} detail={load.Detail}");
            }
            // An art that does not read keeps the body as it was drawn.
            if (load.Visual is not { } visual || load.Pose is not { } pose) { found.Remove(row.Key); continue; }
            ((AreaFrameOverlay)_client.AreaFrames()).Add(pose.Key, pose.Frame);
            _client.ExtraVisuals[visual.Key] = visual;
            _wornBodies[row.Key] = AreaBodyMoveArt.Redress(command, row, was, visual, pose);
            _wornBodiesFrom[row.Key] = (aid, command);
            RedrawBody(area, map.RuntimeMap, holder.Entity, row.Key);
            GD.Print($"ARC-RENDER-4167 worn-body entity={holder.Entity} art=0x{was.RawArt:X8} -> 0x{aid:X8}");
        }
        foreach (var gone in _wornBodies.Keys.Where(key => !found.Contains(key)).ToArray())
        {
            _wornBodies.Remove(gone); _wornBodiesFrom.Remove(gone);
            foreach (var (map, holder) in holders)
                if (holder.Kind == SessionHolderKind.Npc && map.TryGetRow(holder.Entity, out var row) && row.Key == gone) { RedrawBody(area, map.RuntimeMap, holder.Entity, gone); break; }
        }
    }

    // A body whose art changed: its move cycle and fallen poses were read from the other art. A lying body keeps its show's times and takes the new art's frames.
    private void RedrawBody(AreaLoadResult area, int runtimeMap, string entity, AreaObjectKey key)
    {
        _bodyCycles.Remove(key);
        _client.RedrawFallen(area, runtimeMap, entity);
    }
}
