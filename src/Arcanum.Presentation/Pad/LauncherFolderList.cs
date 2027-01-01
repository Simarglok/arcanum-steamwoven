namespace Arcanum.Presentation.Pad;

/// <summary>What the player is asked for: a folder, or with <paramref name="Extension"/> (".exe") a file of that kind.</summary>
/// <param name="NewFolder">A folder that need not be there yet is asked for: this name is offered in the folder shown. The list makes nothing; who gets the path does.</param>
/// <param name="Fits">Whether a folder is already what is asked for, by the check of who gets the path; the focus of such a folder begins on taking it.</param>
public sealed record LauncherPick(string Title, string? Extension = null, string? NewFolder = null, Func<string, bool>? Fits = null);

/// <summary>A folder the list offers at its top: the home folder, a drive.</summary>
public sealed record LauncherPlace(string Text, string Path);

/// <summary>What a folder holds, names alone, or that it cannot be read.</summary>
public sealed record LauncherFolderContent(IReadOnlyList<string> Folders, IReadOnlyList<string> Files, bool Readable = true)
{
    public static LauncherFolderContent Unreadable { get; } = new([], [], false);
}

public enum LauncherFolderRowKind { Up, Use, UseNew, Folder, File }

/// <summary>One line of the list; <paramref name="Path"/> is null where Up leads to the top.</summary>
public sealed record LauncherFolderRow(LauncherFolderRowKind Kind, string Text, string? Path);

/// <summary>The launcher's own list of folders for the gamepad, where the system's window takes none. It only reads. The top is the list of places; B goes up one folder, from a place to the top, and closes there.</summary>
public sealed class LauncherFolderList
{
    /// <summary>So many entries of a folder are shown and so many looked at; a remark says when some are left out.</summary>
    public const int MaxShown = 1000, MaxRead = 20_000;
    private const int MaxNewNames = 50;
    private readonly LauncherPick _pick;
    private readonly IReadOnlyList<LauncherPlace> _places;
    private readonly Func<string, LauncherFolderContent> _read;

    /// <param name="start">The best folder known; the nearest folder above it that can be read opens, else the places.</param>
    public LauncherFolderList(LauncherPick pick, IReadOnlyList<LauncherPlace> places, string? start, Func<string, LauncherFolderContent>? read = null)
    {
        (_pick, _places, _read) = (pick, places, read ?? Read);
        for (var at = Full(start); at is not null; at = Path.GetDirectoryName(at))
            if (_read(at) is { Readable: true } content) { Fill(at, content, null); return; }
        ShowPlaces(null);
    }

    public string Title => _pick.Title;
    /// <summary>The folder shown; null at the top.</summary>
    public string? Folder { get; private set; }
    public IReadOnlyList<LauncherFolderRow> Rows { get; private set; } = [];
    /// <summary>The row that takes the focus: the folder one came up from, else taking a folder that fits, else the first entry.</summary>
    public int Focus { get; private set; }
    /// <summary>Why a folder did not open, or what the list leaves out; empty when there is nothing to say.</summary>
    public string Remark { get; private set; } = "";
    public string Where => Folder ?? "Places on this device";

    /// <summary>Opens the row's folder, or gives the path when the row is what the player was asked for.</summary>
    public string? Choose(int row)
    {
        if (row < 0 || row >= Rows.Count) return null;
        var (kind, _, path) = Rows[row];
        if (kind is LauncherFolderRowKind.Use or LauncherFolderRowKind.UseNew or LauncherFolderRowKind.File) return path;
        if (kind == LauncherFolderRowKind.Up) Back(); else Open(path!, null, row);
        return null;
    }

    /// <summary>One level up; false at the top, where the list closes.</summary>
    public bool Back()
    {
        if (Folder is not { } from) return false;
        // Above a folder that cannot be read may lie one that can.
        for (var above = Above(from); above is not null; above = Above(above))
            if (_read(above) is { Readable: true } content) { Fill(above, content, from); return true; }
        ShowPlaces(from);
        return true;
    }

    private string? Above(string folder) => _places.Any(place => Same(place.Path, folder)) ? null : Path.GetDirectoryName(folder);

    private void Open(string folder, string? from, int row)
    {
        if (_read(folder) is { Readable: true } content) { Fill(folder, content, from); return; }
        (Remark, Focus) = ($"{folder} cannot be read.", row);
    }

    private void Fill(string folder, LauncherFolderContent content, string? from)
    {
        var rows = new List<LauncherFolderRow> { new(LauncherFolderRowKind.Up, "Up one level", Above(folder)) };
        if (_pick.Extension is null) rows.Add(new(LauncherFolderRowKind.Use, "Use this folder", folder));
        if (_pick.NewFolder is { } name && Enumerable.Range(1, MaxNewNames).Select(at => at == 1 ? name : $"{name} {at}")
                .FirstOrDefault(free => !content.Folders.Concat(content.Files).Contains(free, StringComparer.OrdinalIgnoreCase)) is { } made)
            rows.Add(new(LauncherFolderRowKind.UseNew, $"Use a new folder here: {made}", Path.Combine(folder, made)));
        var first = rows.Count;
        var entries = Sorted(content.Folders).Select(entry => new LauncherFolderRow(LauncherFolderRowKind.Folder, entry, Path.Combine(folder, entry))).ToList();
        if (_pick.Extension is { } extension)
            entries.AddRange(Sorted(content.Files.Where(file => file.EndsWith(extension, StringComparison.OrdinalIgnoreCase)))
                .Select(entry => new LauncherFolderRow(LauncherFolderRowKind.File, entry, Path.Combine(folder, entry))));
        rows.AddRange(entries.Take(MaxShown));
        (Folder, Rows) = (folder, rows);
        Remark = entries.Count > MaxShown || content.Folders.Count + content.Files.Count >= MaxRead ? "This folder holds more than the list shows."
            : _pick.Extension is { } wanted && entries.All(entry => entry.Kind != LauncherFolderRowKind.File) ? $"No {wanted} file in this folder." : "";
        var came = from is null ? -1 : rows.FindIndex(row => row.Kind == LauncherFolderRowKind.Folder && Same(row.Path!, from));
        var use = rows.FindIndex(row => row.Kind == LauncherFolderRowKind.Use);
        Focus = came >= 0 ? came : use >= 0 && Fits(folder) ? use : Math.Min(first, rows.Count - 1);
    }

    private bool Fits(string folder)
    {
        try { return _pick.Fits?.Invoke(folder) ?? false; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return false; }
    }

    private void ShowPlaces(string? from)
    {
        (Folder, Remark) = (null, _places.Count == 0 ? "No folder of this device is known." : "");
        Rows = [.. _places.Select(place => new LauncherFolderRow(LauncherFolderRowKind.Folder, place.Text, place.Path))];
        Focus = from is null ? 0 : Math.Max(0, _places.ToList().FindIndex(place => Same(place.Path, from)));
    }

    /// <summary>The top of the list: the home folder and the downloads, then every drive of Windows, the disks of macOS (/Volumes), or elsewhere the folders memory cards and other disks are put into, as far as they are there, and the root.</summary>
    public static IReadOnlyList<LauncherPlace> PlacesOf(bool windows, bool mac, string? home, string? downloads, Func<IEnumerable<string>> drives, Func<string, bool>? there = null)
    {
        var places = new List<LauncherPlace>();
        if (Full(home) is { } own) places.Add(new($"Home ({own})", own));
        if (Full(downloads) is { } loads && !places.Any(place => Same(place.Path, loads))) places.Add(new($"Downloads ({loads})", loads));
        if (mac) places.Add(new("Disks (/Volumes)", "/Volumes"));
        else if (!windows)
        {
            places.AddRange(Disks.Where(there ?? Directory.Exists).Select(disks => new LauncherPlace($"Memory cards and disks ({disks})", disks)));
            places.Add(new("The whole system (/)", "/"));
        }
        else
            try { places.AddRange(drives().Select(drive => new LauncherPlace($"Drive {drive}", drive))); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        return places;
    }

    private static readonly string[] Disks = ["/run/media", "/media", "/mnt"];

    /// <summary>Whether the game runs in the gaming mode of SteamOS, by what that mode tells every program.</summary>
    public static bool GamingMode(Func<string, string?> variable)
    {
        ArgumentNullException.ThrowIfNull(variable);
        return variable("GAMESCOPE_WAYLAND_DISPLAY") is { Length: > 0 } || (variable("XDG_CURRENT_DESKTOP") ?? "").Split(':').Contains("gamescope", StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The names in a folder without the system's own and those that begin with a dot. A folder merely marked as hidden is shown: Steam and CrossOver keep games under such ones.</summary>
    public static LauncherFolderContent Read(string folder)
    {
        try
        {
            var (folders, files) = (new List<string>(), new List<string>());
            foreach (var entry in new DirectoryInfo(folder).EnumerateFileSystemInfos("*", new EnumerationOptions { AttributesToSkip = FileAttributes.System, IgnoreInaccessible = false }).Take(MaxRead))
                if (!entry.Name.StartsWith('.')) (entry.Attributes.HasFlag(FileAttributes.Directory) ? folders : files).Add(entry.Name);
            return new(folders, files);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or NotSupportedException) { return LauncherFolderContent.Unreadable; }
    }

    private static IEnumerable<string> Sorted(IEnumerable<string> names) => names.OrderBy(name => name, StringComparer.OrdinalIgnoreCase);

    private static bool Same(string one, string other) => string.Equals(Path.TrimEndingDirectorySeparator(one), Path.TrimEndingDirectorySeparator(other), StringComparison.OrdinalIgnoreCase);

    private static string? Full(string? path) => string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) ? null : Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
}
