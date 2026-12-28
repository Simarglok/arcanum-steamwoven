using Arcanum.Data.Area;
using Arcanum.Data.Audio;
using Arcanum.Data.Objects;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Godot;
using Arcanum.World;

namespace Arcanum.TerrainViewer;

public partial class TerrainViewerApp
{
    // ARC-DEV-347 (E1-a): the module's prototype reader (set with the extra art when the content stack opens; null while it does not read) and the art and flags of each prototype a created
    // scenery or eye-candy object names, read once per module (null: the prototype does not read).
    private protected Func<int, Arcanum.Data.Characters.PrototypeFile>? _createdPrototypeRead;
    private protected IReadOnlyList<int> _createdPrototypeNumbers = [];
    private readonly Dictionary<int, (uint Art, bool Flat, uint Flags, uint Blit, int BlitAlpha, int SoundEffect)?> _createdPrototypes = [];

    /// <summary>ARC-DEV-347: the current art, the flat flag (OF_FLAT, 0x4) and the object flags of the object prototype <paramref name="prototype"/> of the module's content stack, or null when it does not read.</summary>
    private protected (uint Art, bool Flat, uint Flags, uint Blit, int BlitAlpha, int SoundEffect)? CreatedPrototype(int prototype)
    {
        if (_createdPrototypes.TryGetValue(prototype, out var known)) return known;
        if (ExtraArt() is null || _createdPrototypeRead is not { } read) return null;
        var fields = ObjectSoundReader.ReadPrototype(read, prototype).Fields;
        // A wall's or portal's art class (1, 3) is no body AreaScenePlan.Place draws (it refuses it): a save naming such a prototype is said once and the object not drawn.
        (uint, bool, uint, uint, int, int)? facts = fields is null || AreaDataOwner.NamesNoArt(fields.CurrentArt) || fields.CurrentArt >> 28 is 1 or 3 ? null : (fields.CurrentArt, (fields.Flags & 0x4) != 0, fields.Flags, fields.BlitFlags, fields.BlitAlpha, fields.SoundEffect);
        _createdPrototypes[prototype] = facts;
        return facts;
    }

    /// <summary>
    /// ARC-DEV-347 (E1-a): each created scenery and eye-candy object lying on the shown map, drawn at its cell with its pixel offsets from its prototype's current art (flat when the prototype's
    /// flags say so), under the key a placed item gets. A scenery is picked like a junk pile (its row joins the hover index; a click on it is no pickup, <see cref="AreaInventoryTargetOf"/>); an eye-candy
    /// object is drawn and never picked. A prototype that does not read is said once and not drawn.
    /// </summary>
    private void AddCreatedObjectBodies(AreaLoadResult area, Dictionary<AreaObjectKey, AreaDrawCommand> bodies, Dictionary<AreaObjectKey, (string, CellCoord, AreaObjectRecord)> only,
        Func<uint, string, AreaExtraFrame?> frameOf)
    {
        if (_areaSession is not { } session) return;
        var tiles = CueContent().Tiles;
        foreach (var made in session.QueryCreatedObjects(new SessionMapId(CurrentAreaMap)))
        {
            // ARC-DEV-359: a created critter is no static art (it is hosted by the AI host; its drawing is E1-c2's).
            if (made.Kind == SessionCreatedKind.Critter) continue;
            // ARC-MAGIC-5489: a broken piece of a summoned wall is gone in Steamwoven, as the spell's end removes it.
            if (session.QueryCreatedPieceGone(made)) continue;
            // ARC-DEV-352: an animated scenery (a wall of fire's piece) shows its loop's frame.
            if (CreatedPrototype(made.Prototype) is not { } facts || frameOf(CreatedArtNow(made.Entity, facts.Art), "created") is not { } frame)
            {
                if (_groundReported.Add("nocreated:" + made.Entity)) GD.Print($"ARC-DEV-347 created-object entity={made.Entity} prototype={made.Prototype} not drawn: no art");
                continue;
            }
            // A blit bit WithBlend does not draw (subtract, palette modes) is said once per prototype: the map's own bodies refuse such a state, a created body is drawn without it.
            if ((facts.Blit & ~0x153u) != 0 && _groundReported.Add("blit:" + made.Prototype)) GD.Print($"ARC-MAGIC-054 created-object prototype={made.Prototype} blit=0x{facts.Blit:X} has bits that are not drawn");
            var key = PlacedKey(area.Snapshot.RuntimeMap, made.Entity);
            // ARC-MAGIC-054: the prototype's blit flags are the created body's blend (a wall of fire's piece is additive).
            var command = AreaScenePlan.WithBlend(AreaScenePlan.Place(area.Plan.Chart, key, frame.Visual, made.Cell.X, made.Cell.Y, facts.Flat), facts.Blit, facts.BlitAlpha);
            var at = command.Destination;
            // Its creation asked its tile (0x442260, ledger R6434-2): in the water it lies lower, an additive one without see-through rows.
            bodies[key] = _bodies.Lying(command with { Destination = new(checked(at.X + made.OffsetX), checked(at.Y + made.OffsetY), at.Width, at.Height) }, made.Cell, tiles, facts.Flags);
            // ARC-TECHNOLOGY-5471 (0x4F2CB0, 0x57CCF0, 0x43C270, ledger LT7): a laid trap marker is hovered as the trap object it is: its prototype's name and the trap's rings.
            if (made.Kind == SessionCreatedKind.Scenery && session.QueryScriptTrapMarker(made.Map, made.Entity) is not null)
                only[key] = (made.Entity, made.Cell, CreatedObjectRows.TrapMarker(_createdPrototypeRead, made.Prototype, made.Entity, made.Map.RuntimeMap, made.Cell.X, made.Cell.Y) with { Key = key });
            else if (made.Kind == SessionCreatedKind.Scenery)
                // ARC-RES-101 (SUM11): the row carries the prototype's object flags, so a click-through scenery (the flash, the walls of fire, force, fog) is drawn and not picked (AreaHoverIndex.ClickThrough).
                only[key] = (made.Entity, made.Cell, new AreaObjectRecord(key, 0, SceneryType, made.Prototype, "", "", "", "", AreaScope.Core, null, made.Cell.X, made.Cell.Y,
                    Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [],
                    [new AreaFieldValue(AreaHoverIndex.FlagsSlot, AreaPresence.Value, AreaValueOrigin.Prototype, facts.Flags, [], null)], true, true, true));
        }
    }
}
