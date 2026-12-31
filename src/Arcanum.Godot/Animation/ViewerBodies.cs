using Arcanum.Data.Area;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>What the standing and walking bodies ask the client: the hosts of the shown map, its bodies and frames, and the fallen bodies, which stand above them. An answer is asked anew each time and never kept.</summary>
internal interface IBodiesPort
{
    /// <summary>The AI host of the shown map; null while none runs.</summary>
    AreaAiHost? AiHost { get; }
    /// <summary>The bodies of the companions; null without a group.</summary>
    AreaCompanionGroup? AreaCompanions { get; }
    /// <summary>The companions' templates, those the group no longer holds among them.</summary>
    IReadOnlyList<AreaCompanionTemplate> CompanionTemplates { get; }
    /// <summary>The combat host, which knows the fields of critters and of the items they hold.</summary>
    AreaCombatHost? CombatHost { get; }
    /// <summary>The inventory host, which knows the maps' holders.</summary>
    AreaInventoryHost? InventoryHost { get; }
    /// <summary>The clock the companions walk by.</summary>
    long WorldMilliseconds();

    /// <summary>What the map is drawn on.</summary>
    TerrainCanvas? Canvas { get; }
    /// <summary>The frames of the shown map and the bodies and visuals it was loaded with; null until they are built.</summary>
    TerrainViewerApp.AreaDrawnBodies? AreaOverlay { get; }
    /// <summary>The decoded frames of the shown map; the frames read later are added to them.</summary>
    IReadOnlyDictionary<AreaFrameKey, DecodedAreaFrame> AreaFrames();
    /// <summary>The art that is read after the map.</summary>
    AreaExtraArt? ExtraArt();
    /// <summary>The visuals of that art, shared by all who draw it; the changed looks add their own.</summary>
    Dictionary<AreaVisualKey, AreaVisualRecord> ExtraVisuals { get; }
    /// <summary>The bodies of dropped items and created critters.</summary>
    Dictionary<AreaObjectKey, AreaDrawCommand> GroundBodies { get; }
    /// <summary>The body an NPC stands with at its first cell, its changed look included.</summary>
    AreaDrawCommand? NpcT0Body(AreaObjectKey key);
    /// <summary>The visual of a body, the map's own or one read later.</summary>
    bool TryBodyVisual(AreaVisualKey key, out AreaVisualRecord visual);
    /// <summary>The row of an NPC or a created critter of the shown map, with the map that holds it.</summary>
    (AreaInventoryMap Map, AreaObjectRecord Row)? NpcRowOf(AreaLoadResult area, string entity);
    /// <summary>The current art number in an object's row; null when the row has none.</summary>
    uint? CurrentArt(AreaObjectRecord row);
    /// <summary>Whether a smoke stage draws the weapon letter of the map art, as the viewer once did.</summary>
    bool WeaponArtOldDrawing { get; }

    /// <summary>Whether the critter's stand is played frame by frame now.</summary>
    bool PlaysStand(AreaAiHost host, string entity);
    /// <summary>The body with the later stand frame its fidget shows; null when it shows none.</summary>
    AreaDrawCommand? FidgetBody(AreaAiHost host, string entity, AreaObjectRecord row, AreaDrawCommand command, AreaVisualRecord visual, int octant);
    /// <summary>A body was drawn with this frame of its step: the footstep sounds at some of them.</summary>
    void NoteGaitFrame(AreaObjectKey key, AreaObjectRecord row, ActorDiagnosticAction action, int frame, CellCoord cell);
    /// <summary>The world cell the walker of a grid stands on.</summary>
    CellCoord WorldCellCoord(AreaGridSession grid);

    /// <summary>The bodies that lie on the shown map.</summary>
    Dictionary<AreaObjectKey, AreaDrawCommand> FallenBodies { get; }
    /// <summary>The companions of another map that lie on this one, each with its cell.</summary>
    IEnumerable<(AreaCompanionTemplate Template, CellCoord World)> FallenVisitorsHere(GameSessionOwner session, AreaInventoryMap shown);
    /// <summary>A body's look changed: if it lies, it is drawn with the new art.</summary>
    void RedrawFallen(AreaLoadResult area, int runtimeMap, string entity);
    /// <summary>The bodies of these objects changed: those of them that lie are drawn with the new art at the next sync.</summary>
    void RedrawFallen(IReadOnlySet<AreaObjectKey> bodies);
    /// <summary>The NPCs of the shown map and the critters made on it, as the AI host will run them, while it does not run there yet.</summary>
    IReadOnlyList<AreaAiNpc> MapNpcs();
    /// <summary>The next sync draws the fallen bodies again.</summary>
    void RecheckFallenBodies();
}

// Standing and walking bodies; their changed looks are in ViewerBodiesTrait.cs (monsters), ViewerBodiesWorn.cs and ViewerBodiesWornCompanion.cs (body armour) and ViewerBodiesStyles.cs (hidden, shrunk, see-through). Nothing else in the
// game writes the state of this class (smoke stages do). It reads what runs now from the scene and asks the client through its port; the client's old names for it stand in TerrainViewerBodiesPort.cs. It stands below the fallen bodies,
// which it tells that a look changed.
// Critters that walk off their T0 cell (the companions following the PC, the NPCs the AI walks) are drawn with their own walk or run cycle and facing, as the original draws every walker (step animation 0x42EDC0), not as
// their T0 frame slid across the map. The move ARTs are read on demand from the body's archive, once per standing art (AreaBodyMoveArt), and their frames join the shown map's frame overlay as the fallen poses do; the move
// ARTs and the NPCs' gait clocks are dropped with that overlay (a map change or a reload), a companion's clock lives with its group. A body whose move ARTs cannot be read keeps its T0 frame and says why once (ARC-WORLD-111).
// An NPC the AI host moved plays its attack ART while its attack animation runs (the AI host's play: the animation and weapon of WeaponArtRules, ledger WA1/WA4) and in combat mode stands with its weapon (WA1); those
// armed ARTs are read the same way (AreaBodyMoveArt.LoadArmed), once per body, animation, weapon and shield (ARC-RENDER-038).
internal sealed partial class ViewerBodies(ViewerScene scene, IBodiesPort client)
{
    private readonly ViewerScene _scene = scene;
    private readonly IBodiesPort _client = client;

    internal readonly Dictionary<(AreaEntryIdentity Entry, int Palette), AreaBodyMoves> _bodyMoves = [];
    private readonly Dictionary<AreaObjectKey, AreaBodyCycle> _bodyCycles = [];
    // Whether the last AI mover drawing showed a body stepping (its stand pose is drawn once more after the step), and the movers' version it drew (a turn in place is drawn too).
    private bool _aiMoversStepping;
    private long _aiMoversDrawn = -1;
    /// <summary>Smoke observation: the moved bodies drawn with a walk or run frame, and the distinct frames drawn so.</summary>
    internal int _bodyWalkDraws;
    private readonly HashSet<AreaFrameKey> _bodyWalkFrames = [];
    // ARC-RENDER-038: the armed ARTs read so far, and (smoke observation) the NPC attack frames and armed stands drawn.
    internal readonly Dictionary<(AreaEntryIdentity Entry, int Palette, int Animation, int Weapon, int Shield), AreaBodyArmedLoad> _armedArts = [];
    // ARC-RENDER-3414: the art archives the move ARTs are read from, kept open across map windows.
    private readonly AreaArtArchives _bodyArchives = new();
    private int _npcAttackDraws;
    internal int _npcArmedStandDraws, _npcArmedWalkDraws;
    internal readonly HashSet<AreaFrameKey> _npcAttackFrames = [];
    // ARC-COMBAT-2769: the attack frames drawn per entity (smoke observation).
    internal readonly Dictionary<string, HashSet<AreaFrameKey>> _npcAttackFramesOf = [];
    // ARC-RENDER-2539: the stealth walk's frames drawn per body (smoke observation; a body without the stealth ART draws its walk's frames for the action).
    internal readonly Dictionary<AreaObjectKey, HashSet<AreaFrameKey>> _sneakFramesOf = [];
    // Off in play: a smoke sets it for the span it observes, so neither the frames nor the footsteps below grow with the game.
    internal bool _observeStealthDraws;
    // ARC-RENDER-038: what the last AI mover drawing showed armed (a weapon shown or put away is drawn once).
    private long _aiArmedDrawn;

    /// <summary>The companions' bodies where they stand, each with the frame of its gait and facing.</summary>
    internal IReadOnlyList<AreaDrawCommand> AnimateCompanions(AreaCompanionGroup group, IReadOnlyList<AreaDrawCommand> commands)
    {
        var now = _client.WorldMilliseconds();
        // ARC-RENDER-1544: a companion shows the weapon part and shield of 0x465020 (AreaAiHost.ShownWeapon) over the weapon letter of its map art, stand and walk, as an AI-moved NPC does.
        var host = !_client.WeaponArtOldDrawing && _client.AiHost is { } ai && ReferenceEquals(ai.Session, _scene.Session) ? ai : null;
        var drawn = new List<AreaDrawCommand>(commands.Count);
        // ARC-RENDER-4174: the companions whose body armour is not the one their map data wears are drawn with the art they wear now.
        RefreshWornCompanions(group);
        foreach (var listed in commands)
        {
            if (group.Companions.FirstOrDefault(c => c.Key == listed.Identity) is not { } companion
                || !companion.Template.Visuals.TryGetValue(listed.Visual, out var templated)) { drawn.Add(listed); continue; }
            var (command, visual) = DressedCompanion(companion.Entity, companion.Speaker.Row, listed, templated) ?? (listed, templated);
            var state = DiagnosticGridActor.RenderState(companion.Grid.State);
            var companionGrid = companion.Grid;
            // A companion is drawn in its own facing whether or not it has moved since the group was built (its art's rotation travels with it, 0x4D39A0); facing as its map data and unmoved it keeps its T0 frame (ARC-RENDER-5871).
            // ARC-COMBAT-2769: a companion's attack animation plays like an NPC's (the AI host's play for the entity), not only its armed stand.
            // The host's attack plays run on its own clock (the frame step's world milliseconds), as the movers' do (AiMoverCommands).
            if (host is not null && state.Action == ActorDiagnosticAction.Idle
                && _client.FidgetBody(host, companion.Entity, companion.Speaker.Row, command, visual, state.Facing) is { } fidgeting)
            {
                companion.Cycle.Observe(state.Action, now); drawn.Add(fidgeting); continue;
            }
            if (host is not null && state.Action == ActorDiagnosticAction.Idle
                && ArmedBody(host, companion.Entity, companion.Speaker.Row, command, visual, state.Facing, host.NowMs) is { } armed)
            {
                companion.Cycle.Observe(state.Action, now); drawn.Add(armed); continue;
            }
            drawn.Add(AnimateBody(command, companion.Speaker.Row, visual, state.Action, state.Facing, now, companion.Cycle, companion.Grid.Timing?.FrameMs(companion.Grid.State.Segment?.Assessment) ?? GaitTiming.HumanFixed.FrameMs(MovementGait.Walk),
                gait: (k, r, a, f) => _client.NoteGaitFrame(k, r, a, f, _client.WorldCellCoord(companionGrid)),
                shown: host is null ? null : moves => ShownMoves(host, companion.Entity, visual, moves, state.Action)));
        }
        return drawn.AsReadOnly();
    }

    // ARC-RENDER-1544: the NPCs the host re-wielded (the Rewield notice), of the host they were noticed on. An NPC the AI never moved is drawn from its T0 body, so its stand shows the weapon part of 0x465020 only when it
    // was re-wielded (it may have put its weapon away) or is in combat mode (it shows the weapon it wields); the others keep the weapon letter of their map art and no ART is read for them.
    private readonly HashSet<string> _rewieldedNpcs = [];
    private ObjectMark? _rewieldedHost;

    /// <summary>An NPC was re-wielded: from now on its stand shows the weapon part it has now, not the one of its map art.</summary>
    internal void NoteRewielded(AreaAiHost host, string npc) => RewieldedNpcs(host).Add(npc);

    /// <summary>Whether the NPC was re-wielded while this host ran.</summary>
    internal bool WasRewielded(AreaAiHost host, string npc) => RewieldedNpcs(host).Contains(npc);

    private HashSet<string> RewieldedNpcs(AreaAiHost host)
    {
        if (!ReferenceEquals(_rewieldedHost, ObjectMark.Of(host))) { _rewieldedNpcs.Clear(); _rewieldedHost = ObjectMark.Of(host); _unmovedArmed = null; }
        return _rewieldedNpcs;
    }

    // The unmoved armed NPCs, kept while the host, the session revision (combat mode, concealment and worn items change only with it), the movers, the arts shown and the re-wielded set stay the same: asked at every frame and hover.
    private (ObjectMark Host, long Revision, long Movers, long Arts, int Rewielded, AreaAiNpc[] Npcs)? _unmovedArmed;

    /// <summary>ARC-RENDER-1544: the NPCs of the host with no mover (never moved by the AI) that show a weapon part of their own: re-wielded ones, ones in combat mode and ones that crouch.</summary>
    private IReadOnlyList<AreaAiNpc> UnmovedArmedNpcs(AreaAiHost host)
    {
        var rewielded = RewieldedNpcs(host);
        var revision = host.Session.Version.Revision;
        if (_unmovedArmed is { } known && ReferenceEquals(known.Host, ObjectMark.Of(host)) && known.Revision == revision && known.Movers == host.Movers.Version && known.Arts == host.ArtRevision && known.Rewielded == rewielded.Count) return known.Npcs;
        var found = host.Scene.Npcs.Where(npc => host.Movers.Of(npc.Entity) is null
            && (rewielded.Contains(npc.Entity) || host.Session.QueryCombatMode(SessionCombatant.Critter(npc.Entity)) || Crouches(host, npc.Entity))).ToArray();
        _unmovedArmed = (ObjectMark.Of(host), revision, host.Movers.Version, host.ArtRevision, rewielded.Count, found);
        return found;
    }

    /// <summary>ARC-RENDER-1544: the bodies of the NPCs the AI never moved that were re-wielded, are in combat mode or crouch, drawn standing at their T0 cell and facing with the weapon part and shield they show now
    /// (<see cref="AreaAiHost.ShownWeapon"/>, 0x465020), in place of the weapon letter of their map art. A fallen, transformed or hidden body, or an ART that does not read, keeps the plan's own drawing.</summary>
    internal IReadOnlyList<AreaDrawCommand> UnmovedArmedBodies(AreaAiHost host, long now)
    {
        if (_client.WeaponArtOldDrawing || _scene.Area is null) return [];
        var drawn = new List<AreaDrawCommand>();
        // ARC-COMBAT-3979: and the ones whose fidget shows a later stand frame.
        var armed = UnmovedArmedNpcs(host);
        var fidgeting = host.Scene.Npcs.Where(npc => _client.PlaysStand(host, npc.Entity) && host.Movers.Of(npc.Entity) is null);
        // An NPC that acts on itself (heals itself) does not turn, so it has no mover either.
        var acting = host.ActingNpcs(now).ToHashSet(StringComparer.Ordinal);
        var unmoved = acting.Count == 0 ? [] : host.Scene.Npcs.Where(npc => acting.Contains(npc.Entity) && host.Movers.Of(npc.Entity) is null);
        foreach (var npc in armed.Concat(fidgeting).Concat(unmoved).DistinctBy(npc => npc.Entity))
        {
            if (_client.FallenBodies.ContainsKey(npc.Row.Key) || _traitBodies.ContainsKey(npc.Row.Key)
                || _client.NpcT0Body(npc.Row.Key) is not { } command || !_client.TryBodyVisual(command.Visual, out var visual)) continue;
            if ((_client.FidgetBody(host, npc.Entity, npc.Row, command, visual, visual.NominalFacing) ?? (armed.Contains(npc) || acting.Contains(npc.Entity) ? ArmedBody(host, npc.Entity, npc.Row, command, visual, visual.NominalFacing, now, attacks: false) : null)) is { } posed) drawn.Add(posed);
        }
        return drawn;
    }

    /// <summary>The AI's moved NPCs' bodies (not the fallen ones) with the frame of their step and facing.</summary>
    internal IReadOnlyList<AreaDrawCommand> AnimateAiMovers(AreaAiHost host, IReadOnlyList<AreaDrawCommand> commands, long now)
    {
        if (_client.AreaOverlay is null) return commands;
        var drawn = new List<AreaDrawCommand>(commands.Count);
        foreach (var command in commands)
        {
            // ARC-DEV-370: a created critter's visual is not in the map's own (TryBodyVisual).
            if (command.Identity is not { } key || _client.FallenBodies.ContainsKey(key) || host.Scene.Npcs.FirstOrDefault(n => n.Row.Key == key) is not { } npc
                || host.Movers.Of(npc.Entity) is not { } mover || !_client.TryBodyVisual(command.Visual, out var visual)) { drawn.Add(command); continue; }
            var action = mover.Stepping(now) ? mover.Jumping ? ActorDiagnosticAction.Vault : mover.Running ? ActorDiagnosticAction.Run : mover.Sneaking ? ActorDiagnosticAction.Sneak : ActorDiagnosticAction.Walk : ActorDiagnosticAction.Idle;
            if (!_bodyCycles.TryGetValue(key, out var cycle)) _bodyCycles[key] = cycle = new AreaBodyCycle();
            var octant = DiagnosticGridActor.Octant(mover.Facing);
            if (action == ActorDiagnosticAction.Idle && _client.FidgetBody(host, npc.Entity, npc.Row, command, visual, octant) is { } fidgeting) { cycle.Observe(action, now); drawn.Add(fidgeting); continue; }
            if (action == ActorDiagnosticAction.Idle && ArmedBody(host, npc.Entity, npc.Row, command, visual, octant, now) is { } armed) { cycle.Observe(action, now); drawn.Add(armed); continue; }
            // ARC-RENDER-5383: the original's footstep reads the object's location (0x4F0ED0, 0x41B930), the tile under the anchor (HL1), not the step's destination.
            var cell = mover.CellAt(now);
            drawn.Add(AnimateBody(command, npc.Row, visual, action, octant, now, cycle, mover.FrameMs, gait: (k, r, a, f) => _client.NoteGaitFrame(k, r, a, f, cell),
                shown: moves => ShownMoves(host, npc.Entity, visual, moves, action), clipFrame: mover.JumpFrame(now)));
        }
        return drawn.AsReadOnly();
    }

    /// <summary>Whether an AI mover is stepping now, was at the last drawing (so its stand pose is drawn once), or the movers changed since (a turn in place).</summary>
    internal bool AiMoversAnimating(AreaAiHost host, long now)
    {
        // ARC-RENDER-038: an attack animation plays like a step; a weapon shown or put away (combat mode) is drawn once.
        var stepping = host.Movers.All.Any(m => m.Stepping(now) || host.AttackPose(m.Entity, now) is { Play.Art: not null })
            // ARC-COMBAT-2769: a companion's attack animation redraws it as well (it is no mover).
            || _client.AreaCompanions is { } swingers && swingers.Companions.Any(c => host.AttackPose(c.Entity, now) is { Play.Art: not null })
            || host.ActingNpcs(now).Any();
        var armed = host.Movers.All.Aggregate(17L, (hash, m) => hash * 31 + host.ShownWeapon(m.Entity).GetHashCode());
        // ARC-RENDER-1544: the re-wielded or armed NPCs that stand where the map puts them are drawn again when the weapon they show changes.
        armed = UnmovedArmedNpcs(host).Aggregate(armed, (hash, n) => hash * 31 + host.ShownWeapon(n.Entity).GetHashCode());
        // ARC-COMBAT-3979: a fidget's frame is an art write.
        armed = armed * 31 + host.ArtRevision;
        // ... and a companion's, which neither the movers nor the NPCs above hold, with its facing (ARC-RENDER-5871: a turn in place is drawn at once).
        if (_client.AreaCompanions is { } group) armed = group.Companions.Aggregate(armed, (hash, c) => (hash * 31 + host.ShownWeapon(c.Entity).GetHashCode()) * 31 + (int)c.Facing);
        var animating = stepping || _aiMoversStepping || host.Movers.Version != _aiMoversDrawn || armed != _aiArmedDrawn;
        _aiMoversStepping = stepping; _aiMoversDrawn = host.Movers.Version; _aiArmedDrawn = armed;
        return animating;
    }

    /// <summary>Smoke observation: the frames of the action clips drawn, by entity and animation; null in play.</summary>
    internal Dictionary<(string Entity, int Animation), SortedSet<int>>? ActionFramesOf { get; set; }

    private void NoteActionFrame(string entity, int animation, int frame)
    {
        if (ActionFramesOf is not { } seen) return;
        if (!seen.TryGetValue((entity, animation), out var frames)) seen[(entity, animation)] = frames = [];
        frames.Add(frame);
    }

    /// <summary>An NPC standing where the AI moved it, drawn armed: the frame of its attack ART while its attack animation plays (the ART the host timed the attack with), the frame of its action goal's clip (a skill, a throw), else in combat mode its stand with the weapon
    /// and shield it shows (frame 0), and concealed its crouch with them. Null when neither applies or the ART is not read (the stand then is its move stand; ARC-RENDER-038).</summary>
    private AreaDrawCommand? ArmedBody(AreaAiHost host, string entity, AreaObjectRecord row, AreaDrawCommand command, AreaVisualRecord visual, int octant, long now, bool attacks = true)
    {
        if (_scene.Area is not { } area) return null;
        AreaBodyArmedLoad load; int frame; var attack = false; var acts = false;
        if (attacks && host.AttackPose(entity, now) is { Play.Art: { } art } pose)
        {
            load = ArmedArt(area, visual, entity, art.Animation, art.Weapon, art.Shield);
            frame = pose.Frame; attack = true;
        }
        else if (host.ActionPose(entity, now) is { Play.Art: var acting } action)
        {
            load = ArmedArt(area, visual, entity, acting.Animation, acting.Weapon, acting.Shield);
            frame = action.Frame; acts = true;
            if (load.Art is not null) NoteActionFrame(entity, acting.Animation, frame);
        }
        else
        {
            // ARC-RENDER-1485: the stand shows the weapon part of 0x465020 in and out of combat mode (none out of it, over the weapon letter of the map art); an ART of another weapon than none is not a stand of none.
            var shown = host.ShownWeapon(entity);
            if (CrouchArt(area, host, visual, entity) is { Art: { } crouch } crouched) { load = crouched; frame = Math.Clamp(host.ShownFrame(entity), 0, crouch.FramesPerGroup - 1); }
            else
            {
                load = ArmedArt(area, visual, entity, AreaBodyMoveArt.Stand, shown.Weapon, shown.Shield);
                if (shown.Weapon == 0 && load.Weapon != 0) return null;
                frame = 0;
            }
        }
        if (load.Art is not { } read) return null;
        try
        {
            if (AreaBodyMoveArt.Pose(command, row, visual, read, octant, frame) is not { } posed) return null;
            ((AreaFrameOverlay)_client.AreaFrames()).Add(posed.Pose.Key, posed.Pose.Frame);
            if (attack) { _npcAttackDraws++; _npcAttackFrames.Add(posed.Pose.Key); if (!_npcAttackFramesOf.TryGetValue(entity, out var own)) _npcAttackFramesOf[entity] = own = []; own.Add(posed.Pose.Key); } else if (!acts) _npcArmedStandDraws++;
            return posed.Command;
        }
        catch (Exception error) when (error is Arcanum.Data.ArtException or ArgumentException or InvalidOperationException)
        {
            // An ART that decodes no frame for this facing is not drawn again.
            var refused = load with { Status = AreaBodyMoveStatus.Unreadable, Art = null, Detail = error.Message };
            foreach (var known in _armedArts.Where(entry => ReferenceEquals(entry.Value, load)).Select(entry => entry.Key).ToArray()) _armedArts[known] = refused;
            GD.Print($"ARC-RENDER-038 npc-armed-art npc={entity} status=Unreadable detail={error.GetType().Name} {error.Message}");
            return null;
        }
    }

    // The flag is asked first: it is one lookup, the shown art is not.
    private static bool Crouches(AreaAiHost host, string entity) =>
        host.Session.IsConcealed(SessionCombatant.Critter(entity)) && host.ShownAnimation(entity) == AreaBodyMoveArt.Concealed;

    /// <summary>The crouch ART (animation 5) of a critter that shows it, with the weapon part and shield it shows (0x465020, 0x41D510); null when it does not crouch or its body has none (it is then drawn standing).</summary>
    private AreaBodyArmedLoad? CrouchArt(AreaLoadResult area, AreaAiHost host, AreaVisualRecord visual, string entity)
    {
        if (!Crouches(host, entity)) return null;
        var (weapon, shield) = host.ShownWeapon(entity);
        return ArmedArt(area, visual, entity, AreaBodyMoveArt.Concealed, weapon, shield);
    }

    /// <summary>The clip of the crouch ART of a critter with the weapon and shield it shows, whose last frame the concealment writes; null when its body has none.</summary>
    internal AiAnimationClip? CrouchClip(string entity)
    {
        if (entity == AiSchedulerRules.Pc || _client.AiHost is not { } host || _scene.Area is not { } area || BodyVisualOf(area, entity) is not { } visual) return null;
        var (weapon, shield) = host.ShownWeapon(entity);
        return ArmedArt(area, visual, entity, AreaBodyMoveArt.Concealed, weapon, shield).Art is { } art ? new(art.FramesPerGroup, art.FramesPerSecond) : null;
    }

    /// <summary>ARC-RENDER-1485: the body's move ARTs with the walk or the stealth walk of the weapon part and shield it shows now (<see cref="AreaAiHost.ShownWeapon"/>, 0x465020: the wielded weapon in combat mode, none
    /// out of it) in place of the letters of its map art (<see cref="AreaBodyMoves.Showing"/>).</summary>
    private AreaBodyMoves ShownMoves(AreaAiHost host, string entity, AreaVisualRecord visual, AreaBodyMoves moves, ActorDiagnosticAction action)
    {
        if (_scene.Area is not { } area) return moves;
        var (weapon, shield) = host.ShownWeapon(entity);
        var drawn = moves.Showing(action, weapon, shield, (animation, part, bit) => ArmedArt(area, visual, entity, animation, part, bit));
        if (!ReferenceEquals(drawn, moves)) _npcArmedWalkDraws++; // any weapon part, none included: the path is the one that draws the weapon a re-wield gives
        return drawn;
    }

    /// <summary>ARC-WORLD-5468: the timing of the body an NPC or a companion has now (its polymorph, body armour and shown weapon in it), from the files its art id names (<see cref="AreaNpcWornArt.Now(AreaObjectRecord, string, GameSessionOwner, AreaCombatHost)"/>), so one outside the
    /// shown map window steps as one inside it; null when no walk reads.</summary>
    internal GaitTiming? NpcBodyTiming(string entity, AreaObjectRecord row)
    {
        if (_scene.Session is not { } session || _client.CombatHost is not { } combat || _client.ExtraArt() is not { } extra || AreaNpcWornArt.Now(row, entity, session, combat) is not { } art) return null;
        return extra.CritterTiming(art, !_client.WeaponArtOldDrawing && _client.AiHost is { } host && ReferenceEquals(host.Session, session) ? host.ShownWeapon(entity) : WeaponArtRules.ShownParts(art));
    }

    // The one lookup of the body an NPC's or companion's ARTs are read from (the fidget, and since ARC-COMBAT-5673 the stun, fall, get-up and dying clips). A companion's body is its template's or the
    // redressed one, as AnimateCompanions draws it; any other NPC's the shown map's; a companion of another home map that died here, which the group no longer holds, keeps its template's or the redressed one (FallenVisitors draws it, ARC-RENDER-5716).
    internal AreaVisualRecord? BodyVisualOf(AreaLoadResult area, string entity)
    {
        if (_client.AreaCompanions?.Companions.FirstOrDefault(c => c.Entity == entity) is { } companion)
            return AreaCompanionBodies.BodyOf(companion.Template) is { } body ? CompanionBodyVisual(entity, body.Visual) : null;
        if (_client.NpcRowOf(area, entity) is { } found) return _client.NpcT0Body(found.Row.Key) is { } command && _client.TryBodyVisual(command.Visual, out var own) ? own : null;
        return _client.CompanionTemplates.FirstOrDefault(t => t.Entity == entity) is { } fallen && AreaCompanionBodies.BodyOf(fallen) is { } lying ? CompanionBodyVisual(entity, lying.Visual) : null;
    }

    /// <summary>ARC-RENDER-038: the body's armed ART for an animation, weapon part and shield (read once; the load names the file the repair chose, which is kept under that key too).</summary>
    internal AreaBodyArmedLoad ArmedArt(AreaLoadResult area, AreaVisualRecord visual, string entity, int animation, int weapon, int shield)
    {
        var key = (visual.Entry, visual.RequestedPalette, animation, weapon, shield);
        if (_armedArts.TryGetValue(key, out var load)) return load;
        load = AreaBodyMoveArt.LoadArmed(visual, area.ArtSources.GetValueOrDefault(visual.Entry.Source), animation, weapon, shield, _bodyArchives);
        _armedArts[key] = load;
        if (load.Art is not null) _armedArts.TryAdd((visual.Entry, visual.RequestedPalette, load.Animation, load.Weapon, load.Shield), load);
        GD.Print($"ARC-RENDER-038 npc-armed-art npc={entity} animation={animation} weapon={weapon} shield={shield} status={load.Status}"
            + $" read={load.Animation}/{load.Weapon}/{load.Shield} detail={load.Detail}");
        return load;
    }

    /// <summary>ARC-RENDER-038: the ART that times an attack, a skill or a throw of an NPC (<see cref="AreaAiScene.AttackArt"/>), from the header of the file its art id names now (<see cref="AreaNpcWornArt.Now"/>), so an NPC
    /// outside the shown map window is timed as one inside it. <see cref="AreaAiAttackArt.NoFile"/> when no file exists (ARC-COMBAT-1932: that fails the start); null when it does not read (the usual timing).</summary>
    internal AreaAiAttackArt? NpcAttackArt(AreaAiNpc npc, AreaAiAttackArtRequest wanted)
    {
        if (_scene.Session is not { } session || _client.CombatHost is not { } combat || _client.ExtraArt() is not { } extra) return null;
        return AreaNpcWornArt.Now(npc.Row, npc.Entity, session, combat) is { } art ? extra.CritterArmedArt(art, wanted) : null;
    }

    /// <summary>Whether the body the hero has now has a crouch ART (<see cref="AreaExtraArt.HeroHasCrouchArt"/>); yes while there is no content to ask.</summary>
    internal bool HeroHasCrouchArt() => _scene.Session is not { } session || _client.ExtraArt()?.HeroHasCrouchArt(session) != false;

    /// <summary>The pose of a fallen body, read from the art archives kept open for the bodies.</summary>
    internal AreaFallenLoad ReadFallenPose(AreaLoadResult area, AreaVisualRecord visual, int animation, Arcanum.Simulation.Movement.NeighborDirection facing) =>
        AreaFallenPoses.Load(visual, area.ArtSources.GetValueOrDefault(visual.Entry.Source), animation, _bodyArchives, facing);

    /// <summary>The stand body of a critter art id, read from the same archives: a monster's, a redressed or a created critter's.</summary>
    internal AreaCreatedCritterArtLoad ReadCritterArt(uint art, AreaLoadResult area, AreaExtraArt extra) => AreaCreatedCritterArt.Load(art, area.ArtSources, extra.MappedName, _bodyArchives);

    /// <summary>The viewer closes: the art archives kept open for the bodies are closed.</summary>
    internal void CloseBodyArchives() => _bodyArchives.Dispose();

    /// <summary>Drops the move ARTs and the NPCs' gait clocks with the frame overlay they were drawn into.</summary>
    internal void ResetBodyMoves() { _bodyMoves.Clear(); _bodyCycles.Clear(); _bodyWalkFrames.Clear(); _armedArts.Clear(); _npcAttackFrames.Clear(); _npcAttackFramesOf.Clear(); _sneakFramesOf.Clear(); }

    /// <summary>The body's move ARTs, read once per standing art.</summary>
    internal AreaBodyMoves BodyMovesOf(AreaLoadResult area, AreaVisualRecord visual)
    {
        if (_bodyMoves.TryGetValue((visual.Entry, visual.RequestedPalette), out var moves)) return moves;
        moves = AreaBodyMoveArt.Load(visual, area.ArtSources.GetValueOrDefault(visual.Entry.Source), _bodyArchives);
        _bodyMoves[(visual.Entry, visual.RequestedPalette)] = moves;
        GD.Print($"ARC-WORLD-111 body-moves ordinal={visual.Entry.Ordinal} status={moves.Status} detail={moves.Detail}");
        return moves;
    }

    // One body: its gait clock, then its pose (one that has not moved and faces as its map data keeps its T0 frame, and its move ARTs are not read).
    private AreaDrawCommand AnimateBody(AreaDrawCommand command, AreaObjectRecord row, AreaVisualRecord visual, ActorDiagnosticAction action,
        int octant, long now, AreaBodyCycle cycle, double frameMs, Action<AreaObjectKey, AreaObjectRecord, ActorDiagnosticAction, int>? gait = null, Func<AreaBodyMoves, AreaBodyMoves>? shown = null, int? clipFrame = null)
    {
        if (command.Identity is not { } key || _scene.Area is not { } area) return command;
        var frame = cycle.Observe(action, now, frameMs);
        if (clipFrame is { } own) frame = own; // a window jump plays with its step
        if (AreaBodyMoveArt.StandsAtT0(visual, action, octant, cycle.Moved)) return command;
        var moves = BodyMovesOf(area, visual);
        // ARC-RENDER-1485: the walk or stealth walk of the weapon the NPC shows (the move ARTs kept are the body's own).
        var drawnMoves = shown?.Invoke(moves) ?? moves;
        // ARC-RENDER-1126 (0x4305D0): the walk or run frame the cycle is on, for the footsteps (frames 3 and 8).
        if (gait is not null && moves.Status == AreaBodyMoveStatus.Ready && drawnMoves.For(action) is { } gaitArt)
            gait(key, row, action, (int)(frame % gaitArt.FramesPerGroup));
        try
        {
            var (moved, pose) = AreaBodyMoveArt.Animate(command, row, visual, drawnMoves, action, octant, frame, cycle.Moved);
            if (pose is null) return command;
            ((AreaFrameOverlay)_client.AreaFrames()).Add(pose.Key, pose.Frame);
            if (action != ActorDiagnosticAction.Idle) { _bodyWalkDraws++; _bodyWalkFrames.Add(pose.Key); }
            if (_observeStealthDraws && action == ActorDiagnosticAction.Sneak && drawnMoves.Sneak is not null) { if (!_sneakFramesOf.TryGetValue(key, out var sneakFrames)) _sneakFramesOf[key] = sneakFrames = []; sneakFrames.Add(pose.Key); }
            return moved;
        }
        catch (Exception error) when (error is Arcanum.Data.ArtException or ArgumentException or InvalidOperationException)
        {
            // ARC-RENDER-1485: the shown walk or stealth walk that decodes no frame for this facing is not drawn again; the body draws what it has without that ART (the move ARTs of the body stay).
            var refused = drawnMoves.For(action);
            var shownKeys = _armedArts.Where(entry => refused is not null && ReferenceEquals(entry.Value.Art, refused)).Select(entry => entry.Key).ToArray();
            if (!ReferenceEquals(drawnMoves, moves) && shownKeys.Length > 0)
            {
                foreach (var known in shownKeys) _armedArts[known] = _armedArts[known] with { Status = AreaBodyMoveStatus.Unreadable, Art = null, Detail = error.Message };
                GD.Print($"ARC-RENDER-1485 npc-armed-walk object={key.SourceIndex} status=Unreadable detail={error.GetType().Name} {error.Message}");
                return AnimateBody(command, row, visual, action, octant, now, cycle, frameMs, gait: null, shown: shown);
            }
            // An ART that decodes no frame for this facing: the body keeps its T0 frame from now on.
            _bodyMoves[(visual.Entry, visual.RequestedPalette)] = moves with { Status = AreaBodyMoveStatus.Unreadable, Detail = error.Message };
            GD.Print($"ARC-WORLD-111 body-moves object={key.SourceIndex} status=Unreadable detail={error.GetType().Name} {error.Message}");
            return command;
        }
    }
}
