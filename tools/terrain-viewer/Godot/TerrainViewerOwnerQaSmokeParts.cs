using Arcanum.Presentation;
using Arcanum.Session;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerOwnerQa.cs; the game names none of them.
public partial class ViewerToolsApp
{
    // Native observation (ARC-DEV-2190, ARC_AREA_MAP_SMOKE_ONLY=report): with a synthetic QA folder (three steps in two sections, the run's
    // isolated storage) Ctrl+Q opens the modal overlay with the first open step current; picking a step writes active-check.txt and moves
    // the plate; Send report writes a report whose report.md carries `Check:` and records its folder name; Same / Differs append results
    // with the build; the plate takes no click and hides on Ctrl+Shift+Q; Escape closes; with the flag off Ctrl+Q does nothing. ARC-DEV-2797:
    // after Send and after a tagged Ctrl+B report the next unanswered step is current. ARC-DEV-3245: a step the session chose itself is
    // not in active-check.txt and Ctrl+B offers no check for it until the owner picks it.
    private async Task RunAreaOwnerQaSmokeAsync()
    {
        static void Require(bool value, string why) { if (value) return; GD.Print("ARC-DEV-2190 owner checks smoke FAIL: " + why); throw new InvalidOperationException("ARC-DEV-2190 owner checks smoke: " + why); }
        if (_areaSession is null) { GD.Print("ARC-DEV-2190 native-smoke owner-qa NONE (no game session)"); return; }
        var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused;
        _worldFocusSimulationForSelfTest = true;
        var folder = System.IO.Path.Combine(ViewerAutomatedStorage.Folder(), "owner-qa-smoke");
        Button? focusProbe = null;
        try
        {
            _worldFocused = true;
            if (WorldModal && PaletteOpen) ToggleWorldSettings();
            Require(!WorldModal, "no window is open before the overlay: " + BugReportWindows());
            System.IO.Directory.CreateDirectory(folder);
            System.IO.File.WriteAllText(System.IO.Path.Combine(folder, OwnerQaFiles.ChecksFile), System.Text.Json.JsonSerializer.Serialize(new
            {
                version = 1, commit = "smoke123",
                steps = new[]
                {
                    new { id = "ARC-DEV-9001#1", section = "ARC-DEV-9001 - first", step = "Open the first door", expected = "It opens", status = "open" },
                    new { id = "ARC-DEV-9001#2", section = "ARC-DEV-9001 - first", step = "Close the door", expected = "It closes", status = "open" },
                    new { id = "ARC-DEV-9002#1", section = "ARC-DEV-9002 - second", step = "Walk to the well", expected = "The hero walks", status = "same" },
                },
            }));
            var reports = ViewerBugReportFiles.Places().Fallback;
            var before = System.IO.Directory.Exists(reports) ? System.IO.Directory.GetDirectories(reports).Length : 0;
            void Press(Key key, bool ctrl = false, bool shift = false)
            {
                InputWorld(new InputEventKey { Keycode = key, PhysicalKeycode = key, CtrlPressed = ctrl, ShiftPressed = shift, Pressed = true });
                InputWorld(new InputEventKey { Keycode = key, PhysicalKeycode = key, CtrlPressed = ctrl, ShiftPressed = shift, Pressed = false });
            }
            async Task Frames(int count)
            {
                for (var i = 0; i < count; i++)
                {
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    if (DisplayServer.GetName() != "headless") await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                }
            }
            string[] ResultLines() => System.IO.File.Exists(System.IO.Path.Combine(folder, OwnerQaFiles.ResultsFile))
                ? System.IO.File.ReadAllLines(System.IO.Path.Combine(folder, OwnerQaFiles.ResultsFile)) : [];
            await Frames(3);
            // ARC_OWNER_QA_CAPTURE: a folder for pictures of the window (before = the game with the flag off, overlay, plate), for a look at it.
            var capture = System.Environment.GetEnvironmentVariable("ARC_OWNER_QA_CAPTURE");
            async Task Shot(string name)
            {
                if (string.IsNullOrEmpty(capture) || DisplayServer.GetName() == "headless") return;
                await Frames(2);
                System.IO.Directory.CreateDirectory(capture);
                GetViewport().GetTexture().GetImage()?.SavePng(System.IO.Path.Combine(capture, name + ".png"));
            }
            await Shot("before");
            // The flag is off: the key stays free (no folder is named, the run is automated).
            Press(Key.Q, ctrl: true);
            await Frames(1);
            Require(!OwnerQaOpen && !WorldModal, "Ctrl+Q does nothing while the owner-QA flag is off");
            System.Environment.SetEnvironmentVariable(OwnerQaFiles.FolderVariable, folder);
            // ARC-DEV-2236: a control that has the keyboard under the overlay gets it back when the overlay closes.
            focusProbe = new Button { FocusMode = Control.FocusModeEnum.All, Position = new(-100, -100), Size = new(1, 1) };
            AddChild(focusProbe); focusProbe.GrabFocus();
            var revisionBefore = _areaSession.Version.Revision;
            Press(Key.Q, ctrl: true);
            await Frames(2);
            Require(OwnerQaOpen && WorldModal && !_worldGate.IsOpen, "Ctrl+Q opened the modal overlay and closed the actor gate");
            var panel = _ownerQaPanel!;
            Require(GetViewport().GetVisibleRect().Encloses(panel.PanelRectForSelfTest()), $"the overlay fits the screen: {panel.PanelRectForSelfTest()}");
            Require(_ownerQa!.CurrentId == "ARC-DEV-9001#1" && panel.RowCountForSelfTest() == 2, $"the first open step is current, open rows only: {_ownerQa.CurrentId} rows={panel.RowCountForSelfTest()}");
            Require(panel.RowTextForSelfTest(0).StartsWith("> ARC-DEV-9001#1", StringComparison.Ordinal) && panel.DetailForSelfTest().Contains("Expected: It opens", StringComparison.Ordinal), "the current step is listed first with its text");
            // ARC-DEV-2236: opening records nothing in the game (no save, no companion record, no placement): the revision is the same.
            Require(_areaSession.Version.Revision == revisionBefore && _ownerQaMoment is { Save: null, SaveMissing: null }, $"opening the overlay left the session alone: {revisionBefore} -> {_areaSession.Version.Revision}");
            // Ctrl+B over the open overlay opens the bug report above it (it comes first in the route); Escape closes only the report, the
            // overlay stays open and takes the next Escape.
            // ARC-DEV-3245: the first open step is the session's own choice: nothing is written and the report offers no check.
            var activePath = System.IO.Path.Combine(folder, BugReportCheck.FileName);
            System.Environment.SetEnvironmentVariable(BugReportCheck.FileVariable, activePath);
            Require(!_ownerQa.CurrentPicked && !System.IO.File.Exists(activePath) && panel.DetailForSelfTest().Contains("Not tagged on Ctrl+B", StringComparison.Ordinal),
                $"the step the session chose is not written for Ctrl+B: picked={_ownerQa.CurrentPicked} file={System.IO.File.Exists(activePath)}");
            Press(Key.B, ctrl: true);
            await Frames(1);
            Require(OwnerQaOpen && BugReportOpen, "Ctrl+B over the overlay opened the bug report above it");
            Require(!_bugReportPanel!.CheckRowVisibleForSelfTest() && _bugReportPanel!.CheckText.Length == 0, "Ctrl+B offers no check for a step the owner did not pick: " + _bugReportPanel!.CheckText);
            Press(Key.Escape);
            await Frames(1);
            Require(OwnerQaOpen && !BugReportOpen, "Escape closed the bug report and kept the overlay");
            Require(_ownerQaPlate!.TextForSelfTest().Contains(AreaOwnerQaPlate.NotTagged, StringComparison.Ordinal), "the plate says the step is not tagged: " + _ownerQaPlate!.TextForSelfTest());
            await Shot("overlay-offered");
            // Choosing the row of that step picks it: written for Ctrl+B, the typed note kept.
            panel.SetNoteForSelfTest("typed before the pick");
            panel.ChooseRowForSelfTest(0);
            Require(_ownerQa.CurrentPicked && System.IO.File.ReadAllText(activePath).Trim() == "ARC-DEV-9001#1" && panel.Note == "typed before the pick"
                && !_ownerQaPlate!.TextForSelfTest().Contains(AreaOwnerQaPlate.NotTagged, StringComparison.Ordinal), $"choosing the row picked the step: {_ownerQa.CurrentPicked} note={panel.Note}");
            panel.SetNoteForSelfTest("");
            Press(Key.B, ctrl: true);
            await Frames(1);
            Require(BugReportOpen && _bugReportPanel!.CheckText == "ARC-DEV-9001#1", "Ctrl+B offers the picked step: " + (BugReportOpen ? _bugReportPanel!.CheckText : "closed"));
            Press(Key.Escape);
            await Frames(1);
            System.Environment.SetEnvironmentVariable(BugReportCheck.FileVariable, null);
            Require(_ownerQaPlate!.IsShown && _ownerQaPlate.TextForSelfTest().Contains("ARC-DEV-9001#1", StringComparison.Ordinal), "the plate shows the current step");
            Require(_ownerQaPlate.MouseFilterForSelfTest() == Control.MouseFilterEnum.Ignore, "the plate takes no click");
            await Shot("overlay");
            // A step picked in the list becomes current: Ctrl+B and the page follow active-check.txt.
            panel.PressForSelfTest("all");
            Require(panel.RowCountForSelfTest() == 2, "the All filter lists the unanswered steps (the third is `same` in the list, so it sits in the collapsed group): " + panel.RowCountForSelfTest());
            panel.PressForSelfTest("answered");
            Require(panel.RowCountForSelfTest() == 3, "the answered group lists the third step: " + panel.RowCountForSelfTest());
            panel.PressForSelfTest("answered");
            Require(panel.RowCountForSelfTest() == 2, "the answered group collapses: " + panel.RowCountForSelfTest());
            AfterOwnerQaStepChange(_ownerQa.SetCurrent("ARC-DEV-9001#2"));
            Require(System.IO.File.ReadAllText(System.IO.Path.Combine(folder, BugReportCheck.FileName)).Trim() == "ARC-DEV-9001#2", "the current step is written to active-check.txt");
            Require(_ownerQaPlate.TextForSelfTest().Contains("ARC-DEV-9001#2", StringComparison.Ordinal), "the plate follows the current step");
            // Send: the Ctrl+B report of the key's moment tagged with the step, its folder name recorded.
            panel.SetNoteForSelfTest("Smoke: the door stays open");
            panel.PressForSelfTest("send");
            await Frames(1);
            Require(_bugReportResult is { Saved: true, Fallback: false } && _bugReportResult.Folder!.StartsWith(reports, StringComparison.Ordinal), "Send wrote the report into the isolated reports folder: " + _bugReportResult?.Status);
            var sent = _bugReportResult!.Folder!;
            // ARC-DEV-2236: the save is taken at Send: the report holds a save the ordinary save list lists.
            Require(new GameSaveLibrary(System.IO.Path.Combine(sent, BugReportWriter.SaveFolder)).List().Entries.SingleOrDefault() is { Details: GameSaveDetails.Present }, "Send took the save: the report's save folder lists one save");
            var report = System.IO.File.ReadAllText(System.IO.Path.Combine(sent, BugReportWriter.ReportFile));
            Require(BugReportCheck.ReadReportLine(report) == "ARC-DEV-9001#2" && report.Contains("> Smoke: the door stays open", StringComparison.Ordinal), "report.md carries the Check line and the note");
            var recorded = ResultLines().LastOrDefault() ?? "";
            Require(recorded.Contains("\"step\":\"ARC-DEV-9001#2\"", StringComparison.Ordinal) && recorded.Contains("\"report\":\"" + System.IO.Path.GetFileName(sent) + "\"", StringComparison.Ordinal)
                && recorded.Contains("\"status\":\"open\"", StringComparison.Ordinal), "the report folder name is recorded in the step's result: " + recorded);
            // ARC-DEV-2797: after Send the next unanswered step is current in the same run: the window and the plate; ARC-DEV-3245: not
            // picked, so active-check.txt is cleared.
            Require(_ownerQa.CurrentId == "ARC-DEV-9001#1" && !_ownerQa.CurrentPicked && !System.IO.File.Exists(activePath) && _ownerQaPlate.TextForSelfTest().Contains("ARC-DEV-9001#1", StringComparison.Ordinal)
                && _ownerQaPlate.TextForSelfTest().Contains(AreaOwnerQaPlate.NotTagged, StringComparison.Ordinal) && panel.RowTextForSelfTest(0).StartsWith("> ARC-DEV-9001#1", StringComparison.Ordinal) && panel.RowCountForSelfTest() == 1,
                $"Send moved on to the next unanswered step: {_ownerQa.CurrentId} file={System.IO.File.Exists(activePath)} rows={panel.RowCountForSelfTest()} plate={_ownerQaPlate.TextForSelfTest()}");
            Require(panel.Note.Length == 0, "the sent note does not stay on the next step: " + panel.Note);
            // The answered step is picked again from the Answered group. Differs keeps the report; Same writes its own line; both carry the build.
            AfterOwnerQaStepChange(_ownerQa.SetCurrent("ARC-DEV-9001#2"));
            panel.SetNoteForSelfTest("Smoke: the door stays open");
            panel.PressForSelfTest("differs");
            var differs = ResultLines().Last();
            Require(differs.Contains("\"status\":\"differs\"", StringComparison.Ordinal) && differs.Contains("\"report\":\"" + System.IO.Path.GetFileName(sent) + "\"", StringComparison.Ordinal)
                && differs.Contains("\"build\":", StringComparison.Ordinal) && differs.Contains("\"note\":\"Smoke: the door stays open\"", StringComparison.Ordinal), "Differs is recorded with the note, the report and the build: " + differs);
            _ownerQa.SetCurrent("ARC-DEV-9001#1");
            panel.PressForSelfTest("same");
            var all = ResultLines();
            Require(all.Length == 3 && all[^1].Contains("\"step\":\"ARC-DEV-9001#1\"", StringComparison.Ordinal) && all[^1].Contains("\"status\":\"same\"", StringComparison.Ordinal), "Same is one more line: " + all.Length);
            Require(_ownerQa.ResultOf("ARC-DEV-9001#2")?.Status == "differs", "the latest event of a step wins");
            panel.PressForSelfTest("open");
            Require(panel.RowCountForSelfTest() == 1, "the Open filter hides the marked steps (only the current one stays first): " + panel.RowCountForSelfTest());
            // ARC-DEV-2768: the answered steps are a collapsed group at the end; the Answered button expands it and Reopen clears the answer.
            panel.PressForSelfTest("answered");
            Require(panel.RowCountForSelfTest() == 3 && panel.RowTextForSelfTest(1).Contains("[differs 20", StringComparison.Ordinal), "the answered group lists the answered steps with their day: " + panel.RowCountForSelfTest() + " " + panel.RowTextForSelfTest(1));
            panel.PressForSelfTest("answered");
            Require(panel.RowCountForSelfTest() == 1, "the answered group collapses again: " + panel.RowCountForSelfTest());
            panel.PressForSelfTest("reopen");
            Require(!_ownerQa.IsAnswered(_ownerQa.Current!) && ResultLines().Last().Contains("\"status\":\"open\"", StringComparison.Ordinal) && ResultLines().Last().Contains("\"report\":null", StringComparison.Ordinal), "Reopen writes an open result without a report: " + ResultLines().Last());
            panel.PressForSelfTest("same");
            // Escape closes; the plate stays, hides on Ctrl+Shift+Q and shows again.
            Press(Key.Escape);
            await Frames(1);
            Require(!OwnerQaOpen && !WorldModal, "Escape closed the overlay");
            Require(GetViewport().GuiGetFocusOwner() == focusProbe, "closing the overlay gave the keyboard back to the control that had it: " + GetViewport().GuiGetFocusOwner());
            focusProbe.ReleaseFocus();   // a focused control would make the logbook key below "UI focus owns input"
            Require(_ownerQaPlate.IsShown, "the plate stays after the overlay closes");
            await Shot("plate");
            Press(Key.Q, ctrl: true, shift: true);
            Require(!_ownerQaPlate.IsShown, "Ctrl+Shift+Q hides the plate");
            Press(Key.Q, ctrl: true, shift: true);
            Require(_ownerQaPlate.IsShown, "Ctrl+Shift+Q shows the plate again");
            // Over another window (the logbook): the overlay opens above it and Ctrl+Q closes only the overlay.
            Press(Key.L);
            await Frames(1);
            Require(LogbookOpen, "L opened the logbook: " + _logbookStatus);
            Press(Key.Q, ctrl: true);
            await Frames(1);
            Require(OwnerQaOpen && LogbookOpen, "Ctrl+Q opened the overlay over the logbook");
            Press(Key.Q, ctrl: true);
            await Frames(1);
            Require(!OwnerQaOpen && LogbookOpen, "Ctrl+Q closed the overlay and kept the logbook");
            Press(Key.L);
            await Frames(1);
            Require(!LogbookOpen && !WorldModal, "L then closed the logbook");
            RequirePolledPadStopsAt("the owner checks", () => OwnerQaOpen, () => Press(Key.Q, ctrl: true), () => Press(Key.Q, ctrl: true), () => Press(Key.Escape), Require);
            // ARC-DEV-2236: the flag is read while the game runs. Off: the plate goes at the next check and the key is free; on again: the plate returns.
            var revisionAfter = _areaSession.Version.Revision;
            System.Environment.SetEnvironmentVariable(OwnerQaFiles.FolderVariable, null);
            _ownerQaPollMs = 0; SyncOwnerQa();
            Require(_ownerQa is null && !_ownerQaPlate.IsShown, "with the flag off the plate is hidden and the session dropped");
            Press(Key.Q, ctrl: true);
            await Frames(1);
            Require(!OwnerQaOpen && !WorldModal, "Ctrl+Q does nothing once the flag is off");
            System.Environment.SetEnvironmentVariable(OwnerQaFiles.FolderVariable, folder);
            _ownerQaPollMs = 0; SyncOwnerQa();
            Require(_ownerQa is not null && _ownerQaPlate.IsShown, "with the flag on again the plate returns");
            // ARC-DEV-3859: a list that passes the age limit under the running game is dropped by the frame's own poll, the overlay closed.
            var checksPath = System.IO.Path.Combine(folder, OwnerQaFiles.ChecksFile);
            var freshList = System.IO.File.ReadAllText(checksPath);
            var heldStep = _ownerQa!.CurrentId ?? "ARC-DEV-9001#1";
            var ageing = System.Text.Json.Nodes.JsonNode.Parse(freshList)!.AsObject();
            ageing["ts"] = (DateTime.UtcNow - OwnerQaFiles.MaxListAge + TimeSpan.FromSeconds(4)).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture);
            System.IO.File.WriteAllText(checksPath, ageing.ToJsonString());
            _ownerQa!.Reload();
            AfterOwnerQaStepChange(_ownerQa.SetCurrent("ARC-DEV-9001#1"));
            Require(_ownerQaPlate.IsShown && System.IO.File.Exists(activePath), "a list just inside the limit shows its picked step: " + _ownerQa.Problem);
            var expiryWait = Time.GetTicksMsec() + 20_000;
            while (_ownerQaPlate.IsShown && Time.GetTicksMsec() < expiryWait) await Frames(1);
            Require(!_ownerQaPlate.IsShown && _ownerQa is { Steps.Count: 0 } && !System.IO.File.Exists(activePath),
                $"the poll dropped the expired list: plate={_ownerQaPlate.TextForSelfTest()} file={System.IO.File.Exists(activePath)}");
            System.IO.File.WriteAllText(checksPath, freshList);
            _ownerQa!.Reload();
            AfterOwnerQaStepChange(_ownerQa.SetCurrent(heldStep));   // every step may be answered by now: pick the one held before
            Require(_ownerQaPlate.IsShown && _ownerQa.CurrentId == heldStep, "the fresh list brings the plate back: " + _ownerQa.Problem);
            Press(Key.Q, ctrl: true);
            await Frames(1);
            Require(OwnerQaOpen && _areaSession.Version.Revision == revisionAfter, "the overlay opens again and still records nothing");
            // ARC-DEV-2797: a Ctrl+B report tagged with the current step moves it on too, in the same run.
            OwnerQaFiles.AppendResult(folder, "ARC-DEV-9001#1", "open", "", null, "smoke", DateTime.UtcNow);
            OwnerQaFiles.AppendResult(folder, "ARC-DEV-9001#2", "open", "", null, "smoke", DateTime.UtcNow);
            _ownerQa!.Reload();
            AfterOwnerQaStepChange(_ownerQa.SetCurrent("ARC-DEV-9001#1"));
            Press(Key.Escape);
            await Frames(1);
            Require(!OwnerQaOpen && !WorldModal, "Escape closed the overlay again");
            System.Environment.SetEnvironmentVariable(BugReportCheck.FileVariable, System.IO.Path.Combine(folder, BugReportCheck.FileName));
            Press(Key.B, ctrl: true);
            await Frames(1);
            Require(BugReportOpen && _bugReportPanel!.CheckText == "ARC-DEV-9001#1", "Ctrl+B offers the current step: " + (BugReportOpen ? _bugReportPanel!.CheckText : "closed"));
            _bugReportPanel!.SetTextForSelfTest("Smoke: tagged report");
            _bugReportPanel.PressSendForSelfTest();
            await Frames(1);
            Require(_ownerQa.CurrentId == "ARC-DEV-9001#2" && !_ownerQa.CurrentPicked && !System.IO.File.Exists(activePath) && _ownerQaPlate.TextForSelfTest().Contains("ARC-DEV-9001#2", StringComparison.Ordinal)
                && _ownerQaPlate.TextForSelfTest().Contains(AreaOwnerQaPlate.NotTagged, StringComparison.Ordinal),
                $"a tagged Ctrl+B report moved on to the next unanswered step: {_ownerQa.CurrentId} file={System.IO.File.Exists(activePath)} plate={_ownerQaPlate.TextForSelfTest()}");
            Press(Key.Escape);
            await Frames(1);
            Require(!BugReportOpen && !WorldModal, "Escape closed the sent report");
            await Shot("plate-offered");
            Press(Key.B, ctrl: true);
            await Frames(1);
            Require(BugReportOpen && _bugReportPanel!.CheckText.Length == 0, "the next Ctrl+B carries no check: " + (BugReportOpen ? _bugReportPanel!.CheckText : "closed"));
            Press(Key.Escape);
            await Frames(1);
            Require(System.IO.Directory.GetDirectories(reports).Length == before + 2, "one report folder for the one Send and one for the tagged Ctrl+B");
            // ARC-DEV-3863: a fresh list without steps replaces the list under the open overlay; Send's notice still ends in a sentence.
            Press(Key.Q, ctrl: true);
            await Frames(1);
            Require(OwnerQaOpen && _ownerQa!.CurrentId is not null, "the overlay opens once more with a current step");
            // ARC-DEV-3835: a tagged Ctrl+B report moves the open window on: a long unsent note is shown bounded, a saved one is not unsent.
            async Task<string> TaggedReportUnderTheWindow(string step)
            {
                Press(Key.B, ctrl: true);
                await Frames(1);
                Require(BugReportOpen && _bugReportPanel!.CheckText == step, "Ctrl+B over the window offers " + step);
                _bugReportPanel!.SetTextForSelfTest("Smoke: tagged report under the window");
                _bugReportPanel.PressSendForSelfTest();
                await Frames(1);
                Press(Key.Escape);
                await Frames(1);
                Require(OwnerQaOpen && !BugReportOpen && _ownerQa!.CurrentId != step, "the open window moved on from " + step);
                return _ownerQaPanel!.NoticeForSelfTest();
            }
            OwnerQaFiles.AppendResult(folder, "ARC-DEV-9001#1", "open", "", null, "smoke", DateTime.UtcNow);
            OwnerQaFiles.AppendResult(folder, "ARC-DEV-9001#2", "open", "Smoke: saved before", null, "smoke", DateTime.UtcNow);
            OwnerQaFiles.AppendResult(folder, "ARC-DEV-9002#1", "open", "", null, "smoke", DateTime.UtcNow);
            _ownerQa!.Reload();
            AfterOwnerQaStepChange(_ownerQa.SetCurrent("ARC-DEV-9001#1"));
            _ownerQaPanel!.SetNoteForSelfTest(string.Concat(Enumerable.Repeat("typed and not sent\n", 100)));
            var movedNotice = await TaggedReportUnderTheWindow("ARC-DEV-9001#1");
            Require(movedNotice.Contains("Unsent note of ARC-DEV-9001#1: typed and not sent typed", StringComparison.Ordinal) && movedNotice.Length < 600 && !movedNotice.Contains('\n'),
                "the long unsent note is shown bounded: " + movedNotice);
            Require(GetViewport().GetVisibleRect().Encloses(_ownerQaPanel!.PanelRectForSelfTest()), $"the window with the notice fits the screen: {_ownerQaPanel!.PanelRectForSelfTest()}");
            AfterOwnerQaStepChange(_ownerQa.SetCurrent("ARC-DEV-9001#2"));
            Require(_ownerQaPanel!.Note == "Smoke: saved before", "the box is prefilled with the saved note: " + _ownerQaPanel.Note);
            movedNotice = await TaggedReportUnderTheWindow("ARC-DEV-9001#2");
            Require(movedNotice.StartsWith("A report was recorded for ARC-DEV-9001#2", StringComparison.Ordinal) && !movedNotice.Contains("Unsent", StringComparison.Ordinal),
                "the saved note is not called unsent: " + movedNotice);
            // ARC-DEV-3925: a saved note of the longest length with many line breaks: the detail shows it bounded, the box holds it whole.
            var longSaved = string.Concat(Enumerable.Repeat("saved line\n", OwnerQaFiles.MaxNote))[..OwnerQaFiles.MaxNote].Trim();
            var refused = OwnerQaFiles.AppendResult(folder, "ARC-DEV-9002#1", "open", longSaved, null, "smoke", DateTime.UtcNow);
            Require(refused is null, "the long note was saved: " + refused);
            _ownerQa!.Reload();
            AfterOwnerQaStepChange(_ownerQa.SetCurrent("ARC-DEV-9002#1"));
            await Frames(2);
            Require(GetViewport().GetVisibleRect().Encloses(_ownerQaPanel.PanelRectForSelfTest()), $"the window with the long saved note fits the screen: {_ownerQaPanel.PanelRectForSelfTest()}");
            Require(_ownerQaPanel!.Note == longSaved, $"the box holds the whole saved note: {_ownerQaPanel.Note.Length} of {longSaved.Length}");
            Require(_ownerQaPanel.DetailForSelfTest().Contains("\nNote: " + OwnerQaSession.NoticeText(longSaved), StringComparison.Ordinal) && _ownerQaPanel.DetailForSelfTest().Length < 600,
                "the detail shows the long saved note bounded: " + _ownerQaPanel.DetailForSelfTest().Length);
            await Shot("long-note");
            System.IO.File.WriteAllText(checksPath, "{\"version\":1,\"commit\":\"empty123\",\"steps\":[]}");
            _ownerQaPanel!.PressForSelfTest("send");
            Require(_ownerQa!.CurrentId is null && _ownerQaPanel.NoticeForSelfTest().Contains("No step is listed now: the list has no steps.", StringComparison.Ordinal),
                "the Send notice says the list has no steps: " + _ownerQaPanel.NoticeForSelfTest());
            await Frames(1);
            GD.Print("ARC-DEV-2190 native-smoke owner-qa PASS " + System.Text.Json.JsonSerializer.Serialize(new { Map = CurrentAreaMap, Results = all.Length }));
        }
        finally
        {
            if (OwnerQaOpen) EndOwnerQa();
            focusProbe?.QueueFree();
            System.Environment.SetEnvironmentVariable(OwnerQaFiles.FolderVariable, null);
            if (BugReportOpen) EndBugReport("closed by the smoke");
            System.Environment.SetEnvironmentVariable(BugReportCheck.FileVariable, null);
            _ownerQa = null; _ownerQaPlate?.Set(null, false, false);
            try { if (System.IO.Directory.Exists(folder)) System.IO.Directory.Delete(folder, recursive: true); } catch (System.IO.IOException) { }
            _worldFocusSimulationForSelfTest = simulatedFocus; _worldFocused = focused;
        }
    }
}
