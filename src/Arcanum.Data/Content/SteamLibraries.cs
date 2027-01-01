using System.Globalization;
using System.Runtime.Versioning;
using System.Text;

namespace Arcanum.Data.Content;

/// <summary>How Steam's library list read: <see cref="Read"/>, or why it gives no library (no file, unreadable, over a limit of
/// <see cref="SteamLibraryLimits"/>, or not the list's text form).</summary>
public enum SteamLibraryListStatus { Read, Missing, Unreadable, TooLarge, TooDeep, TooManyEntries, Damaged }

/// <summary>Limits of the library list, an untrusted file. A list names each library's installed apps, one short entry an app.</summary>
public sealed record SteamLibraryLimits
{
    public static readonly SteamLibraryLimits Default = new();
    public int MaxBytes { get; init; } = 1024 * 1024;
    /// <summary>Blocks inside blocks; Steam writes three (the list, a library, its apps).</summary>
    public int MaxDepth { get; init; } = 8;
    /// <summary>Key and value or key and block pairs in the whole file.</summary>
    public int MaxEntries { get; init; } = 32 * 1024;
    public int MaxLibraries { get; init; } = 64;
}

/// <summary>The library folders as the list writes them (Windows paths on Windows and in a bottle), in its order; empty unless
/// <see cref="SteamLibraryListStatus.Read"/>. Nothing else of the file is kept.</summary>
public sealed record SteamLibraryList(SteamLibraryListStatus Status, IReadOnlyList<string> Paths);

/// <summary>ARC-DEV-3517: where a normally installed Steam copy of Arcanum may be: <c>steamapps/common/Arcanum</c> of the Steam folder
/// and of every library its <c>steamapps/libraryfolders.vdf</c> names. That list is the only Steam file read, only the library paths
/// are taken from it, and nothing of it is logged; no account or settings file is opened. Never throws for a path or the file.</summary>
public static class SteamLibraries
{
    public const string ListFile = "libraryfolders.vdf";
    private static readonly string[] GameParts = ["steamapps", "common", "Arcanum"];

    /// <summary>Steam's install folder in the Windows registry (null when absent; a failed read is no path).</summary>
    [SupportedOSPlatform("windows")]
    public static string? WindowsInstallPath()
    {
        // Only the install folder values are read: the user's own key first, then the machine's 32-bit and plain views.
        (Microsoft.Win32.RegistryKey Hive, string Key, string Value)[] places =
        [
            (Microsoft.Win32.Registry.CurrentUser, @"Software\Valve\Steam", "SteamPath"),
            (Microsoft.Win32.Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath"),
            (Microsoft.Win32.Registry.LocalMachine, @"SOFTWARE\Valve\Steam", "InstallPath"),
        ];
        foreach (var (hive, key, value) in places)
        {
            try
            {
                using var opened = hive.OpenSubKey(key);
                if (opened?.GetValue(value) is string path && path.Length > 0) return path;
            }
            catch (Exception error) when (error is System.Security.SecurityException or IOException or UnauthorizedAccessException) { }
        }
        return null;
    }

    /// <summary>The existing game folders of the Steam in <paramref name="steamFolder"/> and its libraries, the Steam folder first. In a
    /// CrossOver bottle (<paramref name="bottle"/>) the list's Windows paths are mapped to this machine. A library whose path is not a
    /// full local path is passed over. The folders are not checked to be game folders.</summary>
    public static IReadOnlyList<string> GameFolders(string? steamFolder, string? bottle = null)
    {
        var found = new List<string>();
        foreach (var library in Folders(steamFolder, bottle))
        {
            try
            {
                // The names may be in other letters on Linux. The depot keeps the game in its own Arcanum subfolder (ARC-DEV-3522).
                if (FolderPaths.Existing(library, GameParts) is { } game && Directory.Exists(game)) found.Add(GameFolderLocator.GameSubfolder(game));
            }
            catch (Exception error) when (PathFailure(error)) { }
        }
        return found.AsReadOnly();
    }

    /// <summary>The Steam folder itself, then the libraries its list names, as paths of this machine (existing or not), under the same
    /// rules as <see cref="GameFolders"/>; empty when <paramref name="steamFolder"/> is no full local path.</summary>
    public static IReadOnlyList<string> Folders(string? steamFolder, string? bottle = null)
    {
        if (!Local(steamFolder)) return [];
        var folders = new List<string> { steamFolder! };
        foreach (var path in ReadList(FolderPaths.Existing(steamFolder!, "steamapps", ListFile) ?? Path.Combine(steamFolder!, "steamapps", ListFile)).Paths)
            if ((bottle is null ? path : InBottle(bottle, path)) is { } library && Local(library)) folders.Add(library);
        return folders.AsReadOnly();
    }

    /// <summary>Reads the library list <paramref name="file"/>.</summary>
    public static SteamLibraryList ReadList(string file, SteamLibraryLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(file);
        limits ??= SteamLibraryLimits.Default;
        try
        {
            using var stream = File.OpenRead(file);
            if (stream.Length > limits.MaxBytes) return new(SteamLibraryListStatus.TooLarge, []);
            var bytes = new byte[limits.MaxBytes + 1];
            var length = stream.ReadAtLeast(bytes, bytes.Length, throwOnEndOfStream: false);
            return Parse(bytes.AsSpan(0, length), limits);
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException) { return new(SteamLibraryListStatus.Missing, []); }
        catch (Exception error) when (PathFailure(error)) { return new(SteamLibraryListStatus.Unreadable, []); }
    }

    /// <summary>Parses the list: one <c>libraryfolders</c> block whose numbered entries are blocks with a <c>path</c>, or (older Steam)
    /// the path itself. Every other entry is checked for form and dropped.</summary>
    public static SteamLibraryList Parse(ReadOnlySpan<byte> bytes, SteamLibraryLimits? limits = null)
    {
        limits ??= SteamLibraryLimits.Default;
        if (bytes.Length > limits.MaxBytes) return new(SteamLibraryListStatus.TooLarge, []);
        string text;
        try { text = new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes); }
        catch (DecoderFallbackException) { return new(SteamLibraryListStatus.Damaged, []); }

        var paths = new List<string>();
        var at = text.StartsWith('\uFEFF') ? 1 : 0;
        int depth = 0, entries = 0;
        bool rootSeen = false, inLibrary = false, pathSeen = false;
        while (true)
        {
            SkipSpace(text, ref at);
            if (at == text.Length)
                return depth == 0 && rootSeen ? new(SteamLibraryListStatus.Read, paths.AsReadOnly()) : new(SteamLibraryListStatus.Damaged, []);
            if (text[at] == '}')
            {
                if (depth == 0) return new(SteamLibraryListStatus.Damaged, []);
                at++; depth--;
                if (depth == 1) inLibrary = false;
                continue;
            }
            if (Quoted(text, ref at) is not { } key) return new(SteamLibraryListStatus.Damaged, []);
            if (++entries > limits.MaxEntries) return new(SteamLibraryListStatus.TooManyEntries, []);
            SkipSpace(text, ref at);
            if (at < text.Length && text[at] == '{')
            {
                if (depth == 0)
                {
                    if (rootSeen || !string.Equals(key, "libraryfolders", StringComparison.OrdinalIgnoreCase)) return new(SteamLibraryListStatus.Damaged, []);
                    rootSeen = true;
                }
                else if (depth == 1) (inLibrary, pathSeen) = (Numbered(key), false);
                at++;
                if (++depth > limits.MaxDepth) return new(SteamLibraryListStatus.TooDeep, []);
                continue;
            }
            if (depth == 0 || Quoted(text, ref at) is not { } value) return new(SteamLibraryListStatus.Damaged, []);
            var named = depth == 2 && inLibrary && !pathSeen && string.Equals(key, "path", StringComparison.OrdinalIgnoreCase);
            if (!named && !(depth == 1 && Numbered(key))) continue;
            pathSeen = named;
            if (paths.Count == limits.MaxLibraries) return new(SteamLibraryListStatus.TooManyEntries, []);
            paths.Add(value);
        }
    }

    private static bool Numbered(string key) => int.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out _);

    private static void SkipSpace(string text, ref int at)
    {
        while (at < text.Length)
        {
            if (char.IsWhiteSpace(text[at])) at++;
            else if (text.AsSpan(at).StartsWith("//")) { while (at < text.Length && text[at] != '\n') at++; }
            else return;
        }
    }

    /// <summary>The quoted text at <paramref name="at"/> with its escapes undone; null when there is none or it does not end.</summary>
    private static string? Quoted(string text, ref int at)
    {
        if (at >= text.Length || text[at] != '"') return null;
        var result = new StringBuilder();
        for (at++; at < text.Length; at++)
        {
            if (text[at] == '"') { at++; return result.ToString(); }
            if (text[at] != '\\') { result.Append(text[at]); continue; }
            if (++at == text.Length) return null;
            switch (text[at])
            {
                case '\\' or '"': result.Append(text[at]); break;
                case 'n': result.Append('\n'); break;
                case 't': result.Append('\t'); break;
                default: return null;
            }
        }
        return null;
    }

    /// <summary>A bottle's Windows path on this machine: <c>C:</c> is its <c>drive_c</c>, another letter the drive link in its
    /// <c>dosdevices</c>; null for anything else (a network or relative path, a parent segment, no such drive).</summary>
    private static string? InBottle(string bottle, string path)
    {
        if (!OnDrive(path)) return null;
        var parts = path[3..].Split('\\', '/').Where(part => part.Length > 0).ToArray();
        if (parts.Any(part => part is "." or ".." || part.Contains(':'))) return null;
        try
        {
            var letter = char.ToLowerInvariant(path[0]);
            var drive = letter == 'c' ? Path.Combine(bottle, "drive_c")
                : Directory.ResolveLinkTarget(Path.Combine(bottle, "dosdevices", letter + ":"), returnFinalTarget: true)?.FullName;
            return drive is null ? null : Path.Combine([drive, .. parts]);
        }
        catch (Exception error) when (PathFailure(error)) { return null; }
    }

    /// <summary>A full path on this machine without a parent segment; a network path is none, since asking for it can stall the start.</summary>
    internal static bool Local(string? path)
        => !string.IsNullOrWhiteSpace(path) && path.Length <= GameFolderLocator.MaxPathLength && !path.Any(char.IsControl)
           && Path.IsPathFullyQualified(path) && (OperatingSystem.IsWindows() ? OnDrive(path) : !path.StartsWith("//", StringComparison.Ordinal))
           && !path.Split('\\', '/').Contains("..");

    /// <summary>A Windows path from a drive's root (<c>C:\</c> or <c>c:/</c>); a network or device path in any spelling is none.</summary>
    internal static bool OnDrive(string path)
        => path.Length >= 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] is ('\\' or '/');

    internal static bool PathFailure(Exception error)
        => error is IOException or UnauthorizedAccessException or ArgumentException or System.Security.SecurityException or NotSupportedException;
}
