using Arcanum.Data.Lighting;
using Arcanum.Data.Terrain;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // ARC-UI-6762 (FR-LIGHT-013): stage "relight" with ARC_RELIGHT_SCENE=seams, with --hero, on any lit map: the relit ground at the borders of the terrain chunks and of the light-channel layers, on the player's own maps and in
    // their own light (the owner self-test holds the same rule on made-up ground, ARC-RENDER-3451). At hour 22 the view walks past up to four of the map's lights, up to eight steps at each. At every step the ground alone is read and
    // compared with the same ground as one texture, which has no border: it is drawn once with the light of each channel, and a pixel of the game must be that of one of them. A seam or a flat normal is a pixel that is none of them by
    // more than one level of a colour; one level is counted apart: a black texel past a border is held as blue 1 (AreaTerrainChunks.ComposePadded).
    // Not judged here: whether a chunk has the light of its own channel (a pixel may be that of any channel), which the light checks of the stage hold. The look without the apron (every texture's neighbourhood ends at its own edge, as before ARC-RENDER-3451) is the control: there the borders must show.
    // ARC_RELIGHT_CAPTURE (an absolute directory, outside git) keeps the whole view of each step in the shipped look, and the ground alone with and without the apron at the first step of each light.
    private async Task RunAreaRelightSeamsAsync(TerrainLoadResult? mapMode)
    {
        if (_areaSession is null || _worldActor.Session is not AreaGridSession grid || _canvas is null || _areaAmbient is not { } driver || _readyArea is not { Lighting: { Local: { } all } } area)
        { GD.Print("ARC-UI-6762 native-smoke relight-seams NONE map=" + _readyMapName + " (needs a hero on a lit map)"); return; }
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-UI-6762 relight-seams FAIL: " + why);
            throw new InvalidOperationException("AREA_RELIGHT_SEAMS_SMOKE_FAILED");
        }
        var captureDir = OS.GetEnvironment("ARC_RELIGHT_CAPTURE");
        var keep = !string.IsNullOrEmpty(captureDir) && captureDir.StartsWith('/');
        if (keep) DirAccess.MakeDirRecursiveAbsolute(captureDir);
        var (wasEnabled, wasMode, wasStrength, wasTuning) = (driver.Enabled, AreaRelight.DeveloperMode, AreaRelight.Strength, AreaRelight.Tuning);
        var (simulatedFocus, focused, testTime, modal, hudVisible) = (_worldFocusSimulationForSelfTest, _worldFocused, _worldTestTime, WorldModal, _hud?.Visible ?? false);
        var map = mapMode is { Area: { } mapArea, AreaStepSnapshot: { } mapSteps } ? new AreaMapRuntime(mapArea.Snapshot, mapSteps, mapArea.Plan.Chart) : _areaTransitions!.Current;
        var home = grid.State.CommittedCell;
        try
        {
            _worldFocusSimulationForSelfTest = true; _worldFocused = true; SelectSimulatedPadForSelfTest();
            driver.Enabled = true;
            for (var h = 0; h < 24 && driver.Clock.Hour != 22; h++) { driver.AdvanceHours(1, AmbientSector()); LogAreaEvents(driver); }
            _worldPanel?.Hide(); if (_hud is not null) _hud.Visible = false;
            (AreaRelight.Strength, AreaRelight.Tuning) = (1f, RelitTuning.Shipped);
            _canvas.SetActorVisibilityForReadback(false);

            var hidden = new List<AreaDrawItem>();
            void Apron(bool on)
            {
                foreach (var item in _canvas.GetChildren().OfType<AreaDrawItem>().Where(item => item.Visible && item.TexturePad > 0))
                { ((ShaderMaterial)item.Material).SetShaderParameter("relight_apron", on); item.QueueRedraw(); }
            }
            async Task<Image> Shot()
            {
                for (var i = 0; i < 2; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                var image = GetViewport().GetTexture().GetImage();
                image.Convert(Image.Format.Rgba8);
                return image;
            }
            async Task<Image> Read(AreaRelight.Mode mode, bool apron = true, bool alone = true)
            {
                AreaRelight.SetMode(mode); PushAreaAmbient();
                for (var i = 0; i < 2; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                Apron(apron);
                if (alone) foreach (var item in _canvas.GetChildren().OfType<AreaDrawItem>().Where(item => item.Visible && item.TexturePad == 0)) { item.Visible = false; hidden.Add(item); } // roofs, objects and the black over covered tiles
                var image = await Shot();
                if (!apron) Apron(true);
                return image;
            }
            var ground = AreaTerrainChunks.TryCreate(area.Plan, area.Frames) ?? throw new InvalidOperationException("AREA_RELIGHT_SEAMS_CHUNKS");
            static bool Same(byte[] a, byte[] b, int pixel) => a[pixel] == b[pixel] && a[pixel + 1] == b[pixel + 1] && a[pixel + 2] == b[pixel + 2];
            static bool Near(byte[] a, byte[] b, int pixel) => Math.Abs(a[pixel] - b[pixel]) <= 1 && Math.Abs(a[pixel + 1] - b[pixel + 1]) <= 1 && Math.Abs(a[pixel + 2] - b[pixel + 2]) <= 1;
            // The ground of the view as one texture, drawn once in the light of each channel the view's chunks have.
            async Task<List<byte[]>> Seamless()
            {
                var raster = AreaDrawItem.RasterTransform(GetViewport());
                var seen = raster.AffineInverse() * new Rect2(Vector2.Zero, GetViewport().GetVisibleRect().Size);
                int x0 = (int)Math.Floor(seen.Position.X / AreaTerrainChunks.ChunkSize) - 1, x1 = (int)Math.Floor(seen.End.X / AreaTerrainChunks.ChunkSize) + 1;
                int y0 = (int)Math.Floor(seen.Position.Y / AreaTerrainChunks.ChunkSize) - 1, y1 = (int)Math.Floor(seen.End.Y / AreaTerrainChunks.ChunkSize) + 1;
                int level = _canvas.AreaChunkLevel, side = AreaTerrainChunks.Side(level), width = (x1 - x0 + 1) * side, height = (y1 - y0 + 1) * side;
                var rgba = new byte[width * height * 4];
                for (var y = y0; y <= y1; y++)
                    for (var x = x0; x <= x1; x++)
                    {
                        if (!ground.Chunks.Contains((x, y))) continue;
                        var part = ground.Compose((x, y), level);
                        for (var row = 0; row < side; row++) part.AsSpan(row * side * 4, side * 4).CopyTo(rgba.AsSpan((((y - y0) * side + row) * width + (x - x0) * side) * 4));
                    }
                using var source = Image.CreateFromData(width, height, false, Image.Format.Rgba8, rgba);
                using var texture = ImageTexture.CreateFromImage(source);
                var pictures = new List<byte[]>();
                AreaRelight.SetMode(AreaRelight.Mode.NightAdd); PushAreaAmbient();
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                var channels = _canvas.GetChildren().OfType<AreaDrawItem>().Where(item => item.Visible && item.TexturePad > 0)
                    .Select(item => (item.Ambient, item.AmbientRight, item.WeightAmbient, item.Lattice, item.Carried)).Distinct().ToArray();
                foreach (var channel in channels)
                {
                    var item = new AreaDrawItem
                    {
                        TextureFilter = CanvasItem.TextureFilterEnum.Nearest, FrameTexture = texture, RelightKind = RelitSurfaceKind.Ground,
                        Ambient = channel.Ambient, AmbientRight = channel.AmbientRight, WeightAmbient = channel.WeightAmbient, Lattice = channel.Lattice, Carried = channel.Carried,
                        Command = AreaTerrainChunks.Command((x0, y0), level) with
                        {
                            Source = new(0, 0, width, height),
                            Destination = new(x0 * AreaTerrainChunks.ChunkSize, y0 * AreaTerrainChunks.ChunkSize, (x1 - x0 + 1) * AreaTerrainChunks.ChunkSize, (y1 - y0 + 1) * AreaTerrainChunks.ChunkSize),
                        },
                    };
                    _canvas.Visible = false; _canvas.GetParent().AddChild(item);
                    try
                    {
                        for (var i = 0; i < 3; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                        using var image = GetViewport().GetTexture().GetImage();
                        image.Convert(Image.Format.Rgba8);
                        pictures.Add(image.GetData());
                    }
                    finally { item.Free(); _canvas.Visible = true; }
                }
                return pictures;
            }

            var lit = all.Field.Placements.Where(p => (p.Light.Flags & (StationaryLightFlags.Off | StationaryLightFlags.Dark)) == 0).ToArray();
            Vector2 Centre((StationaryLight Light, TerrainRect Rect) p) => new(p.Rect.X + p.Rect.Width / 2f, p.Rect.Y + p.Rect.Height / 2f);
            var places = new List<(StationaryLight Light, TerrainRect Rect)>();
            foreach (var candidate in lit.OrderByDescending(p => lit.Count(q => Centre(q).DistanceTo(Centre(p)) < 350f)))
                if (places.Count < 4 && places.All(p => Centre(p).DistanceTo(Centre(candidate)) >= 700f)) places.Add(candidate);
            Require(places.Count > 0, "the map has a lit light");

            long pixels = 0, litPixels = 0, moved = 0, seams = 0, oneLevel = 0, control = 0; int views = 0, layeredViews = 0, borders = 0; string? worst = null;
            for (var place = 0; place < places.Count; place++)
                for (var step = 0; step < 8; step++)
                {
                    var at = map.Chart.ToChart(new(places[place].Light.X, places[place].Light.Y));
                    CellCoord stand;
                    try { stand = AreaSmokeStandable(map, new CellCoord(at.X - 4 + step * 2, at.Y + 4 - (step % 4) * 2), 3); } catch (InvalidOperationException) { continue; }
                    AreaSmokePlace(map, stand);
                    _worldFitView = false; _camera!.ResetWorld(WorldAnchor, WorldViewport, _worldPreferredZoom); PublishWorldSelection();
                    for (var i = 0; i < 3; i++) { AreaSmokeFrame(); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
                    if (keep) { using var whole = await Read(AreaRelight.Mode.NightAdd, alone: false); whole.SavePng($"{captureDir}/{_readyMapName}-p{place + 1}-s{step}-look.png"); }
                    _canvas.SetStaticVisibilityForReadback(false);
                    using var legacyImage = await Read(AreaRelight.Mode.Off);
                    using var lookImage = await Read(AreaRelight.Mode.NightAdd);
                    using var cutImage = await Read(AreaRelight.Mode.NightAdd, apron: false);
                    using var againImage = await Read(AreaRelight.Mode.NightAdd);
                    var seamless = await Seamless();
                    foreach (var item in _canvas.GetChildren().OfType<AreaDrawItem>().Where(item => item.Visible)) { item.Visible = false; hidden.Add(item); }
                    using var emptyImage = await Shot();
                    var (chunks, layered) = (_canvas.AreaChunkCount, _canvas.AreaChunkSplit);
                    if (keep && step == 0)
                    {
                        lookImage.SavePng($"{captureDir}/{_readyMapName}-p{place + 1}-ground-look.png");
                        cutImage.SavePng($"{captureDir}/{_readyMapName}-p{place + 1}-ground-without-apron.png");
                    }
                    _canvas.SetStaticVisibilityForReadback(true);
                    foreach (var item in hidden) item.Visible = true;
                    hidden.Clear();
                    Require(chunks >= 2, "the ground is drawn as chunks");
                    views++; borders += chunks; if (layered) layeredViews++;
                    var width = lookImage.GetWidth();
                    byte[] legacy = legacyImage.GetData(), look = lookImage.GetData(), cut = cutImage.GetData(), again = againImage.GetData(), empty = emptyImage.GetData();
                    using var where = keep ? Image.CreateEmpty(width, lookImage.GetHeight(), false, Image.Format.Rgba8) : null;
                    var before = seams;
                    for (var i = 0; i < look.Length; i += 4)
                    {
                        if (Same(legacy, empty, i)) continue; // no ground here (beyond the map, or beyond the sectors this run opened)
                        if (!Same(look, again, i)) { moved++; continue; } // an animated light between two readings of one picture
                        pixels++; if (!Same(look, legacy, i)) litPixels++;
                        if (seamless.Any(picture => Same(look, picture, i))) { }
                        else if (seamless.Any(picture => Near(look, picture, i))) oneLevel++;
                        else { seams++; where?.SetPixel(i / 4 % width, i / 4 / width, Colors.White); worst ??= $"light {place + 1} step {step} at {i / 4 % width},{i / 4 / width}"; }
                        if (!seamless.Any(picture => Near(cut, picture, i))) control++;
                    }
                    if (seams > before)
                    {
                        where?.SavePng($"{captureDir}/{_readyMapName}-p{place + 1}-s{step}-differing.png");
                        GD.Print($"ARC-UI-6762 relight-seams light {place + 1} step {step} at {stand}: {seams - before} pixels, {moved} moved so far, level {_canvas.AreaChunkLevel}, channels {seamless.Count}");
                    }
                }
            GD.Print("ARC-UI-6762 relight-seams " + System.Text.Json.JsonSerializer.Serialize(new
            { Map = _readyMapName, Lights = places.Count, Views = views, Chunks = borders, WithChannelLayers = layeredViews, Pixels = pixels, LitPixels = litPixels, Moved = moved, OneLevel = oneLevel, Differing = seams, DifferingWithoutApron = control, First = worst }));
            Require(views > 0 && litPixels > 10000, $"the look lights the ground ({litPixels} pixels in {views} views)");
            Require(control > 1000, $"without the apron the borders show, so the check can see one ({control} pixels)");
            Require(moved * 100 <= pixels && oneLevel * 1000 <= pixels, $"what is not judged stays small: {moved} pixels an animated light changed (1 %), {oneLevel} one level off (0.1 %), of {pixels}");
            Require(seams == 0, $"the ground in chunks and layers is that of one texture ({seams} of {pixels} pixels are not; {worst})");
            GD.Print("ARC-RES-1978 native-smoke relight PASS ARC-UI-6762 seams");
        }
        finally
        {
            _canvas.SetStaticVisibilityForReadback(true); _canvas.SetActorVisibilityForReadback(true);
            AreaRelight.SetMode(wasMode); (AreaRelight.Strength, AreaRelight.Tuning) = (wasStrength, wasTuning);
            driver.Enabled = wasEnabled; PushAreaAmbient();
            _worldFocusSimulationForSelfTest = simulatedFocus; _worldFocused = focused; _worldTestTime = testTime;
            try { AreaSmokePlace(map, home); } catch (InvalidOperationException) { }
            _worldFitView = false; _camera!.ResetWorld(WorldAnchor, WorldViewport, _worldPreferredZoom); PublishWorldSelection();
            if (modal) _worldPanel?.Show(); else _worldPanel?.Hide();
            if (_hud is not null) _hud.Visible = hudVisible;
        }
    }
}
