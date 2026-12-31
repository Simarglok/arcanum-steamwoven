using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using Arcanum.Data.Area;
using Arcanum.Data.Terrain;
using Arcanum.Data.Traversal;
using Arcanum.Input;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using GamepadLab.Core;
using Godot;
using Arcanum.World.Tests;

namespace Arcanum.TerrainViewer;

public static partial class TerrainViewerSelfTest
{
    private static async Task AssertAreaGridAsync(Node host)
    {
        using var source = new AreaOwnerFixture(motionBodies: true);
        var read = typeof(TerrainLoadCoordinator).Assembly.GetType("Arcanum.World.AreaLoadOperation")!
            .GetMethod("ReadArea", BindingFlags.NonPublic | BindingFlags.Static)!;
        var area = (AreaLoadResult)read.Invoke(null, [7L, source.Owner, CancellationToken.None, null])!;
        // Whole-core step evidence over the same strict publication.
        var module = source.Streams[new(AreaSourceRole.Module)].Bytes;
        var steps = AreaOwnerFixture.Steps(area.Snapshot, module, 7);
        source.Owner.Dispose();
        var human = SyntheticActorFixture.Create(area: true);
        var result = human.Result with { Generation = 7, Area = area, AreaStepSnapshot = steps };
        var arguments = TerrainViewerArguments.Parse(["--mode", "crash-site-area", "--module", "synthetic-module",
            "--resource", "synthetic-terrain", "--actor-resource", "synthetic-actor", "--prototypes", "synthetic-prototypes",
            "--area-mobile", "synthetic-mobile", "--area-effects", "synthetic-effects", "--area-patch", "synthetic-patch", "--source-id", "synthetic"]);
        var viewport = new SubViewport { Size = new(800,600), TransparentBg = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
        var app = new ViewerToolsApp { SelfTestBootstrap = true };
        viewport.AddChild(app); host.AddChild(viewport);
        await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
        app.SetProcess(false); app.SetProcessInput(false);
        try
        {
            app.PublishSyntheticForSelfTest(arguments, result);
            var usage = source.Owner.Usage;
            // The passability overlay on the whole-core authority: blocker (5,1), Open (7,1), (-1,1) outside the admitted sectors.
            await app.WorldPassabilityOverlayMatrixForSelfTestAsync(new(5, 1), new(7, 1), new(-1, 1), "area");
            await app.AreaRouteMatrixForSelfTestAsync(viewport, result);
            await app.AreaMovingOverlapForSelfTestAsync(result);
            await app.AreaCameraMatrixForSelfTestAsync(arguments, result);
            app.AreaLateCallbackForSelfTest(result);
            if (source.Owner.Usage != usage || source.Streams.Values.Any(stream => stream.DisposeCount != 1))
                throw new InvalidOperationException("AREA_GRID_PROVIDER_OWNERSHIP");
        }
        finally
        {
            app.ClearSyntheticForSelfTest();
            var final = app.GetSelfTestSnapshot();
            if (final.CacheCount != 0 || final.CreatedTextures != final.DisposedTextures)
                throw new InvalidOperationException("AREA_GRID_TEXTURE_OWNERSHIP");
            viewport.Free();
        }
        GD.Print("ARC-DEV-6389 self-test PASS area world overlay/route/moving overlap/camera/late callback; moving overlap pixels="
            + (DisplayServer.GetName() == "headless" ? "NOT_VERIFIED headless" : "PASS"));
    }
}

public partial class ViewerToolsApp
{
    /// <summary>The hero walks past the canopy at cell 6,1: behind it in map cell 6 and in front of it in cell 7, standing and in the middle of a step. The walk is the player's (a click, the goal table's run).</summary>
    internal async Task AreaMovingOverlapForSelfTestAsync(TerrainLoadResult result)
    {
        if (!SelfTestBootstrap || _readyArea is null || _readyMode != TerrainViewerMode.Area) throw new InvalidOperationException("AREA_GRID_TEST_READY_REQUIRED");
        // The rendered awaits below must not let whichever application the desktop focuses quarantine the script.
        var simulatedFocus = _worldFocusSimulationForSelfTest;
        _worldFocusSimulationForSelfTest = true;
        try { await AreaMovingOverlapScriptAsync(result); }
        finally { _hud!.Visible = true; ReleaseSimulatedPadForSelfTest(); _worldFocusSimulationForSelfTest = simulatedFocus; }
    }

    private async Task AreaMovingOverlapScriptAsync(TerrainLoadResult result)
    {
        static void Require(bool value, string why) { if (!value) throw new InvalidOperationException("AREA moving overlap: " + why); }
        MovementState State() => _worldActor.Session!.State;
        // A standing hero is sent to the next cell and followed to a place within his step.
        void Walk(CellCoord to, long quarters) { AreaWorldClickForSelfTest(to); At(quarters); }
        void At(long quarters) => Until(() => State().Segment is not null && State().Anchor.U == ExactScalar.Create(quarters, 4), $"on the way at {quarters}/4");
        void Arrive(CellCoord at) => Until(() => State().Phase == MovementPhase.Settled && State().CommittedCell == at, "he stands at " + at);
        void Until(Func<bool> done, string why)
        {
            // frames: a step lasts 8 of them
            for (var i = 0; i < 20 && !done(); i++) AreaWorldFrameForSelfTest(StickLevel(default));
            Require(done(), $"{why}: at {State().CommittedCell} {State().Phase} anchor {State().Anchor.U}");
        }
        AreaWorldPrepareForSelfTest(result.AreaStepSnapshot!, StepDuration.Of(8), zoom: 2);

        // Literal world witnesses from the independent area_motion_oracle.py,
        // not produced placement/ordering/nearest data. The strict wire canopy
        // at cell6,1 has dest(-214,120,128,160) and ranks(97,-17). The actor is
        // behind it while his committed cell is 6 and ahead in cell7.
        // tools/local_dev/test_render007_dev.py compares these literals with the oracle; a gate that hands the oracle's output over is compared here too.
        JsonElement? oracle = null;
        if (System.Environment.GetEnvironmentVariable("ARC_AREA_MOTION_ORACLE") is { Length: > 0 } oraclePath)
        {
            var oracleBytes = File.ReadAllBytes(oraclePath);
            Require(Convert.ToHexString(SHA256.HashData(oracleBytes)).ToLowerInvariant()
                == "54abe9e34094dfc5d032287b7c8f35a988cc5401804996ca9ddbd53e07d35475", "motion oracle identity");
            oracle = JsonDocument.Parse(oracleBytes).RootElement.Clone();
        }
        static int[] Ints(JsonElement value) => value.EnumerateArray().Select(item => item.GetInt32()).ToArray();
        JsonElement? OracleView(string name) => oracle?.GetProperty("views").EnumerateArray().Single(view => view.GetProperty("name").GetString() == name);
        Require(oracle is not { } zooms || Ints(zooms.GetProperty("zooms")).SequenceEqual([1,2,3]), "motion oracle zooms");
        int[] canopyRed = [231,37,19,255];
        async Task Render(string name, int x, int y, int[] actor, bool inFront)
        {
            var expected = inFront ? actor : canopyRed;
            Require(OracleView(name) is not { } bound || Ints(bound.GetProperty("witness")).SequenceEqual([x,y]) && bound.GetProperty("inFront").GetBoolean() == inFront
                && Ints(bound.GetProperty("winner")).SequenceEqual(expected) && Ints(bound.GetProperty("actorColor")).SequenceEqual(actor),
                name + " literal witness differs from the independent oracle");
            if (DisplayServer.GetName() == "headless") return;
            foreach (var zoom in new[] { 1, 2, 3 })
            {
                _camera!.ResetWorld(WorldAnchor, WorldViewport, zoom);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                var transform = _canvas!.GetGlobalTransformWithCanvas();
                var point = transform * new Vector2(x + .5f,y + .5f);
                var sx = (int)MathF.Floor(point.X); var sy = (int)MathF.Floor(point.Y);
                using var image = GetViewport().GetTexture().GetImage();
                Require(image.GetSize() == new Vector2I(800,600) && sx >= 0 && sy >= 0 && sx < 800 && sy < 600, "actual native witness viewport");
                void Pixel(Image pixels, int[] rgba, string view)
                {
                    var c = pixels.GetPixel(sx,sy);
                    var actual = new[] { (int)Math.Round(c.R*255),(int)Math.Round(c.G*255),(int)Math.Round(c.B*255),(int)Math.Round(c.A*255) };
                    Require(actual.SequenceEqual(rgba), $"{name} zoom{zoom} {view} pixel {string.Join(',',actual)} expected {string.Join(',',rgba)}");
                }
                Pixel(image,expected,"winning");
                _canvas.SetStaticVisibilityForReadback(false);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                using(var actorOnly = GetViewport().GetTexture().GetImage()) Pixel(actorOnly,actor,"actor-only");
                _canvas.SetStaticVisibilityForReadback(true); _canvas.SetActorVisibilityForReadback(false);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                using(var canopyOnly = GetViewport().GetTexture().GetImage()) Pixel(canopyOnly,canopyRed,"canopy-only");
                _canvas.SetActorVisibilityForReadback(true);
            }
            _camera!.ResetWorld(WorldAnchor, WorldViewport, 2);
        }
        void Placement(string name, TerrainRect expected)
        {
            GD.Print($"ARC-RENDER-007 AREA grid actual {name} actor={_readyActor?.Destination}");
            Require(OracleView(name) is not { } view || Ints(view.GetProperty("actorRect")) is var rect && new TerrainRect(rect[0],rect[1],rect[2],rect[3]) == expected, name + " literal placement differs from the independent oracle");
            Require(_readyActor?.Destination == expected, $"{name} simulation placement actual={_readyActor?.Destination} expected={expected}");
        }
        int[] idleRight = [24,218,236,255], walkLeft = [18,197,71,255], walkRight = [237,58,184,255];
        _hud!.Visible = false;
        var canopy = _readyArea!.Plan.Commands.Single(c => c.Identity?.Sector == 86570436012 && c.Identity?.SourceIndex == 1);
        Require(oracle is not { } wire || Ints(wire.GetProperty("canopyRect")).SequenceEqual([-214,120,128,160]) && Ints(wire.GetProperty("canopyRanks")).SequenceEqual([97,-17]),
            "canopy literal differs from the independent oracle");
        Require(canopy.Destination == new TerrainRect(-214,120,128,160) && canopy.FirstRank == 97 && canopy.SecondRank == -17,
            $"wire canopy literal placement actual={canopy.Destination} ranks=({canopy.FirstRank},{canopy.SecondRank})");
        Placement("Idle-behind", new TerrainRect(-164,157,9,7));
        await Render("Idle-behind",-157,158,idleRight,false);
        Walk(new(7,1), 25);
        Placement("Walk-behind", new TerrainRect(-174,162,9,7));
        await Render("Walk-behind",-173,163,walkLeft,false);
        Arrive(new(7,1));
        Placement("Idle-front", new TerrainRect(-204,177,9,7));
        await Render("Idle-front",-197,178,idleRight,true);
        Walk(new(8,1), 29);
        Placement("Walk-front", new TerrainRect(-214,182,9,7));
        await Render("Walk-front",-207,183,walkRight,true);
        Arrive(new(8,1)); AreaWorldClickForSelfTest(new(7,1)); Arrive(new(7,1));
        // His tile is the committed cell, which changes in the middle of a step: on the way back he stays in front up to there. Mirrored source column1 (left green) lands at destination column7.
        Walk(new(6,1), 27);
        Placement("Walk-return-front", new TerrainRect(-194,172,9,7));
        await Render("Walk-return-front",-187,173,walkLeft,true);
        At(25);
        Placement("Walk-return-behind", new TerrainRect(-174,162,9,7));
        await Render("Walk-return-behind",-167,163,walkLeft,false);
        Arrive(new(6,1));
    }

    /// <summary>A callback stamped before what the area's input queue has seen fails the scene: the retired session keeps its last state and the scene, its textures and the gate are given up.</summary>
    internal void AreaLateCallbackForSelfTest(TerrainLoadResult result)
    {
        static void Require(bool value, string why) { if (!value) throw new InvalidOperationException("AREA late callback: " + why); }
        AreaWorldPrepareForSelfTest(result.AreaStepSnapshot!, StepDuration.Of(8), zoom: 2);
        var retired = _worldActor.Session!;
        var (state, advance) = (retired.State, retired.LastAdvance);
        _worldTestTime = SimulationTime.At(10); SimulatedSectorKey(Key.S, true);
        _worldTestTime = SimulationTime.At(9);
        InvalidOperationException? failure = null;
        try { SimulatedSectorKey(Key.S, false); } catch (InvalidOperationException error) { failure = error; }
        Require(failure?.Message == "GRID_OBSERVATION_NONMONOTONIC", "its cause: " + failure?.Message);
        Require(ReferenceEquals(retired.State, state) && ReferenceEquals(retired.LastAdvance, advance), "the retired session keeps its state");
        Require(_worldActor.Session is null && _readyArea is null && _readyActor is null && _cache.Count == 0 && _cache.CreatedCount == _cache.DisposedCount && !_worldGate.IsOpen, "the scene is given up whole");
        Require(GetSelfTestSnapshot().Hud.Contains("Diagnostic mode area | failure stage=ActorPlan", StringComparison.Ordinal), "the failure names the area mode");
    }

    /// <summary>A standing hero on the fixture's spawn (6,1), the simulated pad at rest and the gate open; the clock of <see cref="AreaWorldFrameForSelfTest"/> starts again.</summary>
    private void AreaWorldPrepareForSelfTest(AreaStepSnapshot steps, StepDuration? duration, double zoom)
    {
        if (WorldModal) ToggleWorldSettings();
        GetViewport().GuiReleaseFocus(); RetireWorldLifecycle(); StopWorldRoute("the self-test begins a case");
        _worldSettings = DiagnosticWorldPolicy.DefaultInputSettings;
        _worldActor.Configure(steps, SimulationTime.At(0), duration);
        _worldGridInput = new(); _worldTestTime = SimulationTime.At(0); _areaWorldTime = 0; _worldFocused = true;
        SelectSimulatedPadForSelfTest();
        for (var i = 0; i < 3; i++) AreaWorldFrameForSelfTest(StickLevel(default));
        if (!_worldGate.IsOpen) throw new InvalidOperationException("AREA world: two complete neutral frames open the gate");
        PublishWorldSelection(); _camera!.ResetWorld(WorldAnchor, WorldViewport, zoom);
    }

    private int _areaWorldTime;

    /// <summary>One frame, a second of the world's time: the area clock ticks first, because the hero's walk (by click or stick) is a run of the goal table.</summary>
    private void AreaWorldFrameForSelfTest(RawInputFrame pad)
    {
        TickAreaClock(_talkSmokeHostMs += 100);
        WorldFrameForSelfTest(new(-1, default), new[] { pad }, .1, true, SimulationTime.At(++_areaWorldTime));
    }

    private Vector2 AreaWorldScreenForSelfTest(CellCoord cell, double dx = 0, double dy = 0)
    {
        var center = AreaCellPicking.Center(cell);
        return _canvas!.GetGlobalTransformWithCanvas() * new Vector2((float)(center.X + dx), (float)(center.Y + dy));
    }

    /// <summary>A left press on the ground through the production unhandled-input seam.</summary>
    private void AreaWorldClickForSelfTest(CellCoord cell, double dx = 0, double dy = 0, bool ctrl = false, bool macRight = false)
    {
        _worldTestTime = SimulationTime.At(_areaWorldTime);
        var at = AreaWorldScreenForSelfTest(cell, dx, dy);
        _UnhandledInput(new InputEventMouseButton { ButtonIndex = macRight ? MouseButton.Right : MouseButton.Left, Pressed = true, CtrlPressed = ctrl, Position = at });
        _UnhandledInput(new InputEventMouseButton { ButtonIndex = macRight ? MouseButton.Right : MouseButton.Left, Pressed = false, CtrlPressed = ctrl, Position = at });
    }
}
