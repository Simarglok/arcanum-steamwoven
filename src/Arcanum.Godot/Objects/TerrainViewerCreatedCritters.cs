using Arcanum.Data.Area;
using Arcanum.Data.Audio;
using Arcanum.Data.Objects;
using Arcanum.Presentation;
using Arcanum.Simulation.Movement;
using Arcanum.Session;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class TerrainViewerApp
{
    // ARC-DEV-359 (E1-c): the critters the session created on the shown map are rows the world reads by identity (the record resolver, the combat host) and NPCs the AI host runs, wherever they stand:
    // a created critter has no window to give its row, so it is built from its prototype (the module's prototype reader, set with the extra art) and handed to both after every change of the
    // session. Derived data: a load or a rebuilt host reads the session's critters again. ARC-DEV-370 (E1-c2): the body is drawn, animated and picked like a map NPC's (below).
    private readonly KeptWith<GameSessionOwner, AreaCreatedCritters> _createdCritters = new();
    private ObjectMark? _createdCrittersHost;
    private long _createdCrittersRevision = -1;
    private int _createdCrittersMap;

    /// <summary>Hands the created critters of <paramref name="map"/> to the resolver, in place of those it had.</summary>
    private void GiveCreatedCritters(GameSessionOwner session, int map) =>
        _inventoryHost?.Resolver.SetCreated(_createdPrototypeRead is { } read ? CreatedCrittersOf(session, read).Maps(new SessionMapId(map)) : []);

    /// <summary>Hands the shown map's created critters to the resolver and the AI host when the session, the host or the map changed since the last call (the session's revision moves with every change, so
    /// an idle frame is one comparison). A critter whose prototype does not read as a critter is said once and left out; it stays in the session.</summary>
    private protected void SyncCreatedCritters(GameSessionOwner session, AreaAiHost host)
    {
        if (_createdPrototypeRead is not { } read || _inventoryHost is not { } inventory) return;
        var critters = CreatedCrittersOf(session, read);
        // ARC-DEV-371: the hero left the map these critters were made on: the original's encounter creatures are destroyed when their sector is no longer loaded, and a map change unloads them all.
        if (_createdCrittersMap != 0 && _createdCrittersMap != CurrentAreaMap && _createdCritters.Of(session) is not null)
            DestroyEncounterCritters(session, new SessionMapId(_createdCrittersMap), "left-map");
        var revision = session.Version.Revision;
        if (revision == _createdCrittersRevision && ReferenceEquals(_createdCrittersHost, ObjectMark.Of(host)) && _createdCrittersMap == CurrentAreaMap) return;
        _createdCrittersRevision = revision; _createdCrittersHost = ObjectMark.Of(host); _createdCrittersMap = CurrentAreaMap;
        var map = new SessionMapId(CurrentAreaMap);
        inventory.Resolver.SetCreated(critters.Maps(map));
        var added = host.SyncCreated(critters.Npcs(map));
        // ARC-SCRIPT-4626: a script or heartbeat dialog finds a created speaker by entity, so it is listed as soon as it is hosted.
        AdmitCreatedSpeakers();
        foreach (var (entity, failure) in critters.TakeNewRefusals()) GD.Print($"ARC-DEV-359 created-critter entity={entity} not hosted: {failure}");
        if (added > 0) GD.Print($"ARC-DEV-359 created-critters map={CurrentAreaMap} hosted={added} npcs={host.Scene.Npcs.Count}");
    }

    // ARC-DEV-371: the record a new critter of a script's prototype number would have (null: no critter prototype), per module (the cache goes with the prototype reader).
    private Dictionary<int, AreaObjectRecord?> _scriptCritterPrototypes = [];
    private Func<int, Arcanum.Data.Characters.PrototypeFile>? _scriptCritterPrototypesRead;

    /// <summary>ARC-DEV-371 (PG1, PG8): the script's prototype number (the file is the number + 20) names a critter prototype the session can create.</summary>
    private protected bool ScriptCritterPrototype(int number) => ScriptCritterRow(number) is not null;

    /// <summary>ARC-SCRIPT-3658: the record a new critter of the script's prototype number would have, whose attachments a script reads before the critter is made; null when the number names no critter prototype.</summary>
    private AreaObjectRecord? ScriptCritterRow(int number)
    {
        if (_createdPrototypeRead is not { } read || number < 0 || number > SessionCreatedObject.MaxPrototype - AreaPrototypeItems.PrototypeOffset) return null;
        if (!ReferenceEquals(_scriptCritterPrototypesRead, read)) { _scriptCritterPrototypes = []; _scriptCritterPrototypesRead = read; }
        if (_scriptCritterPrototypes.TryGetValue(number, out var known)) return known;
        return _scriptCritterPrototypes[number] = CreatedObjectRows.Critter(read, number + AreaPrototypeItems.PrototypeOffset, SessionCreatedObject.CritterPrefix + "1", CurrentAreaMap, 0, 0).Row;
    }

    /// <summary>ARC-DEV-371: the base record of a critter the session created on the shown map (null for any other entity).</summary>
    private protected AreaObjectRecord? CreatedCrittersRow(string entity) =>
        _areaSession is { } session && _createdPrototypeRead is { } read && SessionCreatedObject.KindOf(entity) == SessionCreatedKind.Critter
            ? CreatedCrittersOf(session, read).Row(new SessionMapId(CurrentAreaMap), entity) : null;

    // ARC-DEV-386 (E1-c4, OM16, RK14): the critters a script created whose inventory is not generated yet. The original's create finish runs the restock body at once (a living NPC with an inventory source and
    // no PC leader gets its goods); the viewer queues the entity from the script's callback and generates from the frame (the restock host needs the barter data, which loads in the background, and the
    // call is the session's, never made from inside a run's callback). A critter the session no longer holds, or one of a map left, is dropped; a save takes it before it captures, or is refused (ARC-SCRIPT-3613).
    private protected readonly SortedSet<string> _createdInventoryPending = new(StringComparer.Ordinal);

    private ObjectMark? _createdInventorySession;
    private protected readonly Dictionary<string, SessionRegenerateResult> _createdInventoryDone = new(StringComparer.Ordinal);

    /// <summary>The queued critters whose restock runs before they join the party (a summoned creature, ARC-MAGIC-053): the PC leader its mind-control line gives it is not read by the gate.</summary>
    private readonly HashSet<string> _createdInventoryBeforeLeader = new(StringComparer.Ordinal);

    private protected void QueueCreatedInventory(string entity, bool beforeLeader = false)
    {
        _createdInventoryPending.Add(entity);
        if (beforeLeader) _createdInventoryBeforeLeader.Add(entity);
    }

    /// <summary>Generates the inventory of each queued created critter once the restock host is ready (the barter data loaded or failed); one regeneration per critter, logged.</summary>
    private void TakeCreatedInventories(GameSessionOwner session)
    {
        // A replaced session (a load) has none of the queued critters: the queue and the results belong to one session.
        if (!ReferenceEquals(_createdInventorySession, ObjectMark.Of(session))) { _createdInventorySession = ObjectMark.Of(session); _createdInventoryPending.Clear(); _createdInventoryBeforeLeader.Clear(); _createdInventoryDone.Clear(); }
        // ARC-WORLD-1157 (E2-a): a monster generator's copies are creations too (the copy's finish runs the restock body, RK16): their inventories are generated like a script-made critter's.
        foreach (var generated in session.TakeGeneratedCritters())
        {
            _createdInventoryPending.Add(generated);
            if (session.QueryCreatedObject(generated) is { } made) GD.Print($"ARC-WORLD-1157 generator-made entity={generated} map={made.Map.RuntimeMap} cell={made.Cell.X},{made.Cell.Y} slot={session.QueryGeneratorCopy(generated)?.ToString() ?? "-"}");
        }
        if (_createdInventoryPending.Count == 0 || RestockHostNow() is not { } restock || _inventoryHost is not { } inventory || _createdPrototypeRead is not { } read) return;
        // The resolver answers the restock host for a critter created since the last sync.
        var map = new SessionMapId(CurrentAreaMap);
        inventory.Resolver.SetCreated(CreatedCrittersOf(session, read).Maps(map));
        foreach (var entity in _createdInventoryPending.ToArray())
        {
            // A critter the session no longer holds is dropped; one of another map than the shown one waits until its map is shown (the regeneration runs on the actor's map).
            if (session.QueryCreatedObject(entity) is not { } held) { _createdInventoryPending.Remove(entity); _createdInventoryBeforeLeader.Remove(entity); continue; }
            if (held.Map != map) continue;
            _createdInventoryPending.Remove(entity);
            var beforeLeader = _createdInventoryBeforeLeader.Remove(entity);
            // RK3 (0x463C60): the body does nothing for an NPC without an inventory source, a dead one or one with a PC leader (the source is read first, 0x4641A0); only then it clears and generates.
            if (!restock.GeneratesAtCreation(map, entity, beforeLeader))
            {
                GD.Print($"ARC-DEV-386 created-critter-inventory entity={entity} nothing (no inventory source, dead, led by the PC or not a holder here: source={restock.Facts(map, entity)?.InventorySource.ToString() ?? "-"})");
                continue;
            }
            var result = session.RegenerateInventory(session.Version, entity, AreaEvents);
            var done = result.Regeneration;
            _createdInventoryDone[entity] = result;
            GD.Print($"ARC-DEV-386 created-critter-inventory entity={entity} disposition={result.Disposition} failure={result.Failure} outcome={done?.Outcome} coins={done?.Coins} items={done?.Created.Count ?? 0} " +
                $"refused={done?.Refused ?? 0} skipped={done?.Skipped ?? 0} wield-steps={done?.Wield?.Steps.Count ?? 0}");
            // ARC-MAGIC-1745: the lines the item scripts of the created critter's best-items wield printed.
            PostScriptLines(done?.Wield?.Messages ?? []);
            // ARC-MAGIC-1830: and the eye candy those scripts made.
            QueueScriptEyeCandies(done?.Wield?.EyeCandies ?? []);
        }
    }

    /// <summary>ARC-DEV-371 (PG1): applies the destroys the AI host's ticks queued for encounter creatures (a tick holds the session, so this runs from the frame, not from a sync that a script's callback may reach).</summary>
    private void DrainEncounterDestroys(GameSessionOwner session, AreaAiHost host)
    {
        foreach (var gone in host.TakeDestroyedCreated())
        {
            // ARC-SCRIPT-2903: the remove-item scripts (28) of the items the critter drops run through the item script host, and the lines they print are shown.
            var destroyed = session.DestroyCreatedObject(session.Version, gone, scripts: _inventoryHost?.ItemScripts(session));
            PostScriptLines(destroyed.Messages);
            GD.Print($"ARC-DEV-371 encounter-creature-destroyed entity={gone} disposition={destroyed.Disposition} failure={destroyed.Failure}");
        }
    }

    /// <summary>The critters of <paramref name="map"/> that carry the encounter flag are destroyed in the session.</summary>
    private void DestroyEncounterCritters(GameSessionOwner session, SessionMapId map, string why)
    {
        foreach (var made in session.QueryCreatedObjects(map).Where(o => o.Kind == SessionCreatedKind.Critter && (session.QueryObjectFlags(o.Entity).CritterSet & SessionCreatedObject.EncounterCritterFlag) != 0).ToArray())
        {
            var destroyed = session.DestroyCreatedObject(session.Version, made.Entity, scripts: _inventoryHost?.ItemScripts(session));
            PostScriptLines(destroyed.Messages);
            GD.Print($"ARC-DEV-371 encounter-creature-destroyed entity={made.Entity} why={why} disposition={destroyed.Disposition} failure={destroyed.Failure}");
        }
    }

    private AreaCreatedCritters CreatedCrittersOf(GameSessionOwner session, Func<int, Arcanum.Data.Characters.PrototypeFile> read)
    {
        if (_createdCritters.Of(session) is { } known) return known;
        _createdCrittersRevision = -1;
        // ARC-WORLD-1526: a monster generator's copy is built from the generator's own row, which the resolver finds by identity (the generator stands on the map the copy was made on).
        return _createdCritters.Set(session, new(session, read, (entity, map) => _inventoryHost?.Resolver.Resolve(entity, map) is { Status: RecordStatus.Found, Record: { } record } ? record.Row : null));
    }

    // ARC-DEV-370 (E1-c2): the body art of each critter art id the session's created critters name (read once per set of art archives, kept across window moves: a refusal is kept and said once). The T0
    // bodies drawn for the created critters of the shown map are among the ground bodies (the AI movers move them as they move a map NPC's, AiMoverCommands).
    private protected Dictionary<uint, AreaCreatedCritterArtLoad> _createdCritterArt = [];
    private IReadOnlyDictionary<AreaInputKey, string> _createdCritterArtSources = new Dictionary<AreaInputKey, string>();

    /// <summary>The T0 body of a hosted NPC of the shown map: a map NPC's from the T0 plan, a created critter's from the ground bodies (no map NPC's key is among them).</summary>
    private protected AreaDrawCommand? NpcT0Body(AreaObjectKey key) =>
        _traitBodies.TryGetValue(key, out var monster) ? monster
        // ARC-RENDER-4167: then the body redressed for what the NPC wears now.
        : _wornBodies.TryGetValue(key, out var redressed) ? redressed : PlanBody(key);

    /// <summary>The visual of a body of the shown map: a map NPC's own (its T0 plan) or a created critter's.</summary>
    private protected bool TryBodyVisual(AreaVisualKey key, out AreaVisualRecord visual)
    {
        if (_areaOverlay is { } overlay && overlay.Visuals.TryGetValue(key, out var own)) { visual = own; return true; }
        return _extraVisuals.TryGetValue(key, out visual!) && visual.Policy == AreaCreatedCritterArt.Policy;
    }

    /// <summary>
    /// ARC-DEV-370 (E1-c2): each critter the session created on the shown map, drawn at its creation cell from its prototype's art (its stand pose, facing and palette), under the key of its row, and made
    /// pickable (its row joins the hover index as a map NPC's does, so the name, the cursor and the attack read it). The AI host moves it from there (the movers shift this command by the projected offset
    /// of the cell it stands on, <see cref="AnimateAiMovers"/> gives it the frame of its step, facing and attack), and the fallen pose draws over it once it is down (<see cref="SyncAreaCombatBodies"/>).
    /// A critter whose art does not read is said once and not drawn (it stays in the session and acts).
    /// </summary>
    private void AddCreatedCritterBodies(AreaLoadResult area, AreaFrameOverlay frames, Dictionary<AreaObjectKey, AreaDrawCommand> bodies,
        Dictionary<AreaObjectKey, (string, CellCoord, AreaObjectRecord)> only)
    {
        // The extra art opens the module's prototype reader, so it is asked first.
        if (_areaSession is not { } session || ExtraArt() is not { } extra || _createdPrototypeRead is not { } read) return;
        // The loads hold while the art archives are the same (a window move keeps them).
        if (_createdCritterArtSources.Count != area.ArtSources.Count || area.ArtSources.Any(pair => !_createdCritterArtSources.TryGetValue(pair.Key, out var held) || held != pair.Value)) { _createdCritterArt = []; _createdCritterArtSources = area.ArtSources; }
        var map = new SessionMapId(CurrentAreaMap);
        foreach (var npc in CreatedCrittersOf(session, read).Npcs(map))
        {
            // ARC-MAGIC-053 (SUM5): a summoned creature is made with OF_DONTDRAW set and shows when the summoning animation's callback clears it (the ground bodies are computed again with every session revision).
            if (CreatedHidden(session, npc.Entity)) continue;
            if (CreatedCritterBody(area, frames, extra, npc) is not { } made) continue;
            var key = npc.Row.Key;
            bodies[key] = made.Command;
            only[key] = (npc.Entity, new CellCoord(checked((int)npc.Row.WorldX!.Value), checked((int)npc.Row.WorldY!.Value)), npc.Row);
        }
    }

    /// <summary>
    /// The stand body of a created critter at its row's cell: its visual (kept among the extra visuals), the pose's frame (added to <paramref name="frames"/>) and the command that draws it, under the key of its row
    /// (placed upright as a map NPC's T0 body is: the visual's unmirrored hotspot, flipped by its Mirrored flag). Null when the art does not read (said once; the critter stays in the session and acts).
    /// ARC-MAGIC-050: the body of a created critter that joined the party is this command too (<see cref="CreatedCompanionTemplates"/>).
    /// </summary>
    private (AreaDrawCommand Command, AreaVisualRecord Visual, AreaBodyPose Pose)? CreatedCritterBody(AreaLoadResult area, AreaFrameOverlay frames, AreaExtraArt extra, AreaAiNpc npc)
    {
        if (npc.Row.WorldX is null || npc.Row.WorldY is null || Number(npc.Row, CurrentArtSlot) is not { } aid) return null;
        if (!_createdCritterArt.TryGetValue(aid, out var load))
        {
            _createdCritterArt[aid] = load = ReadCritterArt(aid, area, extra);
            GD.Print($"ARC-DEV-370 created-critter-art art=0x{aid:X8} status={load.Status} detail={load.Detail}");
        }
        if (load.Visual is not { } visual || load.Pose is not { } pose) return null;
        frames.Add(pose.Key, pose.Frame);
        _extraVisuals[visual.Key] = visual;
        // ARC-RENDER-5610, ARC-RENDER-5700: the row's blit flags are the body's blend (the summoned fire, water and air elementals are additive), its scale and shrunk flag the body's size, as a map NPC's are in the scene plan.
        return (AreaScenePlan.PlaceRow(area.Plan.Chart, npc.Row, visual) with { Frame = pose.Key }, visual, pose);
    }

    // ARC-MAGIC-050 (TI12): a critter the session created that is in the party (following or waiting, not free) is a companion of the shown map like any other: it walks by the group's follow drive, shares the
    // follower portraits and the loyalty and carry rules, and goes with the PC across a change of map (the session moves the whole object, GameSessionOwner.RehomeCreatedCritters). Its body template is the
    // created critter's own stand body (CreatedCritterBody) with the follow facts of its AI row (AreaCompanionData), standing on the map it is on. The group is rebuilt (BindAreaCompanions) when the set of
    // such critters changes; the signature below is the set the last rebuild looked at, taken only once the art, the prototypes and the companion data were there to look with.
    private (ObjectMark Session, int Map, string Entities)? _createdCompanionLooked;

    /// <summary>The created critters of the shown map that are in the party: their entities in creation order.</summary>
    // A dead one is no body of the group (the fallen pose draws it, as for a map companion); its death changes the set, so the group is rebuilt without it.
    private string CreatedPartyEntities(GameSessionOwner session) => string.Join(",", session.QueryCreatedObjects(new SessionMapId(CurrentAreaMap))
        .Where(made => made.Kind == SessionCreatedKind.Critter && session.QueryCompanion(made.Entity).Standing != Arcanum.Session.CompanionStanding.Free
            && !CreatedHidden(session, made.Entity) && _combatHost?.Target(session, made.Entity) is not { Dead: true }).Select(made => made.Entity));

    private static bool CreatedHidden(GameSessionOwner session, string entity) => AreaCompanionTemplate.CreatedHidden(session, entity);

    /// <summary>Rebuilds the companions when the created critters in the party are not the ones the group was last built for (a joined pet, one that left, a load). The group's own walk state is recorded first.</summary>
    private protected void SyncCreatedCompanions(GameSessionOwner session)
    {
        if (_readyMapName is null || _readyArea is null || _areaCompanions is null || _companionData?.Data is null || _createdPrototypeRead is null || ExtraArt() is null) return;
        var wanted = (ObjectMark.Of(session), CurrentAreaMap, CreatedPartyEntities(session));
        var looked0 = _createdCompanionLooked;
        if (_createdCompanionLooked is { } looked && ReferenceEquals(looked.Session, ObjectMark.Of(session)) && looked.Map == wanted.CurrentAreaMap && looked.Entities == wanted.Item3) return;
        // Not yet part of the group: nothing to record for it, and nothing to rebuild when none is wanted and none was built.
        _createdCompanionLooked = wanted;
        if (wanted.Item3.Length == 0 && looked0 is null) return;
        RecordAreaCompanions("created companions changed");
        BindAreaCompanions();
    }

    /// <summary>The companion templates of the created critters of the shown map that are in the party, each with the frames its body draws (see <see cref="SyncCreatedCompanions"/>). Empty until the art, the prototypes
    /// and the companion data are ready.</summary>
    private IReadOnlyList<(AreaCompanionTemplate Template, IReadOnlyDictionary<AreaFrameKey, DecodedAreaFrame> Frames)> CreatedCompanionTemplates(GameSessionOwner session, AreaGridSession grid)
    {
        if (_readyArea is not { } area || ExtraArt() is not { } extra || _createdPrototypeRead is not { } read || _companionData?.Data is null) return [];
        var map = new SessionMapId(CurrentAreaMap);
        var critters = CreatedCrittersOf(session, read);
        var frames = new Dictionary<AreaObjectKey, AreaBodyPose>();
        var templates = AreaCompanionTemplate.ForCreatedParty(session, critters.Npcs(map), npc =>
            {
                if (CreatedCritterBody(area, (AreaFrameOverlay)AreaFrames(), extra, npc) is not { } body) return null;
                frames[npc.Row.Key] = body.Pose;
                return (body.Command, body.Visual);
            }, MapCompanionFacts, map, grid.Chart, SpeakerDead, entity => GD.Print($"ARC-MAGIC-050 created-companion entity={entity} no follow facts (the AI row or fields do not read)"))
            .Select(template => (template, (IReadOnlyDictionary<AreaFrameKey, DecodedAreaFrame>)new Dictionary<AreaFrameKey, DecodedAreaFrame> { [frames[template.Speaker.Row.Key].Key] = frames[template.Speaker.Row.Key].Frame }))
            .ToList();
        _createdCompanionLooked = (ObjectMark.Of(session), CurrentAreaMap, CreatedPartyEntities(session));
        return templates;
    }

    /// <summary>The NPCs of the shown map and the critters the session created on it, as the AI host will run them once it is built (<see cref="BuildAiScene"/>).</summary>
    private IReadOnlyList<AreaAiNpc> MapNpcs()
    {
        if (_areaSession is not { } session || _inventoryHost?.Maps.FirstOrDefault(m => m.RuntimeMap == CurrentAreaMap) is not { } map) return [];
        var companions = (_areaCompanions?.Companions.Select(c => c.Key) ?? []).Concat(_areaCompanions?.Absent ?? new HashSet<AreaObjectKey>()).ToHashSet();
        return [.. WorldAssembly.AiRoster(session, map, companions), .. _createdPrototypeRead is { } read ? CreatedCrittersOf(session, read).Npcs(new SessionMapId(CurrentAreaMap)) : []];
    }

    /// <summary>The one-row maps of the critters the session created on the shown map (the holders and rows the combat host and the fallen poses read); none without a session or the module's prototypes.</summary>
    private IReadOnlyList<AreaInventoryMap> CreatedCritterMaps() =>
        _areaSession is { } session && _createdPrototypeRead is { } read ? CreatedCrittersOf(session, read).Maps(new SessionMapId(CurrentAreaMap)) : [];
}
