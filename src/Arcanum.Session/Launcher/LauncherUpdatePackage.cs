using System.Diagnostics;
using System.Formats.Tar;
using System.IO.Compression;
using Arcanum.Data.Hd;

namespace Arcanum.Session.Launcher;

/// <summary>What a downloaded package may hold; the numbers are several times those of today's packages.</summary>
internal sealed record LauncherUpdateLimits
{
    public int Files { get; init; } = 10_000;
    public long Bytes { get; init; } = 4L * 1024 * 1024 * 1024;
}

/// <summary>
/// Unpacks a downloaded package into an empty folder: the zip of Windows and the .tar.gz of Linux entry by entry with checked names and sizes, the disk image of macOS with
/// the system's own tools. The package is checked against its SHA-256 once more first, so nothing is unpacked from a file that changed on the disk,
/// and the result must look like this game. Nothing of the package is started. (ARC-DEV-6399)
/// </summary>
internal static class LauncherUpdatePackage
{
    /// <summary>The name every package gives the game: the one top folder of the zip and the .tar.gz, the app in the disk image.</summary>
    public const string Product = "Arcanum Steamwoven";
    public const string MacProduct = Product + ".app";
    public const string BundleId = "org.arcanumsteamwoven.game";
    private const UnixFileMode Plain = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead,
        Runs = UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;
    private static readonly char[] BadNameCharacters = ['<', '>', ':', '"', '|', '?', '*', '\\'];
    private static readonly string[] Devices = ["CON", "PRN", "AUX", "NUL"];

    /// <summary>Unpacks <paramref name="archive"/> into the empty folder <paramref name="target"/>. A refusal throws <see cref="InvalidDataException"/>
    /// and leaves what it had written, for the caller to clear.</summary>
    /// <param name="bundleName">The name the app gets on macOS (the player may have renamed theirs).</param>
    public static void Unpack(LauncherUpdatePackageInfo package, string archive, string target, string bundleName, LauncherUpdateLimits limits, CancellationToken cancel)
    {
        // Held open for reading only until the end: no other program can write into the file between the check and the unpacking.
        using var file = new FileStream(archive, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (!LauncherUpdateSource.Matches(file, package, cancel)) throw new InvalidDataException("the package changed on the disk");
        if (package.System == LauncherUpdateSystem.WindowsX64) Unzip(file, target, limits, cancel);
        else if (package.System == LauncherUpdateSystem.LinuxX64) Untar(file, target, limits, cancel);
        else CopyFromImage(archive, target, bundleName, limits, cancel);
    }

    /// <summary>Writes the entries under the zip's one top folder into <paramref name="target"/>.</summary>
    internal static void Unzip(Stream file, string target, LauncherUpdateLimits limits, CancellationToken cancel)
    {
        using var zip = new ZipArchive(file, ZipArchiveMode.Read, leaveOpen: true);
        if (zip.Entries.Count > limits.Files) throw new InvalidDataException($"{zip.Entries.Count} entries");
        var writer = new Writer(target, limits, cancel);
        foreach (var entry in zip.Entries)
        {
            if (HdArchive.IsLink(entry)) throw new InvalidDataException("entry " + entry.FullName);
            if (writer.Place(entry.FullName, entry.FullName.EndsWith('/')) is not { } path) continue;
            using var source = entry.Open();
            writer.Write(path, source, runs: false);
        }
        CheckParts(Path.GetFullPath(target), LauncherUpdateSystem.WindowsX64, "MZ"u8);
    }

    /// <summary>The same for the .tar.gz of Linux (ARC-DEV-7040). Files and folders only, no link; a program keeps its executable bit, and no other bit is taken from the archive.</summary>
    internal static void Untar(Stream file, string target, LauncherUpdateLimits limits, CancellationToken cancel)
    {
        using var plain = new GZipStream(file, CompressionMode.Decompress, leaveOpen: true);
        using var tar = new TarReader(plain, leaveOpen: true);
        var writer = new Writer(target, limits, cancel);
        var count = 0;
        try
        {
            while (tar.GetNextEntry() is { } entry)
            {
                if (++count > limits.Files) throw new InvalidDataException($"more than {limits.Files} entries");
                var folder = entry.EntryType == TarEntryType.Directory;
                if (!folder && entry.EntryType is not (TarEntryType.RegularFile or TarEntryType.V7RegularFile)) throw new InvalidDataException($"entry {entry.Name} is a {entry.EntryType}");
                if (writer.Place(entry.Name, folder) is { } path) writer.Write(path, entry.DataStream ?? Stream.Null, (entry.Mode & UnixFileMode.UserExecute) != 0);
            }
        }
        // A cut-off archive is a broken one, not a disk that takes no files.
        catch (EndOfStreamException error) { throw new InvalidDataException("the archive is cut off", error); }
        var root = Path.GetFullPath(target);
        CheckParts(root, LauncherUpdateSystem.LinuxX64, "\u007fELF"u8);
        if (!OperatingSystem.IsWindows() && (File.GetUnixFileMode(Path.Combine(root, ProgramOf(LauncherUpdateSystem.LinuxX64))) & UnixFileMode.UserExecute) == 0)
            throw new InvalidDataException("the program is not executable");
    }

    /// <summary>Puts the entries below the archive's one top folder into the target: each name checked, no file twice, and never more bytes than allowed.</summary>
    private sealed class Writer(string target, LauncherUpdateLimits limits, CancellationToken cancel)
    {
        private readonly string _root = Path.GetFullPath(target);
        private readonly HashSet<string> _seen = new(StringComparer.OrdinalIgnoreCase);
        private readonly byte[] _buffer = new byte[128 * 1024];
        private long _left = limits.Bytes;

        /// <summary>Where the file of this name goes; null for a folder, which is made.</summary>
        public string? Place(string name, bool folder)
        {
            cancel.ThrowIfCancellationRequested();
            var parts = (folder && name.EndsWith('/') ? name[..^1] : name).Split('/');
            if (parts[0] != Product || !parts.All(SafeName) || parts.Length == 1 && !folder) throw new InvalidDataException("entry " + name);
            if (parts.Length == 1) return null;
            var path = Path.GetFullPath(Path.Combine([_root, .. parts[1..]]));
            if (!path.StartsWith(_root + Path.DirectorySeparatorChar, StringComparison.Ordinal)) throw new InvalidDataException("entry " + name);
            if (folder) { Directory.CreateDirectory(path); return null; }
            if (!_seen.Add(path)) throw new InvalidDataException("repeated entry " + name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            return path;
        }

        public void Write(string path, Stream source, bool runs)
        {
            var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None };
            if (!OperatingSystem.IsWindows()) options.UnixCreateMode = runs ? Plain | Runs : Plain;
            using var output = new FileStream(path, options);
            for (int read; (read = source.Read(_buffer)) > 0;)
            {
                cancel.ThrowIfCancellationRequested();
                // Counted as unpacked, never as the entry says.
                if ((_left -= read) < 0) throw new InvalidDataException($"more than {limits.Bytes} bytes unpacked");
                output.Write(_buffer, 0, read);
            }
        }
    }

    private static bool SafeName(string name)
        => name.Length is > 0 and <= 255 && name is not ("." or "..") && name[^1] is not (' ' or '.') && !name.Any(char.IsControl) && name.IndexOfAny(BadNameCharacters) < 0
           && !Devices.Contains(name.Split('.')[0], StringComparer.OrdinalIgnoreCase);

    /// <summary>The program, its pack and one .NET folder with the game's code lie at the top.</summary>
    private static void CheckParts(string folder, LauncherUpdateSystem system, ReadOnlySpan<byte> mark)
    {
        if (!StartsWith(Path.Combine(folder, ProgramOf(system)), mark)) throw new InvalidDataException("no " + ProgramOf(system));
        if (!StartsWith(Path.Combine(folder, Product + ".pck"), "GDPC"u8)) throw new InvalidDataException("no " + Product + ".pck");
        if (Directory.GetDirectories(folder).Count(path => IsDataFolder(system, Path.GetFileName(path))) != 1) throw new InvalidDataException("no .NET folder");
    }

    /// <summary>The name of the started file in a package.</summary>
    public static string ProgramOf(LauncherUpdateSystem system) => system switch { LauncherUpdateSystem.MacArm64 => MacProduct, LauncherUpdateSystem.WindowsX64 => Product + ".exe", _ => Product + ".x86_64" };

    /// <summary>The .NET folder beside the program: <c>data_*_windows_x86_64</c> or <c>data_*_linuxbsd_x86_64</c>.</summary>
    public static bool IsDataFolder(LauncherUpdateSystem system, string name)
        => name.StartsWith("data_", StringComparison.OrdinalIgnoreCase) && name.EndsWith(system == LauncherUpdateSystem.LinuxX64 ? "_linuxbsd_x86_64" : "_windows_x86_64", StringComparison.OrdinalIgnoreCase);

    private static bool StartsWith(string path, ReadOnlySpan<byte> mark)
    {
        if (!File.Exists(path)) return false;
        using var file = File.OpenRead(path);
        Span<byte> start = stackalloc byte[4];
        var read = file.ReadAtLeast(start, mark.Length, throwOnEndOfStream: false);
        return read >= mark.Length && start[..mark.Length].SequenceEqual(mark);
    }

    /// <summary>Copies the app out of the disk image: mounted read-only and unseen at a folder of its own, and always unmounted again. The copy must
    /// carry a whole signature (ad-hoc: it says that no file is missing or changed, not who made it) and this game's identifier.</summary>
    private static void CopyFromImage(string image, string target, string bundleName, LauncherUpdateLimits limits, CancellationToken cancel)
    {
        var mount = Mount(target);
        Unmount(target);
        Directory.CreateDirectory(mount);
        var copy = Path.Combine(target, bundleName);
        try
        {
            Tool("/usr/bin/hdiutil", cancel, "attach", image, "-nobrowse", "-readonly", "-noautoopen", "-noverify", "-mountpoint", mount);
            var app = new DirectoryInfo(Path.Combine(mount, MacProduct));
            if (!app.Exists || app.LinkTarget is not null) throw new InvalidDataException("no " + MacProduct + " in the disk image");
            Measure(app, limits, cancel);
            Tool("/usr/bin/ditto", cancel, app.FullName, copy);
        }
        finally
        {
            Unmount(target);
        }
        Tool("/usr/bin/codesign", cancel, "--verify", "--deep", "--strict", copy);
        var id = Tool("/usr/bin/plutil", cancel, "-extract", "CFBundleIdentifier", "raw", Path.Combine(copy, "Contents", "Info.plist")).Trim();
        if (id != BundleId) throw new InvalidDataException("the app is " + id);
    }

    private static string Mount(string target) => target + ".mount";

    /// <summary>Unmounts the image a package was unpacked from into <paramref name="target"/>, also one that a killed launcher left; nothing without one.
    /// It takes no cancel: a mounted image would hold the file and the folder. Forced, because a virus scanner may still look into it.</summary>
    public static void Unmount(string target)
    {
        var mount = Mount(target);
        if (!Directory.Exists(mount)) return;
        try { Tool("/usr/bin/hdiutil", CancellationToken.None, "detach", mount, "-force"); }
        catch (InvalidDataException) { } // it was not mounted
        try { Directory.Delete(mount); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    private static void Measure(DirectoryInfo folder, LauncherUpdateLimits limits, CancellationToken cancel)
    {
        long bytes = 0;
        var files = 0;
        var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = false };
        foreach (var file in folder.EnumerateFiles("*", options))
        {
            cancel.ThrowIfCancellationRequested();
            bytes += file.Length;
            if (++files > limits.Files || bytes > limits.Bytes) throw new InvalidDataException("the app is too large");
        }
    }

    /// <summary>Runs one of the system's tools to its end and gives its output; a failure throws <see cref="InvalidDataException"/> with the tool's last line.</summary>
    private static string Tool(string program, CancellationToken cancel, params string[] arguments)
    {
        var start = new ProcessStartInfo(program) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new InvalidDataException(program + " did not start");
        process.StandardInput.Close(); // an image that asks a question (a licence) gets no answer and fails
        var output = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        var errors = process.StandardError.ReadToEndAsync(CancellationToken.None);
        try { process.WaitForExitAsync(cancel).GetAwaiter().GetResult(); }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) { }
            process.WaitForExit();
            throw;
        }
        var text = output.GetAwaiter().GetResult();
        if (process.ExitCode == 0) return text;
        var last = errors.GetAwaiter().GetResult().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault();
        throw new InvalidDataException($"{Path.GetFileName(program)} {arguments[0]} ended with {process.ExitCode}: {last}");
    }
}
