using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Arcanum.Data.Content;
using Arcanum.Simulation.Settings;

namespace Arcanum.Session.Launcher;

/// <summary>Where the stored game folder came from: a GOG installation (its <c>goggame-1207658829.info</c> marker) or another one.</summary>
public enum GameSource { Other, Gog }

public enum LauncherWindowMode { Windowed, Fullscreen }

/// <summary>The kind of fullscreen: the engine's exclusive one, or a window without borders over the whole screen, "Fullscreen (Windowed)", which lets
/// the system's own bars and overlays through. (ARC-UI-6650)</summary>
public enum LauncherFullscreenKind { Exclusive, Borderless }

/// <summary>The display the game starts with: window or fullscreen (fullscreen by default, ARC-UI-2771) and the monitor
/// (<see cref="LauncherMonitor.System"/> by default, ARC-UI-5789). A UI scale was stored here until ARC-UI-5789; nothing read it.</summary>
public sealed record LauncherDisplay(LauncherWindowMode WindowMode, LauncherMonitor Monitor)
{
    public static readonly LauncherDisplay Default = new(LauncherWindowMode.Fullscreen, LauncherMonitor.System);

    /// <summary>The kind chosen last, kept while the game is in a window; null, as in every older file, is the system's own
    /// (the client knows it). (ARC-UI-6650)</summary>
    public LauncherFullscreenKind? Kind { get; init; }

    public bool Valid => Enum.IsDefined(WindowMode) && (Kind is not { } kind || Enum.IsDefined(kind)) && Monitor is { Valid: true };
}

/// <summary>ARC-DEV-046: the launcher's settings (research ARC-RES-074, "Configuration file"), stored as the <c>launcher</c> line of the one settings file (<c>arcanum.cfg</c>, ARC-UI-1130; <c>launcher_v1.json</c> before it):
/// the game folder with its source and the identity it had when it was last checked (so a changed installation is noticed at
/// start), whether the launcher shows at every start, the rule mode (alpha: the built-in Steamwoven and Original only; custom
/// profiles are a later schema), the display at start and the debug mode (ARC-DEV-050). Player preferences outside saves
/// (FR-LIFECYCLE-004); the session never reads this file and no snapshot holds any of it.</summary>
public sealed record LauncherSettings(string? GameRoot, GameSource GameSource, GameFolderIdentity? GameIdentity, bool ShowAtStart,
    RuleMode Rules, RuleOptions RuleOptions, LauncherDisplay Display)
{
    public static readonly LauncherSettings Defaults = new(null, GameSource.Other, null, false, RuleMode.Steamwoven, RuleOptions.Standard, LauncherDisplay.Default);

    /// <summary>The defaults after "Reset settings": the chosen monitor stays (ARC-UI-5789), it is a fact of the player's desk, and so do the HD fonts, which have a reset of their own (ARC-UI-6532), and the folder of the HD archives, which has a button that forgets it. The stored game folder stays with its source and identity, so the next start opens the game and is no first run. (ARC-UI-6743)</summary>
    public static LauncherSettings DefaultsKeeping(LauncherSettings now)
        => Defaults with { GameRoot = now.GameRoot, GameSource = now.GameSource, GameIdentity = now.GameIdentity, Display = LauncherDisplay.Default with { Monitor = now.Display.Monitor }, HdTextFont = now.HdTextFont, HdPlaceFonts = now.HdPlaceFonts, HdArchiveFolder = now.HdArchiveFolder };

    /// <summary>ARC-DEV-050: the debug mode (off by default): every world-map area listed and open to an instant teleport, a
    /// development aid, never gameplay. Stored so that it stays on until it is turned off on the launcher screen.</summary>
    public bool DebugMode { get; init; }

    /// <summary>ARC-DEV-2270: a held Cmd+Q (Ctrl+Q or Alt+F4 key repeat elsewhere) quits at once, as in a browser (on by default). A short
    /// press, the window's close button or any close request always asks the original's quit question first (message 5100); with this off
    /// the held key asks too.</summary>
    public bool HoldToQuit { get; init; } = true;

    /// <summary>ARC-RENDER-3420: the engine draws on its separate rendering thread (off by default; the engine calls it experimental). The
    /// engine reads its thread model only at its start, so the game restarts once to apply it.</summary>
    public bool SeparateRenderThread { get; init; }

    /// <summary>ARC-UI-3453 (owner request 2026-11-27): the three start-up movies before the first menu are skipped (off by default:
    /// the original plays them). No other movie is touched.</summary>
    public bool SkipStartupMovies { get; init; }

    /// <summary>Every start asks GitHub once whether a newer build is published (on by default); nothing is downloaded by it. (ARC-DEV-6399, ARC-DEV-6423)</summary>
    public bool LookForUpdates { get; init; } = true;

    /// <summary>The newer build the last look found; null without one. (ARC-DEV-6423)</summary>
    public LauncherFoundUpdate? FoundUpdate { get; init; }

    /// <summary>ARC-UI-4332: the font of the HD interface's text of art 229 (Alegreya SemiBold by default, owner 2026-12-08); only read with HD on.</summary>
    public HdTextFontChoice HdTextFont { get; init; } = HdTextFontChoices.Default;

    /// <summary>The HD fonts the player chose for the other places of the interface; only read with HD on. (ARC-UI-6554)</summary>
    public LauncherPlaceFonts HdPlaceFonts { get; init; } = LauncherPlaceFonts.Standard;

    /// <summary>The folder where the launcher looks for a newer archive of the HD; null for none. It may hold the address of a cloud account: it is never logged. (ARC-DEV-6659)</summary>
    public string? HdArchiveFolder { get; init; }

    /// <summary>How a fight with the gamepad looks: the styles of its marks and their motion. (ARC-GPAD-7072)</summary>
    public FightMarksChoice FightMarks { get; init; } = FightMarksChoice.Workshop;

    /// <summary>These settings with <paramref name="check"/>'s ready folder, source and identity; a folder that is not ready throws.</summary>
    public LauncherSettings WithGameFolder(GameFolderCheck check)
    {
        ArgumentNullException.ThrowIfNull(check);
        if (!check.Ready || check.Identity is null) throw new ArgumentException("A ready game folder is required.", nameof(check));
        return this with { GameRoot = check.Path, GameSource = check.Identity.GogMarker ? GameSource.Gog : GameSource.Other, GameIdentity = check.Identity };
    }
}

/// <summary>How a settings file read: absent (<see cref="Missing"/>), read (fields with an invalid value take their default and are
/// listed), not a settings object (<see cref="Invalid"/>: not JSON or not UTF-8, not an object, no <c>schema</c>, larger than
/// <see cref="LauncherSettingsCodec.MaxBytes"/>; such a file is replaced on the next write), a settings file of another schema
/// (<see cref="OtherSchema"/>: any <c>schema</c> but the integer 1, a newer build's, which this build never overwrites), or a file that
/// exists but cannot be read (<see cref="Unreadable"/>, never overwritten either). All but <see cref="Read"/> give the defaults.</summary>
public enum LauncherSettingsReadStatus { Missing, Read, Invalid, OtherSchema, Unreadable }

/// <param name="Defaulted">The keys present with a value this build cannot use, which took their default.</param>
/// <param name="UnknownKeys">The keys this build does not know (top level, and inside the <c>rules</c> and <c>display</c> objects as
/// <c>rules.KEY</c>, <c>rules.options.KEY</c>, <c>display.KEY</c>); a rewrite keeps them, so an older build does not erase a newer build's settings. Keys inside
/// <c>gameIdentity</c> are not kept (the identity is rewritten whole from a check), nor is a <c>rules</c> or <c>display</c> value that is
/// not an object.</param>
public sealed record LauncherSettingsRead(LauncherSettingsReadStatus Status, LauncherSettings Settings, IReadOnlyList<string> Defaulted,
    IReadOnlyList<string> UnknownKeys)
{
    internal JsonObject? Unknown { get; init; }
}

/// <summary>The text of the <c>launcher</c> line (once <c>launcher_v1.json</c>): a JSON object with <c>schema</c> 1, <c>gameRoot</c> (a path or null),
/// <c>gameSource</c> (<c>gog</c>, <c>other</c>), <c>gameIdentity</c> (null or <c>version</c>, <c>exeBytes</c>, <c>exeSha256</c>,
/// <c>gog</c>, <c>archives</c>: <c>[{"name","bytes"}]</c> in mount order), <c>showAtStart</c>, <c>rules</c>
/// (<c>{"active":"steamwoven"|"original"}</c>, and <c>options</c> with the numbers of <see cref="RuleOptions"/> that differ from the standard ones: <c>{"kill-experience":200}</c>), <c>display</c> (<c>window</c>: <c>windowed</c>/<c>fullscreen</c>, <c>fullscreenKind</c>: <c>exclusive</c>/<c>borderless</c>, absent is the system's own, <c>monitor</c>: -1 for the system's
/// choice, else the number with <c>monitorName</c>, <c>monitorX</c> and <c>monitorY</c>, ARC-UI-5789; an older file's <c>uiScale</c> is ignored and not written again) and <c>debugMode</c> (ARC-DEV-050; absent is off, so an older build's file reads as before) <c>holdToQuit</c> (ARC-DEV-2270; absent is on), <c>separateRenderThread</c> (ARC-RENDER-3420; absent is off) <c>skipStartupMovies</c> (ARC-UI-3453; absent is off) and <c>hdTextFont</c> (ARC-UI-4332: <c>alegreya</c>, <c>cantora</c>, <c>yrsa</c>, <c>gentium</c>, <c>grenze</c>, <c>old</c>; absent or unknown is <c>alegreya</c>), <c>lookForUpdates</c> (ARC-DEV-6399; absent is on) and <c>updateFound</c> (ARC-DEV-6423: <c>answered</c> and <c>build</c>, in the form of <c>build.json</c>; only there while a newer build is known). <c>gameRoot</c> must be a full path of this system. Reading never throws: see <see cref="LauncherSettingsReadStatus"/>.</summary>
public static class LauncherSettingsCodec
{
    public const int Schema = 1;
    /// <summary>A longer file is not read.</summary>
    public const int MaxBytes = 64 * 1024;
    public const int MaxArchives = GameFolderLocator.MaxArchives;
    public const int MaxArchiveName = GameFolderLocator.MaxPathLength;
    public const int MaxVersionLength = GameFolderLocator.MaxVersionLength;

    private static readonly string[] KnownKeys = ["schema", "gameRoot", "gameSource", "gameIdentity", "showAtStart", "rules", "display", "debugMode", "holdToQuit", "separateRenderThread", "skipStartupMovies", "hdTextFont", "hdPlaceFonts", "lookForUpdates", "updateFound", "hdArchiveFolder", "fightMarks"];
    private static readonly string[] DisplayKeys = ["window", "fullscreenKind", "monitor", "monitorName", "monitorX", "monitorY", "uiScale"];

    public static LauncherSettingsRead Deserialize(string? json)
    {
        if (json is null) return Defaults(LauncherSettingsReadStatus.Missing);
        if (json.Length > MaxBytes || Encoding.UTF8.GetByteCount(json) > MaxBytes) return Defaults(LauncherSettingsReadStatus.Invalid);
        try
        {
            if (JsonNode.Parse(json) is not JsonObject root) return Defaults(LauncherSettingsReadStatus.Invalid);
            // Enumerating the object materialises it, so a repeated key fails here (ArgumentException) as unreadable.
            var names = root.Select(property => property.Key).ToArray();
            // Any schema but the integer 1 is another build's file (never overwritten); only an object without one is invalid.
            if (!root.ContainsKey("schema")) return Defaults(LauncherSettingsReadStatus.Invalid);
            if (root["schema"] is not JsonValue schemaValue || schemaValue.GetValueKind() != JsonValueKind.Number || !schemaValue.TryGetValue<int>(out var schema)
                || schema != Schema) return Defaults(LauncherSettingsReadStatus.OtherSchema);
            var defaulted = new List<string>();
            var settings = LauncherSettings.Defaults;
            if (root.TryGetPropertyValue("gameRoot", out var gameRoot) && gameRoot is not null)
            {
                if (Text(gameRoot) is { } path && SafePath(path)) settings = settings with { GameRoot = path };
                else defaulted.Add("gameRoot");
            }
            if (root.TryGetPropertyValue("gameSource", out var source))
            {
                if (Text(source) is ("gog" or "other") and var name) settings = settings with { GameSource = name == "gog" ? GameSource.Gog : GameSource.Other };
                else defaulted.Add("gameSource");
            }
            if (root.TryGetPropertyValue("gameIdentity", out var identity) && identity is not null)
            {
                if (Identity(identity) is { } read) settings = settings with { GameIdentity = read };
                else defaulted.Add("gameIdentity");
            }
            if (root.TryGetPropertyValue("showAtStart", out var show))
            {
                if (Boolean(show) is { } value) settings = settings with { ShowAtStart = value };
                else defaulted.Add("showAtStart");
            }
            if (root.TryGetPropertyValue("debugMode", out var debug))
            {
                if (Boolean(debug) is { } value) settings = settings with { DebugMode = value };
                else defaulted.Add("debugMode");
            }
            if (root.TryGetPropertyValue("holdToQuit", out var hold))
            {
                if (Boolean(hold) is { } value) settings = settings with { HoldToQuit = value };
                else defaulted.Add("holdToQuit");
            }
            if (root.TryGetPropertyValue("separateRenderThread", out var thread))
            {
                if (Boolean(thread) is { } value) settings = settings with { SeparateRenderThread = value };
                else defaulted.Add("separateRenderThread");
            }
            if (root.TryGetPropertyValue("skipStartupMovies", out var skip))
            {
                if (Boolean(skip) is { } value) settings = settings with { SkipStartupMovies = value };
                else defaulted.Add("skipStartupMovies");
            }
            if (root.TryGetPropertyValue("lookForUpdates", out var look))
            {
                if (Boolean(look) is { } value) settings = settings with { LookForUpdates = value };
                else defaulted.Add("lookForUpdates");
            }
            if (root.TryGetPropertyValue("updateFound", out var found) && found is not null)
            {
                if (Found(found) is { } value) settings = settings with { FoundUpdate = value };
                else defaulted.Add("updateFound");
            }
            if (root.TryGetPropertyValue("hdArchiveFolder", out var archives) && archives is not null)
            {
                if (Text(archives) is { } path && SafePath(path)) settings = settings with { HdArchiveFolder = path };
                else defaulted.Add("hdArchiveFolder");
            }
            if (root.TryGetPropertyValue("hdTextFont", out var font))
            {
                if (HdTextFontChoices.TryParse(Text(font), out var choice)) settings = settings with { HdTextFont = choice };
                else defaulted.Add("hdTextFont");
            }
            if (root.TryGetPropertyValue("hdPlaceFonts", out var places))
            {
                var (fonts, whole) = LauncherPlaceFonts.Read(places);
                settings = settings with { HdPlaceFonts = fonts };
                if (!whole) defaulted.Add("hdPlaceFonts");
            }
            if (root.TryGetPropertyValue("fightMarks", out var marks))
            {
                var (choice, faults) = FightMarksChoice.Read(marks);
                settings = settings with { FightMarks = choice };
                defaulted.AddRange(faults.Select(name => name.Length == 0 ? "fightMarks" : "fightMarks." + name));
            }
            var unknownRules = new JsonObject();
            var unknownOptions = new JsonObject();
            if (root.TryGetPropertyValue("rules", out var rules))
            {
                if (rules is JsonObject block && block.TryGetPropertyValue("active", out var active) && RuleModeNames.TryParse(Text(active), out var mode))
                    settings = settings with { Rules = mode };
                else defaulted.Add("rules");
                if (rules is JsonObject kept)
                    foreach (var property in kept.Where(property => property.Key is not ("active" or "options"))) unknownRules[property.Key] = property.Value?.DeepClone();
                if (rules is JsonObject held && held.TryGetPropertyValue("options", out var options))
                    settings = settings with { RuleOptions = Options(options, defaulted, unknownOptions) };
            }
            var unknownDisplay = new JsonObject();
            if (root.TryGetPropertyValue("display", out var display))
            {
                if (Display(display) is { } read)
                {
                    settings = settings with { Display = read };
                    if (read.Monitor.IsSystem && Integer(display!["monitor"]) != LauncherMonitor.SystemNumber) defaulted.Add("display.monitor");
                }
                else defaulted.Add("display");
                if (display is JsonObject kept)
                    foreach (var property in kept.Where(property => !DisplayKeys.Contains(property.Key, StringComparer.Ordinal))) unknownDisplay[property.Key] = property.Value?.DeepClone();
            }
            var unknown = new JsonObject();
            foreach (var name in names.Where(name => !KnownKeys.Contains(name, StringComparer.Ordinal))) unknown[name] = root[name]?.DeepClone();
            if (unknownOptions.Count > 0) unknownRules["options"] = unknownOptions;
            if (unknownRules.Count > 0) unknown["rules"] = unknownRules;
            if (unknownDisplay.Count > 0) unknown["display"] = unknownDisplay;
            var unknownKeys = names.Where(name => !KnownKeys.Contains(name, StringComparer.Ordinal))
                .Concat(unknownRules.Where(property => property.Key != "options").Select(property => "rules." + property.Key)).Concat(unknownOptions.Select(property => "rules.options." + property.Key)).Concat(unknownDisplay.Select(property => "display." + property.Key)).ToArray();
            return new(LauncherSettingsReadStatus.Read, settings, defaulted.AsReadOnly(), unknownKeys) { Unknown = unknown };
        }
        // Text that is not valid UTF-16 is unreadable too, and so is a repeated key.
        catch (Exception error) when (error is JsonException or ArgumentException or InvalidOperationException or FormatException)
        {
            return Defaults(LauncherSettingsReadStatus.Invalid);
        }
    }

    /// <summary>The file text of <paramref name="settings"/>, keeping <paramref name="previous"/>'s unknown keys (a <see cref="LauncherSettingsReadStatus.Read"/> read only).
    /// Settings this codec cannot write back (an unsafe path, an invalid display or identity) throw. The settings file holds the text on one line (<paramref name="indented"/> false).</summary>
    public static string Serialize(LauncherSettings settings, LauncherSettingsRead? previous = null, bool indented = true)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (settings.GameRoot is { } path && !SafePath(path)) throw new ArgumentException("The game folder path cannot be stored.", nameof(settings));
        if (settings.HdArchiveFolder is { } archives && !SafePath(archives)) throw new ArgumentException("The folder of the HD archives cannot be stored.", nameof(settings));
        if (!Enum.IsDefined(settings.GameSource) || !Enum.IsDefined(settings.HdTextFont) || !settings.Display.Valid || settings.GameIdentity is { } identity && !Valid(identity))
            throw new ArgumentException("The settings cannot be stored.", nameof(settings));
        var kept = previous?.Status == LauncherSettingsReadStatus.Read ? previous.Unknown : null;
        var rules = new JsonObject { ["active"] = RuleModeNames.Name(settings.Rules) };
        if (kept?["rules"] is JsonObject unknownRules)
            foreach (var property in unknownRules) rules[property.Key] = property.Value?.DeepClone();
        foreach (var option in RuleOptions.All.Where(option => settings.RuleOptions[option] != option.Standard))
            (rules["options"] ??= new JsonObject())[option.Name] = settings.RuleOptions[option];
        var root = new JsonObject
        {
            ["schema"] = Schema,
            ["gameRoot"] = settings.GameRoot,
            ["gameSource"] = settings.GameSource == GameSource.Gog ? "gog" : "other",
            ["gameIdentity"] = settings.GameIdentity is null ? null : new JsonObject
            {
                ["version"] = settings.GameIdentity.Version,
                ["exeBytes"] = settings.GameIdentity.ExeBytes,
                ["exeSha256"] = settings.GameIdentity.ExeSha256,
                ["gog"] = settings.GameIdentity.GogMarker,
                ["archives"] = new JsonArray(settings.GameIdentity.Archives.Select(archive => (JsonNode)new JsonObject { ["name"] = archive.Name, ["bytes"] = archive.Bytes }).ToArray()),
            },
            ["showAtStart"] = settings.ShowAtStart,
            ["rules"] = rules,
            ["display"] = new JsonObject
            {
                ["window"] = settings.Display.WindowMode == LauncherWindowMode.Fullscreen ? "fullscreen" : "windowed",
                ["monitor"] = settings.Display.Monitor.Number,
            },
            ["debugMode"] = settings.DebugMode,
            ["holdToQuit"] = settings.HoldToQuit,
            ["separateRenderThread"] = settings.SeparateRenderThread,
            ["skipStartupMovies"] = settings.SkipStartupMovies,
            ["hdTextFont"] = HdTextFontChoices.Name(settings.HdTextFont),
            ["lookForUpdates"] = settings.LookForUpdates,
        };
        if (!settings.HdPlaceFonts.IsStandard) root["hdPlaceFonts"] = settings.HdPlaceFonts.ToJson();
        if (settings.FightMarks != FightMarksChoice.Workshop) root["fightMarks"] = settings.FightMarks.ToJson();
        if (settings.HdArchiveFolder is { } folder) root["hdArchiveFolder"] = folder;
        if (settings.FoundUpdate is { } found) root["updateFound"] = new JsonObject { ["answered"] = found.Answered, ["build"] = found.Build.ToJson() };
        if (settings.Display.Monitor is { IsSystem: false } monitor)
        {
            root["display"]!["monitorName"] = monitor.Name;
            if (monitor.X is { } x && monitor.Y is { } y) (root["display"]!["monitorX"], root["display"]!["monitorY"]) = (x, y);
        }
        if (settings.Display.Kind is { } kind) root["display"]!["fullscreenKind"] = kind == LauncherFullscreenKind.Exclusive ? "exclusive" : "borderless";
        if (kept?["display"] is JsonObject unknownDisplay)
            foreach (var property in unknownDisplay) root["display"]![property.Key] = property.Value?.DeepClone();
        if (kept is not null)
            foreach (var property in kept.Where(property => !KnownKeys.Contains(property.Key, StringComparer.Ordinal)))
                root[property.Key] = property.Value?.DeepClone();
        return root.ToJsonString(new JsonSerializerOptions { WriteIndented = indented });
    }

    private static LauncherSettingsRead Defaults(LauncherSettingsReadStatus status) => new(status, LauncherSettings.Defaults, [], []);

    /// <summary>The found build, read with the same care as a published <c>build.json</c>.</summary>
    private static LauncherFoundUpdate? Found(JsonNode node)
        => node is JsonObject found && Boolean(found["answered"]) is { } answered && found["build"] is JsonObject build
           && LauncherUpdateManifest.Parse(Encoding.UTF8.GetBytes(build.ToJsonString())) is { } manifest ? new(manifest, answered) : null;

    private static string? Text(JsonNode? node) => node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
    private static bool? Boolean(JsonNode? node) => node is JsonValue value && value.TryGetValue<bool>(out var flag) ? flag : null;
    private static long? Integer(JsonNode? node) => node is JsonValue value && value.GetValueKind() == JsonValueKind.Number && value.TryGetValue<long>(out var number) ? number : null;

    /// <summary>The options of the rules. A row that names no option goes to <paramref name="unknown"/>, a value outside its option's range to
    /// <paramref name="defaulted"/>: both are reported and change nothing.</summary>
    private static RuleOptions Options(JsonNode? node, List<string> defaulted, JsonObject unknown)
    {
        var options = RuleOptions.Standard;
        KeyValuePair<string, JsonNode?>[]? rows;
        // A name given twice throws here. It costs the options alone, not the game folder and the rest of the settings.
        try { rows = (node as JsonObject)?.ToArray(); }
        catch (ArgumentException) { rows = null; }
        if (rows is null) defaulted.Add("rules.options");
        foreach (var (name, value) in rows ?? [])
            if (RuleOptions.Find(name) is not { } option) unknown[name] = value?.DeepClone();
            else if (Integer(value) is { } number && option.Allows(number)) options = options.With(option, (int)number);
            else defaulted.Add("rules.options." + name);
        return options;
    }

    /// <summary>A full path of this system (a relative path or another system's would resolve against the working folder).</summary>
    public static bool SafePath(string path) => path.Length is > 0 and <= GameFolderLocator.MaxPathLength && !path.Any(char.IsControl) && path.Trim().Length > 0
                                                 && System.IO.Path.IsPathFullyQualified(path);

    private static LauncherDisplay? Display(JsonNode? node)
    {
        if (node is not JsonObject display) return null;
        var mode = Text(display["window"]) switch { "windowed" => LauncherWindowMode.Windowed, "fullscreen" => LauncherWindowMode.Fullscreen, _ => (LauncherWindowMode?)null };
        if (mode is null || Integer(display["monitor"]) is not (>= LauncherMonitor.SystemNumber and <= LauncherMonitor.MaxNumber and var number)) return null;
        return new(mode.Value, Monitor(display, (int)number) ?? LauncherMonitor.System)
        {
            Kind = Text(display["fullscreenKind"]) switch { "exclusive" => LauncherFullscreenKind.Exclusive, "borderless" => LauncherFullscreenKind.Borderless, _ => null },
        };
    }

    /// <summary>The stored monitor; null for a name or a place that cannot be one (the window mode beside it still counts).</summary>
    private static LauncherMonitor? Monitor(JsonObject display, int number)
    {
        if (number == LauncherMonitor.SystemNumber) return LauncherMonitor.System;
        var name = display["monitorName"] is null ? "" : Text(display["monitorName"]);
        if (name is null || !Place("monitorX", out var x) || !Place("monitorY", out var y)) return null;
        var monitor = new LauncherMonitor(number, name, x, y);
        return monitor.Valid ? monitor : null;

        bool Place(string key, out int? value)
        {
            value = null;
            if (display[key] is not { } node) return true;
            if (Integer(node) is not (>= -LauncherMonitor.MaxPlace and <= LauncherMonitor.MaxPlace and var place)) return false;
            value = (int)place;
            return true;
        }
    }

    private static GameFolderIdentity? Identity(JsonNode node)
    {
        if (node is not JsonObject identity || identity["archives"] is not JsonArray archives || archives.Count > MaxArchives
            || Boolean(identity["gog"]) is not { } gog) return null;
        var version = identity["version"] is null ? null : Text(identity["version"]) ?? "\0";
        long? exeBytes = identity["exeBytes"] is null ? null : Integer(identity["exeBytes"]) ?? -1;
        var exeSha256 = identity["exeSha256"] is null ? null : Text(identity["exeSha256"]) ?? "\0";
        var sizes = new List<GameArchiveSize>();
        foreach (var archive in archives)
        {
            if (archive is not JsonObject entry || Text(entry["name"]) is not { } name || Integer(entry["bytes"]) is not { } bytes) return null;
            sizes.Add(new(name, bytes));
        }
        var read = new GameFolderIdentity(version, exeBytes, exeSha256, gog, sizes.AsReadOnly());
        return Valid(read) ? read : null;
    }

    private static bool Valid(GameFolderIdentity identity)
        => (identity.Version is null || identity.Version.Length is > 0 and <= MaxVersionLength && identity.Version.All(c => c is >= ' ' and <= '~'))
           && identity.ExeBytes is null or >= 0
           && (identity.ExeSha256 is null || identity.ExeSha256.Length == 64 && identity.ExeSha256.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f'))
           && identity.Archives.Count <= MaxArchives
           && identity.Archives.All(archive => archive.Name.Length is > 0 and <= MaxArchiveName && !archive.Name.Any(char.IsControl) && archive.Bytes >= 0);
}
