using Arcanum.Data.Hd;
using Arcanum.Session.Launcher;

namespace Arcanum.Presentation.Launcher;

// The first page: Play with what it starts, and a sentence for each thing that needs the player. What is in order has none.
public static partial class LauncherModel
{
    private static readonly LauncherAction ChooseFolder = new("Choose folder…", new(LauncherAsk.ChooseFolder)), Unpack = new("Unpack it…", new(LauncherAsk.UnpackInstaller)),
        SteamSteps = new("Steps for Steam…", new(LauncherAsk.Open, Page: LauncherPage.Steam)), OtherFolder = new("Another folder…", new(LauncherAsk.Open, Page: LauncherPage.Game)),
        LookAgain = new("Look again", new(LauncherAsk.LookAgain)), BuildPage = new("Open its page", new(LauncherAsk.OpenBuildPage)), PickHd = new("Install HD…", new(LauncherAsk.InstallHd)), ToReset = new("Reset…", new(LauncherAsk.Reset));

    private const string SteamOfLinux = "Install it in Steam like any other game, here or on a memory card, then look again. Steam lists it as a game for Windows; only its files are needed.";

    private const string OnlyRead = "The folder is only read, never written.";

    private static LauncherPageView FirstPage(LauncherState state)
    {
        var (screen, play) = (state.Screen, state.Screen.CanPlay && state.Archive is not { Working: true } && state.Update is not { State: LauncherUpdateState.Restarting });
        var sentences = new List<LauncherSentence>();
        OfFolder(sentences, state);
        OfTrouble(sentences, state);
        OfFile(sentences, screen);
        if (state.Update is { } update) OfBuild(sentences, update);
        if (state.Archive is { } archive) OfHd(sentences, archive);
        if (state.HdProblem.Length > 0) sentences.Add(new(Sentence(state.HdProblem), Problem: true));
        if (screen is { Reason: LauncherShowReason.FirstRun, CanPlay: true })
        {
            sentences.Add(new(screen.Settings.Rules == Session.RuleMode.Original ? "Rules: Original, the game as it was." : "Rules: Steamwoven, the original with fixes.",
                new("Change…", new(LauncherAsk.ToLine, Page: LauncherPage.Game, Line: LauncherLineId.Rules)), "Original keeps the retail 1.0.7.4 rules, bugs included."));
            if (state.Archive is { InstalledDate: null, Working: false, Offer: null, MessageIsProblem: false })
                sentences.Add(new("No HD yet. The game plays without it.", PickHd, "Takes steamwoven-hd.zip, made on another of your devices."));
        }
        var needs = sentences.FindIndex(sentence => sentence.Action is not null);
        return new(LauncherPage.Play, NameOf(LauncherPage.Play))
        {
            CanPlay = play, Sentences = sentences, Facts = play ? Facts(state) : [],
            Heading = screen.CanPlay ? screen.Reason == LauncherShowReason.FirstRun ? "Welcome. Everything is ready to play" : "Ready to play"
                : screen.Folder is null ? "Arcanum is not here yet. Which is true?" : "The game cannot start yet",
            Said = screen.Trouble == LauncherTrouble.None ? screen.Notice ?? "" : "",
            First = play ? new(LauncherSpot.Play) : needs >= 0 ? new(LauncherSpot.Sentence, needs) : new(LauncherSpot.Quit),
        };
    }

    private static void OfFolder(List<LauncherSentence> sentences, LauncherState state)
    {
        var screen = state.Screen;
        if (screen.Folder is not { } folder)
            sentences.Add(new("The game is installed on this device.", ChooseFolder, "Pick the folder that holds Arcanum.exe. " + OnlyRead));
        else if (!folder.Ready)
            sentences.Add(new($"The game folder {folder.Path} cannot be opened: {LauncherScreen.Describe(folder)}.", ChooseFolder,
                "It may lie on a disk that is not attached. Attach it and open the launcher again, or pick another folder.", Problem: true));
        else if (screen.Reason == LauncherShowReason.FolderGone && screen.Settings.GameRoot is { } gone && gone != folder.Path)
            sentences.Add(new($"The game folder {gone} is gone. Arcanum was found in {folder.Path}.", OtherFolder, Check(folder), Problem: true));
        else if (screen.Reason == LauncherShowReason.InstallationChanged)
            sentences.Add(new($"The installation in {folder.Path} changed since the last start.", OtherFolder, Check(folder)));
        else if (screen.Reason == LauncherShowReason.FirstRun)
            sentences.Add(new($"Arcanum was found in {folder.Path}.", OtherFolder, Check(folder)));
        if (folderReady()) return;
        sentences.Add(new("I have the installer from GOG.", Unpack, "Unpacks setup_arcanum_….exe into a new folder. The installer is not changed."));
        if (state.Linux) sentences.Add(new("I own the game on Steam.", LookAgain, SteamOfLinux));
        else sentences.Add(new("I own the game on Steam.", SteamSteps, "Four steps with the Steam console; the launcher copies the game when the download is done."));

        bool folderReady() => screen.Folder is { Ready: true };
    }

    /// <summary>What failed last. A refused folder is named by its own sentence.</summary>
    private static void OfTrouble(List<LauncherSentence> sentences, LauncherState state)
    {
        var screen = state.Screen;
        if (screen.Notice is { } notice && screen.Trouble is not (LauncherTrouble.None or LauncherTrouble.Folder))
            sentences.Add(new(notice, screen.Trouble switch
            {
                LauncherTrouble.Installer => Unpack,
                LauncherTrouble.Steam => SteamSteps,
                LauncherTrouble.GameData when screen.CanPlay => new("Try again", new(LauncherAsk.Play)),
                _ => null,
            }, Problem: true));
        if (screen is { SteamGuideOpen: true, SteamFailed: true, Busy: false }) sentences.Add(new(screen.SteamStatus, SteamSteps, Problem: true));
    }

    private static void OfFile(List<LauncherSentence> sentences, LauncherScreen screen)
    {
        if (screen.FileStatus is LauncherSettingsReadStatus.Missing or LauncherSettingsReadStatus.Read) return;
        sentences.Add(new(screen.FileText, screen.FileUsable ? null : ToReset, screen.FileUsable ? "" : "Until then every choice holds for one start only. " + ResetQuestionOf(screen).Text, Problem: true));
    }

    private static void OfBuild(List<LauncherSentence> sentences, LauncherUpdateScreen update)
    {
        const string kept = $"The present build is kept in the folder \"{LauncherUpdateExchange.PreviousName}\".";
        if (update.State == LauncherUpdateState.Offered)
            sentences.Add(new($"A new build of {update.Build!.Date} is out, {update.Size}.", new("Download it", new(LauncherAsk.DownloadBuild)), "The game restarts only when you say so. " + kept));
        else if (update.State == LauncherUpdateState.Ready) sentences.Add(new($"The build of {update.Build!.Date} is ready.", new("Restart now", new(LauncherAsk.RestartBuild)), kept));
        else if (update.State == LauncherUpdateState.Failed)
        {
            sentences.Add(new($"The build of {update.Build!.Date} was not installed. {update.Message}", new("Try again", new(LauncherAsk.DownloadBuild)), "The page of the builds is under Advanced.", Problem: true));
            return;
        }
        else if (update.State == LauncherUpdateState.Blocked)
        {
            sentences.Add(new($"A new build of {update.Build!.Date} is out, {update.Size}. {update.Message}", BuildPage, "The page of the builds opens in the browser.", Problem: true));
            return;
        }
        // How the exchange before this start ended.
        if (update.Message.Length > 0) sentences.Add(new(update.Message, update.MessageIsProblem ? BuildPage : null, Problem: update.MessageIsProblem));
    }

    private static void OfHd(List<LauncherSentence> sentences, LauncherHdArchiveScreen archive)
    {
        if (archive.Working) return;
        if (archive.MessageIsProblem) sentences.Add(new(archive.Message, PickHd, Problem: true));
        if (archive.Offer is not { Archive: { } found } offer) return;
        var place = offer.Place switch { HdFilePlace.Here => "", HdFilePlace.CloudOnly => ", but only in the cloud", _ => ", and may still be in the cloud" };
        sentences.Add(new($"{(archive.InstalledDate is null ? "An" : "A newer")} HD of {LauncherHdArchiveScreen.Date(found.Created)} is in {archive.WatchedName}{place}.",
            new("Install it", new(LauncherAsk.InstallHd)),
            archive.InstalledDate is { } date ? $"The HD of {LauncherHdArchiveScreen.Date(date)} stays until the new one is whole." : "The game plays without it too."));
    }

    private static IReadOnlyList<LauncherFact> Facts(LauncherState state) =>
    [
        new("Build", BuildOf(state)), new("HD", HdOf(state)), new("Rules", state.Screen.Settings.Rules.ToString()), new("Window", WindowModes[Math.Clamp(state.Window, 0, WindowModes.Length - 1)]),
        new("Game folder", state.Screen.Folder!.Path),
    ];

    private static string PlayHelp(LauncherState state)
        => $"Starts the game: {state.Screen.Settings.Rules} rules, HD {(state.Game.HdInterface ? "On" : "Off")}, {new[] { "fullscreen", "fullscreen (windowed)", "a window" }[Math.Clamp(state.Window, 0, 2)]}, from {state.Screen.Folder!.Path}.";

    private static string HdOf(LauncherState state) => !state.Game.HdInterface ? "Off" : state.Archive?.InstalledDate is { } date ? $"On, of {LauncherHdArchiveScreen.Date(date)}" : "On";
    private static string BuildOf(LauncherState state) => state.Build.IsPackage ? "alpha" + (state.Build.Date is { } date ? $", {date}" : "") : "not a packaged build";

    /// <summary>The check of a folder in words, as a sentence.</summary>
    private static string Check(Data.Content.GameFolderCheck folder) => $"{Sentence(LauncherScreen.Describe(folder))} {OnlyRead}";
    private static string Sentence(string words) => words.Length == 0 ? "" : char.ToUpperInvariant(words[0]) + words[1..] + (words[^1] is '.' or '!' or '?' ? "" : ".");
}
