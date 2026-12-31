using Arcanum.Data.Area;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>What the fallen bodies ask the client: the hosts of the shown map, its companions, its standing bodies and their art, and the barks of the dying. An answer is asked anew each time and never kept.</summary>
internal interface IFallenBodiesPort
{
    /// <summary>The AI host of the shown map; null while none runs.</summary>
    AreaAiHost? AiHost { get; }
    /// <summary>The combat host, which reads the life of a critter.</summary>
    AreaCombatHost? CombatHost { get; }
    /// <summary>The inventory host, which knows the maps' holders.</summary>
    AreaInventoryHost? InventoryHost { get; }
    /// <summary>The hero's own fall.</summary>
    AreaHeroKnockdownHost HeroKnockdown { get; }
    /// <summary>The player's settings, the violence filter among them.</summary>
    AreaGameSettings GameSettings { get; }
    /// <summary>The clock the bodies fall by.</summary>
    long WorldMilliseconds();

    /// <summary>What the map is drawn on.</summary>
    TerrainCanvas? Canvas { get; }
    /// <summary>The decoded frames of the shown map; the frames of the poses are added to them.</summary>
    IReadOnlyDictionary<AreaFrameKey, DecodedAreaFrame> AreaFrames();
    /// <summary>The bodies drawn in place of those of the map, the fallen ones among them; null when there are none.</summary>
    IReadOnlyList<AreaDrawCommand>? AreaMovingCommands();
    /// <summary>The maps of the critters the session created on the shown map, one row each.</summary>
    IReadOnlyList<AreaInventoryMap> CreatedCritterMaps();
    /// <summary>A map and session are first shown: the created critters that lie dead there are read by their own rows and have the bodies their poses are read from, so they lie at once.</summary>
    void ShowCreatedCritters(GameSessionOwner session);
    /// <summary>The body an NPC stands with at its first cell, its changed look included.</summary>
    AreaDrawCommand? NpcT0Body(AreaObjectKey key);
    /// <summary>The visual of a body, the map's own or one read later.</summary>
    bool TryBodyVisual(AreaVisualKey key, out AreaVisualRecord visual);
    /// <summary>The visual an NPC is drawn with now; null when it has no body here.</summary>
    AreaVisualRecord? BodyVisualOf(AreaLoadResult area, string entity);
    /// <summary>The row of an NPC or a created critter of the shown map, with the map that holds it.</summary>
    (AreaInventoryMap Map, AreaObjectRecord Row)? NpcRowOf(AreaLoadResult area, string entity);
    /// <summary>Reads the pose of an animation in the art of a body, in a facing.</summary>
    AreaFallenLoad ReadFallenPose(AreaLoadResult area, AreaVisualRecord visual, int animation, NeighborDirection facing);
    /// <summary>The bodies are redressed for what their NPCs wear now.</summary>
    void SyncWornBodies(AreaLoadResult area, GameSessionOwner session, IEnumerable<(AreaInventoryMap Map, SessionSeedHolder Holder)> holders);

    /// <summary>The bodies of the companions; null without a group.</summary>
    AreaCompanionGroup? AreaCompanions { get; }
    /// <summary>The companions' templates, those the group no longer holds among them.</summary>
    IReadOnlyList<AreaCompanionTemplate> CompanionTemplates { get; }
    /// <summary>The companions seen alive: a body of one of them that appears now died in view.</summary>
    HashSet<string> LivingBeforeRebind { get; }
    /// <summary>The companions seen alive are counted anew.</summary>
    void NoteLivingCompanionsAfresh();
    /// <summary>Whether the group holds the companion.</summary>
    bool GroupHolds(string entity);
    /// <summary>The group is built again when one of its companions died.</summary>
    void RebuildGroupOnCompanionDeath(GameSessionOwner session);
    /// <summary>The companions are redressed for what they wear now.</summary>
    void RefreshWornCompanions(AreaCompanionGroup? group);
    /// <summary>A companion's body in the art of what it wears; null when it keeps its own.</summary>
    (AreaDrawCommand Command, AreaVisualRecord Visual)? DressedCompanion(string entity, AreaObjectRecord row, AreaDrawCommand command, AreaVisualRecord was);

    /// <summary>The bark of a critter whose dying animation starts.</summary>
    void PlayDyingBark(string entity, AreaObjectRecord row, int animation, long? deathMs);
    /// <summary>Another map or session is shown: who has barked is forgotten.</summary>
    void ForgetDyingBarks();
}

// The fall and the lying body: which dying animation a kill chose, the poses, and the bodies of the shown map that are drawn lying. Nothing else in the game writes this state (smoke stages do): the rest of the client says what
// happened (NoteDeath, NoteVisitorsChanged, RecheckFallenBodies, RetireFallenBodies, RedrawFallen) and lets SyncAreaCombatBodies draw it. The class reads what runs now from the scene and asks the client through its port;
// the client's old names for it stand in TerrainViewerFallenBodiesPort.cs.
internal sealed class ViewerFallenBodies(ViewerScene scene, IFallenBodiesPort client)
{
    private readonly ViewerScene _scene = scene;
    private readonly IFallenBodiesPort _client = client;

    // The fallen bodies of the shown map (each NPC the session killed or knocked out, in its pose in place of its T0 body), the poses read so far and the dying animation each kill chose.
    internal Dictionary<AreaObjectKey, AreaDrawCommand> _fallenBodies = [];
    internal readonly Dictionary<(int Map, string Entity, int Animation), AreaFallenLoad> _fallenPoses = [];
    private ObjectMark? _fallenPosesOf;
    internal readonly Dictionary<(int Map, string Entity), int> _deathAnimations = [];
    internal object? _fallenStamp;

    // ARC-RENDER-040: what each NPC lying on the shown map shows. Wanted, Dead and DeathMs are what the session's life state asks for (the kill's dying animation or the fall, and the death they belong to); Load the pose drawn (the
    // fall kept when the dying start refused to replay); StartMs the world time its frames started (null: its last frame held, as for a body already lying when the map and session were first shown); EndsAtMs the world time its dying
    // goal ends and leaves its pool (null for a fall or a held body).
    internal sealed record LyingShow(int Wanted, bool Dead, long? DeathMs, AreaFallenLoad Load, long? StartMs, int DelayMs, long? EndsAtMs, bool FallKept = false)
    {
        public int Frames => Load.Frames.Count;
        // A clock set back before the start (a self-test restoring its time) shows the last frame, not the animation again.
        public int FrameAt(long now) => StartMs is { } start && now >= start ? DyingAnimationRules.Frame(now - start, Frames, DelayMs) : Frames - 1;
        public bool Playing(long now) => FrameAt(now) < Frames - 1;
    }
    internal readonly Dictionary<(int Map, string Entity), LyingShow> _lyingShows = [];
    internal object? _lyingBaseline;
    private string? _lyingFramesDrawn;

    /// <summary>The next sync draws the fallen bodies again: what one of them is drawn with changed.</summary>
    internal void RecheckFallenBodies() => _fallenStamp = null;
    /// <summary>The companions that can stand or lie on the shown map changed: the next sync draws the fallen bodies again.</summary>
    internal void NoteVisitorsChanged() => _fallenStamp = null;
    /// <summary>The drawn bodies go with the frames of the map they were drawn with; the next sync draws them again.</summary>
    internal void RetireFallenBodies() { _fallenBodies = []; _fallenStamp = null; }

    /// <summary>The pose a body of the shown map lies in for an animation, kept until another game runs or the look of the body changes.</summary>
    internal AreaFallenLoad FallenPoseOf(AreaLoadResult area, string entity, AreaVisualRecord visual, int animation) => FallenPoseOf(area, entity, visual, animation, FacingOf(entity, visual));

    // The frames kept are those of one facing: a body that turned since is read again.
    private AreaFallenLoad FallenPoseOf(AreaLoadResult area, string entity, AreaVisualRecord visual, int animation, NeighborDirection facing)
    {
        var key = (area.Snapshot.RuntimeMap, entity, animation);
        if (!_fallenPoses.TryGetValue(key, out var load) || load.Facing != facing)
        {
            load = _client.ReadFallenPose(area, visual, animation, facing);
            _fallenPoses[key] = load;
            GD.Print($"ARC-COMBAT-005 fallen-pose entity={entity} animation={animation} facing={(int)facing} status={load.Status} used={load.Pose?.Animation} detail={load.Detail}");
        }
        return load;
    }

    // The facing a body falls and lies in: the one the rules know the critter by, else the one its art is drawn in.
    private NeighborDirection FacingOf(string entity, AreaVisualRecord visual) =>
        _scene.Session is { } session && AreaBodyFacing.Of(_client.AiHost, session, _scene.CurrentMap, entity) is { } facing ? facing : (NeighborDirection)visual.NominalFacing;

    /// <summary>ARC-UI-1737 (OH2): the dying animation a kill keeps: the fall-down for every death with the violence filter on (<see cref="DyingAnimationRules.Chosen"/>), else the kill's own.</summary>
    internal int DeathAnimationOf(DeathAnimation death) => DyingAnimationRules.Chosen(AreaFallenPoses.Animation(death), _client.GameSettings.ViolenceFilter);
    /// <summary>An NPC or a companion on the shown map was killed: the dying animation it lies in from now on.</summary>
    internal void NoteDeath(string entity, DeathAnimation death) => _deathAnimations[(_scene.CurrentMap, entity)] = DeathAnimationOf(death);
    /// <summary>ARC-RENDER-039: the animation the attack's target is drawn in when the session knocked it out (the fall, 7) or killed it (its dying animation); null for a standing NPC or an object (its placed art's).</summary>
    internal int? LyingAnimation(AreaHeroAttackGoal goal)
    {
        if (goal.Combat is null || _scene.Session?.QueryLife(goal.Combat.Target).View is not { } life) return null;
        return life.Status.IsDead ? _deathAnimations.GetValueOrDefault((_scene.CurrentMap, goal.Entity), AreaFallenPoses.FallDown) : life.Status.IsUnconscious ? AreaFallenPoses.FallDown : null;
    }

    /// <summary>ARC-RENDER-040: what an NPC the session knocked out or killed shows now, as the original plays it (ledger DA1–DA6). A body lying when the map and session are first seen holds its last frame (the original's load sets
    /// the dead art's last frame). A new fall or death plays from now: frame 1 at once, one more per 1000 / rate ms, the last kept (<see cref="DyingAnimationRules.Frame"/>); a death's goal ends one delay after its last frame shows. A
    /// death of an NPC in its fall, lying or still falling, is not played (0x45D730): it lies on the fall's last frame at once (0x42FFE0; also after a map change or load: the kill's animation becomes the fall) and its goal ends. A new death or knockout (another
    /// death time, or dead again after standing) plays again. <paramref name="dyingStarts"/> runs where a death's animation starts (ARC-DEV-296: its bark, SN26).</summary>
    private LyingShow ObserveLying((int Map, string Entity) key, int wanted, bool dead, long? deathMs, AreaFallenLoad load, long now, bool firstSight, Action? dyingStarts = null)
    {
        if (_lyingShows.TryGetValue(key, out var shown) && shown.Wanted == wanted && shown.Dead == dead && shown.DeathMs == deathMs) return shown;
        LyingShow next;
        if (firstSight) next = new(wanted, dead, deathMs, load, null, 0, null);
        else if (dead && shown is { Dead: false } && DyingAnimationRules.LiesFallen(shown.Load.Pose!.Animation) && KeepsFall(key.Entity))
        {
            // The kill's animation becomes the fall below, so that is what the next sync asks for: the fall does not start again.
            next = shown with { Wanted = AreaFallenPoses.FallDown, Dead = true, DeathMs = deathMs, StartMs = null, EndsAtMs = now, FallKept = true };
            _deathAnimations[key] = AreaFallenPoses.FallDown;
        }
        else
        {
            // 0x42BC10 has set frame 0 of the dying animation, so the start (0x42D570) plays it.
            if (dead) dyingStarts?.Invoke();
            // The host may still show the pose the kill ended (a get-up, a stun), which no corpse lies in.
            if (dead && wanted is AreaFallenPoses.FallDown or (>= AreaFallenPoses.Decapitation and <= AreaFallenPoses.SeveredLeg)) _deathAnimations[key] = wanted;
            var delay = dead ? DyingAnimationRules.Start(load.Pose!.Animation, 0, load.FramesPerSecond)!.Value : DyingAnimationRules.Delay(load.FramesPerSecond);
            next = new(wanted, dead, deathMs, load, now, delay, dead ? now + DyingAnimationRules.EndMs(load.Frames.Count, delay) : null);
        }
        _lyingShows[key] = next;
        GD.Print($"ARC-RENDER-040 lying entity={key.Entity} wanted={wanted} dead={dead} shows={next.Load.Pose!.Animation} frames={next.Frames}"
            + $" delay={next.DelayMs} {(next.FallKept ? "kept" : next.StartMs is null ? "held" : "plays")}" + (next.EndsAtMs is { } end ? $" ends-in={end - now}" : ""));
        return next;
    }

    /// <summary>Whether the NPC lies alive in its fall (knocked out or down; by entity, as a created critter's show is keyed by its own one-row map) as the last body sync showed it: its death is then not played and keeps the fall
    /// (<see cref="ObserveLying"/>), so it has no dying bark.</summary>
    internal bool LyingInFall(string entity) => _lyingShows.Any(p => p.Key.Entity == entity && p.Value is { Dead: false } shown && DyingAnimationRules.LiesFallen(shown.Load.Pose!.Animation)) && KeepsFall(entity);

    // What the shown map's dying goal will do with the fall the view last showed (a fall that had not started yet is not kept); without a host the fall the view showed is kept.
    private bool KeepsFall(string entity) => _client.AiHost?.DeathKeepsFall(entity) ?? true;

    /// <summary>The frame of each lying body still playing its frames, for the fallen bodies' stamp (null when none plays).</summary>
    private string? LyingFramesStamp(long now)
    {
        string? stamp = null;
        foreach (var (key, show) in _lyingShows)
        {
            if (show.Playing(now)) stamp += $"{key.Map}:{key.Entity}:{show.FrameAt(now)}|";
            if (show.Dead && !LiesFlat(key, show, now)) stamp += key.Entity + ":dying|";
            // A body that lies in another facing than it is drawn in: it was turned, or the host that knows its facing came after the first drawing.
            if (_scene.Session is { } session && AreaBodyFacing.Of(_client.AiHost, session, _scene.CurrentMap, key.Entity) is { } facing && facing != show.Load.Facing) stamp += $"{key.Entity}:turned{(int)facing}|";
        }
        // ARC-DEV-137: a frame the critter-state goals' steps show is a write of the host's art.
        return _client.AiHost is { } host ? stamp + $"art{host.ArtRevision}" : stamp;
    }

    /// <summary>Whether the body lies as a dead one does: the last step of the dying goal (0x42FF40) gives it the flat flag (0x4) when its hit points are gone, so everybody upright is drawn over it and all of it is see-through in water.
    /// A critter that still falls, or was only knocked out, is upright.</summary>
    private bool LiesFlat((int Map, string Entity) key, LyingShow show, long now) => show.Dead && !(show.EndsAtMs > now) && !DyingPending(key.Map, key.Entity, now);

    /// <summary>Whether the critter's dying goal has not ended yet: its pool of blood waits (0x42FED0 runs when the frames have played). An NPC with no played dying (its pose does not read, or it is not drawn) ends at once; the hero's
    /// dying is its fall (ARC-COMBAT-021), so where the hero's knockdown runs its pool waits until the dead hero lies down (standing before the fall starts, or falling) or is raised.</summary>
    internal bool DyingPending(int map, string critter, long now)
    {
        if (critter == Arcanum.Session.SessionEventKinds.PlayerEntity)
            return _scene.Mode == TerrainViewerMode.Area && _scene.Actor.Session is AreaGridSession && _client.HeroKnockdown.DyingPending;
        // ARC-DEV-137 (MIG13 S6): an NPC's dying goal is a run on the session's table (goal 31); its pool waits for the run to end, as the pool node (0x42FED0) follows the animation's last frame.
        return _client.AiHost is { } host && host.Scene.RuntimeMap == map ? host.DyingRunning(critter) : _lyingShows.TryGetValue((map, critter), out var show) && show.EndsAtMs is { } end && end > now;
    }

    /// <summary>The dying goals still to end, for the pools' stamp: a goal that ends changes it.</summary>
    internal string? DyingPendingStamp(int map, long now)
    {
        string? stamp = null;
        foreach (var (key, show) in _lyingShows)
            if (key.Map == map && DyingPending(key.Map, key.Entity, now)) stamp += key.Entity + "|";
        if (_scene.Session?.QueryHeroLife()?.Status.IsDead == true && DyingPending(map, Arcanum.Session.SessionEventKinds.PlayerEntity, now)) stamp += "pc|";
        return stamp;
    }

    /// <summary>Per world frame: while a lying body plays its frames, the fallen bodies are redrawn when a frame changes (the last one included).</summary>
    internal void ProcessLyingAnimations()
    {
        if (_lyingShows.Count == 0 || LyingFramesStamp(_client.WorldMilliseconds()) == _lyingFramesDrawn) return;
        var before = _fallenBodies;
        SyncAreaCombatBodies();
        if (!ReferenceEquals(before, _fallenBodies)) _client.Canvas?.SetAreaMovingBodies(_client.AreaMovingCommands());
    }

    // The fallen half of a body whose art changed (RedrawBody), also of a companion of another home map: its poses go for every map it was shown on (ARC-COMBAT-5673).
    internal void RedrawFallen(AreaLoadResult area, int runtimeMap, string entity, bool asWanted = false)
    {
        foreach (var stale in _fallenPoses.Keys.Where(k => k.Entity == entity).ToArray()) _fallenPoses.Remove(stale);
        if (!_lyingShows.TryGetValue((runtimeMap, entity), out var show) || _client.BodyVisualOf(area, entity) is not { } visual) return;
        var load = _client.ReadFallenPose(area, visual, asWanted ? show.Wanted : show.Load.Pose!.Animation, FacingOf(entity, visual));
        if (load.Pose is null) { GD.Print($"ARC-RENDER-4167 worn-body entity={entity} fallen pose not read, kept: {load.Detail}"); return; }
        _lyingShows[(runtimeMap, entity)] = show with { Load = load };
    }

    /// <summary>The bodies of these objects changed (a monster body came or went, ARC-RENDER-6353): the poses read from the old ones go, and the shows of those that lie take the new art's frames at the same times.
    /// The animation is the one the kill asked for: a death ends the spell first (ledger UE2), so a substitute the monster's art had in its place is not the own body's.</summary>
    internal void RedrawFallen(IReadOnlySet<AreaObjectKey> bodies)
    {
        _fallenStamp = null;
        if (_scene.Area is not { } area) return;
        foreach (var (map, entity) in _fallenPoses.Keys.Select(k => (k.Map, k.Entity)).Union(_lyingShows.Keys).ToArray())
            if (_client.NpcRowOf(area, entity) is { } found && bodies.Contains(found.Row.Key)) RedrawFallen(area, map, entity, asWanted: true);
    }

    /// <summary>The NPCs of the shown map the session killed or knocked out are drawn fallen: the dying animation the kill chose (the fall after a reload), or the fall-down animation while unconscious, played from the moment the view
    /// sees it and then held on its last frame (ARC-RENDER-040, <see cref="ObserveLying"/>). Recomputed when the session or the map changes or a played frame does; a pose that cannot be read leaves the T0 body and says why once.</summary>
    internal void SyncAreaCombatBodies()
    {
        if (_scene.Area is not { } area || _scene.Session is not { } session || _client.CombatHost is null || _client.InventoryHost is null || _client.InventoryHost.Maps.FirstOrDefault(m => m.RuntimeMap == area.Snapshot.RuntimeMap) is not { } map0)
        {
            if (_fallenBodies.Count > 0) _fallenBodies = [];
            return;
        }
        _client.RebuildGroupOnCompanionDeath(session);
        var frames = (AreaFrameOverlay)_client.AreaFrames();
        var now = _client.WorldMilliseconds();
        var framesStamp = LyingFramesStamp(now);
        var stamp = (ObjectMark.Of(area), ObjectMark.Of(session), session.Version.Revision, framesStamp);
        if (Equals(stamp, _fallenStamp)) return;
        _fallenStamp = stamp;
        _lyingFramesDrawn = framesStamp;
        var fallen = new Dictionary<AreaObjectKey, AreaDrawCommand>();
        _fallenVisitorVisuals.Clear();
        // ARC-RENDER-040: the bodies lying when the map and session are first seen hold their last frame; the ones that stood up go.
        var firstSight = !Equals((ObjectMark.Of(area), ObjectMark.Of(session)), _lyingBaseline);
        // ARC-COMBAT-5605: another session can hold another body under the same identity (a created critter's), so the poses read for the last one go, and with them (ARC-SCRIPT-6309) the dying
        // animation a kill chose for a created critter.
        if (!ReferenceEquals(_fallenPosesOf, ObjectMark.Of(session)))
        {
            _fallenPoses.Clear(); _fallenPosesOf = ObjectMark.Of(session);
            foreach (var key in _deathAnimations.Keys.Where(k => Arcanum.Session.SessionCreatedObject.KindOf(k.Entity) == Arcanum.Session.SessionCreatedKind.Critter).ToArray()) _deathAnimations.Remove(key);
        }
        if (firstSight) { _lyingBaseline = (ObjectMark.Of(area), ObjectMark.Of(session)); _lyingShows.Clear(); _client.ForgetDyingBarks(); _client.ShowCreatedCritters(session); _client.NoteLivingCompanionsAfresh(); }
        var lying = new HashSet<(int Map, string Entity)>();
        // ARC-DEV-370: the critters the session created on this map lie fallen like a map NPC (each has a one-row map of its own).
        var holders = map0.Seed.Holders.Select(h => (Map: map0, Holder: h)).Concat(_client.CreatedCritterMaps().SelectMany(m => m.Seed.Holders.Select(h => (Map: m, Holder: h)))).ToArray();
        // ARC-RENDER-4167: first the bodies redressed for what their NPCs wear now, which the fallen poses are read from.
        _client.SyncWornBodies(area, session, holders);
        _client.RefreshWornCompanions(_client.AreaCompanions);
        var grouped = _client.AreaCompanions?.Companions.Select(c => c.Entity).ToHashSet() ?? [];
        var poses = holders.Where(h => h.Holder.Kind == SessionHolderKind.Npc).Where(h => !grouped.Contains(h.Holder.Entity))
            // ARC-WORLD-5729: a companion of this map that died on another one lies there, not here.
            .Where(h => session.QueryMapChange(new(_scene.CurrentMap), AreaCompanionPlacement.MapKey(h.Holder.Entity)) is not { } away || away == _scene.CurrentMap).Where(h => h.Map.TryGetRow(h.Holder.Entity, out _)).Select(h => (h.Map.RuntimeMap, h.Holder.Entity, Row: h.Map.Row(h.Holder.Entity), Dead: h.Holder.Dead && !AreaNpcWornArt.Raised(h.Map.Row(h.Holder.Entity), h.Holder.Entity, session), Visitor: (FallenVisitor?)null))
            // ARC-SCRIPT-4864: the dead or knocked-out NPCs of another main-map window stand here with a body of their home map's data (the shown scene has none): the fallen pose is drawn at the cell they were recorded on.
            // ARC-RENDER-4181: a companion the group still holds (knocked out) lies at the cell it stands on, in the body it is drawn with now, not at its T0 cell.
            .Concat(GroupFallenCompanions().Select(v => (map0.RuntimeMap, v.Entity, v.Template.Speaker.Row, Dead: false, Visitor: (FallenVisitor?)v)))
            .Concat(FallenVisitors(area, session, map0).Select(v => (map0.RuntimeMap, v.Entity, v.Template.Speaker.Row, Dead: false, Visitor: (FallenVisitor?)v)));
        foreach (var (runtimeMap, entity, row, dead, visitor) in poses)
        {
            // A body the map data holds dead lies as the map has it until it is raised; after that it falls and lies as any other.
            if (dead || session.QueryLifeRecord(entity) is null) continue;
            // ARC-SCRIPT-4864: a window NPC of another window is built by identity (the resolver's record), as the loot window reads it.
            if ((visitor is null ? _client.CombatHost.Build(session, runtimeMap, entity) : _client.CombatHost.Build(session, entity)).Combat is not { } combat || session.QueryLife(combat.Target).View is not { } life) continue;
            int? animation = life.Status.IsDead ? _deathAnimations.GetValueOrDefault((runtimeMap, entity), AreaFallenPoses.FallDown) : life.Status.IsUnconscious ? AreaFallenPoses.FallDown : null;
            // ARC-DEV-137 (MIG13 S6): what the critter-state goals show wins: the knock-down's fall (also of a conscious NPC), the get-up, the dying animation the kill chose.
            var art = AiArtOf(runtimeMap, entity);
            if (art is { Animation: AreaFallenPoses.FallDown or AreaFallenPoses.GetUp or AreaFallenPoses.Stunned or >= AreaFallenPoses.Decapitation and <= AreaFallenPoses.SeveredLeg } shown) animation = shown.Animation;
            var visual = visitor?.Visual;
            var command = visitor?.Command ?? _client.NpcT0Body(row.Key);
            if (animation is not { } anim || command is null || (visual is null && !_client.TryBodyVisual(command.Visual, out visual))) continue;
            var facing = FacingOf(entity, visual);
            var load = FallenPoseOf(area, entity, visual, anim, facing);
            if (load.Pose is null) continue;
            var deathMs = session.QueryLifeRecord(entity)?.DeathTimeMs;
            // ARC-SCRIPT-4924 (CW14, CW16): a visitor body that shows for the first time lies at once unless its companion was alive in the group before (it died in view).
            var holdsBody = firstSight || (visitor is not null && !_lyingShows.ContainsKey((runtimeMap, entity)) && !_client.LivingBeforeRebind.Contains(entity));
            var show = ObserveLying((runtimeMap, entity), anim, life.Status.IsDead, deathMs, load, now, holdsBody, () => _client.PlayDyingBark(entity, row, anim, deathMs));
            lying.Add((runtimeMap, entity));
            // A show keeps its frames while it lasts; a turned body goes on with those of its new facing.
            if (show.Load.Facing != facing && FallenPoseOf(area, entity, visual, show.Load.Pose!.Animation, facing) is { Pose: not null } turned) _lyingShows[(runtimeMap, entity)] = show = show with { Load = turned };
            // The frame the goal's step shows; a body no goal sets the art of keeps the show's own clock (a body first seen, a pose the goal's animation has left).
            var pose = show.Load.Frames[art is { } at && at.Animation == anim ? Math.Clamp(at.Frame, 0, show.Frames - 1) : show.FrameAt(now)];
            frames.Add(pose.Key, pose.Frame);
            if (visitor is not null) _fallenVisitorVisuals[visual.Key] = visual;
            fallen[row.Key] = AreaFallenPoses.Place(LiesFlat((runtimeMap, entity), show, now) ? AreaFlatBodies.LieFlat(command) : command, row, visual, pose);
        }
        foreach (var key in _lyingShows.Keys.Where(k => k.Map == map0.RuntimeMap && !lying.Contains(k)).ToArray()) _lyingShows.Remove(key);
        // The shows this sync started are in the stamp, so the next frame does not draw the same frames again.
        _lyingFramesDrawn = LyingFramesStamp(now);
        _fallenStamp = (ObjectMark.Of(area), ObjectMark.Of(session), session.Version.Revision, _lyingFramesDrawn);
        _fallenBodies = fallen;
    }

    /// <summary>ARC-RENDER-4181: the companions of the shown group with their current body command (live cell, worn art): a knocked-out one is posed from it, so its fallen body wins over its standing command.</summary>
    private IEnumerable<FallenVisitor> GroupFallenCompanions()
    {
        if (_client.AreaCompanions is not { } group || group.Companions.Count == 0) yield break;
        var live = new Dictionary<AreaObjectKey, AreaDrawCommand>();
        foreach (var command in group.Commands()) if (command.Identity is { } id) live.TryAdd(id, command);
        foreach (var companion in group.Companions)
        {
            if (!live.TryGetValue(companion.Key, out var listed) || !companion.Template.Visuals.TryGetValue(listed.Visual, out var templated)) continue;
            var (command, visual) = _client.DressedCompanion(companion.Entity, companion.Speaker.Row, listed, templated) ?? (listed, templated);
            yield return new(companion.Entity, companion.Template, command, visual);
        }
    }

    // ARC-SCRIPT-4864: the visuals of the fallen visitors' bodies drawn now (the canvas lights a moving body by its visual).
    internal readonly Dictionary<AreaVisualKey, AreaVisualRecord> _fallenVisitorVisuals = new();
    /// <summary>ARC-SCRIPT-4864: a dead or knocked-out NPC of another main-map window standing here with a body of its home map's data: its template, and its stand body at the cell the session recorded it on.</summary>
    private sealed record FallenVisitor(string Entity, AreaCompanionTemplate Template, AreaDrawCommand Command, AreaVisualRecord Visual);

    /// <summary>ARC-SCRIPT-4864 (ledger CW10): the templates of the shown map that the companion group does not hold (a dead companion is left out of it) and whose list the inventory host added (<see
    /// cref="AreaInventoryHost.AttachFallenHolders"/>; a companion that died on a map of another number too, ARC-WORLD-5729), each with its body, in the art of what it wears (ARC-RENDER-5716), placed on the cell the session recorded
    /// it on (<see cref="AreaCompanionBodies.PlacedBody"/>).</summary>
    private IEnumerable<FallenVisitor> FallenVisitors(AreaLoadResult area, GameSessionOwner session, AreaInventoryMap shown)
    {
        foreach (var (template, placed) in FallenVisitorsHere(session, shown))
        {
            if (AreaCompanionBodies.PlacedBody(template, area.Plan.Chart, placed, session.QueryNpcOffset(template.Entity)) is not var (listed, templated)) continue;
            var (command, visual) = _client.DressedCompanion(template.Entity, template.Speaker.Row, listed, templated) ?? (listed, templated);
            yield return new(template.Entity, template, command, visual);
        }
    }

    /// <summary>The templates <see cref="FallenVisitors"/> draws, each with the cell the session recorded its body on.</summary>
    internal IEnumerable<(AreaCompanionTemplate Template, CellCoord World)> FallenVisitorsHere(GameSessionOwner session, AreaInventoryMap shown)
    {
        if (_client.InventoryHost is null || _client.CompanionTemplates.Count == 0) yield break;
        foreach (var template in _client.CompanionTemplates)
        {
            var entity = template.Entity;
            if (template.Created || _client.GroupHolds(entity) || AreaUseScriptHost.Destroyed(session, _scene.CurrentMap, entity) || shown.TryGetRow(entity, out _) || _client.InventoryHost.AddedRow(entity) is null) continue;
            if (session.QueryMapChange(new(_scene.CurrentMap), AreaCompanionPlacement.Key(entity)) is not { } value || AreaCompanionPlacement.Decode(value) is not { } placed) continue;
            yield return (template, placed.World);
        }
    }

    /// <summary>ARC-DEV-137: the art the AI host's critter-state goals set for the NPC on the shown map (null without a host on it, or none set).</summary>
    private (int Animation, int Frame)? AiArtOf(int runtimeMap, string entity) => _client.AiHost is { } host && host.Scene.RuntimeMap == runtimeMap ? host.ArtOf(entity) : null;
}
