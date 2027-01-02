using Arcanum.Data.Area;
using Arcanum.Data.Written;
using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Presentation.Steamwoven;
using Arcanum.Session;
using Arcanum.Simulation.Items;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // ARC-UI-2452: opt-in part of the native bar smoke (ARC_AREA_BAR_STEAMWOVEN=1, with ARC_HD_PACK: the HD option runs the HD path, ARC-UI-3143). The play screen is laid out by the
    // Steamwoven layout model (the column, ARC-UI-2926: the full-width layout and its variants are gone) at each size of ARC_STEAMWOVEN_SIZES (default: the TRD's verification sizes, SWI-VER-6) for each variant of
    // ARC_STEAMWOVEN_VARIANTS (default "column": the fitted column of ARC-UI-2890; "kit" is the kit runtime on a synthetic kit; "legacy" the Original look), with and without an open menu. The window takes the size's width, not its height (a Mac screen may be smaller than 3840 x 2160; ARC-UI-2696, FitWindowToRenderTargetAsync): the root
    // viewport is given the size as its logical render target (content scale mode Viewport), so the captures have exactly the requested size.
    // ARC_AREA_BAR_CAPTURE=PREFIX saves PREFIX-hud-steamwoven-VARIANT-WxH[-menu].png (local, never in git).
    // ARC-DEV-2672: the variant "legacy" is the Original look (the HD option off: Legacy textures, no plan) at the same sizes and windows, for side-by-side comparison with the Steamwoven
    // layout; its pass makes no layout checks (only that the HD option is off) and restores the settings after it. The names are PREFIX-hud-steamwoven-legacy-WxH[-menu|-WINDOW].png.
    private static IReadOnlyList<Vector2I> SteamwovenSizes()
    {
        var text = System.Environment.GetEnvironmentVariable("ARC_STEAMWOVEN_SIZES");
        if (string.IsNullOrWhiteSpace(text)) text = "3840x2160,2560x1440,1920x1080,2560x1600,1920x1200,1280x800,1366x768,3440x1440,1024x768";
        return text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(part => part.Split('x')).Where(parts => parts.Length == 2 && int.TryParse(parts[0], out _) && int.TryParse(parts[1], out _))
            .Select(parts => new Vector2I(int.Parse(parts[0]), int.Parse(parts[1]))).ToList();
    }

    private static IReadOnlyList<(string Name, SteamwovenLayoutOptions Options)> SteamwovenVariants()
    {
        var text = System.Environment.GetEnvironmentVariable("ARC_STEAMWOVEN_VARIANTS");
        if (string.IsNullOrWhiteSpace(text)) text = "column";
        var list = new List<(string, SteamwovenLayoutOptions)>();
        foreach (var name in text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            // ARC-UI-2890: "column" is the fitted column mode; "legacy" is the Original look (its pass takes no layout checks). ARC-UI-3143: the unfitted variant "column-wood" went with the generated wood.
            var options = name switch { "column" or "kit" or "legacy" or "hotkeydrag" or "panels" or "sheetcycle" or "roundshadow" or "hexed" or "skillsigns" or "logbook" or "reading" or "schematic" or "roundcentres" or "toprounds" or "experience" or "glow" or "worldmap" or "inventorykit" or "strips" or "stones" or "screen" or "sources" or "gauges" => SteamwovenLayoutOptions.ColumnFitted, _ => null };
            if (options is null) throw new InvalidOperationException($"ARC-UI-2452 steamwoven smoke: ARC_STEAMWOVEN_VARIANTS entry '{name}' is not column, kit, legacy, hotkeydrag, panels, sheetcycle, roundshadow, hexed, skillsigns, logbook, reading, schematic, roundcentres, toprounds, experience, worldmap, inventorykit, strips, glow, screen, stones, sources or gauges");
            list.Add((name, options));
        }
        return list;
    }

    /// <summary>
    /// ARC-UI-2696: gives the window the render target's width, so the viewport's stretch is 1 across (the content scale mode Viewport draws the logical target at the window's size: a window narrower than the target, the
    /// default 1280 wide for a 2560 target, has the stretch 0.5, and a pack frame resampled for the real window's scale is clamped to 1 unit per Legacy pixel and drawn up again, softer than it shows at the target).
    /// The height is the operating system's to limit (a Mac's screen is lower than 2160 or 1440), the stretch along it does not matter to the resample (it reads the stretch across).
    /// </summary>
    private async Task FitWindowToRenderTargetAsync(AreaGameBarPanel panel, Window window, Vector2I size, Func<int, Task> frames, Action<bool, string> require)
    {
        // ARC_STEAMWOVEN_FIT_WINDOW=0 keeps the window as it is (the old captures, for a comparison of the two woods).
        if (System.Environment.GetEnvironmentVariable("ARC_STEAMWOVEN_FIT_WINDOW") == "0") return;
        window.Size = size;
        for (long until = 0; window.Size.X != size.X && SmokeWaiting(ref until);) await frames(1);
        require(window.Size.X == size.X, $"the window took the render target's width {size.X}, got {window.Size}");
        await frames(3);
        // A new stretch moves no viewport size, so nothing else tells the bars to paint at it.
        panel.Relayout();
    }

    private async Task VerifySteamwovenLayoutAsync(AreaGameBarPanel panel, Func<int, Task> frames)
    {
        static void Require(bool ok, string why)
        {
            if (ok) return;
            GD.Print("ARC-UI-2452 steamwoven smoke FAIL " + why);
            throw new InvalidOperationException("ARC-UI-2452 steamwoven smoke: " + why);
        }
        Require(InterfaceHd.Enabled, "the HD option is on");
        var window = GetWindow();
        var (savedMode, savedAspect, savedSize, savedFactor) = (window.ContentScaleMode, window.ContentScaleAspect, window.ContentScaleSize, window.ContentScaleFactor);
        var savedWindowSize = window.Size;
        var checkedSizes = 0;
        SteamwovenHud.Suspended = false;
        panel.Relayout();
        try
        {
            window.ContentScaleMode = Window.ContentScaleModeEnum.Viewport;
            window.ContentScaleAspect = Window.ContentScaleAspectEnum.Ignore;
            window.ContentScaleFactor = 1;
            foreach (var (variant, options) in SteamwovenVariants())
            {
                SteamwovenHud.Options = options;
                panel.Relayout();
                if (variant == "kit")
                {
                    // ARC-UI-2461: the kit runtime on a synthetic kit, at the same sizes.
                    // ARC-UI-4406: the diagnostic text of the automated run is hidden for the whole kit smoke, so no look capture shows it over the world or inside a window's lens; restored for the other stages.
                    var hudWasShown = _hud?.Visible ?? false;
                    if (_hud is not null) _hud.Visible = false;
                    try { if (ChosenBarWindows() is null) await CaptureSteamwovenKitAsync(panel, window, frames, Require); else await CaptureKitWindowsAsync(panel, window, frames, Require); }
                    finally { if (_hud is not null) _hud.Visible = hudWasShown; }
                    SteamwovenHud.Options = options;
                    continue;
                }
                if (variant == "sheetcycle")
                {
                    // ARC-UI-3364: only the pictures of the NPC sheet's follower arrows, over the kit the run was given.
                    await CaptureSheetCycleLooksAsync(panel, window, frames, Require);
                    SteamwovenHud.Options = options;
                    continue;
                }
                if (variant == "roundshadow")
                {
                    // ARC-UI-3348: only the pictures of the round parts' shadow, over the kit the run was given.
                    await CaptureRoundShadowLooksAsync(panel, window, frames, Require);
                    SteamwovenHud.Options = options;
                    continue;
                }
                if (variant == "reading")
                {
                    // ARC-UI-3034: only the pictures of the reading window's papers and a script-given picture, over the kit the run was given.
                    await CaptureReadingLooksAsync(panel, window, frames, Require);
                    SteamwovenHud.Options = options;
                    continue;
                }
                if (variant == "logbook")
                {
                    // ARC-UI-2930: only the pictures of the logbook's tabs, over the kit the run was given.
                    await CaptureLogbookLooksAsync(panel, window, frames, Require);
                    SteamwovenHud.Options = options;
                    continue;
                }
                if (variant == "skillsigns")
                {
                    // ARC-UI-5666: only the pictures of the skills page's plus and minus, over the kit the run was given.
                    await CaptureSkillSignsAsync(panel, window, frames, Require);
                    SteamwovenHud.Options = options;
                    continue;
                }
                if (variant == "roundcentres")
                {
                    // ARC-UI-4287: only the drawn centres of the round parts, over the kit the run was given.
                    await CheckRoundCentresAsync(panel, window, frames, Require);
                    SteamwovenHud.Options = options;
                    continue;
                }
                if (variant == "toprounds")
                {
                    // ARC-UI-5869: only the pictures of the top strip's two round buttons in their rings, over the kit the run was given.
                    await CaptureTopRoundsAsync(panel, window, frames, Require);
                    SteamwovenHud.Options = options;
                    continue;
                }
                if (variant == "stones")
                {
                    // Only the pictures of the stone buttons, over the kit the run was given.
                    await CaptureStoneButtonsAsync(panel, window, frames, Require);
                    SteamwovenHud.Options = options;
                    continue;
                }
                if (variant == "strips")
                {
                    // Only the pictures of the strips' details, over the kit the run was given.
                    await CaptureStripPlacesAsync(panel, window, frames, Require);
                    await CheckKitClockSkyAsync("strips", panel, seams: true, frames, Require);
                    SteamwovenHud.Options = options;
                    continue;
                }
                if (variant == "schematic")
                {
                    // ARC-UI-3352: only the pictures of the schematic window's list tabs, assemble dome and wells, over the kit the run was given.
                    await CaptureSchematicControlsAsync(panel, window, frames, Require);
                    SteamwovenHud.Options = options;
                    continue;
                }
                if (variant == "inventorykit")
                {
                    // Only the pictures of the round view's windows, the scroll arrows, the quantity box's signs and the follower portraits, over the kit the run was given. (ARC-UI-5922)
                    await CaptureInventoryKitLooksAsync(panel, window, frames, Require);
                    SteamwovenHud.Options = options;
                    continue;
                }
                if (variant == "panels")
                {
                    // ARC-UI-3335: only the pop-up panels, over the kit the run was given.
                    await CheckKitPanelLooksAsync(panel, window, frames, Require);
                    SteamwovenHud.Options = options;
                    continue;
                }
                if (variant == "experience")
                {
                    // ARC-UI-5805: only the experience strip's lit sections, over the kit the run was given, without one and in the Original look.
                    await CheckExperienceLooksAsync(panel, window, frames, Require);
                    SteamwovenHud.Options = options;
                    continue;
                }
                if (variant == "screen")
                {
                    await CaptureHdScreensAsync(panel, frames, Require);
                    SteamwovenHud.Options = options;
                    continue;
                }
                if (variant == "sources")
                {
                    await CaptureInterfaceSourcesAsync(panel, window, frames, Require);
                    SteamwovenHud.Options = options;
                    continue;
                }
                if (variant == "gauges")
                {
                    await CheckKitGaugeLooksAsync(panel, window, frames, Require);
                    SteamwovenHud.Options = options;
                    continue;
                }
                if (variant == "glow")
                {
                    await CheckStripGlowAsync(panel, window, frames, Require);
                    SteamwovenHud.Options = options;
                    continue;
                }
                if (variant == "worldmap")
                {
                    // ARC-UI-2932: only the map window's three views, over the kit the run was given and in the Original look.
                    await CheckWorldMapFrameLooksAsync(panel, window, frames, Require);
                    SteamwovenHud.Options = options;
                    continue;
                }
                if (variant == "hexed")
                {
                    // ARC-UI-5389: only the pictures of the hexed items' icons, over the kit the run was given.
                    await CaptureHexedLooksAsync(panel, window, frames, Require);
                    SteamwovenHud.Options = options;
                    continue;
                }
                if (variant == "hotkeydrag")
                {
                    // ARC-UI-5392: only the pictures of a dragged hotkey entry, over the kit the run was given.
                    await CaptureHotkeyDragLooksAsync(panel, window, frames, Require);
                    SteamwovenHud.Options = options;
                    continue;
                }
                if (variant == "legacy")
                {
                    await CaptureSteamwovenLegacyAsync(panel, window, frames, Require);
                    SteamwovenHud.Options = options;
                    continue;
                }
                // ARC-DEV-4257: the column checks read the pack's own strips, so this variant runs with no kit whatever ARC_STEAMWOVEN_KIT names (the kit and legacy variants have their own).
                SteamwovenKitStore.UseRoot(null);
                panel.Relayout();
                foreach (var size in SteamwovenSizes())
                {
                    window.ContentScaleSize = size;
                    await FitWindowToRenderTargetAsync(panel, window, size, frames, Require);
                    for (long until = 0; (Vector2I)window.GetVisibleRect().Size != size && SmokeWaiting(ref until);) await frames(1);
                    Require((Vector2I)window.GetVisibleRect().Size == size, $"the viewport is {size}, got {window.GetVisibleRect().Size}");
                    await frames(2);
                    var tag = $"{variant}-{size.X}x{size.Y}";
                    var expected = SteamwovenHud.Plan(size.X, size.Y, options);
                    async Task WaitPaintedAsync() => await WaitFramesResampledAsync(frames);
                    await WaitPaintedAsync();
                    var plan = panel._plan;
                    Require(expected is not null && plan is not null && plan.Layout == expected.Layout && plan.StripLeft == expected.StripLeft, $"[{tag}] the panel is laid out by the plan");
                    var layout = plan!.Layout;
                    if (ChosenBarWindows() is not null)
                    {
                        await VerifySteamwovenWindowsAsync(tag, plan, panel, frames, WaitPaintedAsync, Require);
                        continue;
                    }
                    if (variant == "column") await VerifySteamwovenWorldZoomAsync(tag, size, plan.StripScale, frames, Require);
                    // The strips: one scale, placed by the plan; the insets are the middle band's, so every docked window lies in it.
                    Require(Math.Abs(panel.StripScale - (float)plan.StripScale) < 1e-4f, $"[{tag}] both strips are drawn at the plan's scale {plan.StripScale:F4} (got {panel.StripScale})");
                    Require(panel.StripRectForSelfTest(AreaBarStrip.Top).Position == new Vector2(plan.StripLeft, plan.TopStripY)
                        && panel.StripRectForSelfTest(AreaBarStrip.Bottom).Position == new Vector2(plan.StripLeft, plan.BottomStripY), $"[{tag}] the strips stand where the plan says");
                    Require(AreaGameBarPanel.TopInset == layout.Middle.Y && AreaGameBarPanel.BottomInset == size.Y - layout.Middle.Bottom
                        && AreaGameBarPanel.FreeArea(new Vector2(size.X, size.Y)).Size.Y == layout.Middle.Height, $"[{tag}] the free area is the middle band {layout.Middle}");
                    // The top band's art ends on the board's edge and the bottom band's starts on it: each strip lies inside its own band (the bottom one may hang over the frame's bottom edge by under 3 px · f).
                    Require(plan.TopStripY >= layout.Top.Y && plan.TopStripY + (int)Math.Round(41 * plan.StripScale) == layout.Top.Bottom, $"[{tag}] the top strip stands on its band's lower edge");
                    Require(plan.BottomStripY == layout.Bottom.Y, $"[{tag}] the bottom strip hangs from its band's upper edge");
                    await CheckSteamwovenColumnPlayAsync(tag, plan, size, panel, WaitPaintedAsync, frames, Require);
                    await VerifySteamwovenWindowsAsync(tag, plan, panel, frames, WaitPaintedAsync, Require);
                    checkedSizes++;
                    GD.Print($"ARC-UI-2890 steamwoven {tag} scale={plan.StripScale:F4} step={layout.Step} column={plan.Column.Column} window={plan.WindowZone} worldLeft={plan.Column.WorldLeft} worldRight={plan.Column.WorldRight} bars={layout.Bars}");
                }
                SteamwovenKitStore.ClearOverride();
            }
        }
        finally
        {
            // The layout the viewer runs with is back for what runs after this smoke in the process.
            SteamwovenKitStore.ClearOverride();
            SteamwovenHud.Options = SteamwovenLayoutOptions.Default;
            window.ContentScaleMode = savedMode; window.ContentScaleAspect = savedAspect; window.ContentScaleSize = savedSize; window.ContentScaleFactor = savedFactor;
            window.Size = savedWindowSize;
            await frames(3);
            SteamwovenHud.Suspended = true;
            panel.Relayout();
            await frames(3);
        }
        SteamwovenHud.Suspended = true; panel.Relayout();
        await frames(3);
        if (ChosenBarWindows() is null) GD.Print($"ARC-UI-2452 native steamwoven layout PASS sizes={checkedSizes}");
    }

    // ARC-DEV-2672, ARC-UI-2936: the Original look (the HD option off: Legacy textures, no plan) as the centred 4:3 composition: for each size of ARC_STEAMWOVEN_LEGACY_SIZES (default: the sizes of issue #2936 AC5 and the whole
    // scales 1600x1200 and 3200x1800 for the pixel check) the window is a virtual screen of 800 n x 600 n pixels (n = ceil(s)), the strips stand at the whole factor n, the world is drawn at the composition's scale (the default zoom shows
    // the original's 800 x 400 view), and the out-of-sight window is the fixed 800 x 400. The captures are the virtual screen reduced to s and placed on black at the size (what the window shows, composed in software), saved as
    // steamwoven-legacy-WxH[-menu|-WINDOW]; ARC_STEAMWOVEN_LEGACY_BEFORE=1 also saves the old layout (a whole factor, windows fitted to the window) as steamwoven-legacy-before-WxH for the owner's comparison.
    private static IReadOnlyList<Vector2I> LegacySizes()
    {
        var text = System.Environment.GetEnvironmentVariable("ARC_STEAMWOVEN_LEGACY_SIZES");
        if (string.IsNullOrWhiteSpace(text)) text = "3840x2160,2560x1440,1920x1080,2560x1600,1280x800,3440x1440,1024x768,1280x1024,1600x1200,3200x1800";
        return text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(part => part.Split('x')).Where(parts => parts.Length == 2 && int.TryParse(parts[0], out _) && int.TryParse(parts[1], out _))
            .Select(parts => new Vector2I(int.Parse(parts[0]), int.Parse(parts[1]))).ToList();
    }

    private async Task CaptureSteamwovenLegacyAsync(AreaGameBarPanel panel, Window window, Func<int, Task> frames, Action<bool, string> require)
    {
        var (savedHd, savedSuspended) = (_gameSettings.HdInterface, SteamwovenHud.Suspended);
        var (savedMode, savedAspect, savedContentSize, savedContentFactor) = (window.ContentScaleMode, window.ContentScaleAspect, window.ContentScaleSize, window.ContentScaleFactor);
        try
        {
            _gameSettings = _gameSettings with { HdInterface = false };
            SteamwovenHud.Suspended = false;
            SyncInterfaceHd();
            panel.Relayout();
            await frames(3);
            async Task WaitSettledAsync() => await WaitFramesResampledAsync(frames);
            async Task EnterCompositionAsync(Vector2I size, bool composition)
            {
                _composition._forced = composition; _composition._target = composition ? size : null;
                var (width, height) = composition ? OriginalComposition.VirtualSize(size.X, size.Y) : (size.X, size.Y);
                if (!composition) { window.ContentScaleMode = Window.ContentScaleModeEnum.Viewport; window.ContentScaleAspect = Window.ContentScaleAspectEnum.Ignore; window.ContentScaleFactor = 1; window.ContentScaleSize = size; }
                else SyncComposition();
                for (long until = 0; (Vector2I)window.GetVisibleRect().Size != new Vector2I(width, height) && SmokeWaiting(ref until);) { SyncComposition(); await frames(1); }
                require((Vector2I)window.GetVisibleRect().Size == new Vector2I(width, height), $"[legacy {size.X}x{size.Y}] the viewport is {width}x{height}, got {window.GetVisibleRect().Size}");
                panel.Relayout();
                await WaitSettledAsync();
            }
            if (System.Environment.GetEnvironmentVariable("ARC_STEAMWOVEN_LEGACY_BEFORE") == "1")
                foreach (var size in LegacySizes())
                {
                    await EnterCompositionAsync(size, false);
                    await CaptureHudAsync($"steamwoven-legacy-before-{size.X}x{size.Y}", frames);
                    OpenInventory(); await frames(3); await WaitSettledAsync();
                    await CaptureHudAsync($"steamwoven-legacy-before-{size.X}x{size.Y}-menu", frames);
                    EndInventory(); await frames(3);
                    await VerifySteamwovenWindowsAsync($"legacy-before-{size.X}x{size.Y}", null, panel, frames, WaitSettledAsync, require);
                }
            foreach (var size in LegacySizes())
            {
                await EnterCompositionAsync(size, true);
                var tag = $"legacy-{size.X}x{size.Y}";
                if (ChosenBarWindows() is not null)
                {
                    await VerifySteamwovenWindowsAsync(tag, null, panel, frames, WaitSettledAsync, require);
                    if (BarWindowWanted("loot")) await CaptureLegacyLootPileAsync(tag, frames);
                    if (BarWindowWanted("items")) await CaptureItemWindowsAsync(tag, frames, require);
                    continue;
                }
                var whole = OriginalComposition.WholeFactor(size.X, size.Y);
                var (virtualWidth, virtualHeight) = OriginalComposition.VirtualSize(size.X, size.Y);
                // AC1: the HD option is off (Legacy textures, no plan, no bars); one scale: the virtual screen is 800 n x 600 n and the strips stand at the whole factor n with the original's insets.
                require(!InterfaceHd.Enabled && !AreaGameBarPanel.SteamwovenOn && panel._plan is null && !panel.BarsShownForSelfTest(),
                    $"[{tag}] the HD option is off: no Steamwoven layout, no plan");
                require(OriginalCompositionFactor == whole && panel.Factor == whole, $"[{tag}] the composition's whole factor is {whole}, got {OriginalCompositionFactor} (strips {panel.Factor})");
                require(Math.Abs(panel.StripScale - whole) < 1e-4f && AreaGameBarPanel.TopInset == AreaGameBarLayout.TopHeight * whole && AreaGameBarPanel.BottomInset == AreaGameBarLayout.BottomHeight * whole,
                    $"[{tag}] the strips are at the whole factor {whole}, got {panel.StripScale}, insets {AreaGameBarPanel.TopInset}/{AreaGameBarPanel.BottomInset}");
                require(AreaGameBarPanel.TopInset + AreaGameBarPanel.BottomInset + 400 * whole == virtualHeight, $"[{tag}] the strips and the 400-unit play view fill the virtual screen's height {virtualHeight}");
                foreach (var strip in new[] { AreaBarStrip.Top, AreaBarStrip.Bottom })
                    require(panel.GetNode<TextureRect>($"{strip}Strip/Art").Texture is { } art && art is not HdInterfaceTexture { IsHd: true }, $"[{tag}] the {strip} strip is drawn with Legacy art");
                // AC3: the world is drawn at the composition's scale (the default zoom 2 shows the original's 800 x 400 view) and the out-of-sight window is the fixed 800 x 400.
                if (_camera is not null)
                {
                    var expectedZoom = _camera.State.Zoom * whole / WorldZoomPolicy.DefaultZoom;
                    require(Math.Abs(_camera.Camera.Zoom.X - expectedZoom) < 1e-4, $"[{tag}] the camera's zoom {_camera.Camera.Zoom.X} follows the player's setting {_camera.State.Zoom} at the factor {whole}");
                    require(Math.Abs(_camera.PlayHeight - OriginalComposition.ViewHeight * whole) < 1e-6, $"[{tag}] the camera's map-edge clamp uses the play view's height {OriginalComposition.ViewHeight * whole}, got {_camera.PlayHeight}");
                    if (_camera.State.Zoom == 2) require(Math.Abs(virtualWidth / _camera.Camera.Zoom.X - OriginalComposition.ViewWidth) < 1e-3, $"[{tag}] the view is {OriginalComposition.ViewWidth} world pixels wide at the default zoom");
                }
                // A text bubble's place lies between the strips, on the whole screen while they are hidden; the regions are counted from the screen's middle in both. (ARC-UI-6572)
                void BubbleSpaceIs(string when, float top, float height) => require(FloaterLayer().BubbleSpace!() == new AreaBubbleSpace(new(0, top, virtualWidth, height), new(virtualWidth / 2f, virtualHeight / 2f), Rounded: true),
                    $"[{tag}] a bubble's place {when}: {FloaterLayer().BubbleSpace!()}");
                BubbleSpaceIs("with the bars", AreaGameBarLayout.TopHeight * whole, 400 * whole);
                await HdScreenBarsAsync(frames);
                BubbleSpaceIs("without the bars", 0, virtualHeight);
                await HdScreenBarsAsync(frames);
                if (AreaGameWindow() is { } outOfSight)
                    require(outOfSight.Width == OriginalComposition.ViewWidth && outOfSight.Height == OriginalComposition.ViewHeight, $"[{tag}] the out-of-sight window is the fixed 800 x 400, got {outOfSight.Width}x{outOfSight.Height}");
                // AC2: the strips are sampled with nearest pixels (the virtual screen is reduced to s by the window afterwards); their art nodes inherit it.
                foreach (var strip in new[] { AreaBarStrip.Top, AreaBarStrip.Bottom })
                    require(panel.GetNode<Control>($"{strip}Strip").TextureFilter is CanvasItem.TextureFilterEnum.Nearest, $"[{tag}] the {strip} strip is sampled with nearest pixels");
                // AC2: at a whole scale the picture is exactly the nearest-pixel one (every whole x whole block of the virtual screen's strips is uniform apart from the art's smooth parts).
                if (Math.Abs(OriginalComposition.Scale(size.X, size.Y) - whole) < 1e-9) await CheckNearestBlocksAsync(tag, whole, frames, require);
                await CaptureHudAsync("steamwoven-" + tag, frames);
                await CheckPopupScaleAsync(tag, null, frames, require);
                await CaptureBottomButtonStatesAsync(tag, panel, frames, require);
                OpenInventory(); await frames(3); await WaitSettledAsync();
                await CaptureHudAsync("steamwoven-" + tag + "-menu", frames);
                EndInventory(); await frames(3);
                await VerifySteamwovenWindowsAsync(tag, null, panel, frames, WaitSettledAsync, require);
                await CaptureLegacyLootPileAsync(tag, frames);
                await CaptureLegacyHeroDollAsync(tag, frames);
                GD.Print($"ARC-UI-2936 steamwoven legacy {tag} s={OriginalComposition.Scale(size.X, size.Y):F4} factor={whole} virtual={virtualWidth}x{virtualHeight}");
            }
        }
        finally
        {
            _composition._forced = null; _composition._target = null;
            SyncComposition();
            window.ContentScaleMode = savedMode; window.ContentScaleAspect = savedAspect; window.ContentScaleFactor = savedContentFactor; window.ContentScaleSize = savedContentSize;
            _gameSettings = _gameSettings with { HdInterface = savedHd };
            SyncInterfaceHd();
            SteamwovenHud.Suspended = savedSuspended;
            panel.Relayout();
            await frames(3);
            await WaitFramesResampledAsync(frames);
        }
        require(InterfaceHd.Enabled == savedHd, "[legacy] the HD option is back as it was after the Original-look pass");
    }

    /// <summary>AC2 (ARC-UI-2936): at a whole composition scale the virtual screen is shown as it is, so the Legacy strips are drawn with nearest pixels: each whole x whole block of the two strips is one colour. The art's smooth
    /// overlays (text, gauges, portraits) blend at a block's edge only, so the share of uniform blocks is high; a bilinear or fractional draw would leave almost none.</summary>
    private async Task CheckNearestBlocksAsync(string tag, int whole, Func<int, Task> frames, Action<bool, string> require)
    {
        await frames(2);
        using var image = GetViewport().GetTexture().GetImage();
        require(image.GetWidth() == OriginalComposition.ScreenWidth * whole && image.GetHeight() == OriginalComposition.ScreenHeight * whole, $"[{tag}] the readback is the virtual screen");
        var (uniform, total) = (0, 0);
        foreach (var (top, bottom) in new[] { (0, AreaGameBarLayout.TopHeight), (AreaGameBarLayout.ScreenHeight - AreaGameBarLayout.BottomHeight, AreaGameBarLayout.ScreenHeight) })
            for (var unitY = top; unitY < bottom; unitY++)
                for (var unitX = 0; unitX < AreaGameBarLayout.ScreenWidth; unitX += 3)
                {
                    var first = image.GetPixel(unitX * whole, unitY * whole);
                    var same = true;
                    for (var dy = 0; dy < whole && same; dy++) for (var dx = 0; dx < whole && same; dx++) same = image.GetPixel(unitX * whole + dx, unitY * whole + dy).IsEqualApprox(first);
                    total++; if (same) uniform++;
                }
        var share = total == 0 ? 0 : uniform / (double)total;
        GD.Print($"ARC-UI-2936 legacy {tag} nearest blocks uniform={uniform}/{total} share={share:F3}");
        require(share >= 0.85, $"[{tag}] the Legacy strips are drawn with nearest pixels at the whole scale {whole} ({share:P1} of the blocks are uniform)");
    }

    // ARC-UI-3058 (kit pilot): ARC_STEAMWOVEN_BUTTON_STATES=1 with ARC_AREA_BAR_CAPTURE=PREFIX saves the whole viewport once per bottom-strip round button (Combat, Skills, Spells, Schematics)
    // and state: PREFIX-hud-steamwoven-TAG-btn-BUTTON-idle|hover|down.png (local, never in git). The button is hovered (Hover, frame 2), held (Down, frame 1) and released outside, which cancels
    // a push button's press (no window opens; a toggle turns on at the press and is clicked off afterwards). The hover and the held press outlive frames, so they are the button's own signals (ARC-DEV-3746, see BarSmokePointer); the signals also need no window
    // coordinates, which miss a button in a window of a size wider than the screen (scaled down by the content scale). Off by default; the other captures are unchanged.
    private async Task CaptureBottomButtonStatesAsync(string tag, AreaGameBarPanel panel, Func<int, Task> frames, Action<bool, string> require)
    {
        if (System.Environment.GetEnvironmentVariable("ARC_STEAMWOVEN_BUTTON_STATES") != "1" || System.Environment.GetEnvironmentVariable("ARC_AREA_BAR_CAPTURE") is not { Length: > 0 }) return;
        // A click on a toggle with no frame between press and release.
        async Task ClickAsync(BarSmokePointer pointer)
        {
            pointer.Hover(); pointer.Press(); pointer.ReleaseInside(); pointer.Leave();
            await frames(4);
        }
        foreach (var button in new[] { AreaBarButton.Combat, AreaBarButton.Skills, AreaBarButton.Spells, AreaBarButton.Schematics })
        {
            // The frames of rest and hover are printed, not required; the held frame is required (it assumes the play screen is up, so that a toggle press is accepted). A toggle holds nothing: its
            // press turns it on, and that is its Down look.
            var push = AreaGameBarLayout.Spec(button).Kind == AreaBarButtonKind.Push;
            using var pointer = new BarSmokePointer(this, panel, button);
            pointer.Park(); await frames(6);
            var idle = panel.FrameForSelfTest(button);
            await CaptureHudAsync($"steamwoven-{tag}-btn-{button}-idle", frames);
            pointer.Hover(); await frames(3);
            var hover = panel.FrameForSelfTest(button);
            await CaptureHudAsync($"steamwoven-{tag}-btn-{button}-hover", frames);
            pointer.Press();
            pointer.ProbeOutsideEvents();
            await frames(3);
            var down = panel.FrameForSelfTest(button);
            bool Down() => (push ? _gameBar.Held == button : _gameBar.IsOn(button)) && panel.FrameForSelfTest(button) == 1;
            require(Down(), $"[{tag}] {button} held shows frame 1: {pointer.State()}");
            await CaptureHudAsync($"steamwoven-{tag}-btn-{button}-down", frames);
            require(Down(), $"[{tag}] {button} still shows its held frame 1 after the capture: {pointer.State()}");
            pointer.Leave();
            pointer.ReleaseOutside();
            require(_gameBar.Held is null, $"[{tag}] release outside clears the held button: {pointer.State()}");
            await frames(3);
            // A toggle is on after its press: click it off at once, so the next button is captured with the bar at rest (the Skills pane open would show in the Spells and Schematics captures).
            if (!push && _gameBar.IsOn(button)) await ClickAsync(pointer);
            GD.Print($"ARC-UI-3058 steamwoven {tag} {button} kind={(push ? "Push" : "Toggle")} frames idle={idle} hover={hover} down={down}");
        }
        // Pressing a toggle turns it on at the press (the cancelled press leaves it on, and the Spells pane open): a click on each toggle that stayed on turns it off again, so the bar is as it was.
        foreach (var toggle in new[] { AreaBarButton.Skills, AreaBarButton.Spells })
        {
            if (!_gameBar.IsOn(toggle)) continue;
            using var pointer = new BarSmokePointer(this, panel, toggle);
            await ClickAsync(pointer);
        }
        require(!_gameBar.IsOn(AreaBarButton.Skills) && !_gameBar.IsOn(AreaBarButton.Spells) && _gameBar.Held is null, $"[{tag}] the toggles are off again after the button states capture");
        GD.Print($"ARC-UI-3058 steamwoven {tag} bottom button states captured held={_gameBar.Held} skills-on={_gameBar.IsOn(AreaBarButton.Skills)} spells-on={_gameBar.IsOn(AreaBarButton.Spells)} combat={HeroInCombatMode}");
    }

    // ARC-UI-2890 (AC2, AC3, AC4), ARC-UI-3143: the play screen of the column mode. The strips stand in the column (the original's width at the strips' scale) as the pack's art (no generated board or cap), the world is drawn over the whole frame;
    // the edge elements (spell pane, combat list, bubbles) are placed against the frame's edges and the follower group stays in the column (ARC-UI-2925); an open menu
    // takes the column's window zone and the dimmed, desaturated world at the sides (read back: its mean brightness falls).
    private async Task CheckSteamwovenColumnPlayAsync(string tag, SteamwovenHudPlan plan, Vector2I size, AreaGameBarPanel panel, Func<Task> waitPainted, Func<int, Task> frames, Action<bool, string> require)
    {
        var column = plan.Column;
        var layout = plan.Layout;
        var frame = layout.Frame;
        var topStrip = panel.StripRectForSelfTest(AreaBarStrip.Top);
        var bottomStrip = panel.StripRectForSelfTest(AreaBarStrip.Bottom);
        require(topStrip.Position == new Vector2(column.Column.X, plan.TopStripY) && bottomStrip.Position == new Vector2(column.Column.X, plan.BottomStripY), $"[{tag}] the strips stand in the column at x {column.Column.X}");
        require(Math.Abs(topStrip.Size.X - column.Column.Width) <= 1.5f && Math.Abs(bottomStrip.Size.X - column.Column.Width) <= 1.5f, $"[{tag}] the strips are as wide as the column {column.Column.Width} (got {topStrip.Size.X} and {bottomStrip.Size.X})");
        var (freeTop, free) = AreaGameBarPanel.FreeArea(new Vector2(size.X, size.Y));
        require(free.X == column.Column.Width && AreaGameBarPanel.FreeLeft == column.Column.X && freeTop == plan.TopInset && free.Y == layout.Middle.Height,
            $"[{tag}] the windows' free area is the column's {column.Column.Width} wide at {column.Column.X} between the strips (got {free} at {AreaGameBarPanel.FreeLeft})");
        require(!panel.BackdropShownForSelfTest() && panel.DimmedWorldForSelfTest().Count == 0, $"[{tag}] no menu layer and no dimmed world with no menu");
        // ARC-UI-3143 (SWI-RUN-3): with no kit the two strips are the pack's art (the Legacy art where the pack has none), whole: no kit part is drawn.
        require(panel.KitForSelfTest() is { Top: null, Bottom: null, Background.Count: 0 }
            && new[] { AreaBarStrip.Top, AreaBarStrip.Bottom }.All(strip => panel.GetNode<TextureRect>($"{strip}Strip/Art") is { Visible: true, Texture: HdInterfaceTexture { IsHd: true } }),
            $"[{tag}] with no kit both strips are the pack's art, whole");
        long barArea = panel.BarsForSelfTest().Where(bar => bar.Visible).Sum(bar => (long)bar.Size.X * (long)bar.Size.Y);
        require(barArea + (long)frame.Width * frame.Height == (long)size.X * size.Y, $"[{tag}] the bars ({barArea}) and the frame {frame} fill the window");
        await CheckSteamwovenColumnPartsAsync(tag, plan, size, frames, require);
        await CaptureSteamwovenPartsAsync(tag, frames);
        await CaptureHudAsync("steamwoven-" + tag, frames);
        await CaptureBottomButtonStatesAsync(tag, panel, frames, require);
        // Read back the world's brightness at the sides for the dimming comparison below.
        double worldBefore;
        using (var image = GetViewport().GetTexture().GetImage())
        {
            require(image is not null && image.GetSize() == new Vector2I(layout.WindowWidth, layout.WindowHeight), $"[{tag}] the viewport read back at the window's size");
            worldBefore = MeanLuma(image!, column.WorldLeft, column.WorldRight);
        }
        // An open menu: the window in the column's zone and the dimmed world at both sides.
        OpenInventory();
        await frames(3);
        require(InventoryOpen, $"[{tag}] the inventory opened");
        await waitPainted();
        CheckBackdrop(tag, "inventory", SteamwovenBackdropFamily.Inventory, plan, panel, require);
        var dimmed = panel.DimmedWorldForSelfTest();
        var worlds = SteamwovenColumnEdges.DimmedWorld(plan);
        require(dimmed.Count == worlds.Count && dimmed.Zip(worlds).All(pair => pair.First == new Rect2(pair.Second.X, pair.Second.Y, pair.Second.Width, pair.Second.Height)), $"[{tag}] the world left and right of the column is dimmed ({dimmed.Count} rectangles, expected {worlds.Count})");
        await frames(2);
        await CaptureHudAsync("steamwoven-" + tag + "-menu", frames);
        using (var image = GetViewport().GetTexture().GetImage())
        {
            var worldAfter = MeanLuma(image, column.WorldLeft, column.WorldRight);
            GD.Print($"ARC-UI-2890 steamwoven [{tag}] mean brightness of the world at the sides: {worldBefore:F3} -> {worldAfter:F3}");
            // The darken value is the share of the brightness taken away (0.45 by default): the dimmed world is clearly darker; a black world cannot show it.
            if (worldBefore > 0.05) require(worldAfter < worldBefore * 0.8, $"[{tag}] the world at the sides is darker while the menu is open ({worldBefore:F3} -> {worldAfter:F3})");
        }
        EndInventory();
        await frames(3);
        require(!panel.BackdropShownForSelfTest() && panel.DimmedWorldForSelfTest().Count == 0, $"[{tag}] the menu layer and the dimming go with the menu");
    }

    // The mean brightness (0..1) of the pixels of the given rectangles, every eighth pixel each way.
    private static double MeanLuma(Image image, params PixelRect[] rects)
    {
        double sum = 0; long count = 0;
        foreach (var rect in rects)
            for (var y = rect.Y; y < rect.Bottom && y < image.GetHeight(); y += 8)
            for (var x = rect.X; x < rect.Right && x < image.GetWidth(); x += 8)
            {
                var c = image.GetPixel(x, y);
                sum += 0.299 * c.R + 0.587 * c.G + 0.114 * c.B; count++;
            }
        return count == 0 ? 0 : sum / count;
    }

    // ARC-UI-2890 (AC4): the edge elements stand against the frame's edges over the world, not against the column; what is placed by the strips' screen keeps its place.
    private async Task CheckSteamwovenColumnPartsAsync(string tag, SteamwovenHudPlan plan, Vector2I size, Func<int, Task> frames, Action<bool, string> require)
    {
        var column = plan.Column;
        var frame = plan.Layout.Frame;
        var winSize = new Vector2(size.X, size.Y);
        var scale = (float)plan.StripScale;
        var (_, free) = AreaGameBarPanel.FreeArea(winSize);
        require(AreaGameBarPanel.FreeRect(winSize) == new Rect2(frame.X, plan.TopInset, frame.Width, free.Y) && FloaterLayer().BubbleSpace?.Invoke().View == AreaGameBarPanel.FreeRect(GetViewport().GetVisibleRect().Size),
            $"[{tag}] the bubbles' view is the frame's width between the strips {AreaGameBarPanel.FreeRect(winSize)}, not the column's");
        require(AreaGameBarPanel.EdgeRect(winSize) == new Rect2(frame.X, frame.Y, frame.Width, frame.Height) && AreaGameBarPanel.EdgeTop == frame.Y && AreaGameBarPanel.EdgeBottom(winSize) == frame.Bottom,
            $"[{tag}] the edge elements' rectangle is the whole frame {frame} (got {AreaGameBarPanel.EdgeRect(winSize)})");
        require(AreaGameBarPanel.TopScreen is { } screen && screen.Origin == new Vector2(plan.StripLeft, plan.TopStripY) && Math.Abs(screen.Scale - scale) < 1e-4f
            && Math.Abs(screen.BottomEdge - (plan.BottomStripY + AreaGameBarLayout.BottomHeight * scale)) < 1e-3f,
            $"[{tag}] the strips' screen is the column's: the follower group hangs from it (got {AreaGameBarPanel.TopScreen})");
        var floaters = new AreaFloaterLayer(); var portraits = new AreaFollowerPortraits(); var sleep = new AreaSleepView(); var fate = new AreaFateView();
        var spellPane = new AreaSpellPane(); var combatHud = new AreaCombatHud();
        try
        {
            foreach (var node in new Node[] { floaters, portraits, sleep, fate, spellPane, combatHud }) AddChild(node);
            await frames(2);
            spellPane.Show(Array.Empty<AreaSpellChoice>());
            combatHud.Show(new AreaCombatHudView(ActionPointRules.Lamps(5, 0), true, 1, new[] { ("Smoke", true), ("Foe", false) }, 0), _gameBarPanel);
            await frames(2);
            var paneRect = spellPane.PanelRectForSelfTest(); var listRect = combatHud.PlacementForSelfTest().List;
            require(Math.Abs(paneRect.Position.X - (frame.X + 12)) <= 1e-2f && Math.Abs(paneRect.End.Y - (frame.Bottom - 12)) <= 1.01f,
                $"[{tag}] the spell pane stands at the frame's left edge {frame.X} + 12 and 12 above its bottom {frame.Bottom} (got {paneRect})");
            require(Math.Abs(listRect.End.X - (frame.Right - 8)) <= 1e-2f && Math.Abs(listRect.Position.Y - (frame.Y + 8)) <= 1e-2f, $"[{tag}] the combat list stands at the frame's right edge {frame.Right} - 8, 8 under its top (got {listRect})");
            require(Math.Abs(floaters.DrawScale - scale) < 1e-4f, $"[{tag}] the floaters are laid out at the strips' scale {scale} (got {floaters.DrawScale})");
            // ARC-UI-2925 (AC3): seven followers show the whole group (portraits, both scroll arrows, the show/hide button); owner decision 2026-11-20: it stays in the column and moves as one: every part stands at its original place (units from the composition's top left, so the button is the bottom strip's top left corner) at the
            // composition's scale and the group's left edge is the window's left edge.
            if (_portraitContent is { } content) portraits.Bind(InterfaceTextures(content.Art));
            portraits.Show(Enumerable.Range(0, 7).Select(i => ($"smoke:{i}", $"F{i}", (AreaLife?)new AreaLife(100, 100, 50, 60, 0), (Texture2D?)null)).ToArray());
            await frames(2);
            var origin = new Vector2(plan.StripLeft, plan.TopStripY);
            require(portraits.OriginForSelfTest() == origin && Math.Abs(portraits.ScaleForSelfTest() - scale) < 1e-4f, $"[{tag}] the follower group hangs from the composition's left edge at {origin} (got {portraits.OriginForSelfTest()} at {portraits.ScaleForSelfTest()})");
            bool Near(Rect2 got, float x, float y, float w, float h) => Math.Abs(got.Position.X - (origin.X + x * scale)) <= 1.01f && Math.Abs(got.Position.Y - (origin.Y + y * scale)) <= 1.01f
                && Math.Abs(got.Size.X - w * scale) <= 1.01f && Math.Abs(got.Size.Y - h * scale) <= 1.01f;
            require(portraits.ButtonScreenRectForSelfTest("toggle") is { } toggleRect && Near(toggleRect, 0, 428, 67, 13), $"[{tag}] the show/hide button is 67 x 13 units at (0, 428) of the composition (got {portraits.ButtonScreenRectForSelfTest("toggle")})");
            require(portraits.ButtonScreenRectForSelfTest("up") is { } upRect && Near(upRect, 0, 415, 33, 13) && portraits.ButtonScreenRectForSelfTest("down") is { } downRect && Near(downRect, 33, 415, 34, 13),
                $"[{tag}] the scroll arrows stand at (0, 415) and (33, 415) of the composition (got {portraits.ButtonScreenRectForSelfTest("up")} and {portraits.ButtonScreenRectForSelfTest("down")})");
            for (var slot = 0; slot < 6; slot++)
                require(portraits.FrameForSelfTest("smoke:" + slot) is { } slotFrame && Near(slotFrame.Rect, 11, 50 + 62 * slot, 40, 49), $"[{tag}] follower slot {slot} stands at (11, {50 + 62 * slot}) of the composition (got {portraits.FrameForSelfTest("smoke:" + slot)?.Rect})");
            // The button stands on the bottom strip's top left corner: its left edge is the column's, its bottom edge the strip's top (unit 441, AreaGameBarLayout.BottomTop), at every window size.
            require(portraits.ButtonScreenRectForSelfTest("toggle") is { } corner && Math.Abs(corner.Position.X - column.Column.X) <= 1.01f && Math.Abs(corner.End.Y - plan.BottomStripY) <= 1.01f,
                $"[{tag}] the show/hide button stands on the bottom strip's top left corner (x {column.Column.X}, bottom {plan.BottomStripY}); got {portraits.ButtonScreenRectForSelfTest("toggle")}");
            await WaitFramesResampledAsync(frames);
            await CaptureHudAsync("steamwoven-" + tag + "-followers", frames);
            require(Math.Abs(portraits.OriginForSelfTest().X - column.Column.X) <= 1e-3f, $"[{tag}] the follower group's left edge is the column's at {column.Column.X} (got {portraits.OriginForSelfTest().X})");
            sleep.Place(); fate.Place();
            // The sleep and fate views hang from the strips' screen at the strips' scale (ARC-UI-6067).
            foreach (var (name, view, x, y) in new[] { ("sleep", (Control)sleep, AreaSleepLayout.ScreenX, AreaSleepLayout.ScreenY), ("fate", fate, AreaFateLayout.ScreenX, AreaFateLayout.ScreenY) })
            {
                var expected = (new Vector2(plan.StripLeft, plan.TopStripY) + new Vector2(x, y) * scale).Round();
                require(Math.Abs(view.Scale.X - scale) < 1e-4f && (view.Position - expected).Length() <= 1e-2f, $"[{tag}] the {name} view stands at the strips' scale {scale} on the column's screen at {expected} (got {view.Scale.X} at {view.Position})");
            }
            // ARC-UI-3060: with the bar arts bound (synthetic 34 x 3 frames, no game art; last, so nothing above reads the replaced binding) the two bars of a follower frame are fills by value
            // under the HD option with a pack (three rows or two, whole device pixels at the strips' scale), and the art's pixels otherwise.
            {
                var barArt = new Dictionary<int, Texture2D>();
                foreach (var number in AreaThinBarCode.ArtNumbers.Where(n => n != AreaThinBarCode.ExperienceArt))
                {
                    var barImage = Image.CreateEmpty(AreaFollowerFrameLayout.BarWidth, AreaFollowerFrameLayout.BarHeight, false, Image.Format.Rgba8);
                    barImage.Fill(Colors.Magenta);
                    barArt[number] = ImageTexture.CreateFromImage(barImage);
                }
                portraits.Bind(barArt);
                portraits.Show(Enumerable.Range(0, 2).Select(i => ($"smoke:{i}", $"F{i}", (AreaLife?)new AreaLife(100, 100, 50, 60, 0), (Texture2D?)null)).ToArray());
                await frames(3);
                var codeRects = portraits.BarCodeRectsForSelfTest("smoke:0");
                require(codeRects is { } rects && AreaThinBarDraw.Active == (rects.Health > 0 && rects.Fatigue > 0) && rects.Health <= AreaThinBarCode.Height && rects.Fatigue <= 2,
                    $"[{tag}] the follower bars draw by code exactly while the HD option has a pack ({AreaThinBarDraw.Active}): {codeRects}");
            }
        }
        finally { foreach (var node in new Node[] { floaters, portraits, sleep, fate, spellPane, combatHud }) { RemoveChild(node); node.QueueFree(); } }
    }

    // ARC-UI-2575 / ARC-UI-2614: every menu window the smoke can open (inventory, character sheet, logbook, world map, schematics, the save list, and since ARC-UI-2614 the loot window of a container, the
    // barter window of an NPC, a book's reading window and the main menu's pre-made and new-character screens) stands in the window zone of the layout at the layout's unit scale: the drawn body (its top
    // left and its scale) is what SteamwovenWindowZone says, and the window is captured as steamwoven-VARIANT-WxH-WINDOW.png (local). With a null plan (the legacy-before pass) only the
    // captures are made. A window whose data the map lacks (no container, no NPC to trade with, no readable book) is reported as not captured; the main menu screens come from the in-play menu.
    private sealed record SteamwovenWindowProbe(string Name, Action Open, Func<bool> IsOpen, Action Close, Func<(Vector2 Origin, float Scale)?> View, Func<SteamwovenHudPlan, SteamwovenWindowPlace> Expected, SteamwovenBackdropFamily? Family = null, bool Optional = false);

    private static SteamwovenWindowPlace ZoneBody(SteamwovenHudPlan plan) => SteamwovenWindowZone.Body(plan, 800, 400);
    // ARC-UI-2891: the two-strip screens (save and load lists, pre-made, new character, shop) stand on the fitted plate of SteamwovenColumnMenu (AreaGameBarPanel.TwoStripScreen).
    private static SteamwovenWindowPlace ZoneScreen(SteamwovenHudPlan plan) =>
        SteamwovenColumnMenu.Plan(plan.Layout.WindowWidth, plan.Layout.WindowHeight, plan.Options) is { } menu
            ? SteamwovenColumnMenu.Place(menu) : SteamwovenWindowZone.Screen(plan, AreaShopArtLayout.Window.Y);
    // ARC-UI-2714: the reading window stands in the zone like the others: its top left is the zone body's (its 800 x 399 under the body's top).
    private static SteamwovenWindowPlace ZoneReading(SteamwovenHudPlan plan) => SteamwovenWindowZone.Body(plan, AreaReadingArtLayout.Window.Width, AreaReadingArtLayout.Window.Height + 1);

    // ARC-UI-2614: a container of the map for the loot window (See Contents: no open attempt, a locked one shows its items too), null when the map has none.
    private AreaInventoryTarget? SteamwovenLootTarget()
    {
        if (_areaSession is not { } session || _readyArea is not { } area || _inventoryHost?.Map(CurrentAreaMap) is not { } map) return null;
        return area.Snapshot.Objects.Where(row => row.Scope == AreaScope.Core && row.Type == ContainerType && map.TryGetEntity(row.Key, out _))
            .Select(row => _inventoryHost.Target(session, CurrentAreaMap, row.Key)).OfType<AreaInventoryTarget>()
            .Where(target => target.Kind == AreaInventoryTargetKind.Container).OrderBy(target => target.Entity, StringComparer.Ordinal).FirstOrDefault();
    }

    // ARC-UI-2614: the barter model of the first speaker of the map's talk host that can trade, null when none can.
    private AreaBarter? SteamwovenBarter()
    {
        if (_conversationHost is not { } host) return null;
        for (var index = 0; index < host.Speakers.Count; index++)
            if (BarterModel(host, AreaConversationState.EntityId(host.Speakers[index].Row), index, substitute: true, "ARC-UI-2614 steamwoven barter").Barter is { } barter) return barter;
        return null;
    }

    // ARC-UI-2615: the identify or repair window of the first speaker of the map's talk host whose window opens.
    private void SteamwovenOpenService(ItemServiceKind kind)
    {
        if (_conversationHost is not { } host) return;
        for (var index = 0; index < host.Speakers.Count && !ItemServiceOpen; index++)
            OpenItemService(host, kind, AreaConversationState.EntityId(host.Speakers[index].Row), index);
    }

    // ARC-UI-2614: a readable written document without a use script (a book first), null when the map's data has none.
    private WrittenDocument? SteamwovenReading(WrittenSubtype? only = null, int? noteLine = null)
    {
        if (_areaSession is not { } session || _readingData?.Data is not { } data) return null;
        // ARC-UI-2765: a note named by its start line (a local capture) is read from the text file, whatever prototype or script opens it.
        if (noteLine is { } line) return session.QueryWrittenDocument(new((int)WrittenSubtype.Note, line), data.Texts) is { Readable: true } named ? named : null;
        return data.Prototypes.OrderBy(p => p.Key).Where(p => !p.Value.UseScript && !p.Value.ItemSpell)
            .Where(p => ReadingKinds.Contains((WrittenSubtype)p.Value.Subtype) && (only is null || p.Value.Subtype == (int)only))
            .Select(p => (p.Value.Subtype, Document: session.QueryWrittenDocument(p.Value, data.Texts))).Where(p => p.Document is { Readable: true, Body.Count: > 0 })
            .OrderBy(p => p.Subtype != (int)WrittenSubtype.Book).Select(p => p.Document).FirstOrDefault();
    }

    // The main menu opened over the game (root Main: Single Player, New Game), where the pre-made browser (420) and the new character window (421) open. The menu's music replaces the scene's sounds
    // for the rest of the run (as it does when the owner opens the menu from play); the smoke's later checks do not depend on them.
    private void SteamwovenOpenMenuWindow(int message, Action<bool, string> require)
    {
        if (MainMenuOpen) EndMainMenu("steamwoven smoke");
        OpenMainMenu(MainMenuTexts(_arguments ?? _launchArguments!));
        foreach (var press in new[] { 10, 50, message })
        {
            var index = _mainMenu is null ? -1 : _mainMenu.Shown.ToList().FindIndex(shown => shown.Message == press);
            require(index >= 0, $"the main menu offers button {press} (window {_mainMenu?.Window})");
            MainMenuCommand(() => _mainMenu!.Activate(index));
        }
    }
    private async Task VerifySteamwovenWindowsAsync(string tag, SteamwovenHudPlan? plan, AreaGameBarPanel panel, Func<int, Task> frames, Func<Task> waitPainted, Action<bool, string> require)
    {
        for (long until = 0; (_barterData is null || _readingData is null) && SmokeWaiting(ref until);) { AdoptBarterData(); AdoptReadingData(); await frames(1); }
        // ARC-UI-2765: ARC_AREA_READING_NOTE_LINES=A,B captures the notes with those start lines as reading-note-N.
        var noteLines = (System.Environment.GetEnvironmentVariable("ARC_AREA_READING_NOTE_LINES") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(part => int.TryParse(part, out var n) ? n : -1).Where(n => n >= 0).ToArray();
        SteamwovenWindowProbe[] windows =
        [
            new("inventory", () => OpenInventory(), () => InventoryOpen, EndInventory, () => _inventoryPanel is { } p ? (p._area.GetGlobalRect().Position, p._area.FrameScale) : null, ZoneBody, SteamwovenBackdropFamily.Inventory),
            new("sheet", OpenSheet, () => SheetOpen, EndSheet, () => _sheetPanel?._artView is { } v ? (v.Position, v.Scale.X) : null, ZoneBody, SteamwovenBackdropFamily.CharacterSheet),
            new("logbook", OpenLogbook, () => LogbookOpen, CloseLogbookByPlayer, () => _logbookPanel?._artView is { } v ? (v.Position, v.Scale.X) : null, ZoneBody, SteamwovenBackdropFamily.Logbook),
            new("map", OpenWorldMap, () => WorldMapOpen, CloseWorldMapByPlayer, () => _worldMapPanel?._artView is { } v ? (v.Position, v.Scale.X) : null, ZoneBody, SteamwovenBackdropFamily.WorldMap),
            new("schematics", () => OpenSchematics(), () => SchematicsOpen, CloseSchematicsByPlayer, () => _schematicsPanel?._artView is { } v ? (v.Position, v.Scale.X) : null, ZoneBody, SteamwovenBackdropFamily.Schematic),
            new("saves", () => OpenSaveList(AreaSaveListMode.Load), () => SaveListOpen, () => EndSaveList(), () => _saveListPanel?._art is { } v ? (v.Position, v.Scale.X) : null, ZoneScreen),
            new("loot", () => { if (SteamwovenLootTarget() is { } target) OpenContainerContents(target); }, () => ContainerLootOpen, EndInventory,
                () => _inventoryPanel is { } p ? (p._area.GetGlobalRect().Position, p._area.FrameScale) : null, ZoneBody, SteamwovenBackdropFamily.Inventory),
            new("barter", () => { if (SteamwovenBarter() is { } barter) OpenBarterWindow(barter); }, () => BarterOpen, CloseBarterByPlayer,
                () => _barterPanel is { } p ? (p._area.GetGlobalRect().Position, p._area.FrameScale) : null, ZoneBody, SteamwovenBackdropFamily.Inventory),
            // ARC-UI-2615: the identify and repair windows (the inventory's frame), of the first NPC of the map that offers them.
            .. new[] { (ItemServiceKind.Identify, "identify"), (ItemServiceKind.Repair, "repair") }.Select(kind =>
                new SteamwovenWindowProbe(kind.Item2, () => SteamwovenOpenService(kind.Item1), () => ItemServiceOpen, EndItemService,
                    () => _servicePanel is { } p ? (p._area.GetGlobalRect().Position, p._area.FrameScale) : null, ZoneBody, SteamwovenBackdropFamily.Inventory)),
            new("reading", () => { if (SteamwovenReading() is { } document) OpenReading(document, "steamwoven", replaceWindows: true); }, () => ReadingOpen, CloseReadingByPlayer,
                () => _readingPanel?._artView is { } v ? (v.Position, v.Scale.X) : null, ZoneReading, SteamwovenBackdropFamily.Reading),
            // ARC-UI-2890: the reading window of each other kind the map's data has (a letter, a newspaper, a telegram, a plaque), captured when there is one.
            .. new[] { (WrittenSubtype.Note, "letter"), (WrittenSubtype.Newspaper, "newspaper"), (WrittenSubtype.Telegram, "telegram"), (WrittenSubtype.Plaque, "plaque") }.Select(kind =>
                new SteamwovenWindowProbe("reading-" + kind.Item2, () => { if (SteamwovenReading(kind.Item1) is { } document) OpenReading(document, "steamwoven", replaceWindows: true); }, () => ReadingOpen, CloseReadingByPlayer,
                    () => _readingPanel?._artView is { } v ? (v.Position, v.Scale.X) : null, ZoneReading, SteamwovenBackdropFamily.Reading, Optional: true)),
            .. noteLines.Select(line => new SteamwovenWindowProbe("reading-note-" + line, () => { if (SteamwovenReading(WrittenSubtype.Note, line) is { } document) OpenReading(document, "steamwoven", replaceWindows: true); },
                () => ReadingOpen, CloseReadingByPlayer, () => _readingPanel?._artView is { } v ? (v.Position, v.Scale.X) : null, ZoneReading, SteamwovenBackdropFamily.Reading, Optional: true)),
            new("premade", () => SteamwovenOpenMenuWindow(420, require), () => _mainMenu is { Window: AreaMenuWindow.PickCharacter }, () => EndMainMenu("steamwoven smoke"),
                () => _mainMenuPanel is { PremadeArtMode: true } m ? (m._premadeArt.Position, m._premadeArt.Scale.X) : null, ZoneScreen),
            new("newcharacter", () => SteamwovenOpenMenuWindow(421, require), () => _mainMenu is { Window: AreaMenuWindow.NewCharacter }, () => EndMainMenu("steamwoven smoke"),
                () => _mainMenuPanel is { NewCharacterArtMode: true } m ? (m._newCharacterArt.Position, m._newCharacterArt.Scale.X) : null, ZoneScreen),
        ];
        foreach (var window in windows.Where(window => BarWindowWanted(window.Name.StartsWith("reading", StringComparison.Ordinal) ? "reading" : window.Name)))
        {
            var name = window.Name;
            if (window.IsOpen()) window.Close();
            await frames(2);
            window.Open();
            await frames(3);
            // With a plan (the layout checks) every window must open: the loot, barter and reading windows need a container, a trading NPC and a readable book of the map, which the smoke's map has.
            if (!window.IsOpen())
            {
                require(plan is null || window.Optional, $"[{tag}] the {name} window opened (the map has no data for it?)");
                GD.Print($"ARC-UI-2614 steamwoven window [{tag}] {name} did not open (not captured)");
                continue;
            }
            await waitPainted();
            for (long until = 0; window.View() is null && SmokeWaiting(ref until);) await frames(1);
            await frames(2);
            if (plan is not null)
            {
                require(window.View() is not null, $"[{tag}] the {name} window shows the original's look (a view to measure)");
                var (origin, scale) = window.View()!.Value;
                var expected = window.Expected(plan);
                require(Math.Abs(scale - expected.Scale) < 0.002 && Math.Abs(origin.X - expected.X) <= 1.01 && Math.Abs(origin.Y - expected.Y) <= 1.01,
                    $"[{tag}] the {name} window is at the zone place ({expected.X:F1}, {expected.Y:F1}) scale {expected.Scale:F4}, got ({origin.X:F1}, {origin.Y:F1}) scale {scale:F4}");
                GD.Print($"ARC-UI-2575 steamwoven window [{tag}] {name} origin=({origin.X:F1},{origin.Y:F1}) scale={scale:F4} zone={plan.WindowZone}");
            }
            require(!AreaRoundView.AnyShown || _hud is not { PanelDrawn: true }, $"[{tag}] ARC-UI-4487: the {name} window's lens holds no text of the diagnostic panel");
            await CaptureHudAsync("steamwoven-" + tag + "-" + name, frames);
            if (name == "barter") await CaptureBarterCycleStatesAsync(tag, frames, require); // ARC-UI-4801
            if (name == "sheet") await CaptureSheetButtonStatesAsync(tag, frames); // opt-in pictures of the held buttons (ARC-UI-7121)
            if (name == "identify") await CheckServiceRestAndClickAsync(tag, frames, require);
            if (plan is not null) CheckBackdrop(tag, name, window.Family, plan, panel, require);
            if (name is "inventory" or "loot" or "barter" or "identify" or "repair") await CheckWindowRowsAsync(tag, name, panel, frames, waitPainted, require);
            // ARC-UI-2694: the lens of the sheet and the map window is a close spot (a mouse-up in its square closes the window): a click on its centre, at the zone place, closes it.
            if (plan is not null && name is "sheet" or "map")
            {
                var at = name == "sheet" ? _sheetPanel!._artView!.PointForSelfTest(56.5, 54.5) : _worldMapPanel!._artView!.WindowPointForSelfTest(69.5, 68.5);
                // ARC-DEV-3746: no frame between press and release, so no press is left held in the GUI across a frame (see BarSmokePointer).
                foreach (var pressed in new[] { true, false })
                    GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = pressed, Position = at, GlobalPosition = at, ButtonMask = pressed ? MouseButtonMask.Left : 0 }, inLocalCoords: true);
                await frames(2);
                require(!window.IsOpen(), $"[{tag}] a click on the lens of the {name} window at {at} closes it");
            }
            if (window.IsOpen()) window.Close();
            await frames(3);
        }
    }

    // ARC-UI-2615: with the debug switch on nothing of it touches the original look: the frame keeps its place and no debug block shows. A quantity asked there (inventory, loot) is the original's pane on the
    // bottom strip with the count 0, the diagnostic row unseen under it; with the pane hidden (neither a pack frame nor the Legacy art) that row lies inside the strip's message window and keeps the focus. A
    // controller prompt line lies inside the message window too. The key (Ctrl+Shift+J) goes to the diagnostic view, where the debug block stands beside the window (or at the top left with the window below it),
    // takes no pointer and names the key in a test run only, and back. Captures: …-WINDOW-rows.png (the original look), …-WINDOW-fallback.png and …-WINDOW-diag.png.
    private async Task CheckWindowRowsAsync(string tag, string name, AreaGameBarPanel panel, Func<int, Task> frames, Func<Task> waitPainted, Action<bool, string> require)
    {
        Action<bool> debug = name switch { "barter" => on => _barterPanel!.DiagnosticSwitch = on, "identify" or "repair" => on => _servicePanel!.DiagnosticSwitch = on, _ => on => _inventoryPanel!.DiagnosticSwitch = on };
        var asks = name is "inventory" or "loot" or "barter";
        // ARC-UI-3343: the barter window holds the question as the inventory's does.
        IAreaQuantityHost Asker() => name == "barter" ? _barterPanel! : _inventoryPanel!;
        IReadOnlyList<Button> QuantityButtons() => name == "barter" ? _barterPanel!._quantityButtons : _inventoryPanel!.QuantityButtonsForSelfTest();
        Control QuantityRow() => name == "barter" ? _barterPanel!._quantity : _inventoryPanel!.QuantityRowForSelfTest();
        AreaDebugBlock Block() => name switch { "barter" => _barterPanel!._debugBlock, "identify" or "repair" => _servicePanel!._debugBlock, _ => _inventoryPanel!._debugBlock };
        bool Art() => name switch { "barter" => _barterPanel!.ArtMode, "identify" or "repair" => _servicePanel!.ArtMode, _ => _inventoryPanel!.ArtMode };
        Rect2 Window() => name switch { "barter" => _barterPanel!.WindowRectForSelfTest(), "identify" or "repair" => _servicePanel!.WindowRectForSelfTest(), _ => _inventoryPanel!.WindowRectForSelfTest() };
        AreaInventoryGridArea Frame() => name switch { "barter" => _barterPanel!._area, "identify" or "repair" => _servicePanel!._area, _ => _inventoryPanel!._area };
        // The window's place with the debug switch off (in the layout passes the check above has held it to the zone).
        var (place, size) = (Frame().GetGlobalRect().Position, Frame().FrameScale);
        void RequireFrame(string when)
        {
            var (origin, scale) = (Frame().GetGlobalRect().Position, Frame().FrameScale);
            require(Math.Abs(scale - size) < 0.002 && origin.DistanceTo(place) <= 1.01f,
                $"[{tag}] the {name} window keeps its place {when}: ({origin.X:F1}, {origin.Y:F1}) scale {scale:F4}");
        }
        Rect2 MessageWindow()
        {
            var strip = panel.ScreenFrame(GetViewport().GetVisibleRect().Size);
            var (x, y, width, height) = AreaMessageLayout.Window;
            return new Rect2(strip.Origin + new Vector2(x, y) * strip.Scale, new Vector2(width, height) * strip.Scale).Grow(1);
        }
        async Task Key()
        {
            foreach (var pressed in new[] { true, false })
                GetViewport().PushInput(new InputEventKey { Keycode = AreaDebugBlock.ToggleKey, CtrlPressed = true, ShiftPressed = true, Pressed = pressed });
            await frames(4);
        }
        debug(true);
        // The inventory window asks by the app's own path (a drop of the hero's gold pile), so the pane shows the kind's icon; the loot window asks the panel alone.
        var coins = _areaSession!.QueryGold();
        if (name == "inventory") DropGoldToGround("Gold");
        else if (name == "barter") _barterPanel!.AskQuantity("Arrows", 120);
        else if (asks) _inventoryPanel!.AskQuantity("Arrows", 120);
        try
        {
            await frames(4);
            await waitPainted();
            await CaptureHudAsync("steamwoven-" + tag + "-" + name + "-rows", frames);
            RequireFrame("with the debug switch on");
            require(!Block().IsVisibleInTree(), $"[{tag}] the {name} window's original look has no debug block");
            if (panel.Visible)
            {
                // Over a window without a page of the pad the line names the way back (after the tracker's hysteresis): it lies inside the message window, and is never seen while a quantity is asked there.
                ObserveControllerInput(new InputEventJoypadButton { Device = SimulatedPadId, ButtonIndex = JoyButton.LeftStick, Pressed = true });
                _pad.Layers.Open(new Arcanum.Presentation.Pad.PadOriginalPage(Arcanum.Presentation.Pad.PadPages.PlainWindow));
                // The window's own page of the pad may have told the words of the thing under the cursor: they end by themselves, and the plain page never stands over it in a game.
                for (long until = 0; (asks ? !_pad.Plays : _promptPanel is not { Visible: true } || _pad.Layers.Notice?.Invoke() is { Length: > 0 }) && SmokeWaiting(ref until);) await frames(1);
                await frames(2);
                if (asks) require(_pad.Plays && _promptPanel is not { Visible: true, Modulate.A: > 0 }, $"[{tag}] the controller line is unseen under the question of {name}: \"{PromptStripForSelfTest}\"");
                else require(_promptPanel is { Visible: true } && MessageWindow().Encloses(_promptPanel.GetGlobalRect()) && _promptPanel.Modulate.A == 1,
                    $"[{tag}] the controller line lies inside the message window {MessageWindow()}, shown: {_promptPanel?.GetGlobalRect()} (\"{PromptStripForSelfTest}\")");
                // ARC-UI-4914: the line's text art is drawn (not a plain rectangle: the glyph textures its draw uses stay alive while other views draw at other scales).
                if (!asks && _promptPanel is not null)
                {
                    using var shot = GetViewport().GetTexture().GetImage();
                    var box = _promptPanel.GetGlobalRect().Grow(-6); // inside the panel's own edge
                    var (x0, y0) = (Math.Max(0, (int)box.Position.X), Math.Max(0, (int)box.Position.Y));
                    var (x1, y1) = (Math.Min(shot.GetWidth(), (int)box.End.X), Math.Min(shot.GetHeight(), (int)box.End.Y));
                    var colours = new HashSet<uint>();
                    for (var y = y0; y < y1; y++) for (var x = x0; x < x1; x++) colours.Add(shot.GetPixel(x, y).ToRgba32());
                    require(colours.Count >= 16, $"[{tag}] the {name} window's controller line shows its text art, not a plain rectangle: {colours.Count} colours in {box}");
                }
                _pad.Layers.Close(Arcanum.Presentation.Pad.PadPages.PlainWindow);
                ObserveControllerInput(new InputEventKey { Keycode = Godot.Key.Shift, PhysicalKeycode = Godot.Key.Shift, Pressed = true });
                for (long until = 0; (_pad.Plays || _pad.WholeWindow || _promptPanel is { Visible: true }) && SmokeWaiting(ref until);) await frames(1);
                await frames(2);
            }
            if (asks)
            {
                require(QuantityPaneForSelfTest is not null && Asker().Quantity is { Count: 0 } && _quantityRowHost is { Modulate.A: 0 },
                    $"[{tag}] the {name} quantity is asked by the original's pane at 0, the diagnostic row unseen (pane {QuantityPaneForSelfTest is not null}, count {Asker().Quantity?.Count})");
                await frames(4);
                await CaptureHudAsync("steamwoven-" + tag + "-" + name + "-asking", frames);
                _quantityPaneHiddenForCapture = true;
                await frames(4);
                await CaptureHudAsync("steamwoven-" + tag + "-" + name + "-fallback", frames);
                var window = MessageWindow();
                foreach (var control in QuantityButtons().Cast<Control>().Append(QuantityRow()))
                {
                    var rect = control.GetGlobalTransform() * new Rect2(Vector2.Zero, control.Size);
                    require(control.IsVisibleInTree() && window.Encloses(rect), $"[{tag}] the {name} diagnostic quantity row lies in the message window {window}: {control.Name} {rect}");
                }
                require(QuantityButtons()[0].HasFocus(), $"[{tag}] the {name} quantity window's first button keeps the focus on the strip");
                _quantityPaneHiddenForCapture = false;
                // Accept with the count 0 closes the question and moves nothing, as the original's (0x578B80 returns before any move, ledger QW5).
                if (name == "inventory") Asker().AcceptQuantity();
                else Asker().CancelQuantity();
                await frames(2);
                require(Asker().Quantity is null && !QuantityRow().IsVisibleInTree() && _areaSession!.QueryGold() == coins,
                    $"[{tag}] the {name} question is gone with its row and nothing moved (gold {_areaSession!.QueryGold()} of {coins})");
                // The message the diagnostic view's block shows below.
                if (name != "barter" && _inventoryPanel!.CurrentView is { } view) _inventoryPanel.Render(view, "took 1 item(s)");
            }
            await Key();
            require(!Art(), $"[{tag}] {AreaDebugBlock.KeyName} changes the {name} window to the diagnostic view");
            var block = Block();
            require(block.IsVisibleInTree() && block.KeyTextForSelfTest().StartsWith(AreaDebugBlock.KeyName, StringComparison.Ordinal), $"[{tag}] the {name} diagnostic view has the debug block with the key's note in a test run");
            await CaptureHudAsync("steamwoven-" + tag + "-" + name + "-diag", frames);
            var bounds = block.GetGlobalTransform() * new Rect2(Vector2.Zero, block.Size);
            var visible = GetViewport().GetVisibleRect().Size;
            // ARC-UI-3353: the list gives way, not the drawing: the diagnostic grid keeps at least .4 of its size.
            if (name is "inventory" or "loot") require(Frame().FrameScale >= .4f - .002f, $"[{tag}] the {name} diagnostic grid keeps .4 of its size: {Frame().FrameScale:F3}");
            var beside = block.TopReserve == 0;
            // ARC-UI-3353: the diagnostic window lies between the strips and clear of the debug block; the test-mode panel yields to it (no text through the window).
            require(Window().Position.Y >= AreaGameBarPanel.TopInset - 1 && Window().End.Y <= visible.Y - AreaGameBarPanel.BottomInset + 1 && !bounds.Intersects(Window()),
                $"[{tag}] the {name} diagnostic window lies between the strips: {Window()} (strips {AreaGameBarPanel.TopInset}..{visible.Y - AreaGameBarPanel.BottomInset})");
            GD.Print($"ARC-UI-2615 steamwoven debug block [{tag}] {name} rect={bounds} window={Window()} beside={beside}");
            require(!bounds.Intersects(Window()) && bounds.Position.X >= 0 && bounds.Position.Y >= AreaGameBarPanel.TopInset && bounds.End.Y <= visible.Y - AreaGameBarPanel.BottomInset + 1
                && (beside ? bounds.End.X <= Window().Position.X + 1 : bounds.Position.Y <= AreaGameBarPanel.TopInset + 8 * block.Scale.Y),
                $"[{tag}] the {name} debug block stands between the strips off the window ({(beside ? "beside it" : "at the top left")}): {bounds} window {Window()}");
            require(new Control[] { block }.Concat(block.ChildList().OfType<Control>()).All(control => control.MouseFilter == Control.MouseFilterEnum.Ignore), $"[{tag}] the {name} debug block takes no pointer");
            AreaDebugBlock.KeyHint = false;
            await frames(2);
            require(block.KeyTextForSelfTest().Length == 0 && block.IsVisibleInTree() == block.MessageTextForSelfTest().Length > 0, $"[{tag}] the {name} player's block names no key and shows only with a message");
            AreaDebugBlock.KeyHint = true;
            await Key();
            require(Art() && !Block().IsVisibleInTree(), $"[{tag}] {AreaDebugBlock.KeyName} changes the {name} window back to the original look");
            RequireFrame("after the key");
        }
        finally
        {
            AreaDebugBlock.KeyHint = true;
            if (asks)
            {
                _quantityPaneHiddenForCapture = false;
                Asker().CancelQuantity();
            }
            debug(false);
            await frames(2);
        }
    }

    // ARC-UI-2576, ARC-UI-3143: the open menu window of a family has the menu layer (the dim of the world beside the column) and, with no kit, no background piece: the window draws its own pack art over the middle band (the fitted column
    // has no gap, so nothing else is laid under it); a window with no family (the save list, whose screen hides the bars) has no layer. A window with a lens (the round view of the hero, the logbook's, the schematics', the reading
    // window's, the inventory's) shows the game view in its square: the layer leaves the square out (nothing is laid under the lens), and the lens stands at the window's own place (the pack art's: the common place is the kit's, ARC-UI-2714).
    private void CheckBackdrop(string tag, string name, SteamwovenBackdropFamily? family, SteamwovenHudPlan plan, AreaGameBarPanel panel, Action<bool, string> require)
    {
        var (shownFamily, shown) = panel.BackdropForSelfTest();
        var shownLayer = panel.BackdropShownForSelfTest();
        if (family is not { } expectedFamily)
        {
            require(shownFamily is null && !shownLayer, $"[{tag}] the {name} window has no menu layer (family {shownFamily}, layer shown {shownLayer})");
            return;
        }
        require(shownFamily == expectedFamily && shownLayer && shown.Count == 0, $"[{tag}] the {name} window has the menu layer of {expectedFamily} and no kit piece (family {shownFamily}, shown {shown.Count}, layer {shownLayer})");
        var lenses = AreaRoundView.VisibleRects();
        var unit = SteamwovenWindowZone.UnitScale(plan);
        var places = string.Join(" ", lenses.Select(rect => $"({(rect.Position.X - plan.WindowZone.X) / unit:F2},{(rect.Position.Y - plan.WindowZone.Y) / unit:F2},{rect.Size.X / unit:F2})"));
        // ARC-UI-2694: every lens is the same 89 units square (the cover art 198's) within a device pixel, at the same scale as the window.
        foreach (var rect in lenses) require(Math.Abs(rect.Size.X - 89 * unit) <= 1 && Math.Abs(rect.Size.Y - 89 * unit) <= 1, $"[{tag}] the {name} lens is 89 units square ({rect.Size.X / unit:F2} x {rect.Size.Y / unit:F2})");
        require(!AreaLensPlace.Unified, $"[{tag}] with no kit background the lens place is the window's own, not the kit's common place");
        GD.Print($"ARC-UI-2576 lens [{tag}] {name} round views={lenses.Count} places(units from the zone corner)={places}");
    }

    /// <summary>ARC-UI-3143, ARC-DEV-3698: waits until the pack frames drawn are the copies of the device scales claimed now (<see cref="InterfaceHdSmokeWaits.WaitDirectDrawnAsync"/>).</summary>
    private static Task WaitFramesResampledAsync(Func<int, Task> frames) => InterfaceHdSmokeWaits.WaitDirectDrawnAsync(frames);
}
