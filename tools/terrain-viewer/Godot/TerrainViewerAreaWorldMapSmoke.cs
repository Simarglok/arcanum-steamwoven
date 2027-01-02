using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Session;
using Arcanum.Simulation.Travel;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-UI-048 native smoke (map mode on the start map, stage "worldmap", last): W opens the world map; a far area refuses its
// one-waypoint route; the nearest area whose route plans is added; Enter travels at the original's pace; the journey discovers
// the area, jumps the session clock by an hour per sector step, lands and loads the start map around the area, with the
// session carried and the actor at the landing. MIG12 S8 (ARC-DEV-127): the steps are the session's real-time events (the first 50 ms
// after Enter, each next 62 ms after it), which the smoke's own frame stamps move (an automated run has no live flow) while the open map
// holds the Menu pause (until MIG12 S7): the steps fall due behind it and only their jumps move game time. Prints counts and outcomes only.
public partial class ViewerToolsApp
{
    private async Task RunAreaWorldMapSmokeAsync()
    {
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-UI-048 native-smoke worldmap FAIL " + why);
            throw new InvalidOperationException("ARC-UI-048 world-map smoke: " + why);
        }
        if (_areaSession is null) { GD.Print("ARC-UI-048 native-smoke worldmap SKIP (no area session)"); return; }
        // Only the start map (runtime map 1) opens it; an interior skips without waiting for the data.
        if (_readyArea!.Snapshot.RuntimeMap != 1) { GD.Print($"ARC-UI-048 native-smoke worldmap SKIP (map {_readyMapName} is not the start map)"); return; }
        for (long until = 0; _worldMapData is null && SmokeWaiting(ref until);) { await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); AdoptWorldMapData(); }
        Require(_worldMapData is { Status: AreaWorldMapDataStatus.Ready, Data: not null }, "data " + _worldMapData?.Status + " " + _worldMapData?.Detail);
        // ARC-UI-073: the window's art reads beside the data; the stage waits for it so the window opens in its final look.
        for (long until = 0; _worldMapArtTask is { IsCompleted: false } && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        var artLook = AdoptWorldMapArt();
        var data = _worldMapData!.Data!;
        if (_readyArea!.Snapshot.RuntimeMap != data.StartRuntime) { GD.Print($"ARC-UI-048 native-smoke worldmap SKIP (map {_readyMapName} is not the start map)"); return; }
        var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused;
        _worldFocusSimulationForSelfTest = true; _worldFocused = true;
        var savedInterfaceHd = _gameSettings.HdInterface;
        // ARC-UI-2306: the bars stay up under the window (the note entry runs on the bottom strip), so the stage runs with them, as the game does.
        var savedBars = _gameBarForSelfTest;
        _gameBarForSelfTest = true;
        try
        {
            for (long until = 0; !(_gameBarPanel is { Visible: true } && Art(MapNoteEntry.BackgroundArt) is { Length: > 0 }) && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(_gameBarPanel is { Visible: true } && Art(MapNoteEntry.BackgroundArt) is { Length: > 0 }, "the bars and art 200 read");
            // ARC-UI-126: ARC_AREA_WORLDMAP_HD_VERIFY=1 runs the stage with the HD interface art of ARC_HD_PACK (the bar and sheet smokes' switch), for a native look.
            // ARC-UI-2993, ARC-UI-3143: the HD option is the Steamwoven layout (the composition's scale); the old value "generated" reads as 1.
            if (System.Environment.GetEnvironmentVariable("ARC_AREA_WORLDMAP_HD_VERIFY") is "1" or "generated")
            {
                Require(_canvas?.HdSource?.Pack is not null, "HD verification needs ARC_HD_PACK");
                _gameSettings = _gameSettings with { HdInterface = true };
                SyncInterfaceHd();
                Require(InterfaceHd.Enabled, "HD interface switch enabled for this isolated smoke");
            }
            var session = _areaSession!;
            // ARC-UI-084: a PC in a sector with a town map opens the town map and has no walkable world (WM5, WM6); the journey part below needs the
            // walkable one, so after the town checks the gate is left off (a PC walked out of the town would have it).
            if (!DebugMode && artLook is not null && PcTownMapNumber() > 0)
            {
                await RunWorldMapTownSmokeAsync();
                session = _areaSession!; // ARC-WORLD-4875: the town travel check quick-loads, so the session is a new one
                _worldMapTownGateOffForSmoke = true;
            }
            else GD.Print($"ARC-UI-084 native-smoke worldmap-town SKIP (debugMode={DebugMode}, art {(artLook is null ? "not read" : "read")}, town map {PcTownMapNumber()})");
            // ARC-UI-1940 (WM3, VC60): a hero in combat mode that the exit gate lets go (no NPC fights it here) opens the map and is out of combat mode; the refusal under attack is the "ai" stage's combat-exit step.
            if (session.QueryHero() is not null)
            {
                if (!HeroInCombatMode) ToggleCombatMode();
                Require(HeroInCombatMode, "the hero enters combat mode: " + _combatModeNotice);
                InventoryKey(Key.W);
                Require(WorldMapOpen && !HeroInCombatMode, $"W in combat mode opens the map and leaves combat mode: open={WorldMapOpen} combat={HeroInCombatMode} status={_worldMapStatus}");
                CloseWorldMapByPlayer();
                Require(!WorldMapOpen, "the map closed again");
                GD.Print("ARC-UI-1940 native-smoke worldmap-combat-exit PASS (W in combat mode opened the map and left combat mode)");
            }
            else GD.Print("ARC-UI-1940 native-smoke worldmap-combat-exit SKIP (no hero)");
            InventoryKey(Key.W);
            Require(WorldMapOpen && WorldModal && _worldMap is not null, "W opened the world map: " + _worldMapStatus);
            // ARC-DEV-050: the area list and Teleport exist only in debug mode.
            Require(_worldMapPanel!.DebugControlsShownForSelfTest() == DebugMode, $"area list and teleport shown={_worldMapPanel!.DebugControlsShownForSelfTest()} debugMode={DebugMode}");
            var map = _worldMap!;
            // ARC-UI-073: with the game's art read (and no debug mode) the window shows the original look: centred on the party, scrolled by
            // the compass' and the arrows' steps, clamped to the picture.
            Require(DebugMode || artLook is not null, "the world-map art read from the installed game");
            if (!DebugMode && artLook is not null)
            {
                var artView = _worldMapPanel!.ArtView;
                Require(_worldMapPanel.ArtMode && artView.Visible, "the window shows the original look");
                // ARC-UI-2993: the checks below are the 1:1 window units' ones (the original look, HD off); the HD option's picture scale has its own step after them.
                artView.SetPixelsPerUnitForSelfTest(1);
                _worldMapPanel.CentreOnParty();
                var max = AreaWorldMapArtLayout.MaxOffset(data.Width, data.Width);
                Require(artView.Offset == AreaWorldMapArtLayout.CentreOn(map.Position.X, map.Position.Y, max), $"opened centred on the party: offset {artView.Offset}");
                var scrollFrom = artView.Offset;
                Require(artView.ScrollBy(2, AreaWorldMapArtLayout.KeyStep) == (scrollFrom.X < max.X) && artView.Offset.Y == scrollFrom.Y,
                    $"an east step moved the view by 20 px or stopped at the edge: {scrollFrom} -> {artView.Offset}");
                for (var i = 0; i < 200; i++) artView.ScrollBy(7, AreaWorldMapArtLayout.CompassStep);
                Require(artView.Offset == (0, 0), "scrolling clamps at the north-west corner");
                for (var i = 0; i < 200; i++) artView.ScrollBy(3, AreaWorldMapArtLayout.CompassStep);
                Require(artView.Offset == max, "scrolling clamps at the south-east corner");
                _worldMapPanel.CentreOnParty();
                Require(artView.Offset == AreaWorldMapArtLayout.CentreOn(map.Position.X, map.Position.Y, max), "Home centres on the party");
                // ARC-UI-2993 (AC1, AC2): at the composition's scales the picture is drawn 1:1 in device pixels, so the view covers more picture pixels: Home centres on the party, the scroll
                // clamps at the larger visible area's corners, and the pointer over the party's picture pixel reads that pixel's sector (the same map pixel as before).
                foreach (var scale in new[] { 1.33, 1.8, 2.4, 3.6 })
                {
                    artView.SetPixelsPerUnitForSelfTest(scale);
                    var scaledMax = AreaWorldMapArtLayout.MaxOffset(data.Width, data.Width, scale);
                    _worldMapPanel.CentreOnParty();
                    Require(artView.Offset == AreaWorldMapArtLayout.CentreOn(map.Position.X, map.Position.Y, scaledMax, scale), $"HD scale {scale}: Home centres on the party: {artView.Offset}");
                    var partyAt = AreaWorldMapArtLayout.ToWindow(map.Position.X, map.Position.Y, artView.Offset, scale);
                    artView.PointerForSelfTest(new Vector2((float)(partyAt.X + .5 / scale), (float)(partyAt.Y + .5 / scale)));
                    Require(artView.ReadoutForSelfTest() == AreaWorldMapArtLayout.Readouts(map.Position.X, map.Position.Y, data.Width, artLook!.Content.Offsets.Longitude, artLook.Content.Offsets.Latitude),
                        $"HD scale {scale}: the pointer over the party's pixel reads its sector");
                    for (var i = 0; i < 200; i++) artView.ScrollBy(7, AreaWorldMapArtLayout.CompassStep);
                    Require(artView.Offset == (0, 0), $"HD scale {scale}: scrolling clamps at the north-west corner");
                    for (var i = 0; i < 200; i++) artView.ScrollBy(3, AreaWorldMapArtLayout.CompassStep);
                    Require(artView.Offset == scaledMax, $"HD scale {scale}: scrolling clamps at the south-east corner of the larger visible area: {artView.Offset} vs {scaledMax}");
                }
                artView.SetPixelsPerUnitForSelfTest(1);
                _worldMapPanel.CentreOnParty();
                // ARC-UI-134 (WM140): the lens shows the game view around the hero under the window, drawn over by art 198 when it read.
                for (var f = 0; f < 3; f++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                var (holeCorner, holeEdge) = artView.LensOnScreen;
                Require(_worldMapPanel.RoundViewShown && !artView.LensFrozen && holeEdge == AreaWorldMapArtLayout.Lens.Side * artView.Scale.X
                    && holeCorner.DistanceTo(artView.WindowPointForSelfTest(AreaWorldMapArtLayout.Lens.X, AreaWorldMapArtLayout.Lens.Y)) < .01f,
                    $"the lens shows the round view: shown={_worldMapPanel.RoundViewShown} frozen={artView.LensFrozen} origin={holeCorner} side={holeEdge}");
                Require(artView.HasLensArt == (artLook.Art.ContainsKey(AreaWorldMapArtLayout.LensArt)), "the lens art is drawn when it read");
                // A native look (ARC_WORLDMAP_SMOKE_SHOT): the frame with the live lens; the shot is original-derived and stays under local/.
                if (System.Environment.GetEnvironmentVariable("ARC_WORLDMAP_SMOKE_SHOT") is { Length: > 0 } lensShot)
                {
                    await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                    GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.ChangeExtension(lensShot, ".lens.png"));
                }
                // ARC-RENDER-3079: the 64 tiles and the continent picture keep the bitmaps' own sizes whatever the HD setting (the draws go into the original rectangles, so the dots, the hover box and the
                // clicks stay in the original's coordinates); with the HD setting on and the pack holding an entry for a bitmap that texture draws the redraw, otherwise the original pixels.
                var mapHdProblems = new List<string>();
                int mapHdTextures = 0, mapHdDrawing = 0;
                void CheckMapTexture(string name, Texture2D? texture, int side)
                {
                    if (texture is null) { mapHdProblems.Add($"{name}: no texture"); return; }
                    if (texture.GetWidth() != side || texture.GetHeight() != side) { mapHdProblems.Add($"{name}: {texture.GetWidth()}x{texture.GetHeight()}, expected {side}x{side}"); return; }
                    if (texture is HdInterfaceTexture) mapHdTextures++;
                    if (!InterfaceHd.Enabled || InterfaceHd.Pack is not { } mapPack) return;
                    var (ok, detail) = WorldMapHd.Check(texture, mapPack, side);
                    if (!ok) mapHdProblems.Add($"{name}: {detail}");
                    else if (detail == "HD") mapHdDrawing++;
                }
                for (var tileIndex = 0; tileIndex < artLook.Tiles.Count; tileIndex++) CheckMapTexture($"tile {tileIndex}", artLook.Tiles[tileIndex], AreaWorldMapArtLayout.TileSize);
                if (artLook.Zoomed is not null) CheckMapTexture("continent picture", artLook.Zoomed, AreaWorldMapArtLayout.ZoomedSize);
                Require(mapHdProblems.Count == 0, "the world-map bitmaps keep their sizes and draw HD where the pack has an entry: " + string.Join("; ", mapHdProblems.Take(4)));
                GD.Print($"ARC-RENDER-3079 native-smoke worldmap-hd PASS tiles={artLook.Tiles.Count} hd-capable={mapHdTextures} drawing-hd={mapHdDrawing} hd={InterfaceHd.Enabled} pack={(InterfaceHd.Pack?.Id ?? "-")}");
                // ARC-UI-3154: the window's own picture scale. With the HD world map (the HD option on and a pack redraw for every tile) the tiles draw at the composition's scale, so the picture
                // scale is 1 and the view shows the original's part of the map; otherwise the stopgap of ARC-UI-2993 stays (1:1 device pixels in the Steamwoven layout, 1 in the original look).
                artView.SetPixelsPerUnitForSelfTest(null);
                var tilesHdCount = artLook.Tiles.Count(t => InterfaceHd.Enabled && InterfaceHd.Pack is { } tilePack && WorldMapHd.Check(t, tilePack, AreaWorldMapArtLayout.TileSize) is (true, "HD"));
                var expectHdTiles = artLook.Tiles.Count > 0 && tilesHdCount == artLook.Tiles.Count;
                var expectUnit = !expectHdTiles && AreaGameBarPanel.SteamwovenOn ? Math.Max(.25, artView.DeviceScale()) : AreaWorldMapArtLayout.OriginalPixelsPerUnit;
                Require(artView.HdTilesDrawn == expectHdTiles && Math.Abs(artView.PixelsPerUnit - expectUnit) < 1e-9,
                    $"the window's picture scale follows the HD world map: hd-tiles={artView.HdTilesDrawn} (expected {expectHdTiles}, {tilesHdCount}/{artLook.Tiles.Count} tiles HD) pixels per unit {artView.PixelsPerUnit:0.###} (expected {expectUnit:0.###}) steamwoven={AreaGameBarPanel.SteamwovenOn}");
                GD.Print($"ARC-UI-3154 native-smoke worldmap-scale PASS hd-tiles={artView.HdTilesDrawn} pixels-per-unit={artView.PixelsPerUnit:0.###} steamwoven={AreaGameBarPanel.SteamwovenOn}");
                artView.SetPixelsPerUnitForSelfTest(1);
                _worldMapPanel.CentreOnParty();
                GD.Print($"ARC-UI-073 native-smoke worldmap-art PASS offset={artView.Offset} max={max}");
                await WorldMapWindowArtAsync("worldmap", artView);
                // ARC-UI-133 (WM36): through the real pointer route (so an input layer over the hole would be seen), a left release in the PC lens closes the
                // window and a press, or a release just outside the square, does not; the key W opens it again.
                async Task LensFrames()
                {
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                }
                // ARC-UI-3902: the engine can take a held press away at any frame (see BarSmokePointer): no frame runs between a press and its release.
                void LensButton(Vector2 at, bool pressed) =>
                    GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = pressed, Position = at, GlobalPosition = at, ButtonMask = pressed ? MouseButtonMask.Left : 0 });
                async Task LensClick(Vector2 at) { LensButton(at, true); LensButton(at, false); await LensFrames(); }
                var (lensX, lensY, lensSide) = AreaWorldMapArtLayout.Lens;
                await LensFrames();
                var lensCentre = artView.WindowPointForSelfTest(lensX + lensSide / 2.0, lensY + lensSide / 2.0);
                var lensCorner = artView.WindowPointForSelfTest(lensX + 2, lensY + 2);
                foreach (var outside in new[] { (lensX + lensSide, lensY + 40), (lensX + 40, lensY + lensSide), (lensX - 1, lensY + 40), (lensX + 40, lensY - 1) })
                {
                    var lensAt = artView.WindowPointForSelfTest(outside.Item1 + .5, outside.Item2 + .5);
                    await LensClick(lensAt);
                    Require(WorldMapOpen, $"a click just outside the lens at window {outside} left the map open");
                }
                LensButton(lensCentre, true);
                Require(WorldMapOpen, "a press in the lens does not close the map");
                LensButton(lensCentre, false);
                await LensFrames();
                Require(!WorldMapOpen && !WorldModal && !_worldMapPanel!.Visible, "a left release in the lens closed the map");
                InventoryKey(Key.W);
                Require(WorldMapOpen && WorldModal && _worldMap is not null, "W opened the map again: " + _worldMapStatus);
                map = _worldMap!;
                await LensFrames();
                await LensClick(lensCorner);
                Require(!WorldMapOpen, "a corner of the lens square, outside the round ring, closes the map as well (the test is a square)");
                InventoryKey(Key.W);
                Require(WorldMapOpen && WorldModal && _worldMap is not null, "W opened the map after the corner click: " + _worldMapStatus);
                map = _worldMap!;
                GD.Print("ARC-UI-133 native-smoke worldmap-lens PASS");
            }
            else GD.Print($"ARC-UI-073 native-smoke worldmap-art SKIP (debugMode={DebugMode}, art {(artLook is null ? "not read" : "read")})");
            var here = WorldTravelGeometry.Location(map.Position, data.Width);
            var byDistance = Enumerable.Range(1, data.TravelAreas.Count - 1)
                .Where(a => WorldTravelGeometry.Distance(data.TravelAreas[a].Location, here) > data.TravelAreas[a].Radius)
                .OrderBy(a => WorldTravelGeometry.Distance(data.TravelAreas[a].Location, here)).ToArray();
            // The farthest placed area: its straight route meets mountains or water it cannot pass around.
            var far = byDistance.Last(a => data.TravelAreas[a].Radius > 0 && data.TravelAreas[a].Location != default);
            await WorldMapRefusalAsync(601, () => WorldMapWaypoint(() => map.AddArea(far), $"area {far}"));
            Require(map.Waypoints.Count == 0 && _worldMapPanel!.MessageForSelfTest() is null or "", $"far area {far} refused with no words on the map: {_worldMapPanel!.MessageForSelfTest()}");
            var target = 0;
            // An area of negative radius is never discovered by travel (WT3): the target is one that can be. An unknown target is preferred (the journey then discovers it).
            // A click within 320 tiles of a KNOWN area snaps onto that area's location (WT4, 0x4CB2A0), and a segment whose end snaps back onto the start's own sector plans no route (601);
            // the map chain's talk stage learns areas 1 and 2 through a real dialogue, so after it the unknown areas near the start all snap there (ARC-DEV-320).
            // Then the nearest known area that plans is the target: its end is its own location, where the last step may take no hour (the clock check below allows for it).
            var refused = new List<string>();
            foreach (var area in byDistance.Where(a => data.TravelAreas[a].Radius > 0).OrderBy(a => session.IsAreaKnown(a)))
            {
                var refusal = map.AddArea(area);
                if (refusal != AreaWorldMapRefusal.None) { refused.Add($"{area}:{refusal}"); continue; }
                target = area; break;
            }
            Require(target > 0, $"no area plans from here {map.Position}; known {string.Join(",", session.QueryKnownAreas())}; refused {string.Join(" ", refused.Take(12))}");
            RenderWorldMap(null);
            if (!DebugMode && _worldMapPanel!.ArtMode)
            {
            // ARC-UI-083: a marker for each known area; the pointer over one shows its description and the readouts; Z and the buttons switch the kind.
                // A new game knows no area: one that is neither the target nor the far one is found now, as a journey's step finds one (WM11).
                var probe = byDistance.First(a => a != target && a != far && !session.IsAreaKnown(a) && data.TravelAreas[a].Location != default);
                // WM11: the markers of the areas known at the open come from the last area down to 1; one found since is appended (the chain's talk stage may have made some known, ARC-DEV-320).
                var knownAtOpen = Enumerable.Range(1, data.TravelAreas.Count - 1).Where(session.IsAreaKnown).OrderByDescending(a => a).ToArray();
                session.DiscoverArea(session.Version, probe); session.ClearLastDiscoveredArea(session.Version);
                RenderWorldMap(null);
                var known = knownAtOpen.Concat(Enumerable.Range(1, data.TravelAreas.Count - 1).Where(a => session.IsAreaKnown(a) && !knownAtOpen.Contains(a))).ToArray();
                var artView = _worldMapPanel.ArtView;
                var max = AreaWorldMapArtLayout.MaxOffset(data.Width, data.Width);
                Require(artView.MarkersForSelfTest().SequenceEqual(known), $"a marker for each known area, the last first (then the later ones): {string.Join(",", artView.MarkersForSelfTest())} vs {string.Join(",", known)}");
                var descriptions = new List<string?>();
                void Collect(string? text) => descriptions.Add(text);
                _worldMapPanel.DescriptionRequested += Collect;
                var marked = artView.MarkersForSelfTest()[0];
                var markedPixel = WorldTravelGeometry.Pixel(data.TravelAreas[marked].Location, data.Width);
                artView.SetOffsetForSelfTest(AreaWorldMapArtLayout.CentreOn(markedPixel.X, markedPixel.Y, max));
                var at = AreaWorldMapArtLayout.ToWindow(markedPixel.X, markedPixel.Y, artView.Offset);
                artView.PointerForSelfTest(new Vector2(at.X, at.Y));
                Require(descriptions.Count == 1 && descriptions[0] == data.Areas.Areas[marked].Description, $"the marker's description is asked for: {string.Join("|", descriptions)}");
                // ARC-UI-4072 (WM60, OH23): the message window shows it alone, without an icon.
                void Written(string? text, string what)
                {
                    var view = _gameBarPanel!.MessageLog;
                    Require(view.ShownKindForSelfTest() == AreaMessageKind.Name && view.ShownTextForSelfTest() == text && view.DrawnTextsForSelfTest() == 1
                        && view.IconForSelfTest() is null, $"{what}: {view.ShownKindForSelfTest()} '{view.ShownTextForSelfTest()}' icon {view.IconForSelfTest()}");
                }
                Written(descriptions[0], "the marker's description");
                var (west, south) = artView.ReadoutForSelfTest()!.Value;
                var expectedReadouts = AreaWorldMapArtLayout.Readouts(markedPixel.X, markedPixel.Y, data.Width, artLook!.Content.Offsets.Longitude, artLook.Content.Offsets.Latitude);
                Require((west, south) == expectedReadouts, $"the readouts name the sector: {west} / {south}");
                artView.PointerForSelfTest(new Vector2(at.X + 60, at.Y + 60));
                Require(descriptions.Count == 2 && descriptions[1] is null, "leaving the marker clears its description");
                _worldMapPanel.DescriptionRequested -= Collect;
                // ARC-UI-4072: a project text longer than the area's width, broken into lines.
                const string longDescription = "A synthetic place with a description long enough to be broken into several lines of the message window, "
                    + "as the original's text draw breaks it at the width of the text area.";
                artView.DescribeForSelfTest(longDescription);
                Written(longDescription, "a long description");
                if (System.Environment.GetEnvironmentVariable("ARC_WORLDMAP_SMOKE_DESCRIPTION") is { Length: > 0 } prefix)
                {
                    await Shot(prefix + "-long.png");
                    artView.DescribeForSelfTest(descriptions[0]);
                    await Shot(prefix + "-short.png");
                }
                artView.DescribeForSelfTest(null);
                var mapOffset = artView.Offset;
                async Task Shot(string? path)
                {
                    if (path is null) return;
                    for (var f = 0; f < 4; f++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                    using var image = GetViewport().GetTexture().GetImage();
                    image.SavePng(path);
                }
                var shot = System.Environment.GetEnvironmentVariable("ARC_WORLDMAP_SMOKE_SHOT") is { Length: > 0 } path ? path : null;
                // ARC-UI-2993, ARC-UI-3154: a local capture of the map view for the owner. ARC_WORLDMAP_SMOKE_SIZE=WIDTHxHEIGHT sets the display; ARC_WORLDMAP_SMOKE_PICTURE=before draws the picture of
                // the stopgap (1:1 in device pixels, the view shows more of the map), anything else draws the window's own picture scale (with the HD world map the tiles at the composition's
                // scale, the original's view area); the view is centred on the marked area.
                if (shot is not null)
                {
                    var captureSizeText = System.Environment.GetEnvironmentVariable("ARC_WORLDMAP_SMOKE_SIZE")?.Split('x');
                    var picked = captureSizeText is [var cw, var ch] && int.TryParse(cw, out var captureWidth) && int.TryParse(ch, out var captureHeight) && captureWidth >= 800 && captureHeight >= 600 ? new Vector2I(captureWidth, captureHeight) : (Vector2I?)null;
                    var displayBefore = SmokeViewportSize();
                    if (picked is { } pickedSize) { await SetSmokeWindowSizeAsync(pickedSize); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
                    artView.SetPixelsPerUnitForSelfTest(System.Environment.GetEnvironmentVariable("ARC_WORLDMAP_SMOKE_PICTURE") == "before" ? Math.Max(.25, artView.DeviceScale()) : null);
                    artView.SetOffsetForSelfTest(AreaWorldMapArtLayout.CentreOn(markedPixel.X, markedPixel.Y, artView.MaxOffset, artView.PixelsPerUnit));
                    GD.Print($"ARC-UI-2993 world-map capture display {GetViewport().GetVisibleRect().Size} window scale {artView.Scale.X:0.###} pixels per unit {artView.PixelsPerUnit:0.###}");
                    await Shot(shot);
                    artView.SetPixelsPerUnitForSelfTest(1);
                    artView.SetOffsetForSelfTest(mapOffset);
                    if (picked is not null) await SetSmokeWindowSizeAsync(displayBefore);
                }
                else await Shot(shot);
                _worldMapPanel.ToggleKind();
                Require(artView.Kind == AreaWorldMapKind.Continent && !artView.ScrollBy(2, AreaWorldMapArtLayout.KeyStep), "Z shows the continent view, which does not scroll");
                await Shot(shot is null ? null : System.IO.Path.ChangeExtension(shot, ".continent.png"));
                CheckMapArrows(artView, mapOffset);
                _worldMapPanel.ToggleKind();
                Require(artView.Kind == AreaWorldMapKind.Map && artView.Offset == mapOffset, "Z again shows the map view where it was left");
                CheckMapArrows(artView, mapOffset);
                GD.Print("ARC-UI-083 native-smoke worldmap-names PASS probe=" + probe + " markers=" + artView.MarkersForSelfTest().Count);

                // ARC-UI-085: the waypoint list as the original handles it (WM95–WM104): a press on a waypoint selects it, disarms and starts the drag; the drag scrolls
                // the view near its edge and never moves the waypoint; the left release re-arms; a right release removes the selected waypoint.
                Require(map.Waypoints.Count == 1 && map.Selected == 0 && artView._armed && !artView._dragging, $"one waypoint, selected, armed: {map.Waypoints.Count} {map.Selected}");
                var clicked = map.Waypoints[0].Pixel;
                artView.SetOffsetForSelfTest(AreaWorldMapArtLayout.CentreOn(clicked.X, clicked.Y, max));
                var pressAt = AreaWorldMapArtLayout.ToWindow(clicked.X, clicked.Y, artView.Offset);
                artView.LeftForSelfTest(new Vector2(pressAt.X, pressAt.Y), true);
                Require(map.Waypoints.Count == 1 && !artView._armed && artView._dragging, "a press on the waypoint selects it, disarms and starts the drag");
                artView.LeftForSelfTest(new Vector2(pressAt.X, pressAt.Y), true);
                Require(map.Waypoints.Count == 1, "a second press while disarmed adds nothing");
                var dragFrom = artView.Offset;
                var view = AreaWorldMapArtLayout.View;
                artView.DragForSelfTest(new Vector2(view.X + 5, view.Y + view.Height / 2));
                Require(artView.Offset.X == Math.Max(0, dragFrom.X - AreaWorldMapArtLayout.DragStep) && artView.Offset.Y == dragFrom.Y, $"the west edge scrolls the view 50 px: {dragFrom} -> {artView.Offset}");
                artView.DragForSelfTest(new Vector2(view.X + view.Width / 2, view.Y + view.Height / 2));
                Require(artView.Offset.X == Math.Max(0, dragFrom.X - AreaWorldMapArtLayout.DragStep), "the middle of the view does not scroll");
                Require(map.Waypoints[0].Pixel == clicked, "the drag does not move the waypoint");
                artView.LeftForSelfTest(new Vector2(pressAt.X, pressAt.Y), false);
                Require(artView._armed && !artView._dragging && map.Waypoints.Count == 1, "the release re-arms and ends the drag");
                artView.RightReleaseForSelfTest();
                Require(map.Waypoints.Count == 0 && map.Selected == -1, "a right release removes the selected waypoint");
                RenderWorldMap(null);
                Require(map.AddArea(target) == AreaWorldMapRefusal.None && map.Selected == 0, "the target waypoint is back, selected");
                RenderWorldMap(null);
                // ARC-UI-105 (WM98): a right release in the continent view removes the last waypoint too (when the picture is there to show it).
                if (artView.ToggleKind())
                {
                    Require(artView.Kind == AreaWorldMapKind.Continent, "Z shows the continent view for the right release");
                    artView.RightReleaseForSelfTest();
                    Require(map.Waypoints.Count == 0, "a right release in the continent view removes the waypoint");
                    artView.ToggleKind();
                    Require(map.AddArea(target) == AreaWorldMapRefusal.None && map.Selected == 0, "the target waypoint is back again");
                    RenderWorldMap(null);
                }
                // ARC-UI-110 (Steamwoven rules): the note quill in the map view and the continent view, as the town map has it (ARC-UI-106): Q enters it (the waypoint selection is
                // cleared, the waypoints stay), a press on empty ground starts a note whose text Enter keeps, a press on a note edits it and an empty text deletes it; Escape
                // cancels; the right release only leaves the quill; the session keeps each view's list apart; with the quill off a hovered note shows its text.
                {
                    var panel = _worldMapPanel;
                    // A window point of the current view whose picture pixel has no area marker near it (a marker's hover would win over a note's).
                    Vector2 ClearPoint(AreaWorldMapKind kind)
                    {
                        var half = kind == AreaWorldMapKind.Map ? AreaWorldMapArtLayout.HoverHalf : AreaWorldMapArtLayout.ZoomedHoverHalf;
                        foreach (var (dx, dy) in new[] { (0, 0), (90, 0), (-90, 0), (0, 80), (0, -80), (90, 80), (-90, -80) })
                        {
                            var point = kind == AreaWorldMapKind.Map ? new Vector2(view.X + view.Width / 2 + dx, view.Y + view.Height / 2 + dy)
                                : new Vector2(AreaWorldMapArtLayout.Zoomed.X + AreaWorldMapArtLayout.Zoomed.Width / 2 + dx, AreaWorldMapArtLayout.Zoomed.Y + AreaWorldMapArtLayout.Zoomed.Height / 2 + dy);
                            var pixel = kind == AreaWorldMapKind.Map ? AreaWorldMapArtLayout.ToPicture(point.X, point.Y, artView.Offset) : AreaWorldMapArtLayout.ZoomedToPicture(point.X, point.Y, data.Width);
                            if (pixel is not { } found) continue;
                            var near = artView.MarkersForSelfTest().Any(area => WorldTravelGeometry.Pixel(data.TravelAreas[area].Location, data.Width) is var m
                                && Math.Abs(m.X - found.X) <= half + 2 && Math.Abs(m.Y - found.Y) <= half + 2);
                            if (!near) return point;
                        }
                        throw new InvalidOperationException("ARC-UI-110 world-map quill smoke: no marker-free point in the view");
                    }
                    async Task QuillCycle(AreaWorldMapKind kind, int sessionView)
                    {
                        var notes = artView.NotesForSelfTest(kind)!;
                        var count = notes.Count;
                        Require(!panel.QuillActive && artView.Kind == kind && count == 0, $"{kind}: the quill starts off and the view holds no note");
                        var waypoints = map.Waypoints.Count;
                        InventoryKey(Key.Q);
                        Require(panel.QuillActive && map.Selected == -1 && map.Waypoints.Count == waypoints, $"{kind}: Q entered the quill, cleared the selection and kept the waypoints");
                        var spot = ClearPoint(kind);
                        artView.LeftForSelfTest(spot, true); artView.LeftForSelfTest(spot, false);
                        Require(panel.EditingNote && artView._editIndex == -1 && map.Waypoints.Count == waypoints && artView.Kind == kind, $"{kind}: a quill press on empty ground opens a new note's text entry (no waypoint added, no zoom): available={panel.NoteEntryAvailable?.Invoke()} bars={_gameBarPanel is { Visible: true }} font={_worldMapArtLook?.Font is not null} art200={Art(MapNoteEntry.BackgroundArt) is { Length: > 0 }} message=\"{artView._message}\"");
                        // ARC-UI-2306 (BM4): the entry runs on the bottom strip in bar mode 6: art 200, the three buttons and the marker radio group.
                        SyncMapNoteEntry();
                        Require(MapNoteViewForSelfTest is { } strip && strip.BackgroundForSelfTest() is not null && _mapNote.IsOpen && _mapNote.Text == ""
                            && MapNoteEntry.Buttons.All(b => strip.ButtonCentreForSelfTest(b.Action) is not null) && MapNoteEntry.Markers.All(m => strip.MarkerCentreForSelfTest(m.Type) is not null),
                            $"{kind}: the entry runs on the bottom strip (art 200, three buttons, three markers)");
                        // A native look (ARC_WORLDMAP_SMOKE_SHOT): the entry with a typed text and the skull chosen; original-derived, kept under the thread, never committed.
                        if (kind == AreaWorldMapKind.Map && System.Environment.GetEnvironmentVariable("ARC_WORLDMAP_SMOKE_SHOT") is { Length: > 0 } noteShot)
                        {
                            TypeMapNoteForSelfTest("Camp by the old mill"); _mapNote.Select(1); SyncMapNoteEntry();
                            for (var f = 0; f < 4; f++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                            using var image = GetViewport().GetTexture().GetImage();
                            image.SavePng(System.IO.Path.ChangeExtension(noteShot, ".note-entry.png"));
                            _mapNote.Select(0); SyncMapNoteEntry();
                        }
                        // ARC-UI-4919: with the note entry focused, H is the letter: it types "h", the HD value does not move and the entry stays open.
                        {
                            var hGeneration = _canvas!.VisualGeneration; var hSaved = _gameSettings.HdInterface; var before = _mapNote.Text;
                            foreach (var down in new[] { true, false })
                            {
                                using var h = new InputEventKey { Keycode = Key.H, PhysicalKeycode = Key.H, Unicode = 'h', Pressed = down };
                                _Input(h);
                            }
                            Require(_canvas.VisualGeneration == hGeneration && _gameSettings.HdInterface == hSaved && panel.EditingNote && _mapNote.Text == before + "h",
                                $"{kind}: H in the note entry typed a letter and did not toggle (text \"{_mapNote.Text}\", generation {hGeneration} -> {_canvas.VisualGeneration})");
                            GD.Print($"ARC-UI-4919 H in the {kind} note entry: typed, no toggle");
                        }
                        TypeMapNoteForSelfTest("abc");
                        MapNoteButtonReleased(MapNoteAction.Clear, true);
                        Require(_mapNote.IsOpen && _mapNote.Text == "" && panel.EditingNote, $"{kind}: Clear empties the text and the entry stays open");
                        TypeMapNoteForSelfTest("xyz");
                        MapNoteButtonReleased(MapNoteAction.Cancel, true);
                        Require(_mapNote.IsOpen && _mapNote.Text == _mapNote.Saved && panel.EditingNote, $"{kind}: Cancel puts the opened text back and the entry stays open");
                        MapNoteMarkerReleased(2, true);
                        Require(_mapNote.Marker == 2 && artView._editType == 0, $"{kind}: the marker chosen while the entry is open is for the next note, not this one");
                        _mapNote.Select(0);
                        TypeMapNoteForSelfTest("Smoke quill note");
                        InventoryKey(Key.Enter);
                        Require(!panel.EditingNote && notes.Count == 1 && notes.Items[0].Text == "Smoke quill note" && notes.Items[0].Type == 0 && notes.Items[0].Flags == AreaTownNotes.PlayerFlags, $"{kind}: Enter keeps the new note (marker 0, flags 0)");
                        // ARC-UI-2330: the kept note (marker 0) is drawn with the note art 142 of its type, and the type arts all read with the look.
                        Require(AreaWorldMapArtLayout.NoteArtOf(notes.Items[0].Type) == 142 && AreaWorldMapArtLayout.NoteTypeArts.All(n => _worldMapArtLook?.Art.ContainsKey(n) == true),
                            $"{kind}: a note of type 0 is drawn with art 142 and the four note arts are read");
                        Require(session.QueryMapNotes(sessionView) is { } kept && kept.Notes.Count == 1 && kept.Notes[0].Text == "Smoke quill note"
                            && session.QueryMapNotes(sessionView == SessionStoryLimits.MapNoteView ? SessionStoryLimits.ContinentNoteView : SessionStoryLimits.MapNoteView) is null, $"{kind}: the session keeps this view's note alone");
                        artView.LeftForSelfTest(spot, true); artView.LeftForSelfTest(spot, false);
                        Require(panel.EditingNote && artView._editIndex == 0 && artView.NoteEditTextForSelfTest() == "Smoke quill note", $"{kind}: a quill press on the note opens its text");
                        TypeMapNoteForSelfTest("Edited");
                        InventoryKey(Key.Escape);
                        Require(!panel.EditingNote && notes.Items[0].Text == "Edited" && !MainMenuOpen, $"{kind}: Escape leaves the entry, keeps the typed text of the note (0x564070) and opens no menu");
                        artView.LeftForSelfTest(spot, true); artView.LeftForSelfTest(spot, false);
                        TypeMapNoteForSelfTest("Edited again");
                        InventoryKey(Key.Enter);
                        Require(notes.Items[0].Text == "Edited again" && session.QueryMapNotes(sessionView)!.Notes[0].Text == "Edited again", $"{kind}: Enter keeps the edited text");
                        RequireNoQuillInOriginal(session, artView, kind, 0, spot, Require);
                        // The quill's press leaves the hover off; with the quill off the note shows its text unless a marker lies under the pointer.
                        artView.PointerForSelfTest(spot);
                        Require(artView._hoverNote == -1, $"{kind}: the hover is off with the quill");
                        artView.RightReleaseForSelfTest();
                        Require(!panel.QuillActive && map.Waypoints.Count == waypoints, $"{kind}: the right release only leaves the quill and removes no waypoint");
                        var texts = new List<string?>();
                        void Collect(string? text) => texts.Add(text);
                        panel.DescriptionRequested += Collect;
                        artView.PointerForSelfTest(spot + new Vector2(0, 1));
                        panel.DescriptionRequested -= Collect;
                        Require(artView._hoverNote == 0 && texts.Count > 0 && texts[^1] == "Edited again", $"{kind}: the pointer over the note asks for its text: {string.Join("|", texts)}");
                        InventoryKey(Key.Q);
                        artView.LeftForSelfTest(spot, true); artView.LeftForSelfTest(spot, false);
                        TypeMapNoteForSelfTest("  ");
                        InventoryKey(Key.Enter);
                        Require(notes.Count == 0 && session.QueryMapNotes(sessionView) is null, $"{kind}: an empty text deletes the note and the session drops the empty list");
                        // A note stays in the session across the window: put one, close, reopen.
                        _mapNote.Select(2);
                        artView.LeftForSelfTest(spot, true); artView.LeftForSelfTest(spot, false);
                        TypeMapNoteForSelfTest("Kept");
                        InventoryKey(Key.Enter);
                        Require(notes.Count == 1, $"{kind}: a note is back for the reopen check");
                        Require(notes.Items[0].Type == 2, $"{kind}: a new note takes the marker the radio group holds when it is made");
                        // ARC-UI-2330, ARC-UI-2445 look (ARC_WORLDMAP_SMOKE_SHOT): one note of each type next to the kept one, drawn with the arts of their types and their labels
                        // ("after") and without the labels ("before"); original-derived, kept under the thread, never committed. The extra notes go again.
                        if (kind == AreaWorldMapKind.Map && System.Environment.GetEnvironmentVariable("ARC_WORLDMAP_SMOKE_SHOT") is { Length: > 0 } typeShot)
                        {
                            var first = notes.Items[0];
                            for (int t = 0, slot = 0; t < 4; t++) if (t != first.Type) Require(notes.AddByQuill(Math.Max(0, first.PixelX + new[] { -60, 0, 60 }[slot]), Math.Max(0, first.PixelY + new[] { -45, 45, -45 }[slot++]), "type " + t, t), "the type look note was added");
                            for (var pass = 0; pass < 2; pass++)
                            {
                                artView.NoteLabelsOffForSelfTest = pass == 1; // ARC-UI-2445: before = art of the type, no labels (the #2330 look); after = art and label
                                artView.RedrawForSelfTest();
                                for (var f = 0; f < 4; f++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                                using var typeImage = GetViewport().GetTexture().GetImage();
                                typeImage.SavePng(System.IO.Path.ChangeExtension(typeShot, pass == 0 ? ".notes-after.png" : ".notes-before.png"));
                            }
                            artView.NoteLabelsOffForSelfTest = false;
                            while (notes.Count > 1) notes.EditByQuill(notes.Count - 1, " ");
                            Require(notes.Count == 1 && notes.Items[0].Text == "Kept", "the type look notes are gone again");
                        }
                        _mapNote.Select(0);
                        InventoryKey(Key.Q);
                        Require(!panel.QuillActive, $"{kind}: Q left the quill");
                    }
                    await QuillCycle(AreaWorldMapKind.Map, SessionStoryLimits.MapNoteView);
                    // The list a window opened later is given is read from the session (a reopen would also drop the journey's waypoints, so the read is made directly).
                    Require(MapNotesOf(session, SessionStoryLimits.MapNoteView) is { Count: 1 } reread && reread.Items[0].Text == "Kept" && MapNotesOf(session, SessionStoryLimits.ContinentNoteView).Count == 0,
                        "the list a reopened window reads comes from the session");
                    session.RecordMapNotes(session.Version, SessionStoryLimits.MapNoteView, AreaTownNotes.FirstId, []);
                    if (!artView.ToggleKind()) GD.Print("ARC-UI-110 native-smoke worldmap-quill continent SKIP (the continent picture is not there)");
                    else
                    {
                        await QuillCycle(AreaWorldMapKind.Continent, SessionStoryLimits.ContinentNoteView);
                        // A kind switch ends the quill (WM103).
                        InventoryKey(Key.Q);
                        Require(panel.QuillActive, "Q entered the quill again in the continent view");
                        artView.ToggleKind();
                        Require(!panel.QuillActive && artView.Kind == AreaWorldMapKind.Map, "Z leaves the quill with the kind switch");
                        session.RecordMapNotes(session.Version, SessionStoryLimits.ContinentNoteView, AreaTownNotes.FirstId, []);
                    }
                    // The quill stays on for the journey's Enter below, which must leave it as the Travel button does.
                    Require(artView.Kind == AreaWorldMapKind.Map && !panel.QuillActive, "the map view is shown, quill off");
                    InventoryKey(Key.Q);
                    Require(panel.QuillActive, "Q entered the quill before Enter");
                    GD.Print("ARC-UI-110 native-smoke worldmap-quill PASS");
                }
                GD.Print("ARC-UI-085 native-smoke worldmap-waypoints PASS");
            }
            var (steps, hours) = map.Estimate();
            var before = session.QueryClockSnapshot().GameTimestampMs;
            var realBefore = session.QueryFrameClocks().RealMs;
            var wasKnown = session.IsAreaKnown(target);
            var toldLast = session.QueryLastDiscoveredArea();
            var started = System.Environment.TickCount64;
            // ARC-MAGIC-059 (0x565140 → 0x457450): entering the travel state ends the spells the hero maintains. A maintained spell of the hero (any data spell the stage can start; the stage tolerates a map with no spell data) is running when Enter is pressed.
            var heroSpell = SpellCasterNow() is not null && _spellRecords is { Length: > 0 } ? StartMaintainedSpellForSmoke(session, SessionSpellCaster.Hero) : null;
            if (heroSpell is null) { Require(session.QueryHero() is null, "a hero is present, so the cast host and a maintainable spell must be too"); GD.Print("ARC-MAGIC-059 native-smoke worldmap-demaintain NONE (no hero)"); }
            else Require(session.QuerySpellRuns()[heroSpell.Value.Run] is not null, "the hero's maintained spell runs before Enter");
            InventoryKey(Key.Enter);
            Require(map.Travelling && session.QueryRealStep(SessionRealStep.WorldMapStep) is not null, "Enter started the journey and scheduled its first step");
            var travelSong = RequireTravelMusicForSmoke("Enter");
            if (heroSpell is { } spell)
            {
                // The ending is told when the cast host is next idle; the frame step's pass (the same TickAreaClock the journey's frames use) carries it.
                for (long until = 0; session.QuerySpellRuns()[spell.Run] is not null && SmokeWaiting(ref until);) { await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); TickAreaClock((long)Time.GetTicksMsec()); }
                Require(session.QuerySpellRuns()[spell.Run] is null && session.QueryMaintainBar().SlotOf(spell.Run) is null, $"the travel start ended the hero's maintained spell {spell.Spell.Data.Number} (run {spell.Run}: {session.QuerySpellRuns()[spell.Run]?.Action.ToString() ?? "gone"})");
                GD.Print($"ARC-MAGIC-059 native-smoke worldmap-demaintain PASS spell={spell.Spell.Data.Number}");
            }
            // ARC-UI-134 (WM141): the journey turns the lens black (mode 2: a black square with art 198), the live view is off until it ends.
            if (_worldMapPanel!.ArtMode)
            {
                for (var f = 0; f < 3; f++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                Require(_worldMapPanel.ArtView.LensFrozen && !_worldMapPanel.RoundViewShown, $"the journey blackens the lens: frozen={_worldMapPanel.ArtView.LensFrozen} view={_worldMapPanel.RoundViewShown}");
                if (System.Environment.GetEnvironmentVariable("ARC_WORLDMAP_SMOKE_SHOT") is { Length: > 0 } travelShot)
                {
                    await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                    GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.ChangeExtension(travelShot, ".travel.png"));
                }
            }
            if (!DebugMode && _worldMapPanel.ArtMode) Require(!_worldMapPanel.QuillActive, "Enter left the quill on as it started the journey (ARC-UI-110)");
            var behindPause = 0;
            var followed = new HashSet<(int, int)>();
            // ARC-DEV-126 (MIG12 S7): Escape on the open map opens the in-play menu over it (kind 3), it does not end the journey; the travel steps run
            // behind the menu's pause and their time jumps still land, while ordinary game time stands still. The map itself is no pause.
            var menuState = 0; var pausedReal = 0L; var menuGameAtOpen = 0L; var menuJumpsAtOpen = 0L; var menuGameGained = 0L; var menuJumps = 0L; var menuTravelling = false;
            // The journey runs on real time (one step per StepRealMs); the bound is its own pace plus the margin of a wait that will not end.
            var journeyBoundMs = WorldJourney.FirstStepRealMs + steps * WorldJourney.StepRealMs + 300_000L;
            for (long until = 0, pass = 0; WorldMapOpen && SmokeWaiting(ref until, journeyBoundMs); pass++)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                var realBeforeTick = session.QueryFrameClocks().RealMs;
                TickAreaClock((long)Time.GetTicksMsec());
                if (map.Travelling) RequireNoWorldLoopForSmoke("on the way");
                if (map.Travelling && _worldMapPanel!.ArtMode && _worldMapPanel.ArtView is { Kind: AreaWorldMapKind.Map } view)
                {
                    var middle = AreaWorldMapArtLayout.CentreOn(map.Position.X, map.Position.Y, view.MaxOffset, view.PixelsPerUnit);
                    Require(view.Offset == middle, $"the map follows the party: step {map.Steps} at {map.Position}, offset {view.Offset}, centred {middle}");
                    if (followed.Add(view.Offset) && map.Steps == steps / 2 && System.Environment.GetEnvironmentVariable("ARC_WORLDMAP_SMOKE_SHOT") is { Length: > 0 } wayShot)
                    {
                        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                        GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.ChangeExtension(wayShot, ".on-the-way.png"));
                    }
                }
                if (MainMenuOpen) pausedReal += session.QueryFrameClocks().RealMs - realBeforeTick;
                else if (menuState == 0 && map.Travelling) Require(!session.QueryClockSnapshot().PauseDisposition.Paused, "the open map is no pause");
                if (map.Travelling && session.QueryClockSnapshot().PauseDisposition.Paused) behindPause++;
                if (menuState == 0 && pass >= 1 && steps >= 8 && map.Travelling)
                {
                    InventoryKey(Key.Escape);
                    Require(MainMenuOpen && _mainMenu!.Window == AreaMenuWindow.InPlayLimited && map.Travelling && WorldMapOpen,
                        "Escape opened the limited in-play menu over the map and the journey goes on: " + _mainMenuStatus);
                    menuGameAtOpen = session.QueryClockSnapshot().GameTimestampMs; menuJumpsAtOpen = map.GameMs; menuState = 1;
                }
                else if (menuState == 1 && pausedReal >= 250)
                {
                    menuGameGained = session.QueryClockSnapshot().GameTimestampMs - menuGameAtOpen; menuJumps = map.GameMs - menuJumpsAtOpen; menuTravelling = map.Travelling;
                    Require(RequireTravelMusicForSmoke("the menu over the map") == travelSong, "the journey's song plays on under the menu, not anew");
                    EndMainMenu("world map smoke"); menuState = 2;
                }
            }
            if (menuState == 1) { EndMainMenu("world map smoke"); throw new InvalidOperationException("ARC-UI-048 native-smoke worldmap: the journey ended behind the menu"); }
            if (steps >= 8)
                Require(menuState == 2 && menuTravelling && menuGameGained == menuJumps,
                    $"the journey's steps ran behind the Esc menu and only their jumps moved game time (menu {menuState}, travelling {menuTravelling}, game {menuGameGained} ms, jumps {menuJumps} ms)");
            var elapsed = System.Environment.TickCount64 - started;
            var realGained = session.QueryFrameClocks().RealMs - realBefore;
            // The clock as the journey left it (the frames of the load let ordinary time flow again).
            var gained = session.QueryClockSnapshot().GameTimestampMs - before;
            for (long until = 0; (_mapHandoff is not null || !ReferenceEquals(_areaSession, session)) && SmokeWaiting(ref until, 300_000);)
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(!WorldMapOpen && _mapHandoff is null, "the journey ended and the start map loaded");
            Require(ReferenceEquals(_areaSession, session), "the session is carried");
            RequireLandingSoundForSmoke("arrival");
            RequireViewRests("the landing from the world map");
            var last = session.QueryLastDiscoveredArea();
            Require(session.IsAreaKnown(target) && last != target && (last == 0 || last == toldLast), $"the target is known and not the last record, which is empty or still the area told of before: {last}, before {toldLast}");
            // The jumps are the journey's hours; the game clock also flows at 8x real time behind the open map (it is no pause) except for the time the
            // menu held it (the 8x share of a real millisecond is the frame step's carry, so a few milliseconds of rounding are allowed).
            var ordinary = (realGained - pausedReal) * 8;
            // A known target ends at the area's own location, not a sector centre: its last step may be shorter than a sector and then takes 1 ms instead of an hour, which the estimate does not model (ARC-DEV-320).
            var shortLast = wasKnown && !session.Rules.Travel.SegmentEndAddsNoTime ? WorldJourney.MsPerSector : 0;
            var expected = hours * WorldJourney.MsPerSector + ordinary;
            Require(gained <= expected + 16 && gained >= expected - shortLast - 16, $"clock gained {gained} ms for {hours} h and {ordinary} ms of ordinary time (menu held {pausedReal} real ms)");
            // The first step came 50 ms after Enter and each next one 62 ms of real time after it, behind the Esc menu when it is open.
            var paced = WorldJourney.FirstStepRealMs + (steps - 1) * WorldJourney.StepRealMs;
            Require(realGained >= paced, $"50 ms, then one step per 62 ms of real time: the real clock gained {realGained} ms for {steps} steps (at least {paced})");
            Require(session.QueryRealStep(SessionRealStep.WorldMapStep) is null, "no travel step is left pending");
            var landing = data.TravelAreas[target].Location;
            var actor = session.QueryActor();
            Require(actor.Map.RuntimeMap == data.StartRuntime, "on the start map");
            var off = Math.Max(Math.Abs(actor.Cell.X - landing.X), Math.Abs(actor.Cell.Y - landing.Y));
            Require(off <= 64, $"the actor stands {off} tiles from the landing");
            Require(_mapWindowCentre is { } centre && centre.X == landing.X >> 6 && centre.Y == landing.Y >> 6, "the window opened around the landing");
            GD.Print("ARC-UI-048 native-smoke worldmap PASS " + System.Text.Json.JsonSerializer.Serialize(new {
                Target = target, Far = far, Steps = steps, Followed = followed.Count, Hours = hours, ElapsedMs = elapsed, RealMs = realGained, BehindPause = behindPause, WasKnown = wasKnown,
                Known = session.QueryKnownAreas().Count, ActorOff = off, Rules = session.Rules.Travel.Name }));
            await RunTravelCancelSmokeAsync();
            await RunQuickSaveJourneySmokeAsync();
        }
        finally
        {
            if (WorldMapOpen) EndWorldMap();
            _worldMapPanel?.ArtView.SetPixelsPerUnitForSelfTest(null);
            _gameBarForSelfTest = savedBars;
            _worldMapTownGateOffForSmoke = false;
            if (_gameSettings.HdInterface != savedInterfaceHd) { _gameSettings = _gameSettings with { HdInterface = savedInterfaceHd }; SyncInterfaceHd(); }
            _worldFocusSimulationForSelfTest = simulatedFocus; _worldFocused = focused;
        }
    }

    // ARC-UI-1197, ARC-UI-3143: with ARC_AREA_WINDOW_ART (the shared opt-in part of the window smokes) the open window's frame (art 138, the one the world map and the town map draw) and, since ARC-UI-1810, its buttons and the lens are read
    // in the Legacy and the HD look and captured as PREFIX-worldmap|townmap-MODE[-STAGE].png (ARC_AREA_WINDOW_CAPTURE, local).
    private async Task WorldMapWindowArtAsync(string window, AreaWorldMapArtView view)
    {
        if (!WindowArtSmokeRequested) return;
        // ARC-UI-1810: the frame, the Zoom, Whole map, Travel and compass buttons, the lens 198 and (ARC-UI-2194) the bottom cover 217.
        var found = view.TexturesForSelfTest([AreaWorldMapArtLayout.BackgroundArt, AreaWorldMapArtLayout.ZoomArt, AreaWorldMapArtLayout.WholeArt, AreaWorldMapArtLayout.TravelArt, AreaWorldMapArtLayout.CompassArt, AreaWorldMapArtLayout.LensArt, AreaWorldMapArtLayout.CoverArt]);
        await WindowArtSmokeAsync(window, () => found.Select(pair => pair.Texture).ToArray(), found.Select(pair => pair.Art).ToArray(), () => view.HasLook);
    }

    // ARC-UI-084 native observation (stage "worldmap", the PC standing in a sector with a town map): W opens the town map centred on the party pixel;
    // the scroll clamps at both corners; Home centres; Z cycles the continent view and back; tiles were read as drawn; a whole map and a fogged one
    // are drawn and the frame holds lit pixels (and, fogged, dark ones). Prints counts only.
    private async Task RunWorldMapTownSmokeAsync()
    {
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-UI-084 native-smoke worldmap-town FAIL " + why);
            throw new InvalidOperationException("ARC-UI-084 world-map town smoke: " + why);
        }
        var number = PcTownMapNumber();
        // ARC-WORLD-122 (WM78): the hero standing in the town has revealed the tile under it in the session (the frame hook ran while the map loaded).
        var session = _areaSession!;
        for (long until = 0; _townMapTask is { IsCompleted: false } && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        // An automated run has no live per-frame flow, so the hook the frame calls (SyncAreaWorldMap) is called here, twice: the second call changes nothing.
        RevealWalkedTownMapCell();
        var revision = session.Version.Revision;
        RevealWalkedTownMapCell();
        Require(session.Version.Revision == revision, "an unchanged cell reveals nothing more");
        var (px, py) = PcCell();
        var walked = AreaTownMapLayout.CellOf(AdoptTownMapSource()!.Prepare(number)!.Info, px, py);
        Require(walked is { } cell && session.IsTownMapCellRevealed(number, cell) && (session.QueryTownMapCellCount(number) >= 1 || session.IsTownMapRevealed(number)),
            $"the tile under the hero is revealed: cell {walked}, {session.QueryTownMapCellCount(number)} walked");
        InventoryKey(Key.W);
        Require(WorldMapOpen && _worldMap is not null, "W opened the world map in the town-map sector " + number + ": " + _worldMapStatus);
        var map = _worldMap!;
        var view = _worldMapPanel!.ArtView;
        Require(_worldMapPanel.ArtMode && view.HasTown && view.Kind == AreaWorldMapKind.Town, $"the town map {number} opened (kind {view.Kind}, town {view.HasTown})");
        Require(!map.Walkable, "a PC in a town-map sector is not on the walkable world");
        var max = view.TownMaxOffset; var party = view.TownParty;
        Require(max.X >= 0 && max.Y >= 0, "scroll maxima");
        Require(view.TownOffset == AreaWorldMapArtLayout.CentreOn(view.TownParty.X, view.TownParty.Y, max), $"opened centred on the party pixel {view.TownParty}: offset {view.TownOffset}");
        for (var i = 0; i < 400; i++) view.ScrollBy(7, AreaWorldMapArtLayout.CompassStep);
        Require(view.TownOffset == (0, 0), "scrolling clamps at the north-west corner");
        for (var i = 0; i < 400; i++) view.ScrollBy(3, AreaWorldMapArtLayout.CompassStep);
        Require(view.TownOffset == max, $"scrolling clamps at the south-east corner {view.TownOffset} vs {max}");
        _worldMapPanel.CentreOnParty();
        Require(view.TownOffset == AreaWorldMapArtLayout.CentreOn(view.TownParty.X, view.TownParty.Y, max), "Home centres on the party");
        await WorldMapWindowArtAsync("townmap", view);
        CheckMapArrows(view, view.Offset);
        // Z leaves for the continent view (when the picture is there) and comes back to the town map; the zoom button stays on it.
        if (view.ToggleKind())
        {
            Require(view.Kind == AreaWorldMapKind.Continent, "Z shows the continent view");
            CheckMapArrows(view, view.Offset);
            Require(view.ToggleKind() && view.Kind == AreaWorldMapKind.Town, "Z again shows the town map");
        }
        Require(!view.ShowMapOrTown() && view.Kind == AreaWorldMapKind.Town, "the zoom button keeps the town map");
        var shot = System.Environment.GetEnvironmentVariable("ARC_WORLDMAP_SMOKE_SHOT") is { Length: > 0 } path ? path : null;
        async Task<(int Lit, int Dark)> Sample(string? file)
        {
            for (var f = 0; f < 4; f++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = GetViewport().GetTexture().GetImage();
            if (file is not null) image.SavePng(file);
            var scale = view.Scale.X; var origin = view.GlobalPosition;
            var (vx, vy, vw, vh) = AreaWorldMapArtLayout.View;
            int lit = 0, dark = 0;
            for (var y = 0; y < vh - 40; y += 6)
                for (var x = 0; x < vw; x += 6)
                {
                    var px = (int)(origin.X + (vx + x + .5f) * scale); var py = (int)(origin.Y + (vy + y + .5f) * scale);
                    if (px < 0 || py < 0 || px >= image.GetWidth() || py >= image.GetHeight()) continue;
                    var c = image.GetPixel(px, py);
                    if (c.R + c.G + c.B > .09f) lit++; else dark++;
                }
            return (lit, dark);
        }
        var plan = view.TownPlanForSelfTest()!;
        // The view as it opened: a whole map shows every tile; else the session's reveal decides (a town opened by a script has all bits; otherwise none).
        var (wholeLit, wholeDark) = await Sample(shot is null ? null : System.IO.Path.ChangeExtension(shot, ".town.png"));
        Require(view.TownTexturesForSelfTest() > 0 && view.TownTexturesForSelfTest() <= 400, $"tiles read as drawn: {view.TownTexturesForSelfTest()}");
        await RequireTownFollowerMarkersAsync(session, view, plan.Info, Require, () => Sample(shot is null ? null : System.IO.Path.ChangeExtension(shot, ".town-followers.png")));
        // ARC-RENDER-3106: the tile textures keep the tile size of the plan whatever the HD setting (the grid, the party marker and the fog cell above are the original's); with the HD setting on and the pack
        // holding an entry for a tile that tile draws the redraw from the area copy of this window's device scale (the copies are made on a worker: wait for them), otherwise the original pixels.
        // ARC-DEV-3698: the pending count alone is not enough, a later draw may ask for a new scale: every tile must draw the copy of the scale claimed now.
        bool TownCopiesDrawn() => InterfaceHd.DirectPending == 0
            && (!InterfaceHd.Enabled || InterfaceHd.Pack is not { } drawnPack || view.TownTextureList().All(tile => TownMapHd.Check(tile.Texture, drawnPack).Ok));
        for (long until = 0; !TownCopiesDrawn() && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        for (var f = 0; f < 3; f++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        var townHdProblems = new List<string>();
        int townHdTextures = 0, townHdDrawing = 0, townHdCopies = 0;
        foreach (var (tileIndex, tileTexture) in view.TownTextureList())
        {
            if (tileTexture.GetWidth() != plan.TileWidth || tileTexture.GetHeight() != plan.TileHeight) { townHdProblems.Add($"tile {tileIndex}: {tileTexture.GetWidth()}x{tileTexture.GetHeight()}, the plan's tile is {plan.TileWidth}x{plan.TileHeight}"); continue; }
            if (tileTexture is HdInterfaceTexture) townHdTextures++;
            if (!InterfaceHd.Enabled || InterfaceHd.Pack is not { } townPack) continue;
            var (ok, detail) = TownMapHd.Check(tileTexture, townPack);
            if (!ok) townHdProblems.Add($"tile {tileIndex}: {detail}");
            else if (detail == "HD") { townHdDrawing++; if (((HdInterfaceTexture)tileTexture).IsAreaResampled) townHdCopies++; }
        }
        Require(townHdProblems.Count == 0, "the town-map tiles keep their size and draw HD where the pack has an entry: " + string.Join("; ", townHdProblems.Take(4)));
        GD.Print($"ARC-RENDER-3106 native-smoke worldmap-town-hd PASS tiles={view.TownTexturesForSelfTest()} hd-capable={townHdTextures} drawing-hd={townHdDrawing} from-area-copy={townHdCopies} hd={InterfaceHd.Enabled} pack={(InterfaceHd.Pack?.Id ?? "-")} device-scale={view.DeviceScale():0.###}");
        if (plan.Entry.Whole) Require(wholeLit > wholeDark / 2, $"a whole map shows its tiles: {wholeLit} lit, {wholeDark} dark");
        // A fogged town (the whole flag off) with the session's real reveal: the tile under the hero plain, its neighbours fading, the rest black.
        view.TownRevealForSelfTest(false, index => session.IsTownMapCellRevealed(number, index));
        var (fogLit, fogDark) = await Sample(shot is null ? null : System.IO.Path.ChangeExtension(shot, ".fog.png"));
        Require(fogLit > 0 && fogDark > 0, $"the fogged town shows lit and dark areas: {fogLit} lit, {fogDark} dark");
        view.TownRevealForSelfTest(false, _ => false);
        var (blackLit, _) = await Sample(null);
        Require(blackLit < fogLit || fogLit == 0, $"an unrevealed town without a whole flag is black: {blackLit} lit");
        // ARC-UI-103 (WM79, WM127, WM59): a note added as a marked scenery adds it (a second one near it is refused) is drawn on the open map and shows its text when hovered.
        var notes = view.TownNotesForSelfTest()!;
        var noteCount = notes.Count;
        Require(notes.AddForObject(plan.Info, px, py, "Smoke Sign") && notes.Count == noteCount + 1, "a marked scenery adds a note at its tile");
        Require(!notes.AddForObject(plan.Info, px, py, "Smoke Sign Again") && notes.Count == noteCount + 1, "a note near an existing one is not added again");
        // ARC-UI-104: the list goes to the session, which keeps it (and a window opened later reads it back).
        Require(RecordTownNotes(session, number, notes) && session.QueryTownNotes(number) is { } kept && kept.Notes.Count == notes.Count && kept.Notes[^1].Text == "Smoke Sign",
            "the session keeps the town's notes");
        var noteAt = new Vector2(AreaWorldMapArtLayout.View.X + view.TownParty.X - view.TownOffset.X, AreaWorldMapArtLayout.View.Y + view.TownParty.Y - view.TownOffset.Y);
        view.PointerForSelfTest(noteAt);
        Require(view.HoverNoteForSelfTest() == notes.Count - 1, $"the pointer over the note hits it: {view.HoverNoteForSelfTest()}");
        view.PointerForSelfTest(noteAt + new Vector2(60, 0));
        Require(view.HoverNoteForSelfTest() == -1, "the pointer away from the note leaves it");
        // ARC-UI-106 (WM30, WM92; Steamwoven rules): Q enters the quill (cursor art 21), a press on empty ground starts a note whose text Enter keeps, a press on a
        // note edits it and an empty text deletes it; Escape cancels the entry; the right button leaves the quill; the session keeps every change.
        var panel = _worldMapPanel!;
        Require(!panel.QuillActive, "the quill starts off");
        InventoryKey(Key.Q);
        Require(panel.QuillActive, "Q entered the quill");
        view.PointerForSelfTest(noteAt);
        Require(view.HoverNoteForSelfTest() == -1, "the marker hover is off with the quill (WM59)");
        InventoryKey(Key.Q);
        Require(!panel.QuillActive, "Q left the quill");
        InventoryKey(Key.Q);
        var before = notes.Count;
        var placed = false;
        foreach (var away in new[] { new Vector2(60, 0), new Vector2(-60, 0), new Vector2(0, 60), new Vector2(0, -60) })
        {
            view.LeftForSelfTest(noteAt + away, true); view.LeftForSelfTest(noteAt + away, false);
            if (panel.EditingNote) { placed = true; break; }
        }
        Require(placed && view._editIndex == -1, $"a quill press on empty ground opens a new note's text entry: available={panel.NoteEntryAvailable?.Invoke()} bars={_gameBarPanel is { Visible: true }} font={_worldMapArtLook?.Font is not null} art200={Art(MapNoteEntry.BackgroundArt) is { Length: > 0 }} message=\"{view._message}\"");
        TypeMapNoteForSelfTest("Quill note");
        InventoryKey(Key.Enter);
        Require(!panel.EditingNote && notes.Count == before + 1 && notes.Items[^1].Text == "Quill note" && notes.Items[^1].Type == 0 && notes.Items[^1].Flags == AreaTownNotes.PlayerFlags, "Enter keeps the new note (marker 0, flags 0)");
        Require(session.QueryTownNotes(number) is { } kept2 && kept2.Notes.Count == notes.Count && kept2.Notes[^1].Text == "Quill note", "the session keeps the quill's note");
        var madeAt = new Vector2(AreaWorldMapArtLayout.View.X + notes.Items[^1].PixelX - view.TownOffset.X, AreaWorldMapArtLayout.View.Y + notes.Items[^1].PixelY - view.TownOffset.Y);
        view.LeftForSelfTest(madeAt, true); view.LeftForSelfTest(madeAt, false);
        Require(panel.EditingNote && view._editIndex == notes.Count - 1 && view.NoteEditTextForSelfTest() == "Quill note", "a quill press on a note opens its text");
        TypeMapNoteForSelfTest("Edited");
        InventoryKey(Key.Escape);
        Require(!panel.EditingNote && notes.Items[^1].Text == "Edited" && !MainMenuOpen, "Escape leaves the entry, keeps the typed text of the note (0x564070) and opens no menu");
        view.LeftForSelfTest(madeAt, true); view.LeftForSelfTest(madeAt, false);
        TypeMapNoteForSelfTest("Edited again");
        InventoryKey(Key.Enter);
        Require(notes.Count == before + 1 && notes.Items[^1].Text == "Edited again" && session.QueryTownNotes(number)!.Notes[^1].Text == "Edited again", "Enter keeps the edited text");
        RequireNoQuillInOriginal(session, view, AreaWorldMapKind.Town, notes.Count - 1, madeAt, Require);
        view.LeftForSelfTest(madeAt, true); view.LeftForSelfTest(madeAt, false);
        TypeMapNoteForSelfTest("  ");
        InventoryKey(Key.Enter);
        Require(notes.Count == before && session.QueryTownNotes(number)!.Notes.Count == before, "an empty text deletes the note");
        view.RightReleaseForSelfTest();
        Require(!panel.QuillActive, "the right button leaves the quill (WM98)");
        session.RecordTownNotes(session.Version, number, AreaTownNotes.FirstId, []);
        InventoryKey(Key.W);
        Require(!WorldMapOpen, "W closed the town map");
        await RunTownWaypointSmokeAsync(number);
        GD.Print($"ARC-UI-084 native-smoke worldmap-town PASS number={number} name={plan.Entry.Name} whole={plan.Entry.Whole} tiles={plan.Info.Columns}x{plan.Info.Rows} party={party} max={max} wholeLit={wholeLit} fogLit={fogLit} fogDark={fogDark}");
    }

    // The follower markers (WM81, 0x566130): an NPC of the town joins the hero and leads a second one; both have a marker, in the order of the follower tree, and none after they left.
    private async Task RequireTownFollowerMarkersAsync(GameSessionOwner session, AreaWorldMapArtView view, AreaTownMapInfo info, Action<bool, string> require, Func<Task> draw)
    {
        if (session.QueryParty().Followers.Count > 0) { GD.Print("ARC-UI-093 native-smoke worldmap-town-followers SKIP: the hero has followers already"); return; }
        // The AI host, which knows where a follower without a body of the companion group stands, is off in an automated run.
        var ai = _aiForSmoke;
        _aiForSmoke = true;
        try
        {
            require(AreaAiHostNow() is not null, "the town has an AI host");
            var host = AreaAiHostNow()!;
            // Two living NPCs whose markers are apart from the hero's and from each other, inside the view as it opened.
            List<(string Entity, (long X, long Y) Cell, (int X, int Y) Pixel)> picked = [(SessionEventKinds.PlayerEntity, PcCell(), view.TownParty)];
            foreach (var npc in host.Scene.Npcs)
            {
                if (host.Find(npc.Entity) is not { Dead: false, Destroyed: false, Leader: null } || host.NpcCell(npc.Entity) is not { } cell || AreaTownMapLayout.FollowerPixels(info, [(cell.X, cell.Y)]) is not [var pixel]) continue;
                if (Math.Abs(pixel.X - view.TownParty.X) > 200 || Math.Abs(pixel.Y - view.TownParty.Y) > 130 || picked.Any(p => Math.Abs(p.Pixel.X - pixel.X) + Math.Abs(p.Pixel.Y - pixel.Y) < 24)) continue;
                picked.Add((npc.Entity, (cell.X, cell.Y), pixel));
                if (picked.Count == 3) break;
            }
            require(picked.Count == 3, $"two NPCs of the town stand apart in the view: {picked.Count - 1} of {host.Scene.Npcs.Count}");
            var (first, second) = (picked[1], picked[2]);
            require(session.ForceJoinParty(session.Version, first.Entity).Disposition == GameSessionDisposition.Changed && session.ForceJoinLeader(session.Version, second.Entity, first.Entity).Disposition == GameSessionDisposition.Changed,
                "one NPC follows the hero, the other follows it");
            AreaAiHostNow();
            // Asked before the frames of the drawing, in which the companion may start to walk to the hero.
            var marked = TownFollowerLocations();
            view.Redraw();
            await draw();
            require(marked.SequenceEqual([first.Cell, second.Cell]), $"both have a marker where they stand: {string.Join(" ", marked)}, expected {first.Cell} {second.Cell}");
            foreach (var (entity, _, _) in new[] { second, first }) require(session.LeaveParty(session.Version, entity, new PartyLeave(Force: true)).Disposition == GameSessionDisposition.Changed, "the NPC leaves");
            require(TownFollowerLocations().Count == 0, "nobody follows, no marker");
            GD.Print($"ARC-UI-093 native-smoke worldmap-town-followers PASS markers={marked.Count}");
        }
        finally
        {
            _aiForSmoke = ai;
            AreaAiHostNow();
        }
    }

    private const int TownRouteGlow = 309; // the loop of Entangle, an entry that plays until its spell ends

    // ARC-UI-092: the town map's waypoints through the view's own mouse path (the list outlives the window, WM89), then Travel.
    private async Task RunTownWaypointSmokeAsync(int number)
    {
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-UI-092 native-smoke worldmap-town-waypoints FAIL " + why);
            throw new InvalidOperationException("ARC-UI-092 town waypoint smoke: " + why);
        }
        InventoryKey(Key.W);
        Require(WorldMapOpen && _worldMapPanel!.ArtView is { Kind: AreaWorldMapKind.Town, HasTown: true }, "W reopened the town map");
        var view = _worldMapPanel!.ArtView;
        var info = view.TownPlanForSelfTest()!.Info;
        var pc = PcCell();
        Require(_townWaypoints.Count == 0, "no town waypoints yet");
        // The path test's own limits (WM118, WM119): the PC's own tile, and a tile 32 tiles away, have no path.
        Require(!TownPathExists(pc, pc) && !TownPathExists(pc, (pc.X + 32, pc.Y)) && !TownPathExists(pc, (pc.X, pc.Y - 32)), "the PC's tile and 32 tiles away are refused");
        var refusals = new List<AreaTownWaypointRefusal>();
        void Refused(AreaTownWaypointRefusal refusal) => refusals.Add(refusal);
        _worldMapPanel.TownWaypointRefused += Refused;
        view.Centre();
        // A press on the hero's own tile: start and target are one tile, no path (WM125).
        var own = AreaTownMapLayout.ToPixel(info, pc.X, pc.Y);
        var ownAt = AreaWorldMapArtLayout.ToWindow(own.X + 10, own.Y + 5, view.TownOffset);
        await WorldMapRefusalAsync(610, () => { view.LeftForSelfTest(new Vector2(ownAt.X, ownAt.Y), true); view.LeftForSelfTest(new Vector2(ownAt.X, ownAt.Y), false); });
        Require(_townWaypoints.Count == 0 && refusals is [AreaTownWaypointRefusal.Blocked] && view._message.Length == 0, $"the hero's own tile is refused with no words on the map: {string.Join(",", refusals)} '{view._message}'");
        // Tiles four apart in each direction (their diamonds lie 40 px or more apart on screen, beyond a waypoint's hit box).
        (int X, int Y)[] steps = [(4, 0), (8, 0), (0, 4), (0, 8), (-4, 0), (-8, 0), (0, -4), (0, -8)];
        var added = 0;
        foreach (var (dx, dy) in steps)
        {
            var (tx, ty) = AreaTownMapLayout.ToPixel(info, pc.X + dx, pc.Y + dy);
            var window = AreaWorldMapArtLayout.ToWindow(tx + 10, ty + 5, view.TownOffset);
            var at = new Vector2(window.X, window.Y);
            if (AreaWorldMapArtLayout.ToPicture(at.X, at.Y, view.TownOffset) is null) continue;
            var before = _townWaypoints.Count;
            view.LeftForSelfTest(at, true); view.LeftForSelfTest(at, false);
            if (_townWaypoints.Count > before) { added++; Require(_townWaypoints.Selected == _townWaypoints.Count - 1, "an added waypoint is selected"); }
            if (added == AreaTownWaypoints.TownCap) break;
        }
        Require(added >= 1, $"at least one town waypoint was added (refusals {string.Join(",", refusals)})");
        Require(added >= 2 && TownPathExists(pc, _townWaypoints.Items[0].Location), $"at least two waypoints were added and the path test finds the first's path again ({added})");
        // A press on the first waypoint selects it and adds nothing.
        var firstPixel = _townWaypoints.Items[0].Pixel;
        var firstWindow = AreaWorldMapArtLayout.ToWindow(firstPixel.X, firstPixel.Y, view.TownOffset);
        var count = _townWaypoints.Count;
        view.LeftForSelfTest(new Vector2(firstWindow.X, firstWindow.Y), true); view.LeftForSelfTest(new Vector2(firstWindow.X, firstWindow.Y), false);
        Require(_townWaypoints.Count == count && _townWaypoints.Selected == 0, "a press on a waypoint selects it");
        // The first press of a window is not dead (WM86's flaw is fixed): the adds above prove it. The sixth add is refused with 611 when there is a seventh place to ask.
        var capNote = "6 not reached";
        if (_townWaypoints.Count == AreaTownWaypoints.TownCap)
        {
            var seventh = steps.Select(step => AreaTownMapLayout.ToPixel(info, pc.X + step.X + 2, pc.Y + step.Y + 2)).Select(p => AreaWorldMapArtLayout.ToWindow(p.X + 10, p.Y + 5, view.TownOffset))
                .FirstOrDefault(w => AreaWorldMapArtLayout.ToPicture(w.X, w.Y, view.TownOffset) is not null);
            if (seventh != default) await WorldMapRefusalAsync(611, () => { view.LeftForSelfTest(new Vector2(seventh.X, seventh.Y), true); view.LeftForSelfTest(new Vector2(seventh.X, seventh.Y), false); });
            Require(_townWaypoints.Count == AreaTownWaypoints.TownCap && refusals.Contains(AreaTownWaypointRefusal.TownCap), $"a seventh waypoint is refused with 611: {string.Join(",", refusals)}");
            capNote = "6 reached, 7th refused";
        }
        _worldMapPanel.TownWaypointRefused -= Refused;
        // Delete and the right release remove the selected waypoint, or the last, and keep the selection in range.
        count = _townWaypoints.Count;
        _worldMapPanel.RemoveWaypoint();
        Require(_townWaypoints.Count == count - 1 && _townWaypoints.Selected <= _townWaypoints.Count - 1, "Delete removes the selected waypoint");
        if (_townWaypoints.Count == 0)
        {
            // Put one back for Travel.
            var (tx, ty) = AreaTownMapLayout.ToPixel(info, pc.X + 4, pc.Y);
            var window = AreaWorldMapArtLayout.ToWindow(tx + 10, ty + 5, view.TownOffset);
            view.LeftForSelfTest(new Vector2(window.X, window.Y), true); view.LeftForSelfTest(new Vector2(window.X, window.Y), false);
            Require(_townWaypoints.Count == 1, "a waypoint was put back");
        }
        var beforeRight = _townWaypoints.Count;
        view.RightReleaseForSelfTest();
        Require(_townWaypoints.Count == beforeRight - 1, "a right release removes a waypoint");
        var left = _townWaypoints.Count;
        if (left == 0)
        {
            // Put it back once more: Travel needs one.
            var (tx, ty) = AreaTownMapLayout.ToPixel(info, pc.X + 4, pc.Y);
            var window = AreaWorldMapArtLayout.ToWindow(tx + 10, ty + 5, view.TownOffset);
            view.LeftForSelfTest(new Vector2(window.X, window.Y), true); view.LeftForSelfTest(new Vector2(window.X, window.Y), false);
        }
        Require(_townWaypoints.Count >= 1, "a waypoint is left for Travel");
        // Travel: the window closes, the list stays, and the PC walks the route as one run of its table, one goal-3 walk per waypoint (ARC-DEV-311, ARC-DEV-322: the same in both settings, no switch).
        var waypoints = _townWaypoints.Count;
        var routeTiles = _townWaypoints.Items.Select(w => w.Location).ToList();
        Require(routeTiles.Count >= 2, $"a route of several waypoints: {routeTiles.Count}");
        // The glow of a kept spell that began before the walk stands in front of it in the goal table and must not break the route into single walks.
        HeroRunsHost()?.Interrupt(Arcanum.Simulation.Goals.GoalInterruptRules.OrdinaryActions, "ARC-UI-092 smoke"); // a held fidget would leave the walk its lower slot
        Require(EyeCandyHostNow()?.Play(AreaHeroRunsHost.Hero, TownRouteGlow, 0, 0) == true, "a spell's glow plays on the hero");
        StartTownTravel();
        Require(!WorldMapOpen && _townWaypoints.Count == waypoints, "Travel closed the window and kept the list");
        var routeRun = HeroRunsHost()?.WalkRun;
        Require(routeRun is not null, "the PC walks to the first waypoint");
        Require(_areaSession!.QueryGoals().FirstRunOf(AreaHeroRunsHost.Hero) is { Bottom.Goal: Arcanum.Simulation.Goals.GoalType.EyeCandy }, "the glow stands in front of the walk");
        var legs = routeRun!.Frames.Count(f => f.Goal == Arcanum.Simulation.Goals.GoalType.MoveToTile);
        Require(legs == routeTiles.Count, $"one run holds every waypoint as a walk: {legs} of {routeTiles.Count}");
        // ARC-INPUT-3455 (0x5618B0 sets run flag 0x80000): town travel makes the view follow the hero by jumps; the flag is held on the camera for the length of the walk.
        Require(_camera is { TravelFollow: true }, "town travel sets the view follow (run flag 0x80000)");
        // A click during the travel retargets the hero's walk and the follow stays (the original's click keeps flag 0x80000 on the run it reuses): the hero still walks, so the per-frame check keeps the flag.
        var clickTile = ((AreaGridSession)_worldActor.Session!).Chart.ToChart(new(routeTiles[0].X + 1, routeTiles[0].Y));
        var click = HeroRequests.Apply(new WalkRequest(clickTile, Ctrl: false)).Outcome;
        Require(click == HeroRequestOutcome.Done, $"the click to a neighbouring tile changes the walk: {click}");
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); // one frame: the per-frame check of the world loop runs
        Require(HeroWalking && _camera is { TravelFollow: true }, "a click during town travel keeps the follow while the hero walks");
        Require(HeroRunsHost()?.WalkRun is { } clicked && clicked.Handle == routeRun.Handle && clicked.Bottom.Tile != routeRun.Bottom.Tile, "the click under the glow changes the last waypoint of the same run");
        Require(EyeCandyHostNow()?.Remove(AreaHeroRunsHost.Hero, TownRouteGlow, 0, anyTag: true) == 1, "the glow ends with its spell");
        // ARC-WORLD-4875: the follow is a flag of the hero's walk run (0x80000), so a quick save made mid-route and loaded again restores it with the run.
        Require(HeroRunsHost()?.TravelFollowing == true, "the town travel's walk run carries the follow flag");
        _camera!.TravelFollow = false; // the loaded view must take it from the run, not keep the camera's old value
        var sessionBefore = _areaSession;
        QuickSave();
        QuickLoad();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); // the quick load is synchronous: one frame lets the world loop run on the new session
        Require(!ReferenceEquals(_areaSession, sessionBefore), "the quick load gave a new session");
        Require(HeroRunsHost()?.TravelFollowing == true && _camera is { TravelFollow: true }, "a quick load made mid-route restores the travel follow with the run");
        // The walk the check started must not outlive it (the journey checks that follow expect a standing hero).
        HeroRunsHost()?.EndHeldWalk("ARC-DEV-322 smoke");
        Require(HeroRunsHost()?.WalkRun is null, "the interrupt ended the whole route run");
        if (_camera is not null) _camera.TravelFollow = false; // the per-frame check clears it when the walk is over; the smoke's journey checks expect none
        GD.Print($"ARC-UI-092 native-smoke worldmap-town-waypoints PASS number={number} added={added} {capNote} left={waypoints}");
        await Task.CompletedTask;
    }

    /// <summary>
    /// With the quill in hand over the open map: the choice of the Original rules puts it away, and there Q, the press and the removal the pad gives do nothing, while the player's note at
    /// <paramref name="at"/> is still shown and read (WM126, `MapQuillUnreachable`). Under the Steamwoven rules Q takes the quill again, and it is left in hand.
    /// </summary>
    private void RequireNoQuillInOriginal(GameSessionOwner session, AreaWorldMapArtView view, AreaWorldMapKind kind, int index, Vector2 at, Action<bool, string> require)
    {
        var (panel, notes, chosen) = (_worldMapPanel!, view.NotesOf(kind)!, _ruleMode);
        var before = notes.Items.ToArray();
        require(panel.QuillActive && AreaTownNotes.IsEditable(before[index]), $"{kind}: the quill is in hand and the note is the player's");
        try
        {
            _ruleMode = RuleMode.Original; ApplySessionSettings(session);
            require(session.Rules.Mode == RuleMode.Original && !panel.QuillActive, $"{kind}: the Original rules put the quill away");
            InventoryKey(Key.Q);
            require(!panel.QuillActive && WorldMapOpen, $"{kind}: Q does nothing under the Original rules");
            var (x, y) = (before[index].PixelX, before[index].PixelY);
            require(view.WriteNote(kind, x, y) is null && !panel.EditingNote && !panel.QuillActive, $"{kind}: the pad's press opens no note under the Original rules");
            view.RemoveNote(kind, before[index].Id);
            require(notes.Items.SequenceEqual(before), $"{kind}: the notes stay as they were");
            view.PointerForSelfTest(at + new Vector2(0, 1));
            // The town map keeps the note under the pointer in a field of its own.
            var read = kind == AreaWorldMapKind.Town ? view.HoverNoteForSelfTest() : view._hoverNote;
            require(read == index, $"{kind}: the player's note is read under the Original rules: {read}");
        }
        finally { _ruleMode = chosen; ApplySessionSettings(session); }
        InventoryKey(Key.Q);
        require(panel.QuillActive && notes.Items.SequenceEqual(before), $"{kind}: Q takes the quill again under the {chosen} rules");
        GD.Print($"native-smoke worldmap-quill-rules PASS kind={kind}");
    }
}
