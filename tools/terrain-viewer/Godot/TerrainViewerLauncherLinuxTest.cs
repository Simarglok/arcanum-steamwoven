using Arcanum.Data.Content;
using Arcanum.Input;
using Arcanum.Presentation;
using Arcanum.Presentation.Launcher;
using Arcanum.Session.Launcher;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    private const string SteamOfDeck = "/home/deck/.local/share/Steam/steamapps/common/Arcanum";

    /// <summary>
    /// The launcher of SteamOS at 1280x800, once with the pad alone and once with a finger alone: from a device without the game over "Look again" to Play, every page, a value or a press of each line, a folder out of the launcher's own list, and a
    /// question. With ARC_LAUNCHER_LINUX_SHOTS=DIR its own texts are saved, beside those of the other systems. (ARC-DEV-7040)
    /// </summary>
    private async Task LauncherLinuxForSelfTest(string directory, Action<bool, string> require)
    {
        var window = new SubViewport { Size = new(1280, 800), RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
        AddChild(window);
        var begun = Time.GetTicksMsec();
        try
        {
            foreach (var hand in new[] { LauncherHand.Pad, LauncherHand.Touch }) await LauncherIsPlayedThrough(window, directory, hand, require);
            await LauncherLinuxShots(window, directory, require);
        }
        finally { RemoveChild(window); window.QueueFree(); }
        GD.Print($"ARC-DEV-7040 self-test launcher linux PASS the whole launcher by the pad alone and by a finger alone at 1280x800, {Time.GetTicksMsec() - begun} ms");
    }

    /// <summary>A copy that is not really there, so the list of folders opens on the nearest folder above it. Its long path pushes Quit out of the list, which then has to be moved.</summary>
    private static string FoundByLook(string directory) => System.IO.Path.Combine(directory, "a memory card with a long name", "and a folder on it with another long name", "SteamLibrary", "steamapps", "common", "Arcanum");

    private LauncherStage LinuxStage(SubViewport window, string directory, bool linux, LauncherHand hand, List<FileDialog> windows, Func<bool>? gaming = null)
    {
        LauncherStage stage = null!;
        var clock = new HandClock();
        var panel = new LauncherPanel
        {
            OnLinux = linux, GamingMode = gaming ?? (() => false), Clock = clock, Pad = () => stage.Pad, OpenSystemWindow = windows.Add, Places = () => [new("Home", directory)], Downloads = () => directory,
            Build = new ViewerBuildInfo("1a2b3c4d5e" + new string('f', 30), "2026-12-27"),
        };
        stage = new(window, panel, clock) { Pad = hand == LauncherHand.Pad ? GlyphFamily.Xbox : null, Folders = directory };
        window.AddChild(panel);
        void Changed(string asked, Action? change = null) { stage.Asked.Add(asked); change?.Invoke(); if (change is not null) panel.Render(stage.Screen); }
        panel.PlayRequested += () => Changed("play");
        panel.QuitRequested += () => Changed("quit");
        panel.ResetRequested += () => Changed("reset");
        panel.InstallRequested += () => Changed("install", () => stage.Screen.InstallToolMissing(linux ? GameFolderPlatformKind.Linux : GameFolderPlatformKind.MacOS));
        panel.LookAgainRequested += () => Changed("look again", () => stage.Screen.LookedAgain(new([ExampleGame(FoundByLook(directory))])));
        panel.FolderChosen += path => Changed("folder " + path);
        panel.HdArchivePressed += () => Changed("hd archive");
        panel.HdArchiveFolderChosen += path => Changed("hd folder " + path);
        panel.UpdatePageRequested += () => Changed("page of the builds");
        panel.LookForUpdatesRequested += on => Changed("look for builds", () => stage.Screen.SetLookForUpdates(on));
        panel.ChoiceRequested += change => Changed("choice", () => stage.Screen.Choose(change));
        panel.WindowRequested += kind => Changed("window", () => stage.Screen.SetWindowMode(kind is null ? LauncherWindowMode.Windowed : LauncherWindowMode.Fullscreen, kind));
        panel.HdWorldZoomRequested += step => { Changed("zoom"); panel.Hd = panel.Hd with { WorldZoom = step }; };
        panel.HdScreenRequested += screen => { Changed("shape"); panel.Hd = panel.Hd with { Screen = screen }; };
        panel.ThemeRequested += theme => { Changed("theme"); panel.Hd = panel.Hd with { Theme = theme }; };
        panel.HdPackRequested += mode => { Changed("pack"); panel.Hd = panel.Hd with { Pack = mode }; };
        panel.HdRequested += on => { Changed("hd"); panel.Hd = panel.Hd with { Hd = on }; };
        panel.EffectsRequested += effects => { Changed("effects"); panel.Hd = panel.Hd with { Effects = effects }; };
        panel._fonts.Asked += change => { Changed("fonts"); change(stage.Screen); panel._fonts.Fill(panel._shown); };
        panel.PageTurned += () => { if (panel.Shows(LauncherPage.HdFonts)) panel._fonts.Fill(panel._shown); };
        return stage;
    }

    private static void ShowLinux(LauncherStage stage, LauncherScreen screen)
    {
        if (stage.Panel.IsOpen) stage.Panel.CloseView();
        stage.Screen = screen;
        stage.Panel.Hd = new(true, HdPackSourceMode.Auto, WorldZoomCap: 2);
        stage.Panel.HdArchive = ExampleArchive();
        stage.Panel.Render(screen);
        stage.Asked.Clear();
    }

    private async Task LauncherIsPlayedThrough(SubViewport window, string directory, LauncherHand hand, Action<bool, string> require)
    {
        var pick = System.IO.Path.Combine(directory, "deck " + hand);
        foreach (var name in new[] { "Arcanum", "Other" }) System.IO.Directory.CreateDirectory(System.IO.Path.Combine(pick, name));
        var windows = new List<FileDialog>();
        var gaming = false;
        var stage = LinuxStage(window, pick, linux: true, hand, windows, () => gaming);
        var (panel, view) = (stage.Panel, stage.Panel._view);
        var finger = hand == LauncherHand.Touch;
        string At() => $"{panel.PageShown}, {stage.Focus}, {hand}";

        // One press of a row: a tap, its list moved until it is seen, or the cross to it and A.
        async Task Take(LauncherFocus wanted)
        {
            if (finger)
            {
                var row = view.Row(wanted);
                require(row is not null, $"there is {wanted} ({At()})");
                var scroll = new[] { view._list, view._details }.FirstOrDefault(scroll => scroll.IsAncestorOf(row));
                // A page that was just opened takes some frames to lay its rows out, which can push a row out of its list again; a tap goes where the row stands at last.
                var (place, still) = (row!._button.GetGlobalRect(), 0);
                // frames: until the row has not moved for five, at most sixty
                for (var at = 0; at < 60 && still < 5; at++)
                {
                    scroll?.EnsureControlVisible(row);
                    await stage.Frames(1);
                    still = row._button.GetGlobalRect() == place ? still + 1 : 0;
                    place = row._button.GetGlobalRect();
                }
                require(still == 5 && (scroll?.GetGlobalRect().Grow(1) ?? new Rect2(Vector2.Zero, window.Size)).Encloses(row._button.GetGlobalRect()), $"{wanted} can be tapped: {row._button.GetGlobalRect()} ({At()})");
                await stage.Click(row._button, finger: true);
                return;
            }
            if (wanted.Spot is LauncherSpot.Choice or LauncherSpot.Action)
            {
                // The values and presses stand beside their line; left leads back out of those of the line before.
                if (stage.Focus is { Spot: LauncherSpot.Choice or LauncherSpot.Action }) await stage.Press(JoyButton.DpadLeft);
                await Reach(new(LauncherSpot.Line, Line: wanted.Line));
                await stage.Press(wanted.Spot == LauncherSpot.Choice ? JoyButton.A : JoyButton.DpadRight);
            }
            await Reach(wanted);
            await stage.Press(JoyButton.A);
        }

        async Task Reach(LauncherFocus wanted)
        {
            if (wanted.Spot == LauncherSpot.Line && stage.Focus is { Spot: LauncherSpot.Choice or LauncherSpot.Action }) await stage.Press(JoyButton.DpadLeft);
            // The likely way first, so that a long list is not gone through twice.
            var order = view.Rows.Select(row => (LauncherFocus?)row.Key).ToList();
            var down = order.IndexOf(wanted) > order.IndexOf(stage.Focus);
            foreach (var way in new[] { down ? JoyButton.DpadDown : JoyButton.DpadUp, down ? JoyButton.DpadUp : JoyButton.DpadDown })
                // frames: each turn is one press, at most one for each row
                for (var at = 0; at <= view.Rows.Count() && stage.Focus != wanted; at++) await stage.Press(way);
            require(stage.Focus == wanted, $"the cross reaches {wanted} ({At()})");
        }

        async Task Turn(LauncherPage page)
        {
            if (finger) await Take(new(LauncherSpot.Tab, (int)page));
            // frames: each turn is one press, at most one for each page
            else for (var at = 0; at < 10 && panel.PageShown != page; at++) await stage.Press(panel.PageShown > page ? JoyButton.LeftShoulder : JoyButton.RightShoulder);
            require(panel.PageShown == page, $"{page} opens ({At()})");
        }

        async Task Back()
        {
            var was = panel.PageShown;
            if (finger) await stage.Click(view._leave._button, finger: true);
            // frames: each turn is one press; in the list of folders B goes up one folder first, at most as many as a path of a test has
            else for (var at = 0; at < 20 && panel.PageShown == was; at++) await stage.Press(JoyButton.B);
            require(panel.PageShown != was, $"a way leads back out of {was} ({At()})");
        }

        try
        {
            // No game yet: the installer without its tool, then a copy that Steam has installed meanwhile.
            ShowLinux(stage, ExampleScreen(null, LauncherShowReason.FirstRun));
            await stage.Frames(4);
            await LauncherFitsForSelfTest(panel, $"Linux, no game, {hand}", require, pages: [LauncherPage.Play, LauncherPage.Game]);
            LauncherFocus Sentence(LauncherAsk ask) => new(LauncherSpot.Sentence, stage.Page.Sentences.ToList().FindLastIndex(sentence => sentence.Action?.Command.Ask == ask));
            await Take(Sentence(LauncherAsk.UnpackInstaller));
            require(stage.Asked.Contains("install") && stage.Page.Sentences.Any(sentence => sentence.Problem && sentence.Text.Contains("Heroic", StringComparison.Ordinal)), $"without innoextract the screen says what to do ({At()})");
            LauncherIsWhole(panel, window.Size, $"Linux, no innoextract, {hand}", require);
            await Take(Sentence(LauncherAsk.LookAgain));
            require(stage.Screen.CanPlay && stage.Screen.Folder!.Path == FoundByLook(pick), $"the look again finds the copy of Steam ({At()})");
            await Take(new(LauncherSpot.Play));
            require(stage.Asked[^1] == "play", $"Play starts ({At()})");

            // Every page, and of each line a value or its presses.
            foreach (var page in new[] { LauncherPage.Screen, LauncherPage.Hd, LauncherPage.HdEffects, LauncherPage.HdFonts, LauncherPage.Game, LauncherPage.Advanced })
            {
                var above = LauncherModel.Above(page);
                await Turn(above);
                if (above != page) { await Take(new(LauncherSpot.Line, Line: new(page == LauncherPage.HdEffects ? LauncherLineId.HdEffects : LauncherLineId.HdFonts))); require(panel.PageShown == page, $"{page} opens below {above} ({At()})"); }
                foreach (var key in stage.Page.Lines.Select(line => line.Key).ToArray())
                {
                    if (stage.Page.Line(key) is not { Refused.Length: 0 } line) continue;
                    var other = Enumerable.Range(0, line.Choices.Count).FirstOrDefault(at => at != line.Chosen && line.Choices[at] is { Refused.Length: 0, Asks: false }, -1);
                    if (other >= 0)
                    {
                        if (finger) await Take(new(LauncherSpot.Line, Line: key));
                        await Take(new(LauncherSpot.Choice, other, key));
                        require(stage.Page.Line(key)!.Chosen == other, $"{line.Name} takes {line.Choices[other].Name} ({At()})");
                        // Later lines need the glow, the animation and HD.
                        if (line.Choices[other].Name == "Off") await Take(new(LauncherSpot.Choice, line.Chosen, key));
                    }
                    for (var at = 0; at < line.Actions.Count; at++)
                    {
                        var (ask, before) = (line.Actions[at].Command.Ask, stage.Asked.Count);
                        if (finger) await Take(new(LauncherSpot.Line, Line: key));
                        if (line.Actions.Count > 1) await Take(new(LauncherSpot.Action, at, key));
                        else if (!finger) await Take(new(LauncherSpot.Line, Line: key));
                        if (ask == LauncherAsk.Reset)
                        {
                            require(panel._question.Asked is not null && stage.Asked.Count == before, $"Reset asks first ({At()})");
                            if (finger) await stage.Click(panel._question._keep, finger: true); else await stage.Press(JoyButton.B);
                            require(panel._question.Asked is null && stage.Asked.Count == before, $"the question is left without a reset ({At()})");
                        }
                        else if (panel.PageShown == LauncherPage.Folders) await Back();
                        else require(stage.Asked.Count > before, $"{line.Name}: {line.Actions[at].Text} is asked for ({At()})");
                        require(panel.PageShown == page && windows.Count == 0, $"{line.Name}: {line.Actions[at].Text} stays in the launcher ({At()})");
                    }
                }
                if (above != page) await Back();
            }

            // A folder out of the launcher's own list.
            await Turn(LauncherPage.Game);
            await Take(new(LauncherSpot.Line, Line: new(LauncherLineId.GameFolder)));
            require(panel.PageShown == LauncherPage.Folders && windows.Count == 0, $"the launcher's own list opens ({At()})");
            LauncherFocus Row(string text) => new(LauncherSpot.Line, Line: stage.Page.Lines.First(line => line.Name == text).Key);
            if (stage.Page.Lines.Any(line => line.Name == "Home")) await Take(Row("Home"));
            await Take(Row("Arcanum"));
            await Take(Row("Use this folder"));
            require(stage.Asked[^1] == "folder " + System.IO.Path.Combine(pick, "Arcanum") && panel.PageShown == LauncherPage.Game, $"the folder is picked: {stage.Asked[^1]} ({At()})");

            // The trackpad is a mouse: in the gaming mode it gets the list too, on the desktop the system's window where there is one.
            if (finger)
                foreach (var mode in new[] { true, false })
                {
                    gaming = mode;
                    windows.Clear();
                    await stage.Click(view.Row(new(LauncherSpot.Line, Line: new(LauncherLineId.GameFolder)))!._button);
                    var list = mode || !DisplayServer.HasFeature(DisplayServer.Feature.NativeDialogFile);
                    require(panel.PageShown == LauncherPage.Folders == list && windows.Count == (list ? 0 : 1), $"a mouse gets {(list ? "the list" : "the system's window")} with the gaming mode {mode} ({At()})");
                    if (list) await Back(); else windows[0].EmitSignal(AcceptDialog.SignalName.Canceled);
                }

            await Turn(LauncherPage.Play);
            await Take(new(LauncherSpot.Quit));
            require(stage.Asked[^1] == "quit", $"Quit ends the launcher: {string.Join(", ", stage.Asked.TakeLast(3))}, row {view.Row(new(LauncherSpot.Quit))?._button.GetGlobalRect()}, hovered {window.GuiGetHoveredControl()?.GetPath()}, dialog {panel.DialogOpen}, system windows {windows.Count} ({At()})");
        }
        finally { window.RemoveChild(panel); panel.QueueFree(); }
    }

    private async Task LauncherLinuxShots(SubViewport window, string directory, Action<bool, string> require)
    {
        if (System.Environment.GetEnvironmentVariable("ARC_LAUNCHER_LINUX_SHOTS") is not { Length: > 0 } folder) return;
        System.IO.Directory.CreateDirectory(folder);
        foreach (var linux in new[] { false, true })
        {
            var stage = LinuxStage(window, directory, linux, LauncherHand.Pad, []);
            async Task Shot(string name)
            {
                await stage.Frames(6);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                using var image = window.GetTexture().GetImage();
                require(image.SavePng(System.IO.Path.Combine(folder, $"{(linux ? "linux" : "others")}-{name}.png")) == Error.Ok, "a picture of the launcher is saved");
            }
            ShowLinux(stage, ExampleScreen(null, LauncherShowReason.FirstRun));
            await stage.Press(JoyButton.DpadDown); await stage.Press(JoyButton.DpadDown); await Shot("no-game");
            stage.Screen.InstallToolMissing(linux ? GameFolderPlatformKind.Linux : GameFolderPlatformKind.MacOS); stage.Panel.Render(stage.Screen); await Shot("no-innoextract");
            ShowLinux(stage, ExampleScreen(ExampleGame(linux ? SteamOfDeck : ExampleFolder)));
            await Shot("ready"); // The picture of docs/player/steamos.md
            stage.Panel.Open(LauncherPage.Game); await stage.Frames(4);
            // frames: each turn is one press, at most as many as the page has lines
            for (var at = 0; at < 8 && stage.Focus?.Line.Id != LauncherLineId.SteamCopy; at++) await stage.Press(JoyButton.DpadDown);
            await Shot("game");
            window.RemoveChild(stage.Panel); stage.Panel.QueueFree();
        }
    }
}
