using Arcanum.Session.Launcher;

namespace Arcanum.Presentation;

/// <summary>ARC-RENDER-3420: the launcher's "separate rendering thread" setting. The engine picks its thread model only when it starts, so a
/// start that wants the separate thread restarts the game once. The first process keeps the default model, so the launcher screen (and the
/// setting) stays reachable even if the other model fails.</summary>
public static class RenderThreadRestart
{
    /// <summary>The user argument that marks the restarted process: it never restarts again and goes past a "show at every start" screen.</summary>
    public const string Flag = "--render-thread-restart";

    /// <summary>Why the setting is not applied here (ARC-DEV-4696, ARC-RENDER-6655), in the player's words; null where it is applied. On macOS with the
    /// Metal driver the engine's separate rendering thread leaves Metal command buffers and drawables in native memory every frame (#4590).
    /// With OpenGL, which every Windows computer draws with, Godot 4.7 crashes on that thread: with ANGLE (<c>opengl3_angle</c>) before a window
    /// opens, with the card's own OpenGL (<c>opengl3</c>) when new letters are drawn (docs/rendering/terrain-viewer.md). The game then keeps the
    /// default model; the stored value is not rewritten. <paramref name="driver"/> is the engine's rendering driver name.</summary>
    public static string? Refusal(bool macOS, string? driver) => driver switch
    {
        "metal" when macOS => "Separate is not applied on a Mac with Metal, where it leaks memory. The game draws the safe way and keeps the choice.",
        "opengl3" or "opengl3_angle" or "opengl3_es" => "Separate is not applied where the game draws with OpenGL, as on Windows: it would crash. The game draws the safe way and keeps the choice.",
        _ => null,
    };

    /// <summary>Removes <see cref="Flag"/> from <paramref name="args"/>; true when it was there.</summary>
    public static bool Take(List<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        return args.RemoveAll(argument => argument == Flag) > 0;
    }

    /// <summary>Whether this start restarts into the separate rendering thread. An automated run never does, nor one whose setting has a
    /// <see cref="Refusal"/>.</summary>
    public static bool Needed(bool wanted, bool restarted, bool automated, bool ignored) => wanted && !restarted && !automated && !ignored;

    /// <summary>The restarted process's command line, or null when this start does not restart (<see cref="Needed"/>, with
    /// <see cref="Refusal"/> on <paramref name="driver"/>). The engine consumes <c>--rendering-method</c> and <c>--rendering-driver</c>, so on
    /// macOS the command line names the method and driver this process runs on: without them a child of a start on another driver would
    /// fall back to the project's Metal.</summary>
    public static string[]? Child(bool wanted, bool restarted, bool automated, bool macOS, string method, string driver,
        IEnumerable<string> engine, IEnumerable<string> user, string? projectPath)
    {
        ArgumentNullException.ThrowIfNull(method);
        ArgumentNullException.ThrowIfNull(driver);
        ArgumentNullException.ThrowIfNull(engine);
        if (!Needed(wanted, restarted, automated, Refusal(macOS, driver) is not null)) return null;
        if (macOS) engine = engine.Where(argument => argument is not ("--" or "++")).Concat(["--rendering-method", method, "--rendering-driver", driver]);
        return Arguments(engine, user, projectPath);
    }

    /// <summary>ARC-DEV-3479: engine options the engine consumes itself and leaves out of the arguments it reports, so the restart must carry
    /// them over: <c>--remote-debug</c>, <c>--log-file</c>, <c>--audio-driver</c> and <c>--max-fps</c> take a value, the profiling flags <c>--print-fps</c>, <c>--disable-vsync</c>, <c>--gpu-profile</c> and <c>--verbose</c> none (checked in a headless probe: the engine reports none of them).
    /// (<c>--rendering-method</c>, <c>--rendering-driver</c> and <c>--path</c> are rebuilt by <see cref="Child"/>; <c>--headless</c> never restarts.)</summary>
    private static readonly IReadOnlyDictionary<string, bool> ConsumedOptions = new Dictionary<string, bool>
    {
        ["--remote-debug"] = true, ["--log-file"] = true, ["--audio-driver"] = true, ["--max-fps"] = true,
        ["--print-fps"] = false, ["--disable-vsync"] = false, ["--gpu-profile"] = false, ["--verbose"] = false,
    };

    /// <summary>The consumed engine options of this process's real command line <paramref name="processArguments"/> (the engine part, before
    /// the first <c>--</c>) that <paramref name="reported"/> does not already hold, as arguments in command-line order. A value-taking option
    /// at the very end has no value and is dropped.</summary>
    public static string[] Consumed(IEnumerable<string> processArguments, IEnumerable<string> reported)
    {
        ArgumentNullException.ThrowIfNull(processArguments);
        ArgumentNullException.ThrowIfNull(reported);
        var held = new HashSet<string>(reported);
        var found = new List<string>();
        var list = processArguments.TakeWhile(argument => argument is not ("--" or "++")).ToList();
        for (var i = 0; i < list.Count; i++)
        {
            if (!ConsumedOptions.TryGetValue(list[i], out var takesValue) || held.Contains(list[i])) continue;
            if (!takesValue) { found.Add(list[i]); continue; }
            if (i + 1 >= list.Count) break;
            found.Add(list[i]);
            found.Add(list[++i]);
        }
        return found.ToArray();
    }

    /// <summary>The argument list of a macOS <c>KERN_PROCARGS2</c> buffer (argc, executable path, padding, then the arguments, each ending in
    /// NUL; the environment follows and is ignored), without the program name; empty for a buffer that is too short or inconsistent.</summary>
    public static string[] ParseProcArgs(byte[] buffer)
    {
        if (buffer.Length < 4) return [];
        var argc = BitConverter.ToInt32(buffer, 0);
        var at = 4;
        string? Next()
        {
            if (at >= buffer.Length) return null;
            var end = Array.IndexOf(buffer, (byte)0, at);
            if (end < 0) return null;
            var text = System.Text.Encoding.UTF8.GetString(buffer, at, end - at);
            at = end + 1;
            return text;
        }
        if (Next() is null) return [];
        while (at < buffer.Length && buffer[at] == 0) at++;
        var result = new List<string>();
        for (var i = 0; i < argc; i++)
        {
            if (Next() is not { } argument) return [];
            if (i > 0) result.Add(argument);
        }
        return result.ToArray();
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

    /// <summary>The restarted process continues the start that Play (or a start without the screen) began: "show at every start" or a
    /// newer build alone does not open the screen again. Every other reason still does.</summary>
    public static LauncherShowReason Reason(LauncherShowReason decided, bool restarted)
        => restarted && decided is LauncherShowReason.ShowAtStart or LauncherShowReason.NewBuild ? LauncherShowReason.None : decided;
}
