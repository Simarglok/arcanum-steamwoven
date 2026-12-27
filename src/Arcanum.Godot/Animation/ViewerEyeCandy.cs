using Arcanum.Data.Area;
using Arcanum.Data.Magic;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>What the eye candy asks the client: the casting it belongs to, where the objects stand, and what all drawn parts share. An answer is asked anew each time and never kept.</summary>
internal interface IEyeCandyPort
{
    /// <summary>Whether a map is shown on which spells work.</summary>
    bool SpellMapActive { get; }
    /// <summary>The tables of the spells and of the eye candy; null until they are read.</summary>
    AreaSpellDataLoad? SpellData { get; }
    /// <summary>The cast host of the running game; null while none is built.</summary>
    SessionSpellCaster? SpellCaster { get; }
    /// <summary>The same host, built now if it can be.</summary>
    SessionSpellCaster? SpellCasterNow();
    /// <summary>How many entries of the cast host's log are posted.</summary>
    int SpellLogSeen { get; }
    /// <summary>The map whose objects the cast host names; while there is no host, the shown one.</summary>
    AreaSpellCastMap? SpellCastMap { get; }
    /// <summary>The map the cast host was built with; null without a host.</summary>
    AreaSpellCastMap? CastHostMap { get; }
    /// <summary>The shown map as a cast host would get it.</summary>
    AreaSpellCastMap? ShownCastMapNow();
    /// <summary>An eye candy that a spell run waits for did not play: the run goes on.</summary>
    void EyeCandyNotPlayed(int index, int run, uint play);
    /// <summary>Whether the installation has the sound.</summary>
    bool EyeCandySoundKnown(int id);
    /// <summary>What burns the objects of a game.</summary>
    AreaFireBurner FireBurnerFor(GameSessionOwner session);

    /// <summary>The AI host of the shown map, whose movers know where an NPC stands.</summary>
    AreaAiHost? AreaAiHostNow();
    /// <summary>The bodies of the companions.</summary>
    AreaCompanionGroup? AreaCompanions { get; }
    /// <summary>The hero's cell in world cells.</summary>
    CellCoord? HeroWorldCell();
    /// <summary>The cell where an object of the map stands now.</summary>
    CellCoord? LiveCell(GameSessionOwner owner, AreaObjectRecord row);
    /// <summary>The cell of an object made while playing, on the shown map.</summary>
    CellCoord? CreatedCell(GameSessionOwner owner, string entity);

    /// <summary>What the map is drawn on.</summary>
    TerrainCanvas? Canvas { get; }
    /// <summary>The art that is read after the map: eye candy, thrown and dropped items.</summary>
    AreaExtraArt? ExtraArt();
    /// <summary>The visuals of that art, shared by all who draw it; the eye candy adds its own.</summary>
    Dictionary<AreaVisualKey, AreaVisualRecord> ExtraVisuals { get; }
    /// <summary>What was already said once in the log of art that does not read.</summary>
    HashSet<string> GroundReported { get; }
    /// <summary>The decoded frames of the shown map, with those added after the load.</summary>
    IReadOnlyDictionary<AreaFrameKey, DecodedAreaFrame> AreaFrames();
    /// <summary>All moving bodies of a frame, those of the eye candy among them.</summary>
    IReadOnlyList<AreaDrawCommand>? AreaMovingCommands();
}

// Playing and drawing the eye candy of the area view (ledger EC rows); its light is in ViewerEyeCandyLight.cs. Nothing else in the game writes the state of this class (smoke stages do). It reads what runs now from the scene and asks the client
// through its port; the client's old names for it stand in TerrainViewerEyeCandyPort.cs.
// The casting goal plays the cast entry (6·spell) on the hero and is timed by it (CastEyeCandyAnimation: the release at the timing part's action frame, the end one pace after the step that finds its last frame);
// the release plays the secondary cast entry (6·spell + 4) on the hero and the EyeCandy components of the run play or remove their entries on their targets, each as an overlay goal run of its own (goals 45-48, 58, 59,
// 75, 76, AreaEyeCandyHost). Each part (foreground, background, underlay) is drawn as an extra-art body at its object's tile: the background and the underlay right before the object, the foreground right after it (the
// object's own draw order), additive when translucent, at the art id's scale. A play needs a free slot of each list it places in (7 foreground, 7 background, 4 underlay per object, 0x4CCF70). A lit entry (Illuminate)
// also keeps a live light on its object while its run is shown. The sounds are in ViewerSoundEyeCandy.cs. Not ready: tinting, turning a multi-rotation eye candy to its object's facing, the object's scale, the
// AGoal hover's raised body (the host keeps its offset).
internal sealed partial class ViewerEyeCandy(ViewerScene scene, IEyeCandyPort client)
{
    private readonly ViewerScene _scene = scene;
    private readonly IEyeCandyPort _client = client;

    /// <summary>One cast eye candy shown on an object (the casting goal's own animation): the entry (table index), its art id (frame 0), its parts and its timing. The eye candy of a goal run of its own is
    /// <see cref="ShownOverlay"/> (ARC-DEV-143).</summary>
    internal sealed class ShownEyeCandy
    {
        public required int Sequence { get; init; }
        public required string Object { get; init; }
        public required int Index { get; init; }
        public required int Run { get; init; }
        public required uint Art { get; init; }
        public required EyeCandyParts Parts { get; init; }
        public required CastEyeCandyAnimation Cast { get; init; }
        public bool Shown => !Cast.Ended;
    }

    /// <summary>One part set the draw places: where it came from (a cast's sequence or a run's handle), its owner, entry, art, parts and frames.</summary>
    private readonly record struct EyeCandyDraw(string Label, string Object, int Index, uint Art, EyeCandyParts Parts, int Frame, int BackgroundFrame);

    internal readonly List<ShownEyeCandy> _eyeCandies = [];
    internal Dictionary<AreaObjectKey, AreaDrawCommand> _eyeCandyBodies = [];
    private int _eyeCandySequence;
    // Smoke seam: the entries drawn.
    internal readonly HashSet<int> _eyeCandyDrawnForSelfTest = [];

    internal SpellEyeCandyTable? EyeCandyTable => _client.SpellData?.EyeCandy;

    /// <summary>ARC-SCRIPT-1592: the eye-candy entry of a goal's entry reference (the list and the index in it, <see cref="EyeCandyEntryRef"/>): the spell, script, animation or weapon list; the other lists (combat, trap) are not read yet.</summary>
    internal SpellEyeCandyEntry? EyeCandyEntryOf(int entry) => EyeCandyEntryRef.ListOf(entry) switch
    {
        EyeCandyList.Spell => EyeCandyTable?.At(EyeCandyEntryRef.IndexOf(entry)),
        EyeCandyList.Script => _client.SpellData?.ScriptEyeCandy?.At(EyeCandyEntryRef.IndexOf(entry)),
        // ARC-RENDER-1794: the animation list (0x5DE670), the blood of a hit.
        EyeCandyList.Anim => _client.SpellData?.AnimEyeCandy?.At(EyeCandyEntryRef.IndexOf(entry)),
        // ARC-RENDER-1990: the weapon list (0x5DE610), a weapon's own hit effect.
        EyeCandyList.Weapon => _client.SpellData?.WeaponEyeCandy?.At(EyeCandyEntryRef.IndexOf(entry)),
        EyeCandyList.Trap => _client.SpellData?.TrapEyeCandy?.At(EyeCandyEntryRef.IndexOf(entry)),
        _ => null,
    };
    /// <summary>
    /// ARC-RENDER-2035 (ledger RH10, PF4; the flight start): the steps a flight takes in one tick for <paramref name="weaponPrototype"/>, the prototype number of the flight's weapon (a launcher for a shot, the thrown item for a throw;
    /// null when none, or when it is no weapon object, type 5: the original reads the entry only for a weapon): the <c>Proj Speed:</c> of the weapon list's kind-2 entry (<see cref="WeaponHitEffectRules.Projectile"/>), 4 for none.
    /// </summary>
    internal int WeaponFlightSteps(int? weaponPrototype) =>
        AreaProjectileFlights.FlightSteps(weaponPrototype, _client.SpellData?.WeaponEyeCandy);

    private const int ForegroundSlots = 7, BackgroundSlots = 7, UnderlaySlots = 4;

    /// <summary>Whether the object has a free slot in every list the parts go to (0x4CCF70: a full list places nothing): the cast eye candies and the overlay runs it shows count.</summary>
    private bool EyeCandySlotsFree(string obj, EyeCandyParts parts)
    {
        int Count(Func<EyeCandyParts, bool> part) => _eyeCandies.Count(e => e.Object == obj && e.Shown && part(e.Parts)) + (ShownEyeCandyHost?.Shown().Count(e => e.Owner == obj && part(e.Parts)) ?? 0);
        return (!parts.Foreground || Count(p => p.Foreground) < ForegroundSlots) && (!parts.Background || Count(p => p.Background) < BackgroundSlots)
            && (!parts.Underlay || Count(p => p.Underlay) < UnderlaySlots);
    }

    internal static EyeCandyParts PartsOf(SpellEyeCandyFlags flags) => AreaCastEyeCandy.Parts(flags);

    /// <summary>The clip of an eye-candy part (its ART's frames, action frame and rate); null when the ART does not read.</summary>
    private EyeCandyClip? EyeCandyClipOf(uint art, EyeCandyVariant variant)
    {
        if (_client.ExtraArt() is not { } extra) return null;
        var aid = EyeCandyArt.WithVariant(art, variant);
        var load = extra.Load(aid);
        if (load.Frame is not { } frame)
        {
            if (_client.GroundReported.Add($"eye-candy:{aid}")) GD.Print($"ARC-MAGIC-017 eye-candy-art art=0x{aid:X8} status={load.Status} detail={load.Detail}");
            return null;
        }
        return new(frame.FramesPerGroup, frame.ActionFrame, frame.FramesPerSecond);
    }

    // ARC-DEV-4420: the choice of the clips is the shared AreaCastEyeCandy, the headless quest kit's too.
    private (EyeCandyClip? Timing, EyeCandyClip? Background, EyeCandyClip? Pace) EyeCandyClips(uint art, EyeCandyParts parts) => AreaCastEyeCandy.Clips(art, parts, EyeCandyClipOf);

    /// <summary>The casting goal's eye candy (goal 27, 0x429F00): the cast entry on the hero, which times the release and the end. A spell without one (no art, no part, an ART that does not read, no table) releases at once.</summary>
    internal CastEyeCandyAnimation StartCastEyeCandy(int run, int spell, long now, out CastEyeCandyAnimation probe)
    {
        var entry = EyeCandyTable?.Entry(spell, SpellEyeCandyTable.Cast) ?? SpellEyeCandyEntry.Empty;
        var parts = PartsOf(entry.Flags);
        EyeCandyClip? timing = null, background = null, pace = null;
        if (entry.Art is { } art && parts.Any && EyeCandySlotsFree(SessionSpellCaster.Hero, parts)) (timing, background, pace) = EyeCandyClips(art, parts);
        var animation = new CastEyeCandyAnimation(timing, background, parts.TimesRelease, now, pace);
        // ARC-DEV-183: a second animation of the same clips from 0 ms, for the dry run that gives the table its waits.
        probe = new CastEyeCandyAnimation(timing, background, parts.TimesRelease, 0, pace);
        if (!animation.Immediate && entry.Art is { } shown)
            _eyeCandies.Add(new() { Sequence = ++_eyeCandySequence, Object = SessionSpellCaster.Hero, Index = SpellEyeCandyRules.EntryIndex(spell, SpellEyeCandyRules.Cast),
                Run = run, Art = shown, Parts = parts, Cast = animation });
        GD.Print($"ARC-MAGIC-017 cast-eye-candy run={run} spell={spell} entry={SpellEyeCandyRules.EntryIndex(spell, SpellEyeCandyRules.Cast)}"
            + $" art={(entry.Art is { } a ? $"0x{a:X8}" : "none")} flags={entry.Flags} timing={timing?.ToString() ?? "none"} immediate={animation.Immediate}");
        return animation;
    }

    /// <summary>The casting goal of <paramref name="run"/> is over: its own eye candy goes at once.</summary>
    internal void EndCastEyeCandy(int run) => _eyeCandies.RemoveAll(e => e.Run == run);

    /// <summary>ARC-WORLD-102: an NPC's casting goal's eye candy (the cast entry on the NPC, its own slots), started at 0 ms for the AI host's timing of the goal; null when none plays (no table, art, part or free slot). The goal then holds the entry and the overlay host shows it (ARC-MAGIC-5760).</summary>
    internal CastEyeCandyAnimation? NpcCastEyeCandy(string npc, int spell)
    {
        var entry = EyeCandyTable?.Entry(spell, SpellEyeCandyTable.Cast) ?? SpellEyeCandyEntry.Empty;
        var parts = PartsOf(entry.Flags);
        if (entry.Art is not { } art || !parts.Any || !EyeCandySlotsFree(npc, parts)) return null;
        var (timing, background, pace) = EyeCandyClips(art, parts);
        return new CastEyeCandyAnimation(timing, background, parts.TimesRelease, 0, pace) { Art = art };
    }

    // ARC-DEV-143: the log entries already taken (by reference); a replaced cast host's entries can be flushed twice and an add must not start two runs from one entry.
    private readonly HashSet<SpellCastEvent> _eyeCandyTaken = new(ReferenceEqualityComparer.Instance);
    private readonly KeptWith<GameSessionOwner, AreaEyeCandyHost> _eyeCandyHosts = new();
    internal AreaEyeCandyHost? _eyeCandyHost => _eyeCandyHosts.Last;
    // ARC-MAGIC-1280: the host whose restored lit runs took their slots (once its cast host was the session's).
    private ObjectMark? _eyeCandyAdopted;
    private readonly Dictionary<(uint Art, EyeCandyParts Parts), EyeCandyFacts?> _eyeCandyFacts = [];

    /// <summary>The overlay host as far as it belongs to the shown session; null when there is none or when it still belongs to a replaced session (a quick load, a carried session: its session is disposed, so reading its goals throws). Read-only users go through this; <see cref="EyeCandyHostNow"/> replaces the stale host.</summary>
    internal AreaEyeCandyHost? ShownEyeCandyHost => _eyeCandyHosts.Of(_scene.Session);

    /// <summary>The overlay host of the shown session: a new session (a reload, a carried session) gives up the old host's runs first.</summary>
    internal AreaEyeCandyHost? EyeCandyHostNow()
    {
        if (_scene.Session is not { } session) return null;
        if (_eyeCandyHosts.Of(session) is { } host) return host;
        _eyeCandyHost?.LoseAll();
        _eyeCandyFacts.Clear();
        var made = _eyeCandyHosts.Set(session, new(session, EyeCandyEntryOf, EyeCandyFactsOf, null, owner => _eyeCandies.Where(e => e.Object == owner && e.Shown).Select(e => e.Parts), _client.FireBurnerFor(session), SavedOverlayLightSlots));
        made.SoundKnown = _client.EyeCandySoundKnown;
        // ARC-MAGIC-1280: the overlay runs a load restored (a maintained Illuminate) are the new host's own from its first step: their lights take their slots again.
        made.AdoptRestored();
        return made;
    }

    /// <summary>ARC-MAGIC-1280: the overlay runs of a loaded session are stepped before anything asked for its overlay host (built by the first play), so the goal-step router builds it when it meets one.</summary>
    internal AreaEyeCandyHost? RestoredEyeCandyHost() => _scene.Session is not null ? EyeCandyHostNow() : null;

    /// <summary>ARC-MAGIC-1229: the overlay light slots of an owner's own record that hold a light (bit i for slot i): a lit eye candy takes another, and with all four taken its add refuses (IW2).</summary>
    private int SavedOverlayLightSlots(string owner) =>
        // ARC-MAGIC-1280: the cast map is the loaded session's only once its cast host is built (the goal-step router builds the overlay host first): until then the answer is not known (-1), and the host waits.
        _client.SpellCaster is null || !ReferenceEquals(_client.SpellCaster.Owner, _scene.Session) ? -1 :
        _client.SpellCastMap?.Row(owner) is { } row && _scene.Area?.Lighting?.Local is { } local ? local.OverlaySlotMask(row.Key) : 0;

    /// <summary>The ART facts of an entry's parts for the goals' nodes (the header reads, cached): the timing part's frames and action frame, the background that animates beside a foreground, the pace; null when the art does not read or its rate is 0.</summary>
    private EyeCandyFacts? EyeCandyFactsOf(uint art, EyeCandyParts parts)
    {
        if (_eyeCandyFacts.TryGetValue((art, parts), out var known)) return known;
        var (timing, background, pace) = EyeCandyClips(art, parts);
        EyeCandyFacts? facts = timing is { Frames: > 0 } clip && pace?.PaceMs is { } ms
            ? new(clip.Frames, clip.ActionFrame, ms, background?.Frames ?? 0, parts.TimesRelease, parts.Foreground && !parts.Underlay) : null;
        return _eyeCandyFacts[(art, parts)] = facts;
    }

    /// <summary>An eye candy played by a goal run of its own (ag_eye_candy and its kin): the release's secondary cast entry or an EyeCandy component's, with the component's play flags. Only an animating entry with a foreground or underlay part plays
    /// (0x4CD49D); the run is the add 0x4CCF70 (<see cref="AreaEyeCandyHost.Play"/>).</summary>
    internal void PlayEyeCandy(string obj, int index, int run, uint play = 0, int limit = -1)
    {
        if (EyeCandyHostNow() is not { } host) return;
        var started = host.Play(obj, index, play, run, null, limit);
        if (started) GD.Print($"ARC-MAGIC-017 eye-candy-play object={obj} entry={index} run={run} play=0x{play:X} goal={AiExecutorRules.EyeCandyGoalOf(play)}");
        // ARC-DEV-352 (EC11): a callback-flagged add the run waits for that could not play after all calls back at once.
        else _client.EyeCandyNotPlayed(index, run, play);
    }

    /// <summary>An EyeCandy component's Remove (0x4CD940): the entry's eye candy off the object, this run's only unless no_id.</summary>
    private void RemoveEyeCandy(string obj, int index, int run, bool anyRun)
    {
        var removed = ShownEyeCandyHost?.Remove(obj, index, run, anyRun) ?? 0;
        if (removed > 0) GD.Print($"ARC-MAGIC-017 eye-candy-remove object={obj} entry={index} run={run} removed={removed}");
    }

    /// <summary>The cast host's eye-candy entries (EyeCandy components) as eye candy on their objects, and its AGoal components for the floating goal 44 as hovers.</summary>
    internal void TakeEyeCandyEvent(SpellCastEvent entry)
    {
        if (entry.Object is not { } obj || entry.Kind is not (SpellCastEventKind.EyeCandyAdded or SpellCastEventKind.EyeCandyRemoved or SpellCastEventKind.Hover or SpellCastEventKind.HoverEnded or SpellCastEventKind.HitGore)) return;
        if (_eyeCandyTaken.Count >= 256) _eyeCandyTaken.Clear();
        if (!_eyeCandyTaken.Add(entry)) return;
        switch (entry.Kind)
        {
            case SpellCastEventKind.EyeCandyAdded: PlayEyeCandy(obj, entry.Value, entry.Run, unchecked((uint)entry.Detail)); break;
            // ARC-RENDER-1794: the blood of a hit (0x433020): the animation list's entry on the struck critter, no tag, the add's limit in the detail.
            case SpellCastEventKind.HitGore: PlayEyeCandy(obj, entry.Value, entry.Run, 0, entry.Detail); break;
            case SpellCastEventKind.EyeCandyRemoved: RemoveEyeCandy(obj, entry.Value, entry.Run, (entry.Detail & 0x100) != 0); break;
            case SpellCastEventKind.Hover:
                GD.Print($"ARC-DEV-143 hover-start object={obj} run={entry.Run} started={EyeCandyHostNow()?.StartHover(obj)}");
                break;
            default:
                GD.Print($"ARC-DEV-143 hover-end object={obj} run={entry.Run} ended={EyeCandyHostNow()?.EndHover(obj)}");
                break;
        }
    }

    /// <summary>
    /// The casting goal's own eye candies go, and the drawn parts until the next step draws them again. ARC-MAGIC-5467 (ledger ES10): the overlay runs belong to the session, not to the window or the cast host: they go on across a window move and a
    /// door change, and at a map change the session keeps the travellers' and ends the others; only a replaced session's are given up here.
    /// </summary>
    internal void ClearEyeCandy(string why)
    {
        if (ShownEyeCandyHost is null) _eyeCandyHost?.LoseAll();
        if (_eyeCandies.Count == 0 && _eyeCandyBodies.Count == 0) return;
        GD.Print($"ARC-MAGIC-017 eye-candy-clear count={_eyeCandies.Count} why={why}");
        _eyeCandies.Clear(); _eyeCandyBodies = [];
        _client.Canvas?.SetAreaMovingBodies(_client.AreaMovingCommands());
    }

    /// <summary>ARC-MAGIC-5467: the eye candy entries of the cast host's log nobody posted yet, before the host is replaced or its map left: a spell that ended just then still takes its looping eye candy off (an entry is taken once).</summary>
    internal void TakeUnpostedEyeCandy()
    {
        if (_client.SpellCaster is not { } caster || !ReferenceEquals(caster.Owner, _scene.Session)) return;
        // Only this log's entries can come again.
        _eyeCandyTakenEarly.IntersectWith(caster.Log);
        foreach (var entry in caster.Log.Skip(_client.SpellLogSeen).ToArray())
        {
            if (!_eyeCandyTakenEarly.Add(entry)) continue;
            TakeEyeCandyEvent(entry);
            if (entry.Kind == SpellCastEventKind.Freed) ShownEyeCandyHost?.ForgetRun(entry.Run);
        }
    }

    // ARC-MAGIC-5467: the entries TakeUnpostedEyeCandy took before their post: the post leaves out their eye candy and their freed run (a run started since may hold its slot).
    private readonly HashSet<SpellCastEvent> _eyeCandyTakenEarly = new(ReferenceEqualityComparer.Instance);

    /// <summary>The cast log posts <paramref name="entry"/>: whether <see cref="TakeUnpostedEyeCandy"/> took its eye candy before. The answer is given once: asking takes the mark off.</summary>
    internal bool PostsEyeCandyTakenEarly(SpellCastEvent entry) => _eyeCandyTakenEarly.Remove(entry);

    /// <summary>Per frame: the cast eye candies' own timing steps with their goal; the overlay runs step on the animation clock inside the frame step. Here the ended cast ones go and the parts of both are drawn.</summary>
    internal void ProcessAreaEyeCandy()
    {
        // A loaded casting goal shows its eye candy before anything asked for the overlay host.
        var overlays = (ShownEyeCandyHost ?? (_scene.Session is { } loaded && AreaEyeCandyHost.ShowsCast(loaded) ? EyeCandyHostNow() : null))?.Shown().Any() ?? false;
        if (_eyeCandies.Count == 0 && !overlays) { if (_eyeCandyBodies.Count > 0) { _eyeCandyBodies = []; _client.Canvas?.SetAreaMovingBodies(_client.AreaMovingCommands()); } return; }
        if (!_client.SpellMapActive) { ClearEyeCandy("the map changed"); return; }
        // A quick load replaced the session: its eye candy goes with it.
        // ARC-MAGIC-1280: the overlay runs a load restored are drawn and ended through the loaded session's cast host: it is built now, when none of its own runs would have built it (the first build keeps them, SpellCasterNow).
        if (overlays && (_client.SpellCaster is null || !ReferenceEquals(_client.SpellCaster.Owner, _scene.Session)) && _client.SpellCasterNow() is null) return;
        if (_client.SpellCaster is null || !ReferenceEquals(_client.SpellCaster.Owner, _scene.Session)) { ClearEyeCandy("the session changed"); return; }
        _eyeCandies.RemoveAll(e => !e.Shown);
        // ARC-MAGIC-1280: the cast host is the loaded session's now: the restored lit runs take their overlay slots, in table order.
        if (ShownEyeCandyHost is { } adopting && !ReferenceEquals(_eyeCandyAdopted, ObjectMark.Of(adopting))) { adopting.AdoptRestored(); _eyeCandyAdopted = ObjectMark.Of(adopting); }
        SyncEyeCandyBodies();
    }

    /// <summary>The draw commands of the shown parts: at the object's anchor (<see cref="EyeCandyStand"/>), the background and the underlay ordered right before the object and the foreground right after it
    /// (0x43B390's lists: the object's own place in the upright order — an NPC's T0 body, the hero's placement — one rank below or above); the foreground and background at the art id's draw scale
    /// (0x5A548C; the object's own scale is taken as 100 %), the underlay unscaled; all of a shrunk object at half size (<see cref="AreaBodyStyleRules.ShrinkPart"/>); translucent parts additive and unlit.</summary>
    private void SyncEyeCandyBodies(bool publish = true)
    {
        var bodies = new Dictionary<AreaObjectKey, AreaDrawCommand>();
        if (_scene.Area is { } area && _scene.Session is { } owner && _client.ExtraArt() is { } extra)
        {
            var frames = (AreaFrameOverlay)_client.AreaFrames();
            var draws = _eyeCandies.Select(c => new EyeCandyDraw($"c{c.Sequence}", c.Object, c.Index, c.Art, c.Parts, c.Cast.Frame, c.Cast.BackgroundFrame))
                .Concat((ShownEyeCandyHost?.Shown() ?? []).Select(o => new EyeCandyDraw($"r{o.Handle.Slot}.{o.Handle.RunId}", o.Owner, o.Eye.Entry, o.Eye.Art, o.Parts, o.Eye.Frame, o.Eye.BackgroundFrame)));
            foreach (var shown in draws)
            {
                if (EyeCandyCell(owner, shown.Object) is not { } cell) continue;
                // ARC-RENDER-5382: the parts stand at the body's own anchor (its cell and pixel offsets), so they slide with it and are ordered at its cell.
                var (stand, offsetX, offsetY, rest) = EyeCandyStand(owner, shown.Object, cell);
                var order = EyeCandyOrder(area, shown.Object, stand, rest);
                // The draw reads the object's flags anew for all its parts (0x43B582), so data and spell shrink alike (ARC-RENDER-5832).
                var shrunk = AreaObjectFlags.IsShrunk(_client.SpellCastMap?.Row(shown.Object) is { } row ? AreaObjectFlags.Of(owner, shown.Object, row) : AreaObjectFlags.Of(owner, shown.Object, 0u));
                foreach (var (variant, placed, rank) in new[] { (EyeCandyVariant.Underlay, shown.Parts.Underlay, -2), (EyeCandyVariant.Background, shown.Parts.Background, -1),
                    (EyeCandyVariant.Foreground, shown.Parts.Foreground, 1) })
                {
                    if (!placed) continue;
                    // Animated parts follow the goal; a foreground beside an underlay stays at frame 0 (only the underlay animates).
                    var frame = variant == EyeCandyVariant.Underlay || variant == EyeCandyVariant.Foreground && shown.Parts.AnimatesForeground
                        ? shown.Frame : variant == EyeCandyVariant.Background && shown.Parts.AnimatesBackground
                            ? (shown.Parts.AnimatesForeground ? shown.BackgroundFrame : shown.Frame) : 0;
                    var aid = EyeCandyArt.WithFrame(EyeCandyArt.WithVariant(shown.Art, variant), Math.Clamp(frame, 0, 127));
                    var load = extra.Load(aid);
                    if (load.Frame is not { } art)
                    {
                        if (_client.GroundReported.Add($"eye-candy:{aid}")) GD.Print($"ARC-MAGIC-017 eye-candy-art art=0x{aid:X8} status={load.Status} detail={load.Detail}");
                        continue;
                    }
                    frames.Add(art.Key, art.Frame);
                    _client.ExtraVisuals[art.Visual.Key] = art.Visual;
                    var key = new AreaObjectKey("eye-candy", area.Snapshot.RuntimeMap, AreaSourceKind.Mobile, null, 0, 0,
                        $"{shown.Label}:{(int)variant}", 0);
                    var command = AreaScenePlan.Place(area.Plan.Chart, key, art.Visual, stand.X, stand.Y, flat: false);
                    var percent = variant == EyeCandyVariant.Underlay ? 100 : EyeCandyArt.DrawScales[EyeCandyArt.Scale(aid)];
                    var translucent = EyeCandyArt.Translucent(aid);
                    var at = command.Destination;
                    at = new(at.X + offsetX, at.Y + offsetY, at.Width, at.Height);
                    var anchorX = at.X + art.Visual.HotX; var anchorY = at.Y + art.Visual.HotY;
                    var hot = (X: art.Visual.HotX * percent / 100, Y: art.Visual.HotY * percent / 100);
                    var destination = percent == 100 ? at : new Arcanum.Data.Terrain.TerrainRect(anchorX - hot.X, anchorY - hot.Y,
                        Math.Max(1, art.Visual.Width * percent / 100), Math.Max(1, art.Visual.Height * percent / 100));
                    var part = command with { Destination = destination, Hot = hot, MapX = order.MapX, MapY = order.MapY, SecondRank = order.Second,
                        FirstRank = order.First + rank, Additive = translucent, Unlit = translucent };
                    bodies[key] = shrunk ? AreaBodyStyleRules.ShrinkPart(part, variant == EyeCandyVariant.Underlay, owner.Rules.Magic.ShrunkUnderlayIsCropped) : part;
                    _eyeCandyDrawnForSelfTest.Add(shown.Index);
                }
            }
        }
        if (bodies.Count == 0 && _eyeCandyBodies.Count == 0) return;
        _eyeCandyBodies = bodies;
        if (publish) _client.Canvas?.SetAreaMovingBodies(_client.AreaMovingCommands());
    }

    /// <summary>ARC-RENDER-5421: the eye candy step runs before the hero and the companions take their steps in a frame, so the drawn parts are placed again where those bodies stand when the selection is published
    /// (which gives them to the canvas); without it they trail the body by one frame. Only while the cast host is the shown map's own:
    /// a publication inside a map change gives the parts as they are, and the next eye candy step places or clears them.
    /// ARC-DEV-4355: the parts of a replaced session (a quick load, a new game) are not published at all: neither the overlay host nor the cast host is the shown session's then, and the eye candy step that would clear them waits for a world
    /// frame that steps (none in an unfocused window).</summary>
    internal void FollowEyeCandyBodies()
    {
        if (_eyeCandyBodies.Count > 0 && ShownEyeCandyHost is null && _client.SpellCaster is null) { _eyeCandies.Clear(); _eyeCandyBodies = []; return; }
        if (_eyeCandyBodies.Count > 0 && _client.CastHostMap is { } cast && ReferenceEquals(cast, _client.ShownCastMapNow())) SyncEyeCandyBodies(publish: false);
    }

    /// <summary>
    /// ARC-RENDER-5382 (0x43B390, ledger WO5): the anchor an eye candy shares with its object's body: the cell and the pixel offsets there. A companion's is its pose's (<see cref="AreaCompanionGroup.StandOf"/>), an NPC's the AI
    /// moved its mover's (<see cref="AreaAiMovers.StandOf"/>), both with the map data's offset the body is drawn at; an NPC that never moved has that offset alone, a container, scenery or trap its art offsets
    /// (<see cref="EyeCandyObjectOffset"/>). The hero's is its drawn placement's (ARC-RENDER-5421), whose offsets rank its body too
    /// (<see cref="AreaScenePlan.ActorMarker"/>). <c>Carried</c> is the offset a critter's body
    /// is ranked by away from its map cell (without what a step has left).
    /// </summary>
    private (CellCoord Cell, int X, int Y, (int X, int Y) Carried) EyeCandyStand(GameSessionOwner owner, string obj, CellCoord cell)
    {
        if (obj == SessionSpellCaster.Hero)
        {
            // The placement's cell is the committed one, which HeroWorldCell gives in world cells.
            var placement = _scene.Actor.Placement();
            var (heroX, heroY) = (placement.InstanceOffsetX ?? 0, placement.InstanceOffsetY ?? 0);
            return (cell, heroX, heroY, (heroX, heroY));
        }
        var row = _client.SpellCastMap?.Row(obj);
        var map = row is { Type: 16 } ? AreaBodyStand.MapOffset(row) : (X: 0, Y: 0);
        var ai = _client.AreaAiHostNow() is { } host && ReferenceEquals(host.Session, owner) ? host : null;
        if (AreaBodyStand.Moved(obj, _client.AreaCompanions, ai?.Movers, ai?.NowMs ?? 0) is { } moved)
            return (new CellCoord(checked((int)moved.CellX), checked((int)moved.CellY)), moved.OffsetX, moved.OffsetY, moved.Carried);
        if (row is { Type: 16 } && row.WorldX == cell.X && row.WorldY == cell.Y) return (cell, map.X, map.Y, map);
        var (x, y) = EyeCandyObjectOffset(obj, cell) ?? (0, 0);
        return (cell, x, y, (0, 0));
    }

    /// <summary>
    /// ARC-RENDER-4881 (EC9 for map rows): an eye candy sits at its object's own art offsets (slots 2 and 3), as the body does. Only a static container, scenery or trap row standing on its map cell is moved by them (a critter's
    /// are in <see cref="EyeCandyStand"/>); null otherwise.
    /// </summary>
    private (int X, int Y)? EyeCandyObjectOffset(string obj, CellCoord cell)
    {
        if (obj == SessionSpellCaster.Hero || _client.SpellCastMap?.Row(obj) is not { Type: 2 or 3 or 17 } row || row.WorldX != cell.X || row.WorldY != cell.Y) return null;
        long Field(int slot) => row.EffectiveFields.FirstOrDefault(f => f.Slot == slot && f.Presence == AreaPresence.Value)?.Number ?? 0;
        return (checked((int)Field(2)), checked((int)Field(3)));
    }

    /// <summary>The object's place in the upright order: an NPC's T0 body (its own offset ranks) while it stands at its map cell,
    /// else the cell with the ranks of the offset a walk still carries (<paramref name="rest"/>; for the hero the step's own offset).</summary>
    private (int MapX, int MapY, int First, int Second) EyeCandyOrder(AreaLoadResult area, string obj, CellCoord cell, (int X, int Y) rest)
    {
        if (obj != SessionSpellCaster.Hero && _client.SpellCastMap?.Row(obj) is { } row && row.WorldX == cell.X && row.WorldY == cell.Y
            && area.Plan.Commands.FirstOrDefault(c => c.Identity == row.Key && (c.Phase == 4 || row.Type is 2 or 3 or 17)) is { } body)
        {
            // ARC-RENDER-5144: an NPC that walked back to its map cell ranks without the map's pixel offset, so its parts do too.
            if (_client.AreaAiHostNow() is { } ai && ReferenceEquals(ai.Session, _scene.Session) && ai.Movers.Of(obj) is { } mover && mover.RestPixels(ai.NowMs) is var left && left != mover.MapOffset)
            {
                var (first, second) = AreaScenePlan.SameCellRanks(left.X, left.Y);
                return (body.MapX, body.MapY, first, second);
            }
            return (body.MapX, body.MapY, body.FirstRank, body.SecondRank);
        }
        var ranks = AreaScenePlan.SameCellRanks(rest.X, rest.Y);
        return (cell.X, cell.Y, ranks.First, ranks.Second);
    }

    /// <summary>
    /// ARC-RENDER-1990, ARC-RENDER-2011 (the weapon effect's add): an entry of the weapon list added to <paramref name="owner"/> (the victim of a hit, the attacker of a begin or a swing), its art turned to <paramref name="rotation"/> (the attacker's
    /// facing). The entry's sound is the host's (<see cref="TerrainViewerApp.ProcessEyeCandySounds"/>): at the run's begin, or at once for an entry with no art; a refused add (no place, a duplicate past the limit) sounds nothing.
    /// True when a run holds the eye candy now.
    /// </summary>
    internal bool WeaponEyeCandyAddNow(string owner, int entry, int limit, int rotation) => EyeCandyHostNow()?.Play(owner, entry, 0, -1, null, limit, rotation) ?? false;

    /// <summary>Where an eye candy's object stands: the hero at its committed cell, an NPC or companion at its live cell.</summary>
    internal CellCoord? EyeCandyCell(GameSessionOwner owner, string obj)
    {
        if (obj == SessionSpellCaster.Hero) return _client.HeroWorldCell();
        // ARC-DEV-352: a summoned object (the flash) at its cell.
        if (_client.CreatedCell(owner, obj) is { } created) return created;
        // ARC-SCRIPT-1829: a created critter (where its mover stands, else its created cell) and an item lying on the shown map (made, created or dropped: the placed item's cell); an item nobody has put on the ground has no place to draw.
        if (CreatedCritterCell(owner, obj) is { } critter) return critter;
        if (_client.SpellCastMap?.Row(obj) is { } row) return row.Type is >= 5 and <= 14 ? GroundItemEyeCandyCell(owner, obj, row) : _client.LiveCell(owner, row);
        if (owner.QueryPlacedItems().FirstOrDefault(i => i.Entity == obj && i.Map == new SessionMapId(_scene.CurrentMap)) is { } item) return item.Cell;
        // A junk pile the session made, and an item on the ground that is neither a row here nor a placed one (ARC-MAGIC-5837).
        return _client.SpellCastMap?.Object(obj) is { } lying ? new CellCoord(checked((int)lying.Location.X), checked((int)lying.Location.Y)) : null;
    }

    private (ObjectMark Session, long Revision, long Seeds, int Map, IReadOnlyDictionary<string, SessionGroundItem>? Ground)? _eyeCandyGround;

    /// <summary>
    /// ARC-SCRIPT-2020: where a map item row's script eye candy is anchored. The original anchors the effect on the object itself, so an item shows it only where it is drawn: the cell the ground inventory gives now (the map row's cell
    /// while it lies there, the placed cell after a drop, a throw or a push), none when the item is carried (taken by the hero, held by an NPC, in a container or a junk pile), destroyed or switched off. A map with no inventory seed keeps
    /// the row's own cell (nothing can have moved or taken its items).
    /// </summary>
    private CellCoord? GroundItemEyeCandyCell(GameSessionOwner owner, string obj, AreaObjectRecord row)
    {
        var stamp = (Session: ObjectMark.Of(owner), owner.Version.Revision, owner.QueryInventorySeedGeneration(), _scene.CurrentMap);
        if (_eyeCandyGround is not { } known || known.Session != stamp.Session || known.Revision != stamp.Revision || known.Seeds != stamp.Item3 || known.Map != stamp.CurrentMap)
            _eyeCandyGround = known = (stamp.Session, stamp.Revision, stamp.Item3, _scene.CurrentMap, owner.QueryMapInventory(new SessionMapId(_scene.CurrentMap))?.Ground.GroupBy(g => g.Item.Entity).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal));
        if (known.Ground is not { } ground) return _client.LiveCell(owner, row);
        if (!ground.TryGetValue(obj, out var lying) || owner.QueryItemOff(new SessionMapId(_scene.CurrentMap), obj, lying.Item.Facts.OffInData)) return null;
        return lying.Cell;
    }

    /// <summary>ARC-SCRIPT-1829: the cell of a critter the session created on the shown map (a summoned or generated one), where the AI has moved it, else where it was made; null for another kind, another map or one that is gone.</summary>
    private CellCoord? CreatedCritterCell(GameSessionOwner owner, string entity)
    {
        if (SessionCreatedObject.KindOf(entity) is not SessionCreatedKind.Critter || owner.QueryCreatedObject(entity) is not { } made || made.Map != new SessionMapId(_scene.CurrentMap)) return null;
        if (_client.AreaAiHostNow() is { } ai && ReferenceEquals(ai.Session, owner) && ai.Movers.Of(entity) is { } mover) return new(checked((int)mover.Cell.X), checked((int)mover.Cell.Y));
        return made.Cell;
    }
}
