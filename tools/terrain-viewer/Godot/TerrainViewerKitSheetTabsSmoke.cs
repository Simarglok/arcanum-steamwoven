using Arcanum.Presentation;
using Arcanum.Presentation.Steamwoven;
using Arcanum.TerrainViewer.Core;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>The sheet tab ring of the synthetic kit: open to this radius and closed to the outer one, in original units (the dome's square of 39 ends at 19.5).</summary>
    private const float SheetTabRingInner = 20, SheetTabRingOuter = 24;

    /// <summary>ARC-UI-4560: the synthetic kit's colour of a part of the three sheet tabs, one for each kind of layer; null: no part of them.</summary>
    private static Color? SheetTabPartColour(string id)
    {
        if (id == SteamwovenKitTable.SheetTabRing) return KitRing;
        foreach (var name in SteamwovenKitTable.SheetTabs.Values)
        {
            var layers = SteamwovenKitTable.SheetButtonLayers(name);
            if (id == layers.Plate) return KitFace;
            if (id == layers.Glyph) return KitGlyph;
            if (id == layers.Hover) return KitFaceHover;
            if (id == layers.Pressed) return KitFacePressed;
        }
        return null;
    }

    /// <summary>ARC-UI-4560: paints the parts of a sheet tab that are not flat, so that every layer keeps pixels of its own: an overlay leaves the middle, where the symbol stands, free; the ring is open. False: a flat part.</summary>
    private static bool FillSheetTabPart(Image image, string id, Color colour)
    {
        var (width, height) = (image.GetWidth(), image.GetHeight());
        if (id == SteamwovenKitTable.SheetTabRing)
        {
            image.Fill(new Color(0, 0, 0, 0));
            var centre = new Vector2((float)SteamwovenKitTable.SheetTabRingOpeningX / SteamwovenKitTable.MasterOf(SteamwovenKitTable.SheetTabRingWidth), (float)SteamwovenKitTable.SheetTabRingOpeningY / SteamwovenKitTable.MasterOf(SteamwovenKitTable.SheetTabRingHeight));
            for (var y = 0; y < height; y++)
                for (var x = 0; x < width; x++)
                {
                    var units = new Vector2(((x + 0.5f) / width - centre.X) * SteamwovenKitTable.SheetTabRingWidth, ((y + 0.5f) / height - centre.Y) * SteamwovenKitTable.SheetTabRingHeight);
                    if (units.Length() is >= SheetTabRingInner and <= SheetTabRingOuter) image.SetPixel(x, y, colour);
                }
            return true;
        }
        if (!id.EndsWith("_hover", StringComparison.Ordinal) && !id.EndsWith("_pressed", StringComparison.Ordinal)) return false;
        image.Fill(colour);
        image.FillRect(new Rect2I(width / 4, height / 4, width / 2, height / 2), new Color(0, 0, 0, 0));
        return true;
    }

    /// <summary>
    /// ARC-UI-4560: the three tabs of the open sheet's pages (arts 34, 35, 36), each idle, hovered and pressed, over a kit that holds their parts: a redraw in the state lays the tab's kit face, symbol, overlay and ring and not the pack's
    /// frame (<see cref="SheetTabLook"/>), and with the synthetic kit the pixels of each layer are its own colour. The schematics page is shown meanwhile, so none of the three has the shown page's pressed look; the state is given to the view
    /// itself with the engine's pointer parked (ARC-DEV-3749). <paramref name="shown"/> runs while the state stands (the look captures).
    /// </summary>
    private async Task CheckKitSheetTabStatesAsync(string tag, AreaCharacterSheetArtView sheet, Func<int, Task> frames, Action<bool, string> require, Func<int, SheetTabState, Task>? shown = null)
    {
        void Move(Vector2 at) => sheet._GuiInput(new InputEventMouseMotion { Position = at, GlobalPosition = at });
        void Button(Vector2 at, bool pressed) => sheet._GuiInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = pressed, Position = at, GlobalPosition = at, ButtonMask = pressed ? MouseButtonMask.Left : 0 });
        require(sheet.Tab == AreaSheetTab.Schemes, $"[{tag}] the schematics page is shown while the other tabs are looked at");
        var beside = new Vector2(300, 200);
        foreach (var art in SteamwovenKitTable.SheetTabs.Keys.Order())
        {
            var (x, y) = SteamwovenKitTable.SheetTabDome(SteamwovenKitTable.SheetTabRingOf(art)!.Value);
            var dome = new Vector2((float)x, (float)y);
            foreach (var state in Enum.GetValues<SheetTabState>())
            {
                Move(state == SheetTabState.Idle ? beside : dome);
                if (state == SheetTabState.Pressed) Button(dome, true);
                (int?, int?) pointer = state switch { SheetTabState.Idle => (null, null), SheetTabState.Hover => (art, null), _ => (art, art) };
                var what = $"[{tag}] the {SteamwovenKitTable.SheetTabs[art]} tab ({art}), {state.ToString().ToLowerInvariant()},";
                require(sheet.PointerArtsForSelfTest() == pointer, $"{what} has the pointer of its state (got {sheet.PointerArtsForSelfTest()})");
                AreaKitFixturesProbes.ResetForSelfTest();
                sheet.QueueRedraw();
                await frames(3);
                var fault = SheetTabLook.Fault(art, state, sheet.KitTabsForSelfTest(), AreaKitFixturesProbes.DrawnForSelfTest(), AreaKitFixturesProbes.PlacesForSelfTest(SteamwovenKitTable.SheetTabRing).Count);
                require(fault is null, $"{what} is drawn from the kit: {fault}");
                if (!KitLookCapture && System.Environment.GetEnvironmentVariable("ARC_STEAMWOVEN_KIT_FIXTURES") is not { Length: > 0 })
                {
                    using var shot = GetViewport().GetTexture().GetImage();
                    var ratio = new Vector2(shot.GetWidth(), shot.GetHeight()) / GetViewport().GetVisibleRect().Size;
                    // The symbol fills the middle half of the dome's 39 units, the ring stands outside them.
                    foreach (var (layer, off, colour) in new[] { ("symbol", 0f, KitGlyph), ("face", 14f, state switch { SheetTabState.Hover => KitFaceHover, SheetTabState.Pressed => KitFacePressed, _ => KitFace }), ("ring", (SheetTabRingInner + SheetTabRingOuter) / 2, KitRing) })
                    {
                        var at = sheet.GetGlobalTransformWithCanvas() * (dome + new Vector2(off, 0)) * ratio;
                        var pixel = shot.GetPixel(Math.Clamp((int)at.X, 0, shot.GetWidth() - 1), Math.Clamp((int)at.Y, 0, shot.GetHeight() - 1));
                        require(Near(pixel, colour), $"{what} shows the kit part's colour on its {layer} (got {pixel}, expected {colour})");
                    }
                }
                if (shown is not null) await shown(art, state);
            }
            Move(beside);
            Button(beside, false);
            // ARC-UI-5430: a tab shows its page on the press, so the schematics page is shown again for the next one.
            _sheetPanel!.SelectTabForSelfTest(AreaSheetTab.Schemes);
        }
    }

    /// <summary>
    /// ARC-UI-4561: under a content-scale stretch of 5/6 (the game's own modes have none) the ring part of each sheet tab still has its corner on a whole device pixel and its opening on the dome's middle. The device place is worked out
    /// here from the engine's transforms, not from the view's own. It returns how far from a whole pixel a ring laid by the view's global transform alone would stand, which must be visible, or the check would prove nothing.
    /// </summary>
    private async Task<double> CheckSheetTabRingsUnderStretchAsync(string root, IEnumerable<string> others, SteamwovenStep written, Func<int, Task> frames, Action<bool, string> require)
    {
        var window = GetWindow();
        var saved = (window.ContentScaleMode, window.ContentScaleAspect, window.ContentScaleSize, window.ContentScaleFactor);
        var native = (Vector2I)window.GetVisibleRect().Size;
        var size = native * 6 / 5;
        try
        {
            var plan = SteamwovenHud.Plan(size.X, size.Y, SteamwovenLayoutOptions.ColumnFitted);
            require(plan is not null, $"[stretch] the layout supports the window {size}");
            if (plan!.Layout.Step != written) WriteSyntheticKitSet(root, plan.Layout.Step, [.. others]);
            (window.ContentScaleMode, window.ContentScaleAspect, window.ContentScaleSize, window.ContentScaleFactor) = (Window.ContentScaleModeEnum.CanvasItems, Window.ContentScaleAspectEnum.Ignore, size, 1);
            for (long until = 0; (Vector2I)window.GetVisibleRect().Size != size && SmokeWaiting(ref until);) await frames(1);
            require((Vector2I)window.GetVisibleRect().Size == size, $"[stretch] the viewport is {size}, got {window.GetVisibleRect().Size}");
            _gameBarPanel!.Relayout();
            await frames(3);
            var sheet = _sheetPanel!._artView!;
            AreaKitFixturesProbes.ResetForSelfTest();
            sheet.QueueRedraw();
            await frames(3);
            var stretch = GetViewport().GetStretchTransform();
            require(Math.Abs(stretch.Scale.X - 5 / 6f) < 1e-4f, $"[stretch] the viewport is stretched by 5/6 (got {stretch.Scale})");
            var toDevice = stretch * sheet.GetCanvasTransform();
            var (corner, unit) = (toDevice * sheet.GetGlobalTransform().Origin.Round(), (stretch * sheet.GetGlobalTransformWithCanvas()).Scale);
            require(Math.Abs(sheet.DeviceScale() - unit.X) < 1e-4f, $"[stretch] the sheet's device scale is {unit.X} (got {sheet.DeviceScale()})");
            var rings = AreaKitFixturesProbes.PlacesForSelfTest(SteamwovenKitTable.SheetTabRing).OrderBy(place => place.Position.X).ToArray();
            require(rings.Length == SteamwovenKitTable.SheetTabRings.Count, $"[stretch] every tab's ring is drawn (got {rings.Length})");
            var opening = new Vector2((float)(SteamwovenKitTable.SheetTabRingOpeningX / SteamwovenKitTable.MasterOf(SteamwovenKitTable.SheetTabRingWidth)), (float)(SteamwovenKitTable.SheetTabRingOpeningY / SteamwovenKitTable.MasterOf(SteamwovenKitTable.SheetTabRingHeight)));
            static double Off(Vector2 at) => Math.Max(Math.Abs(at.X - MathF.Round(at.X)), Math.Abs(at.Y - MathF.Round(at.Y)));
            var globalOff = 0.0;
            for (var k = 0; k < rings.Length; k++)
            {
                var at = corner + rings[k].Position * unit;
                require(Off(at) < 0.01, $"[stretch] ring {k}'s corner is on a whole device pixel (got {at})");
                var ring = SteamwovenKitTable.SheetTabRings[k];
                var (domeX, domeY) = SteamwovenKitTable.SheetTabDome(ring);
                var miss = corner + (rings[k].Position + opening * rings[k].Size) * unit - (corner + new Vector2((float)domeX, (float)domeY) * unit);
                require(miss.Length() < 0.01f, $"[stretch] ring {k}'s opening is on the dome's middle (off by {miss} px)");
                var global = sheet.GetGlobalTransform();
                var place = SteamwovenKitTable.SheetTabPlace(ring, global.Scale.X, (MathF.Round(global.Origin.X), MathF.Round(global.Origin.Y)));
                globalOff = Math.Max(globalOff, Off(corner + new Vector2((float)place.RingX, (float)place.RingY) * unit));
            }
            require(globalOff > 0.1, $"[stretch] a ring laid by the global transform alone stands off the device grid here (got {globalOff:F3} px)");
            return globalOff;
        }
        finally
        {
            (window.ContentScaleMode, window.ContentScaleAspect, window.ContentScaleSize, window.ContentScaleFactor) = saved;
            for (long until = 0; (Vector2I)window.GetVisibleRect().Size != native && SmokeWaiting(ref until);) await frames(1);
            _gameBarPanel?.Relayout();
            await frames(3);
        }
    }

    /// <summary>
    /// ARC-UI-4560 native observation, the stage "sheet-tabs" (only when named, --hero): the look of the three sheet tabs in every state, in every `core` run without an HD pack or a real kit. The HD option is turned on over a synthetic kit that
    /// holds the character window's parts alone; <see cref="CheckKitSheetTabStatesAsync"/> passes each tab in each state, and over a set without one symbol, where the pack's frames stand, the same judgement faults every one of them.
    /// </summary>
    private async Task RunAreaSheetTabsSmokeAsync()
    {
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-UI-4560 sheet-tabs smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_SHEET_TABS_SMOKE_FAILED");
        }
        Require(_areaSession is not null, "the stage needs --hero and an area session");
        async Task Frames(int count)
        {
            for (var i = 0; i < count; i++)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            }
        }
        var (savedHd, savedSuspended, savedOptions, savedBar) = (_gameSettings.HdInterface, SteamwovenHud.Suspended, SteamwovenHud.Options, _gameBarForSelfTest);
        var (simulatedFocus, focused, hudWasShown) = (_worldFocusSimulationForSelfTest, _worldFocused, _hud?.Visible ?? false);
        var root = System.IO.Directory.CreateTempSubdirectory("arc-sheet-tabs-kit-").FullName;
        var lackingRoot = System.IO.Directory.CreateTempSubdirectory("arc-sheet-tabs-kit-lacking-").FullName;
        try
        {
            _worldFocusSimulationForSelfTest = true; _worldFocused = true;
            _gameBarForSelfTest = true;  // the kit's window backgrounds lie in the bars' panel, which an automated run shows only on request
            await Frames(3);
            Require(_gameBarPanel is { Visible: true }, "the bars are shown");
            if (_hud is not null) _hud.Visible = false;
            var size = (Vector2I)GetViewport().GetVisibleRect().Size;
            var plan = SteamwovenHud.Plan(size.X, size.Y, SteamwovenLayoutOptions.ColumnFitted);
            Require(plan is not null, $"the layout supports the window {size}");
            var step = plan!.Layout.Step;
            // The character window is the kit's whole or not at all, so its background and every part of it, and nothing else of the kit.
            string[] parts = ["backdrop.char_maint", .. SteamwovenKitTable.PartsOf(SteamwovenKitWindow.Character)];
            string[] others = [.. SyntheticKitParts.Select(part => part.Id).Except(parts)];
            WriteSyntheticKitSet(root, step, others);
            WriteSyntheticKitSet(lackingRoot, step, [.. others, SteamwovenKitTable.SheetButtonLayers(SteamwovenKitTable.SheetTabs[35]).Glyph]);
            _gameSettings = _gameSettings with { HdInterface = true };
            SteamwovenHud.Suspended = false;
            SteamwovenHud.Options = SteamwovenLayoutOptions.ColumnFitted;
            SteamwovenKitStore.UseRoot(root);
            SyncInterfaceHd();
            await Frames(2);
            _gameBarPanel!.Relayout();
            if (SheetOpen) EndSheet();
            OpenSheet();
            await Frames(4);
            Require(SheetOpen && _sheetPanel is { ArtMode: true }, "the sheet opened in the original's look: " + _sheetStatus);
            _sheetPanel!.SelectTabForSelfTest(AreaSheetTab.Schemes);
            await Frames(2);
            var sheet = _sheetPanel!._artView!;
            GetViewport().PushInput(new InputEventMouseMotion { Position = Vector2.One, GlobalPosition = Vector2.One }, true);
            await CheckKitSheetTabStatesAsync($"{size.X}x{size.Y}", sheet, Frames, Require);
            var globalOff = await CheckSheetTabRingsUnderStretchAsync(root, others, step, Frames, Require);

            // The control: the same tabs over a set that lacks a part are the pack's frames, and every state of every one is a fault.
            SteamwovenKitStore.UseRoot(lackingRoot);
            _gameBarPanel.Relayout();
            await Frames(3);
            var faults = new List<string>();
            await CheckKitSheetTabStatesAsync("control", sheet, Frames, (ok, why) => { if (!ok) faults.Add(why); });
            var fallbacks = faults.Count(why => why.Contains("pack's frame", StringComparison.Ordinal));
            Require(fallbacks == SteamwovenKitTable.SheetTabs.Count * Enum.GetValues<SheetTabState>().Length, $"over a set without a symbol every state of every tab is found to be the pack's frame (got {fallbacks}): " + string.Join("; ", faults));
            GD.Print("ARC-UI-4560 native-smoke sheet-tabs PASS " + System.Text.Json.JsonSerializer.Serialize(new { Tabs = SteamwovenKitTable.SheetTabs.Count, States = Enum.GetValues<SheetTabState>().Length, Window = $"{size.X}x{size.Y}", Step = step.ToString(), StretchedGlobalOffPx = Math.Round(globalOff, 3) }));
        }
        finally
        {
            if (SheetOpen) EndSheet();
            SteamwovenKitStore.ClearOverride();
            (SteamwovenHud.Suspended, SteamwovenHud.Options) = (savedSuspended, savedOptions);
            _gameSettings = _gameSettings with { HdInterface = savedHd };
            SyncInterfaceHd();
            _gameBarPanel?.Relayout();
            await Frames(2);
            _gameBarForSelfTest = savedBar;
            if (_hud is not null) _hud.Visible = hudWasShown;
            _worldFocusSimulationForSelfTest = simulatedFocus; _worldFocused = focused;
            foreach (var folder in new[] { root, lackingRoot })
                try { System.IO.Directory.Delete(folder, true); } catch (Exception exception) when (exception is System.IO.IOException or UnauthorizedAccessException) { GD.Print("ARC-UI-4560 synthetic kit not removed: " + folder); }
        }
    }
}
