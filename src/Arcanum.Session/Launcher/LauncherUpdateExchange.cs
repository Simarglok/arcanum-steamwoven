using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Arcanum.Session.Launcher;

/// <summary>Whether the running build can be exchanged where it lies.</summary>
public enum LauncherUpdatePlaceStatus
{
    Ready,
    /// <summary>Not a player's package of a system that has published ones: no look at all.</summary>
    NoPackage,
    /// <summary>macOS runs the app from a hidden read-only copy (App Translocation).</summary>
    Translocated,
    /// <summary>The player renamed the program of Windows or Linux, so a package has nothing of its name to put in its place.</summary>
    Renamed,
}

/// <summary>Where the running build lies. <see cref="Folder"/> is the folder whose entries are exchanged: on macOS the one holding the app
/// (<see cref="Program"/> is the app's name), on Windows and Linux the game folder (<see cref="Program"/> is the program's file name).</summary>
public sealed record LauncherUpdatePlace(LauncherUpdatePlaceStatus Status, LauncherUpdateSystem System, string Folder, string Program)
{
    public string Start => Path.Combine(Folder, Program);
    /// <summary>The name the program has in a package of this system.</summary>
    public string PackagedProgram => LauncherUpdatePackage.ProgramOf(System);
}

/// <summary>How the last exchange ended, read once by the next start.</summary>
/// <param name="Detail">The helper's words, for the log.</param>
public sealed record LauncherUpdateResult(bool Updated, string Detail);

/// <summary>
/// Exchanges the running build for a downloaded one. The launcher unpacks the package beside the build (<see cref="Prepare"/>); then a small helper
/// script of the system's own shell waits until the launcher has ended, moves the build's own entries into <see cref="PreviousName"/>, moves the new
/// ones into their place and starts them (<see cref="StartHelper"/>). Every move is a rename on one disk, and a step that fails undoes the ones before it.
/// Only the entries named by <see cref="WriteListsAsync"/> are moved, so whatever else lies there (reports, an HD pack, the player's own files) stays; saves
/// and settings lie in the user folder and are not touched. (ARC-DEV-6399)
/// </summary>
public static class LauncherUpdateExchange
{
    /// <summary>The name of the player's build; a profiling package has another one and is not exchanged.</summary>
    public const string Product = LauncherUpdatePackage.Product;
    /// <summary>The work folder beside the build; gone after a finished exchange.</summary>
    public const string StagingName = ".arcanum-steamwoven-update";
    /// <summary>Holds the build before, once.</summary>
    public const string PreviousName = "Arcanum Steamwoven previous build";
    /// <summary>The helper's answer, in the user folder.</summary>
    public const string ResultName = "update-result.txt";
    /// <summary>The argument that opens the launcher screen after the restart, so the player sees how it went.</summary>
    internal const string LauncherArgument = "--launcher";
    private const string PackageName = "package", NewName = "new", ListName = "entries.txt", PreviousListName = "previous.txt", AttemptName = "attempt", BeganName = "began-";
    private const int MaxResultBytes = 4096;
    // Never moved, whatever a package holds.
    private static readonly string[] PlayersOwn = ["reports", "saves", "hd-pack", StagingName, PreviousName];

    /// <summary>The place of the build that runs from <paramref name="executable"/>. Touches no file: whether the folder may be written shows when the
    /// player asks for the update, because macOS may then ask them about the folder.</summary>
    /// <param name="packaged">A player's package with a build stamp, not a source run.</param>
    public static LauncherUpdatePlace Locate(bool packaged, string executable)
        => Locate(packaged, executable, OperatingSystem.IsMacOS() ? LauncherUpdateSystem.MacArm64 : OperatingSystem.IsWindows() ? LauncherUpdateSystem.WindowsX64
            : OperatingSystem.IsLinux() && RuntimeInformation.ProcessArchitecture == Architecture.X64 ? LauncherUpdateSystem.LinuxX64 : null);

    internal static LauncherUpdatePlace Locate(bool packaged, string executable, LauncherUpdateSystem? on)
    {
        var none = new LauncherUpdatePlace(LauncherUpdatePlaceStatus.NoPackage, on ?? LauncherUpdateSystem.MacArm64, "", "");
        if (!packaged || on is not { } system || string.IsNullOrEmpty(executable) || !Path.IsPathFullyQualified(executable) || executable.Any(char.IsControl)) return none;
        var program = Path.GetFullPath(executable);
        if (system == LauncherUpdateSystem.MacArm64)
        {
            // X.app/Contents/MacOS/X
            var bundle = Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(program)));
            if (bundle is null || !bundle.EndsWith(".app", StringComparison.OrdinalIgnoreCase)) return none;
            program = bundle;
        }
        if (Path.GetDirectoryName(program) is not { } folder) return none;
        var place = new LauncherUpdatePlace(LauncherUpdatePlaceStatus.Ready, system, folder, Path.GetFileName(program));
        if (system != LauncherUpdateSystem.MacArm64 && !place.Program.Equals(LauncherUpdatePackage.ProgramOf(system), system == LauncherUpdateSystem.LinuxX64 ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase)) return place with { Status = LauncherUpdatePlaceStatus.Renamed };
        return system == LauncherUpdateSystem.MacArm64 && program.Contains("/AppTranslocation/", StringComparison.Ordinal) ? place with { Status = LauncherUpdatePlaceStatus.Translocated } : place;
    }

    /// <summary>Downloads and unpacks the package beside the build. After <see cref="LauncherUpdateStatus.Done"/> only <see cref="StartHelper"/> is
    /// left; any other end leaves the build as it was. The downloaded file is kept until the exchange, so a second try does not fetch it again.</summary>
    /// <param name="progress">The bytes downloaded so far, from another thread.</param>
    /// <param name="unpacking">Called once when the download is complete.</param>
    public static Task<(LauncherUpdateStatus Status, string? Detail)> PrepareAsync(LauncherUpdateSource source, LauncherUpdateManifest build, LauncherUpdatePlace place,
        Action<long>? progress = null, Action? unpacking = null, CancellationToken cancel = default)
        => PrepareAsync(source, build, place, new LauncherUpdateLimits(), GogInstallerUnpacker.DiskFreeSpace, progress, unpacking, cancel);

    internal static async Task<(LauncherUpdateStatus Status, string? Detail)> PrepareAsync(LauncherUpdateSource source, LauncherUpdateManifest build, LauncherUpdatePlace place,
        LauncherUpdateLimits limits, Func<string, long?> freeSpace, Action<long>? progress, Action? unpacking, CancellationToken cancel)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(build);
        ArgumentNullException.ThrowIfNull(place);
        if (place.Status != LauncherUpdatePlaceStatus.Ready) return (LauncherUpdateStatus.CannotWrite, place.Status.ToString());
        if (build.For(place.System) is not { } package) return (LauncherUpdateStatus.Broken, "no package of this system");
        var staging = Path.Combine(place.Folder, StagingName);
        var fresh = Path.Combine(staging, NewName);
        try
        {
            if (new DirectoryInfo(staging).LinkTarget is not null) return (LauncherUpdateStatus.CannotWrite, "the work folder is a link");
            Directory.CreateDirectory(staging);
            var archive = Path.Combine(staging, PackageName + Path.GetExtension(package.File).ToLowerInvariant());
            // A package unpacks to about three times its size.
            if (freeSpace(staging) is { } free && free < package.Bytes * 5) return (LauncherUpdateStatus.NoSpace, $"{free} bytes free, {package.Bytes * 5} needed");
            var (status, detail) = await source.DownloadAsync(build, package, archive, progress, cancel).ConfigureAwait(false);
            if (status != LauncherUpdateStatus.Done) return (status, detail);
            unpacking?.Invoke();
            Clear(fresh);
            Directory.CreateDirectory(fresh);
            try { LauncherUpdatePackage.Unpack(package, archive, fresh, place.Program, limits, cancel); }
            catch (InvalidDataException)
            {
                Clear(fresh);
                File.Delete(archive);
                throw;
            }
            await WriteListsAsync(place, cancel).ConfigureAwait(false);
            return (LauncherUpdateStatus.Done, null);
        }
        catch (InvalidDataException error) { return (LauncherUpdateStatus.Broken, error.Message); }
        catch (OperationCanceledException) { return (LauncherUpdateStatus.Cancelled, null); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return (LauncherUpdateStatus.CannotWrite, error.Message); }
    }

    /// <summary>Tells the helper what to move: the entries of the build, and those of the build before in the previous folder. On macOS an entry is the
    /// app; on Windows and Linux it is what a package of this game consists of and whatever a new entry would replace. Anything else stays where it is. A package that
    /// wants the place of the player's own things is refused.</summary>
    internal static async Task WriteListsAsync(LauncherUpdatePlace place, CancellationToken cancel)
    {
        var staging = Path.Combine(place.Folder, StagingName);
        var added = new DirectoryInfo(Path.Combine(staging, NewName)).EnumerateFileSystemInfos().Select(entry => entry.Name)
            // On Linux readme.txt of the player is another file than README.txt of the package, and stays.
            .ToHashSet(place.System == LauncherUpdateSystem.LinuxX64 ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase);
        if (added.FirstOrDefault(name => PlayersOwn.Contains(name, StringComparer.OrdinalIgnoreCase)) is { } taken) throw new InvalidDataException("the package holds " + taken);
        if (!added.Contains(place.Program)) throw new InvalidDataException("the package has no " + place.Program);
        var current = Own(place.Folder);
        added.UnionWith(current); // they take their places in the previous folder
        var previous = Path.Combine(place.Folder, PreviousName);
        await WriteAsync(PreviousListName, Directory.Exists(previous) ? Own(previous) : []).ConfigureAwait(false);
        await WriteAsync(ListName, current).ConfigureAwait(false);

        string[] Own(string folder) => new DirectoryInfo(folder).EnumerateFileSystemInfos().Select(entry => entry.Name)
            .Where(name => added.Contains(name) || place.System != LauncherUpdateSystem.MacArm64
                && (name.Equals("ffmpeg", StringComparison.OrdinalIgnoreCase) || LauncherUpdatePackage.IsDataFolder(place.System, name)))
            .Order(StringComparer.Ordinal).ToArray();
        Task WriteAsync(string list, string[] names)
            => File.WriteAllTextAsync(Path.Combine(staging, list), string.Concat(names.Select(name => name + "\n")), new UTF8Encoding(false), cancel);
    }

    /// <summary>Starts the helper, which waits for the end of process <paramref name="process"/>, and waits until it has begun. False: it did not, and
    /// nothing will happen. After true the launcher must quit.</summary>
    /// <param name="userFolder">Takes the helper's answer (<see cref="TakeResult"/>).</param>
    public static Task<bool> StartHelperAsync(LauncherUpdatePlace place, string userFolder, int process) => StartHelperAsync(place, userFolder, process, TimeSpan.FromSeconds(20), 60);

    /// <param name="started">Gets the helper's process number, for a test that waits for its end.</param>
    internal static async Task<bool> StartHelperAsync(LauncherUpdatePlace place, string userFolder, int process, TimeSpan begin, int waitSeconds, Action<int>? started = null)
    {
        ArgumentNullException.ThrowIfNull(place);
        ArgumentException.ThrowIfNullOrEmpty(userFolder);
        var staging = Path.Combine(place.Folder, StagingName);
        var attempt = Guid.NewGuid().ToString("N");
        var mark = Path.Combine(staging, AttemptName);
        var began = Path.Combine(staging, BeganName + attempt);
        var windows = OperatingSystem.IsWindows();
        var script = Path.Combine(staging, windows ? "exchange.ps1" : "exchange.sh");
        try
        {
            if (!File.Exists(Path.Combine(staging, ListName)) || !File.Exists(Path.Combine(staging, PreviousListName))) return false;
            await File.WriteAllTextAsync(mark, attempt).ConfigureAwait(false);
            // Windows PowerShell reads a script without a mark in the old code page.
            await File.WriteAllTextAsync(script, windows ? LauncherUpdateScripts.Windows : LauncherUpdateScripts.Unix, new UTF8Encoding(windows)).ConfigureAwait(false);
            var start = new ProcessStartInfo
            {
                FileName = windows ? Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe") : "/bin/sh",
                // The system's own start on Windows: the helper must not inherit the game's open files, and a folder that is a program's
                // working folder cannot be moved.
                UseShellExecute = windows, WindowStyle = ProcessWindowStyle.Hidden, CreateNoWindow = true, WorkingDirectory = Path.GetTempPath(),
            };
            string[] arguments = [script, staging, place.Folder, place.Program, Path.Combine(place.Folder, PreviousName), Path.Combine(userFolder, ResultName),
                process.ToString(System.Globalization.CultureInfo.InvariantCulture), waitSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture), attempt];
            if (windows) foreach (var option in (string[])["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File"]) start.ArgumentList.Add(option);
            foreach (var argument in arguments) start.ArgumentList.Add(argument);
            using var helper = Process.Start(start);
            if (helper is not null) started?.Invoke(helper.Id);
            for (var clock = Stopwatch.StartNew(); clock.Elapsed < begin; await Task.Delay(50).ConfigureAwait(false))
                if (File.Exists(began)) return true;
            // It may still begin later, when nobody would expect it: it ends itself without its mark.
            File.Delete(mark);
            return false;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception) { return false; }
    }

    /// <summary>The answer of the last exchange, removed once read; null without one.</summary>
    public static LauncherUpdateResult? TakeResult(string userFolder)
    {
        ArgumentException.ThrowIfNullOrEmpty(userFolder);
        var path = Path.Combine(userFolder, ResultName);
        try
        {
            // An empty one is still being written, by the helper of a build before this rule: whoever took it away would lose the answer. (ARC-DEV-6648)
            if (!File.Exists(path) || new FileInfo(path).Length == 0) return null;
            var text = new FileInfo(path).Length <= MaxResultBytes ? File.ReadAllText(path).Trim() : "";
            File.Delete(path);
            return new(text == "updated", text);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Removes the work folder (an interrupted download, a package that is no longer the newest). Never while a helper may use it.</summary>
    public static void Clean(LauncherUpdatePlace place)
    {
        ArgumentNullException.ThrowIfNull(place);
        if (place.Status != LauncherUpdatePlaceStatus.Ready) return;
        try
        {
            LauncherUpdatePackage.Unmount(Path.Combine(place.Folder, StagingName, NewName));
            Clear(Path.Combine(place.Folder, StagingName));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    private static void Clear(string folder)
    {
        if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
    }
}
