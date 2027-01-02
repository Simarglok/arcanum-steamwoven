using Arcanum.Session.Launcher;

namespace Arcanum.Presentation.Launcher;

/// <summary>The five pages in the order of LB and RB, then those that open below one of them.</summary>
public enum LauncherPage { Play, Screen, Hd, Game, Advanced, HdEffects, HdFonts, Steam, Folders }

/// <summary>What the player has in hand. Keys and mouse are one device to the game; the launcher tells them apart by the last press.</summary>
public enum LauncherHand { Keys, Mouse, Pad, Touch }

/// <summary>What a line is about. <see cref="AlsoFound"/>, <see cref="Font"/> and <see cref="FolderRow"/> stand once for each thing, told apart by a number.</summary>
public enum LauncherLineId
{
    Window, Monitor, WorldZoom, PictureShape, Theme,
    Hd, InstalledHd, HdArchives, HdSource, HdEffects, HdFonts,
    GameFolder, AlsoFound, GogInstaller, SteamCopy, Rules, StartupMovies,
    ShowScreen, LookForBuilds, ThisBuild, HoldToQuit, DrawingThread, DebugMode, Reset,
    Glow, GlowStrength, GlowLamps, GlowHealth, GlowFatigue, SmoothLevels, Animation, Liquid, Boiling, LampFlicker, Current, GroundLight, ObjectLight, PeopleLight, EffectsDefaults,
    Font, FontsDefaults,
    SteamConsole, SteamCommand, SteamWait, SteamTarget, SteamByHand,
    FolderRow,
}

/// <param name="Number">The place among the lines of the same kind.</param>
public readonly record struct LauncherLineKey(LauncherLineId Id, int Number = 0);

/// <summary>What a press asks of the host. A choice of a value is not among them: the host gets the line and the place of the choice.</summary>
public enum LauncherAsk
{
    Play, Quit,
    /// <summary>Another page: <see cref="LauncherCommand.Page"/>.</summary>
    Open,
    /// <summary>The page with the line <see cref="LauncherCommand.Line"/>, and the focus on it.</summary>
    ToLine,
    /// <summary>The usual places of an installed game are looked at once more.</summary>
    LookAgain,
    ChooseFolder, UseCandidate, UnpackInstaller, OpenSteamConsole, CopySteamCommand, ChooseSteamTarget, ImportSteamDownload, ChooseSteamDownload,
    /// <summary>The newer HD that was found, else the player picks an archive.</summary>
    InstallHd,
    ChooseHdArchives, ForgetHdArchives, EffectsDefaults, FontsDefaults,
    /// <summary>The download of the new build, or once more after a failure.</summary>
    DownloadBuild,
    RestartBuild, OpenBuildPage,
    /// <summary>Both are done only after the player said yes to <see cref="LauncherModel.ResetQuestionOf"/> or <see cref="LauncherWork.Question"/>.</summary>
    Reset, Stop,
    /// <summary>The row <see cref="LauncherCommand.Number"/> of the list of folders.</summary>
    FolderRow,
}

public sealed record LauncherCommand(LauncherAsk Ask, int Number = 0, LauncherPage Page = LauncherPage.Play, LauncherLineId Line = default);

/// <summary>A value a line can have.</summary>
public sealed record LauncherChoice(string Name, string Help = "")
{
    /// <summary>Why this value cannot be had now; empty when it can.</summary>
    public string Refused { get; init; } = "";
    /// <summary>It asks for something first (a folder), so left and right pass it over and A opens it.</summary>
    public bool Asks { get; init; }
    /// <summary>What it changes in the launcher's own settings, which are stored at once; null for a value another part of the host keeps (HD, the window, the look for builds).</summary>
    public Func<LauncherSettings, LauncherSettings>? Stores { get; init; }
}

public sealed record LauncherAction(string Text, LauncherCommand Command);

/// <summary>A line of a page: a name and its value, with what can be done about it. It has choices, or actions, or opens a page, or is only read.</summary>
public sealed record LauncherLine(LauncherLineKey Key, string Name, string Value)
{
    public IReadOnlyList<LauncherChoice> Choices { get; init; } = [];
    /// <summary>The value the line has; -1 when it is none of the choices.</summary>
    public int Chosen { get; init; } = -1;
    public IReadOnlyList<LauncherAction> Actions { get; init; } = [];
    public LauncherPage? Opens { get; init; }
    /// <summary>One or two sentences about the line, whatever its value; those of a value are the choice's own.</summary>
    public string Help { get; init; } = "";
    /// <summary>Why the line cannot be changed now; empty when it can.</summary>
    public string Refused { get; init; } = "";
    /// <summary>The whole path the value is short for, told beside the list; empty for a value that is no path.</summary>
    public string Whole { get; init; } = "";
    /// <summary>The value stands in for a chosen one that is not here, so taking it is a choice too.</summary>
    public bool StandsIn { get; init; }
    /// <summary>A press leads on to more, as a folder of the list does.</summary>
    public bool Leads { get; init; }
    /// <summary>The stages of a line that waits for something, the present one <see cref="StepAt"/>; they and <see cref="Status"/> stay in sight on the whole page.</summary>
    public IReadOnlyList<string> Steps { get; init; } = [];
    public int StepAt { get; init; } = -1;
    /// <summary>The present stage in words.</summary>
    public string Status { get; init; } = "";
    /// <summary>The value names a failure.</summary>
    public bool Problem { get; init; }

    /// <summary>The help of the line, and of the value under the focus or else of the present one.</summary>
    public string HelpAt(int? choice = null)
    {
        var value = choice ?? Chosen;
        var (own, refused) = value >= 0 && value < Choices.Count ? (Choices[value].Help, Choices[value].Refused) : ("", "");
        return string.Join(' ', new[] { Refused, refused, own, Help }.Where(text => text.Length > 0));
    }

    /// <summary>The value left (-1) or right (1) of the present one. It stops at the ends and passes over what cannot be had and what asks for something first; null when that way leads nowhere.</summary>
    public int? Step(int by)
    {
        if (Refused.Length > 0 || by == 0) return null;
        for (var at = Chosen + Math.Sign(by); at >= 0 && at < Choices.Count; at += Math.Sign(by))
            if (Choices[at] is { Refused.Length: 0, Asks: false }) return at;
        return null;
    }
}

/// <summary>Something the player should know on the first page, with the one button that deals with it; without a button it is only read.</summary>
public sealed record LauncherSentence(string Text, LauncherAction? Action = null, string Help = "", bool Problem = false);

/// <summary>A question in a box over the page. The focus begins on <see cref="Keep"/>, B is the same.</summary>
public sealed record LauncherQuestion(string Title, string Text, string Keep, string Do)
{
    /// <summary>A press counts only when it began so long after the box came, so a double press that opened it does not answer it.</summary>
    public static readonly TimeSpan Quiet = TimeSpan.FromMilliseconds(250);
}

public enum LauncherSpot { Tab, Play, Sentence, Quit, Cancel, Line, Choice, Action, Keep, Do }

/// <summary>The signs of LB and RB (or Q and E) at the ends of the row of pages, and which of them leads somewhere now.</summary>
public sealed record LauncherSides(string Before, bool Back, string After, bool On);

/// <summary>Where the focus is.</summary>
/// <param name="At">The tab's page, or the place of the sentence, choice or action.</param>
/// <param name="Line">The line of <see cref="LauncherSpot.Line"/>, <see cref="LauncherSpot.Choice"/> and <see cref="LauncherSpot.Action"/>.</param>
public readonly record struct LauncherFocus(LauncherSpot Spot, int At = 0, LauncherLineKey Line = default);

/// <summary>A row of the table beside Play: what the start takes.</summary>
public sealed record LauncherFact(string Name, string Value);

/// <summary>A page as it is now.</summary>
public sealed record LauncherPageView(LauncherPage Page, string Title)
{
    public string Heading { get; init; } = "";
    /// <summary>The first page alone: Play is offered, what a start takes, and what needs the player.</summary>
    public bool CanPlay { get; init; }
    public IReadOnlyList<LauncherFact> Facts { get; init; } = [];
    public IReadOnlyList<LauncherSentence> Sentences { get; init; } = [];
    public IReadOnlyList<LauncherLine> Lines { get; init; } = [];
    /// <summary>What the last press did, in place of the help until the focus moves; empty when there is nothing to say.</summary>
    public string Said { get; init; } = "";
    /// <summary>What is said is a failure.</summary>
    public bool SaidProblem { get; init; }
    /// <summary>Where the focus begins.</summary>
    public LauncherFocus First { get; init; }

    public LauncherLine? Line(LauncherLineKey key) => Lines.FirstOrDefault(line => line.Key == key);
}
