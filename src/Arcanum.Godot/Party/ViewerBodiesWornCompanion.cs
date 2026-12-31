using Arcanum.Data.Area;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-RENDER-4174 (ledger BA1, BA2, BA7, BA10): a companion is drawn from its template (the T0 body of its home map), so what it wears now does not show. The same rule as an NPC's (AreaNpcWornArt, ARC-RENDER-4167) gives the art its
// body shows once its body-armour slot is no longer the one its map data wears; a companion of the shown window and one of another window (a visitor) go through it alike, because the rule reads the session's NPC record by identity.
// ARC-RENDER-5716 (BA7): a dead companion of another window or map, which the group no longer holds, goes through it too, so its corpse lies in what it wears, and a looted one is redrawn as a living wearer is.
// ARC-RENDER-5886 (TR4, TR6): a companion a spell gave a monster body is drawn with that art (AreaNpcWornArt.TraitArt) in the same way, at home, away and dead; no worn armour shows on it (AreaNpcWornArt).
// The body is substituted at the drawing, so the stand, the walk, the armed, the fidget and the attack art are all read from the worn art. The session keeps no NPC art: a loaded game or a new map derives it again.
internal sealed partial class ViewerBodies
{
    internal sealed record WornCompanion(uint Art, AreaVisualRecord Visual, AreaBodyPose Pose);

    internal readonly Dictionary<string, WornCompanion> _wornCompanions = [];
    private (ObjectMark Session, long Revision, ObjectMark Area, ObjectMark? Group, int Count)? _wornCompanionsStamp;

    /// <summary>Drops the redressed bodies and the stamp, which holds the session and the group.</summary>
    internal void ForgetWornCompanions() { _wornCompanions.Clear(); _wornCompanionsStamp = null; }

    /// <summary>A group bound again on the shown map: the redressed bodies stay until the next refresh compares them, so a companion that died in what it wore keeps it (ARC-RENDER-5716).</summary>
    internal void RecheckWornCompanions() { _wornCompanionsStamp = null; _client.RecheckFallenBodies(); }

    /// <summary>Brings the redressed companion bodies up to date with what the group's companions and the fallen visitors (<see cref="IBodiesPort.FallenVisitorsHere"/>) wear. Cheap while nothing changed: nothing is asked unless the session revision, the map or the group changed.</summary>
    internal void RefreshWornCompanions(AreaCompanionGroup? group)
    {
        if (_scene.Session is not { } session || _client.CombatHost is not { } combat || _scene.Area is not { } area)
        {
            _wornCompanions.Clear(); _wornCompanionsStamp = null;
            return;
        }
        var stamp = (Session: ObjectMark.Of(session), session.Version.Revision, Area: ObjectMark.Of(area), Group: ObjectMark.Of(group), Count: group?.Companions.Count ?? 0);
        if (_wornCompanionsStamp is { } known && ReferenceEquals(known.Session, stamp.Session) && known.Revision == stamp.Revision && ReferenceEquals(known.Area, stamp.Area)
            && ReferenceEquals(known.Group, stamp.Group) && known.Count == stamp.Count) return;
        _wornCompanionsStamp = stamp;
        var found = new HashSet<string>(StringComparer.Ordinal);
        var bodies = (group?.Companions ?? []).Select(c => (c.Entity, c.Speaker.Row));
        if (_client.InventoryHost?.Maps.FirstOrDefault(m => m.RuntimeMap == area.Snapshot.RuntimeMap) is { } shown) bodies = bodies.Concat(_client.FallenVisitorsHere(session, shown).Select(f => (f.Template.Entity, f.Template.Speaker.Row)));
        foreach (var (entity, row) in bodies.ToArray())
        {
            var art = session.QueryTraitArt(entity) is { } monster ? _client.CurrentArt(row) is { } own ? AreaNpcWornArt.TraitArt(AreaNpcWornArt.Own(own, row, entity, session), monster) : null : AreaNpcWornArt.Changed(row, entity, session, item => combat.HeldItemFields(session, entity, item)?.Item?.UseArtFragment);
            if (art is not { } aid) continue;
            if (!_wornArtLoads.TryGetValue(aid, out var load))
            {
                if (_client.ExtraArt() is not { } extra) continue;
                _wornArtLoads[aid] = load = ReadCritterArt(aid, area, extra);
                GD.Print($"ARC-RENDER-4174 worn-art art=0x{aid:X8} status={load.Status} detail={load.Detail}");
            }
            // An art that does not read keeps the body as the template draws it.
            if (load.Visual is not { } visual || load.Pose is not { } pose) continue;
            ((AreaFrameOverlay)_client.AreaFrames()).Add(pose.Key, pose.Frame);
            _client.ExtraVisuals[visual.Key] = visual;
            found.Add(entity);
            if (_wornCompanions.TryGetValue(entity, out var held) && held.Art == aid && ReferenceEquals(held.Visual, visual)) continue;
            _wornCompanions[entity] = new(aid, visual, pose);
            _client.RedrawFallen(area, area.Snapshot.RuntimeMap, entity); _client.RecheckFallenBodies();
            GD.Print($"ARC-RENDER-4174 worn-companion entity={entity} art=0x{aid:X8}");
        }
        foreach (var gone in _wornCompanions.Keys.Where(entity => !found.Contains(entity)).ToArray()) { _wornCompanions.Remove(gone); _client.RedrawFallen(area, area.Snapshot.RuntimeMap, gone); _client.RecheckFallenBodies(); }
    }

    /// <summary>The body of the companion <paramref name="entity"/> (its map data's <paramref name="row"/>) with the art of what it wears now, in place of its template's one (<paramref name="command"/>, of the visual <paramref name="was"/>); null when its body stands as the template draws it.</summary>
    internal (AreaDrawCommand Command, AreaVisualRecord Visual)? DressedCompanion(string entity, AreaObjectRecord row, AreaDrawCommand command, AreaVisualRecord was)
    {
        if (!_wornCompanions.TryGetValue(entity, out var worn) || command.Visual != was.Key || worn.Visual.RawArt >> 28 is 1 or 3 || was.RawArt >> 28 is 1 or 3) return null;
        var pose = worn.Pose;
        if (_scene.Session is { } session && AreaNpcWornArt.Raised(row, entity, session)) command = AreaFlatBodies.StandUp(command);
        return (AreaBodyMoveArt.Redress(command, row, was, worn.Visual, pose), worn.Visual);
    }

    /// <summary>The visual a companion's body is drawn from: the redressed one when it wears other body armour than its map data, else its template's.</summary>
    private AreaVisualRecord CompanionBodyVisual(string entity, AreaVisualRecord templated) =>
        _wornCompanions.TryGetValue(entity, out var worn) ? worn.Visual : templated;
}
