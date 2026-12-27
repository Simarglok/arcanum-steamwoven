using Arcanum.Presentation;
using Arcanum.Presentation.Steamwoven;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // ARC-UI-2891: opt-in part of the menu smoke (ARC_AREA_MENU_COLUMN=1): the full-screen menus (main, options) and the two-strip screens (pre-made, new character; the save list has its own pass inside
    // the save window's smoke, ARC_AREA_MENU_COLUMN with `--stages scene` or `menu`) in the Steamwoven layout (TRD "Column mode", owner decision 2026-11-19: the plate fills the window's height from edge
    // to edge, black beside it), at each size of ARC_STEAMWOVEN_SIZES (default: the AC5 sizes, 2560x1440, 1920x1080, 2560x1600, 1920x1200, 3440x1440, 1280x800): the plate's scale and place, the black rectangles,
    // the pointer hitting the labels where they are drawn (the full-screen windows) and not on the black, the pixels of the black side. ARC_AREA_MENU_CAPTURE=PATH.png also saves
    // PATH-column-WINDOW-WxH.png and, ARC-DEV-2672, the main and options windows in the Original look (the HD option off, no plan) as PATH-legacy-WINDOW-WxH.png, with no layout checks (local, never in git).
    // The options window's Video, Sound and Controls pages are saved in both looks too, as PATH-column-options-video-WxH.png, -sound- and -controls- (the Game page is the window's own picture). (ARC-DEV-5971)
    // The window is not resized: the root viewport takes the size as its logical render target.
    private static bool ColumnMenuSmokeOn() => System.Environment.GetEnvironmentVariable("ARC_AREA_MENU_COLUMN") is { Length: > 0 } value && value != "0";

    private static IReadOnlyList<Vector2I> ColumnMenuSizes()
    {
        var text = System.Environment.GetEnvironmentVariable("ARC_STEAMWOVEN_SIZES");
        if (string.IsNullOrWhiteSpace(text)) text = "2560x1440,1920x1080,2560x1600,1920x1200,3440x1440,1280x800";
        return [.. text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(part => part.Split('x'))
            .Where(parts => parts.Length == 2 && int.TryParse(parts[0], out _) && int.TryParse(parts[1], out _)).Select(parts => new Vector2I(int.Parse(parts[0]), int.Parse(parts[1])))];
    }

    private async Task MenuColumnForSmoke(Action<bool, string> require, Func<int, Task> frames)
    {
        var panel = _mainMenuPanel!;
        var art = panel._art;
        var window = GetWindow();
        var (savedMode, savedAspect, savedSize, savedFactor) = (window.ContentScaleMode, window.ContentScaleAspect, window.ContentScaleSize, window.ContentScaleFactor);
        var (savedHd, savedSuspended) = (_gameSettings.HdInterface, SteamwovenHud.Suspended);
        var savedOptions = SteamwovenHud.Options;
        var capture = System.Environment.GetEnvironmentVariable("ARC_AREA_MENU_CAPTURE") is { Length: > 0 } path ? System.IO.Path.ChangeExtension(path, null) : null;
        async Task SaveAsync(string name)
        {
            if (capture is null) return;
            await frames(2);
            using var image = GetViewport().GetTexture().GetImage();
            require(image.SavePng($"{capture}-{name}.png") == Error.Ok, "the capture saved: " + name);
        }
        async Task SaveOptionsPagesAsync(string look, Vector2I size)
        {
            if (capture is null) return;
            foreach (var page in new[] { AreaOptionsPage.Video, AreaOptionsPage.Sound, AreaOptionsPage.Controls })
            {
                ShowOptionsPageForSmoke(page, require);
                await SaveAsync($"{look}-options-{page.ToString().ToLowerInvariant()}-{size.X}x{size.Y}");
            }
            ShowOptionsPageForSmoke(AreaOptionsPage.Game, require);
            await frames(2);
        }
        var checkedCases = 0;
        var firstPremade = true;
        var premadeKitCases = 0;
        var firstNewCharacter = true;
        var newCharacterKitCases = 0;
        string? syntheticKit = null;
        try
        {
            _gameSettings = _gameSettings with { HdInterface = true };
            SteamwovenHud.Suspended = false;
            SyncInterfaceHd();
            window.ContentScaleMode = Window.ContentScaleModeEnum.Viewport;
            window.ContentScaleAspect = Window.ContentScaleAspectEnum.Ignore;
            window.ContentScaleFactor = 1;
            // The screens: name, open (from the main window), is open, the drawn plate (position, scale) of its view, the sides view that surrounds it, close (back to the main window).
            var screens = new (string Name, Action Open, Func<bool> IsOpen, Func<(Vector2, float)?> Plate, Func<SteamwovenColumnSidesView> Sides, Action Close, Func<string?>? Hovered, IReadOnlyList<(string Name, int X, int Y)> Spots)[]
            {
                ("main", () => { }, () => art.Visible && _mainMenu?.Window == AreaMenuWindow.Main, () => (art.Position, art.Scale.X), () => panel.ColumnSidesForSelfTest().Sides, () => { }, null, []),
                ("options", () =>
                {
                    var options = _mainMenu!.Shown.ToList().FindIndex(button => button.Message == 12);
                    require(options >= 0, "the main window offers Options");
                    MainMenuCommand(() => _mainMenu.Activate(options));
                }, () => art.Visible && _mainMenu?.Window == AreaMenuWindow.Options, () => (art.Position, art.Scale.X), () => panel.ColumnSidesForSelfTest().Sides,
                    () => MainMenuCommand(() => { _mainMenu!.Back(); return AreaMenuCommand.Nothing; }), null, []),
                ("premade", () => SteamwovenOpenMenuWindow(420, require), () => panel.PremadeArtMode,
                    () => (panel._premadeArt.Position, panel._premadeArt.Scale.X), () => panel.ColumnSidesForSelfTest().Sides, ReopenMainForColumnSmoke,
                    () => panel._premadeArt._hovered?.ToString(),
                    [.. Enum.GetValues<AreaPremadeBrowserButton>().Select(button => (button.ToString(), AreaPremadeBrowserArtLayout.Button(button).X, AreaPremadeBrowserArtLayout.Button(button).Y))]),
                ("newcharacter", () => SteamwovenOpenMenuWindow(421, require), () => panel.NewCharacterArtMode,
                    () => (panel._newCharacterArt.Position, panel._newCharacterArt.Scale.X), () => panel.ColumnSidesForSelfTest().Sides, ReopenMainForColumnSmoke,
                    () => panel._newCharacterArt._hovered?.ToString(),
                    [.. Enum.GetValues<AreaNewCharacterArtButton>().Select(button => (button.ToString(), AreaNewCharacterArtLayout.Button(button).X, AreaNewCharacterArtLayout.Button(button).Y))]),
            };
            {
                var options = SteamwovenLayoutOptions.ColumnOriginal;
                SteamwovenHud.Options = options;
                if (System.Environment.GetEnvironmentVariable("ARC_STEAMWOVEN_KIT_SYNTHETIC") == "1")
                {
                    // ARC-UI-2461: every step the sizes need, written before the store reads any (a step is read once).
                    syntheticKit = System.IO.Directory.CreateTempSubdirectory("arc-steamwoven-kit-menu-").FullName;
                    foreach (var step in ColumnMenuSizes().Select(size => SteamwovenColumnMenu.Plan(size.X, size.Y, options)!.Layout.Step).Distinct()) WriteSyntheticKitSet(syntheticKit, step);
                    SteamwovenKitStore.UseRoot(syntheticKit);
                }
                foreach (var screen in screens)
                {
                    screen.Open();
                    await frames(3);
                    require(screen.IsOpen(), $"[column] the {screen.Name} window opened (window {_mainMenu?.Window})");
                    foreach (var size in ColumnMenuSizes())
                    {
                        window.ContentScaleSize = size;
                        for (long until = 0; (Vector2I)window.GetVisibleRect().Size != size && SmokeWaiting(ref until);) await frames(1);
                        require((Vector2I)window.GetVisibleRect().Size == size, $"the viewport is {size}, got {window.GetVisibleRect().Size}");
                        await frames(3);
                        var tag = $"{screen.Name}-{size.X}x{size.Y}";
                        var plan = SteamwovenColumnMenu.Plan(size.X, size.Y, options);
                        require(plan is not null && AreaGameBarPanel.ColumnMenuPlan(window.GetVisibleRect().Size) == plan, $"[{tag}] the menu is laid out by the column plan");
                        var layout = plan!;
                        await frames(2);
                        // The menu's letters are made for the exact device scale: a resized window draws them again, without a move of the pointer (ARC-UI-5970).
                        if (screen.Name is "main" or "options") require(Math.Abs(art.DrawnScale - art.DeviceScale) < 0.001f, $"[{tag}] the menu is drawn at the window's scale {art.DeviceScale}, not {art.DrawnScale}");
                        await CheckColumnCaseAsync(tag, layout, screen.Sides(), screen.Plate() ?? throw new InvalidOperationException($"[{tag}] the {screen.Name} view is not drawn"),
                            screen.Name is "main" or "options" ? art : null, frames, require);
                        // ARC-UI-2924: the two-strip screens' buttons are hit where the plan draws them.
                        if (screen.Hovered is { } hovered) CheckTwoStripHits(tag, layout, screen.Spots, hovered, require);
                        // ARC-UI-2461: with the synthetic kit the full-screen menus draw its plates.
                        if (syntheticKit is not null && screen.Name is "main" or "options")
                        {
                            if (art.WidePlateForSelfTest()) GD.Print($"ARC-UI-3483 [{tag}] kit plate check skipped: the pack's 16:9 plate is drawn");
                            else await CheckKitPlateAsync(tag, layout, screen.Name, art, frames, require);
                        }
                        // ARC-UI-5671: the options controls' plates and arrows are the kit's together; the sets with a part missing are tried at the first size.
                        if (screen.Name == "options")
                        {
                            if (syntheticKit is { } whole)
                            {
                                void Without(string part)
                                {
                                    var root = System.IO.Path.Combine(whole, "without-" + part);
                                    WriteSyntheticKitSet(root, layout.Layout.Step, part);
                                    SteamwovenKitStore.UseRoot(root);
                                }
                                await CheckKitOptionsControlsAsync(tag, art, size == ColumnMenuSizes()[0] ? Without : null, () => SteamwovenKitStore.UseRoot(whole), frames, require);
                            }
                            foreach (var page in RoundCentresFolder is null ? [] : new[] { AreaOptionsPage.Video, AreaOptionsPage.Game })
                            {
                                ShowOptionsPageForSmoke(page, require);
                                await MeasureRoundCentresAsync("options-" + page.ToString().ToLowerInvariant(), size, frames, require, art);
                            }
                            if (BigButtonsOn) await CaptureOptionsControlsAsync(size, art, frames, require);
                        }
                        // ARC-UI-3039, ARC-UI-3040: with the synthetic kit the pre-made browser and the new character screen draw their two strips and their bodies.
                        if (syntheticKit is not null && screen.Name == "premade") { await CheckKitCharacterScreenAsync(tag, layout, KitPremadeView(panel._premadeArt), firstPremade, syntheticKit, frames, require); await CheckKitCharacterPartsAsync(tag, layout, KitPremadeView(panel._premadeArt), panel._premadeArt, panel._premadeArt._faces, firstPremade, syntheticKit, frames, require); firstPremade = false; premadeKitCases++; }
                        if (syntheticKit is not null && screen.Name == "newcharacter") { await CheckKitCharacterScreenAsync(tag, layout, KitNewCharacterView(panel._newCharacterArt), firstNewCharacter, syntheticKit, frames, require); await CheckKitCharacterPartsAsync(tag, layout, KitNewCharacterView(panel._newCharacterArt), panel._newCharacterArt, panel._newCharacterArt._faces, firstNewCharacter, syntheticKit, frames, require); firstNewCharacter = false; newCharacterKitCases++; }
                        // ARC-DEV-4216: the new character screen's cycle buttons are socket domes of the kit.
                        // ARC-UI-5553: and the strips' Back and Next buttons are held down.
                        if (screen.Name == "premade") await MeasureRoundCentresAsync("premade", size, frames, require);
                        if ((CentringFolder is not null || RoundCentresFolder is not null) && screen.Name == "newcharacter")
                        {
                            void Restore() { if (syntheticKit is null) SteamwovenKitStore.ClearOverride(); else SteamwovenKitStore.UseRoot(syntheticKit); }
                            await DumpKitCentringAsync("new-character", size, layout.Layout.Step, panel._newCharacterArt.QueueRedraw, Restore, frames, require);
                            if (CentringFolder is not null) await DumpPressedMenuCentringAsync(size, layout, panel._newCharacterArt, Restore, frames, require);
                        }
                        if (BigButtonsOn && screen.Name == "newcharacter") { await CaptureMenuRoundShadowAsync(size, panel._newCharacterArt, frames, require); await CaptureMenuStripPlacesAsync(size, panel._newCharacterArt, frames, require); }
                        await SaveAsync($"column-{tag}");
                        if (screen.Name == "options") await SaveOptionsPagesAsync("column", size);
                        if (capture is not null && screen.Name == "premade") await CaptureMenuPartStatesAsync<AreaPremadeBrowserButton>($"{capture}-column-{tag}", panel._premadeArt, AreaPremadeBrowserArtLayout.Button, frames, require);
                        if (capture is not null && screen.Name == "newcharacter") await CaptureMenuPartStatesAsync<AreaNewCharacterArtButton>($"{capture}-column-{tag}", panel._newCharacterArt, AreaNewCharacterArtLayout.Button, frames, require);
                        if (capture is not null && screen.Name == "newcharacter") await CaptureHeldStripAsync($"{capture}-column-{tag}", panel._newCharacterArt, frames, require);
                        checkedCases++;
                    }
                    screen.Close();
                    await frames(3);
                }
            }
            // ARC-DEV-2672: the Original look at each size (the HD option off: the whole-factor plate, no plan), saved as PATH-legacy-WINDOW-WxH.png; no layout checks.
            if (capture is not null)
            {
                _gameSettings = _gameSettings with { HdInterface = false };
                SyncInterfaceHd();
                await frames(3);
                foreach (var screen in screens)
                {
                    screen.Open();
                    await frames(3);
                    require(screen.IsOpen(), $"[legacy] the {screen.Name} window opened (window {_mainMenu?.Window})");
                    foreach (var size in ColumnMenuSizes())
                    {
                        window.ContentScaleSize = size;
                        for (long until = 0; (Vector2I)window.GetVisibleRect().Size != size && SmokeWaiting(ref until);) await frames(1);
                        require((Vector2I)window.GetVisibleRect().Size == size, $"[legacy-{screen.Name}] the viewport is {size}, got {window.GetVisibleRect().Size}");
                        await frames(3);
                        require(!InterfaceHd.Enabled && art.FullScreenPlan is null, $"[legacy-{screen.Name}-{size.X}x{size.Y}] the HD option is off: no full-screen plan");
                        await SaveAsync($"legacy-{screen.Name}-{size.X}x{size.Y}");
                        if (screen.Name == "options") await SaveOptionsPagesAsync("legacy", size);
                        if (screen.Name == "newcharacter") await CaptureHeldStripAsync($"{capture}-legacy-newcharacter-{size.X}x{size.Y}", panel._newCharacterArt, frames, require);
                    }
                    screen.Close();
                    await frames(3);
                }
                _gameSettings = _gameSettings with { HdInterface = true };
                SyncInterfaceHd();
                await frames(3);
                require(AreaGameBarPanel.SteamwovenOn && art.FullScreenPlan is not null, "[legacy] the HD option is back on after the Original-look pass");
            }
            // The HD option off: no plan, the whole-factor plate stands (AC2).
            _gameSettings = _gameSettings with { HdInterface = false };
            SyncInterfaceHd();
            await frames(3);
            require(!InterfaceHd.Enabled && art.FullScreenPlan is null && AreaGameBarPanel.ColumnMenuPlan(window.GetVisibleRect().Size) is null && !panel.ColumnSidesForSelfTest().Shown,
                "with the HD option off the Steamwoven layout draws nothing: no plan, no surroundings");
            GD.Print($"ARC-UI-2891 native-smoke menu column PASS cases={checkedCases}");
            if (syntheticKit is not null) GD.Print($"ARC-UI-3039 native-smoke premade kit PASS cases={premadeKitCases}");
            if (syntheticKit is not null) GD.Print($"ARC-UI-3040 native-smoke newcharacter kit PASS cases={newCharacterKitCases}");
        }
        finally
        {
            DeleteCentringKits();
            if (syntheticKit is not null)
            {
                SteamwovenKitStore.ClearOverride();
                try { System.IO.Directory.Delete(syntheticKit, true); } catch (Exception exception) when (exception is System.IO.IOException or UnauthorizedAccessException) { GD.Print("ARC-UI-2461 synthetic kit not removed: " + syntheticKit); }
            }
            window.ContentScaleMode = savedMode; window.ContentScaleAspect = savedAspect; window.ContentScaleSize = savedSize; window.ContentScaleFactor = savedFactor;
            SteamwovenHud.Options = savedOptions;
            _gameSettings = _gameSettings with { HdInterface = savedHd };
            SyncInterfaceHd();
            SteamwovenHud.Suspended = savedSuspended;
        }
    }

    /// <summary>
    /// ARC-UI-2891: the save list (an open save or load window of the original's look) in column mode at each size of the menu pass: the 800 × 600 screen fills the window's height from edge to edge and the rest is
    /// black; saved as PATH-column-saves-WxH.png with ARC_AREA_SAVE_CAPTURE.
    /// </summary>
    private async Task SaveListColumnForSmoke(Action<bool, string> require, Func<int, Task> frames)
    {
        var panel = _saveListPanel!;
        var window = GetWindow();
        var (savedMode, savedAspect, savedSize, savedFactor) = (window.ContentScaleMode, window.ContentScaleAspect, window.ContentScaleSize, window.ContentScaleFactor);
        var (savedHd, savedSuspended) = (_gameSettings.HdInterface, SteamwovenHud.Suspended);
        var savedOptions = SteamwovenHud.Options;
        var capture = System.Environment.GetEnvironmentVariable("ARC_AREA_SAVE_CAPTURE") is { Length: > 0 } path ? System.IO.Path.ChangeExtension(path, null) : null;
        var cases = 0;
        string? syntheticKit = null;
        try
        {
            _gameSettings = _gameSettings with { HdInterface = true };
            SteamwovenHud.Suspended = false;
            SyncInterfaceHd();
            window.ContentScaleMode = Window.ContentScaleModeEnum.Viewport;
            window.ContentScaleAspect = Window.ContentScaleAspectEnum.Ignore;
            window.ContentScaleFactor = 1;
            SteamwovenHud.Options = SteamwovenLayoutOptions.ColumnOriginal;
            if (System.Environment.GetEnvironmentVariable("ARC_STEAMWOVEN_KIT_SYNTHETIC") == "1")
            {
                // ARC-UI-3038: every step the sizes need, written before the store reads any (a step is read once).
                syntheticKit = System.IO.Directory.CreateTempSubdirectory("arc-steamwoven-kit-save-").FullName;
                foreach (var step in ColumnMenuSizes().Select(size => SteamwovenColumnMenu.Plan(size.X, size.Y, SteamwovenLayoutOptions.ColumnOriginal)!.Layout.Step).Distinct()) WriteSyntheticKitSet(syntheticKit, step);
                SteamwovenKitStore.UseRoot(syntheticKit);
            }
            var firstSize = true;
            foreach (var size in ColumnMenuSizes())
            {
                window.ContentScaleSize = size;
                for (long until = 0; (Vector2I)window.GetVisibleRect().Size != size && SmokeWaiting(ref until);) await frames(1);
                require((Vector2I)window.GetVisibleRect().Size == size, $"the viewport is {size}, got {window.GetVisibleRect().Size}");
                await frames(4);
                var tag = $"saves-{size.X}x{size.Y}";
                var plan = SteamwovenColumnMenu.Plan(size.X, size.Y, SteamwovenLayoutOptions.ColumnOriginal);
                require(plan is not null && AreaGameBarPanel.ColumnMenuPlan(window.GetVisibleRect().Size) == plan, $"[{tag}] the save list is laid out by the column plan");
                var art = panel._art;
                await CheckColumnCaseAsync(tag, plan!, panel._sides, (art.Position, art.Scale.X), null, frames, require);
                // ARC-UI-3038: with the synthetic kit the screen draws its strips and body.
                if (syntheticKit is not null) { await CheckKitSaveScreenAsync(tag, plan!, art, firstSize, syntheticKit, frames, require); firstSize = false; }
                await MeasureRoundCentresAsync("saves", size, frames, require, art);
                if (capture is not null)
                {
                    using var image = GetViewport().GetTexture().GetImage();
                    require(image.SavePng($"{capture}-column-{tag}.png") == Error.Ok, "the capture saved: " + tag);
                    await CaptureMenuPartStatesAsync<AreaSaveListArtButton>($"{capture}-column-{tag}", art, AreaSaveListArtLayout.Button, frames, require);
                    await CaptureSaveInfoHiddenAsync($"{capture}-column-{tag}", art, frames, require);
                }
                cases++;
            }
            // The Original look at each size (the HD option off), saved as PATH-legacy-saves-WxH.png; no layout checks.
            if (capture is not null)
            {
                _gameSettings = _gameSettings with { HdInterface = false };
                SyncInterfaceHd();
                foreach (var size in ColumnMenuSizes())
                {
                    window.ContentScaleSize = size;
                    for (long until = 0; (Vector2I)window.GetVisibleRect().Size != size && SmokeWaiting(ref until);) await frames(1);
                    await frames(4);
                    require(!InterfaceHd.Enabled && panel._art._faces._items.Length == 0, $"[legacy-saves-{size.X}x{size.Y}] the HD option is off: no part of the kit is drawn");
                    using var image = GetViewport().GetTexture().GetImage();
                    require(image.SavePng($"{capture}-legacy-saves-{size.X}x{size.Y}.png") == Error.Ok, "the Original look saved");
                }
            }
            GD.Print($"ARC-UI-2891 native-smoke save list column PASS cases={cases}");
            if (syntheticKit is not null) GD.Print($"ARC-UI-3038 native-smoke save screen kit PASS cases={cases}");
        }
        finally
        {
            window.ContentScaleMode = savedMode; window.ContentScaleAspect = savedAspect; window.ContentScaleSize = savedSize; window.ContentScaleFactor = savedFactor;
            SteamwovenHud.Options = savedOptions;
            _gameSettings = _gameSettings with { HdInterface = savedHd };
            SyncInterfaceHd();
            SteamwovenHud.Suspended = savedSuspended;
            if (syntheticKit is not null)
            {
                SteamwovenKitStore.ClearOverride();
                try { System.IO.Directory.Delete(syntheticKit, true); } catch (Exception exception) when (exception is System.IO.IOException or UnauthorizedAccessException) { GD.Print("ARC-UI-3038 kit smoke: temporary folder not removed: " + exception.Message); }
            }
            // The window and its views take the restored size and layout before the caller measures them again.
            await frames(4);
        }
    }

    /// <summary>The checks of one column case (the plate, the black around it, the hit tests of a full-screen window, the pixels); shared by the main menu's pass and the save list's.</summary>
    private async Task CheckColumnCaseAsync(string tag, SteamwovenFullScreenPlan layout, SteamwovenColumnSidesView surround, (Vector2 Position, float Scale) plate,
        AreaMenuArtView? art, Func<int, Task> frames, Action<bool, string> require)
    {
        var (position, scale) = plate;
        // The plate fills the window's height from edge to edge (the width limits a window narrower than 4:3), drawn at the fitted scale.
        var (fitFactor, fitZone) = SteamwovenColumnMenu.Fit(layout.Layout.WindowWidth, layout.Layout.WindowHeight);
        require(layout.Zone == fitZone && Math.Abs(layout.Factor - fitFactor) < 1e-9, $"[{tag}] the plan is the fitted plate {fitZone}");
        require(layout.Layout.WindowWidth * 3 < layout.Layout.WindowHeight * 4 || (layout.Zone.Y == 0 && layout.Zone.Bottom == layout.Layout.WindowHeight), $"[{tag}] the plate spans the window's height: {layout.Zone}");
        require(Math.Abs(scale - (float)layout.Factor) < 1e-4f, $"[{tag}] the plate is drawn at {layout.Factor:F4}, got {scale}");
        require(Math.Abs(position.X - layout.Zone.X) <= 1.01f && Math.Abs(position.Y - layout.Zone.Y) <= 1.01f, $"[{tag}] the plate stands at {layout.Zone}, got {position}");
        // The black is the plan's.
        require(surround.Visible && surround.BlackForSelfTest().SequenceEqual(SteamwovenColumnMenu.BlackRects(layout)), $"[{tag}] the black is the plan's rectangles");
        // Hit testing (the full-screen windows): the pointer over each drawn label lights it, over the black beside the plate it lights none.
        if (art is not null)
        {
            // ARC-DEV-3858: a smoke window is a real window, and its engine can take a view's hover away at any frame (see BarSmokePointer): no frame between a motion and what it lights.
            var buttons = art.ButtonsForSelfTest();
            require(buttons.Count > 0, $"[{tag}] the window shows labels");
            for (var slot = 0; slot < buttons.Count; slot++)
            {
                var (cx, cy) = layout.ToDevice(buttons[slot].X + buttons[slot].Width / 2.0, buttons[slot].Y + buttons[slot].Height / 2.0);
                require(layout.HitTest(buttons, cx, cy) == slot, $"[{tag}] label {slot}'s drawn centre hits it in the plan");
                var centre = art.ButtonCentreForSelfTest(slot) ?? throw new InvalidOperationException($"[{tag}] no centre for label {slot}");
                require(Math.Abs(centre.X - cx) < 0.5 && Math.Abs(centre.Y - cy) < 0.5, $"[{tag}] label {slot} stands at ({cx:F1}, {cy:F1}), got {centre}");
                GetViewport().PushInput(new InputEventMouseMotion { Position = centre, GlobalPosition = centre }, true);
                require(art._hovered == slot, $"[{tag}] the pointer over label {slot} lights it, got {art._hovered}");
            }
            var side = new Vector2(Math.Max(1, layout.Zone.X / 2), layout.Zone.Y + layout.Zone.Height / 2);
            GetViewport().PushInput(new InputEventMouseMotion { Position = side, GlobalPosition = side }, true);
            require(art._hovered == -1, $"[{tag}] the pointer on the black lights no label");
            await frames(1); // the pixels below are read from a drawn frame
        }
        // Pixels: the black beside the plate is black, and the plate's own pixels are not.
        using var image = GetViewport().GetTexture().GetImage();
        var ratio = new Vector2(image.GetWidth(), image.GetHeight()) / GetViewport().GetVisibleRect().Size;
        Color Pixel(int x, int y) => image.GetPixel(Math.Clamp((int)(x * ratio.X), 0, image.GetWidth() - 1), Math.Clamp((int)(y * ratio.Y), 0, image.GetHeight() - 1));
        static int Sum(Color c) => c.R8 + c.G8 + c.B8;
        var rowY = layout.Zone.Y + layout.Zone.Height / 2;
        // ARC-UI-3483: the pack's 16:9 plate lies over the black beside the table scene, so only what is outside its width stays black.
        var wide = art?.WidePlateForSelfTest() == true;
        var plateLeft = wide ? layout.Zone.X - (int)Math.Ceiling((600 * 16 / 9.0 - 800) / 2 * layout.Factor) : layout.Zone.X;
        if (plateLeft > 4)
        {
            var far = Pixel(1, rowY);
            var near = Pixel(plateLeft - 2, rowY);
            require(Sum(far) == 0 && Sum(near) == 0, $"[{tag}] the black is black (far {far}, near {near})");
        }
    }

    /// <summary>
    /// ARC-UI-2924: the hit tests of a two-strip screen's buttons. The pointer is put at the device point the plan gives for each button (its top left plus a few units in) and the view must light that button
    /// (<paramref name="hovered"/> names the lit one); on the black beside the plate it lights none. ARC-DEV-3858: no frame runs between a motion and what it lights.
    /// </summary>
    private void CheckTwoStripHits(string tag, SteamwovenFullScreenPlan layout, IReadOnlyList<(string Name, int X, int Y)> spots, Func<string?> hovered, Action<bool, string> require)
    {
        require(spots.Count > 0, $"[{tag}] the screen has buttons to hit");
        foreach (var (name, x, y) in spots)
        {
            var (dx, dy) = layout.ToDevice(x + 4, y + 4);
            var at = new Vector2((float)dx, (float)dy);
            GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at }, true);
            require(hovered() == name, $"[{tag}] the pointer at {at} lights {name}, got {hovered() ?? "none"}");
        }
        var side = new Vector2(Math.Max(1, layout.Zone.X / 2), layout.Zone.Y + layout.Zone.Height / 2);
        GetViewport().PushInput(new InputEventMouseMotion { Position = side, GlobalPosition = side }, true);
        require(hovered() is null, $"[{tag}] the pointer on the black lights no button, got {hovered()}");
    }

    /// <summary>
    /// ARC-UI-2924: the creation editor and the opening shop in the column layout, called from the new-character smoke while the screen is open: at each size of the menu pass the 800 × 600 screen is the fitted plate
    /// (the place and scale of <paramref name="plate"/>, the 800 × 400 body at <paramref name="body"/>), black beside it, and the buttons are hit where the plan draws them. The layout options, the HD option and the window's size
    /// are put back at the end (the screen is open the whole time, so the views place themselves at each size). Opt-in: ARC_AREA_MENU_COLUMN=1.
    /// </summary>
    private async Task TwoStripScreenColumnForSmoke(string name, Func<(Vector2 Position, float Scale)> plate, Func<Vector2> body, Func<string?> hovered, IReadOnlyList<(string Name, int X, int Y)> spots,
        Action<bool, string> require, Func<int, Task> frames, Func<KitWindowScreenView>? kitView = null)
    {
        var panel = _mainMenuPanel!;
        var window = GetWindow();
        var (savedMode, savedAspect, savedSize, savedFactor) = (window.ContentScaleMode, window.ContentScaleAspect, window.ContentScaleSize, window.ContentScaleFactor);
        var (savedHd, savedSuspended) = (_gameSettings.HdInterface, SteamwovenHud.Suspended);
        var savedOptions = SteamwovenHud.Options;
        var capture = System.Environment.GetEnvironmentVariable("ARC_AREA_MENU_CAPTURE") is { Length: > 0 } path ? System.IO.Path.ChangeExtension(path, null) : null;
        string? syntheticKit = null;
        var cases = 0;
        var kitCases = 0;
        try
        {
            _gameSettings = _gameSettings with { HdInterface = true };
            SteamwovenHud.Suspended = false;
            SyncInterfaceHd();
            window.ContentScaleMode = Window.ContentScaleModeEnum.Viewport;
            window.ContentScaleAspect = Window.ContentScaleAspectEnum.Ignore;
            window.ContentScaleFactor = 1;
            var options = SteamwovenLayoutOptions.ColumnOriginal;
            SteamwovenHud.Options = options;
            if (System.Environment.GetEnvironmentVariable("ARC_STEAMWOVEN_KIT_SYNTHETIC") == "1")
            {
                syntheticKit = System.IO.Directory.CreateTempSubdirectory("arc-steamwoven-kit-menu-").FullName;
                foreach (var step in ColumnMenuSizes().Select(size => SteamwovenColumnMenu.Plan(size.X, size.Y, options)!.Layout.Step).Distinct()) WriteSyntheticKitSet(syntheticKit, step);
                SteamwovenKitStore.UseRoot(syntheticKit);
            }
            foreach (var size in ColumnMenuSizes())
            {
                window.ContentScaleSize = size;
                for (long until = 0; (Vector2I)window.GetVisibleRect().Size != size && SmokeWaiting(ref until);) await frames(1);
                require((Vector2I)window.GetVisibleRect().Size == size, $"the viewport is {size}, got {window.GetVisibleRect().Size}");
                await frames(4);
                var tag = $"{name}-{size.X}x{size.Y}";
                var plan = SteamwovenColumnMenu.Plan(size.X, size.Y, options);
                require(plan is not null && AreaGameBarPanel.ColumnMenuPlan(window.GetVisibleRect().Size) == plan, $"[{tag}] the screen is laid out by the column plan");
                var layout = plan!;
                await CheckColumnCaseAsync(tag, layout, panel.ColumnSidesForSelfTest().Sides, plate(), null, frames, require);
                // The 800 × 400 body (the editor's sheet, the shop's barter window) starts at the screen's (0, 41), on the plate.
                var (bx, by) = layout.ToDevice(0, AreaShopArtLayout.Window.Y);
                require(Math.Abs(body().X - bx) <= 1.01 && Math.Abs(body().Y - by) <= 1.01, $"[{tag}] the body stands at ({bx:F1}, {by:F1}), got {body()}");
                CheckTwoStripHits(tag, layout, spots, hovered, require);
                // ARC-UI-3041: with the synthetic kit the editor and the shop draw their two strips and their window's kit background.
                if (syntheticKit is not null && kitView is not null) { await CheckKitWindowScreenAsync(tag, layout, kitView(), kitCases == 0, syntheticKit, frames, require); kitCases++; }
                // ARC-UI-4995: the creation editor's four sheet pages are read for the centring measure, like the play screen's sheet (window names creation-skills, -tech, -spells, -schemes).
                if (BigButtonsOn && name == "editor") await CaptureStripButtonSeatAsync(size, panel._shopArt, frames, require);
                if (name == "shop") await MeasureRoundCentresAsync("shop", size, frames, require);
                if ((CentringFolder is not null || RoundCentresFolder is not null) && name == "editor" && _editorPanel is { } centringEditor)
                {
                    foreach (var (page, window4) in new[] { (AreaSheetTab.Skills, "creation-skills"), (AreaSheetTab.Tech, "creation-tech"), (AreaSheetTab.Spells, "creation-spells"), (AreaSheetTab.Schemes, "creation-schemes") })
                    {
                        centringEditor.SelectTabForSelfTest(page);
                        await frames(4);
                        await DumpKitCentringAsync(window4, size, layout.Layout.Step, centringEditor._artView!.QueueRedraw,
                            () => { if (syntheticKit is null) SteamwovenKitStore.ClearOverride(); else SteamwovenKitStore.UseRoot(syntheticKit); }, frames, require);
                    }
                    centringEditor.SelectTabForSelfTest(AreaSheetTab.Skills);
                    await frames(3);
                }
                if (capture is not null)
                {
                    await frames(2);
                    using var image = GetViewport().GetTexture().GetImage();
                    require(image.SavePng($"{capture}-column-{tag}.png") == Error.Ok, "the capture saved: " + tag);
                    // ARC-UI-3182: the editor's other three pages too (the first capture is the skills page).
                    if (name == "editor" && _editorPanel is { } editorPanel)
                    {
                        foreach (var page in new[] { AreaSheetTab.Tech, AreaSheetTab.Spells, AreaSheetTab.Schemes })
                        {
                            editorPanel.SelectTabForSelfTest(page);
                            await frames(4);
                            using var pageImage = GetViewport().GetTexture().GetImage();
                            require(pageImage.SavePng($"{capture}-column-{tag}-{page.ToString().ToLowerInvariant()}.png") == Error.Ok, $"the {page} page capture saved: {tag}");
                        }
                        editorPanel.SelectTabForSelfTest(AreaSheetTab.Skills);
                        await frames(3);
                        await CaptureEditorTabStatesAsync(capture, tag, editorPanel, frames, require);
                    }
                }
                cases++;
            }
            GD.Print($"ARC-UI-2924 native-smoke {name} column PASS cases={cases}");
            if (syntheticKit is not null && kitView is not null) GD.Print($"ARC-UI-3041 native-smoke {name} kit PASS cases={kitCases}");
        }
        finally
        {
            if (syntheticKit is not null)
            {
                SteamwovenKitStore.ClearOverride();
                try { System.IO.Directory.Delete(syntheticKit, true); } catch (Exception exception) when (exception is System.IO.IOException or UnauthorizedAccessException) { GD.Print("ARC-UI-2461 synthetic kit not removed: " + syntheticKit); }
            }
            window.ContentScaleMode = savedMode; window.ContentScaleAspect = savedAspect; window.ContentScaleSize = savedSize; window.ContentScaleFactor = savedFactor;
            SteamwovenHud.Options = savedOptions;
            _gameSettings = _gameSettings with { HdInterface = savedHd };
            SyncInterfaceHd();
            SteamwovenHud.Suspended = savedSuspended;
            await frames(4);
        }
    }

    /// <summary>
    /// ARC-UI-3182: the round buttons of the editor's pages (the four skill groups, the eight disciplines) and the schematics tab, in each look, for the centring measure of a composite (local, never in git): a click selects tab k (its pressed face) and the pointer
    /// then rests on tab k + 1 (its hover face), the others lie idle. Saves PREFIX-column-TAG-state-PAGE-k.png and PREFIX-column-TAG-states.json (the device position of each page's origin and of each button's art rectangle).
    /// </summary>
    private async Task CaptureEditorTabStatesAsync(string capture, string tag, AreaCharacterSheetPanel editor, Func<int, Task> frames, Action<bool, string> require)
    {
        var view = editor._artView!;
        var entries = new List<string>();
        async Task Tap(Vector2 at)
        {
            foreach (var down in new[] { true, false })
                GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = down, Position = at, GlobalPosition = at, ButtonMask = down ? MouseButtonMask.Left : 0 }, true);
            await frames(2);
        }
        async Task Move(Vector2 at) { GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at }, true); await frames(2); }
        void Save(string file) { using var image = GetViewport().GetTexture().GetImage(); require(image.SavePng($"{capture}-column-{tag}-{file}.png") == Error.Ok, "state capture saved: " + file); }
        string Rect(int art, (int X, int Y) place, Func<double, double, Vector2> point) { var at = point(place.X, place.Y); var part = AreaKitRoundParts.Of(art)!.Value; return $"{{\"art\":{art},\"x\":{at.X:F3},\"y\":{at.Y:F3},\"w\":{part.Width},\"h\":{part.Height}}}"; }
        foreach (var (tab, name, arts, places) in new (AreaSheetTab, string, int[], (int X, int Y)[])[]
        {
            (AreaSheetTab.Skills, "skills", [.. Enumerable.Range(AreaCharacterSheetPagesLayout.GroupTabArtBase, AreaCharacterSheetPagesLayout.Groups)], [.. Enumerable.Range(0, AreaCharacterSheetPagesLayout.Groups).Select(AreaCharacterSheetPagesLayout.GroupTab)]),
            (AreaSheetTab.Tech, "tech", [.. Enumerable.Range(AreaCharacterSheetPagesLayout.DisciplineArtBase, AreaCharacterSheetPagesLayout.Disciplines)], [.. Enumerable.Range(0, AreaCharacterSheetPagesLayout.Disciplines).Select(AreaCharacterSheetPagesLayout.DisciplineTab)]),
        })
        {
            editor.SelectTabForSelfTest(tab);
            await frames(3);
            Vector2 Centre(int k) { var part = AreaKitRoundParts.Of(arts[k])!.Value; return view.Pages.PointForSelfTest(places[k].X + part.Cx, places[k].Y + part.Cy); }
            for (var k = 0; k < arts.Length; k++)
            {
                await Move(Centre(k)); await Tap(Centre(k));
                await Move(Centre((k + 1) % arts.Length));
                Save($"state-{name}-{k}");
                var origin = view.Pages.PointForSelfTest(0, 0);
                entries.Add($"{{\"file\":\"state-{name}-{k}\",\"page\":\"{name}\",\"pressed\":{k},\"hover\":{(k + 1) % arts.Length},\"origin\":[{origin.X:F3},{origin.Y:F3}],\"rects\":[{string.Join(",", arts.Select((art, i) => Rect(art, places[i], view.Pages.PointForSelfTest)))}]}}");
            }
        }
        // The schematics tab: at rest (skills page), hovered (skills page) and shown (schemes page, its pressed face).
        var schemes = AreaCharacterSheetArtLayout.Tab(AreaSheetTab.Schemes);
        var tabAt = view.PointForSelfTest(schemes.X + 16, schemes.Y + 16);
        editor.SelectTabForSelfTest(AreaSheetTab.Skills); await frames(3);
        await Move(new Vector2(tabAt.X, tabAt.Y + 400)); Save("state-568-idle");
        await Move(tabAt); Save("state-568-hover");
        editor.SelectTabForSelfTest(AreaSheetTab.Schemes); await frames(3);
        await Move(new Vector2(tabAt.X, tabAt.Y + 400)); Save("state-568-pressed");
        var schemesAt = view.PointForSelfTest(schemes.X, schemes.Y);
        entries.Add($"{{\"file\":\"state-568\",\"page\":\"568\",\"rect568\":[{schemesAt.X:F3},{schemesAt.Y:F3}]}}");
        editor.SelectTabForSelfTest(AreaSheetTab.Skills); await frames(3);
        System.IO.File.WriteAllText($"{capture}-column-{tag}-states.json", "[" + string.Join(",\n", entries) + "]");
    }

    /// <summary>ARC-UI-2924: the shop strips' buttons (Accept and Back) as hit spots, for the opening shop and for the editor, which shares them.</summary>
    private static (string Name, int X, int Y)[] ShopStripSpots() =>
        [.. Enum.GetValues<AreaShopArtButton>().Select(button => (button.ToString(), AreaShopArtLayout.Button(button).X, AreaShopArtLayout.Button(button).Y))];

    // Back to the main window after a screen the smoke opened through the main menu's buttons.
    private void ReopenMainForColumnSmoke()
    {
        if (MainMenuOpen) EndMainMenu("column smoke");
        OpenMainMenu(MainMenuTexts(_arguments ?? _launchArguments!));
    }
}
