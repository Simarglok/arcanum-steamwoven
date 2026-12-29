using Arcanum.Presentation.Steamwoven;
using Arcanum.Presentation;
using Arcanum.Session.Launcher;
using Arcanum.Session;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="LauncherPanel"/>; kept out of the player's game.</summary>
internal static class LauncherPanelProbes
{
    /// <summary>The screen's lines: reason, file, folder, rules (the chosen one in brackets), show at start, notice, then the debug mode.</summary>
    internal static IReadOnlyList<string> LinesForSelfTest(this LauncherPanel self) =>
    [
        self._reason.Text, self._file.Text, self._folder.Text,
        "Rules: " + string.Join(" ", self._rules.GetChildren().OfType<Button>().Select(button => button.ButtonPressed ? $"[{button.Text}]" : button.Text)),
        "Show at every start: " + (self._showAtStart.ButtonPressed ? "on" : "off"), self._notice.Text, "Debug mode: " + (self._debugMode.ButtonPressed ? "on" : "off"),
        "Installer: " + (self._busy ? "unpacking" : "idle") + (self._install.Disabled ? ", install off" : ", install on") + (self._cancelInstall.Visible ? ", cancel shown" : ""),
        // ARC-UI-143: appended after the lines above, so their numbers stay.
        "HD: " + LauncherPanel.Chosen(self._hd1), "HD pack: " + LauncherPanel.Chosen(self._hdPack), self._hdNote.Text,
        // ARC-UI-3059: appended, so the numbers above stay. ARC-UI-3142: shown only with HD On.
        "World zoom: " + (self._hdZoom.Visible ? LauncherPanel.Chosen(self._hdZoom) : "hidden"),
        // ARC-RENDER-3420: appended, so the numbers above stay.
        "Separate rendering thread: " + (self._renderThread.ButtonPressed ? "on" : "off"),
        // ARC-UI-3453: appended, so the numbers above stay.
        "Skip start-up movies: " + (self._skipStartupMovies.ButtonPressed ? "on" : "off"),
        // ARC-DEV-3515: appended, so the numbers above stay.
        "Steam steps: " + (self._steamGuide.Visible ? "shown" : "hidden"),
        // The stored choice, on the tab "HD fonts" with HD On only; its place among the lines stays. (ARC-UI-4332, ARC-UI-6532)
        "HD text font: " + (self.Hd.Hd ? HdTextFontChoices.Label(self._shown.HdTextFont) : "hidden"),
        // ARC-DEV-3519: appended, so the numbers above stay.
        "Steam status: " + self._steamStatus.Text, self._steamTargetLabel.Text, "Steam remark: " + self._steamRemark.Text,
        // ARC-UI-5789: appended, so the numbers above stay; hidden with one monitor attached.
        "Monitor: " + (self._monitor.Visible ? self._monitor.GetItemText(self._monitor.Selected) : "hidden"),
        // Appended, so the numbers above stay; shown only with HD On. (ARC-UI-6535)
        "Screen: " + (self._screen.IsVisibleInTree() ? self._screen.GetItemText(self._screen.Selected) : "hidden"),
        // Appended, so the numbers above stay. (ARC-UI-6650)
        "Window: " + LauncherPanel.Chosen(self._window),
    ];

    internal static void HdTextFontForSelfTest(this LauncherPanel self, HdTextFontChoice choice) => self._fonts.AskForSelfTest(screen => screen.SetHdTextFont(choice));

    /// <summary>A press of the button itself, as the mouse, a key and the pad give it. (ARC-UI-6650)</summary>
    internal static void PressWindowForSelfTest(this LauncherPanel self, bool fullscreen)
        => self._window.GetChildren().OfType<Button>().ElementAt(fullscreen ? 0 : 1).EmitSignal(BaseButton.SignalName.Pressed);

    /// <summary>The names of the controls an arrow or the pad's cross reaches from the last rules button to the right and back. (ARC-UI-6650)</summary>
    internal static (string? There, string? Back) WindowFocusForSelfTest(this LauncherPanel self)
    {
        var right = self._rules.GetChildren().OfType<Button>().Last().FindValidFocusNeighbor(Side.Right);
        return (right?.Name.ToString(), right?.FindValidFocusNeighbor(Side.Left)?.Name.ToString());
    }

    internal static void OpenMonitorsForSelfTest(this LauncherPanel self) => self._monitor.ShowPopup();
    internal static void CloseMonitorsForSelfTest(this LauncherPanel self) => self._monitor.GetPopup().Hide();
    internal static IReadOnlyList<string> MonitorsForSelfTest(this LauncherPanel self) => [.. Enumerable.Range(0, self._monitor.ItemCount).Select(self._monitor.GetItemText)];

    internal static bool HdEnabledForSelfTest(this LauncherPanel self) => !self._hd1.GetChildren().OfType<Button>().First().Disabled;

    /// <summary>The labels of the zoom row's buttons that are enabled (the steps the window offers, after Auto).</summary>
    internal static IReadOnlyList<string> HdWorldZoomEnabledForSelfTest(this LauncherPanel self) => self._hdZoom.GetChildren().OfType<Button>().Where(button => button is not CheckBox && !button.Disabled).Select(button => button.Text).ToArray();

    internal static string CancelTextForSelfTest(this LauncherPanel self) => self._cancelInstall.Text;

    /// <summary>ARC-UI-3432: the panel's rectangle, the size its lines ask for and the size shown at once.</summary>
    internal static (Rect2 Panel, Vector2 Content, Vector2 View) LayoutForSelfTest(this LauncherPanel self) => (self._panel.GetRect(), self._contents.GetCombinedMinimumSize(), self._scroll.Size);

    internal static void ScrollForSelfTest(this LauncherPanel self, bool toEnd) => self._scroll.ScrollVertical = toEnd ? (int)self._scroll.GetVScrollBar().MaxValue : 0;

    /// <summary>The end of the help text, the screen's last line, is inside the shown part.</summary>
    internal static bool LastLineShownForSelfTest(this LauncherPanel self) => self._hint.GetGlobalRect().End.Y <= self._scroll.GetGlobalRect().End.Y + 1;
}
