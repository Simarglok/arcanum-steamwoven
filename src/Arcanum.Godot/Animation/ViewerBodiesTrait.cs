using Arcanum.Data.Area;
using Arcanum.Data.Objects;
using Arcanum.Session;
using Arcanum.Simulation.Equipment;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-MAGIC-046 (MA-8 second slice; ledger TR4, TR6): the monster body of an NPC the Trait component transformed. The session keeps the species and palette the spell chose (ARC-MAGIC-040); the original builds
// the new art id from the monster class (12), the species, the old art's rotation and animation, the weapon-part bit of the old art and the palette. The body is drawn through the same path as the body of a
// critter the session created (class 12 already reads there, AreaCreatedCritterArt): its stand pose at the NPC's T0 cell as the T0 body of the shown map (NpcT0Body, so the AI movers move it as they move any
// NPC's, AnimateAiMovers) and, for an NPC that never moved, among the moving bodies the canvas draws over the plan's own T0 body. The restore removes the record and the NPC's own body is back. A companion's
// monster body is put on where the companion group's bodies are dressed (RefreshWornCompanions, ARC-RENDER-5886); here its change only asks for the redraw. A change also reaches the pose of an NPC that lies (ReplaceTraitBodies, ARC-RENDER-6353). Not done: the weapon a monster shows in combat mode (the armed ART repairs
// to bare hands when the monster has none) and the hero (the actor profile is the human's).
internal sealed partial class ViewerBodies
{
    // The monster bodies of the shown map by NPC row, the session's records they were built from and the map and host they were built for.
    internal Dictionary<AreaObjectKey, AreaDrawCommand> _traitBodies = [];
    private IReadOnlyList<SessionTraitArtRecord> _traitBodiesFrom = [];
    // ARC-DEV-2150: the stamp names the map, host and scene the bodies were built for by weak references: strong fields held the retired map's AreaLoadResult (host -> scene -> area)
    // after a map stage (the resources smoke stage's RETIRED_GENERATION_ALIVE), and a stamp must never keep a generation alive.
    private (WeakReference? Area, WeakReference? Host, WeakReference? Scene) _traitBodiesFor;
    private bool TraitBodiesForIs(AreaLoadResult area, AreaAiHost? host)
        => _traitBodiesFor.Area is { } a && ReferenceEquals(a.Target, area) && ReferenceEquals(_traitBodiesFor.Host?.Target, host) && ReferenceEquals(_traitBodiesFor.Scene?.Target, host?.Scene);
    /// <summary>A cleared scene forgets the monster bodies of its map, their records and the stamp they were built for.</summary>
    internal void RetireTraitBodies()
    {
        foreach (var key in _traitBodies.Keys) _bodyCycles.Remove(key);
        _traitBodies = []; _traitBodiesFrom = []; _traitBodiesFor = default; _traitArtLoads.Clear();
        RetireOutsideBodies();
        RetireWornBodies();
    }
    private readonly Dictionary<uint, AreaCreatedCritterArtLoad> _traitArtLoads = [];

    /// <summary>Brings the monster bodies of the shown map up to date with the session's records: built for each hosted NPC that has one, dropped for each that lost it. Returns whether the set or the record of a companion changed (the canvas
    /// is then republished). Cheap when no record exists and none was drawn: one query.</summary>
    internal bool SyncTraitBodies()
    {
        var records = _scene.Session?.QueryAllTraitArt() ?? [];
        // A loaded game and a new map have no host before their first world frame (or still the last map's); their NPCs are then read from the map, so a body stands and lies in its art at once (ARC-RENDER-6353).
        var host = _client.AiHost is { } running && running.Scene.RuntimeMap == _scene.Area?.Snapshot.RuntimeMap ? running : null;
        var ready = _client.AreaOverlay is not null && _scene.Area is not null && _client.ExtraArt() is not null;
        if (!ready || records.Count == 0)
        {
            // The records are kept while the map is not ready, so a companion that loses its body meanwhile is still redrawn; without the stamp the next ready sync builds the bodies.
            var companion = CompanionTraitsChanged(records);
            _traitBodiesFrom = records; _traitBodiesFor = default;
            if (_traitBodies.Count == 0) return companion;
            ReplaceTraitBodies([]); return true;
        }
        var shown = _scene.Area!;
        if (TraitBodiesForIs(shown, host) && _traitBodiesFrom.SequenceEqual(records)) return false;
        if (!ReferenceEquals(_traitBodiesFor.Area?.Target, shown)) _traitArtLoads.Clear();
        _traitBodiesFor = (new WeakReference(shown), host is null ? null : new WeakReference(host), host is null ? null : new WeakReference(host.Scene));
        var companions = CompanionTraitsChanged(records);
        _traitBodiesFrom = records;
        var extra = _client.ExtraArt()!;
        var frames = (AreaFrameOverlay)_client.AreaFrames();
        var bodies = new Dictionary<AreaObjectKey, AreaDrawCommand>();
        var mapNpcs = host is null ? _client.MapNpcs() : [];
        foreach (var record in records)
        {
            if ((host is null ? mapNpcs.FirstOrDefault(n => n.Entity == record.Entity) : host.Scene.Npcs.FirstOrDefault(n => n.Entity == record.Entity)) is not { } npc) continue;
            if (npc.Row.WorldX is null || npc.Row.WorldY is null || _client.CurrentArt(npc.Row) is not { } own) continue;
            var aid = AreaNpcWornArt.TraitArt(AreaNpcWornArt.Own(own, npc.Row, npc.Entity, _scene.Session!), record.Art);
            if (!_traitArtLoads.TryGetValue(aid, out var load))
            {
                _traitArtLoads[aid] = load = ReadCritterArt(aid, shown, extra);
                GD.Print($"ARC-MAGIC-046 trait-art art=0x{aid:X8} species={record.Art.Species} palette={record.Art.Palette} status={load.Status} detail={load.Detail}");
            }
            if (load.Visual is not { } visual || load.Pose is not { } pose) continue;
            frames.Add(pose.Key, pose.Frame);
            _client.ExtraVisuals[visual.Key] = visual;
            var key = npc.Row.Key;
            // ARC-RENDER-5610: the apply writes the art, not the blit flags (but for the elemental species, whose 0x10 the body styles add), so the NPC's own blend stays on its new body, and so do its scale and shrunk flag (ARC-RENDER-5700).
            bodies[key] = AreaScenePlan.PlaceRow(shown.Plan.Chart, npc.Row, visual) with { Frame = pose.Key };
        }
        var changed = bodies.Count != _traitBodies.Count || bodies.Any(pair => !_traitBodies.TryGetValue(pair.Key, out var was) || was != pair.Value);
        ReplaceTraitBodies(bodies);
        GD.Print($"ARC-MAGIC-046 trait-bodies records={records.Count} drawn={bodies.Count} changed={changed}");
        return changed || companions;
    }

    // A mover's gait cycle and a lying body's pose are of the body they were read for: only the NPCs whose body changed (added, removed or replaced) start their cycle again, and those that lie take the pose of the body
    // they have now and keep their show's times (ARC-RENDER-6353), as a change of worn art does (RedrawBody).
    private void ReplaceTraitBodies(Dictionary<AreaObjectKey, AreaDrawCommand> bodies)
    {
        var was = _traitBodies;
        _traitBodies = bodies;
        var redrawn = bodies.Keys.Union(was.Keys).Where(key => !bodies.TryGetValue(key, out var now) || !was.TryGetValue(key, out var old) || now != old).ToHashSet();
        if (redrawn.Count == 0) return;
        foreach (var key in redrawn) _bodyCycles.Remove(key);
        _client.RedrawFallen(redrawn);
    }

    // Whether a companion of the group gained, lost or changed its monster body since the records the bodies were last built from.
    private bool CompanionTraitsChanged(IReadOnlyList<SessionTraitArtRecord> records) =>
        _client.AreaCompanions is { } group && _traitBodiesFrom.Except(records).Union(records.Except(_traitBodiesFrom)).Any(record => group.Companions.Any(c => c.Entity == record.Entity));
}
