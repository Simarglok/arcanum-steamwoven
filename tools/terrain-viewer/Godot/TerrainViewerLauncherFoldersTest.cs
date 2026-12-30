using Arcanum.Data.Content;
using Arcanum.Input;
using Arcanum.Presentation;
using Arcanum.Presentation.Launcher;
using Arcanum.Presentation.Pad;
using Arcanum.Session.Launcher;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>
    /// The four buttons that ask for a folder or a file, on a launcher of the test's own: with the pad the launcher's list opens and D-pad, A and B pick from it, with mouse and keyboard the system's window
    /// opens. With ARC_LAUNCHER_FOLDERS_SHOTS=DIR the list is saved at 1280x800 and 1920x1080.
    /// </summary>
    private async Task LauncherFoldersForSelfTest(Action<bool, string> require)
    {
        var root = System.IO.Path.TrimEndingDirectorySeparator(ViewerAutomatedStorage.TempFolder("launcher-folders"));
        string At(params string[] parts) => System.IO.Path.Combine([root, .. parts]);
        foreach (var folder in new[] { At("Games", "Arcanum", "modules"), At("Games", "Other"), At("Downloads", "depot_500811") }) System.IO.Directory.CreateDirectory(folder);
        for (var at = 0; at < 30; at++) System.IO.Directory.CreateDirectory(At("Many", $"Folder {at:00}"));
        foreach (var file in new[] { At("Downloads", "setup_arcanum.exe"), At("Downloads", "readme.txt") }) System.IO.File.WriteAllText(file, "");
        foreach (var file in new[] { "tig.dat", "arcanum1.dat", "arcanum2.dat", System.IO.Path.Combine("modules", "Arcanum.dat") }) System.IO.File.WriteAllBytes(At("Games", "Arcanum", file), [1, 2, 3]);
        var viewport = new SubViewport { Size = new(1280, 800), RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
        AddChild(viewport);
        LauncherUnderneath(false);
        var (windows, picked) = (new List<FileDialog>(), new List<string>());
        var family = (GlyphFamily?)null;
        var clock = new HandClock();
        var panel = new LauncherPanel { Clock = clock, Pad = () => family, Places = () => [new("Home", root), new("Gone", At("no disk"))], OpenSystemWindow = windows.Add, Downloads = () => At("Downloads"), SteamDownload = () => At("Downloads", "gone"), SteamDownloadFits = folder => folder == At("Downloads", "depot_500811") };
        viewport.AddChild(panel);
        panel.FolderChosen += path => picked.Add("folder " + path);
        panel.InstallRequested += panel.PickInstaller;
        panel.InstallChosen += (installer, target) => picked.Add($"install {installer} {target}");
        panel.SteamSourceChosen += path => picked.Add("source " + path);
        panel.SteamTargetChosen += path => picked.Add("target " + path);
        var screen = new LauncherScreen(LauncherSettingsCodec.Deserialize(LauncherSettingsCodec.Serialize(LauncherSettings.Defaults)),
            GameFolderStartup.Resolve(LauncherSettings.Defaults, new(GameFolderPlatformKind.MacOS, At("home"), At("Applications"), null, null, _ => null)), LauncherShowReason.FirstRun);
        panel.SteamGuideRequested += () => { screen.ToggleSteamGuide(); panel.Render(screen); };
        screen.SetSteamTarget(At("Games", "New"));
        async Task Frames(int count) { for (var at = 0; at < count; at++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        async Task Send(Func<bool, InputEvent> input) { clock.Pass(LauncherQuestion.Quiet); foreach (var down in new[] { true, false }) { viewport.PushInput(input(down)); await Frames(2); } }
        Task Press(JoyButton button) => Send(down => new InputEventJoypadButton { ButtonIndex = button, Pressed = down, Device = SimulatedPadId });
        // The four presses that ask: two lines of the page Game and two buttons of the page Steam.
        Button Named(string name)
        {
            var line = name switch { "ChooseFolder" => LauncherLineId.GameFolder, "InstallFromInstaller" => LauncherLineId.GogInstaller, _ => (LauncherLineId?)null };
            panel.Open(line is null ? LauncherPage.Steam : LauncherPage.Game);
            return line is { } id ? panel._view.Row(new(LauncherSpot.Line, Line: new(id)))!._button : (Button)panel._steamGuide.FindChild(name, true, false);
        }
        string Focus() => viewport.GuiGetFocusOwner() is Button button ? button.GetParent() is LauncherRow row ? row.Text.Name : button.Text : "none";
        async Task Go(string text)
        {
            // frames: each turn is one press, at most as many as the longest list has rows
            for (var at = 0; at < 40 && Focus() != text; at++) await Press(JoyButton.DpadUp);
            // frames: each turn is one press, at most as many as the longest list has rows
            for (var at = 0; at < 40 && Focus() != text; at++) await Press(JoyButton.DpadDown);
            require(Focus() == text, $"the cross reaches '{text}', not only '{Focus()}'");
            await Press(JoyButton.A);
        }
        async Task Ask(string button) { Named(button).GrabFocus(); await Frames(1); await Press(JoyButton.A); require(panel._folderPage.Visible && panel._view.Covered && panel._view._prompts.IsVisibleInTree() && panel.DialogOpen, $"{button} opens the launcher's own list: page {panel.PageShown}, focus {panel.FocusNow}, windows {windows.Count}, list {panel._folderPage.Visible}, covered {panel._view.Covered}, dialog {panel.DialogOpen}"); }
        try
        {
            panel.Render(screen);
            await Frames(4);
            Named("ChooseFolder").GrabFocus();
            StyleBoxFlat Frame() => (StyleBoxFlat)viewport.GuiGetFocusOwner().GetThemeStylebox("focus");
            Named("SteamChooseSource").GrabFocus(); await Frames(1);
            require(Frame() is { BorderWidthTop: 2, DrawCenter: false }, "with mouse and keyboard the focus keeps its thin frame on a page with controls of its own");
            family = GlyphFamily.Xbox; await Frames(2);
            require(Frame() is { BorderWidthTop: 4, DrawCenter: false }, "with the pad in hand the frame is thick");
            family = null; await Frames(2);
            require(Frame().BorderWidthTop == 2, "and thin again with the mouse");
            // The first press of the pad is the one on the button: the pad is not yet the device in hand.
            await Ask("ChooseFolder");
            require(windows.Count == 0 && panel._folderPage.List!.Folder is null && Focus() == "Home", "with no folder known it begins at the places: " + Focus());
            require(Frame() is { BorderWidthTop: 4, DrawCenter: true }, "the row in focus has a fill of its own");
            family = GlyphFamily.Xbox; await Frames(1);
            require(panel.PromptsForSelfTest() == "A Open   B To Game   LB RB Ten rows", "the prompts name the buttons: " + panel.PromptsForSelfTest());
            await Go("Gone");
            require(panel._folderPage.List!.Remark.EndsWith("cannot be read.", StringComparison.Ordinal) && panel._folderPage.Visible && Focus() == "Gone", "a disk that is not there says so and the list stays");
            await Go("Home"); await Go("Games/"); await Go("Arcanum/");
            require(Focus() == "Use this folder", "a game folder begins on taking it: " + Focus());
            await Shots("folder");
            await Press(JoyButton.B);
            require(panel._folderPage.List!.Folder == At("Games") && Focus() == "Arcanum/" && panel.PromptsForSelfTest().Contains("B Up", StringComparison.Ordinal), "B goes up to the folder one came from: " + Focus());
            await Go("Arcanum/"); await Go("Use this folder");
            require(picked.SequenceEqual(["folder " + At("Games", "Arcanum")]) && !panel._view.Covered && !panel._folderPage.Visible && !panel.DialogOpen && Focus() == "Game folder", "the folder is picked: " + string.Join(", ", picked) + ", " + Focus());

            await Ask("ChooseFolder"); await Press(JoyButton.B);
            require(!panel._folderPage.Visible && !panel.DialogOpen && picked.Count == 1 && Focus() == "Game folder", "B at the places closes and picks nothing");

            await Ask("ChooseFolder"); await Go("Home"); await Go("Many/"); await Press(JoyButton.RightShoulder); await Press(JoyButton.RightShoulder);
            var (row, seen) = (viewport.GuiGetFocusOwner().GetGlobalRect(), panel._folderPage.GetGlobalRect());
            require(Focus() == "Folder 20/" && seen.Encloses(row), $"RB goes ten rows on and the row is seen: {Focus()}, {row} in {seen}");
            var line = panel._view.PromptsArea;
            require(!line.Intersects(seen) && line.End.Y <= viewport.Size.Y && ((Button)viewport.GuiGetFocusOwner()).GetThemeFontSize("font_size") >= 18, $"the line lies under the list, the text is readable: {line}");
            await Drag("Folder 20/");
            var list = (Control)panel._folderPage.FindChild("FolderScroll", true, false);
            var shown = panel._folderPage.FindChildren("FolderRow*", "Button", true, false).OfType<Button>().First(button => button.Text.StartsWith("Folder", StringComparison.Ordinal) && list.GetGlobalRect().Encloses(button.GetGlobalRect())).Text;
            await Click(shown);
            require(panel._folderPage.List!.Folder == At("Many", shown.TrimEnd('/')), $"a click after the drag opens the row {shown}: {panel._folderPage.List!.Folder}");
            await Press(JoyButton.B); await Press(JoyButton.B); await Press(JoyButton.B); await Press(JoyButton.B);
            require(!panel._folderPage.Visible, "B closes from the places");

            await Ask("InstallFromInstaller");
            require(!panel._folderPage.List!.Rows.Any(entry => entry.Text is "readme.txt" or "Use this folder"), "only the installer's kind of file is shown");
            await Shots("file");
            await Click("setup_arcanum.exe"); await Frames(2);
            require(panel._folderPage.List is { } next && next.Folder == At("Downloads") && next.Title.Contains("unpack", StringComparison.Ordinal), "the folder to unpack into is asked next, in the list too when a finger or the mouse took the file");
            await Go("Use a new folder here: Arcanum");
            require(picked[^1] == $"install {At("Downloads", "setup_arcanum.exe")} {At("Downloads", "Arcanum")}" && !System.IO.Directory.Exists(At("Downloads", "Arcanum")), "the installer and its folder are picked, nothing is made: " + picked[^1]);

            await Ask("SteamChooseSource"); await Go("depot_500811/"); require(Focus() == "Use this folder", "a whole download begins on taking it: " + Focus()); await Go("Use this folder");
            require(picked[^1] == "source " + At("Downloads", "depot_500811"), "the download is picked: " + picked[^1]);
            await Ask("SteamChooseTarget"); await Go("Other/"); require(Focus() == "Use this folder", "an empty folder begins on taking it: " + Focus()); await Go("Use this folder");
            require(picked[^1] == "target " + At("Games", "Other") && picked.Count == 4 && windows.Count == 0, "the folder to copy into is picked: " + picked[^1]);

            // A finger: a tap on a row opens it, one on Cancel leaves.
            await Ask("ChooseFolder"); await Click("Home"); await Click("Games/"); await Click("Cancel");
            require(!panel._folderPage.Visible && picked.Count == 4, "a tap opens a row and Cancel leaves");

            // Mouse and keyboard, also while the pad still counts as the device in hand.
            foreach (var (button, window) in new[] { ("ChooseFolder", "ChooseGameFolder"), ("InstallFromInstaller", "ChooseInstaller"), ("SteamChooseSource", "ChooseSteamDownload"), ("SteamChooseTarget", "ChooseSteamTarget") })
                foreach (var mouse in new[] { true, false })
                {
                    windows.Clear();
                    if (mouse) await ClickAt(Named(button));
                    else { Named(button).GrabFocus(); await Send(down => new InputEventKey { Keycode = Key.Enter, Pressed = down }); }
                    require(windows.Count == 1 && windows[0].Name == window && windows[0].UseNativeDialog && !panel._folderPage.Visible, $"{button} opens the system's window by {(mouse ? "mouse" : "key")}: {windows.Count}");
                    windows[0].EmitSignal(AcceptDialog.SignalName.Canceled);
                    require(!panel.DialogOpen, "its cancel is heard");
                }
            GD.Print("self-test launcher folders PASS four buttons by pad, B, unreadable, touch, system window by mouse and key");
        }
        finally { LauncherUnderneath(true); viewport.QueueFree(); await Frames(1); System.IO.Directory.Delete(root, true); }

        async Task Click(string text)
        {
            await ClickAt(panel.FindChildren("*", "Button", true, false).OfType<Button>().First(button => button.IsVisibleInTree() && button.Text == text));
        }

        async Task ClickAt(Button button)
        {
            await Frames(3); // a page that was just opened has its places after the layout
            var place = button.GetGlobalRect().GetCenter();
            await Send(down => new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = down, Position = place, GlobalPosition = place });
        }

        // A finger with the mouse's echo of it, as the engine sends them: up over the rows from a row, and lifted over another one's place.
        async Task Drag(string text)
        {
            var scroll = (ScrollContainer)panel._folderPage.FindChild("FolderScroll", true, false);
            var (before, folder, at) = (scroll.ScrollVertical, panel._folderPage.List!.Folder, ((Control)viewport.GuiGetFocusOwner()).GetGlobalRect().GetCenter());
            InputEventMouseButton Echo(bool down) => new() { ButtonIndex = MouseButton.Left, Pressed = down, Position = at, GlobalPosition = at, Device = (int)InputEvent.DeviceIdEmulation };
            viewport.PushInput(new InputEventScreenTouch { Pressed = true, Position = at }); viewport.PushInput(Echo(true));
            for (var step = 0; step < 10; step++) { at += new Vector2(0, 12); viewport.PushInput(new InputEventScreenDrag { Position = at, Relative = new(0, 12) }); await Frames(1); }
            at = ((Control)viewport.GuiGetFocusOwner()).GetGlobalRect().GetCenter();
            viewport.PushInput(Echo(false)); viewport.PushInput(new InputEventScreenTouch { Pressed = false, Position = at });
            await Frames(2);
            var moved = scroll.ScrollVertical;
            var bar = scroll.GetVScrollBar().GetGlobalRect().GetCenter();
            viewport.PushInput(new InputEventScreenTouch { Pressed = true, Position = bar });
            for (var step = 0; step < 5; step++) { bar += new Vector2(0, 12); viewport.PushInput(new InputEventScreenDrag { Position = bar, Relative = new(0, 12) }); await Frames(1); }
            viewport.PushInput(new InputEventScreenTouch { Pressed = false, Position = bar });
            require(scroll.ScrollVertical == moved, "a finger on the scroll bar does not move the rows a second time");
            require(scroll.ScrollVertical < before - 60 && panel._folderPage.List!.Folder == folder && Focus() == text, $"a finger drags the list and opens nothing: {before} to {scroll.ScrollVertical}, {panel._folderPage.List!.Folder}, {Focus()}");
        }

        async Task Shots(string name)
        {
            if (System.Environment.GetEnvironmentVariable("ARC_LAUNCHER_FOLDERS_SHOTS") is not { Length: > 0 } folder) return;
            foreach (var size in new Vector2I[] { new(1920, 1080), new(1280, 800) })
            {
                viewport.Size = size;
                await Frames(4); await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                using var image = viewport.GetTexture().GetImage();
                require(image.SavePng(System.IO.Path.Combine(folder, $"{name}-{size.X}x{size.Y}.png")) == Error.Ok, "a picture of the list is saved");
            }
        }
    }
}
