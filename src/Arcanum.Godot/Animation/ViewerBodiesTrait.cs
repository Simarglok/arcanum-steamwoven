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
// monster body is put on where the companion group's bodies are dressed (RefreshWornCompanions, ARC-RENDER-5886); here its change only asks for the redraw. Not done: the fallen pose of a transformed NPC (AreaFallenPoses reads the T0 visual), the weapon a monster shows in combat mode (the armed ART repairs
// to bare hands when the monster has none) and the hero (the actor profile is the human's).
internal sealed partial class ViewerBodies
{
    // The monster bodies of the shown map by NPC row, the session's records they were built from and the map and host they were built for.
    internal Dictionary<AreaObjectKey, AreaDrawCommand> _traitBodies = [];
    private IReadOnlyList<SessionTraitArtRecord> _traitBodiesFrom = [];
    // ARC-DEV-2150: the stamp names the map, host and scene the bodies were built for by weak references: strong fields held the retired map's AreaLoadResult (host -> scene -> area)
    // after a map stage (the resources smoke stage's RETIRED_GENERATION_ALIVE), and a stamp must never keep a generation alive.
    private (WeakReference? Area, WeakReference? Host, WeakReference? Scene) _traitBodiesFor;
    private bool TraitBodiesForIs(AreaLoadResult area, AreaAiHost host, AreaAiScene scene)
        => _traitBodiesFor.Area is { } a && ReferenceEquals(a.Target, area) && _traitBodiesFor.Host is { } h && ReferenceEquals(h.Target, host) && _traitBodiesFor.Scene is { } s && ReferenceEquals(s.Target, scene);
    /// <summary>A cleared scene forgets the monster bodies of its map, their records and the stamp they were built for.</summary>
    internal void RetireTraitBodies()
    {
        foreach (var key in _traitBodies.Keys) _bodyCycles.Remove(key);
        _traitBodies = []; _traitBodiesFrom = []; _traitBodiesFor = default; _traitArtLoads.Clear();
        RetireWornBodies();
    }
    private readonly Dictionary<uint, AreaCreatedCritterArtLoad> _traitArtLoads = [];

    /// <summary>The monster art id of an NPC whose own current art is <paramref name="old"/> (0x452B00 → 0x503CD0): class 12, the species, no armour or shield fields, frame 0, the old art's rotation (0x502880: bits 9 to 11
    /// for the classes 9 and 14, bits 11 to 13 for the others) and animation (0x503E20: bits 6 to 10 for a critter, monster or unique NPC art), the weapon-part bit (1 when the old art's weapon part, bits 0 to 3, is not 0) and the palette.</summary>
    internal static uint TraitArtId(uint old, SessionTraitArt art) =>
        (12u << 28) | ((uint)art.Species << 23) | ((uint)AreaScenePlan.ArtRotation(old) << 11) | ((uint)WeaponArtRules.AnimationOf(old) << 6) | ((old & 0xFu) != 0 ? 1u : 0u) | ((uint)art.Palette << 4);

    /// <summary>Brings the monster bodies of the shown map up to date with the session's records: built for each hosted NPC that has one, dropped for each that lost it. Returns whether the set or the record of a companion changed (the canvas
    /// is then republished). Cheap when no record exists and none was drawn: one query.</summary>
    internal bool SyncTraitBodies()
    {
        var records = _scene.Session?.QueryAllTraitArt() ?? [];
        var host = _client.AiHost;
        var ready = _client.AreaOverlay is not null && host is not null && _client.ExtraArt() is not null;
        if (!ready || records.Count == 0)
        {
            // The records are kept while the map is not ready, so a companion that loses its body meanwhile is still redrawn; without the stamp the next ready sync builds the bodies.
            var companion = CompanionTraitsChanged(records);
            _traitBodiesFrom = records; _traitBodiesFor = default;
            if (_traitBodies.Count == 0) return companion;
            foreach (var key in _traitBodies.Keys) _bodyCycles.Remove(key);
            _traitBodies = []; return true;
        }
        var shown = _scene.Area!;
        if (TraitBodiesForIs(shown, host!, host!.Scene) && _traitBodiesFrom.SequenceEqual(records)) return false;
        if (!ReferenceEquals(_traitBodiesFor.Area?.Target, shown)) _traitArtLoads.Clear();
        _traitBodiesFor = (new WeakReference(shown), new WeakReference(host), new WeakReference(host.Scene));
        var companions = CompanionTraitsChanged(records);
        _traitBodiesFrom = records;
        var extra = _client.ExtraArt()!;
        var frames = (AreaFrameOverlay)_client.AreaFrames();
        var bodies = new Dictionary<AreaObjectKey, AreaDrawCommand>();
        foreach (var record in records)
        {
            if (host!.Scene.Npcs.FirstOrDefault(n => n.Entity == record.Entity) is not { } npc) continue;
            if (npc.Row.WorldX is null || npc.Row.WorldY is null || _client.CurrentArt(npc.Row) is not { } own) continue;
            var aid = TraitArtId(own, record.Art);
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
        // A mover's gait cycle is of the body it was read for: only the NPCs whose body changed (a body added, removed or replaced) start theirs again.
        foreach (var key in bodies.Keys.Union(_traitBodies.Keys).Where(k => !bodies.TryGetValue(k, out var now) || !_traitBodies.TryGetValue(k, out var was) || now != was).ToArray()) _bodyCycles.Remove(key);
        _traitBodies = bodies;
        GD.Print($"ARC-MAGIC-046 trait-bodies records={records.Count} drawn={bodies.Count} changed={changed}");
        return changed || companions;
    }

    // Whether a companion of the group gained, lost or changed its monster body since the records the bodies were last built from.
    private bool CompanionTraitsChanged(IReadOnlyList<SessionTraitArtRecord> records) =>
        _client.AreaCompanions is { } group && _traitBodiesFrom.Except(records).Union(records.Except(_traitBodiesFrom)).Any(record => group.Companions.Any(c => c.Entity == record.Entity));
}
