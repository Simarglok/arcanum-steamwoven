using Arcanum.Data.Area;
using Arcanum.World;

namespace Arcanum.Presentation.Scenario;

/// <summary>
/// ARC-WORLD-5468: the bodies of a headless scenario: the timing an NPC, a companion or a created critter steps with (its own body's, as in the viewer) and the ARTs of the map data's bodies the action clips and fidgets are timed by.
/// </summary>
public sealed partial class QuestWorld
{
    private readonly AreaArtArchives _bodyArchives = new();
    private readonly Dictionary<(AreaEntryIdentity Entry, int Palette), AreaBodyMoves> _bodyMoves = [];
    private Dictionary<AreaObjectKey, AreaVisualRecord?>? _bodyVisuals;

    private AreaBodyMoves BodyMovesOf(AreaVisualRecord visual)
    {
        if (_bodyMoves.TryGetValue((visual.Entry, visual.RequestedPalette), out var moves)) return moves;
        return _bodyMoves[(visual.Entry, visual.RequestedPalette)] = AreaBodyMoveArt.Load(visual, Area.ArtSources.GetValueOrDefault(visual.Entry.Source), _bodyArchives);
    }

    /// <summary>The timing of the body of <paramref name="entity"/> as it walks now, by its art id as in the viewer (<c>NpcBodyTiming</c>); null when no walk reads.</summary>
    public GaitTiming? BodyTiming(string entity, AreaObjectRecord row) => AreaNpcWornArt.Now(row, entity, Session, Combat) is { } art
        ? (_extraArt ??= new(_stack)).CritterTiming(art, _ai?.ShownWeapon(entity) ?? Arcanum.Simulation.Equipment.WeaponArtRules.ShownParts(art)) : null;

    // ARC-DEV-5579: the shown map's bodies by their object, read once: the kit's area never changes, and every step of every NPC asks. An object's first body command names its visual, null when the area does not hold it.
    private Dictionary<AreaObjectKey, AreaVisualRecord?> BodyVisuals()
    {
        if (_bodyVisuals is { } known) return known;
        var visuals = new Dictionary<AreaVisualKey, AreaVisualRecord>();
        foreach (var visual in Area.Snapshot.Visuals)
            if (visual.Key.Layer == AreaLayerKind.Body) visuals.TryAdd(visual.Key, visual);
        var bodies = new Dictionary<AreaObjectKey, AreaVisualRecord?>();
        foreach (var command in Area.Plan.Commands)
            if (command.Identity is { } key && command.Visual.Layer == AreaLayerKind.Body) bodies.TryAdd(key, visuals.GetValueOrDefault(command.Visual));
        return _bodyVisuals = bodies;
    }

    internal AreaVisualRecord? BodyVisualOf(string entity)
    {
        if (_bodies.Group?.Companions.FirstOrDefault(c => c.Entity == entity) is { } companion)
            return companion.Template.Commands.FirstOrDefault(c => c.Identity == companion.Key) is { } body ? companion.Template.Visuals.GetValueOrDefault(body.Visual) : null;
        if (Map.TryGetRow(entity, out var row))
            return BodyVisuals().GetValueOrDefault(row.Key);
        // ARC-COMBAT-5673: a companion of another window that died here, which the group dropped, keeps its home map's body (the viewer's BodyVisualOf).
        return _homes.Reads.Select(read => read.Template(entity)).FirstOrDefault(t => t is not null) is { } fallen ? AreaCompanionBodies.BodyOf(fallen)?.Visual : null;
    }

    // The viewer's NpcAttackArt for the clips of the action goals (a skill, a throw, a casting animation) and for the question whether a body has a crouch, so they are timed by the caster's own ART; an attack keeps the kit's fixed timing, but for a thrown weapon that shows none in the hand, which plays the same animation 14. A created critter's body is its row's art.
    private AreaAiAttackArt? ActionArt(AreaAiNpc npc, AreaAiAttackArtRequest wanted)
    {
        if (wanted.Animation != AreaBodyMoveArt.Concealed && (wanted.Animation is not (Arcanum.Simulation.Animation.ActionClip.SkillAnimation or Arcanum.Simulation.Equipment.WeaponArtRules.ThrowAnimation) || wanted.Weapon != 0)) return null;
        if ((BodyVisualOf(npc.Entity) ?? CreatedBody(npc.Row)) is not { } visual) return null;
        var load = AreaBodyMoveArt.LoadArmed(visual, Area.ArtSources.GetValueOrDefault(visual.Entry.Source), wanted.Animation, wanted.Weapon, wanted.Shield, _bodyArchives);
        if (load.Status == AreaBodyMoveStatus.ArtMissing) return AreaAiAttackArt.NoFile(wanted);
        return load.Art is { } art ? new(load.Animation, load.Weapon, load.Shield, art.FramesPerGroup, art.ActionFrame, art.FramesPerSecond) : null;
    }

    internal AreaVisualRecord? CreatedBody(AreaObjectRecord row) => row.EffectiveFields.FirstOrDefault(f => f.Slot == 0)?.Number is not { } art ? null
        : AreaCreatedCritterArt.Load(unchecked((uint)art), Area.ArtSources, (_extraArt ??= new(_stack)).MappedName, _bodyArchives).Visual;
}
