using Arcanum.Data.Area;
using Arcanum.World;

namespace Arcanum.Presentation.Scenario;

/// <summary>
/// ARC-WORLD-5468: the timing an NPC or a companion of a headless scenario steps with: its own body's (<see cref="AreaBodyMoves.Timing"/>), from the ARTs the viewer would draw its steps with. The body is the map data's:
/// the kit draws nothing, so a body changed since (a polymorph, other armour) and a created critter's keep the map's or the human timing.
/// </summary>
public sealed partial class QuestWorld
{
    private readonly AreaArtArchives _bodyArchives = new();
    private readonly Dictionary<(AreaEntryIdentity Entry, int Palette), AreaBodyMoves> _bodyMoves = [];
    private readonly Dictionary<(AreaEntryIdentity Entry, int Palette, int Weapon), AreaBodyArt?> _armedWalks = [];
    private Dictionary<AreaObjectKey, AreaVisualRecord?>? _bodyVisuals;

    private AreaBodyMoves BodyMovesOf(AreaVisualRecord visual)
    {
        if (_bodyMoves.TryGetValue((visual.Entry, visual.RequestedPalette), out var moves)) return moves;
        return _bodyMoves[(visual.Entry, visual.RequestedPalette)] = AreaBodyMoveArt.Load(visual, Area.ArtSources.GetValueOrDefault(visual.Entry.Source), _bodyArchives);
    }

    /// <summary>The timing of the body of <paramref name="entity"/> as it walks now; null when the shown map has no body for it.</summary>
    public GaitTiming? BodyTiming(string entity)
    {
        if (BodyVisualOf(entity) is not { } visual) return null;
        AreaBodyArt? armed = null;
        if (_ai is { } ai)
        {
            // The viewer's ArmedWalkArt: the walk with the weapon the critter shows now, its own walk when that very ART does not read.
            var weapon = ai.ShownWeapon(entity).Weapon;
            var key = (visual.Entry, visual.RequestedPalette, weapon);
            if (!_armedWalks.TryGetValue(key, out armed))
                _armedWalks[key] = armed = AreaBodyMoveArt.LoadArmed(visual, Area.ArtSources.GetValueOrDefault(visual.Entry.Source), AreaBodyMoveArt.Walk, weapon, 0, _bodyArchives)
                    is { Art: { } art, Animation: AreaBodyMoveArt.Walk } load && load.Weapon == weapon ? art : null;
        }
        return BodyMovesOf(visual).Timing(visual.RawArt, armed);
    }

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

    // The viewer's NpcAttackArt for the clips of the action goals (a skill, a throw, a casting animation), so they are timed by the caster's own ART; an attack keeps the kit's fixed timing, but for a thrown weapon that shows none in the hand, which plays the same animation 14. A created critter's body is its row's art.
    private AreaAiAttackArt? ActionArt(AreaAiNpc npc, AreaAiAttackArtRequest wanted)
    {
        if (wanted.Animation is not (Arcanum.Simulation.Animation.ActionClip.SkillAnimation or Arcanum.Simulation.Equipment.WeaponArtRules.ThrowAnimation) || wanted.Weapon != 0) return null;
        if ((BodyVisualOf(npc.Entity) ?? CreatedBody(npc.Row)) is not { } visual) return null;
        var load = AreaBodyMoveArt.LoadArmed(visual, Area.ArtSources.GetValueOrDefault(visual.Entry.Source), wanted.Animation, wanted.Weapon, wanted.Shield, _bodyArchives);
        if (load.Status == AreaBodyMoveStatus.ArtMissing) return AreaAiAttackArt.NoFile(wanted);
        return load.Art is { } art ? new(load.Animation, load.Weapon, load.Shield, art.FramesPerGroup, art.ActionFrame, art.FramesPerSecond) : null;
    }

    private AreaVisualRecord? CreatedBody(AreaObjectRecord row) => row.EffectiveFields.FirstOrDefault(f => f.Slot == 0)?.Number is not { } art ? null
        : AreaCreatedCritterArt.Load(unchecked((uint)art), Area.ArtSources, (_extraArt ??= new(_stack)).MappedName, _bodyArchives).Visual;
}
