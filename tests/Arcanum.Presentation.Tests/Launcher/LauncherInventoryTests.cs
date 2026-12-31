using Arcanum.Data.Hd;
using Arcanum.Presentation.Launcher;
using Arcanum.Presentation.Pad;
using Arcanum.Session.Launcher;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Presentation.Tests.Launcher.LauncherKit;

namespace Arcanum.Presentation.Tests.Launcher;

/// <summary>Every row of the table "Inventory" of docs/ui/console-interface/launcher.md has its place in the model, or is one of the two that are dropped. A new row, or one with other words, needs its check here. (ARC-UI-6743)</summary>
[TestClass]
public sealed class LauncherInventoryTests
{
    private const LauncherPage First = LauncherPage.Play, Picture = LauncherPage.Screen, Hd = LauncherPage.Hd, Game = LauncherPage.Game, Advanced = LauncherPage.Advanced;

    private static bool Says(LauncherState state, string words, LauncherAsk? ask, bool problem = false)
        => LauncherModel.Page(First, state).Sentences.Any(sentence => sentence.Text.Contains(words, StringComparison.Ordinal) && sentence.Action?.Command.Ask == ask && sentence.Problem == problem);

    private static bool Does(LauncherPage page, LauncherState state, LauncherLineId id, params LauncherAsk[] asks)
        => Line(page, state, id) is { Help.Length: > 0 } line && line.Actions.Select(action => action.Command.Ask).SequenceEqual(asks);

    private static bool Has(LauncherPage page, LauncherState state, LauncherLineId id, params string[] choices)
        => Line(page, state, id) is var line && line.Choices.Select(choice => choice.Name).SequenceEqual(choices) && line.HelpAt().Length > 0;

    private static LauncherScreen With(Action<LauncherScreen> change, LauncherScreen? screen = null)
    {
        screen ??= Screen();
        change(screen);
        return screen;
    }

    private static readonly LauncherMonitorList Two = new([new(LauncherMonitors.SystemText, LauncherMonitor.System), new("DELL", new(1, "DELL"))], 0);

    private static Dictionary<string, Func<bool>?> Rows => new()
    {
        ["Play, Quit"] = () => LauncherModel.Page(First, State()).CanPlay && LauncherModel.Help(LauncherModel.Page(First, State()), State(), new(LauncherSpot.Quit)).Length > 0,
        ["Reset settings"] = () => Does(Advanced, State(), LauncherLineId.Reset, LauncherAsk.Reset) && LauncherModel.ResetQuestion.Text.Contains("game folder", StringComparison.Ordinal),
        ["Why the screen opened: first run, folder gone, installation changed, new build"] = () =>
            Says(State(Screen(LauncherShowReason.FirstRun, LauncherSettings.Defaults)), "was found in", LauncherAsk.Open)
            && Says(State(Screen(LauncherShowReason.FolderGone, now: Broken("Arcanum"))), "the folder does not exist", LauncherAsk.ChooseFolder, problem: true)
            && Says(State(Screen(LauncherShowReason.FolderGone, now: Ready("Other"))), "is gone", LauncherAsk.Open, problem: true)
            && Says(State(Screen(LauncherShowReason.InstallationChanged)), "changed since", LauncherAsk.Open)
            && Says(State(Screen(LauncherShowReason.NewBuild)) with { Update = Update(LauncherUpdateState.Offered) }, "2026-12-29 is out, 214 MB", LauncherAsk.DownloadBuild),
        ["\"Opened on request\", \"Shown at every start\""] = null,
        ["State of the settings file: \"read\", \"none stored yet\""] = null,
        ["The settings file is damaged, a newer build's, or cannot be read"] = () =>
            Says(State(Screen(file: LauncherSettingsReadStatus.Invalid)), "damaged", null, problem: true) && Says(State(Screen(file: LauncherSettingsReadStatus.OtherSchema)), "newer build's", LauncherAsk.Reset, problem: true)
            && Says(State(Screen(file: LauncherSettingsReadStatus.Unreadable)), "cannot be read", LauncherAsk.Reset, problem: true),
        ["Game folder and its check in words"] = () => Line(Game, State(), LauncherLineId.GameFolder) is { Problem: false } line && line.Whole == Folder.Path && line.Value == LauncherModel.Short(Folder.Path) && line.Help.Contains("the verified 1.0.7.4 executable", StringComparison.Ordinal),
        ["Buttons for the other folders found"] = () => Line(Game, State(Screen(found: [Folder, Ready("Other")])), LauncherLineId.AlsoFound, 1) is { Actions: [{ Command: { Ask: LauncherAsk.UseCandidate, Number: 1 } }] } line
            && line.Whole == At("Other") && line.Help.Contains("default folder", StringComparison.Ordinal),
        ["Choose folder…"] = () => Does(Game, State(), LauncherLineId.GameFolder, LauncherAsk.ChooseFolder) && Says(State(Screen(none: true)), "installed on this device", LauncherAsk.ChooseFolder),
        ["Install from GOG installer…"] = () => Does(Game, State(), LauncherLineId.GogInstaller, LauncherAsk.UnpackInstaller) && Says(State(Screen(none: true)), "from GOG", LauncherAsk.UnpackInstaller)
            && Says(State(With(screen => screen.InstallToolMissing())), "innoextract", LauncherAsk.UnpackInstaller, problem: true),
        ["Install from Steam…: guide, console, command, remark, stages, status, target, import, other place"] = SteamHasItsPage,
        ["Cancel unpacking, Cancel copying, Cancel"] = () => LauncherModel.Work(State(With(screen => screen.BeginInstall("a", "b")))) is { CanStop: true, Question.Do: "Stop" }
            && LauncherModel.Work(State(With(screen => screen.BeginSteamImport("a", "b")))) is { CanStop: true },
        ["Rules"] = () => Has(Game, State(), LauncherLineId.Rules, "Steamwoven", "Original") && Says(State(Screen(LauncherShowReason.FirstRun, LauncherSettings.Defaults)), "Rules: Steamwoven", LauncherAsk.ToLine),
        ["Window"] = () => LauncherModel.Page(Picture, State()).Lines[0].Key.Id == LauncherLineId.Window && Has(Picture, State(), LauncherLineId.Window, "Fullscreen", "Fullscreen (Windowed)", "Windowed"),
        ["Monitor (with two or more)"] = () => Has(Picture, State() with { Monitors = Two }, LauncherLineId.Monitor, LauncherMonitors.SystemText, "DELL") && LauncherModel.Page(Picture, State()).Line(new(LauncherLineId.Monitor)) is null,
        ["World zoom (HD On)"] = () => Has(Picture, State(), LauncherLineId.WorldZoom, "Auto", "1x", "2x", "3x", "4x") && Line(Picture, State(hd: false), LauncherLineId.WorldZoom).Refused == "Needs HD On.",
        ["Screen: Full width, Original 4:3 (HD On)"] = () => Has(Picture, State(), LauncherLineId.PictureShape, "Full width", "Original 4:3")
            && Line(Picture, State() with { Hand = LauncherHand.Pad }, LauncherLineId.PictureShape).HelpAt().Contains("always fills the window", StringComparison.Ordinal),
        ["HD Off, On"] = () => Has(Hd, State(), LauncherLineId.Hd, "Off", "On"),
        ["HD pack Auto, Game, Custom, and the note on what the next start reads"] = () => Has(Hd, State(), LauncherLineId.HdSource, "Auto", "Game", "Custom")
            && Line(Hd, State() with { HdReads = "reads the installed one" }, LauncherLineId.HdSource).HelpAt().Contains("reads the installed one", StringComparison.Ordinal),
        ["Install from archive…, Install HD of DATE, the date, progress, Cancel"] = () => Does(Hd, State() with { Archive = Archive() }, LauncherLineId.InstalledHd, LauncherAsk.InstallHd)
            && Line(Hd, State() with { Archive = Archive(offer: 28) }, LauncherLineId.InstalledHd) is { Value: "of 2026-12-20", Actions: [{ Text: "Install HD of 2026-12-28" }] }
            && Says(State() with { Archive = Archive(offer: 28) }, "A newer HD of 2026-12-28 is in Downloads.", LauncherAsk.InstallHd) && LauncherModel.Work(State() with { Archive = Working() }) is { Share: > 0, CanStop: true },
        ["HD archives: folder, what was found, Choose folder… or Change…, Forget"] = () => Does(Hd, State() with { Archive = Archive() }, LauncherLineId.HdArchives, LauncherAsk.ChooseHdArchives)
            && Does(Hd, State() with { Archive = Archive(offer: 28) }, LauncherLineId.HdArchives, LauncherAsk.ChooseHdArchives, LauncherAsk.ForgetHdArchives)
            && Line(Hd, State() with { Archive = Archive(offer: 28) }, LauncherLineId.HdArchives).Value.Contains("newer HD of 2026-12-28", StringComparison.Ordinal),
        ["The installed HD does not fit this build; the last HD install was cut off (both found when the screen opens)"] = () =>
            Says(State() with { Archive = Archive(problem: "old") }, "does not fit this build", LauncherAsk.InstallHd, problem: true) && Says(State() with { Archive = Archive(repair: HdArchiveRepair.Restored) }, "was cut off", LauncherAsk.InstallHd, problem: true),
        ["How an HD install ended"] = () => Line(Hd, State() with { Archive = Ended(HdArchiveStatus.Installed) }, LauncherLineId.InstalledHd).Help.Contains("is installed and HD is On", StringComparison.Ordinal)
            && Says(State() with { Archive = Ended(HdArchiveStatus.Damaged) }, "not whole", LauncherAsk.InstallHd, problem: true) && !Says(State() with { Archive = Ended(HdArchiveStatus.Cancelled) }, "cancelled", LauncherAsk.InstallHd),
        ["Tab HD effects: nine rows, sample, Back to defaults"] = () => Line(Hd, State(), LauncherLineId.HdEffects).Opens == LauncherPage.HdEffects && LauncherModel.Page(LauncherPage.HdEffects, State()).Lines.Count(line => line.Choices.Count > 0) == 9 + 5
            && Does(LauncherPage.HdEffects, State(), LauncherLineId.EffectsDefaults, LauncherAsk.EffectsDefaults),
        ["Tab HD fonts: nine rows with samples, Back to defaults"] = () => Line(Hd, State(), LauncherLineId.HdFonts) is { Opens: LauncherPage.HdFonts, Value: "9 places" }
            && Line(LauncherPage.HdFonts, State() with { Fonts = [new("General text", ["A (default)", "B"], 1)] }, LauncherLineId.Font) is { Value: "B", StandsIn: false }
            && Does(LauncherPage.HdFonts, State(), LauncherLineId.FontsDefaults, LauncherAsk.FontsDefaults),
        ["Show this screen at every start"] = () => Has(Advanced, State(), LauncherLineId.ShowScreen, "When needed", "At every start"),
        ["Skip the three start-up movies"] = () => Has(Game, State(), LauncherLineId.StartupMovies, "Play", "Skip"),
        ["Hold Cmd+Q (Alt+F4) to quit"] = () => Has(Advanced, State(), LauncherLineId.HoldToQuit, "Off", "On"),
        ["Look for a new build at every start"] = () => Has(Advanced, State(), LauncherLineId.LookForBuilds, "Off", "On"),
        ["Separate rendering thread, and \"not applied\" with Metal on a Mac or with OpenGL"] = () => Has(Advanced, State(), LauncherLineId.DrawingThread, "Safe", "Separate")
            && Line(Advanced, State() with { ThreadRefusal = RenderThreadRestart.Refusal(macOS: true, "metal") }, LauncherLineId.DrawingThread).Help.Contains("Metal", StringComparison.Ordinal),
        ["Debug mode"] = () => Has(Advanced, State(), LauncherLineId.DebugMode, "Off", "On"),
        ["New build: offer, download, Cancel, Restart now, Try again"] = () => LauncherModel.Work(State() with { Update = Update(LauncherUpdateState.Downloading) }) is { PlayStays: true, CanStop: true, Count: "Downloading: 82 of 214 MB" }
            && Says(State() with { Update = Update(LauncherUpdateState.Ready) }, "is ready", LauncherAsk.RestartBuild) && Says(State() with { Update = Update(LauncherUpdateState.Failed) }, "was not installed", LauncherAsk.DownloadBuild, problem: true),
        ["\"This is the newest build.\""] = () => Line(Advanced, State() with { Update = Update(LauncherUpdateState.UpToDate) }, LauncherLineId.ThisBuild).Value.EndsWith("the newest", StringComparison.Ordinal),
        ["Open its page"] = () => Does(Advanced, State(), LauncherLineId.ThisBuild, LauncherAsk.OpenBuildPage)
            && Says(State() with { Update = Update(LauncherUpdateState.Blocked, LauncherUpdatePlaceStatus.Renamed) }, "cannot update itself", LauncherAsk.OpenBuildPage, problem: true),
        ["Why an update failed, \"The game was updated…\""] = () => Says(State() with { Update = Update(LauncherUpdateState.Failed) }, "GitHub did not answer", LauncherAsk.DownloadBuild, problem: true) && Says(State() with { Update = Exchanged() }, "The game was updated", null),
        ["Preparing the game data (first Play)"] = () => LauncherModel.Work(State(With(screen => { screen.BeginPrototypes(); screen.PrototypesProgress(new(PrototypeProvisionStage.Building, 427, 1423)); }))) is { At: 1, Count: "427 of 1423", Share: > .29 and < .31 },
        ["Notices: wait, unpacked, copied, reset, not written"] = () => LauncherModel.Page(First, State(With(screen => screen.ResetDone(true)))).Said == "Settings reset to the defaults."
            && Says(State(With(screen => screen.Kept(LauncherSettingsSaveStatus.Failed))), "could not be written", null, problem: true)
            && LauncherModel.Page(First, State(With(screen => { screen.BeginInstall("a", "b"); screen.InstallDone(new(GogInstallStatus.Unpacked, null, Ready("New"))); }))).Said.StartsWith("Unpacked", StringComparison.Ordinal),
        ["The help text of seven lines"] = () => new[] { First, Picture, Hd, Game, Advanced }.All(page => LauncherModel.HelpOfTab(page).Length > 0),
        ["Which build runs, which HD, rules, window and folder a start takes"] = () => LauncherModel.Page(First, State() with { Archive = Archive() }).Facts.Select(fact => (fact.Name, fact.Value))
            .SequenceEqual([("Build", "alpha, 2026-12-20"), ("HD", "On, of 2026-12-20"), ("Rules", "Steamwoven"), ("Window", "Fullscreen"), ("Game folder", Folder.Path)]),
        ["Tooltips of Window, Screen, Monitor"] = () => Line(Picture, State(), LauncherLineId.Window).HelpAt(1).Contains("overlays", StringComparison.Ordinal) && Line(Picture, State(), LauncherLineId.PictureShape).HelpAt(1).Contains("black bars", StringComparison.Ordinal)
            && Line(Picture, State() with { Monitors = Two }, LauncherLineId.Monitor).HelpAt(1).Length > 0,
        ["List of folders for the pad: place, remark, Up, Use this folder, new folder, rows, Cancel"] = FoldersHaveTheirPage,
        ["Name of the build"] = () => State().Build.Text.Contains("2026-12-20", StringComparison.Ordinal),
        ["Title \"Arcanum Steamwoven\""] = () => LauncherModel.Title == "Arcanum Steamwoven",
        ["Line of prompts, tabs"] = () => LauncherModel.Tabs.Count == 5 && LauncherPrompts.Of(LauncherModel.Page(First, State()), State() with { Hand = LauncherHand.Pad }, new(), new(LauncherSpot.Play)).Count == 3,
    };

    private static LauncherHdArchiveScreen Working()
    {
        var archive = Archive();
        archive.Begin();
        archive.Report(1_400_000_000, 3_200_000_000, false, TimeSpan.FromSeconds(1));
        return archive;
    }

    private static LauncherHdArchiveScreen Ended(HdArchiveStatus status)
    {
        var archive = Working();
        archive.Ended(new(status, status == HdArchiveStatus.Installed ? HdOf(28) : null));
        return archive;
    }

    private static LauncherUpdateScreen Exchanged()
    {
        var update = Update(LauncherUpdateState.UpToDate);
        update.LastExchange(new(true, ""));
        return update;
    }

    private static bool SteamHasItsPage()
    {
        var screen = With(screen => { screen.ToggleSteamGuide(); screen.SetSteamTarget(At("New")); screen.SteamCommandCopied(); });
        var page = LauncherModel.Page(LauncherPage.Steam, State(screen));
        return Line(Game, State(), LauncherLineId.SteamCopy).Opens == LauncherPage.Steam && Says(State(Screen(none: true)), "on Steam", LauncherAsk.Open)
            && page.Lines.SelectMany(line => line.Actions).Select(action => action.Command.Ask)
                .SequenceEqual([LauncherAsk.OpenSteamConsole, LauncherAsk.CopySteamCommand, LauncherAsk.ChooseSteamTarget, LauncherAsk.ImportSteamDownload, LauncherAsk.ChooseSteamDownload])
            && page.Said.StartsWith("Copied", StringComparison.Ordinal) && page.Line(new(LauncherLineId.SteamTarget))!.Whole == At("New") && page.Line(new(LauncherLineId.SteamCommand))!.Value == SteamDepot.ConsoleCommand
            && page.Line(new(LauncherLineId.SteamWait)) is { StepAt: 0, Steps.Count: 5 } wait && wait.Value == "Waiting" && wait.Status == screen.SteamStatus
            && !page.SaidProblem && LauncherModel.Page(LauncherPage.Steam, State(With(screen => { screen.ToggleSteamGuide(); screen.SteamConsoleOpened(false); }))).SaidProblem;
    }

    private static bool FoldersHaveTheirPage()
    {
        var list = new LauncherFolderList(new("Choose a folder", NewFolder: "Arcanum"), [], At("a"), folder => new(["b"], []));
        var page = LauncherModel.Page(LauncherPage.Folders, State() with { Folders = list });
        return page.Title == "Choose a folder" && page.Heading == LauncherModel.Short(At("a")) && page.Lines[1].Whole == At("a") && page.Lines.Select(line => line.Leads).SequenceEqual([true, false, false, true]) && page.Said == list.Remark && page.First == new LauncherFocus(LauncherSpot.Line, Line: new(LauncherLineId.FolderRow, list.Focus))
            && page.Lines.Select(line => line.Actions[0].Text).SequenceEqual(["Up", "Use it", "Use it", "Open"]);
    }

    [TestMethod]
    public void Every_row_of_the_inventory_has_its_place()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(root.FullName, "Arcanum.Steamwoven.sln"))) root = root.Parent ?? throw new InvalidOperationException("the repository was not found");
        var table = File.ReadLines(Path.Combine(root.FullName, "docs", "ui", "console-interface", "launcher.md")).SkipWhile(line => line != "## Inventory").SkipWhile(line => !line.StartsWith("| ---", StringComparison.Ordinal)).Skip(1)
            .TakeWhile(line => line.StartsWith('|')).Select(line => line.Split('|')).ToDictionary(cells => cells[1].Trim(), cells => cells[2].Trim());
        var rows = Rows;
        CollectionAssert.AreEquivalent(table.Keys.ToArray(), rows.Keys.ToArray(), "the rows of the page and those checked here");
        foreach (var (row, place) in table) Assert.AreEqual(rows[row] is null, place.StartsWith("**Dropped**", StringComparison.Ordinal), "dropped: " + row);
        var missing = rows.Where(row => row.Value is { } has && !has()).Select(row => row.Key).ToArray();
        Assert.AreEqual(0, missing.Length, "without their place: " + string.Join("; ", missing));
    }

    [TestMethod]
    public void Each_line_can_do_something_has_words_and_stands_once()
    {
        var state = State(Screen(found: [Folder, Ready("Other"), Ready("Third")])) with { Monitors = Two, Archive = Archive(offer: 28), Fonts = [new("General text", ["A"], 0), new("Numbers", ["A"], 0)] };
        var lines = Enum.GetValues<LauncherPage>().Where(page => page != LauncherPage.Play).SelectMany(page => LauncherModel.Page(page, state).Lines).ToArray();
        CollectionAssert.AllItemsAreUnique(lines.Select(line => line.Key).ToArray());
        foreach (var line in lines)
        {
            Assert.AreEqual(1, new[] { line.Choices.Count > 0, line.Actions.Count > 0, line.Opens is not null, line.Steps.Count > 0 }.Count(kind => kind), $"{line.Key}: one kind");
            Assert.IsTrue(line.Name.Length > 0 && line.HelpAt().Length > 0, $"{line.Key}: a name and a help");
            Assert.IsTrue(line.Choices.Count == 0 || line.Chosen >= 0 && line.Value == line.Choices[line.Chosen].Name, $"{line.Key}: the value is the chosen one");
        }
        CollectionAssert.AreEquivalent(Enum.GetValues<LauncherLineId>().Where(id => id != LauncherLineId.FolderRow).ToArray(), lines.Select(line => line.Key.Id).Distinct().ToArray(), "every kind of line is on a page");
    }
}
