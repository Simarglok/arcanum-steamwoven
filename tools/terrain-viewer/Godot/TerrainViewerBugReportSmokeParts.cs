using Arcanum.Data.Traversal;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerBugReport.cs; the game names none of them.
public partial class ViewerToolsApp
{
    /// <summary>The pad's levels are polled each frame, past the events a report window owns: nothing behind the open window reads them, nor a button
    /// held while it closes. Each press is first seen to act without the window. No engine frame runs between, so only these frames are read.</summary>
    private void RequirePolledPadStopsAt(string window, Func<bool> isOpen, Action open, Action close, Action escape, Action<bool, string> require)
    {
        var neutral = new RawInputFrame(SimulatedPadId, default);
        void PadFrame(RawInputFrame level) => WorldObservation(() => ApplyWorldObservedFrame(.1, true, new(-1, default), new[] { level }, "ARC-GPAD-6483 smoke: polled pad"));
        void ArmPad() { for (var frame = 0; frame < 3; frame++) PadFrame(neutral); }
        var settings = _gameSettings;
        SelectSimulatedPadForSelfTest(); OriginalWindowsForSelfTest();
        try
        {
            // Over the plain game the Menu button opens the palette.
            ArmPad(); PadFrame(neutral with { Settings = true });
            require(PaletteOpen, "a polled Menu button opens the palette over the plain game");
            ToggleWorldSettings();
            open(); ArmPad(); PadFrame(neutral with { Settings = true });
            require(isOpen() && !PaletteOpen, "a polled Menu button opens nothing behind " + window);
            close(); PadFrame(neutral with { Settings = true });
            require(!isOpen() && !PaletteOpen, "a Menu button held since before " + window + " closed is no fresh press");
            open(); ArmPad(); close(); PadFrame(neutral with { Settings = true });
            require(!isOpen() && !PaletteOpen, "a Menu button first seen as " + window + " closed is no fresh press");
            ArmPad(); PadFrame(neutral with { Settings = true });
            require(PaletteOpen, "a new press after " + window + " is the game's again");
            ToggleWorldSettings();

            // Over the in-play menu the cross moves the focus and A confirms the row (a diagnostic mode has no such menu).
            if (!QuickKeysActive) return;
            escape();
            require(MainMenuOpen, "Escape opened the in-play menu");
            var root = _mainMenu!.Window;
            ArmPad(); PadFrame(neutral with { MenuDown = true });
            while (_mainMenu.Buttons[_mainMenu.Focus].Role != AreaMenuRole.Open) { var last = _mainMenu.Focus; ArmPad(); PadFrame(neutral with { MenuDown = true }); require(_mainMenu.Focus > last, "a polled cross moves the menu's focus down to Options"); }
            var focus = _mainMenu.Focus;
            open(); ArmPad(); PadFrame(neutral with { MenuDown = true }); ArmPad(); PadFrame(neutral with { Confirm = true }); ArmPad(); PadFrame(neutral with { Cancel = true });
            require(isOpen() && MainMenuOpen && _mainMenu.Window == root && _mainMenu.Focus == focus, $"the cross, A and B change nothing in the menu behind {window}: {_mainMenu.Window} {_mainMenu.Focus}");
            ArmPad(); close(); PadFrame(neutral with { Confirm = true });
            require(!isOpen() && MainMenuOpen && _mainMenu!.Window == root, "an A held as " + window + " closed confirms no row of the menu");
            ArmPad(); PadFrame(neutral with { Confirm = true });
            require(_mainMenu.Window == AreaMenuWindow.Options, "a new A confirms the row: " + _mainMenu.Window);
            _mainMenu.Back(); escape(); // the options window takes no Escape
            require(!MainMenuOpen && !WorldModal, "Escape left the menu: " + BugReportWindows());
        }
        finally { ReleaseSimulatedPadForSelfTest(); _gameSettings = settings; ConfigureControllers(); }
    }

    // Native observation (ARC-DEV-051, map battery and ARC_AREA_MAP_SMOKE_ONLY=report): Ctrl+B opens the report over the game and over
    // an open window, pauses the world (modal), keeps the key's moment, and Send writes the folder (the run's isolated reports folder)
    // with report.md naming the build, map, hero, rules and combat, log.txt, a screenshot when a frame is drawn and a save the
    // ordinary quick-load path loads; Escape closes it; a cancelled report writes nothing.
    private async Task RunAreaBugReportSmokeAsync()
    {
        static void Require(bool value, string why) { if (value) return; GD.Print("ARC-DEV-051 bug report smoke FAIL: " + why); throw new InvalidOperationException("ARC-DEV-051 bug report smoke: " + why); }
        if (_areaSession is null) { GD.Print("ARC-DEV-051 native-smoke bug report NONE (no game session)"); return; }
        var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused;
        _worldFocusSimulationForSelfTest = true;
        string? checkFile = null;
        try
        {
            _worldFocused = true;
            if (WorldModal && PaletteOpen) ToggleWorldSettings();
            Require(!WorldModal, "no window is open before the report: " + BugReportWindows());
            var reports = ViewerBugReportFiles.Places().Fallback;
            var before = System.IO.Directory.Exists(reports) ? System.IO.Directory.GetDirectories(reports).Length : 0;
            // ARC-DEV-2189: an active owner check (the QA page's file, here in the run's isolated folder) tags the report.
            checkFile = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(reports.TrimEnd('/', '\\'))!, "qa-active-check-smoke.txt");
            System.IO.File.WriteAllText(checkFile, "ARC-DEV-2189#3\n");
            System.Environment.SetEnvironmentVariable(BugReportCheck.FileVariable, checkFile);
            // Through the production keyboard route, as the other smokes press keys.
            void Press(Key key, bool ctrl = false)
            {
                InputWorld(new InputEventKey { Keycode = key, PhysicalKeycode = key, CtrlPressed = ctrl, Pressed = true });
                InputWorld(new InputEventKey { Keycode = key, PhysicalKeycode = key, CtrlPressed = ctrl, Pressed = false });
            }
            void Chord() => Press(Key.B, ctrl: true);
            void Escape() => Press(Key.Escape);
            async Task Frames(int count)
            {
                for (var i = 0; i < count; i++)
                {
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    if (DisplayServer.GetName() != "headless") await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                }
            }
            // The published scene is drawn before the key (a stage run right after the load would keep the loading frame).
            await Frames(3);
            GD.Print("ARC-DEV-051 bug report smoke marker before-key");
            Chord();
            await Frames(2);
            Require(BugReportOpen && WorldModal && !_worldGate.IsOpen, "Ctrl+B opened the modal report and closed the actor gate");
            // ARC-DEV-064: the first open of the run fits the screen (it was as tall as one word per line of the hint).
            Require(_bugReportPanel!.CheckRowVisibleForSelfTest() && _bugReportPanel!.CheckText == "ARC-DEV-2189#3", "the window shows the active owner check: " + _bugReportPanel!.CheckText);
            var screen = GetViewport().GetVisibleRect(); var panel = _bugReportPanel!.PanelRectForSelfTest();
            Require(screen.Encloses(panel), $"the first report window fits the screen: {panel} in {screen}");
            Require(_canvas!.ShowActorGuides == DebugMode, $"the actor frame and anchor cross only in the debug mode: guides={_canvas.ShowActorGuides} debug={DebugMode}");
            Require(_bugReport is { Save: not null }, "the key's moment holds a save: " + _bugReport?.SaveMissing);
            Require(_bugReport!.Log.Any(line => line.Text.Contains("bug report smoke marker before-key", StringComparison.Ordinal)), "the log holds the line before the key");
            var headless = DisplayServer.GetName() == "headless";
            Require(headless ? _bugReport.Screenshot is null : _bugReport.Screenshot is not null, "a screenshot when a frame is drawn: " + _bugReport.ScreenshotMissing);
            var capture = System.Environment.GetEnvironmentVariable("ARC_BUG_REPORT_CAPTURE") is { Length: > 0 } wanted ? wanted : null;
            void Picture(string name)
            {
                if (capture is null || DisplayServer.GetName() == "headless") return;
                using var image = GetViewport().GetTexture().GetImage();
                System.IO.Directory.CreateDirectory(capture);
                Require(image.SavePng(System.IO.Path.Combine(capture, name)) == Error.Ok, "a picture of the report window is saved");
            }
            Picture("window.png");
            var brief = _bugReportPanel!.CopyShortForSelfTest(); // ARC-DEV-7041
            foreach (var label in new[] { "Build: ", "System: ", "Device: ", "Screen: ", "Drawing driver: ", "Frame rate: ", "Last errors: " })
                Require(brief.Contains(label, StringComparison.Ordinal), "the short text names " + label + brief);
            Require(!brief.Contains(System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile), StringComparison.OrdinalIgnoreCase), "the short text names no home folder");
            GD.Print("ARC-DEV-7041 short text " + brief.Replace("\n", " | ", StringComparison.Ordinal));
            _bugReportPanel!.SetTextForSelfTest("Smoke: the report window works");
            _bugReportPanel.PressSendForSelfTest();
            await Frames(1);
            Require(BugReportOpen && _bugReportPanel.Finished && _bugReportResult is { Saved: true, Fallback: false }, "Send wrote the report: " + _bugReportResult?.Status);
            var folder = _bugReportResult!.Folder!;
            Require(folder.StartsWith(reports, StringComparison.Ordinal), "the automated run writes into its isolated reports folder: " + folder);
            Require(_bugReportPanel.CopyShortForSelfTest() == brief && System.IO.File.ReadAllText(System.IO.Path.Combine(folder, BugReportShort.FileName)) == brief, "the short text stays after Send and lies in the folder");
            var report = System.IO.File.ReadAllText(System.IO.Path.Combine(folder, BugReportWriter.ReportFile));
            Require(BugReportCheck.ReadReportLine(report) == "ARC-DEV-2189#3", "report.md carries the line Check: ARC-DEV-2189#3");
            foreach (var expected in new[] { "> Smoke: the report window works", "| Build |", "| Rules | " + _areaSession!.Rules.Mode, "| Map | " + SaveLocation(),
                "| Hero | map " + CurrentAreaMap, "| Combat | combat mode " })
                Require(report.Contains(expected, StringComparison.Ordinal), "report.md names " + expected);
            Require(System.IO.File.ReadAllText(System.IO.Path.Combine(folder, BugReportWriter.LogFile)).Contains("bug report smoke marker before-key", StringComparison.Ordinal), "log.txt holds the line");
            Require(headless != System.IO.File.Exists(System.IO.Path.Combine(folder, BugReportWriter.ScreenshotFile)), "screenshot.png when a frame is drawn");
            var library = new GameSaveLibrary(System.IO.Path.Combine(folder, BugReportWriter.SaveFolder));
            var entry = library.List().Entries.SingleOrDefault();
            Require(entry is { Details: GameSaveDetails.Present }, "the save is a listed save of the save list");
            using (var loaded = AreaQuickSave.Load(library.Slot(entry!.Name), _areaSession, _ => null).Owner)
                Require(loaded is not null && loaded.QueryActor().Map.RuntimeMap == CurrentAreaMap, "the ordinary quick-load path loads the report's save");
            // ARC-DEV-2947: the same save is also a new slot of the list Load Game shows, named with the report's first words.
            var menuSlot = _bugReportResult.LoadMenuSlot;
            var listed = menuSlot is null ? null : SaveLibrary.List().Entries.SingleOrDefault(row => row.Name == menuSlot);
            Require(listed is { IsAuto: false, Details: GameSaveDetails.Present }, "the report's copy is a listed slot of the Load Game list: " + _bugReportResult.Status);
            Require(listed!.DisplayDescription.StartsWith("Bug report ", StringComparison.Ordinal) && listed.DisplayDescription.EndsWith(" - Smoke: the report window works", StringComparison.Ordinal),
                "the copy's row is named with the report text: " + listed.DisplayDescription);
            using (var menuLoaded = AreaQuickSave.Load(SaveLibrary.Slot(menuSlot!), _areaSession, _ => null).Owner)
                Require(menuLoaded is not null && menuLoaded.QueryActor().Map.RuntimeMap == CurrentAreaMap, "the ordinary load path loads the Load Game copy");
            await Frames(2);
            Picture("window-sent.png");
            // ARC_BUG_REPORT_CAPTURE: a folder for the pictures of the window and a copy of the written report (the run's own folder is deleted at exit).
            if (capture is not null)
                foreach (var file in System.IO.Directory.GetFiles(folder, "*", System.IO.SearchOption.AllDirectories))
                {
                    var target = System.IO.Path.Combine(capture, System.IO.Path.GetRelativePath(folder, file));
                    System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(target)!);
                    System.IO.File.Copy(file, target, overwrite: true);
                }
            Escape();
            await Frames(1);
            Require(!BugReportOpen && !WorldModal, "Escape closed the sent report");

            // Over another window (the logbook): the report is above it, and Escape closes only the report.
            Press(Key.L);
            await Frames(1);
            Require(LogbookOpen, "L opened the logbook: " + _logbookStatus);
            Chord();
            await Frames(1);
            Require(BugReportOpen && LogbookOpen && _bugReport!.Facts.Other[0].Value == "logbook", "Ctrl+B opened the report over the logbook");
            Escape();
            await Frames(1);
            Require(!BugReportOpen && LogbookOpen, "Escape cancelled the report and kept the logbook");
            // ARC-DEV-111: with the report gone Escape is the main loop's key again: it opens the menu over the logbook (which stays).
            Escape();
            await Frames(1);
            Require(LogbookOpen && (MainMenuOpen || !QuickKeysActive), "Escape then opened the menu over the logbook");
            if (MainMenuOpen) { Escape(); await Frames(1); }
            Press(Key.L);
            await Frames(1);
            Require(!LogbookOpen && !WorldModal, "L then closed the logbook");
            RequirePolledPadStopsAt("the bug report", () => BugReportOpen, Chord, Escape, Escape, Require);
            var after = System.IO.Directory.GetDirectories(reports).Length;
            Require(after == before + 1, $"one folder for the sent report, none for the cancelled one ({before} -> {after})");
            GD.Print("ARC-DEV-051 native-smoke bug report PASS " + System.Text.Json.JsonSerializer.Serialize(new
            {
                Map = CurrentAreaMap, Written = _bugReportResult.Written, Lines = report.Length, Headless = headless,
            }));
        }
        finally
        {
            if (BugReportOpen) EndBugReport("closed by the smoke");
            System.Environment.SetEnvironmentVariable(BugReportCheck.FileVariable, null);
            if (checkFile is not null) { try { System.IO.File.Delete(checkFile); } catch (System.IO.IOException) { } }
            _worldFocusSimulationForSelfTest = simulatedFocus; _worldFocused = focused;
        }
    }
}
