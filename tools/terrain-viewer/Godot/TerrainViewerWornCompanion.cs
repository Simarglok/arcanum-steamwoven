using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-RENDER-4174 (ledger BA1, BA2, BA7, BA10): a companion is drawn from its template (the T0 body of its home map), so what it wears now does not show. The same rule as an NPC's (AreaNpcWornArt, ARC-RENDER-4167) gives the art its
// body shows once its body-armour slot is no longer the one its map data wears; a companion of the shown window and one of another window (a visitor) go through it alike, because the rule reads the session's NPC record by identity.
// The body is substituted at the drawing, so the stand, the walk, the armed, the fidget and the attack art are all read from the worn art. The session keeps no NPC art: a loaded game or a new map derives it again.
public partial class TerrainViewerApp
{
    private sealed record WornCompanion(uint Art, AreaVisualRecord Visual, AreaBodyPose Pose);

    private readonly Dictionary<string, WornCompanion> _wornCompanions = [];
    private (GameSessionOwner Session, long Revision, AreaLoadResult Area, AreaCompanionGroup Group, int Count)? _wornCompanionsStamp;

    /// <summary>Drops the redressed bodies and the stamp, which holds the session, the map load and the group: a retired map generation is not kept alive by them.</summary>
    private void ForgetWornCompanions() { _wornCompanions.Clear(); _wornCompanionsStamp = null; }

    /// <summary>Brings the redressed companion bodies up to date with what the group's companions wear. Cheap while nothing changed: nothing is asked unless the session revision, the map or the group changed.</summary>
    private void RefreshWornCompanions(AreaCompanionGroup group)
    {
        if (_areaSession is not { } session || _combatHost is not { } combat || _readyArea is not { } area)
        {
            _wornCompanions.Clear(); _wornCompanionsStamp = null;
            return;
        }
        var stamp = (session, session.Version.Revision, area, group, group.Companions.Count);
        if (_wornCompanionsStamp is { } known && ReferenceEquals(known.Session, stamp.session) && known.Revision == stamp.Revision && ReferenceEquals(known.Area, area)
            && ReferenceEquals(known.Group, group) && known.Count == stamp.Count) return;
        _wornCompanionsStamp = stamp;
        var found = new HashSet<string>(StringComparer.Ordinal);
        foreach (var companion in group.Companions)
        {
            var entity = companion.Entity;
            var art = AreaNpcWornArt.Changed(companion.Speaker.Row, entity, session, item => combat.HeldItemFields(session, entity, item)?.Item?.UseArtFragment);
            if (art is not { } aid) continue;
            if (!_wornArtLoads.TryGetValue(aid, out var load))
            {
                if (ExtraArt() is not { } extra) continue;
                _wornArtLoads[aid] = load = AreaCreatedCritterArt.Load(aid, area.ArtSources, extra.MappedName);
                GD.Print($"ARC-RENDER-4174 worn-art art=0x{aid:X8} status={load.Status} detail={load.Detail}");
            }
            // An art that does not read keeps the body as the template draws it.
            if (load.Visual is not { } visual || load.Pose is not { } pose) continue;
            ((AreaFrameOverlay)AreaFrames()).Add(pose.Key, pose.Frame);
            _extraVisuals[visual.Key] = visual;
            found.Add(entity);
            if (_wornCompanions.TryGetValue(entity, out var held) && held.Art == aid && ReferenceEquals(held.Visual, visual)) continue;
            _wornCompanions[entity] = new(aid, visual, pose);
            GD.Print($"ARC-RENDER-4174 worn-companion entity={entity} art=0x{aid:X8}");
        }
        foreach (var gone in _wornCompanions.Keys.Where(entity => !found.Contains(entity)).ToArray()) _wornCompanions.Remove(gone);
    }

    /// <summary>The body of <paramref name="companion"/> with the art of what it wears now, in place of its template's one (<paramref name="command"/>, of the visual <paramref name="was"/>); null when its body stands as the template draws it.</summary>
    private (AreaDrawCommand Command, AreaVisualRecord Visual)? DressedCompanion(AreaCompanion companion, AreaDrawCommand command, AreaVisualRecord was)
    {
        if (!_wornCompanions.TryGetValue(companion.Entity, out var worn) || command.Visual != was.Key || worn.Visual.RawArt >> 28 is 1 or 3 || was.RawArt >> 28 is 1 or 3) return null;
        var pose = worn.Pose;
        return (AreaScenePlan.Repose(command, companion.Speaker.Row, was, pose.Key, pose.Frame.Width, pose.Frame.Height, worn.Visual.HotX, worn.Visual.HotY) with { Visual = worn.Visual.Key, FlipX = command.FlipX ^ was.Mirrored ^ worn.Visual.Mirrored }, worn.Visual);
    }

    /// <summary>The visual a companion's body is drawn from: the redressed one when it wears other body armour than its map data, else its template's.</summary>
    private AreaVisualRecord CompanionBodyVisual(AreaCompanion companion, AreaVisualRecord templated) =>
        _wornCompanions.TryGetValue(companion.Entity, out var worn) ? worn.Visual : templated;

    // The smoke step: the body armour of a following companion is taken by the hero; the body drawn is of the art the rule gives (the stand pose, read from the worn art), and again after a quick save and load.
    private async Task<string> WornCompanionStepAsync(GameSessionOwner session, string entity, Action<bool, string> require)
    {
        if (_inventoryHost is not { } inventory || session.QueryNpcHolder(entity) is not { } holder
            || holder.Holder.Items.FirstOrDefault(item => item.Facts.InventoryLocation == (int)Arcanum.Simulation.Equipment.EquipmentSlot.Armor) is not { } armour)
        {
            require(false, "the follow stage's companion wears body armour in his map data (the real data's Virgil does)");
            return "";
        }
        uint? Wanted(GameSessionOwner now) => _areaCompanions?.Companions.FirstOrDefault(c => c.Entity == entity) is { } companion && _combatHost is { } combat
            ? AreaNpcWornArt.Changed(companion.Speaker.Row, entity, now, item => combat.HeldItemFields(now, entity, item)?.Item?.UseArtFragment) : null;
        require(Wanted(session) is null, "he wears what his map data wears: the template draws him");
        var taken = session.TakeItemFromNpc(session.Version, entity, armour.Entity, inventory.InsertCheck, inventory.ItemScripts(session), unwield: true);
        require(taken.Failure == GameSessionFailure.None, $"the hero took his body armour: {taken.Failure}");
        var aid = Wanted(session) ?? 0u;
        require(aid != 0, "the armour taken changed his art");
        async Task DrawnAsync()
        {
            for (var frame = 0; frame < 4; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            var companion = _areaCompanions!.Companions.First(c => c.Entity == entity);
            require(AreaCompanionCommands()?.FirstOrDefault(command => command.Identity == companion.Key) is { } drawn
                && TryBodyVisual(drawn.Visual, out var shown) && shown.RawArt == aid, $"his body drawn is of the art 0x{aid:X8}");
        }
        await DrawnAsync();
        // Observation for the image archive (ARC-RENDER-4174): his stand frame as the template draws it (<path>.before.png) and in the art he wears now (<path>); never committed.
        if (System.Environment.GetEnvironmentVariable("ARC_AREA_FOLLOW_CAPTURE_WORN") is { Length: > 0 } capture && _wornCompanions.GetValueOrDefault(entity) is { } worn
            && _areaCompanions!.Companions.First(c => c.Entity == entity).Template.Commands.FirstOrDefault() is { } stand && AreaFrames().TryGetValue(stand.Frame, out var was))
        {
            static Error Save(DecodedAreaFrame frame, bool flip, string path)
            {
                var image = Image.CreateFromData(frame.Width, frame.Height, false, Image.Format.Rgba8, frame.Rgba);
                if (flip) image.FlipX();
                return image.SavePng(path);
            }
            var templated = _areaCompanions!.Companions.First(c => c.Entity == entity).Template.Visuals[stand.Visual];
            require(Save(worn.Pose.Frame, stand.FlipX ^ templated.Mirrored ^ worn.Visual.Mirrored, capture) == Error.Ok && Save(was, stand.FlipX, capture + ".before.png") == Error.Ok, "the worn captures were saved");
        }
        QuickSave();
        QuickLoad();
        for (var frame = 0; frame < 4; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        require(_areaSession is { } loaded && !ReferenceEquals(loaded, session), "the quick load gave a new session");
        require(Wanted(_areaSession!) == aid, "the loaded session derives the same art");
        await DrawnAsync();
        return $"worn-companion entity={entity} art=0x{aid:X8} drawn, also after a quick save and load";
    }
}
