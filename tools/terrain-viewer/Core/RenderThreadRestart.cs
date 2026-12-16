using Arcanum.Session.Launcher;

namespace Arcanum.TerrainViewer.Core;

/// <summary>ARC-RENDER-3420: the launcher's "separate rendering thread" setting. The engine picks its thread model only when it starts, so a
/// start that wants the separate thread restarts the game once. The first process keeps the default model, so the launcher screen (and the
/// setting) stays reachable even if the other model fails.</summary>
public static class RenderThreadRestart
{
    /// <summary>The user argument that marks the restarted process: it never restarts again and goes past a "show at every start" screen.</summary>
    public const string Flag = "--render-thread-restart";

    /// <summary>ARC-DEV-4696: whether the setting is not applied here. On macOS with the Metal driver the engine's separate rendering thread
    /// leaves Metal command buffers and drawables in native memory every frame (#4590), so the game keeps the default model; the stored
    /// value is not rewritten. <paramref name="driver"/> is the engine's rendering driver name.</summary>
    public static bool Ignored(bool macOS, string? driver) => macOS && driver == "metal";

    /// <summary>The launcher checkbox's text; it says when the setting is not applied.</summary>
    public static string Label(bool ignored) => ignored
        ? "Separate rendering thread: not applied on macOS Metal (it leaks memory there); choice kept"
        : "Separate rendering thread (experimental, may crash); restarts once";

    /// <summary>Removes <see cref="Flag"/> from <paramref name="args"/>; true when it was there.</summary>
    public static bool Take(List<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        return args.RemoveAll(argument => argument == Flag) > 0;
    }

    /// <summary>Whether this start restarts into the separate rendering thread. An automated run never does, nor one whose setting is
    /// <see cref="Ignored"/>.</summary>
    public static bool Needed(bool wanted, bool restarted, bool automated, bool ignored) => wanted && !restarted && !automated && !ignored;

    /// <summary>The restarted process's command line, or null when this start does not restart (<see cref="Needed"/>, with
    /// <see cref="Ignored"/> on <paramref name="driver"/>). The engine consumes <c>--rendering-method</c> and <c>--rendering-driver</c>, so on
    /// macOS the command line names the method and driver this process runs on: without them a child of a start on another driver would
    /// fall back to the project's Metal.</summary>
    public static string[]? Child(bool wanted, bool restarted, bool automated, bool macOS, string method, string driver,
        IEnumerable<string> engine, IEnumerable<string> user, string? projectPath)
    {
        ArgumentNullException.ThrowIfNull(method);
        ArgumentNullException.ThrowIfNull(driver);
        ArgumentNullException.ThrowIfNull(engine);
        if (!Needed(wanted, restarted, automated, Ignored(macOS, driver))) return null;
        if (macOS) engine = engine.Where(argument => argument is not ("--" or "++")).Concat(["--rendering-method", method, "--rendering-driver", driver]);
        return Arguments(engine, user, projectPath);
    }

    /// <summary>The restarted process's command line: the engine option, the engine arguments the engine reports for this start (it leaves
    /// out those it consumed itself, such as <c>--audio-driver</c>), then the user arguments
    /// (without <c>--launcher</c>, whose screen the first process showed) and <see cref="Flag"/>. <paramref name="projectPath"/> is the project folder of a start from sources (the engine consumes its own
    /// <c>--path</c>), null for an exported game.</summary>
    public static string[] Arguments(IEnumerable<string> engine, IEnumerable<string> user, string? projectPath)
    {
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(user);
        var arguments = new List<string> { "--render-thread", "separate" };
        if (projectPath is not null) arguments.AddRange(["--path", projectPath]);
        arguments.AddRange(engine.Where(argument => argument is not ("--" or "++")));
        arguments.Add("--");
        arguments.AddRange(user.Where(argument => argument is not (Flag or "--launcher")));
        arguments.Add(Flag);
        return arguments.ToArray();
    }

    /// <summary>The restarted process continues the start that Play (or a start without the screen) began: "show at every start" alone does
    /// not open the screen again. Every other reason still does.</summary>
    public static LauncherShowReason Reason(LauncherShowReason decided, bool restarted)
        => restarted && decided == LauncherShowReason.ShowAtStart ? LauncherShowReason.None : decided;
}
