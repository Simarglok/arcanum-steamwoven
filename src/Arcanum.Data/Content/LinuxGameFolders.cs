using System.Text.Json;

namespace Arcanum.Data.Content;

/// <summary>Where a copy of Arcanum may lie on SteamOS and other Linux systems (ARC-DEV-7040). The game is a Windows one there: Steam keeps it in a library like any other game, Heroic and Lutris
/// install the copy from GOG below the home folder. Only these places are looked at. Of Steam the library list is read (<see cref="SteamLibraries"/>), of Heroic the list of the installed GOG games, and of that only the
/// folder of Arcanum is taken. The paths are those the programs' own sources and documents name, not yet seen on a device (level F0).</summary>
internal static class LinuxGameFolders
{
    /// <summary>A longer list of Heroic is not read, and at most this many folders of one parent are looked into.</summary>
    public const int MaxListBytes = 4 * 1024 * 1024, MaxFolders = 64;

    /// <summary>Steam of the system (as SteamOS has it), of Debian's package, of Flatpak and of Snap; last the links Steam itself keeps, whose target is mostly one of the first.</summary>
    private static readonly string[][] Steam =
    [
        [".local", "share", "Steam"], [".steam", "debian-installation"],
        [".var", "app", "com.valvesoftware.Steam", ".local", "share", "Steam"], [".var", "app", "com.valvesoftware.Steam", "data", "Steam"],
        ["snap", "steam", "common", ".local", "share", "Steam"],
        [".steam", "steam"], [".steam", "root"],
    ];

    private static readonly string[][] HeroicLists =
    [
        [".config", "heroic", "gog_store", "installed.json"], [".var", "app", "com.heroicgameslauncher.hgl", "config", "heroic", "gog_store", "installed.json"],
    ];

    /// <summary>The folders that hold games by default: Heroic's, Lutris' own and the one it has for GOG.</summary>
    private static readonly string[][] Games = [["Games", "Heroic"], ["Games"], ["Games", "gog"]];

    /// <summary>The existing folders in the order they are tried: Steam's libraries, what Heroic says it installed, then the folders called Arcanum… in the usual places. One folder may be named twice, by two links.</summary>
    public static IEnumerable<string> Find(string home)
    {
        foreach (var steam in Steam)
            foreach (var game in SteamLibraries.GameFolders(Path.Combine([home, .. steam]))) yield return game;
        foreach (var list in HeroicLists)
            if (HeroicFolder(Path.Combine([home, .. list])) is { } game) yield return game;
        foreach (var games in Games)
            foreach (var folder in Named(Path.Combine([home, .. games])))
                yield return InPrefix(folder) ?? folder;
    }

    private static string[] Named(string parent)
    {
        try
        {
            return !Directory.Exists(parent) ? [] : [.. Directory.EnumerateDirectories(parent)
                .Where(folder => Path.GetFileName(folder).StartsWith("arcanum", StringComparison.OrdinalIgnoreCase)).Order(StringComparer.Ordinal).Take(MaxFolders)];
        }
        catch (Exception error) when (SteamLibraries.PathFailure(error)) { return []; }
    }

    /// <summary>Lutris gives each game a Windows disk of its own; the installer of GOG puts the game into its usual folder there.</summary>
    private static string? InPrefix(string folder)
        => GameFolderLocator.InstallFolders.Select(parts => FolderPaths.Existing(folder, ["drive_c", .. parts])).FirstOrDefault(game => game is not null);

    /// <summary>The folder Heroic installed Arcanum into, also one on a memory card: <c>{"installed": [{"appName": "1207658829", "install_path": "…"}]}</c>. Null for no such list, game or folder.</summary>
    private static string? HeroicFolder(string list)
    {
        try
        {
            if (!File.Exists(list) || new FileInfo(list).Length > MaxListBytes) return null;
            using var document = JsonDocument.Parse(File.ReadAllBytes(list), new JsonDocumentOptions { MaxDepth = 16 });
            if (document.RootElement.ValueKind != JsonValueKind.Object || !document.RootElement.TryGetProperty("installed", out var installed) || installed.ValueKind != JsonValueKind.Array) return null;
            foreach (var game in installed.EnumerateArray())
                if (Text(game, "appName") == GameFolderLocator.GogProductId && Text(game, "install_path") is { } path && SteamLibraries.Local(path) && Directory.Exists(path)) return path;
            return null;
        }
        // A text that is not whole letters is an InvalidOperationException.
        catch (Exception error) when (error is JsonException or InvalidOperationException || SteamLibraries.PathFailure(error)) { return null; }
    }

    private static string? Text(JsonElement element, string name)
        => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
