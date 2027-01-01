using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerAreaMapStream.cs; the game names none of them.
public partial class ViewerToolsApp
{
    /// <summary>Cells beyond the centre sector's edge (either axis) the actor stands before the window moves.</summary>
    internal const int StreamMargin = AreaMapStreamPolicy.StreamMargin; // ARC-DEV-4445: the decisions live in Arcanum.World (AreaMapStreamPolicy)

    /// <summary>How many cells the tile lies beyond the sector's square (the larger of the two axes; 0 inside it).</summary>
    internal static long Beyond(AreaSectorCoordinate sector, AreaStepCell cell) => AreaMapStreamPolicy.Beyond(sector, cell);

    private static AreaStepCell? EnvCell(string name)
    {
        var parts = (System.Environment.GetEnvironmentVariable(name) ?? string.Empty).Split(',', StringSplitOptions.TrimEntries);
        return parts.Length == 2 && long.TryParse(parts[0], out var x) && long.TryParse(parts[1], out var y) ? new AreaStepCell(x, y) : null;
    }

    /// <summary>Every cell the actor can walk to within the shown window, in breadth-first order (nearest first), and each cell's predecessor
    /// (the start is its own).</summary>
    private static (Dictionary<CellCoord, CellCoord> Parents, List<CellCoord> Order) SmokeReachable(AreaGridSession session)
    {
        var routes = new AreaRouteSource(session.Snapshot, session.Chart);
        var origin = session.State.CommittedCell;
        var seen = new Dictionary<CellCoord, CellCoord> { [origin] = origin }; var order = new List<CellCoord> { origin };
        for (var at = 0; at < order.Count; at++)
            foreach (var direction in Enum.GetValues<NeighborDirection>())
            {
                var next = RoutePlanner.Neighbor(order[at], direction);
                if (seen.ContainsKey(next) || !routes.Contains(next) || routes.Assess(order[at], direction) != RouteStepVerdict.Open) continue;
                seen.Add(next, order[at]); order.Add(next);
            }
        return (seen, order);
    }

    /// <summary>The path to the goal from <see cref="SmokeReachable"/>'s predecessors, in world cells (it stays valid across window moves).</summary>
    private static List<AreaStepCell> SmokePath(AreaChart chart, Dictionary<CellCoord, CellCoord> parents, CellCoord origin, CellCoord goal)
    {
        var path = new List<AreaStepCell>();
        for (var cell = goal; ; cell = parents[cell]) { path.Add(chart.ToWorld(cell)); if (cell == origin) break; }
        path.Reverse();
        return path;
    }

    /// <summary>One smoke frame's steering along a path: the route follower reaches 32 cells per axis, so once it has stopped short of the
    /// goal it is given the farthest path cell within that reach, on whichever window is shown.</summary>
    private void SmokeSteer(List<AreaStepCell> path, AreaStepCell goal, ref int leg)
    {
        if (_worldActor.Session is not AreaGridSession walking || WorldRoute(walking) is not { } follower) return;
        var here = walking.Chart.ToWorld(walking.State.CommittedCell);
        if (here == goal || follower.Status == RouteFollowStatus.Following) return;
        var index = path.IndexOf(here); if (index < 0) index = leg;
        var next = index;
        while (next + 1 < path.Count && Math.Abs(path[next + 1].X - here.X) <= 28 && Math.Abs(path[next + 1].Y - here.Y) <= 28) next++;
        if (next == index) return;
        leg = next;
        follower.SetTarget(walking.Chart.ToChart(path[next]), WorldTime);
    }

    private const int StreamSmokeMoves = 1;

    // "walk" (ARC-WORLD-042) and "census" (ARC-RENDER-027) run only when named: they walk across the main map or open every
    // map, for minutes.
    // One stage per line, a new one beside the stage it is most like, so that two branches merge (smoke.py holds the same stages;
    // its tests compare them).
    private static readonly string[] MapSmokeStageNames = [
        "launcher",
        "map",
        "resources",
        "transfer",
        "roundtrip",
        "stream",
        "worldmap",
        "worldmap-interior",
        "walk",
        "census",
        "cast",
        "turn-based",
        "knockdown",
        "ranged",
        "container",
        "junk",
        "barter",
        "menu",
        "scene",
        "options",
        "plants",
        "bar",
        "ai",
        "ai-turn-based",
        "foe-begins",
        "ai-follower",
        "premade",
        "life",
        "floaters",
        "death",
        "slides",
        "pickpocket",
        "loot-worn",
        "loot-room",
        "inv-arrange",
        "wreck",
        "altar",
        "debug-travel",
        "report",
        "hover",
        "door-close",
        "stick-door",
        "stick-door-inside",
        "dead-window",
        "inv-ui",
        "follower-home",
        "follower-far",
        "teleport-follow",
        "talk-teleport",
        "follow-town",
        "npc-roof",
        "npc-tile",
        "npc-wander",
        "tile-ghost",
        "surround",
        "container-click",
        "fire-order",
        "indoor-fade",
        "roof-walls",
        "critter-fall",
        "raised-body",
        "disintegrate",
        "companion-click",
        "sheet-cycle",
        "sheet-tabs",
        "npc-shot",
        "npc-throw",
        "npc-cast",
        "fidget",
        "stun-stand",
        "guard-witness",
        "please-move",
        "placement-census",
        "inv-carry",
        "take-return",
        "fallen-place",
        "outside-light",
        "waiting-inventory",
        "hold-hero",
        "movement",
        "hd-text",
        "interface-fonts",
        "pad",
        "direct-warm",
        "sleep",
        "bed",
        "bed-blow",
        "created-scenery",
        "object-art",
        "created-critter",
        "script-critters",
        "script-eye-candy",
        "scenery-use",
        "door-talk",
        "press-key",
        "pad-choice",
        "pad-covered",
        "pad-slots",
        "pad-start",
        "start-screen",
        "pad-turn",
        "pad-target",
        "pad-target-menu",
        "pad-town",
        "stick-walk",
        "press-ladder",
        "weapon-hit",
        "encounters",
        "pad-map",
        "worn-light",
        "relight",
        "critter-light",
        "wading",
        "walked-offset",
        "eye-light",
        "summon-flash",
        "summon-wall",
        "summon-undead",
        "tech-craft",
        "tech-products",
        "item-aim",
        "disarm",
        "eat-food",
        "slot-use",
        "trait-body",
        "weapon-art",
        "movies",
        "body-styles",
        "object-shadows",
        "perf",
        "perf-menu",
        "soak",
        "soak-moves",
    ];

    /// <summary>The stages <c>ARC_AREA_MAP_SMOKE_ONLY</c> names (null: all); an unknown name is refused, so a typo cannot skip
    /// every stage and still pass.</summary>
    private static HashSet<string>? MapSmokeStages()
    {
        if (System.Environment.GetEnvironmentVariable("ARC_AREA_MAP_SMOKE_ONLY") is not { Length: > 0 } list) return null;
        var stages = list.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
        return stages.Count > 0 && stages.All(MapSmokeStageNames.Contains) ? stages : throw new InvalidOperationException("AREA_MAP_SMOKE_STAGES_UNKNOWN");
    }

    // Native observation (ARC-RENDER-024, a window map): walks, by the production route follower, to a cell deep in a core
    // sector the actor has not stood in yet, until the window has moved at least three times. Each move loads in the
    // background while the frames keep walking and replaces the shown window with the session carried, the actor on the
    // cell it reached (inside the new window's core) and the walk's goal kept; at least one move happens mid-walk. Every
    // walk reaches its goal, and every published window draws.
    private async Task RunAreaMapStreamSmokeAsync()
    {
        static void Require(bool value, string code)
        {
            if (value) return;
            // The frontier line takes a bare code; the detail after the first space goes to the log first.
            var space = code.IndexOf(' ');
            if (space > 0) GD.Print("ARC-RENDER-024 smoke detail " + code);
            throw new InvalidOperationException("AREA_STREAM_SMOKE_" + (space > 0 ? code[..space] : code));
        }
        if (_mapWindowCentre is null) { GD.Print($"ARC-RENDER-024 native-smoke stream NONE (whole map {_readyMapName})"); return; }
        var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused; var testTime = _worldTestTime;
        _worldFocusSimulationForSelfTest = true;
        var observeAi = false;
        try
        {
            _worldFocused = true; SelectSimulatedPadForSelfTest(); _mapStreamSmokeActive = true;
            var carried = _areaSession;
            // ARC-RENDER-1355 (opt-in ARC_AREA_STREAM_JOIN=script): the speaker of that script joins the party as the opening's Virgil (1324) does, while a conversation with it is open.
            if (int.TryParse(System.Environment.GetEnvironmentVariable("ARC_AREA_STREAM_JOIN"), out var joinScript) && carried is { } party)
            {
                var template = _companionTemplates.FirstOrDefault(t => t.Speaker.ScriptId == joinScript && t.Home.RuntimeMap == CurrentAreaMap);
                Require(template is not null && _conversationHost is { PartyWired: true }, $"JOIN_NO_TEMPLATE script={joinScript} templates={_companionTemplates.Count}");
                BeginConversation(template!.Speaker);
                AreaSmokeFramesUntilConversation(); Require(ConversationOpen, "JOIN_NO_CONVERSATION " + _conversationNotice);
                Require(party.ForceJoinParty(party.Version, template.Entity).Disposition != GameSessionDisposition.Rejected, "JOIN_REJECTED");
                for (var close = 0; close < 4 && ConversationOpen; close++) _conversationPanel!._leave.EmitSignal(BaseButton.SignalName.Pressed);
                Require(!ConversationOpen && _areaCompanions?.Companions.SingleOrDefault(c => c.Entity == template.Entity) is { Standing: CompanionStanding.Following }, "JOIN_NOT_FOLLOWING");
            }
            // ARC-RENDER-1355 (opt-in ARC_AREA_STREAM_LANDING=x,y): the walk starts from a world-map landing on that cell, as a report's did.
            if (EnvCell("ARC_AREA_STREAM_LANDING") is { } landing)
            {
                var before = _readyArea;
                // ARC-RENDER-1355 (opt-in ARC_AREA_STREAM_HOURS=n): the journey's game time, an hour per sector step, passes before the landing (a report's was 42 hours).
                if (long.TryParse(System.Environment.GetEnvironmentVariable("ARC_AREA_STREAM_HOURS"), out var hours) && hours > 0)
                    JumpWorldMapClock(hours * Arcanum.Simulation.Travel.WorldJourney.MsPerSector);
                for (long until = 0; _worldMapData is null && SmokeWaiting(ref until);) { await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); AdoptWorldMapData(); }
                Require(_worldMapData is { Status: AreaWorldMapDataStatus.Ready, Data: not null }, "LANDING_NO_WORLD_MAP_DATA");
                LandWorldMap(new((int)landing.X, (int)landing.Y), "stream smoke landing");
                // The frames are the engine's own while the scene is gone (no smoke frame observes a session that is not there).
                for (long until = 0; (_readyArea is null || ReferenceEquals(_readyArea, before) || MapStreamInFlight || _worldActor.Session is not AreaGridSession) && SmokeWaiting(ref until, 180_000);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                Require(!ReferenceEquals(_readyArea, before) && _mapWindowCentre is not null, "LANDING_NOT_LOADED");
            }
            // ARC-RENDER-1355 (opt-in ARC_AREA_STREAM_AI=1 or live): the AI runs through the window move; 1 starts the NPCs calm, live runs it as in play (they walk and are drawn as AI movers across
            // the move). The rule (one host built, rebound per move) is the headless test's (ARC-DEV-4446); under this switch the viewer's own publication is checked to keep it.
            var aiMode = System.Environment.GetEnvironmentVariable("ARC_AREA_STREAM_AI"); var aiLive = aiMode == "live";
            observeAi = (aiMode == "1" || aiLive) && carried is not null && !_aiForSmoke;
            AreaAiHost? aiHost = null;
            var visited = new HashSet<AreaSectorCoordinate> { _mapWindowCentre!.Value };
            var walks = new List<object>();
            {
                var start = (AreaGridSession)_worldActor.Session!;
                // ARC-RENDER-1355 (opt-in ARC_AREA_STREAM_START=x,y): the first walk starts on that world cell (a report's walk).
                var begin = EnvCell("ARC_AREA_STREAM_START") is { } placed ? start.Chart.ToChart(placed) : start.State.CommittedCell;
                Require(EnvCell("ARC_AREA_STREAM_START") is null || start.Chart.Contains(begin), "START_OUTSIDE_WINDOW");
                AreaSmokePlace(new AreaMapRuntime(_readyArea!.Snapshot, start.Snapshot, start.Chart), begin);
            }
            // ARC-MAGIC-5467: a maintained spell's looping eye candy on the hero, watched over every window move.
            var lasting = await BeginLastingEyeCandyAsync("stream", npc: false);
            var retired = SceneBefore("window-move"); // the leak guard checks below that the viewer lets go of it
            _mapStreamLog.Clear();
            var swapsAtStart = _streamSwaps.Count;
            var releasesAtStart = _cursorReleases; var reappliesAtStart = CursorReappliesForSelfTest;
            if (observeAi)
            {
                if (!aiLive) CalmNpcsForSmoke(carried!, carried!.QueryMapInventory(new(CurrentAreaMap))?.Holders.Where(h => h.Kind == SessionHolderKind.Npc).Select(h => h.Entity) ?? []);
                _aiForSmoke = true; _aiHostBuilds = _aiHostRebinds = 0;
                AreaSmokeFrame();
                aiHost = AreaAiHostNow();
                Require(aiHost is not null && _aiHostBuilds == 1, $"AI_HOST_NOT_BUILT hero={carried!.QueryHero() is not null} combat={_combatHost is not null} inventory={_inventoryHost is not null} grid={_worldActor.Session is AreaGridSession}");
            }
            // ARC-RENDER-1355 (opt-in ARC_AREA_STREAM_SETTLE=frames, with the live AI): the NPCs walk about before the first walk starts, as they do in play.
            if (int.TryParse(System.Environment.GetEnvironmentVariable("ARC_AREA_STREAM_SETTLE"), out var settle))
                for (var i = 0; i < settle; i++) { AreaSmokeFrame(); if (i % 4 == 0) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
            // frames: counts walks
            for (var walk = 0; walk < 6 && _mapStreamLog.Count < StreamSmokeMoves; walk++)
            {
                var session = (AreaGridSession)_worldActor.Session!; var chart = session.Chart; var centre = _mapWindowCentre!.Value;
                // The nearest reachable cell deep in another core sector, preferably one the actor has not stood in (the
                // ground around the Crash Site is enclosed), as deep as the window allows (40, else 24, else 8 cells past the
                // margin), so the walk goes on while the window loads where it can.
                var origin = session.State.CommittedCell;
                var (seen, reached) = SmokeReachable(session);
                var best = new Dictionary<(bool Visited, int Depth), CellCoord>();
                foreach (var cell in reached)
                {
                    var world = chart.ToWorld(cell);
                    var sector = new AreaSectorCoordinate(world.X >> 6, world.Y >> 6);
                    if (sector == centre) continue;
                    foreach (var depth in new[] { 40, 24, 8 })
                        if (Beyond(centre, world) >= StreamMargin + depth) best.TryAdd((visited.Contains(sector), depth), cell);
                }
                // ARC-RENDER-1355 (opt-in ARC_AREA_STREAM_GOAL=x,y): the first walk goes to that world cell when the window reaches it.
                CellCoord? goal = walk == 0 && EnvCell("ARC_AREA_STREAM_GOAL") is { } named && chart.Contains(chart.ToChart(named)) && seen.ContainsKey(chart.ToChart(named))
                    ? chart.ToChart(named) : new[] { false, true }.SelectMany(v => new[] { 40, 24, 8 }.Select(d => (v, d)))
                    .Where(best.ContainsKey).Select(k => (CellCoord?)best[k]).FirstOrDefault();
                Require(goal is not null, $"NO_NEW_SECTOR from {chart.ToWorld(origin)} reached {seen.Count}");
                var goalWorld = chart.ToWorld(goal!.Value);
                var path = SmokePath(chart, seen, origin, goal.Value);
                var leg = 0;
                // Each frame: a new leg once the follower stopped short of the goal (on whichever window is shown).
                void Steer() => SmokeSteer(path, goalWorld, ref leg);
                var logged = _mapStreamLog.Count;
                Steer();
                Require(WorldRoute(session)?.Status == RouteFollowStatus.Following, "ROUTE_NOT_SET");
                var frames = 0;
                long firstMove = 0;
                // frames: the synthetic smoke clock steps once per counted iteration (the first window load is not counted, SmokeWaiting bounds it; a later one takes 0.1 s of wall time per step)
                while (frames < 8000)
                {
                    // During the first window move no frame advances, so the swap meets the actor walking with its goal ahead
                    // (deterministically); during later moves one smoke frame (about 0.1 s of walk) per 0.1 s of wall time, so the
                    // actor walks at its own speed while the window loads, as in play.
                    if (MapStreamInFlight && _mapStreamLog.Count == 0)
                    {
                        // ARC-DEV-3781: a load that never ends fails the stage here with its own message (a hold that never ends keeps it unpublished too).
                        Require(SmokeWaiting(ref firstMove, 180_000), $"FIRST_MOVE_STUCK held={StreamHeld} status={_mapStreamStatus}");
                        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); continue;
                    }
                    // The bound is one load's: a first move given up starts the next one's bound afresh.
                    firstMove = 0;
                    AreaSmokeFrame(); LastingCheck(lasting); Steer(); frames++;
                    if (MapStreamInFlight) await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
                    else if (frames % 2 == 0) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    Require(_readyMapName is not null && _mapStreamFailedAt is null, "WINDOW_NOT_LOADED " + _mapStreamStatus);
                    var now = (AreaGridSession)_worldActor.Session!;
                    if (!MapStreamInFlight && now.State.Phase == MovementPhase.Settled && now.Chart.ToWorld(now.State.CommittedCell) == goalWorld) break;
                }
                var at = ((AreaGridSession)_worldActor.Session!).Chart.ToWorld(((AreaGridSession)_worldActor.Session!).State.CommittedCell);
                Require(at == goalWorld && !MapStreamInFlight, $"GOAL_NOT_REACHED frames={frames} at={at} goal={goalWorld} route={_worldRouteDiagnostic} status={_mapStreamStatus}");
                Require(_mapStreamLog.Count > logged, $"NOT_MOVED goal={goalWorld} status={_mapStreamStatus}");
                // ARC-RENDER-3129: the smoke's walk drives no camera (a window swap used to frame the hero again), so the view is put on the hero before the drawn check.
                _camera!.ResetWorld(WorldAnchor, WorldViewport, _worldPreferredZoom);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                Require(_canvas!.AreaVisibleCount > 0, "NOTHING_DRAWN");
                visited.Add(new(goalWorld.X >> 6, goalWorld.Y >> 6)); visited.Add(_mapWindowCentre!.Value);
                walks.Add(new { Goal = goalWorld, Frames = frames, Moves = _mapStreamLog.Count - logged, Visible = _canvas.AreaVisibleCount, Managed = GC.GetTotalMemory(true) });
            }
            // The moves' centres, the actor inside each new core and the carried session are the headless walk's (ARC-DEV-4445); here: the window moved, mid-walk, and was drawn.
            Require(_mapStreamLog.Count >= StreamSmokeMoves, "MOVES");
            await RequireRetiredAsync(retired);
            // The viewer's own publication carries the session (the kit's move cannot observe that).
            Require(carried is null || ReferenceEquals(_areaSession, carried), "SESSION_NOT_CARRIED");
            if (observeAi)
                Require(ReferenceEquals(_aiHost, aiHost) && _aiHostBuilds == 1 && _aiHostRebinds == _mapStreamLog.Count,
                    $"AI_HOST_NOT_KEPT same={ReferenceEquals(_aiHost, aiHost)} builds={_aiHostBuilds} rebinds={_aiHostRebinds} moves={_mapStreamLog.Count}");
            GD.Print($"ARC-UI-056 stream cursor releases={_cursorReleases - releasesAtStart} reapplies={CursorReappliesForSelfTest - reappliesAtStart} shown={_cursorShown is not null}");
            // ARC-UI-056 (#1357): the cursor art stays set across every window move (never released), and is handed over again after each swap.
            if (CursorContent() is { Ready: true })
            {
                Require(_cursorReleases == releasesAtStart, $"CURSOR_RELEASED {_cursorReleases - releasesAtStart}");
                Require(_cursorShown is not null && CursorReappliesForSelfTest - reappliesAtStart >= _mapStreamLog.Count, $"CURSOR_NOT_REAPPLIED {CursorReappliesForSelfTest - reappliesAtStart}/{_mapStreamLog.Count}");
            }
            Require(_mapStreamLog[0].Walking, "FIRST_MOVE_NOT_MID_WALK");
            // ARC-RENDER-3129: a window move restarts no song and recentres no view; the main-thread time of the swaps is in the log.
            {
                var swaps = _streamSwaps.Skip(swapsAtStart).ToArray(); var times = swaps.Select(w => w.SwapMs).Order().ToArray();
                GD.Print($"ARC-RENDER-3129 window swaps={swaps.Length} median={(times.Length > 0 ? times[times.Length / 2] : 0)} ms max={(times.Length > 0 ? times[^1] : 0)} ms voices={_schemeVoices.Count} soundKept={swaps.Count(w => w.SoundKept)} viewKept={swaps.Count(w => w.ViewKept)} actorsUploaded={swaps.Sum(w => w.ActorsUploaded)} actorsKept={swaps.Sum(w => w.ActorsKept)}");
                Require(swaps.Length >= StreamSmokeMoves && swaps.All(w => w.SoundKept), "SOUND_RESTARTED");
                Require(swaps.All(w => w.ViewKept), "VIEW_RECENTRED");
                // ARC-RENDER-5451: nothing changes the walking hero's body here, so no swap uploads its textures again.
                Require(swaps.All(w => w.ActorsUploaded == 0 && w.ActorsKept > 0), "HERO_TEXTURES_UPLOADED_AGAIN");
            }
            await EndLastingWindowMoveAsync(lasting, _mapStreamLog.Count);
            GD.Print("ARC-RENDER-024 native-smoke stream PASS " + System.Text.Json.JsonSerializer.Serialize(new { Map = _readyMapName,
                Moves = _mapStreamLog.Select(m => new { From = new { m.From.X, m.From.Y }, To = new { m.To.X, m.To.Y }, m.Actor, m.Walking, m.LoadMs }).ToArray(),
                Walks = walks, Session = _areaSession?.Version.Revision, ManagedBytes = GC.GetTotalMemory(true) }));
        }
        finally
        {
            ReleaseSimulatedPadForSelfTest(); _worldFocusSimulationForSelfTest = simulatedFocus;
            _worldFocused = focused; RestoreWorldTestTime(testTime); _mapStreamSmokeActive = false;
            if (observeAi) { _aiForSmoke = false; RetireAiHost(); _aiHostStamp = null; }
        }
    }

    // Native observation (ARC-RENDER-024, a window map, after the transfer smoke): from the window, use an exit object to
    // another map (walking next to it first), then on that map use an exit back to this one; the window opens around the
    // authored arrival with the session carried and the actor on the arrival.
    private async Task RunAreaMapRoundTripSmokeAsync()
    {
        static void Require(bool value, string code) { if (!value) { GD.Print("ARC-RENDER-024 smoke detail round trip " + code); throw new InvalidOperationException("AREA_ROUND_TRIP_" + code.Split(' ')[0]); } }
        if (_mapWindowCentre is null) { GD.Print($"ARC-RENDER-024 native-smoke round-trip NONE (whole map {_readyMapName})"); return; }
        var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused; var testTime = _worldTestTime;
        _worldFocusSimulationForSelfTest = true;
        try
        {
            _worldFocused = true; SelectSimulatedPadForSelfTest();
            var home = _readyMapName!; var homeRuntime = CurrentAreaMap; var session = _areaSession;
            // ARC-MAGIC-5467: the hero takes its maintained spell's eye candy along, an NPC's ends with the map left.
            var lasting = await BeginLastingEyeCandyAsync("roundtrip", npc: true);
            // ARC-RENDER-036: a window without a usable exit to another map (the generated wilderness) has no round trip.
            var retired = SceneBefore("map-change"); // the leak guard checks below that the viewer lets go of it
            if (await UseMapExitAsync(site => site.DestinationRuntime != homeRuntime) is not { } there)
            { SkipLastingRoundTrip(lasting); GD.Print($"ARC-RENDER-024 native-smoke round-trip NONE map={home} objects={_mapTransfers?.Triggers.Count ?? -1} (no usable exit to another map in the window)"); return; }
            Require(_mapWindowCentre is null && SameMapName(_readyMapName, there.To), $"NOT_ARRIVED {_readyMapName}");
            await ArrivedLastingEyeCandyAsync(lasting, "out");
            await RequireRetiredAsync(retired);
            retired = SceneBefore("map-change-back");
            var back = await UseMapExitAsync(site => site.DestinationRuntime == homeRuntime) ?? throw new InvalidOperationException("AREA_ROUND_TRIP_NO_EXIT_BACK");
            // ARC-DEV-4446: the window centred on the arrival is the headless test's (QuestScenarioMapChangeRealDataTests); here the drive is back on the window, drawn, with the viewer's session.
            Require(SameMapName(_readyMapName, home) && _mapWindowCentre is not null, $"NOT_BACK {_readyMapName}");
            Require(session is null || ReferenceEquals(_areaSession, session), "SESSION_NOT_CARRIED");
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            Require(_canvas!.AreaVisibleCount > 0, $"NOTHING_DRAWN view={_camera!.KeepView(WorldAnchor)} state={_camera.State} anchor={WorldAnchor} swaps={string.Join(';', _streamSwaps.Select(w => $"{w.SwapMs}/{w.SoundKept}/{w.ViewKept}"))}");
            await ArrivedLastingEyeCandyAsync(lasting, "back");
            await RequireRetiredAsync(retired);
            EndLastingRoundTrip(lasting);
            GD.Print("ARC-RENDER-024 native-smoke round-trip PASS " + System.Text.Json.JsonSerializer.Serialize(new {
                Home = home, Out = there, Back = back, Window = new { _mapWindowCentre!.Value.X, _mapWindowCentre.Value.Y }, Session = _areaSession?.Version.Revision }));
        }
        finally
        {
            ReleaseSimulatedPadForSelfTest(); _worldFocusSimulationForSelfTest = simulatedFocus;
            _worldFocused = focused; RestoreWorldTestTime(testTime);
        }
    }

    /// <summary>Stands the actor next to the first usable exit object whose site matches, clicks its sprite through the
    /// production ground-click seam and waits for the destination to publish; null when the shown map has no such exit. <paramref name="before"/> runs first and the exit is then asked for at once, as the last node of the use goal does, without the click.</summary>
    private async Task<RoundTripLeg?> UseMapExitAsync(Func<Arcanum.Data.Maps.MapTransitionSite, bool> wanted, Func<Task>? before = null)
    {
        if (_mapTransfers is not { } transfers) return null;
        var exit = transfers.Triggers.Where(k => transfers.Site(k) is { } site && wanted(site) && transfers.Refusal(site) is null)
            .Select(k => (Key: k, Cell: UsableCell(transfers.Map, k))).FirstOrDefault(p => p.Cell is not null);
        if (exit.Cell is not { } near) return null;
        var site = transfers.Site(exit.Key)!;
        AreaSmokePlace(transfers.Map, near);
        var command = _readyArea!.Plan.Commands.Single(c => c.Identity == exit.Key);
        if (before is not null) { await before(); transfers.RequestUse(exit.Key, transfers.Map.Chart.ToWorld(near)); }
        else AreaSmokeClick(await AreaSmokeTriggerPointAsync(command));
        for (var wait = 0; wait < 40 && transfers.Pending is null; wait++) AreaSmokeFrame(); // ARC-DEV-174: the click starts the use goal; its last node asks for the use within a few table steps
        if (transfers.Pending is not { } pending) throw new InvalidOperationException("AREA_ROUND_TRIP_USE_NOT_ACCEPTED");
        AreaSmokeFrame();
        await (_lastLoad ?? Task.CompletedTask);
        var arrived = (AreaGridSession)_worldActor.Session!;
        var at = arrived.Chart.ToWorld(arrived.State.CommittedCell);
        if (!SameMapName(_readyMapName, pending.To.Name) || at != pending.Arrival) throw new InvalidOperationException($"AREA_ROUND_TRIP_ARRIVAL_{SameMapName(_readyMapName, pending.To.Name)}");
        return new(pending.To.Name, site.Script, pending.Arrival);
    }

    private sealed record RoundTripLeg(string To, int Script, AreaStepCell Arrival);
}
