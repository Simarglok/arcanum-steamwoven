using Arcanum.Data;
using Arcanum.Data.Terrain;
using Arcanum.Data.StaticObjects;
using Arcanum.Presentation;
using Arcanum.World;
using Godot;
using System.Reflection;

namespace Arcanum.TerrainViewer;

public static partial class TerrainViewerSelfTest
{
    public static async void Run(Node host)
    {
        StageClock.Restart();
        try
        {
            // ARC-DEV-032: the self-test reads and writes no setting of the player.
            if (!ViewerAutomatedStorage.Automated || DiagnosticZoomSettingsStore.StoragePath.StartsWith("user://", StringComparison.Ordinal)
                || DiagnosticInputSettingsStore.StoragePath.StartsWith("user://", StringComparison.Ordinal))
                throw new InvalidOperationException("SELF_TEST_SETTINGS_NOT_ISOLATED");
            GD.Print("ARC-DEV-032 self-test PASS settings isolated (the zoom and input stores use no user:// file)");
            // ARC-RENDER-1355: a failed window publication logs the exception's type, message and first stack frames, not only its type name.
            try { new Dictionary<string, int>()["missing-key"] = new Dictionary<string, int>()["missing-key"]; }
            catch (KeyNotFoundException lookup)
            {
                var detail = PublicationFault.Describe(lookup, 3);
                if (!detail.StartsWith("KeyNotFoundException: ", StringComparison.Ordinal) || !detail.Contains("missing-key", StringComparison.Ordinal)
                    || !detail.Contains(" | at ", StringComparison.Ordinal) || detail.Split(" <- ").Length > 3)
                    throw new InvalidOperationException("STREAM_FAILURE_DETAIL " + detail);
                GD.Print("ARC-RENDER-1355 self-test PASS failure detail names the exception and its stack");
            }
            // The stage alone; the full self-test runs it too.
            if (System.Environment.GetEnvironmentVariable("ARC_AREA_GRID_PROBE") == "1")
            {
                Stage("AreaGrid");
                await AssertAreaGridAsync(host);
                host.GetTree().Quit(0);
                return;
            }
            // ARC-UI-1765: the item identify and repair windows' stage alone (opt-in, as the probes: the full self-test runs it after the stages before it).
            if (System.Environment.GetEnvironmentVariable("ARC_AREA_ITEM_SERVICE_PROBE") == "1")
            {
                Stage("AreaItemService");
                await AssertAreaItemServiceAsync(host);
                host.GetTree().Quit(0);
                return;
            }
            // The launcher's stage alone: all of it, or only its kit of parts, its pictures or the time to the first one (TerrainViewerLauncherKitTest.cs, ARC-UI-6420).
            if (System.Environment.GetEnvironmentVariable("ARC_LAUNCHER_PROBE") is { Length: > 0 })
            {
                Stage("Launcher");
                await AssertLauncherAsync(host);
                host.GetTree().Quit(0);
                return;
            }
            if (System.Environment.GetEnvironmentVariable("ARC_AREA_OWNER_SEAM_PROBE") == "1")
            {
                if (DisplayServer.GetName() == "headless") throw new InvalidOperationException("AREA_SEAM_NATIVE_REQUIRED");
                Stage("AreaOwnerSeams");
                await AssertAreaOwnerSeamsAsync(host);
                host.GetTree().Quit(0);
                return;
            }
            if (System.Environment.GetEnvironmentVariable("ARC_AREA_OWNER_PROBE") == "1")
            {
                if (DisplayServer.GetName() == "headless") throw new InvalidOperationException("AREA_OWNER_NATIVE_REQUIRED");
                Stage("AreaOwner");
                await AssertAreaOwnerAsync(host);
                host.GetTree().Quit(0);
                return;
            }
            if (System.Environment.GetEnvironmentVariable("ARC_AREA_COMPOSITION_PROBE") == "1")
            {
                if (DisplayServer.GetName() == "headless") throw new InvalidOperationException("AREA_COMPOSITION_NATIVE_REQUIRED");
                Stage("AreaCompositionMatrix");
                await AssertAreaCompositionMatrixAsync(host);
                host.GetTree().Quit(0);
                return;
            }
            if (System.Environment.GetEnvironmentVariable("ARC_AREA_NEAREST_PROBE") == "1")
            {
                Stage("AreaNearestHoldouts");
                await AssertAreaNearestHoldoutsAsync(host);
                host.GetTree().Quit(0);
                return;
            }
            if (System.Environment.GetEnvironmentVariable("ARC_WORLD_MAIN_SETTINGS_PROBE") == "1")
            {
                if (host is not ViewerToolsApp app) throw new InvalidOperationException("MAIN_SETTINGS_APP_REQUIRED");
                app.SelfTestBootstrap = true; app.SetProcess(false);
                var fixture = WorldFixture();
                app.PublishSyntheticForSelfTest(fixture.Arguments, fixture.Result);
                Stage("WorldMainSettings");
                var verified = await app.WorldMainSettingsForSelfTestAsync();
                app.ClearSyntheticForSelfTest();
                GD.Print("ARC-WORLD-003 main settings focused control " + (verified ? "PASS" : "NOT_VERIFIED") + "; historical cause UNKNOWN; physical usability NOT_VERIFIED");
                host.GetTree().Quit(verified ? 0 : 2);
                return;
            }
            if (System.Environment.GetEnvironmentVariable("ARC_AREA_STABILITY_PROBE") == "1")
            {
                Stage("AreaIndexStability");
                await AssertAreaIndexStabilityAsync(host);
                host.GetTree().Quit(0);
                return;
            }
            if (System.Environment.GetEnvironmentVariable("ARC_AREA_INDEX_PROBE") == "1")
            {
                Stage("AreaIndexMapping");
                await AssertAreaIndexMappingAsync(host);
                host.GetTree().Quit(0);
                return;
            }
            if (System.Environment.GetEnvironmentVariable("ARC_AREA_CONVERSATION_PROBE") == "1")
            {
                Stage("ConversationPanel");
                await AssertConversationPanelAsync(host);
                await AssertConversationPanelArtFontsAsync(host);
                Stage("ConversationRouting");
                await AssertConversationRoutingAsync(host);
                if (!string.IsNullOrWhiteSpace(System.Environment.GetEnvironmentVariable("ARC_AREA_CONVERSATION_GAME_ROOT")))
                {
                    Stage("OriginalConversation");
                    await AssertOriginalConversationAsync(host);
                }
                host.GetTree().Quit(0);
                return;
            }
            if (System.Environment.GetEnvironmentVariable("ARC_AREA_ADMISSION_PROBE") == "1")
            {
                Stage("AreaAdmission");
                await AssertAreaAdmissionAsync(host);
                host.GetTree().Quit(0);
                return;
            }
            // ARC-UI-3143: HD On is the Steamwoven layout now (no separate generated-interface switch), so the synthetic scenes below that switch HD on
            // and measure the whole-factor geometry run with the layout suspended, as the older window smokes do (ARC-UI-2452).
            SteamwovenHud.Suspended = true;
            // ARC-DEV-3803: the full run reads viewports, never the screen, so it draws without presenting; the opt-in
            // probes above keep presenting.
            if (System.Environment.GetEnvironmentVariable(HiddenWindowDrawKeeper.PresentVariable) != "1")
                host.GetNodeOrNull<HiddenWindowDrawKeeper>(HiddenWindowDrawKeeper.NodeName)?.StopPresenting();
            Stage("OneDrawPerFrame");
            await AssertOneDrawPerFrameAsync(host);
            AssertIndependentGeometryConstants();
            Stage("AreaRaster");
            await AssertAreaRasterAsync(host);
            var frame = ArtDecoder.Decode(SyntheticTerrainFixture.CreateArt(), new ArtFrameSelection(0, 0, 0));
            AssertFrameBytes(frame);
            var keys = CreateKeys();
            using var cache = new TerrainTextureCache();
            cache.Upload(CreateTextures(keys, frame));
            cache.UploadStatic(CreateStaticTextures(frame));
            cache.UploadActor(CreateActorTextures(frame));
            AssertUploadOwnership(frame, keys.Tile);
            AssertStaticUploadOwnership(frame);
            AssertActorUploadOwnership(frame);
            AssertAreaRetentionOrder();
            AssertReloadAndExitTextureOwnership(frame);
            AssertWindowMoveKeepsActorTextures(frame);
            AssertReadyStateRetainsOnlyHudMetrics();
            Stage("HiddenHudDefault");
            await AssertHiddenHudDefaultAsync(host);
            Stage("ResponsiveHud");
            await AssertResponsiveHudAsync(host);
            Stage("SyntheticWorldApp");
            await AssertSyntheticWorldAppAsync(host);
            Stage("SyntheticWorldRetirement");
            await AssertSyntheticWorldRetirementAsync(host);
            Stage("AreaCanvas");
            await AssertAreaCanvasAsync(host);
            if (DisplayServer.GetName() != "headless") { Stage("AreaOwner"); await AssertAreaOwnerAsync(host); }
            Stage("AreaCompositionMatrix");
            await AssertAreaCompositionMatrixAsync(host);
            Stage("AreaGrid");
            await AssertAreaGridAsync(host);
            Stage("AreaLighting");
            await AssertAreaLightingAsync(host);
            Stage("AreaRingSwap");
            await AssertAreaRingSwapAsync(host);
            Stage("AreaLocalLighting");
            await AssertAreaLocalLightingAsync(host);
            Stage("HdPresentation");
            await AssertHdPresentationAsync(host);
            Stage("WorldHdPresentation");
            await AssertWorldHdPresentationAsync(host);
            Stage("HdToggle");
            await AssertHdToggleAsync(host);
            Stage("WorldHdToggle");
            await AssertWorldHdToggleAsync(host);
            Stage("InterfaceHd");
            await AssertInterfaceHdAsync(host);
            Stage("PortraitHd");
            AssertPortraitHd();
            Stage("WorldMapHd");
            AssertWorldMapHd();
            Stage("TownMapHd");
            await AssertTownMapHdAsync(host);
            Stage("HdWebp");
            AssertHdWebp();
            Stage("DirectFrameArea");
            await AssertDirectFrameAreaAsync(host);
            await AssertItemPicturesAsync(host);
            await AssertDirectFrameWarmAsync(host);
            Stage("ConversationPanel");
            await AssertConversationPanelAsync(host);
            await AssertConversationPanelArtFontsAsync(host);
            Stage("ConversationRouting");
            await AssertConversationRoutingAsync(host);
            Stage("AreaHover");
            await AssertAreaHoverAsync(host);
            Stage("AreaInventory");
            await AssertAreaInventoryAsync(host);
            Stage("AreaSheet");
            await AssertAreaSheetAsync(host);
            Stage("AreaLogbook");
            await AssertAreaLogbookAsync(host);
            Stage("ChildNodes");
            AssertChildNodesGiveTheEnginesLists();
            Stage("EngineArrays");
            AssertConnectedPadsFollowTheSignal();
            AssertFontGlyphsAreTheEngines();
            Stage("KeptTexts");
            await AssertKeptTextsFollowTheHdSwitchAsync(host);
            Stage("DialogBoxButtons");
            await AssertDialogBoxWithoutButtonArtAsync(host);
            Stage("AreaSaveList");
            await AssertAreaSaveListAsync(host);
            Stage("AreaMainMenu");
            await AssertAreaMainMenuAsync(host);
            Stage("AreaSceneFlow");
            await AssertAreaSceneFlowAsync(host);
            Stage("AreaHeroDeath");
            await AssertAreaHeroDeathAsync(host);
            Stage("AreaOptions");
            await AssertAreaOptionsAsync(host);
            Stage("Launcher");
            await AssertLauncherAsync(host);
            Stage("AreaSchematics");
            await AssertAreaSchematicsAsync(host);
            Stage("AreaBarter");
            await AssertAreaBarterAsync(host);
            Stage("AreaBarterQuantity");
            await AssertAreaBarterQuantityAsync(host);
            Stage("AreaItemService");
            await AssertAreaItemServiceAsync(host);
            Stage("AreaReading");
            await AssertAreaReadingAsync(host);
            Stage("ArtFocusOut");
            await AssertArtFocusOutAsync(host);
            AssertMapArrowsShown();
            Stage("SheetHeldPress");
            await AssertSheetHeldPressAsync(host);
            Stage("WindowHeldPress");
            await AssertWindowHeldPressAsync(host);
            Stage("WindowShape");
            await AssertWindowShapeAsync(host);
            Stage("PopupScale");
            await AssertPopupScaleAsync(host);
            Stage("OverWorldScale");
            await AssertOverWorldScaleAsync(host);
            Stage("ViewerAudio");
            await AssertViewerAudioAsync(host);
            Stage("VisualToggleApp");
            await AssertVisualToggleAppAsync(host);

            if (DisplayServer.GetName() != "headless")
            {
                Stage("CanvasOracles");
                await AssertCanvasOraclesAsync(host, cache, keys);
                Stage("CombinedCanvasOracle");
                await AssertCombinedCanvasOracleAsync(host, cache, keys.Red);
                Stage("StaticRasterPolicies");
                await AssertStaticRasterPoliciesAsync(host, cache, keys.Red);
                GD.Print("ARC-RENDER-005 self-test PASS terrain/static/actor production-app pixel oracle");
            }
            else
            {
                // The dummy renderer cannot read a ViewportTexture. Plans and
                // source constants are still constructed, but no pixels are claimed.
                AssertPlanConstants(keys.Tile, keys.Facade);
                AssertCombinedPlan();
                AssertActorPlan();
                GD.Print("ARC-RENDER-005 self-test PASS terrain/static/actor structural plan; graphical readback NOT_VERIFIED headless");
            }
            host.GetTree().Quit(0);
            GD.Print("ARC-WORLD-001 self-test PASS combined scene/control/lifecycle; physical usability NOT_READY");
        }
        catch (Exception exception)
        {
            GD.PrintErr($"ARC-RENDER-003 self-test FAIL RenderFailure synthetic={exception.GetType().Name}:{exception.Message}");
            host.GetTree().Quit(1);
        }
    }

    // ARC-DEV-043: each frame-bound stage names itself as it begins, with the time since the self-test began and whether
    // the window can draw and has focus, and the line is flushed at once (a release export does not flush each print), so a
    // run stopped by its timeout shows the stage it waited in.
    private static readonly System.Diagnostics.Stopwatch StageClock = new();

    internal static void Stage(string name)
    {
        GD.Print($"ARC-DEV-043 self-test stage {name} begin t={StageClock.ElapsedMilliseconds}ms"
                 + $" can-draw={DisplayServer.WindowCanDraw()} focused={DisplayServer.WindowIsFocused()}"
                 + $" forced-draws={HiddenWindowDrawKeeper.ForcedDraws} frames={Engine.GetProcessFrames()}");
        if (OperatingSystem.IsWindows()) return;
        // A diagnostic line never changes the outcome: a missing libc only loses the flush.
        try { _ = FlushAllStreams(IntPtr.Zero); }
        catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException) { }
    }

    [System.Runtime.InteropServices.DllImport("libc", EntryPoint = "fflush")]
    private static extern int FlushAllStreams(IntPtr stream);

    private static (TerrainTextureKey Tile, TerrainTextureKey Facade, TerrainTextureKey Red, TerrainTextureKey Green, TerrainTextureKey Blue) CreateKeys()
        => (new("synthetic", 1, 0, 1, "tile", 0, 0, 0), new("synthetic", 2, 0, 1, "facade", 0, 0, 0),
            new("synthetic", 3, 0, 1, "red", 0, 0, 0), new("synthetic", 4, 0, 1, "green", 0, 0, 0),
            new("synthetic", 5, 0, 1, "blue", 0, 0, 0));

    private static Dictionary<TerrainTextureKey, DecodedTerrainTexture> CreateTextures(
        (TerrainTextureKey Tile, TerrainTextureKey Facade, TerrainTextureKey Red, TerrainTextureKey Green, TerrainTextureKey Blue) keys, ArtFrame frame)
        => new()
        {
            [keys.Tile] = new(keys.Tile, frame.Width, frame.Height, frame.Rgba.ToArray()),
            [keys.Facade] = new(keys.Facade, frame.Width, frame.Height, frame.Rgba.ToArray()),
            [keys.Red] = Solid(keys.Red, 255, 0, 0),
            [keys.Green] = Solid(keys.Green, 0, 255, 0),
            [keys.Blue] = Solid(keys.Blue, 0, 0, 255)
        };

    private static DecodedTerrainTexture Solid(TerrainTextureKey key, byte r, byte g, byte b)
    {
        var rgba = new byte[SyntheticTerrainFixture.Width * SyntheticTerrainFixture.Height * 4];
        for (var offset = 0; offset < rgba.Length; offset += 4)
        {
            rgba[offset] = r; rgba[offset + 1] = g; rgba[offset + 2] = b; rgba[offset + 3] = 255;
        }
        return new DecodedTerrainTexture(key, SyntheticTerrainFixture.Width, SyntheticTerrainFixture.Height, rgba);
    }

    private static Dictionary<StaticSceneryTextureKey, DecodedStaticTexture> CreateStaticTextures(ArtFrame frame)
    {
        var key = new StaticSceneryTextureKey(new StaticObjectResourceIdentity(9, 0, 1, new string('c', 64)), 0, 0, 0);
        return new Dictionary<StaticSceneryTextureKey, DecodedStaticTexture> { [key] = new(key, frame.Width, frame.Height, frame.Rgba.ToArray()) };
    }

    private static ActorDiagnosticTextureKey ActorKey(ActorDiagnosticResource resource, int group)
        => new(resource.Ordinal, resource.Selector, group, 0, resource.Palette);

    private static Dictionary<ActorDiagnosticTextureKey, DecodedActorTexture> CreateActorTextures(ArtFrame frame)
    {
        var key = ActorKey(ActorDiagnosticProfile.HumanFixed.Idle, 7);
        return new Dictionary<ActorDiagnosticTextureKey, DecodedActorTexture> { [key] = new(key, frame.Width, frame.Height, frame.Rgba.ToArray()) };
    }

    private static async Task AssertCanvasOraclesAsync(Node host, TerrainTextureCache cache,
        (TerrainTextureKey Tile, TerrainTextureKey Facade, TerrainTextureKey Red, TerrainTextureKey Green, TerrainTextureKey Blue) keys)
    {
        // Each case is an isolated production canvas; expectations below are
        // literals and do not use TerrainGeometry or a command under test.
        using (var image = await RenderAsync(host, cache, FullTile(keys.Tile)))
        {
            AssertPixel(image, 1, 0, 0, 0, 0, 0);
            AssertPixel(image, 2, 0, 0, 0, 255, 255);
            AssertPixel(image, 78, 0, 255, 255, 255, 255);
            AssertPixel(image, 79, 0, 0, 0, 0, 0);
        }
        using (var image = await RenderAsync(host, cache, FullFacade(keys.Facade)))
        {
            AssertPixel(image, 1, 0, 0, 0, 0, 0);
            AssertPixel(image, 80, 0, 0, 255, 0, 255);
            AssertPixel(image, 81, 0, 0, 0, 0, 0);
        }
        using (var image = await RenderAsync(host, cache, CroppedTile(keys.Tile)))
        {
            AssertPixel(image, 3, 2, 255, 0, 0, 255);
            AssertPixel(image, 4, 2, 0, 255, 0, 255);
            AssertPixel(image, 2, 2, 0, 0, 0, 0);
            AssertPixel(image, 3, 37, 0, 0, 0, 0);
        }
        using (var image = await RenderAsync(host, cache, FlippedTile(keys.Tile)))
        {
            AssertPixel(image, 117, 20, 0, 0, 255, 255);
            AssertPixel(image, 118, 20, 0, 0, 0, 0);
        }
        using (var image = await RenderAsync(host, cache, LayerOverlap(keys.Red, keys.Green))) AssertPixel(image, 5, 5, 0, 255, 0, 255);
        using (var image = await RenderAsync(host, cache, YOverlap(keys.Red, keys.Green))) AssertPixel(image, 45, 25, 0, 255, 0, 255);
        using (var image = await RenderAsync(host, cache, XOverlap(keys.Red, keys.Blue))) AssertPixel(image, 5, 25, 0, 0, 255, 255);
        using (var image = await RenderAsync(host, cache, OrdinalOverlap(keys.Red, keys.Green))) AssertPixel(image, 5, 5, 0, 255, 0, 255);
    }

    private static async Task<Image> RenderAsync(Node host, TerrainTextureCache cache, TerrainScenePlan plan)
    {
        var viewport = new SubViewport { Size = new Vector2I(200, 100), TransparentBg = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
        var canvas = new TerrainCanvas();
        viewport.AddChild(canvas);
        host.AddChild(viewport);
        canvas.Publish(plan, cache);
        await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
        await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
        var image = viewport.GetTexture().GetImage();
        viewport.QueueFree();
        return image;
    }

    private static async Task AssertCombinedCanvasOracleAsync(Node host, TerrainTextureCache cache, TerrainTextureKey terrainKey)
    {
        var terrain = Plan(new TerrainRect(0, 0, 100, 60), [Input(30, terrainKey, TerrainKind.Tile, 0, 0, 0)]);
        var identity = new StaticObjectResourceIdentity(9, 0, 1, new string('c', 64));
        var statics = StaticSceneryScenePlan.CreateSynthetic([new StaticSceneryPlanInput(4, 0, 0, 20, 20, identity, 0, 0, 0,
            SyntheticTerrainFixture.Width, SyntheticTerrainFixture.Height, 0, 0, 0, 0, false)]);
        var viewport = new SubViewport { Size = new Vector2I(100, 60), TransparentBg = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
        var canvas = new TerrainCanvas();
        viewport.AddChild(canvas); host.AddChild(viewport); canvas.Publish(DiagnosticScenePlan.Create(terrain, statics), cache);
        await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
        await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
        using var image = viewport.GetTexture().GetImage();
        AssertPixel(image, 20, 20, 255, 0, 0, 255);
        AssertPixel(image, 21, 20, 0, 0, 255, 255);
        viewport.QueueFree();
    }

    /// <summary>ARC-DEV-052: outside the debug mode and automated runs the panel starts hidden; a failure stays on screen as a
    /// line of its own while it is hidden, and Ctrl+Shift+F10 shows and hides the panel.</summary>
    private static async Task AssertHiddenHudDefaultAsync(Node host)
    {
        var viewport = new SubViewport { Size = new Vector2I(512, 300), TransparentBg = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
        var hud = new TerrainDiagnosticHud { Name = "Hud" };
        viewport.AddChild(hud);
        host.AddChild(viewport);
        await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
        void Require(bool condition, string what) { if (!condition) throw new InvalidOperationException($"ARC-DEV-052 hidden HUD: {what}."); }
        void Chord(bool pressed) => hud._Input(new InputEventKey { Keycode = Key.F10, Pressed = pressed, CtrlPressed = true, ShiftPressed = true });
        Require(!hud.PanelShown && !hud.FailureLineShown, "the panel starts hidden with no failure line");
        hud.SetDiagnosticText("Diagnostic mode crash-site-area | ready", automatedTestMode: false);
        Require(!hud.PanelShown && !hud.FailureLineShown, "a status shows neither the panel nor a failure line");
        const string failure = "Diagnostic mode unresolved | failure stage=GameFolder code=StartFailed";
        hud.SetDiagnosticText(failure, automatedTestMode: false, failure: true);
        Require(hud.FailureLineShown && hud.FailureLineText == failure && !hud.PanelShown, "a failure shows its line, not the panel");
        Chord(true); Chord(false);
        Require(hud.PanelShown && !hud.FailureLineShown && hud.Text.Contains(failure, StringComparison.Ordinal),
            "Ctrl+Shift+F10 shows the panel with the failure in it, the separate line gone");
        Chord(true); Chord(false);
        Require(!hud.PanelShown && hud.FailureLineShown, "Ctrl+Shift+F10 hides the panel again and the failure line returns");
        hud.SetDiagnosticText("Diagnostic mode crash-site-area | ready", automatedTestMode: false);
        Require(!hud.FailureLineShown, "a later status clears the failure line");
        hud.ShowPanel("self-test");
        Require(hud.PanelShown, "ShowPanel shows the panel");
        viewport.QueueFree();
        await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    private static async Task AssertResponsiveHudAsync(Node host)
    {
        var fixture = WorldFixture();
        var viewport = new SubViewport { Size = new Vector2I(512, 300), TransparentBg = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
        var app = new ViewerToolsApp { SelfTestBootstrap = true }; app.SetProcess(false);
        viewport.AddChild(app);
        host.AddChild(viewport);
        await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
        app.PublishSyntheticForSelfTest(fixture.Arguments, fixture.Result);
        await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
        var hud = app.GetNode<TerrainDiagnosticHud>("Hud");
        hud.AddOverflowProbeForSelfTest();
        await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
        var invariant = app.GetSelfTestSnapshot();
        // ARC-UI-3575, ARC-UI-3640: 528x400 is the smallest viewport of the bound (narrower wraps the header onto more lines,
        // lower leaves less than the 140 px of the button and the header); docs/rendering/terrain-viewer.md.
        foreach (var size in new[] { new Vector2I(528, 400), new Vector2I(800, 500), new Vector2I(1280, 800) })
        {
            viewport.Size = size;
            await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
            var rect = hud.Rect;
            if (hud.GlobalPosition.X < 16 || hud.GlobalPosition.Y < 16 || hud.Height > (size.Y * 0.35f) + 1
                || rect.Position.X < 0 || rect.Position.Y < 0 || rect.End.X > size.X || rect.End.Y > size.Y)
                throw new InvalidOperationException($"Diagnostic HUD escaped its 16px/35% viewport bounds at {size}.");
            // ARC-UI-3640: the scrolled detail stays readable in a small window.
            if (size == new Vector2I(800, 500) && hud.DetailViewHeight < 40)
                throw new InvalidOperationException($"Diagnostic HUD left the scrolled detail {hud.DetailViewHeight} px of height at {size}, under 40.");
            var scrollBefore = hud.VerticalScrollValue;
            hud.MoveVerticalScroll();
            await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
            var scrollMoved = !Mathf.IsEqualApprox(scrollBefore, hud.VerticalScrollValue);
            if (!hud.IsScrollable || !hud.HasVerticalOverflow || !scrollMoved || !hud.DetailWraps
                || !hud.Text.Contains("AUTOMATED TEST MODE", StringComparison.Ordinal)
                || !hud.Text.Contains("Mode: world-diagnostic", StringComparison.Ordinal)
                || !hud.Text.Contains("Original placement/movement/visual parity: NOT VERIFIED", StringComparison.Ordinal)
                || !hud.StickyVisible || hud.HasHorizontalClipping)
                throw new InvalidOperationException($"Diagnostic HUD lost its sticky limits or scrollable detail contract at {size}: configured={hud.IsScrollable} overflow={hud.HasVerticalOverflow} moved={scrollMoved} scroll={scrollBefore}->{hud.VerticalScrollValue} wraps={hud.DetailWraps} sticky={hud.StickyVisible} horizontal={hud.HasHorizontalClipping}.");
            var after = app.GetSelfTestSnapshot();
            if (after.Actor != invariant.Actor || after.Input != invariant.Input || after.CacheCount != invariant.CacheCount || after.CameraZoom != invariant.CameraZoom)
                throw new InvalidOperationException("Viewport resize mutated renderer, actor input, or published scene state.");
        }
        viewport.QueueFree();
        await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    private static void AssertTransformedPixel(Image image, Transform2D transform, int worldX, int worldY, (byte R, byte G, byte B) expected)
    {
        var point = transform * new Vector2(worldX, worldY);
        var x = (int)Math.Round(point.X);
        var y = (int)Math.Round(point.Y);
        for (var sampleY = y - 1; sampleY <= y + 1; sampleY++)
        for (var sampleX = x - 1; sampleX <= x + 1; sampleX++)
        {
            if (sampleX < 0 || sampleY < 0 || sampleX >= image.GetWidth() || sampleY >= image.GetHeight()) continue;
            var pixel = image.GetPixel(sampleX, sampleY);
            if (Math.Abs(Math.Round(pixel.R * 255) - expected.R) <= 1 && Math.Abs(Math.Round(pixel.G * 255) - expected.G) <= 1
                && Math.Abs(Math.Round(pixel.B * 255) - expected.B) <= 1 && Math.Round(pixel.A * 255) == 255) return;
        }
        throw new InvalidOperationException($"Synthetic literal pixel oracle failed at world=({worldX},{worldY}) screen=({x},{y}) expected={expected} actual={image.GetPixel(Math.Clamp(x,0,image.GetWidth()-1),Math.Clamp(y,0,image.GetHeight()-1))}.");
    }

    private static void AssertGuideAt(Image image, Transform2D transform, int worldX, int worldY, bool yellow)
    {
        var point = transform * new Vector2(worldX, worldY);
        if (!HasSyntheticGuideColor(image, new Vector2I((int)Math.Round(point.X), (int)Math.Round(point.Y)), yellow))
            throw new InvalidOperationException(yellow ? "Synthetic yellow anchor oracle failed." : "Synthetic magenta rectangle oracle failed.");
    }

    private static bool HasSyntheticGuideColor(Image image, Vector2I center, bool yellow)
    {
        for (var y = center.Y - 5; y <= center.Y + 5; y++)
        for (var x = center.X - 5; x <= center.X + 5; x++)
        {
            if (x < 0 || y < 0 || x >= image.GetWidth() || y >= image.GetHeight()) continue;
            var pixel = image.GetPixel(x, y);
            if (yellow ? pixel.R > .9f && pixel.G > .9f && pixel.B < .2f : pixel.R > .9f && pixel.G < .2f && pixel.B > .9f)
                return true;
        }
        return false;
    }

    private static async Task AssertStaticRasterPoliciesAsync(Node host, TerrainTextureCache cache, TerrainTextureKey terrainKey)
    {
        // Literal asymmetric RGBA keeps this oracle independent of the ART
        // fixture's layout.  It exercises the production static canvas pass:
        // transparent source pixels retain terrain, X flip swaps only X, and
        // equal anchors paint the larger source-index command last.
        var identity = new StaticObjectResourceIdentity(31, 0, 6, new string('e', 64));
        var asymmetric = new StaticSceneryTextureKey(identity, 0, 0, 0);
        var overlapFirst = new StaticSceneryTextureKey(identity, 0, 1, 0);
        var overlapLast = new StaticSceneryTextureKey(identity, 0, 2, 0);
        cache.UploadStatic(new Dictionary<StaticSceneryTextureKey, DecodedStaticTexture>
        {
            [asymmetric] = new(asymmetric, 3, 2, Rgba(
                (0, 0, 0, 0), (10, 20, 30, 255), (40, 50, 60, 255),
                (70, 80, 90, 255), (100, 110, 120, 255), (130, 140, 150, 255))),
            [overlapFirst] = new(overlapFirst, 3, 2, SolidRgba(3, 2, 1, 2, 3)),
            [overlapLast] = new(overlapLast, 3, 2, SolidRgba(3, 2, 200, 201, 202))
        });
        var terrain = Plan(new TerrainRect(0, 0, 100, 60), [Input(40, terrainKey, TerrainKind.Tile, 0, 0, 0)]);
        var unflipped = StaticSceneryScenePlan.CreateSynthetic([StaticInput(4, 10, 10, identity, 0, false)]);
        using (var image = await RenderDiagnosticAsync(host, cache, terrain, unflipped))
        {
            AssertPixel(image, 10, 10, 255, 0, 0, 255); // transparent static leaves terrain.
            AssertPixel(image, 11, 10, 10, 20, 30, 255);
            AssertPixel(image, 12, 10, 40, 50, 60, 255);
            AssertPixel(image, 10, 11, 70, 80, 90, 255);
        }
        var flipped = StaticSceneryScenePlan.CreateSynthetic([StaticInput(4, 10, 10, identity, 0, true)]);
        using (var image = await RenderDiagnosticAsync(host, cache, terrain, flipped))
        {
            AssertPixel(image, 10, 10, 40, 50, 60, 255);
            AssertPixel(image, 11, 10, 10, 20, 30, 255);
            AssertPixel(image, 12, 10, 255, 0, 0, 255); // same rectangle, reversed X only.
            AssertPixel(image, 10, 11, 130, 140, 150, 255); // no Y flip.
        }
        var overlap = StaticSceneryScenePlan.CreateSynthetic([
            StaticInput(7, 30, 10, identity, 1, false), StaticInput(9, 30, 10, identity, 2, false)]);
        using var overlapImage = await RenderDiagnosticAsync(host, cache, terrain, overlap);
        AssertPixel(overlapImage, 31, 10, 200, 201, 202, 255);
    }

    private static StaticSceneryPlanInput StaticInput(int sourceIndex, int offsetX, int offsetY, StaticObjectResourceIdentity identity, int frame, bool flipX)
        => new(sourceIndex, 0, 0, offsetX, offsetY, identity, 0, frame, 0, 3, 2, 0, 0, 0, 0, flipX);

    private static byte[] Rgba(params (byte R, byte G, byte B, byte A)[] pixels)
        => pixels.SelectMany(pixel => new[] { pixel.R, pixel.G, pixel.B, pixel.A }).ToArray();

    private static byte[] SolidRgba(int width, int height, byte r, byte g, byte b)
        => Rgba(Enumerable.Repeat((r, g, b, (byte)255), checked(width * height)).ToArray());

    private static async Task<Image> RenderDiagnosticAsync(Node host, TerrainTextureCache cache, TerrainScenePlan terrain, StaticSceneryScenePlan statics)
    {
        var viewport = new SubViewport { Size = new Vector2I(100, 60), TransparentBg = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
        var canvas = new TerrainCanvas();
        viewport.AddChild(canvas); host.AddChild(viewport);
        canvas.Publish(DiagnosticScenePlan.Create(terrain, statics), cache);
        await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
        await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
        var image = viewport.GetTexture().GetImage();
        viewport.QueueFree();
        return image;
    }

    private static void AssertCombinedPlan()
    {
        var identity = new StaticObjectResourceIdentity(9, 0, 1, new string('c', 64));
        var statics = StaticSceneryScenePlan.CreateSynthetic([new StaticSceneryPlanInput(4, 0, 0, 20, 20, identity, 0, 0, 0, 3, 3, 0, 0, 0, 0, false)]);
        if (statics.Commands.Single().Destination != new TerrainRect(20, 20, 3, 3)) throw new InvalidOperationException("Combined static geometry differs from literal oracle.");
    }

    private static void AssertActorPlan()
    {
        var idle = ActorDiagnosticProfile.HumanFixed.Idle;
        var frame = new ActorDiagnosticFrame(ActorKey(idle, 7), 3, 2, 0, 0, 8, -1, idle.FramesPerGroup, idle.RawFramesPerSecond);
        var plan = ActorDiagnosticScenePlan.CreateSynthetic(new ActorDiagnosticPlacementInput(0, 0, 10, 20, 0, 0,
            ActorDiagnosticRenderBranch.NormalUncached, 100, false, ActorDiagnosticAction.Idle, 1, 0, 3, 2, 0, 0, 8, -1), [frame],
            ActorDiagnosticProfile.HumanFixed);
        if (!plan.Current.FlipX || plan.Current.Destination != new TerrainRect(8, 40, 3, 2) || plan.Current.EffectiveOffsetX != -8)
            throw new InvalidOperationException("Actor mirror geometry differs from literal structural oracle.");
    }

    private static TerrainScenePlan FullTile(TerrainTextureKey key) => Plan(new TerrainRect(0, 0, 100, 60), [Input(10, key, TerrainKind.Tile, 0, 0, 0)]);
    private static TerrainScenePlan FullFacade(TerrainTextureKey key) => Plan(new TerrainRect(0, 0, 100, 60), [Input(11, key, TerrainKind.Facade, 0, 0, 0xB00000C1)]);
    private static TerrainScenePlan CroppedTile(TerrainTextureKey key) => Plan(new TerrainRect(3, 2, 74, 35), [Input(12, key, TerrainKind.Tile, 0, 0, 0)]);
    private static TerrainScenePlan FlippedTile(TerrainTextureKey key) => Plan(new TerrainRect(0, 0, 150, 80), [Input(13, key, TerrainKind.Tile, 0, 1, 0xC1)]);
    private static TerrainScenePlan LayerOverlap(TerrainTextureKey red, TerrainTextureKey green) => Plan(new TerrainRect(0, 0, 100, 60), [Input(14, red, TerrainKind.Tile, 0, 0, 0), Input(15, green, TerrainKind.Facade, 0, 0, 0)]);
    private static TerrainScenePlan YOverlap(TerrainTextureKey red, TerrainTextureKey green) => Plan(new TerrainRect(0, 0, 150, 80), [Input(16, red, TerrainKind.Tile, 0, 0, 0), Input(17, green, TerrainKind.Tile, 0, 1, 0)]);
    private static TerrainScenePlan XOverlap(TerrainTextureKey red, TerrainTextureKey blue) => Plan(new TerrainRect(-50, 0, 200, 80), [Input(18, red, TerrainKind.Tile, 0, 0, 0), Input(19, blue, TerrainKind.Tile, 1, 0, 0)]);
    private static TerrainScenePlan OrdinalOverlap(TerrainTextureKey red, TerrainTextureKey green) => Plan(new TerrainRect(0, 0, 100, 60), [Input(20, red, TerrainKind.Tile, 0, 0, 0), Input(21, green, TerrainKind.Tile, 0, 0, 0)]);

    private static TerrainPlanInput Input(int ordinal, TerrainTextureKey key, TerrainKind kind, int x, int y, uint rawId)
        => new(ordinal, key, kind, x, y, rawId, SyntheticTerrainFixture.Width, SyntheticTerrainFixture.Height,
            new TerrainDiagnosticOrderKey(TerrainDiagnosticMode.EditorDiagnostic, 99, -99, -99));
    private static TerrainScenePlan Plan(TerrainRect bounds, IEnumerable<TerrainPlanInput> inputs) => TerrainScenePlan.CreateSynthetic(bounds, inputs);

    private static void AssertPlanConstants(TerrainTextureKey tile, TerrainTextureKey facade)
    {
        var full = FullTile(tile).Commands.Single();
        var facadeCommand = FullFacade(facade).Commands.Single();
        var crop = CroppedTile(tile).Commands.Single();
        var flip = FlippedTile(tile).Commands.Single();
        if (full.Source != new TerrainRect(0, 0, 78, 40) || full.Destination != new TerrainRect(1, 0, 78, 40)
            || facadeCommand.Source != new TerrainRect(0, 0, 80, 40) || facadeCommand.Destination != new TerrainRect(1, 0, 80, 40)
            || crop.Source != new TerrainRect(2, 2, 74, 35) || crop.Destination != new TerrainRect(3, 2, 74, 35)
            || !flip.FlipX) throw new InvalidOperationException("Production placement differs from literal oracle constants.");
    }

    private static void AssertIndependentGeometryConstants()
    {
        var key = new TerrainTextureKey("constants", 1, 0, 1, "constants", 0, 0, 0);
        // The pre-anchor values are literal independent expectations. The
        // production projection and production placement are checked in two
        // separate assertions so an accidental anchor change cannot mask a
        // projection error (especially the documented 30,32 -> 80,1240).
        var points = new[] { (0, 0, 0, 0), (1, 0, -40, 20), (0, 1, 40, 20), (63, 0, -2520, 1260), (0, 63, 2520, 1260), (63, 63, 0, 2520), (30, 32, 80, 1240) };
        var plan = Plan(new TerrainRect(-2600, -1, 5200, 2600), points.Select((point, ordinal) => Input(ordinal, key, TerrainKind.Tile, point.Item1, point.Item2, 0)));
        foreach (var point in points)
        {
            var command = plan.Commands.Single(candidate => candidate.Order.LocalX == point.Item1 && candidate.Order.LocalY == point.Item2);
            var projected = TerrainGeometry.Project(point.Item1, point.Item2);
            if (projected.X != point.Item3 || projected.Y != point.Item4
                || command.Destination.X != point.Item3 + 1 || command.Destination.Y != point.Item4
                || command.Source.Width != 78 || command.Source.Height != 40)
                throw new InvalidOperationException("Projection, +1 anchor, or tile footprint mismatch.");
        }
    }

    private static void AssertFrameBytes(ArtFrame frame)
    {
        if (frame.Width != SyntheticTerrainFixture.Width || frame.Height != SyntheticTerrainFixture.Height || frame.Rgba.Count != SyntheticTerrainFixture.Width * SyntheticTerrainFixture.Height * 4)
            throw new InvalidOperationException("Fixture dimensions changed.");
        AssertRgba(frame.Rgba, 0, 0, 0, 0, 0, 0);
        AssertRgba(frame.Rgba, 1, 0, 0, 0, 255, 255);
        AssertRgba(frame.Rgba, 79, 0, 0, 255, 0, 255);
        AssertRgba(frame.Rgba, 2, 2, 255, 0, 0, 255);
    }

    private static void AssertUploadOwnership(ArtFrame frame, TerrainTextureKey key)
    {
        var attempts = 0;
        var disposals = 0;
        using var cache = new TerrainTextureCache(image =>
        {
            attempts++;
            if (attempts == 2) throw new InvalidOperationException("injected upload failure");
            return ImageTexture.CreateFromImage(image);
        }, _ => disposals++);
        var second = new TerrainTextureKey("synthetic", 99, 0, 1, "second", 0, 0, 0);
        try { cache.Upload(new Dictionary<TerrainTextureKey, DecodedTerrainTexture> { [key] = new(key, frame.Width, frame.Height, frame.Rgba.ToArray()), [second] = new(second, frame.Width, frame.Height, frame.Rgba.ToArray()) }); }
        catch (InvalidOperationException) { }
        if (cache.Count != 0 || disposals != 1) throw new InvalidOperationException("Partial texture upload was not rolled back exactly once.");
        cache.Clear();
        if (disposals != 1) throw new InvalidOperationException("Repeated cache clear disposed an already rolled-back texture.");
    }

    // Area frame LRU: frames that leave the view are evicted least recently used first
    // once the frame or byte allowance is exceeded, and a new repository releases all.
    private static void AssertAreaRetentionOrder()
    {
        var disposed = new List<ImageTexture>();
        AreaFrameKey Key(int frame) => new(null!, 0, 0, frame, "synthetic-retention", "", 0, "");
        var repository = Enumerable.Range(0, 4).ToDictionary(Key, _ => new DecodedAreaFrame(2, 2, new byte[16]));
        foreach (var (frames, bytes) in new[] { (1, long.MaxValue), (int.MaxValue, 16L) })
        {
            disposed.Clear();
            using var cache = new TerrainTextureCache(ImageTexture.CreateFromImage, texture => { disposed.Add(texture); texture.Dispose(); }) { AreaRetainFrames = frames, AreaRetainBytes = bytes };
            void Show(params int[] keys) => cache.UploadAreaVisible(repository, keys.Select(Key).ToHashSet());
            bool Has(int frame) => cache.TryGet(Key(frame), out _);
            Show(0); Show(1); Show(2);
            if (Has(0) || !Has(1) || !Has(2) || disposed.Count != 1 || cache.AreaCount != 2
                || cache.AreaVisibleFrames != 1 || cache.AreaVisibleBytes != 16 || cache.AreaRgbaBytes != 32)
                throw new InvalidOperationException("AREA retention did not evict the least recently used frame.");
            Show(1, 3);
            if (Has(0) || !Has(1) || !Has(2) || !Has(3) || disposed.Count != 1 || cache.AreaRgbaBytes != 48)
                throw new InvalidOperationException("AREA retention lost a frame within its allowance.");
            Show(3);
            if (Has(2) || !Has(1) || !Has(3) || disposed.Count != 2)
                throw new InvalidOperationException("AREA retention evicted out of order.");
            Show(0);
            if (!Has(0) || Has(1) || !Has(3) || disposed.Count != 3 || cache.AreaCount != 2)
                throw new InvalidOperationException("AREA retention kept frames beyond its allowance.");
            var replacement = repository.ToDictionary(pair => pair.Key, pair => pair.Value);
            cache.UploadAreaVisible(replacement, new HashSet<AreaFrameKey> { Key(0) });
            if (disposed.Count != 5 || cache.AreaCount != 1 || cache.AreaRgbaBytes != 16)
                throw new InvalidOperationException("AREA repository change kept another repository's textures.");
        }
        foreach (var invalid in new Func<TerrainTextureCache>[] { () => new() { AreaRetainFrames = -1 }, () => new() { AreaRetainBytes = -1 } })
        {
            try { using var rejected = invalid(); }
            catch (ArgumentOutOfRangeException) { continue; }
            throw new InvalidOperationException("AREA retention accepted a negative allowance.");
        }
    }

    private static void AssertStaticUploadOwnership(ArtFrame frame)
    {
        var identity = new StaticObjectResourceIdentity(9, 0, 1, new string('d', 64));
        var first = new StaticSceneryTextureKey(identity, 0, 0, 0);
        var second = new StaticSceneryTextureKey(identity, 0, 1, 0);
        var attempts = 0;
        var disposals = 0;
        using var cache = new TerrainTextureCache(image =>
        {
            attempts++;
            if (attempts == 2) throw new InvalidOperationException("injected static upload failure");
            return ImageTexture.CreateFromImage(image);
        }, _ => disposals++);
        try
        {
            cache.UploadStatic(new Dictionary<StaticSceneryTextureKey, DecodedStaticTexture>
            {
                [first] = new(first, frame.Width, frame.Height, frame.Rgba.ToArray()),
                [second] = new(second, frame.Width, frame.Height, frame.Rgba.ToArray())
            });
        }
        catch (InvalidOperationException) { }
        if (cache.Count != 0 || disposals != 1) throw new InvalidOperationException("Partial static texture upload was not rolled back exactly once.");
        cache.Clear();
        if (disposals != 1) throw new InvalidOperationException("Repeated static cache clear disposed an already rolled-back texture.");
    }

    private static void AssertActorUploadOwnership(ArtFrame frame)
    {
        var first = ActorKey(ActorDiagnosticProfile.HumanFixed.Idle, 0);
        var second = ActorKey(ActorDiagnosticProfile.HumanFixed.Walk, 0);
        var attempts = 0;
        var disposals = 0;
        using var cache = new TerrainTextureCache(image =>
        {
            attempts++;
            if (attempts == 2) throw new InvalidOperationException("injected actor upload failure");
            return ImageTexture.CreateFromImage(image);
        }, _ => disposals++);
        try
        {
            cache.UploadActor(new Dictionary<ActorDiagnosticTextureKey, DecodedActorTexture>
            {
                [first] = new(first, frame.Width, frame.Height, frame.Rgba.ToArray()),
                [second] = new(second, frame.Width, frame.Height, frame.Rgba.ToArray())
            });
        }
        catch (InvalidOperationException) { }
        if (cache.Count != 0 || disposals != 1) throw new InvalidOperationException("Partial actor texture upload was not rolled back exactly once.");
        cache.Clear();
        if (disposals != 1) throw new InvalidOperationException("Repeated actor cache clear disposed an already rolled-back texture.");
    }

    private static void AssertReloadAndExitTextureOwnership(ArtFrame frame)
    {
        var first = new TerrainTextureKey("synthetic", 100, 0, 1, "reload-first", 0, 0, 0);
        var second = new TerrainTextureKey("synthetic", 101, 0, 1, "reload-second", 0, 0, 0);
        var created = new List<ImageTexture>();
        var disposals = new Dictionary<ImageTexture, int>(ReferenceEqualityComparer.Instance);
        Func<Image, ImageTexture> create = image =>
        {
            var texture = ImageTexture.CreateFromImage(image);
            created.Add(texture);
            return texture;
        };
        Action<ImageTexture> dispose = texture =>
        {
            disposals[texture] = disposals.GetValueOrDefault(texture) + 1;
            texture.Dispose();
        };
        var textures = new Dictionary<TerrainTextureKey, DecodedTerrainTexture>
        {
            [first] = new(first, frame.Width, frame.Height, frame.Rgba.ToArray()),
            [second] = new(second, frame.Width, frame.Height, frame.Rgba.ToArray())
        };
        var staticIdentity = new StaticObjectResourceIdentity(10, 0, 1, new string('f', 64));
        var staticKey = new StaticSceneryTextureKey(staticIdentity, 0, 0, 0);
        var staticTextures = new Dictionary<StaticSceneryTextureKey, DecodedStaticTexture>
        {
            [staticKey] = new(staticKey, frame.Width, frame.Height, frame.Rgba.ToArray())
        };
        var actorKey = ActorKey(ActorDiagnosticProfile.HumanFixed.Idle, 0);
        var actorTextures = new Dictionary<ActorDiagnosticTextureKey, DecodedActorTexture>
        {
            [actorKey] = new(actorKey, frame.Width, frame.Height, frame.Rgba.ToArray())
        };
        using (var reloadCache = new TerrainTextureCache(create, dispose))
        {
            reloadCache.Upload(textures);
            reloadCache.UploadStatic(staticTextures);
            reloadCache.UploadActor(actorTextures);
            var firstGeneration = created.ToArray();
            reloadCache.Clear();
            if (firstGeneration.Any(texture => disposals[texture] != 1) || reloadCache.Count != 0)
                throw new InvalidOperationException("Reload did not dispose each replaced texture exactly once.");
            reloadCache.Upload(textures);
            reloadCache.UploadStatic(staticTextures);
            reloadCache.UploadActor(actorTextures);
            var secondGeneration = created.Skip(firstGeneration.Length).ToArray();
            reloadCache.Clear();
            if (secondGeneration.Length != 4 || secondGeneration.Any(texture => disposals[texture] != 1))
                throw new InvalidOperationException("Reload replacement textures were not disposed exactly once.");
        }

        using (var exitCache = new TerrainTextureCache(create, dispose))
        {
            var beforeExit = created.Count;
            exitCache.Upload(textures);
            exitCache.UploadStatic(staticTextures);
            exitCache.UploadActor(actorTextures);
            var exitGeneration = created.Skip(beforeExit).ToArray();
            exitCache.Dispose();
            if (exitCache.Count != 0 || exitGeneration.Length != 4 || exitGeneration.Any(texture => disposals[texture] != 1))
                throw new InvalidOperationException("Exit did not dispose each live texture exactly once.");
        }
    }

    // ARC-RENDER-5451: a window move keeps the drawn body's textures for an upload of the same pixels; a changed body, changed pixels, a load and the exit own theirs as before.
    private static void AssertWindowMoveKeepsActorTextures(ArtFrame frame)
    {
        static void Require(bool value, string why) { if (!value) throw new InvalidOperationException("Window move actor textures: " + why); }
        var idle = ActorKey(ActorDiagnosticProfile.HumanFixed.Idle, 0); var walk = ActorKey(ActorDiagnosticProfile.HumanFixed.Walk, 0); var dyed = idle with { Palette = idle.Palette + 1 };
        var disposals = new Dictionary<ImageTexture, int>(ReferenceEqualityComparer.Instance);
        using var cache = new TerrainTextureCache(null, texture => { disposals[texture] = disposals.GetValueOrDefault(texture) + 1; texture.Dispose(); });
        var query = HdFrameQueries.FromArt(HdFrameQueries.Sha256("synthetic-actor-art"u8), 19, HdFrameQueries.Sha256("synthetic-actor-name"u8), 0, 0, 0, frame.Width, frame.Height, frame.Rgba.ToArray());
        Dictionary<ActorDiagnosticTextureKey, DecodedActorTexture> Body(byte change, params ActorDiagnosticTextureKey[] keys) => keys.ToDictionary(key => key, key =>
        { var rgba = frame.Rgba.ToArray(); rgba[0] ^= change; return new DecodedActorTexture(key, frame.Width, frame.Height, rgba) { HdQuery = query }; });
        ImageTexture Held(ActorDiagnosticTextureKey key) => cache.TryGet(key, out ImageTexture texture) ? texture : throw new InvalidOperationException("Window move actor textures: missing");
        bool Balanced() => cache.CreatedCount - cache.DisposedCount == cache.Count && disposals.Values.All(count => count == 1);

        cache.UploadActor(Body(0, idle, walk)); var (first, second) = (Held(idle), Held(walk));
        cache.ClearForWindowMove([idle, walk, idle]);
        Require(!cache.TryGet(idle, out ImageTexture _) && cache.Count == 2 && Balanced(), "a kept texture is not drawn before its upload");
        var next = Body(0, idle, walk); cache.UploadActor(next); cache.ReleaseCarriedActors();
        Require(ReferenceEquals(Held(idle), first) && ReferenceEquals(Held(walk), second) && cache.ActorCreatedCount == 2 && cache.ActorReusedCount == 2 && Balanced(), "the same body is not uploaded again");
        Require(cache.TryGetActorHd(idle, out _, out var held) && ReferenceEquals(held, next[idle].Rgba), "the new load's pixels are the ones held");

        cache.ClearForWindowMove([idle, walk]); cache.UploadActor(Body(1, idle));
        Require(!ReferenceEquals(Held(idle), first) && disposals.ContainsKey(first), "other pixels of the same key are uploaded");
        cache.UploadActor(Body(0, dyed)); cache.ReleaseCarriedActors();
        Require(disposals.ContainsKey(second) && !cache.TryGet(walk, out ImageTexture _) && !cache.TryGetActorHd(walk, out _, out _) && cache.Count == 2 && Balanced(), "a changed body's old textures go");

        var before = Held(idle); cache.ClearForWindowMove([idle]); cache.Clear();
        Require(cache.Count == 0 && disposals.ContainsKey(before) && !cache.TryGetActorHd(idle, out _, out _) && Balanced(), "a clear releases the kept textures too");
        cache.UploadActor(Body(0, idle)); cache.ClearForWindowMove([]);
        Require(cache.Count == 0 && Balanced(), "a texture not named is released");

        // A failing upload rolls back what it took over too, each once, and leaves the rest to the clear.
        var attempts = 0; var rolledBack = new Dictionary<ImageTexture, int>(ReferenceEqualityComparer.Instance);
        using var failing = new TerrainTextureCache(image => ++attempts == 3 ? throw new InvalidOperationException("injected actor upload failure") : ImageTexture.CreateFromImage(image),
            texture => { rolledBack[texture] = rolledBack.GetValueOrDefault(texture) + 1; texture.Dispose(); });
        failing.UploadActor(Body(0, idle, walk)); failing.ClearForWindowMove([idle, walk]);
        var refused = false;
        try { failing.UploadActor(Body(0, idle, dyed)); } catch (InvalidOperationException) { refused = true; }
        Require(refused && failing.Count == 1 && rolledBack.Count == 1 && !failing.TryGet(idle, out ImageTexture _), "a failed upload rolls back the kept texture it took");
        failing.Clear();
        Require(failing.Count == 0 && rolledBack.Count == 2 && rolledBack.Values.All(count => count == 1), "the clear releases the rest once");
    }

    private static void AssertReadyStateRetainsOnlyHudMetrics()
    {
        // This is a deterministic structural ownership assertion, not a GC
        // timing claim. The app may use decoded textures while a load's local
        // task is active, but no scene-lifetime app field may retain that
        // result or its decoded texture dictionary after cache upload.
        var retainsDecodedData = new[] { typeof(TerrainViewerApp), typeof(ViewerToolsApp) }.SelectMany(type => type.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly))
            .Any(field => field.FieldType == typeof(TerrainLoadResult) || ReferencesDecodedTexture(field.FieldType));
        if (retainsDecodedData) throw new InvalidOperationException("Ready app state retains decoded terrain textures instead of HUD metrics.");
    }

    // The same rule on a published app, through every object it owns: neither the load's result, nor a decoded texture of it, nor a texture's
    // pixels outside the HD switch's two tables (s_allowed of the guard).
    private static void AssertReadyAppOwnsNoDecodedData(ViewerToolsApp app, TerrainLoadResult result)
    {
        object[] decoded = [result, .. result.Textures.Values, .. result.StaticTextures.Values, .. result.ActorTextures.Values,
            .. result.Textures.Values.Select(texture => texture.Rgba), .. result.StaticTextures.Values.Select(texture => texture.Rgba), .. result.ActorTextures.Values.Select(texture => texture.Rgba)];
        app.RequirePlantedSeen(result, () => app.HoldersOf(decoded));
        app.RequirePlantedSeen(result.Textures.Values.First().Rgba, () => app.HoldersOf(decoded));
        var held = app.HoldersOf(decoded);
        GD.Print($"ARC-DEV-5897 ready app decoded data held={held.Paths} objects={held.Objects} ms={held.Milliseconds:F0}");
        if (held.Held.Count != 0) throw new InvalidOperationException("Ready app state retains decoded data of the load: " + held.Paths);
    }

    private static bool ReferencesDecodedTexture(Type type)
    {
        if (type == typeof(DecodedTerrainTexture) || type == typeof(DecodedStaticTexture) || type == typeof(DecodedActorTexture) || type == typeof(byte[])) return true;
        if (type.IsArray) return ReferencesDecodedTexture(type.GetElementType()!);
        return type.IsGenericType && type.GetGenericArguments().Any(ReferencesDecodedTexture);
    }

    private static void AssertRgba(IReadOnlyList<byte> rgba, int x, int y, byte r, byte g, byte b, byte a)
    {
        var offset = ((y * SyntheticTerrainFixture.Width) + x) * 4;
        if (rgba[offset] != r || rgba[offset + 1] != g || rgba[offset + 2] != b || rgba[offset + 3] != a) throw new InvalidOperationException("Decoded RGBA mismatch.");
    }

    private static void AssertPixel(Image image, int x, int y, byte r, byte g, byte b, byte a)
    {
        var pixel = image.GetPixel(x, y);
        var actual = ((byte)Math.Round(pixel.R * 255), (byte)Math.Round(pixel.G * 255), (byte)Math.Round(pixel.B * 255), (byte)Math.Round(pixel.A * 255));
        if (actual != (r, g, b, a)) throw new InvalidOperationException($"pixel ({x},{y}) expected ({r},{g},{b},{a}) actual {actual}");
    }
}
