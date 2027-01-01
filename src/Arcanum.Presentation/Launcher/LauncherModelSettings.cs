using Arcanum.Input;
using Arcanum.Presentation.Steamwoven;
using Arcanum.Session.Launcher;

namespace Arcanum.Presentation.Launcher;

// The pages Screen, HD, Game and Advanced.
public static partial class LauncherModel
{
    private static readonly string[] WindowModes = ["Fullscreen", "Fullscreen (Windowed)", "Windowed"];
    private const string NeedsHd = "Needs HD On.";

    private static LauncherLine Values(LauncherLineId id, string name, IReadOnlyList<LauncherChoice> choices, int chosen, string help = "", string refused = "", int number = 0)
        => new(new(id, number), name, chosen >= 0 && chosen < choices.Count ? choices[chosen].Name : "") { Choices = choices, Chosen = chosen < choices.Count ? chosen : -1, Help = help, Refused = refused };

    private static LauncherLine Switch(LauncherLineId id, string name, bool on, string help, Func<LauncherSettings, bool, LauncherSettings>? stores = null, string off = "Off", string yes = "On", string offHelp = "", string onHelp = "", string refused = "")
        => Values(id, name, [new(off, offHelp) { Stores = stores is null ? null : settings => stores(settings, false) }, new(yes, onHelp) { Stores = stores is null ? null : settings => stores(settings, true) }], on ? 1 : 0, help, refused);

    private static LauncherLine Does(LauncherLineId id, string name, string value, string help, params LauncherAction[] actions) => new(new(id), name, value) { Help = help, Actions = actions };

    private static List<LauncherLine> ScreenLines(LauncherState state)
    {
        var needs = state.Game.HdInterface ? "" : NeedsHd;
        var lines = new List<LauncherLine>
        {
            Values(LauncherLineId.Window, "Window",
            [
                new(WindowModes[0], "The game alone on the screen; the system's bars stay away."),
                new(WindowModes[1], "A window without borders over the whole screen; the system's bars and overlays can come over the game."),
                new(WindowModes[2], "An ordinary window."),
            ], state.Window, state.WithKeys ? "F11 does the same in the game." : ""),
        };
        if (state.Monitors.Shown)
            lines.Add(Values(LauncherLineId.Monitor, "Monitor",
                [.. state.Monitors.Lines.Select(line => new LauncherChoice(line.Text) { Stores = settings => settings with { Display = settings.Display with { Monitor = line.Choice } } })],
                state.Monitors.Chosen, "The monitor the game opens on; Play moves the window there."));
        lines.Add(Values(LauncherLineId.WorldZoom, "World zoom",
            [.. Enumerable.Range(0, SteamwovenWorldZoom.MaxStep + 1).Select(step => new LauncherChoice(step == 0 ? "Auto" : $"{step}x", step == 0 ? "As large as fits the interface." : "")
                { Refused = step > state.WorldZoomCap ? "Needs a larger window." : "" })],
            Math.Clamp(state.Game.WorldZoomStep, 0, SteamwovenWorldZoom.MaxStep), "How large the world is drawn.", needs));
        lines.Add(Values(LauncherLineId.PictureShape, "Picture shape",
            [new("Full width", "The world fills the whole window."), new("Original 4:3", "The original's screen with black bars, for mouse and keyboard.")],
            (int)state.Game.HdScreen, state.Hand == LauncherHand.Pad ? "With the gamepad in hand the game always fills the window." : "", needs));
        // In the order of PadTheme.
        lines.Add(Values(LauncherLineId.Theme, "Theme",
            [new("Brass and Wood"), new("Dark Glass"), new("Auto", state.DeviceTells ? "" : "This device does not tell, so it is Brass and Wood.")],
            (int)state.Game.PadPreferences.Theme, (state.Plain ? "This build has only the plain look. " : "") + "The look of this launcher and of the game's gamepad pages. Auto is dark while this device is in dark mode."));
        return lines;
    }

    private static List<LauncherLine> HdLines(LauncherState state)
    {
        var (game, archive, needs) = (state.Game, state.Archive, state.Game.HdInterface ? "" : NeedsHd);
        var ended = archive is { Working: false, Message.Length: > 0 } ? archive.Message + " " : "";
        return
        [
            Switch(LauncherLineId.Hd, "HD", game.HdInterface, "", offHelp: "Only the original look; the game cannot switch HD on.",
                onHelp: "HD pictures, fonts and light." + (state.WithKeys ? " H in the game shows the original look for comparison." : "")),
            Does(LauncherLineId.InstalledHd, "Installed HD", archive?.InstalledDate is { } date ? "of " + LauncherHdArchiveScreen.Date(date) : "none",
                ended + "Installs the HD from steamwoven-hd.zip, made on another of your devices. The old one stays until the new one is whole.",
                new LauncherAction(archive is { Working: false } ? archive.Button : "Install from archive…", new(LauncherAsk.InstallHd))) with
                { Refused = archive is null ? "This run installs no HD." : "", Problem = archive is { MessageIsProblem: true } },
            Does(LauncherLineId.HdArchives, "HD archives", archive?.FolderLine ?? "none", "The folder where the launcher looks for a newer HD each time it opens. It installs nothing by itself.",
                archive is { HasFolder: true } ? [new("Change…", new(LauncherAsk.ChooseHdArchives)), new("Forget", new(LauncherAsk.ForgetHdArchives))] : [new("Choose folder…", new(LauncherAsk.ChooseHdArchives))]) with
                { Refused = archive is null ? "This run installs no HD." : "" },
            Values(LauncherLineId.HdSource, "HD source",
                [new("Auto", "Takes the installed HD, wherever it is."), new("Game", "Only the HD beside the game."), new("Custom", "Asks for a folder and reads the HD from it.") { Asks = true }],
                (int)game.HdPackSource, ("Read at the next start. " + (game.HdInterface ? state.HdReads : "")).TrimEnd()),
            new(new(LauncherLineId.HdEffects), "HD effects", game.HdEffects.Glow ? "glow on" : "glow off")
                { Opens = LauncherPage.HdEffects, Refused = needs, Help = "The glow of the bottom strip and the light of the world, with a live sample." },
            new(new(LauncherLineId.HdFonts), "HD fonts", $"{AreaHdFontPlaces.Standard.Count + 1} places")
                { Opens = LauncherPage.HdFonts, Refused = needs, Help = "The font of each place of the interface, with a sample of each." },
        ];
    }

    private static List<LauncherLine> GameLines(LauncherState state)
    {
        var (screen, settings) = (state.Screen, state.Screen.Settings);
        var lines = new List<LauncherLine>
        {
            Does(LauncherLineId.GameFolder, "Game folder", screen.Folder is { Path: var path } ? Short(path) : "none found",
                screen.Folder is { } folder ? Check(folder) : "Pick the folder of the installed game. " + OnlyRead, ChooseFolder) with { Problem = screen.Folder is not { Ready: true }, Whole = screen.Folder?.Path ?? "" },
        };
        for (var at = 0; at < screen.Candidates.Count; at++)
            if (screen.Candidates[at] is var found && found.Path != screen.Folder?.Path)
                lines.Add(new(new(LauncherLineId.AlsoFound, at), "Also found", Short(found.Path))
                    { Whole = found.Path, Help = $"Another folder with a game that can be opened ({LauncherScreen.Origin(found.Origin)}). " + Sentence(LauncherScreen.Describe(found)), Actions = [new("Use this one", new(LauncherAsk.UseCandidate, at))] });
        lines.Add(Does(LauncherLineId.GogInstaller, "GOG installer", "setup_arcanum_….exe", "Unpacks your GOG installer into a new folder with the free innoextract tool. The installer is not changed.", Unpack));
        if (state.Linux) lines.Add(Does(LauncherLineId.SteamCopy, "Steam copy", "installed by Steam", SteamOfLinux + " Copies of Heroic and Lutris are found too.", LookAgain));
        else lines.Add(new(new(LauncherLineId.SteamCopy), "Steam copy", "your own copy")
            { Opens = LauncherPage.Steam, Help = "Four steps with the Steam console; the launcher notices the download and copies the game." });
        lines.Add(Values(LauncherLineId.Rules, "Rules",
        [
            .. Enum.GetValues<Session.RuleMode>().Select(mode => new LauncherChoice(mode.ToString(), mode == Session.RuleMode.Original ? "The retail 1.0.7.4 rules, bugs included." : "The original game with the recorded fixes.")
                { Stores = stored => stored with { Rules = mode } }),
        ], Array.IndexOf(Enum.GetValues<Session.RuleMode>(), settings.Rules), "Can also be changed in the game's Options."));
        lines.Add(Switch(LauncherLineId.StartupMovies, "Start-up movies", settings.SkipStartupMovies, "The three movies before the main menu. Every other movie plays as before.",
            (stored, on) => stored with { SkipStartupMovies = on }, "Play", "Skip"));
        return lines;
    }

    private static List<LauncherLine> AdvancedLines(LauncherState state)
    {
        var settings = state.Screen.Settings;
        var newest = state.Update is { State: LauncherUpdateState.UpToDate };
        return
        [
            Switch(LauncherLineId.ShowScreen, "Show this screen", settings.ShowAtStart, HowToOpen(state.Hand, state.Pad), (stored, on) => stored with { ShowAtStart = on }, "When needed", "At every start",
                "At the first start, when something is missing or a new build is out."),
            Switch(LauncherLineId.LookForBuilds, "Look for new builds", settings.LookForUpdates, "Asks GitHub once at every start. Nothing is downloaded without your press."),
            Does(LauncherLineId.ThisBuild, "This build", BuildOf(state) + (newest ? ": the newest" : ""), (newest ? "This is the newest build. " : "") + "The page of the builds, for an install by hand.", BuildPage),
            Switch(LauncherLineId.HoldToQuit, "Hold to quit", settings.HoldToQuit, state.WithKeys ? $"Holding Alt+F4{(state.Linux ? "" : " (Cmd+Q on a Mac)")} quits without the question." : "For the keyboard: holding the keys that close the window quits without the question.",
                (stored, on) => stored with { HoldToQuit = on }),
            Switch(LauncherLineId.DrawingThread, "Drawing thread", settings.SeparateRenderThread, state.ThreadRefusal ?? "",
                (stored, on) => stored with { SeparateRenderThread = on }, "Safe", "Separate",
                state.ThreadRefusal is null ? "The safe way to draw." : "", state.ThreadRefusal is null ? "Faster, but experimental: it may crash. The game restarts once." : ""),
            Switch(LauncherLineId.DebugMode, "Debug mode", settings.DebugMode, "For testing, not for play: every area of the world map is open." + (state.WithKeys ? " W travels there." : ""), (stored, on) => stored with { DebugMode = on }),
            Does(LauncherLineId.Reset, "Reset settings", "all but folder, monitor and HD", "Puts the settings back to their defaults. " + ResetQuestionOf(state.Screen).Text, ToReset),
        ];
    }

    /// <summary>How this screen is opened at a start that would pass it over. View is named for the pad and, since a player without a pad in hand may have one, beside Shift too; Shift only while there is a keyboard to press it.</summary>
    public static string HowToOpen(LauncherHand hand, GlyphFamily pad = GlyphFamily.Xbox) => hand is LauncherHand.Keys or LauncherHand.Mouse
        ? "Shift, or View on a gamepad, held while the game starts always opens this screen."
        : $"{(hand == LauncherHand.Pad ? ControllerGlyphs.Label(pad, ControllerButtons.View) : "View on a gamepad")} held while the game starts always opens this screen.";
}
