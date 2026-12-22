using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // Native observation (ARC-DEV-3389, ARC_AREA_MAP_SMOKE_ONLY=report): through the production key route Ctrl+F shows the overlay and
    // hides it again, a held Ctrl+F does not flicker it, over the open logbook it toggles and a bare F does not, the shown panel reports
    // numbers, takes no pointer, stays inside the window and records nothing in the session. In a window run on a macOS with the
    // metalperftrace tool the cycle goes through the Metal HUD too.
    private async Task RunAreaPerfOverlaySmokeAsync()
    {
        static void Require(bool value, string why) { if (value) return; GD.Print("ARC-DEV-3389 perf overlay smoke FAIL: " + why); throw new InvalidOperationException("ARC-DEV-3389 perf overlay smoke: " + why); }
        if (_areaSession is null) { GD.Print("ARC-DEV-3389 native-smoke perf-overlay NONE (no game session)"); return; }
        var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused;
        _worldFocusSimulationForSelfTest = true;
        var panelPutAway = false; var simulatedBars = _gameBarForSelfTest;
        var startMode = _perfMode; var metalHud = _metalHud is not null;
        try
        {
            _worldFocused = true;
            if (WorldModal && PaletteOpen) ToggleWorldSettings();
            Require(!WorldModal && _perfMeter is null, "the panel is hidden at the start and no window is open: " + BugReportWindows());
            Require(metalHud == (DisplayServer.GetName() != "headless" && OperatingSystem.IsMacOS() && System.IO.File.Exists(PerfOverlayCycle.HudTool)),
                "a window run on a Mac with the tool offers the HUD");
            void Send(bool pressed, bool ctrl, bool echo = false)
                => InputWorld(new InputEventKey { Keycode = Key.F, PhysicalKeycode = Key.F, CtrlPressed = ctrl, Pressed = pressed, Echo = echo });
            void Chord() { Send(true, ctrl: true); Send(false, ctrl: true); }
            async Task Frames(int count)
            {
                for (var i = 0; i < count; i++)
                {
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    if (DisplayServer.GetName() != "headless") await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                }
            }
            // ARC_PERF_OVERLAY_CAPTURE: a folder for pictures of the game before and with the overlay.
            var capture = System.Environment.GetEnvironmentVariable("ARC_PERF_OVERLAY_CAPTURE");
            async Task Shot(string name)
            {
                if (string.IsNullOrEmpty(capture) || DisplayServer.GetName() == "headless") return;
                await Frames(2);
                System.IO.Directory.CreateDirectory(capture);
                GetViewport().GetTexture().GetImage()?.SavePng(System.IO.Path.Combine(capture, name + ".png"));
            }
            // The HUD is drawn by the system over the window, so only a capture of the window itself shows it. The window is raised
            // for it: a covered window presents no frames.
            // Returns the file it saved (null when no capture is asked for).
            async Task<string?> WindowShot(string name)
            {
                if (string.IsNullOrEmpty(capture) || !metalHud) return null;
                DisplayServer.WindowSetFlag(DisplayServer.WindowFlags.AlwaysOnTop, true);
                try
                {
                    // By the clock, not by frames: the HUD of a running process comes up a moment after the request.
                    var settled = Time.GetTicksMsec() + 3000;
                    while (Time.GetTicksMsec() < settled) await Frames(1);
                    var number = MetalHudSwitchProbes.WindowNumberForSelfTest(DisplayServer.WindowGetNativeHandle(DisplayServer.HandleType.WindowHandle));
                    System.IO.Directory.CreateDirectory(capture);
                    var file = System.IO.Path.Combine(capture, name + ".png");
                    // A stale file of an earlier run must not stand in for a capture that failed.
                    System.IO.File.Delete(file);
                    using var shot = System.Diagnostics.Process.Start("/usr/sbin/screencapture", ["-x", "-o", $"-l{number}", file]);
                    Require(shot.WaitForExit(10000) && shot.ExitCode == 0 && System.IO.File.Exists(file), $"the window capture {name} was saved");
                    return file;
                }
                finally { DisplayServer.WindowSetFlag(DisplayServer.WindowFlags.AlwaysOnTop, false); }
            }
            // For the pictures: the interface bars on and the automated run's diagnostic panel put away, as in a player's game.
            if (!string.IsNullOrEmpty(capture))
            {
                _gameBarForSelfTest = true;
                if (_hud is { PanelShown: true }) { _hud.TogglePanel(); panelPutAway = true; }
                await Frames(30);
                GD.Print($"ARC-DEV-3389 perf overlay capture bars={GameBarActive} diagnostic={_hud?.PanelShown}");
            }
            // A start with MTL_HUD_ENABLED=1 already shows the HUD: its picture first, then everything off for the cycle.
            if (_perfMode == PerfOverlayMode.MetalHud) await WindowShot("window-start");
            if (_perfMode != PerfOverlayMode.Off) ShowPerf(PerfOverlayMode.Off);
            await Frames(3);
            await Shot("before");
            var offShot = await WindowShot("window-off");
            var revision = _areaSession.Version.Revision;
            Chord();
            Require(_perfMeter is not null && _perfPanel is { IsShown: true }, "Ctrl+F showed the overlay");
            Require(_areaSession.Version.Revision == revision, "the chord records nothing in the session");
            Require(!WorldModal && !FateOpen, "Ctrl+F opened no window of the game");
            Require(_perfMode == PerfOverlayMode.Overlay, "the first step of the cycle is the panel");
            // Past two refreshes (each 500 ms) so the rates have two samples.
            var until = Time.GetTicksMsec() + 1600;
            while (Time.GetTicksMsec() < until) await Frames(1);
            var panel = _perfPanel!;
            var text = panel.TextForSelfTest();
            Require(text.StartsWith("FPS ", StringComparison.Ordinal) && !text.StartsWith("FPS ...", StringComparison.Ordinal)
                && !text.Contains("frame ms   avg n/a", StringComparison.Ordinal) && !text.Contains("alloc n/a", StringComparison.Ordinal)
                && !text.Contains("resident n/a", StringComparison.Ordinal), "the overlay reports numbers: " + text.Replace('\n', '|'));
            Require(panel.TakesNoPointerForSelfTest(), "the overlay takes no click");
            var rect = panel.RectForSelfTest(); var visible = GetViewport().GetVisibleRect();
            Require(visible.Encloses(rect), $"the overlay lies inside the window: {rect} in {visible}");
            Require(rect.Position.Y >= AreaGameBarPanel.TopInset, $"the overlay stays below the top bar: {rect} inset {AreaGameBarPanel.TopInset}");
            await Shot("shown");
            // A held chord steps once: its echoes and release are the overlay's.
            var afterPanel = metalHud ? PerfOverlayMode.MetalHud : PerfOverlayMode.Off;
            Send(true, ctrl: true); Send(true, ctrl: true, echo: true); Send(true, ctrl: true, echo: true); Send(false, ctrl: false);
            Require(_perfMode == afterPanel && _perfMeter is null && !panel.IsShown, "a held Ctrl+F left the panel by one step");
            Require(_metalHudProblem is null, "the HUD was asked for without a refusal: " + _metalHudProblem);
            if (metalHud)
            {
                var hudShot = await WindowShot("window-hud");
                // ARC-DEV-5334: a load the tool accepted (exit 0) is no proof that the HUD is on screen; the capture must differ from the one without it.
                if (offShot is not null && hudShot is not null)
                {
                    // Decoded pixels, not file bytes: the same picture may be encoded with other metadata.
                    var off = Image.LoadFromFile(offShot); var hud = Image.LoadFromFile(hudShot);
                    Require(off is not null && hud is not null, "both window captures decode");
                    Require(off!.GetSize() != hud!.GetSize() || !off.GetData().AsSpan().SequenceEqual(hud.GetData()),
                        "the window capture with the HUD differs in pixels from the one without it (the HUD may not be on screen)");
                }
                // ARC-DEV-3412: a resize of the window moves the HUD again (the frame loop places it for the new size).
                if (DisplayServer.WindowGetMode() == DisplayServer.WindowMode.Windowed)
                {
                    var size = DisplayServer.WindowGetSize();
                    var smaller = new Vector2I(Math.Max(640, size.X * 3 / 4), Math.Max(480, size.Y * 3 / 4));
                    try
                    {
                        DisplayServer.WindowSetSize(smaller);
                        await Frames(10);
                        var now = DisplayServer.WindowGetSize();
                        Require(now != size && _metalHudPlace.Window == now, $"the HUD was placed again for the resized window: was {size}, now {now}, placed {_metalHudPlace.Window}");
                        await WindowShot("window-hud-resized");
                    }
                    finally { DisplayServer.WindowSetSize(size); }
                    await Frames(10);
                    Require(DisplayServer.WindowGetSize() == size && _metalHudPlace.Window == size, $"the HUD was placed again for the restored window: {DisplayServer.WindowGetSize()} placed {_metalHudPlace.Window}");
                }
                Chord();
                Require(_perfMode == PerfOverlayMode.Off && _perfMeter is null && !panel.IsShown, "Ctrl+F on the HUD turns everything off");
            }
            Chord(); Require(panel.IsShown, "Ctrl+F shows the panel again");
            ShowPerf(PerfOverlayMode.Off); Require(!panel.IsShown && _perfMeter is null, "the panel is gone");
            // Over a window that owns every key (the logbook): the chord still reaches the overlay, a bare F does not.
            void Logbook(bool pressed) => InputWorld(new InputEventKey { Keycode = Key.L, PhysicalKeycode = Key.L, Pressed = pressed });
            Logbook(true); Logbook(false); await Frames(1);
            Require(LogbookOpen, "L opened the logbook");
            Send(true, ctrl: false); Send(false, ctrl: false);
            Require(_perfMeter is null, "a bare F does not show the overlay");
            Chord(); Require(panel.IsShown && LogbookOpen, "Ctrl+F shows the overlay over the logbook");
            Chord(); Require(!panel.IsShown && _perfMode == afterPanel && LogbookOpen, "Ctrl+F leaves the panel and keeps the logbook open");
            await WindowShot("window-hud-again");
            if (metalHud) { Chord(); Require(_perfMode == PerfOverlayMode.Off && _metalHudProblem is null, "the HUD goes off again: " + _metalHudProblem); }
            await WindowShot("window-off-again");
            Logbook(true); Logbook(false); await Frames(1);
            Require(!LogbookOpen, "L closed the logbook");
            GD.Print("ARC-DEV-3389 native-smoke perf-overlay PASS " + System.Text.Json.JsonSerializer.Serialize(new { Map = CurrentAreaMap, MetalHud = metalHud, Text = text.Split('\n') }));
        }
        finally
        {
            if (_perfMode != startMode) ShowPerf(startMode);
            if (panelPutAway) _hud?.TogglePanel();
            _gameBarForSelfTest = simulatedBars;
            _worldFocusSimulationForSelfTest = simulatedFocus; _worldFocused = focused;
        }
    }
}
