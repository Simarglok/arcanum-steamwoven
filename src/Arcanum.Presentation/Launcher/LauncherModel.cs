namespace Arcanum.Presentation.Launcher;

/// <summary>
/// What the launcher says and offers, without Godot: each page made from the state of the launcher as it is now. The screen draws the pages, sends the commands and choices to the host and asks
/// again after every change; it has no words and no rules of its own. The parts: the first page, the pages of settings, those below them, the work under way, the prompts and the way between the pages. (ARC-UI-6743)
/// </summary>
public static partial class LauncherModel
{
    /// <summary>The name above the pages. The name of the build stands at the bottom left: <see cref="ViewerBuildInfo.Text"/> of the state's build.</summary>
    public const string Title = "Arcanum Steamwoven";

    /// <summary>The pages of LB and RB, in their order.</summary>
    public static IReadOnlyList<LauncherPage> Tabs { get; } = [LauncherPage.Play, LauncherPage.Screen, LauncherPage.Hd, LauncherPage.Game, LauncherPage.Advanced];

    public static LauncherQuestion ResetQuestion { get; } = new("Reset the settings?", "The game folder, the monitor and the choices of HD stay.", "Keep them", "Reset");

    /// <summary>The question before a reset as the settings file stands: of a file this build cannot read nothing can be kept.</summary>
    public static LauncherQuestion ResetQuestionOf(LauncherScreen screen)
    {
        ArgumentNullException.ThrowIfNull(screen);
        return screen.FileUsable ? ResetQuestion : ResetQuestion with { Text = "This build cannot read the stored settings of the launcher, so they all go, the game folder too. The next Play stores the folder again." };
    }

    public static string NameOf(LauncherPage page) => page switch
    {
        LauncherPage.Hd => "HD", LauncherPage.HdEffects => "HD effects", LauncherPage.HdFonts => "HD fonts", LauncherPage.Steam => "Install from Steam", LauncherPage.Folders => "Folders",
        _ => page.ToString(),
    };

    /// <summary>The page a lower one belongs to when nobody is known to have opened it.</summary>
    public static LauncherPage Above(LauncherPage page) => page switch
    {
        LauncherPage.HdEffects or LauncherPage.HdFonts => LauncherPage.Hd,
        LauncherPage.Steam or LauncherPage.Folders => LauncherPage.Game,
        _ => page,
    };

    /// <summary>What a tab holds, for the focus on it.</summary>
    public static string HelpOfTab(LauncherPage page) => page switch
    {
        LauncherPage.Play => "Play, and what needs you.",
        LauncherPage.Screen => "The window, the monitor and how the world is drawn.",
        LauncherPage.Hd => "HD pictures, effects and fonts.",
        LauncherPage.Game => "The game folder, installing it, and the rules.",
        _ => "The launcher itself, testing, reset.",
    };

    public static LauncherWork? Work(LauncherState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return LauncherWork.Of(state.Screen, state.Archive, state.Update);
    }

    public static LauncherPageView Page(LauncherPage page, LauncherState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (page == LauncherPage.Play) return FirstPage(state);
        IReadOnlyList<LauncherLine> lines = page switch
        {
            LauncherPage.Screen => ScreenLines(state),
            LauncherPage.Hd => HdLines(state),
            LauncherPage.Game => GameLines(state),
            LauncherPage.Advanced => AdvancedLines(state),
            LauncherPage.HdEffects => EffectLines(state),
            LauncherPage.HdFonts => FontLines(state),
            LauncherPage.Steam => SteamLines(state),
            LauncherPage.Folders => FolderLines(state),
            _ => throw new ArgumentOutOfRangeException(nameof(page)),
        };
        var folders = page == LauncherPage.Folders ? state.Folders : null;
        var first = lines.Count == 0 ? default : lines[folders?.Focus is { } row && row < lines.Count ? row : 0].Key;
        return new(page, folders?.Title ?? NameOf(page))
        {
            Lines = lines, Heading = folders?.Where ?? "", First = lines.Count == 0 ? new(LauncherSpot.Tab, (int)Above(page)) : new(LauncherSpot.Line, Line: first),
            Said = folders is not null ? folders.Remark : page == LauncherPage.Steam && state.Screen.Notice is null ? state.Screen.SteamRemark
                : page is LauncherPage.Screen or LauncherPage.Hd or LauncherPage.HdEffects or LauncherPage.HdFonts ? string.Join(' ', new[] { Sentence(state.HdProblem), state.Screen.Notice ?? "" }.Where(text => text.Length > 0)) : state.Screen.Notice ?? "",
        };
    }

    /// <summary>The title over the details of what has the focus.</summary>
    public static string TitleOf(LauncherPageView page, LauncherFocus focus)
    {
        ArgumentNullException.ThrowIfNull(page);
        return focus.Spot switch
        {
            LauncherSpot.Tab => NameOf((LauncherPage)focus.At),
            LauncherSpot.Play => "Play starts",
            LauncherSpot.Quit => "Quit",
            LauncherSpot.Sentence => page.Sentences.ElementAtOrDefault(focus.At) is { } sentence ? sentence.Action?.Text.TrimEnd('…') ?? "To know" : "",
            _ => page.Line(focus.Line)?.Name ?? page.Title,
        };
    }

    /// <summary>The help of what has the focus.</summary>
    public static string Help(LauncherPageView page, LauncherState state, LauncherFocus focus)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(state);
        var line = page.Line(focus.Line);
        return focus.Spot switch
        {
            LauncherSpot.Tab => HelpOfTab((LauncherPage)focus.At),
            LauncherSpot.Play => page.CanPlay ? PlayHelp(state) : "Play waits for the game folder.",
            LauncherSpot.Quit => "Closes the launcher. Every choice is saved already.",
            LauncherSpot.Sentence => page.Sentences.ElementAtOrDefault(focus.At)?.Help ?? "",
            LauncherSpot.Cancel => Work(state) is { CanStop: true } work ? "Cancel asks first. " + work.Question.Text : "",
            LauncherSpot.Choice => line?.HelpAt(focus.At) ?? "",
            LauncherSpot.Line or LauncherSpot.Action => line?.HelpAt() ?? "",
            _ => "",
        };
    }
}
