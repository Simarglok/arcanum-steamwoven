using Arcanum.Input;
using Arcanum.Presentation;
using Arcanum.Presentation.Launcher;
using Arcanum.Presentation.Pad;
using Godot;

namespace Arcanum.TerrainViewer;

// The line Theme of the launcher, with the host's own wiring and the settings file: every device changes it, it is the line of the game's options, the launcher is drawn in the other theme at once and nothing on it moves,
// Auto follows the device, and without the kit the line stays and says why nothing changes. (ARC-UI-7054)
public partial class ViewerToolsApp
{
    private async Task LauncherThemeForSelfTest(string settingsFile, Action<bool, string> require)
    {
        var (before, real, device) = (_gameSettings, PadKitFiles.Mode, new DeviceForSelfTest());
        var line = new LauncherLineKey(LauncherLineId.Theme);
        PadKitFiles.Mode = new PadThemeMode(device);
        PadTheme Stored() => new GameSettingsStore(false).Load().PadPreferences.Theme;
        // There is one theme for the process. The main client, which runs the self-tests, would follow its own settings in every frame, so it rests; this one has its frames switched off and follows the theme here as in a frame of its own.
        var main = GetTree().CurrentScene;
        var ran = main?.IsProcessing() == true;
        main?.SetProcess(false);
        // A window has one focus for all its viewports: the launcher that is open beside that of the test would take it in every frame, and a press of the mouse ends when its button loses it.
        _launcherPanel?.SetProcess(false);
        GetTree().ProcessFrame += SyncControllerPrompts;
        try
        {
            // The largest text, so that the list is longer than its place.
            SaveGameSettings(_gameSettings with { PadPreferences = _gameSettings.PadPreferences with { Theme = PadTheme.Wood, TextSize = PadTextSize.Largest } });
            await WithLauncherStage(new LauncherKit(), async stage =>
            {
                var (panel, view) = (stage.Panel, stage.Panel._view);
                var host = new LauncherHdSettings(panel, LauncherHdPort());
                host.Open(); await stage.Frames(4);
                LauncherRow Line() => view.Row(new(LauncherSpot.Line, Line: line))!;
                // Chosen, stored, in the game's own options and on the screen; the hand clock stands still, so nothing rested.
                async Task Is(PadTheme chosen, string drawn, string by)
                {
                    await LauncherWaitForSelfTest(() => panel.Kit.Settled && panel.Kit.Parts?.Kit.Theme == drawn, $"{by}: the launcher is not drawn in {drawn}", require);
                    await stage.Frames();
                    require(stage.Page.Line(line)!.Chosen == (int)chosen && Stored() == chosen && _gameSettings.PadPreferences.Theme == chosen && PadKitFiles.Theme == drawn,
                        $"{by}: {chosen} is chosen, stored and the game's: {stage.Page.Line(line)!.Value}, {Stored()}, {_gameSettings.PadPreferences.Theme}, {PadKitFiles.Theme}");
                    var ink = panel.Kit.Parts!.Kit.Ink("title");
                    require(((Label)view.FindChild("DetailsTitle", true, false)).GetThemeColor("font_color") == Color.Color8(ink.R, ink.G, ink.B, ink.A), $"{by}: the texts have the ink of {drawn}");
                }
                panel.Open(LauncherPage.Screen); await stage.Frames(4);
                await LauncherWaitForSelfTest(() => panel.Kit.Settled, "the parts for the largest text are not made", require);
                require(stage.Page.Lines[^1].Key == line, "Theme is the last line of the page Screen: " + stage.Page.Lines[^1].Key);
                for (var down = 1; down < stage.Page.Lines.Count; down++) await stage.Press(JoyButton.DpadDown);
                require(stage.Focus == new LauncherFocus(LauncherSpot.Line, Line: line), "the cross leads to it: " + stage.Focus);
                PageStood Now() => new(panel.PageShown, stage.Focus, view._list.ScrollVertical, view._details.ScrollVertical, Line().GetGlobalRect());
                var still = Now();

                await stage.Press(JoyButton.DpadRight); await Is(PadTheme.Glass, PadThemes.Glass, "the pad");
                require(Now() == still, $"page, focus and places stay: {Now()}, not {still}");
                await stage.Hit(Key.Left); await Is(PadTheme.Wood, PadThemes.Wood, "the keys");
                require(Now() == still, $"and the way back: {Now()}, not {still}");
                await stage.Press(JoyButton.A); await stage.Press(JoyButton.DpadDown); await stage.Press(JoyButton.A); await Is(PadTheme.Glass, PadThemes.Glass, "A on a choice");
                stage.Pad = null;
                foreach (var (finger, at, drawn) in new[] { (false, PadTheme.Wood, PadThemes.Wood), (true, PadTheme.Glass, PadThemes.Glass) })
                {
                    var choice = view.Row(new(LauncherSpot.Choice, (int)at, line))!;
                    view._details.EnsureControlVisible(choice); await stage.Frames();
                    var stands = $"{choice.GetGlobalRect()}, seen {view._details.GetGlobalRect()}, scrolled {view._details.ScrollVertical}";
                    await stage.Click(choice, finger);
                    require(stage.Page.Line(line)!.Chosen == (int)at, $"{(finger ? "a finger" : "the mouse")} takes {at}: the choice stood at {stands}; now {choice.GetGlobalRect()}, under the mouse {stage.Window.GuiGetHoveredControl()?.GetPath()}, focus {stage.Focus}");
                    await Is(at, drawn, finger ? "a finger" : "the mouse");
                }
                require(System.IO.File.ReadAllText(settingsFile).Contains("pad theme=glass", StringComparison.Ordinal), "it lies in the file with the options of the game");

                // The other way round: the plan of the game's options, and the launcher that opens next.
                panel.CloseView();
                SaveGameSettings(AreaOptionChange.Plan(_gameSettings, AreaOption.PadTheme, (int)PadTheme.Wood).Settings!);
                host.Open(); panel.Render(stage.Screen); panel.Open(LauncherPage.Screen); await stage.Frames(4);
                await Is(PadTheme.Wood, PadThemes.Wood, "the game's options");

                // Auto by a device of the test's own.
                panel.TakeForSelfTest(LauncherPage.Screen, LauncherLineId.Theme, (int)PadTheme.Auto); await Is(PadTheme.Auto, PadThemes.Wood, "Auto by day");
                // On a page that is longer than its place, and not that of the line: what is scrolled stays too.
                stage.Pad = GlyphFamily.Xbox; panel.Open(LauncherPage.Hd); await stage.Frames(); panel.Open(LauncherPage.HdFonts); await stage.Frames(4);
                // The first line with more fonts than its place has room for, both scrolled by the player's own hand.
                foreach (var key in stage.Page.Lines.Select(font => font.Key).ToArray())
                {
                    view.Row(new(LauncherSpot.Line, Line: key))!._button.GrabFocus(); await stage.Frames();
                    (view._list.ScrollVertical, view._details.ScrollVertical) = (60, 30); await stage.Frames();
                    if (view._details.ScrollVertical > 0) break;
                }
                (LauncherPage, LauncherFocus?, int, int) Scrolled() => (panel.PageShown, stage.Focus, view._list.ScrollVertical, view._details.ScrollVertical);
                var stood = Scrolled();
                require(stood is { Item1: LauncherPage.HdFonts, Item3: > 0, Item4: > 0 }, $"the list and the details are scrolled: {stood}");
                device.Dark = true; device.Changed!();
                await LauncherWaitForSelfTest(() => panel.Kit.Parts?.Kit.Theme == PadThemes.Glass, "the launcher does not follow the device on the page of the fonts", require);
                await stage.Frames(4);
                require(Scrolled() == stood, $"page, focus and scrolled lists stay: {Scrolled()}, not {stood}");
                panel.Open(LauncherPage.Screen); await stage.Frames(); view.Row(new(LauncherSpot.Line, Line: line))!._button.GrabFocus(); await stage.Frames();
                await Is(PadTheme.Auto, PadThemes.Glass, "Auto while the device is dark");
                const string untold = "This device does not tell, so it is Brass and Wood.";
                string Help() => ((Label)view.FindChild("Help", true, false)).Text;
                require(!Help().Contains(untold, StringComparison.Ordinal), "a device that tells has no such help: " + Help());
                (device.Dark, device.Tells) = (false, false); device.Changed!(); await stage.Frames(2); await Is(PadTheme.Auto, PadThemes.Wood, "Auto where the device does not tell");
                require(Help().Contains(untold, StringComparison.Ordinal), "the help of Auto says so: " + Help());
            });
            // Without the kit the line stays, and can be changed for the game.
            await WithLauncherStage(new LauncherKit(_ => null, _ => { }), async stage =>
            {
                new LauncherHdSettings(stage.Panel, LauncherHdPort()).Open(); await stage.Frames();
                stage.Panel.TakeForSelfTest(LauncherPage.Screen, LauncherLineId.Theme, (int)PadTheme.Glass); await stage.Frames();
                require(stage.Panel.Kit.Parts is null && Stored() == PadTheme.Glass && ((Label)stage.Panel._view.FindChild("Help", true, false)).Text.StartsWith("This build has only the plain look.", StringComparison.Ordinal),
                    "without the kit the help says that there is only the plain look");
            });
        }
        finally
        {
            SaveGameSettings(before);
            PadKitFiles.Mode = real;
            SyncControllerPrompts();
            GetTree().ProcessFrame -= SyncControllerPrompts;
            main?.SetProcess(ran);
            _launcherPanel?.SetProcess(true);
        }
        GD.Print("ARC-UI-7054 self-test launcher theme PASS pad, keys, mouse and finger, one setting both ways, at once with page, focus and scrolled lists in place, Auto, without the kit");
    }

    private readonly record struct PageStood(LauncherPage Page, LauncherFocus? Focus, int List, int Details, Rect2 Place);
}
