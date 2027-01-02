using Arcanum.Data.Area;
using Arcanum.Data.Lighting;
using Arcanum.Data.Terrain;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Clock;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-RENDER-010: day/night in crash-site-area; the diagnostic palette can switch the ambient
// multiplier off to show unlit source pixels. The active sector follows the actor's committed cell.
// ARC-WORLD-010: the clock is the game session's. It flows by itself each frame (the world runtime's FrameStep over the session's frame, MIG12 S4: 8x
// admitted host time), holds a Menu pause only while the Esc menu is open (the palette and a dialog do not pause it, ARC-DEV-126), and the palette's
// "+1 hour" is an explicit wait on top of the flow. Automated runs (self-test, native smoke)
// get no live flow; they drive the same tick with literal host times.
// ARC-RENDER-012: each map (exterior, cave) brings its own ambient source and stationary lights; a transfer
// or a quick load across maps rebinds them on the same session clock.
public partial class TerrainViewerApp
{
    private protected AreaAmbientDriver? _areaAmbient;
    // ARC-WORLD-039: the event world the clock's pump asks; it reads the viewer's current combat and conversation hosts.
    private protected AreaEventWorld? _areaEventWorld;
    // ARC-WORLD-092: its AI ticks run through the shown map's AI host; ARC-WORLD-096: its restock events through the restock host.
    private protected AreaEventWorld AreaEvents => _areaEventWorld ??= new AreaEventWorld(() => _combatHost, () => _conversationHost, AdmitCallAttachee,
        () => LootWindowOnContainer, () => _aiHost is { } ai && ReferenceEquals(ai.Session, _areaSession) ? ai : null,
        () => _combatHost is not null && _worldActor.Session is AreaGridSession ? AreaCombatWorldNow() : null, RestockHostNow, EncounterHostNow, () => _readingData?.Data?.Texts,
        // ARC-MAGIC-1684: an NPC's best-items wield (its regeneration, the AI gate's re-wield) runs its items' move scripts through the shown map's item script host.
        () => _areaSession is { } session ? _inventoryHost?.ItemScripts(session) : null,
        // The talk a deferred call's run asks for (TT20): its start is tested at once, as the original's inside the run; its window opens at the next safe point.
        callDialog: talk => DialogFlow.AskTalk(talk),
        // ARC-SCRIPT-4203: a decayed body's destroy script, through the shown map's use-script host; the frame shows the kept run (ShowDestroyPointRuns).
        bodyMayDestroy: (map, entity) => map.RuntimeMap != CurrentAreaMap || _readyArea is not { } area || UseScriptHost(area.Snapshot) is not { } host || host.DestroyPointAllows(entity));

    // MIG12 S8: the host of the real-time steps the frame step hands out (the world-map journey's travel step, the turn-based event, ARC-COMBAT-3979: the timed random fidget).
    private AreaRealStepHost? _realStepHost;
    private AreaRealStepHost RealStepHost => _realStepHost ??= new AreaRealStepHost(RunWorldMapStep, RunTurnBasedStepEvent, RunTimedFidgetStep);

    private void StartAreaAmbient(AreaLoadResult area)
    {
        StopAreaAmbient();
        if (area.Lighting is not { } lighting || _areaSession is null) return;
        _areaAmbient = AreaAmbientDriver.Create(lighting.Source, _areaSession, ActiveAreaSector(), AreaEvents, SpellCasterForEvents, PingNpcChangeOfPlace);
        BindFrameParticipants(_areaAmbient);
        ResetLightAnimation(); ResetCarriedLight();
        PushAreaAmbient(); BindAreaAmbientPalette();
        GD.Print("ARC-RENDER-010 lighting-ready " + AreaAmbientReceipt());
    }

    // ARC-WORLD-011 quick load replaced the session: the day/night driver binds to the loaded clock (its time,
    // pause and the lighting it carries) and keeps the viewer's lighting toggle. The sector is the last selected
    // one until the host re-applies for the loaded actor (FollowAreaAmbient after the actor is placed).
    private void RebindAreaAmbient(GameSessionOwner session)
    {
        if (_areaAmbient is not { } previous || (_exteriorArea ?? _readyArea)?.Lighting is not { } lighting) return;
        // The source of the map shown so far (the exterior's or, after ARC-RENDER-012, the cave's); the map of the
        // loaded actor is bound once it is placed (RebindAreaMapAmbient).
        _areaAmbient = AreaAmbientDriver.Create(previous.Source, session, previous.Selection.Sector, AreaEvents, SpellCasterForEvents, PingNpcChangeOfPlace);
        BindFrameParticipants(_areaAmbient);
        _areaAmbient.Enabled = previous.Enabled;
        ResetLightAnimation(); ResetCarriedLight();
        PushAreaAmbient(); BindAreaAmbientPalette();
        GD.Print("ARC-WORLD-010 clock-rebound " + AreaAmbientReceipt());
    }

    // ARC-DEV-125 (MIG12 S6): the viewer's frame participant, registered on the driver's frame step (it runs after the event passes of
    // every frame): it carries the frame's clocks to the systems that read time between frames. ARC-DEV-124 (MIG12 S5): the AI host is the
    // other one, and every frame step opens with the NPCs' change-of-place ping (TM12, the placePing given to the driver).
    private void BindFrameParticipants(AreaAmbientDriver driver) => BindFrameParticipants(driver.Frame);

    private void BindFrameParticipants(FrameStep frame)
    {
        _frameTap = new FrameClockTap();
        frame.Register(_frameTap);
        frame.Register(AiFrameParticipant);
        // MIG12 S8: the host of the real-time steps, the same one for a lit map's driver and an unlit map's.
        frame.RealSteps = RealStepHost;
        // ARC-DEV-134 (MIG13 S4): the goal runs' steps go to the shown map's AI host; ARC-DEV-138 (MIG13 S7): the doors' runs to the shown map's door host.
        frame.GoalSteps = GoalStepRouter;
    }

    private void StopAreaAmbient()
    {
        _areaAmbient = null; _frameTap = null; _cellLights = null;
        _canvas?.SetAreaAmbient(null); BindAreaAmbientPalette();
    }

    // The sector the lighting follows: the actor's, on the shown map (each map has its own source).
    private protected long AmbientSector() => ActiveAreaSector();

    // The sector under the actor's committed cell on the shown map's own chart (the exterior spawn
    // before the first session exists).
    private protected long ActiveAreaSector()
    {
        var cell = _worldActor.Session is AreaGridSession session ? session.Chart.ToWorld(session.State.CommittedCell)
            : _readyArea is { } area ? area.Plan.Chart.ToWorld(area.Plan.Chart.Spawn) : AreaGridSession.Cell(AreaGridSession.Spawn);
        return AreaAmbientDriver.SectorOf(cell.X, cell.Y);
    }

    // ARC-RENDER-031: animation time of the lights since the map's lighting bound (ledger LT3, LT6: the original starts a
    // light's animation when the light enters its sector list at load). ARC-DEV-125: it is the frame clocks' world milliseconds since
    // the frame in which it bound, so it stands still while the game pauses, is cut with a long frame like every animation and is not
    // moved by a jump (a world-map step or a round's second does not run the lights for minutes).
    private protected double _lightAnimationMs;
    private protected string? _lightAnimationKey;
    private long? _lightAnimationBaseMs;

    private void ResetLightAnimation() { _lightAnimationMs = 0; _lightAnimationKey = null; _lightAnimationBaseMs = null; }

    // The hour's form posed at the animation time (AtHour first: a posed view keeps no day form). Pure: the draw-time
    // companion delegate calls it too.
    private protected AreaLocalLighting? LightsNow(AreaLocalLighting? local, AreaAmbientDriver driver) =>
        SceneryLit(local)?.AtHour(driver.Selection.Hour).AtAnimation((long)_lightAnimationMs);

    // ARC-SCRIPT-2585 (ledger OT10): a scenery a script's toggle state (56) switched off or on keeps its lights in step with the flag. The sceneries' states are the session's
    // (AreaObjectTargets.SceneryOffStates, one dictionary while nothing changes); the lighting made of them is kept per loaded lighting and per states, so a draw costs two reference tests.
    private static readonly IReadOnlyDictionary<AreaObjectKey, bool> NoSceneryStates = new Dictionary<AreaObjectKey, bool>();
    private IReadOnlyDictionary<AreaObjectKey, bool> _sceneryStatesPushed = NoSceneryStates;
    private (AreaLocalLighting Basis, IReadOnlyDictionary<AreaObjectKey, bool> States, AreaLocalLighting Result)? _sceneryLit;

    private IReadOnlyDictionary<AreaObjectKey, bool> SceneryLightStates() =>
        _areaSession is { } session && ObjectTargets() is { } targets && targets.SceneryOffStates(session) is { Count: > 0 } states ? states : NoSceneryStates;

    private AreaLocalLighting? SceneryLit(AreaLocalLighting? local)
    {
        if (local is null) return null;
        var states = SceneryLightStates();
        if (states.Count == 0) return local;
        if (_sceneryLit is { } known && ReferenceEquals(known.Basis, local) && ReferenceEquals(known.States, states)) return known.Result;
        var result = local.WithObjectsOff(states);
        _sceneryLit = (local, states, result);
        return result;
    }

    /// <summary>Per frame, after the clock's frame: the animation time follows the frame clocks (<see cref="FrameClockTap"/>); a light
    /// that changed its frame or offsets pushes a new view.</summary>
    private void TickLightAnimation()
    {
        // Automated runs drive the animation time themselves, as they drive the clock (TickAreaClock).
        if (SelfTestBootstrap || _nativeSmoke) return;
        // ARC-RENDER-3126: with the timing probe on, one line a second (fps, the animated lights' pushes, the canvas's view rebuilds); one flag test otherwise.
        if (PerfProbe.Enabled) LightAnimationProbe.Shared.Frame(System.Diagnostics.Stopwatch.GetTimestamp(), Engine.GetFramesPerSecond(), _readyArea?.Lighting?.Local?.Field.Animated.Count ?? 0);
        if (_areaAmbient is not { } driver || _readyArea?.Lighting?.Local is not { } local || local.Field.Animated.Count == 0) return;
        if (_frameTap?.Clocks is not { } clocks) return;
        _lightAnimationMs = clocks.WorldMs - (_lightAnimationBaseMs ??= clocks.WorldMs);
        // With the lighting toggled off nothing is drawn lit; the time still runs.
        if (!driver.Enabled) return;
        // ARC_LIGHT_ANIM=0 (ARC-RENDER-3126, diagnostic only): the animation time runs but no new pose is pushed.
        if (LightAnimationProbe.Disabled) return;
        var key = local.AtHour(driver.Selection.Hour).AnimationKey((long)_lightAnimationMs);
        if (key == _lightAnimationKey) return;
        _lightAnimationKey = key;
        if (_restDark) return; // SWB11: the light is held during a rest; the stop applies it
        if (!PerfProbe.Enabled) { PushAreaAmbient(); return; }
        var (started, allocated) = (System.Diagnostics.Stopwatch.GetTimestamp(), GC.GetAllocatedBytesForCurrentThread());
        PushAreaAmbient();
        LightAnimationProbe.Shared.Push(System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds, GC.GetAllocatedBytesForCurrentThread() - allocated);
    }

    private void TickAreaClock()
    {
        if (SelfTestBootstrap || _nativeSmoke) return;
        TickAreaClock((long)Time.GetTicksMsec());
    }

    // ARC-DEV-124 (MIG12 S5): the frame source of a scene with a session and no ambient driver (a map drawn unlit, or a lit map whose driver was stopped by an
    // unlit one and not rebound); it is bound to one session and map (a window move of the same map keeps it, as it keeps a lit map's driver), and the game does not depend on the lighting: the clocks, the event passes,
    // the real-time steps and the AI run on it all the same.
    private (int Map, FrameClockTap? Tap)? _unlitFrame;
    private readonly KeptWith<GameSessionOwner, AreaFrameDriver> _unlitDriver = new();

    // The unlit driver's frame step is gone with it, and so is its own tap (a stale tap would hold the world time still); a tap a lit driver has bound since stays.
    private void DropUnlitFrame()
    {
        if (_unlitFrame is not { } held) return;
        _unlitFrame = null;
        if (ReferenceEquals(_frameTap, held.Tap)) _frameTap = null;
    }

    // Whether a frame step moves this scene's session clock: a lit map's ambient driver, or the frame driver of a session without one
    // (MIG12 S8's real-time steps, the world-map journey and the turn-based event, run in it either way).
    private bool HasFrameSource => _areaAmbient is not null || _areaSession is not null;

    private void TickUnlitFrame(long hostMilliseconds)
    {
        if (_areaSession is not { } session) { DropUnlitFrame(); return; }
        if (_unlitFrame is not { } held || _unlitDriver.Of(session) is not { } driver || held.Map != CurrentAreaMap)
        {
            DropUnlitFrame();
            // A new driver's first frame admits nothing, as an ambient driver's does on a new scene.
            driver = _unlitDriver.Set(session, AreaFrameDriver.Create(session, AreaEvents, SpellCasterForEvents, PingNpcChangeOfPlace));
            BindFrameParticipants(driver.Frame);
            _unlitFrame = (CurrentAreaMap, _frameTap);
        }
        driver.Tick(hostMilliseconds, WorldPause, WorldFrozenFrame);
        LogAreaEvents(driver.Frame);
    }

    // One production tick at the given host time; the frame loop passes the monotonic engine clock. The order is AreaClockOrder's (ARC-DEV-4424).
    private protected void TickAreaClock(long hostMilliseconds)
    {
        _clockHostMs = hostMilliseconds;
        AreaClockOrder.Tick(_clockLive ??= new ClockLive(this), hostMilliseconds);
    }

    private ClockLive? _clockLive;

    private sealed class ClockLive(TerrainViewerApp app) : IAreaClockLive
    {
        // The driver the frame ticked: the events are its own, whatever the tick did to the shown map's.
        private AreaAmbientDriver? _ticked;
        public object? Ambient => app._areaAmbient;
        public bool MenuPaused => app._areaAmbient!.MenuPaused;
        public bool RestDark => app._restDark;
        public void TickRest(long hostMs) => app.TickSleep(hostMs);
        public void HandleEncounters(long hostMs) => app.HandleEncounterNotices(hostMs);
        public void TickUnlit(long hostMs) => app.TickUnlitFrame(hostMs);
        public void DropUnlit() => app.DropUnlitFrame();
        public bool TickAmbient(long hostMs) => (_ticked = app._areaAmbient!).Tick(hostMs, app.WorldPause, app.AmbientSector(), app.WorldFrozenFrame);
        public void LogEvents()
        {
            app.LogAreaEvents(_ticked!);
            _ticked = null; // a kept driver would hold a retired map's session
        }
        public void PushLight() => app.PushAreaAmbient();

        public void BindPalette()
        {
            app.BindAreaAmbientPalette();
            GD.Print("ARC-WORLD-010 clock " + app.AreaAmbientReceipt());
        }
    }

    // FR-LIGHT-007: re-select when the actor commits into another sector, at the same hour.
    private void FollowAreaAmbient()
    {
        if (_areaAmbient is null) return;
        if (_areaAmbient.Apply(ActiveAreaSector())) { PushAreaAmbient(); GD.Print("ARC-RENDER-010 lighting-sector " + AreaAmbientReceipt()); }
    }

    // ARC-RENDER-012: a map transfer (or a quick load onto the other map) switches to the shown map's ambient
    // source and lights on the same clock (the cave has its own map default scheme and stationary lights).
    private void RebindAreaMapAmbient()
    {
        if (_areaAmbient is null) return;
        // A map without lighting inputs is drawn unlit; the driver never stays bound to the other map.
        if (_readyArea?.Lighting is not { } lighting) { StopAreaAmbient(); GD.Print("ARC-RENDER-012 lighting-map none (unlit)"); return; }
        _areaAmbient.Rebind(lighting.Source, ActiveAreaSector());
        ResetLightAnimation(); _cellLights = null;
        PushAreaAmbient(); BindAreaAmbientPalette();
        GD.Print("ARC-RENDER-012 lighting-map " + AreaAmbientReceipt());
    }

    // Off sends no ambient at all (identical white pixels), so unlit views keep terrain chunks
    // even where a chunk mixes indoor and outdoor tiles. Local lights are part of the lit view only.
    private protected void PushAreaAmbient() { PushRelightMapLights(); PushAreaAmbientView(); }

    // ARC-RES-1978: the map's stationary lights of the shown hour, for the relit look (read only; nothing is drawn from it while that look is off).
    private void PushRelightMapLights()
    {
        if (!AreaRelight.Active) return;
        AreaRelight.ClearMapLights();
        if (_areaAmbient is { Enabled: true } driver && _readyArea?.Lighting is { } lighting && LightsNow(lighting.Local, driver) is { } now)
        {
            // ARC-RENDER-3127: filled light by light (no sequence built per push).
            var placements = now.PosedPlacements;
            for (var index = 0; index < placements.Count; index++)
                if (AreaRelight.FromPlacement(placements[index].Light, placements[index].Rect, driver.Effective) is { } mapLight) AreaRelight.AddMapLight(mapLight);
        }
    }

    private void PushAreaAmbientView() => _canvas?.SetAreaAmbient(_areaAmbient is { Enabled: true } driver && _readyArea?.Lighting is { } lighting
        ? new AreaAmbientView(driver.Effective, lighting.Channels)
        {
            // ARC-RENDER-030: the hour picks the night or the day form of the object lights; ARC-RENDER-031: the animated
            // lights stand where the animation time puts them.
            Local = LightsNow(lighting.Local, driver)?.View(_readyArea.Plan, lighting.Channels, driver.Effective),
            // ARC-WORLD-017: companion bodies are lit where they stand on the shown map, by their own visual. One
            // delegate reads the current pair and map at draw time, so equal views stay equal.
            // ARC-DEV-335: with the hero's carried light the canvas hands in the lighting that has it (the map's own otherwise).
            Moving = _companionLight ??= (command, carried) => _areaAmbient is { Enabled: true } current && _readyArea?.Lighting is { } shown
                ? _areaCompanions?.Light(command, current.Effective, carried ?? LightsNow(shown.Local, current))
                    // ARC-RENDER-033: a body drawn from extra art is lit where it lies, by its own art.
                    ?? GroundLight(command, current.Effective, carried ?? LightsNow(shown.Local, current))
                    // ARC-RENDER-4188: an NPC the AI walked is lit where it stands now, not by the cell of its T0 body (a map's cached body colour).
                    ?? WalkedNpcLight(command, current.Effective, carried ?? LightsNow(shown.Local, current), shown.Channels) : null,
        } : null);
    private Func<AreaDrawCommand, AreaLocalLighting?, AreaLitColors?>? _companionLight;

    // ARC-RENDER-4188: the map's cached body colour is sampled at each NPC's T0 cell, so an NPC that walked out of a house (an indoor-class tile) into the open kept the
    // indoor colour. A walked NPC (a moving command of an NPC row, only read when the view is rebuilt) takes the colour at its present cell, by the same rule.
    private AreaLitColors? WalkedNpcLight(AreaDrawCommand command, AmbientPair pair, AreaLocalLighting? local, IReadOnlyDictionary<AreaVisualKey, AreaAmbientChannel> channels)
    {
        if (local is null || command.Identity is not { } key || !channels.TryGetValue(command.Visual, out var channel)) return null;
        if (HoverIndex() is not { } index || !index.Contains(key) || index.Row(key).Type != AreaHoverIndex.NpcType) return null;
        return local.Body(command, command.Unlit ? AreaAmbientChannel.Unlit : channel, pair);
    }

    // ARC-DEV-335 (V7d, ledger EQ12, LT12): the hero's carried light. Each frame the session's worn light is read; what the canvas draws
    // changes only with it, with the shown map's lighting and with the lighting toggle. The light follows the hero because the canvas makes
    // the lighting from the hero's placement at every submission.
    // ARC-MAGIC-1229: a signature of the live eye candy lights is part of the key, so a glow that starts or ends hands the canvas a source that has it or not.
    private protected (CarriedLightSize Size, AreaLightingPlan? Lighting, bool Lit, int EyeCandy, int Npcs, IReadOnlySet<AreaObjectKey> Dark)? _carriedKey;

    // ARC-RENDER-5680: a map's start and a load make every object's colour anew.
    private void ResetCarriedLight() { _carriedKey = null; _cellLights = null; _canvas?._areaHeldLight.Clear(); }

    // ARC-MAGIC-1561 (ledger RM3c, IE5): the carried light of an NPC whose worn items the session recalculated (its best-items wield, a magick or tech point write): the size the recalculation
    // 0x467E80 gives (None: no light), at the NPC's T0 cell with the offsets of its row, where the AI host's step or the companion group stands it elsewhere. Read again when the session changes.
    // ARC-RENDER-5731: the companions carried here are asked too (their list lies on their home map's seed); a group built again or a list attached moves no revision, so both are part of what was read.
    // ARC-RENDER-5795: Lies: the body of a companion that died away from its home map, which neither the scene nor the group lists: the light stands where the body lies, no pose moves it.
    private readonly record struct NpcCarried(CarriedLightSize Size, long X, long Y, int OffsetX, int OffsetY, bool Lies = false);

    private (ObjectMark? Session, ObjectMark Host, ObjectMark Scene, ObjectMark Npcs, GameSessionVersion Version, ObjectMark? Group, long Seeds, int Outside)? _npcLightRead;
    private IReadOnlyDictionary<AreaObjectKey, NpcCarried> _npcLights = new Dictionary<AreaObjectKey, NpcCarried>();
    private int _npcLightsKey;
    // ARC-RENDER-5795: the saved primary lights of the companions that no light of the shown map's plan is for (their home map's plan has it) and whose worn items the session never recalculated, with whether it lies dead; and those of the critters the session created here, which no plan has (ARC-RENDER-5857).
    private IReadOnlyList<(ObjectLight Light, bool Lies)> _visitorLights = [];

    // The window's own creatures that were destroyed or switched off in play: their saved lights are out.
    private readonly AreaDarkCreatures _darkCreatures = new();
    private IReadOnlySet<AreaObjectKey> DarkCreatures(AreaLocalLighting? local) => _darkCreatures.Of(_areaSession, ObjectTargets(), local?.CritterLights ?? []);

    private (IReadOnlyDictionary<AreaObjectKey, NpcCarried> Lights, int Key) NpcCarriedLights()
    {
        if (_areaSession is not { } session || _aiHost is not { } ai || !ReferenceEquals(ai.Session, session)) { _npcLightRead = null; _visitorLights = []; return (_npcLights = new Dictionary<AreaObjectKey, NpcCarried>(), _npcLightsKey = 0); }
        var read = (ObjectMark.Of(session), ObjectMark.Of(ai), ObjectMark.Of(ai.Scene), ObjectMark.Of(ai.Scene.Npcs), session.Version, ObjectMark.Of(_areaCompanions), session.QueryInventorySeedGeneration(), _bodies.OutsideCount);
        if (_npcLightRead is { } known && ReferenceEquals(known.Session, read.Item1) && ReferenceEquals(known.Host, read.Item2) && ReferenceEquals(known.Scene, read.Item3) && ReferenceEquals(known.Npcs, read.Item4) && known.Version == read.Item5
            && ReferenceEquals(known.Group, read.Item6) && known.Seeds == read.Item7 && known.Outside == read.Item8) return (_npcLights, _npcLightsKey);
        var npcs = AreaCompanionGroup.WithCarried(ai.Scene.Npcs, _areaCompanions);
        // The restock host still loading: nothing is known, nothing is kept (the saved lights stand) and the next frame asks again.
        var fallen = _inventoryHost?.FallenStands(session, CurrentAreaMap) ?? [];
        var found = AreaEvents.NpcLights(npcs.Select(npc => npc.Entity).Concat(fallen.Select(body => body.Npc.Entity)));
        if (found is null) { _npcLightRead = null; _visitorLights = []; return (_npcLights = new Dictionary<AreaObjectKey, NpcCarried>(), _npcLightsKey = 0); }
        _npcLightRead = read;
        var (guests, dark) = AreaOutsideLights.Part(ai.Scene.Npcs, _bodies.OutsideRows, _areaCompanions, ai.Gone);
        var targets = ObjectTargets();
        var lights = new Dictionary<AreaObjectKey, NpcCarried>();
        var hash = new HashCode();
        foreach (var npc in npcs)
        {
            if (!found.TryGetValue(npc.Entity, out var size) || dark.Contains(npc.Entity)) continue;
            // One of the window's own rows the session took away has no recalculated light either; a companion from another map is asked by its entity.
            if (targets?.CreatureLightOut(session, npc.Row.Key) ?? ai.Gone(npc.Entity)) continue;
            var (offsetX, offsetY) = npc.MapOffset;
            lights[npc.Row.Key] = new(size, npc.Origin.X, npc.Origin.Y, offsetX, offsetY);
        }
        foreach (var (npc, offsetX, offsetY) in fallen)
            if (found.TryGetValue(npc.Entity, out var size)) lights.TryAdd(npc.Row.Key, new(size, npc.Origin.X, npc.Origin.Y, offsetX, offsetY, Lies: true));
        var saved = AreaCritterLights.Visitors(ai.Scene.Npcs, npcs, fallen, ai.CreatedLit(), found.Keys, guests);
        _visitorLights = saved;
        // The canvas keeps the source it was given with these places: a companion that dies, is raised or whose body is pulled is another key.
        foreach (var (key, carried) in lights) { hash.Add(key); hash.Add(carried); }
        foreach (var one in saved) hash.Add(one);
        _npcLights = lights;
        _npcLightsKey = lights.Count == 0 && saved.Count == 0 ? 0 : hash.ToHashCode() | 1;
        return (_npcLights, _npcLightsKey);
    }

    private static CarriedLightSize CarriedSize(Arcanum.Simulation.Combat.LightEmission size) => size switch
    {
        Arcanum.Simulation.Combat.LightEmission.Small => CarriedLightSize.Small,
        Arcanum.Simulation.Combat.LightEmission.Medium => CarriedLightSize.Medium,
        Arcanum.Simulation.Combat.LightEmission.Large => CarriedLightSize.Large,
        Arcanum.Simulation.Combat.LightEmission.ExtraLarge => CarriedLightSize.ExtraLarge,
        _ => CarriedLightSize.None,
    };

    /// <summary>The size of the hero's carried light now (None without a session or a hero).</summary>
    private CarriedLightSize HeroCarriedSize() => _areaSession is { } session ? CarriedSize(session.QueryHeroLight()) : CarriedLightSize.None;

    /// <summary>
    /// ARC-WORLD-1149 (FR-LIGHT-011, ledger LL1–LL3): the light level 0..254 a light-aware check reads for something at the world cell
    /// (<see cref="AreaLocalLighting.LightLevel"/>): the shown map's ambient for the game hour, its sector lights as posed now and the lights
    /// the creatures carry (the hero's worn light, the NPCs' and companions'), whatever the viewer's lighting toggle shows. Full light (255, which
    /// has the penalty of the original's white, 254) on a map without lighting, before one is shown, or for a cell the lighting has no tile for, where the original's
    /// sampler answers 0 and the colour is white. With <paramref name="portalRotation"/>, the level of a door or window that stands there (<see cref="AreaPortalLightLevel"/>).
    /// </summary>
    private protected int AreaCellLightLevel(long worldX, long worldY, int? portalRotation = null)
    {
        const int Full = Arcanum.Simulation.Combat.AttackRules.MaxLightLevel, Reach = 1024;
        if (_cellLightForSelfTest is { } fixedLevel) return fixedLevel;
        if (_areaAmbient is not { } driver || _readyArea?.Lighting is not { Local: { } basis } || LightsNow(basis, driver) is not { } local) return Full;
        // A cell the shown lighting has no tile for (a row of another map's snapshot, a body outside the loaded window) is lit by nothing here: full light.
        if (!local.HasTile(worldX, worldY)) return Full;
        var tile = Arcanum.Data.Terrain.TerrainGeometry.Project(checked((int)(worldX - local.Chart.OriginX)), checked((int)(worldY - local.Chart.OriginY)));
        var view = WithCarriedLights(local, new TerrainRect(tile.X + 40 - Reach, tile.Y + 20 - Reach, 2 * Reach, 2 * Reach));
        return portalRotation is { } rotation ? view.PortalLightLevel(worldX, worldY, rotation, driver.Selection.Pair) : view.LightLevel(worldX, worldY, driver.Selection.Pair);
    }

    // The lighting with the lights the creatures carry within reach, as a light-aware check reads it.
    private AreaLocalLighting WithCarriedLights(AreaLocalLighting local, TerrainRect reach) =>
        _canvas?.AreaActorPlacementNow is { } placement && CarriedLightSource(HeroCarriedSize(), _readyArea?.Lighting, true, gameplay: true) is { } carried ? carried(_worldActor.WithoutGlide(placement), reach) ?? local : local;

    private protected ((ulong Frame, AreaLightingPlan Lighting, int Hour, long? X, long? Y) Key, Func<CellCoord, int> Levels)? _cellLights;

    /// <summary>
    /// <see cref="AreaCellLightLevel"/> for the many cells of a route plan: the same answers from one view over the whole lighting, each cell read once. Kept for the frame, in which the creatures' lights stand as they
    /// were at the first plan, while the hero stays on its tile.
    /// </summary>
    private protected Func<CellCoord, int> AreaCellLightLevels()
    {
        const int Full = Arcanum.Simulation.Combat.AttackRules.MaxLightLevel;
        if (_cellLightForSelfTest is { } fixedLevel) return _ => fixedLevel;
        if (_areaAmbient is not { } driver || _readyArea?.Lighting is not { Local: { } basis } lighting) return static _ => Full;
        var hero = _canvas?.AreaActorPlacementNow;
        var key = (Engine.GetProcessFrames(), lighting, driver.Selection.Hour, hero?.MapX, hero?.MapY);
        if (_cellLights is { } kept && kept.Key == key) return kept.Levels;
        if (LightsNow(basis, driver) is not { } local) return static _ => Full;
        var view = WithCarriedLights(local, new TerrainRect(int.MinValue / 2, int.MinValue / 2, int.MaxValue, int.MaxValue));
        var pair = driver.Selection.Pair;
        var levels = new Dictionary<CellCoord, int>();
        int Level(CellCoord cell) => levels.TryGetValue(cell, out var known) ? known : levels[cell] = view.HasTile(cell.X, cell.Y) ? view.LightLevel(cell.X, cell.Y, pair) : Full;
        _cellLights = (key, Level);
        return Level;
    }

    /// <summary>The light level a check reads for a door or window (ledger R6385-1): of the light it is drawn with, not of its own tile.</summary>
    private protected int AreaPortalLightLevel(AreaPortal portal) => AreaCellLightLevel(portal.Cell.X, portal.Cell.Y, portal.Art.Rotation);

    /// <summary>ARC-WORLD-1149 smoke seam: a stage that judges something other than the darkness penalty (the tech-products grenade, in the dark cave)
    /// fixes the level every check reads at full light for its throws; null: the shown lighting's.</summary>
    private protected int? _cellLightForSelfTest;

    /// <summary>ARC-WORLD-1149: the light level at the cell a row stands on now (<see cref="AreaCellLightLevel"/>), a door's or window's own (<see cref="AreaPortalLightLevel"/>); full light for a row without a cell.</summary>
    private protected int AreaRowLightLevel(AreaObjectRecord row)
    {
        if (row.WorldX is null || row.WorldY is null) return Arcanum.Simulation.Combat.AttackRules.MaxLightLevel;
        if (_areaPortals is { } portals && portals.TryGet(row.Key, out var portal)) return AreaPortalLightLevel(portal);
        var (x, y) = LiveWorldCell(row);
        return AreaCellLightLevel(x, y);
    }

    /// <summary>Per frame: gives the canvas the hero's carried light when the worn light, the shown lighting or the toggle changed.</summary>
    private protected void TickCarriedLight()
    {
        if (_canvas is null) return;
        _wispGlow.Tick();
        var lighting = _readyArea?.Lighting;
        var lit = _areaAmbient is { Enabled: true };
        var size = HeroCarriedSize();
        var glows = EyeCandyLightKey();
        var npcs = NpcCarriedLights().Key;
        var dark = DarkCreatures(lighting?.Local);
        // ARC-SCRIPT-2585: a scenery's toggle changed the lights of the shown map: the canvas is given the lighting again.
        if (SceneryLightStates() is var scenery && !ReferenceEquals(scenery, _sceneryStatesPushed)) { _sceneryStatesPushed = scenery; PushAreaAmbient(); }
        if (_carriedKey is { } known && known.Size == size && known.Lit == lit && known.EyeCandy == glows && known.Npcs == npcs && ReferenceEquals(known.Dark, dark) && ReferenceEquals(known.Lighting, lighting)) return;
        _carriedKey = (size, lighting, lit, glows, npcs, dark);
        _canvas.SetAreaCarried(CarriedLightSource(size, lighting, lit));
    }

    // ARC-DEV-335 (the hero) and ARC-DEV-353 (V7d second part, the critters): the lights that move with a creature. The hero's is the size of its worn
    // light; a critter's (an NPC's or a companion's) is its saved primary light, which the original writes from its worn items (EQ12, LT12) and
    // moves with it (LT10): it stands where the critter stands now, its T0 cell until the AI or the follower moved it.
    // ARC-WORLD-1149: with gameplay the source answers a light-aware check, not a drawing: it stands whatever the viewer's lighting toggle says.
    private Func<ActorDiagnosticPlacementInput, TerrainRect, AreaLocalLighting?>? CarriedLightSource(CarriedLightSize size, AreaLightingPlan? lighting, bool lit, bool gameplay = false)
    {
        if (!lit || lighting is not { Local: { } local }) return null;
        var hero = size != CarriedLightSize.None && lighting.CarriedFrame is not null;
        // ARC-MAGIC-1229: a lit eye candy's glow is a carried light as well (it moves with its object).
        var recalculated = NpcCarriedLights().Lights;
        var visitors = _visitorLights;
        var dark = DarkCreatures(local);
        if (!hero && local.CritterLights.Count == 0 && EyeCandyLightCount() == 0 && recalculated.Count == 0 && visitors.Count == 0) return null;
        return (placement, reach) =>
        {
            // A source made for another map's lighting (a map change this frame) draws nothing until the tick gives the canvas the new one.
            if (_areaAmbient is not { } driver || !gameplay && !driver.Enabled || !ReferenceEquals(_readyArea?.Lighting, lighting)) return null;
            var frames = new Dictionary<int, StationaryLightFrame>(local.CritterFrames);
            var lights = new List<StationaryLight>();
            // Only a light whose anchor is within reach of the view is built (the view is widened by the largest frame), so one far from the view
            // adds nothing to the carried lattice, which is one rectangle over all its lights.
            bool Near(long cellX, long cellY, int offsetX, int offsetY)
            {
                var tile = Arcanum.Data.Terrain.TerrainGeometry.Project(checked((int)(cellX - local.Chart.OriginX)), checked((int)(cellY - local.Chart.OriginY)));
                long ax = tile.X + offsetX + 40L, ay = tile.Y + offsetY + 20L;
                return ax >= reach.X && ay >= reach.Y && ax <= (long)reach.X + reach.Width && ay <= (long)reach.Y + reach.Height;
            }
            // The hero's light is where the hero stands: its cell, plus its pixel offsets (the object's move and offset change move its lights, LT10).
            if (hero && placement.MapX is { } x && placement.MapY is { } y
                && Near(checked(local.Chart.OriginX + x), checked(local.Chart.OriginY + y), placement.InstanceOffsetX ?? 0, placement.InstanceOffsetY ?? 0))
            {
                lights.Add(CarriedLightRules.ToLight(new CarriedLight(checked(local.Chart.OriginX + x), checked(local.Chart.OriginY + y),
                    placement.InstanceOffsetX ?? 0, placement.InstanceOffsetY ?? 0, size)) with { Owner = TerrainCanvas.ActorSentinel });
                frames.TryAdd(CarriedLightRules.ArtNumber, lighting.CarriedFrame!);
            }
            var poses = CritterPoses(_critterPosesLights);
            var absent = _areaCompanions?.Absent;
            foreach (var critter in local.CritterLights)
            {
                // A companion that stands on another map takes its light with it (its body is not drawn here).
                if (absent?.Contains(critter.Object) == true) continue;
                if (dark.Contains(critter.Object)) continue;
                // ARC-MAGIC-1561: the saved primary light of a critter whose light the session recalculated gives way to the recalculated one (below).
                if (critter.Primary && recalculated.ContainsKey(critter.Object)) continue;
                if (!poses.TryGetValue(critter.Object, out var pose))
                {
                    // At its T0 place: the cheap test first, so the many far critters of a map cost nothing per submission.
                    if (!Near(critter.X, critter.Y, critter.OffsetX, critter.OffsetY)) continue;
                    lights.Add(AreaCritterLights.Place(critter, null));
                    continue;
                }
                var stood = AreaCritterLights.Place(critter, pose);
                if (Near(stood.X, stood.Y, stood.OffsetX, stood.OffsetY)) lights.Add(stood);
            }
            foreach (var (key, carried) in recalculated)
            {
                if (carried.Size == CarriedLightSize.None || lighting.CarriedFrame is null || absent?.Contains(key) == true) continue;
                var (cellX, cellY, offsetX, offsetY) = AreaCritterLights.Stand(carried.X, carried.Y, carried.OffsetX, carried.OffsetY, !carried.Lies && poses.TryGetValue(key, out var pose) ? pose : null);
                if (!Near(cellX, cellY, offsetX, offsetY)) continue;
                lights.Add(CarriedLightRules.ToLight(new CarriedLight(cellX, cellY, offsetX, offsetY, carried.Size)) with { Owner = key });
                frames.TryAdd(CarriedLightRules.ArtNumber, lighting.CarriedFrame);
            }
            // ARC-RENDER-5795: the saved light of a visitor stands on its body; one whose light ART the shown map did not load is left out.
            foreach (var (light, lies) in visitors)
            {
                if (absent?.Contains(light.Object) == true || local.CritterLights.Any(own => own.Object == light.Object)) continue;
                var frame = local.CritterFrames.GetValueOrDefault(light.ArtNumber) ?? (light.ArtNumber == CarriedLightRules.ArtNumber ? lighting.CarriedFrame : null) ?? local.Field.Source.Frames.GetValueOrDefault(light.ArtNumber);
                if (frame is null || light.Frame >= frame.Frames.Count) continue;
                var stood = AreaCritterLights.Place(light, !lies && poses.TryGetValue(light.Object, out var pose) ? pose : null);
                if (!Near(stood.X, stood.Y, stood.OffsetX, stood.OffsetY)) continue;
                lights.Add(stood);
                frames.TryAdd(light.ArtNumber, frame);
            }
            AddEyeCandyLights(lighting, local, placement, poses, absent, frames, lights, Near);
            return LightsNow(local, driver)?.WithCarried(frames, lights);
        };
    }

    // Where the critters of the shown map that left their T0 place stand now: the AI's walked NPCs, then the companions (a companion's own pose wins).
    // ARC-RENDER-3196: the caller's own dictionary is cleared and refilled (no map per submission or per wisp tick); each caller keeps its own, so the
    // result of one is never changed under the other, and it is read before the next call of the same caller.
    private readonly Dictionary<AreaObjectKey, AreaCritterPose> _critterPosesLights = [];
    private Dictionary<AreaObjectKey, AreaCritterPose> CritterPoses(Dictionary<AreaObjectKey, AreaCritterPose> poses)
    {
        poses.Clear();
        if (_aiHost is { } ai && ReferenceEquals(ai.Session, _areaSession) && _areaOverlay is not null)
        {
            var walked = ai.Movers.Poses(ai.NowMs);
            for (var i = 0; i < walked.Count; i++) poses[walked[i].Key] = walked[i];
        }
        if (_areaCompanions is { } companions)
        {
            var own = companions.Poses();
            for (var i = 0; i < own.Count; i++) poses[own[i].Key] = own[i];
        }
        return poses;
    }

    // Palette actions (ARC-INPUT-001 route: diagnostics live in the palette, not on game keys).
    private protected void PaletteGameHour()
    {
        if (_areaAmbient is null) { _worldPanel?.SetActionStatus("Game time unavailable: no area lighting loaded"); return; }
        _areaAmbient.AdvanceHours(1, AmbientSector());
        LogAreaEvents(_areaAmbient);
        AreaAmbientChanged($"Waited 1 hour: {_areaAmbient.Clock.Hour:00}:00");
    }
    private void PaletteLightingToggle()
    {
        if (_areaAmbient is null) { _worldPanel?.SetActionStatus("Ambient lighting unavailable: no area lighting loaded"); return; }
        _areaAmbient.Enabled = !_areaAmbient.Enabled;
        AreaAmbientChanged(_areaAmbient.Enabled ? "Ambient lighting ON" : "Ambient lighting OFF (unlit source pixels)");
    }
    private protected void AreaAmbientChanged(string action)
    {
        PushAreaAmbient(); BindAreaAmbientPalette(); _worldPanel?.SetActionStatus(action); RefreshReadyStatus();
        GD.Print("ARC-RENDER-010 lighting-input " + AreaAmbientReceipt());
    }
    private void BindAreaAmbientPalette()
    {
        if (_worldPanel is null || !GodotObject.IsInstanceValid(_worldPanel) || !_worldPanel.IsInsideTree()) return;
        _worldPanel.SetLightingStatus(_areaAmbient is null ? "Lighting: not loaded for this mode (unlit)." : "Lighting:" + AreaAmbientStatus().TrimStart(' ', '|'));
    }

    private string AreaAmbientStatus()
    {
        if (_areaAmbient is not { } driver) return " | lighting: not loaded (unlit)";
        var clock = driver.Clock; var selection = driver.Selection;
        var flow = driver.MenuPaused ? (WorldMenuPause ? "PAUSED (the menu is open)" : "PAUSED (the pad interface)") : clock.PauseDisposition.Paused ? $"PAUSED ({clock.PauseDisposition.Reason})"
            : $"time flows {GameTimeFlow.GameMillisecondsPerHostMillisecond}x";
        return $" | {clock.Hour:00}:{clock.Minute:00} day {clock.DayIndex + 1} {(clock.IsDay ? "DAY" : "NIGHT")} {flow} | ambient scheme {selection.SchemeId}"
            + $"{(selection.FromMapDefault ? " (map default)" : " (sector)")} hour {selection.Hour} {(driver.Enabled ? "ON" : "OFF (unlit source)")}"
            + $" | lights {_readyArea?.Lighting?.Local?.LightCount ?? 0} (object {_readyArea?.Lighting?.Local?.ObjectLightCount ?? 0})"
            + " | palette: Game time +1 hour (wait), Ambient lighting on/off | hourly discrete, 8x rate and original night/visual parity NOT_VERIFIED"
            + (driver.Events is { } events ? " | " + events.Last.Status(clock.GameTimestampMs) : "");
    }

    // ARC-WORLD-039: a line per pump call that took events (identifiers and counts only).
    private int _loggedCallRefusals;
    private readonly SessionEventLogThrottle _sessionEventLog = new();

    private protected void LogAreaEvents(AreaAmbientDriver driver) => LogAreaEvents(driver.Events);

    private void LogAreaEvents(FrameStep? frame)
    {
        // ARC-SCRIPT-047: a heartbeat's talk, asked for during the pump that just returned.
        OpenHeartbeatConversation();
        if (frame?.Last is not { } last || last.Fired + last.Dropped + last.ScriptCalls == 0) return;
        // ARC-DEV-1397: the counts reach the log when something notable happened, else summed at most once a second (one line per frame filled the report's window).
        var refused = (_areaEventWorld?.CallRefusals ?? 0) > _loggedCallRefusals;
        _loggedCallRefusals = _areaEventWorld?.CallRefusals ?? 0;
        var tally = _sessionEventLog.Offer(_clockHostMs, last.Fired, last.Dropped, last.ScriptCalls, last.ScriptCallsRun, last.Waits.Count, last.Decays.Count, last.Restocks.Count,
            notable: last.Dropped > 0 || last.Waits.Count > 0 || last.Decays.Count > 0 || last.Restocks.Count > 0 || last.Coalesced || last.BudgetLeft || refused);
        // ARC-DEV-051: the session events that came due, for the bug report's log.
        if (tally is not null)
            BugReportLog.Process.Add(BugReportLineKind.Event, $"session events frames={tally.Frames} fired={tally.Fired} dropped={tally.Dropped} scripts={tally.ScriptCallsRun}/{tally.ScriptCalls}"
                + $" waits={tally.Waits} decays={tally.Decays} restocks={tally.Restocks}");
        ReportCompanionWaits(last.Waits);
        // ARC-WORLD-062: a decayed item leaves the ground (the map's inventory and its drawn body).
        if (last.Decays.Count > 0)
        {
            GD.Print($"ARC-WORLD-062 item-decay fired={last.Decays.Count} destroyed={last.Decays.Count(d => d.Step == Arcanum.Simulation.Items.ItemDecayStep.Destroy && !d.Kept)} kept={last.Decays.Count(d => d.Kept)}"
                + $" retried={last.Decays.Count(d => d.Step == Arcanum.Simulation.Items.ItemDecayStep.Retry)}");
            SyncAreaInventory();
        }
        // ARC-WORLD-096: a restock changes a holder's list (an open loot or barter window is modal, the clock stands while it is open).
        foreach (var restock in last.Restocks)
            GD.Print($"ARC-WORLD-096 restock fired holder={restock.Holder} step={restock.Decision.Step} merchantRegenerates={restock.Decision.MerchantRegenerates}"
                + $" postponed={restock.Postponed} schedule={restock.ScheduleFailure} regenerations="
                + string.Join(",", restock.Regenerations.Select(r => $"{r.Outcome}:removed {r.Removed}:coins {r.Coins}:created {r.Created.Count}:refused {r.Refused}:skipped {r.Skipped}")));
        if (last.Restocks.Any(r => r.Regenerations.Count > 0)) SyncAreaInventory();
        // ARC-MAGIC-1745: the lines the item scripts of an NPC's best-items wield printed at the end of its regeneration go to the message window.
        foreach (var restock in last.Restocks)
            foreach (var regeneration in restock.Regenerations)
            {
                // ARC-SCRIPT-2887: and the lines the get and insert-item scripts of the items it created printed.
                PostScriptLines(regeneration.Messages);
                PostScriptLines(regeneration.Wield?.Messages ?? []);
                // ARC-MAGIC-1830: and the eye candy those scripts made.
                QueueScriptEyeCandies(regeneration.Wield?.EyeCandies ?? []);
            }
        if (tally is null) return;
        GD.Print($"ARC-WORLD-039 events frames={tally.Frames} steps={last.Steps} passes={last.Passes} fired={tally.Fired} dropped={tally.Dropped} calls={tally.ScriptCallsRun}/{tally.ScriptCalls}"
            + $" late={last.Coalesced} budgetLeft={last.BudgetLeft} pending={last.Pending}"
            + (refused ? $" refusal={_areaEventWorld!.LastCallRefusal}" : ""));
    }

    // Numbers only: scheme id, hour, sector and digests; never colour values.
    private protected string AreaAmbientReceipt()
    {
        var driver = _areaAmbient!; var selection = driver.Selection;
        return System.Text.Json.JsonSerializer.Serialize(new {
            driver.Clock.GameTimestampMs, driver.Clock.Hour, driver.Clock.IsDay, ClockRevision = driver.Clock.Revision,
            Paused = driver.Clock.PauseDisposition.Paused, PauseReason = driver.Clock.PauseDisposition.Reason.ToString(),
            selection.SchemeId, selection.FromMapDefault, selection.Sector, AmbientRevision = driver.Revision, driver.Enabled,
            Map = _readyArea?.Snapshot.CatalogueMap, StationaryLights = (_readyArea?.Lighting?.Local?.LightCount ?? 0) - (_readyArea?.Lighting?.Local?.ObjectLightCount ?? 0), ObjectLights = _readyArea?.Lighting?.Local?.ObjectLightCount ?? 0,
            TerrainChunks = _canvas?.AreaStatusCounts.Chunks ?? 0 });
    }
}
