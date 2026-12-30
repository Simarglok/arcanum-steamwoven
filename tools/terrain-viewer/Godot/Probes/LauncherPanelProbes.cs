using Arcanum.Presentation.Launcher;
using Arcanum.Session;
using Arcanum.Session.Launcher;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>What the smoke stages and the self-test read from <see cref="LauncherPanel"/> and press on it; kept out of the player's game.</summary>
internal static class LauncherPanelProbes
{
    /// <summary>What the launcher says, one text for each thing, as the model gives it for the state on the screen; that the screen draws it is the matter of <c>LauncherScreenForSelfTest</c>. A place never changes its number.</summary>
    internal static IReadOnlyList<string> LinesForSelfTest(this LauncherPanel self)
    {
        if (self.State is not { } state) return ["closed"];
        var (screen, game) = (state.Screen, state.Game);
        string Value(LauncherPage page, LauncherLineId id) => LauncherModel.Page(page, state).Line(new(id)) is { Refused: "" } line ? line.Value : "hidden";
        var rules = LauncherModel.Page(LauncherPage.Game, state).Line(new(LauncherLineId.Rules))!;
        return
        [
            screen.ReasonText, screen.FileText, screen.FolderText,
            "Rules: " + string.Join(" ", rules.Choices.Select((choice, at) => at == rules.Chosen ? $"[{choice.Name}]" : choice.Name)),
            "Show at every start: " + (Value(LauncherPage.Advanced, LauncherLineId.ShowScreen) == "At every start" ? "on" : "off"), screen.Notice ?? "", "Debug mode: " + Value(LauncherPage.Advanced, LauncherLineId.DebugMode).ToLowerInvariant(),
            "Installer: " + (screen.Busy ? "unpacking" : "idle") + (screen.Busy ? ", cancel shown" : ""),
            "HD: " + Value(LauncherPage.Hd, LauncherLineId.Hd), "HD pack: " + Value(LauncherPage.Hd, LauncherLineId.HdSource), state.HdReads + (state.HdProblem.Length > 0 ? " | " + state.HdProblem : ""),
            "World zoom: " + Value(LauncherPage.Screen, LauncherLineId.WorldZoom),
            "Separate rendering thread: " + (Value(LauncherPage.Advanced, LauncherLineId.DrawingThread) == "Separate" ? "on" : "off"),
            "Skip start-up movies: " + (Value(LauncherPage.Game, LauncherLineId.StartupMovies) == "Skip" ? "on" : "off"),
            "Steam steps: " + (screen.SteamGuideOpen ? "shown" : "hidden"),
            "HD text font: " + (game.HdInterface ? HdTextFontChoices.Label(screen.Settings.HdTextFont) : "hidden"),
            "Steam status: " + self._steamStatus.Text, self._steamTargetLabel.Text, "Steam remark: " + self._steamRemark.Text,
            "Monitor: " + Value(LauncherPage.Screen, LauncherLineId.Monitor), "Screen: " + Value(LauncherPage.Screen, LauncherLineId.PictureShape), "Window: " + Value(LauncherPage.Screen, LauncherLineId.Window),
        ];
    }

    /// <summary>A press of a row that is on the screen, as the mouse, a key and the pad give it.</summary>
    internal static void PressForSelfTest(this LauncherPanel self, LauncherFocus at)
    {
        var row = self._view.Row(at) ?? throw new InvalidOperationException($"launcher: no row {at} on {self.PageShown}, only {string.Join(", ", self._view.Rows.Select(row => row.Key))}");
        row._button.GrabFocus();
        row._button.EmitSignal(BaseButton.SignalName.Pressed);
    }

    /// <summary>The line <paramref name="line"/> of a page is pressed.</summary>
    internal static void PressLineForSelfTest(this LauncherPanel self, LauncherPage page, LauncherLineId line)
    {
        self.Open(page);
        self.PressForSelfTest(new(LauncherSpot.Line, Line: new(line)));
    }

    /// <summary>The page is opened, its line gets the focus and the value at <paramref name="at"/> is pressed.</summary>
    internal static void TakeForSelfTest(this LauncherPanel self, LauncherPage page, LauncherLineId line, int at)
    {
        self.Open(page);
        self._view.Row(new(LauncherSpot.Line, Line: new(line)))!._button.GrabFocus();
        self.PressForSelfTest(new(LauncherSpot.Choice, at, new(line)));
    }

    internal static void RulesForSelfTest(this LauncherPanel self, RuleMode mode) => self.TakeForSelfTest(LauncherPage.Game, LauncherLineId.Rules, Array.IndexOf(Enum.GetValues<RuleMode>(), mode));
    internal static void ShowAtStartForSelfTest(this LauncherPanel self, bool on) => self.TakeForSelfTest(LauncherPage.Advanced, LauncherLineId.ShowScreen, on ? 1 : 0);
    internal static void DebugModeForSelfTest(this LauncherPanel self, bool on) => self.TakeForSelfTest(LauncherPage.Advanced, LauncherLineId.DebugMode, on ? 1 : 0);
    internal static void HoldToQuitForSelfTest(this LauncherPanel self, bool on) => self.TakeForSelfTest(LauncherPage.Advanced, LauncherLineId.HoldToQuit, on ? 1 : 0);
    internal static void RenderThreadForSelfTest(this LauncherPanel self, bool on) => self.TakeForSelfTest(LauncherPage.Advanced, LauncherLineId.DrawingThread, on ? 1 : 0);
    internal static void SkipStartupMoviesForSelfTest(this LauncherPanel self, bool on) => self.TakeForSelfTest(LauncherPage.Game, LauncherLineId.StartupMovies, on ? 1 : 0);
    internal static void MonitorForSelfTest(this LauncherPanel self, int index) => self.TakeForSelfTest(LauncherPage.Screen, LauncherLineId.Monitor, index);
    internal static void PressWindowForSelfTest(this LauncherPanel self, int line) => self.TakeForSelfTest(LauncherPage.Screen, LauncherLineId.Window, line);
    internal static void LookForUpdatesForSelfTest(this LauncherPanel self, bool on) => self.TakeForSelfTest(LauncherPage.Advanced, LauncherLineId.LookForBuilds, on ? 1 : 0);
    internal static void InstallRequestForSelfTest(this LauncherPanel self) => self.PressLineForSelfTest(LauncherPage.Game, LauncherLineId.GogInstaller);
    internal static void HdTextFontForSelfTest(this LauncherPanel self, HdTextFontChoice choice) => self._fonts.AskForSelfTest(screen => screen.SetHdTextFont(choice));

    /// <summary>The sentence of the first page whose button has the text <paramref name="button"/>.</summary>
    internal static LauncherFocus? SentenceForSelfTest(this LauncherPanel self, string button)
    {
        var sentences = LauncherModel.Page(LauncherPage.Play, self.State!).Sentences;
        for (var at = 0; at < sentences.Count; at++) if (sentences[at].Action?.Text == button) return new(LauncherSpot.Sentence, at);
        return null;
    }

    internal static IReadOnlyList<string> ChoicesForSelfTest(this LauncherPanel self, LauncherPage page, LauncherLineId line, bool offered = false)
        => [.. LauncherModel.Page(page, self.State!).Line(new(line))?.Choices.Where(choice => !offered || choice.Refused.Length == 0).Select(choice => choice.Name) ?? []];

    /// <summary>The prompts as one line.</summary>
    internal static string PromptsForSelfTest(this LauncherPanel self) => string.Join("   ", self.PromptsNow.Select(prompt => string.Join(' ', prompt.Signs) + " " + prompt.Text));

    /// <summary>A page with controls of its own: the size its lines ask for and the size shown at once.</summary>
    internal static (Vector2 Content, Vector2 View) KeptForSelfTest(this LauncherPanel self) => (self._view._keptScroll.GetChild<Control>(0, true).GetCombinedMinimumSize(), self._view._keptScroll.Size);
}
