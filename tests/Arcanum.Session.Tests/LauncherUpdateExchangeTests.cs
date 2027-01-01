using System.Diagnostics;
using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Arcanum.Session.Launcher;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Session.Tests;

/// <summary>Unpacking a package and exchanging the builds in temporary folders, with the real helper script of the system the test runs on (ARC-DEV-6399).</summary>
[TestClass]
public sealed class LauncherUpdateExchangeTests
{
    private const string Data = "data_Game_windows_x86_64", Tag = "nightly-2026-12-28";
    private static readonly string Exe = LauncherUpdatePackage.Product + ".exe", Pck = LauncherUpdatePackage.Product + ".pck";

    private string _root = null!, _game = null!, _user = null!;

    public TestContext TestContext { get; set; } = null!;

    [TestInitialize]
    public void Create()
    {
        // A name with what a shell could trip over; the folder is the player's to name.
        _root = Path.Combine(Path.GetTempPath(), "arc-update-" + Guid.NewGuid().ToString("N"));
        _game = Path.Combine(_root, "Игры & $HOME's %TEMP% [1]", "Arcanum Steamwoven");
        _user = Path.Combine(_root, "user folder");
        Directory.CreateDirectory(_game);
        Directory.CreateDirectory(_user);
    }

    [TestCleanup]
    public void Remove() => Remove(_root);

    private void Remove(string folder)
    {
        _helper?.WaitForExit(TimeSpan.FromSeconds(30)); // after a step that failed it answers first and starts the old build then
        for (var tries = 0; ; tries++)
            try { EndStarted(); Directory.Delete(folder, recursive: true); return; }
            catch (Exception error) when (tries < 40 && error is IOException or UnauthorizedAccessException) { Thread.Sleep(250); } // a virus scanner may hold a file for a moment
    }

    /// <summary>Ends the build the helper started: on Windows a console program, which waits for its window longer than any clock here on a busy machine,
    /// and a running program cannot be deleted. Only a program of this test's own folder: the player's game has the same name. (ARC-DEV-6266)</summary>
    private void EndStarted()
    {
        if (!OperatingSystem.IsWindows()) return;
        foreach (var started in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(Exe)))
            using (started)
                try
                {
                    if (started.MainModule?.FileName.Contains(Path.GetFileName(_root), StringComparison.OrdinalIgnoreCase) != true) continue;
                    started.Kill();
                    started.WaitForExit(TimeSpan.FromSeconds(10));
                }
                catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception) { } // it has just ended
    }

    private static void Write(string path, string text) { Directory.CreateDirectory(Path.GetDirectoryName(path)!); File.WriteAllText(path, text); }
    private string Staging => Path.Combine(_game, LauncherUpdateExchange.StagingName);
    private string Previous => Path.Combine(_game, LauncherUpdateExchange.PreviousName);
    private static LauncherUpdatePlace Windows(string folder) => new(LauncherUpdatePlaceStatus.Ready, LauncherUpdateSystem.WindowsX64, folder, Exe);

    /// <summary>The zip a Windows package is, with the given entries under its top folder.</summary>
    private static byte[] Zip(params (string Name, string Text)[] entries) => ZipOf(entries.Select(entry => (LauncherUpdatePackage.Product + "/" + entry.Name, entry.Text, 0)).ToArray());

    private static byte[] ZipOf(params (string Name, string Text, int Mode)[] entries)
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var (name, text, mode) in entries)
            {
                var entry = zip.CreateEntry(name);
                entry.ExternalAttributes = mode << 16;
                using var writer = new StreamWriter(entry.Open());
                writer.Write(text);
            }
        return stream.ToArray();
    }

    private static byte[] GoodZip => Zip((Exe, "MZ new"), (Pck, "GDPC new"), (Data + "/game.dll", "new"), ("LICENSES/MIT.txt", "new"));

    private void Unzip(byte[] zip, LauncherUpdateLimits? limits = null)
    {
        var target = Path.Combine(_root, "out");
        if (Directory.Exists(target)) Directory.Delete(target, recursive: true);
        Directory.CreateDirectory(target);
        LauncherUpdatePackage.Unzip(new MemoryStream(zip), target, limits ?? new(), TestContext.CancellationToken);
    }

    [TestMethod]
    public void Unzip_WritesTheTopFoldersContent()
    {
        Unzip(GoodZip);
        Assert.AreEqual("new", File.ReadAllText(Path.Combine(_root, "out", Data, "game.dll")));
        Assert.HasCount(4, Directory.GetFileSystemEntries(Path.Combine(_root, "out")));
    }

    [TestMethod]
    public void Unzip_RefusesWhatIsNotAPackageOfThisGame()
    {
        const string top = LauncherUpdatePackage.Product + "/";
        foreach (var name in new[]
                 {
                     top + "../evil", top + "a/../../evil", "/evil", "evil", "Other/evil", top + "/evil", top + "a//b", top + @"..\evil", top + "C:evil", top + "a:stream",
                     top + "CON", top + "nul.txt", top + "end.", top + "end ", top + "a\nb", top + "./a",
                 })
            Assert.ThrowsExactly<InvalidDataException>(() => Unzip(ZipOf((top + Exe, "MZ", 0), (top + Pck, "GDPC", 0), (top + Data + "/a", "", 0), (name, "x", 0))), name);
        Assert.IsFalse(File.Exists(Path.Combine(_root, "evil")));
        Assert.ThrowsExactly<InvalidDataException>(() => Unzip(ZipOf((top + Exe, "MZ", 0), (top + Pck, "GDPC", 0), (top + Data + "/a", "", 0), (top + "link", "/etc", 0xA1FF))), "a link");
        Assert.ThrowsExactly<InvalidDataException>(() => Unzip(Zip((Exe, "MZ"), (Pck, "GDPC"), (Data + "/a", ""), (Data + "/A", ""))), "one name twice");
        Assert.ThrowsExactly<InvalidDataException>(() => Unzip(GoodZip, new() { Bytes = 10 }), "too many bytes");
        Assert.ThrowsExactly<InvalidDataException>(() => Unzip(GoodZip, new() { Files = 3 }), "too many files");
        Assert.ThrowsExactly<InvalidDataException>(() => Unzip(Zip((Exe, "MZ"), (Data + "/a", ""))), "no pack");
        Assert.ThrowsExactly<InvalidDataException>(() => Unzip(Zip((Exe, "script"), (Pck, "GDPC"), (Data + "/a", ""))), "no program");
        Assert.ThrowsExactly<InvalidDataException>(() => Unzip(Zip((Exe, "MZ"), (Pck, "GDPC"))), "no .NET folder");
        Assert.ThrowsExactly<InvalidDataException>(() => Unzip([1, 2, 3]), "no zip");
    }

    private const string LinuxData = "data_Game_linuxbsd_x86_64", ElfMark = "\u007fELF";
    private static readonly string LinuxProgram = LauncherUpdatePackage.Product + ".x86_64";

    /// <summary>The .tar.gz a Linux package is, as the packaging writes it.</summary>
    private static byte[] Tar(params (string Name, string? Text, bool Runs)[] entries)
        => TarOf(entries.Select(entry =>
        {
            var made = new PaxTarEntry(entry.Text is null ? TarEntryType.Directory : TarEntryType.RegularFile, LauncherUpdatePackage.Product + "/" + entry.Name) { Mode = (UnixFileMode)Convert.ToInt32(entry.Runs || entry.Text is null ? "755" : "644", 8) };
            if (entry.Text is not null) made.DataStream = new MemoryStream(Encoding.UTF8.GetBytes(entry.Text)); // a folder takes none
            return (TarEntry)made;
        }).ToArray());

    private static byte[] TarOf(params TarEntry[] entries)
    {
        using var stream = new MemoryStream();
        using (var packed = new GZipStream(stream, CompressionLevel.Fastest, leaveOpen: true))
        using (var tar = new TarWriter(packed, TarEntryFormat.Pax))
            foreach (var entry in entries) tar.WriteEntry(entry);
        return stream.ToArray();
    }

    private static (string, string?, bool)[] LinuxPackage(string program = ElfMark) =>
        [("", null, false), (LinuxProgram, program, true), (LauncherUpdatePackage.Product + ".pck", "GDPC new", false), (LinuxData + "/", null, false), (LinuxData + "/game.dll", "new", false), ("ffmpeg/ffmpeg", "new", true), ("README.txt", "new", false)];

    private void Untar(byte[] archive, LauncherUpdateLimits? limits = null)
    {
        var target = Path.Combine(_root, "out");
        if (Directory.Exists(target)) Directory.Delete(target, recursive: true);
        Directory.CreateDirectory(target);
        LauncherUpdatePackage.Untar(new MemoryStream(archive), target, limits ?? new(), TestContext.CancellationToken);
    }

    [TestMethod]
    public void Untar_WritesTheTopFoldersContentWithItsPrograms()
    {
        Untar(Tar(LinuxPackage()));
        Assert.AreEqual("new", File.ReadAllText(Path.Combine(_root, "out", LinuxData, "game.dll")));
        Assert.HasCount(5, Directory.GetFileSystemEntries(Path.Combine(_root, "out")));
        if (OperatingSystem.IsWindows()) return;
        foreach (var (name, runs) in new[] { (LinuxProgram, true), ("ffmpeg/ffmpeg", true), ("README.txt", false), (LinuxData + "/game.dll", false) })
            Assert.AreEqual(runs, (File.GetUnixFileMode(Path.Combine(_root, "out", name)) & UnixFileMode.UserExecute) != 0, name);
    }

    [TestMethod]
    public void Untar_RefusesWhatIsNotAPackageOfThisGame()
    {
        const string top = LauncherUpdatePackage.Product + "/";
        foreach (var name in new[] { "../evil", "a/../../evil", "/evil", "a//b", "./a", "a\\b", "nul.txt" })
            Assert.ThrowsExactly<InvalidDataException>(() => Untar(Tar([.. LinuxPackage(), (name, "x", false)])), name);
        foreach (var name in new[] { "evil", "/evil", "Other/evil", LauncherUpdatePackage.Product })
            Assert.ThrowsExactly<InvalidDataException>(() => Untar(TarOf(new PaxTarEntry(TarEntryType.RegularFile, name))), name);
        Assert.IsFalse(File.Exists(Path.Combine(_root, "evil")));
        foreach (var kind in new[] { TarEntryType.SymbolicLink, TarEntryType.HardLink })
            StringAssert.Contains(Assert.ThrowsExactly<InvalidDataException>(() => Untar(TarOf(new PaxTarEntry(kind, top + "link") { LinkName = "/etc" }))).Message, kind.ToString());
        StringAssert.Contains(Assert.ThrowsExactly<InvalidDataException>(() => Untar(TarOf(new PaxTarEntry(TarEntryType.Fifo, top + "pipe")))).Message, "Fifo");
        Assert.ThrowsExactly<InvalidDataException>(() => Untar(Tar([.. LinuxPackage(), ("readme.TXT", "x", false)])), "one name twice");
        Assert.ThrowsExactly<InvalidDataException>(() => Untar(Tar(LinuxPackage()), new() { Bytes = 10 }), "too many bytes");
        Assert.ThrowsExactly<InvalidDataException>(() => Untar(Tar(LinuxPackage()), new() { Files = 3 }), "too many files");
        Assert.ThrowsExactly<InvalidDataException>(() => Untar(Tar(LinuxPackage("script"))), "no program");
        Assert.ThrowsExactly<InvalidDataException>(() => Untar(Tar([.. LinuxPackage().Where(entry => !entry.Item1.EndsWith(".pck", StringComparison.Ordinal))])), "no pack");
        Assert.ThrowsExactly<InvalidDataException>(() => Untar(Tar([.. LinuxPackage().Where(entry => !entry.Item1.StartsWith(LinuxData, StringComparison.Ordinal))])), "no .NET folder");
        if (!OperatingSystem.IsWindows())
            Assert.ThrowsExactly<InvalidDataException>(() => Untar(Tar([.. LinuxPackage().Select(entry => entry with { Item3 = false })])), "a program that may not be run");
        Assert.ThrowsExactly<InvalidDataException>(() => Untar([1, 2, 3]), "no archive");
        using var noise = new MemoryStream();
        using (var packed = new GZipStream(noise, CompressionLevel.Fastest, leaveOpen: true)) packed.Write(Enumerable.Range(0, 2048).Select(at => (byte)(at * 7 + 1)).ToArray());
        Assert.ThrowsExactly<InvalidDataException>(() => Untar(noise.ToArray()), "packed, but no archive");
        using var cut = new MemoryStream();
        using (var packed = new GZipStream(cut, CompressionLevel.Fastest, leaveOpen: true))
        {
            using var plain = new GZipStream(new MemoryStream(Tar(LinuxPackage())), CompressionMode.Decompress);
            var whole = new byte[1400];
            plain.ReadExactly(whole);
            packed.Write(whole);
        }
        Assert.ThrowsExactly<InvalidDataException>(() => Untar(cut.ToArray()), "cut off");
    }

    [TestMethod]
    public async Task Lists_TellLettersApartOnLinuxAlone()
    {
        foreach (var system in new[] { LauncherUpdateSystem.LinuxX64, LauncherUpdateSystem.WindowsX64 })
        {
            Write(Path.Combine(_game, "readme.txt"), "mine");
            foreach (var name in new[] { LauncherUpdatePackage.ProgramOf(system), "README.txt" }) Write(Path.Combine(Staging, "new", name), "new");
            await LauncherUpdateExchange.WriteListsAsync(new(LauncherUpdatePlaceStatus.Ready, system, _game, LauncherUpdatePackage.ProgramOf(system)), TestContext.CancellationToken);
            Assert.AreEqual(system == LauncherUpdateSystem.LinuxX64 ? "" : "readme.txt\n", await File.ReadAllTextAsync(Path.Combine(Staging, "entries.txt"), TestContext.CancellationToken), system.ToString());
            Write(Path.Combine(Staging, "new", "Saves", "x"), "theirs");
            await Assert.ThrowsExactlyAsync<InvalidDataException>(() => LauncherUpdateExchange.WriteListsAsync(new(LauncherUpdatePlaceStatus.Ready, system, _game, LauncherUpdatePackage.ProgramOf(system)), TestContext.CancellationToken), "the player's saves, whatever the letters");
            Directory.Delete(Staging, recursive: true);
        }
    }

    /// <summary>The package linux_export.py builds on GitHub's Linux (daily.yml, linux-start) is one this update takes. (ARC-DEV-7040)</summary>
    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task Linux_TheBuiltPackageIsTaken()
    {
        if (Environment.GetEnvironmentVariable("ARC_LINUX_PACKAGE") is not { Length: > 0 } package) { Assert.Inconclusive("set ARC_LINUX_PACKAGE to a package of ./arcanum package linux"); return; }
        var place = new LauncherUpdatePlace(LauncherUpdatePlaceStatus.Ready, LauncherUpdateSystem.LinuxX64, _game, LinuxProgram);
        Assert.AreEqual(LauncherUpdateStatus.Done, await Prepare(await File.ReadAllBytesAsync(package, TestContext.CancellationToken), place: place));
        foreach (var program in new[] { LinuxProgram, "ffmpeg/ffmpeg", "ffmpeg/ffprobe" })
            Assert.AreNotEqual((UnixFileMode)0, File.GetUnixFileMode(Path.Combine(Staging, "new", program)) & UnixFileMode.UserExecute, program);
    }

    /// <summary>The whole update of a Linux package with the real shell: download, unpacking, exchange and start, and a build that does not start leaves the old one. (ARC-DEV-7040)</summary>
    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task Linux_TheUpdateExchangesTheFolderAndKeepsTheExecutableBits()
    {
        foreach (var starts in new[] { true, false })
        {
            var old = Path.Combine(_game, LinuxProgram);
            Write(old, $"#!/bin/sh\necho \"old $*\" >> '{Path.Combine(_root, "started")}'\n");
            Executable(old);
            Write(Path.Combine(_game, LauncherUpdatePackage.Product + ".pck"), "GDPC old");
            Write(Path.Combine(_game, "data_Older_linuxbsd_x86_64", "game.dll"), "old");
            Write(Path.Combine(_game, "my notes.txt"), "mine");
            var before = Snapshot();
            var place = new LauncherUpdatePlace(LauncherUpdatePlaceStatus.Ready, LauncherUpdateSystem.LinuxX64, _game, LinuxProgram);
            Assert.AreEqual(LauncherUpdateStatus.Done, await Prepare(Tar(LinuxPackage()), place: place));
            CollectionAssert.AreEquivalent(before, Snapshot(), "the build stays as it is until the exchange");
            var fresh = Path.Combine(Staging, "new", LinuxProgram);
            Assert.AreNotEqual((UnixFileMode)0, File.GetUnixFileMode(fresh) & UnixFileMode.UserExecute);
            // The stand-in for the new program: written into the unpacked file, so that its bits are those of the unpacking.
            File.WriteAllText(fresh, $"#!/bin/sh\necho \"new $*\" >> '{Path.Combine(_root, "started")}'\n");
            if (!starts) File.SetUnixFileMode(fresh, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            using var launcher = Launcher();
            Assert.IsTrue(await LauncherUpdateExchange.StartHelperAsync(place, _user, launcher.Id, TimeSpan.FromSeconds(60), 60, Started));
            launcher.Kill();
            var result = await Result();
            Assert.AreEqual(starts, result.Updated, result.Detail);
            var mark = Path.Combine(_root, "started");
            Assert.IsTrue(await Until(() => File.Exists(mark) && File.ReadAllText(mark).EndsWith('\n')));
            Assert.AreEqual((starts ? "new" : "old") + " -- --launcher", File.ReadAllText(mark).Trim());
            Assert.AreEqual("mine", File.ReadAllText(Path.Combine(_game, "my notes.txt")));
            if (starts)
            {
                Assert.AreNotEqual((UnixFileMode)0, File.GetUnixFileMode(Path.Combine(_game, "ffmpeg", "ffmpeg")) & UnixFileMode.UserExecute);
                Assert.IsFalse(Directory.Exists(Path.Combine(_game, "data_Older_linuxbsd_x86_64")), "the old .NET folder went with the old build");
                Assert.AreEqual("GDPC old", File.ReadAllText(Path.Combine(Previous, LauncherUpdatePackage.Product + ".pck")));
            }
            else
            {
                var after = Snapshot();
                CollectionAssert.AreEquivalent(before, after);
                Assert.AreNotEqual((UnixFileMode)0, File.GetUnixFileMode(old) & UnixFileMode.UserExecute);
            }
            Remove(_root);
            Directory.CreateDirectory(_game);
            Directory.CreateDirectory(_user);
        }
    }

    [TestMethod]
    public void Locate_KnowsThePackageAndTheHiddenCopy()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.AreEqual(Windows(@"C:\Games\A S"), LauncherUpdateExchange.Locate(true, @"C:\Games\A S\" + Exe, LauncherUpdateSystem.WindowsX64));
            Assert.AreEqual(LauncherUpdatePlaceStatus.Renamed, LauncherUpdateExchange.Locate(true, @"C:\Games\A S\Arcanum.exe", LauncherUpdateSystem.WindowsX64).Status);
            return;
        }
        var app = "/Applications/Arcanum Steamwoven.app/Contents/MacOS/Arcanum Steamwoven";
        Assert.AreEqual(new LauncherUpdatePlace(LauncherUpdatePlaceStatus.Ready, LauncherUpdateSystem.MacArm64, "/Applications", LauncherUpdatePackage.MacProduct),
            LauncherUpdateExchange.Locate(true, app, LauncherUpdateSystem.MacArm64));
        Assert.AreEqual(LauncherUpdatePlaceStatus.Translocated,
            LauncherUpdateExchange.Locate(true, "/private/var/folders/x/AppTranslocation/1/d/Arcanum Steamwoven.app/Contents/MacOS/Arcanum Steamwoven", LauncherUpdateSystem.MacArm64).Status);
        Assert.AreEqual(LauncherUpdatePlaceStatus.NoPackage, LauncherUpdateExchange.Locate(true, "/usr/local/bin/godot", LauncherUpdateSystem.MacArm64).Status);
        Assert.AreEqual(LauncherUpdatePlaceStatus.NoPackage, LauncherUpdateExchange.Locate(false, app, LauncherUpdateSystem.MacArm64).Status);
        Assert.AreEqual(LauncherUpdatePlaceStatus.NoPackage, LauncherUpdateExchange.Locate(true, app, null).Status);
        Assert.AreEqual(new LauncherUpdatePlace(LauncherUpdatePlaceStatus.Ready, LauncherUpdateSystem.LinuxX64, "/run/media/deck/CARD/Arcanum Steamwoven", LinuxProgram),
            LauncherUpdateExchange.Locate(true, "/run/media/deck/CARD/Arcanum Steamwoven/" + LinuxProgram, LauncherUpdateSystem.LinuxX64));
        Assert.AreEqual(LauncherUpdatePlaceStatus.Renamed, LauncherUpdateExchange.Locate(true, "/home/deck/Games/arcanum", LauncherUpdateSystem.LinuxX64).Status);
    }

    private async Task<LauncherUpdateStatus> Prepare(byte[] served, byte[]? said = null, string? folder = null, long? free = null, LauncherUpdatePlace? place = null)
    {
        said ??= served;
        using var server = new LauncherUpdateServer();
        var build = LauncherUpdateManifest.Parse(Encoding.UTF8.GetBytes(LauncherUpdateSourceTests.Build(bytes: said.Length, sum: Convert.ToHexStringLower(SHA256.HashData(said)), file: place is null ? "a.zip" : "Arcanum.Steamwoven.Linux.x86_64.tar.gz", system: place is null ? "windows-x64" : "linux-x64")))!;
        server.Ok($"/download/{Tag}/{build.Packages[0].File}", served);
        using var source = new LauncherUpdateSource(server.Addresses);
        var (status, detail) = await LauncherUpdateExchange.PrepareAsync(source, build, place ?? Windows(folder ?? _game), new(), _ => free, null, null, TestContext.CancellationToken);
        TestContext.WriteLine($"{status} {detail}");
        return status;
    }

    private void WriteOldBuild()
    {
        Write(Path.Combine(_game, Exe), "MZ old");
        Write(Path.Combine(_game, Pck), "GDPC old");
        Write(Path.Combine(_game, "data_Older_windows_x86_64", "game.dll"), "old");
        Write(Path.Combine(_game, "ffmpeg", "ffmpeg.exe"), "old");
        Write(Path.Combine(_game, "reports", "2026-12-01_10-00-00", "report.md"), "mine");
        Write(Path.Combine(_game, "hd-pack", "pack.json"), "mine");
        Write(Path.Combine(_game, "my notes.txt"), "mine");
    }

    private Dictionary<string, string> Snapshot() => Directory.GetFiles(_game, "*", SearchOption.AllDirectories).Where(path => !path.StartsWith(Staging, StringComparison.Ordinal))
        .ToDictionary(path => Path.GetRelativePath(_game, path).Replace('\\', '/'), File.ReadAllText);

    [TestMethod]
    public async Task Prepare_UnpacksBesideTheBuildAndNamesOnlyItsOwnEntries()
    {
        WriteOldBuild();
        var before = Snapshot();
        Assert.AreEqual(LauncherUpdateStatus.Done, await Prepare(GoodZip));
        CollectionAssert.AreEquivalent(before, Snapshot(), "the build stays as it is until the exchange");
        CollectionAssert.AreEquivalent(new[] { Exe, Pck, "data_Older_windows_x86_64", "ffmpeg" }, File.ReadAllLines(Path.Combine(Staging, "entries.txt")));
        Assert.AreEqual("MZ new", File.ReadAllText(Path.Combine(Staging, "new", Exe)));
    }

    [TestMethod]
    public async Task Prepare_ABadPackageChangesNothing()
    {
        WriteOldBuild();
        var before = Snapshot();
        var good = GoodZip;
        var broken = (byte[])good.Clone();
        broken[40] ^= 1;
        Assert.AreEqual(LauncherUpdateStatus.Broken, await Prepare(broken, good), "another content than its check sum");
        Assert.AreEqual(LauncherUpdateStatus.Broken, await Prepare(good[..^10], good), "short");
        Assert.AreEqual(LauncherUpdateStatus.Broken, await Prepare([1, 2, 3, 4]), "no zip");
        Assert.AreEqual(LauncherUpdateStatus.Broken, await Prepare(Zip((Exe, "MZ"), (Pck, "GDPC"), (Data + "/a", ""), ("Reports/x", "theirs"))), "the player's reports");
        Assert.AreEqual(LauncherUpdateStatus.NoSpace, await Prepare(good, free: good.Length), "a full disk");
        Assert.AreEqual(LauncherUpdateStatus.CannotWrite, await Prepare(good, folder: Path.Combine(_game, Exe)), "a folder that takes no files");
        CollectionAssert.AreEquivalent(before, Snapshot());
        Assert.IsFalse(File.Exists(Path.Combine(Staging, "entries.txt")), "nothing is left for a helper to do");
    }

    /// <summary>The program of this system the test builds have: it ends at once, and on Unix it leaves a mark with its arguments.</summary>
    private static readonly string Program = OperatingSystem.IsWindows() ? Exe : LauncherUpdatePackage.Product;

    private static void Executable(string path)
    {
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    private void WriteProgram(string folder, string mark, bool starts = true)
    {
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, Program);
        if (!starts) File.WriteAllText(path, mark);
        else if (OperatingSystem.IsWindows()) File.Copy(Path.Combine(Environment.SystemDirectory, "where.exe"), path);
        else
        {
            File.WriteAllText(path, $"#!/bin/sh\necho \"{mark} $*\" >> '{Path.Combine(_root, "started")}'\n");
            Executable(path);
        }
        Write(Path.Combine(folder, "game.pck"), mark);
        Write(Path.Combine(folder, "data", "game.dll"), mark);
    }

    /// <summary>A new build in the work folder with the lists the launcher writes.</summary>
    private async Task WriteStaged(bool starts = true)
    {
        WriteProgram(Path.Combine(Staging, "new"), "new", starts);
        await LauncherUpdateExchange.WriteListsAsync(new(LauncherUpdatePlaceStatus.Ready, LauncherUpdateSystem.WindowsX64, _game, Program), TestContext.CancellationToken);
    }

    /// <summary>A program that runs until it is killed or a minute is over: the launcher that has not ended yet.</summary>
    private static Process Launcher()
        => Process.Start(OperatingSystem.IsWindows() ? new ProcessStartInfo("ping", "-n 60 127.0.0.1") { CreateNoWindow = true, RedirectStandardOutput = true } : new ProcessStartInfo("/bin/sleep", "60"))!;

    private Process? _helper;
    private void Started(int helper) => _helper = Process.GetProcessById(helper);

    private Task<bool> StartHelper(Process launcher, int wait = 60)
        => LauncherUpdateExchange.StartHelperAsync(new(LauncherUpdatePlaceStatus.Ready, LauncherUpdateSystem.WindowsX64, _game, Program), _user, launcher.Id, TimeSpan.FromSeconds(60), wait, Started);

    /// <summary>The helper's answer; it ends by itself soon after the seconds it was given for the launcher's end. (ARC-DEV-6648)</summary>
    private async Task<LauncherUpdateResult> Result()
    {
        while (true)
        {
            var ended = _helper!.HasExited; // asked first: what a helper that has ended answered is there
            if (LauncherUpdateExchange.TakeResult(_user) is { } result) return result;
            Assert.IsFalse(ended, "the helper ended without an answer");
            await Task.Delay(20, TestContext.CancellationToken);
        }
    }

    private async Task<bool> Until(Func<bool> done)
    {
        for (var clock = Stopwatch.StartNew(); clock.Elapsed < TimeSpan.FromSeconds(30); await Task.Delay(100, TestContext.CancellationToken)) if (done()) return true;
        return done();
    }

    private string Pack(string folder) => File.ReadAllText(Path.Combine(folder, "game.pck"));

    [TestMethod]
    public async Task Helper_WaitsForTheLauncherExchangesTheBuildsAndStartsTheNewOne()
    {
        WriteProgram(_game, "old");
        Write(Path.Combine(_game, "reports", "r", "report.md"), "mine");
        Write(Path.Combine(_game, ".hidden note"), "mine");
        Write(Path.Combine(Previous, "game.pck"), "oldest");
        Write(Path.Combine(Previous, "ffmpeg", "ffmpeg.exe"), "oldest");
        Write(Path.Combine(Previous, "reports", "report.md"), "mine"); // the player went back to that build once
        await WriteStaged();
        using var launcher = Launcher();
        Assert.IsTrue(await StartHelper(launcher), "the helper begins");
        await Task.Delay(1500, TestContext.CancellationToken);
        Assert.AreEqual("old", Pack(_game), "nothing moves while the launcher runs");
        launcher.Kill();
        var result = await Result();
        Assert.IsTrue(result.Updated, result.Detail);
        Assert.IsTrue(await Until(() => !Directory.Exists(Staging)), "the work folder goes");
        Assert.AreEqual("new", Pack(_game));
        Assert.AreEqual("new", File.ReadAllText(Path.Combine(_game, "data", "game.dll")));
        Assert.AreEqual("old", Pack(Previous), "the build before is the way back");
        Assert.IsFalse(Directory.Exists(Path.Combine(Previous, "ffmpeg")), "one previous build is kept, not two mixed");
        Assert.AreEqual("mine", File.ReadAllText(Path.Combine(Previous, "reports", "report.md")), "the player's reports beside that build stay");
        Assert.AreEqual("mine", File.ReadAllText(Path.Combine(_game, "reports", "r", "report.md")));
        Assert.AreEqual("mine", File.ReadAllText(Path.Combine(_game, ".hidden note")));
        if (!OperatingSystem.IsWindows())
        {
            Assert.IsTrue(await Until(() => File.Exists(Path.Combine(_root, "started"))));
            Assert.AreEqual("new -- --launcher", File.ReadAllText(Path.Combine(_root, "started")).Trim());
        }
    }

    [TestMethod]
    public async Task Helper_AStepThatFailsPutsTheOldBuildBack()
    {
        foreach (var (what, starts, conflict, missing) in new[] { ("a new build that does not start", false, false, false), ("a name in the way", true, true, false), ("an entry that is gone", true, false, true) })
        {
            WriteProgram(_game, "old");
            Write(Path.Combine(Previous, "game.pck"), "oldest");
            Write(Path.Combine(Previous, "reports", "report.md"), "mine");
            await WriteStaged(starts);
            if (missing) File.AppendAllText(Path.Combine(Staging, "entries.txt"), "zz gone\n");
            if (conflict) { Write(Path.Combine(Staging, "new", "zz mine"), "theirs"); Write(Path.Combine(_game, "zz mine"), "mine"); }
            var before = Snapshot();
            using var launcher = Launcher();
            Assert.IsTrue(await StartHelper(launcher), what);
            launcher.Kill();
            var result = await Result();
            Assert.IsFalse(result.Updated, what);
            TestContext.WriteLine(what + ": " + result.Detail);
            Assert.IsFalse(result.Detail.Contains("could not be put back"), result.Detail);
            var after = Snapshot();
            CollectionAssert.AreEquivalent(before.Keys, after.Keys, what);
            foreach (var (name, text) in before) Assert.AreEqual(text, after[name], what + ": " + name);
            Remove(_game);
            Directory.CreateDirectory(_game);
        }
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    public async Task Helper_AFileInUsePutsTheOldBuildBack()
    {
        WriteProgram(_game, "old");
        await WriteStaged();
        using var launcher = Launcher();
        LauncherUpdateResult result;
        using (File.OpenRead(Path.Combine(_game, "game.pck"))) // the data folder has moved by then
        {
            Assert.IsTrue(await StartHelper(launcher));
            launcher.Kill();
            result = await Result();
        }
        Assert.IsFalse(result.Updated);
        StringAssert.Contains(result.Detail, "game.pck");
        Assert.AreEqual("old", File.ReadAllText(Path.Combine(_game, "data", "game.dll")));
        Assert.AreEqual("old", Pack(_game));
        Assert.IsFalse(Directory.Exists(Previous));
    }

    [TestMethod]
    public async Task Helper_ALauncherThatDoesNotEndStopsIt()
    {
        WriteProgram(_game, "old");
        await WriteStaged();
        var before = Snapshot();
        using var launcher = Launcher();
        try
        {
            Assert.IsTrue(await StartHelper(launcher, wait: 1));
            Assert.AreEqual("failed:the launcher did not end", (await Result()).Detail);
            CollectionAssert.AreEquivalent(before, Snapshot());
        }
        finally { launcher.Kill(); }
    }

    [TestMethod]
    public async Task Helper_AnEarlierAttemptGivesWay()
    {
        WriteProgram(_game, "old");
        await WriteStaged();
        using var launcher = Launcher();
        Assert.IsTrue(await StartHelper(launcher));
        File.WriteAllText(Path.Combine(Staging, "attempt"), "another"); // the launcher tried again
        launcher.Kill();
        await Task.Delay(3000, TestContext.CancellationToken);
        Assert.AreEqual("old", Pack(_game));
        Assert.AreEqual("new", Pack(Path.Combine(Staging, "new")));
        Assert.IsNull(LauncherUpdateExchange.TakeResult(_user));
    }

    [TestMethod]
    public void TakeResult_LeavesAnAnswerThatIsStillWritten()
    {
        var path = Path.Combine(_user, LauncherUpdateExchange.ResultName);
        File.WriteAllText(path, ""); // a shell makes the file before it writes into it
        Assert.IsNull(LauncherUpdateExchange.TakeResult(_user));
        File.WriteAllText(path, "failed:a step\n");
        Assert.AreEqual(new LauncherUpdateResult(false, "failed:a step"), LauncherUpdateExchange.TakeResult(_user));
        Assert.IsFalse(File.Exists(path), "read once");
    }

    [TestMethod]
    public async Task Helper_WithoutAPreparedPackageDoesNothing()
    {
        WriteProgram(_game, "old");
        Directory.CreateDirectory(Staging);
        using var launcher = Launcher();
        try
        {
            Assert.IsFalse(await LauncherUpdateExchange.StartHelperAsync(new(LauncherUpdatePlaceStatus.Ready, LauncherUpdateSystem.WindowsX64, _game, Program), _user, launcher.Id, TimeSpan.FromSeconds(3), 5));
            Assert.AreEqual("old", Pack(_game));
        }
        finally { launcher.Kill(); }
    }

    private static void Run(string program, params string[] arguments)
    {
        using var process = Process.Start(new ProcessStartInfo(program, arguments) { RedirectStandardOutput = true, RedirectStandardError = true })!;
        var errors = process.StandardError.ReadToEnd();
        process.WaitForExit();
        Assert.AreEqual(0, process.ExitCode, program + ": " + errors);
    }

    /// <summary>A minimal signed app: its program is a script that leaves a mark.</summary>
    private void WriteApp(string app, string mark, string id)
    {
        var contents = Path.Combine(app, "Contents");
        Write(Path.Combine(contents, "Info.plist"), $"<?xml version=\"1.0\" encoding=\"UTF-8\"?><plist version=\"1.0\"><dict><key>CFBundleIdentifier</key><string>{id}</string><key>CFBundleExecutable</key><string>Game</string>"
                                                    + "<key>CFBundlePackageType</key><string>APPL</string><key>LSBackgroundOnly</key><true/></dict></plist>");
        Write(Path.Combine(contents, "Resources", "game.pck"), mark);
        var program = Path.Combine(contents, "MacOS", "Game");
        Write(program, $"#!/bin/sh\necho \"{mark} $*\" >> '{Path.Combine(_root, "started")}'\n");
        Executable(program);
        Run("/usr/bin/codesign", "--force", "--sign", "-", app);
    }

    private (LauncherUpdatePackageInfo Package, string Image) Image(string id, Action<string>? spoil = null)
    {
        var content = Path.Combine(_root, "image");
        if (Directory.Exists(content)) Directory.Delete(content, recursive: true);
        WriteApp(Path.Combine(content, LauncherUpdatePackage.MacProduct), "new", id);
        spoil?.Invoke(Path.Combine(content, LauncherUpdatePackage.MacProduct));
        var image = Path.Combine(_root, Guid.NewGuid().ToString("N") + ".dmg"); // the system may hold an unmounted one for a moment
        Run("/usr/bin/hdiutil", "create", "-ov", "-quiet", "-format", "UDZO", "-volname", "Update test", "-srcfolder", content, image);
        var bytes = File.ReadAllBytes(image);
        return (new(LauncherUpdateSystem.MacArm64, "x.dmg", bytes.Length, Convert.ToHexStringLower(SHA256.HashData(bytes))), image);
    }

    [TestMethod]
    [OSCondition(OperatingSystems.OSX)]
    public void Image_GivesTheWholeAppUnderThePlayersNameAndIsUnmounted()
    {
        var target = Path.Combine(_root, "new");
        void Unpack((LauncherUpdatePackageInfo Package, string Image) image)
        {
            if (Directory.Exists(target)) Directory.Delete(target, recursive: true);
            Directory.CreateDirectory(target);
            LauncherUpdatePackage.Unpack(image.Package, image.Image, target, "My game.app", new(), TestContext.CancellationToken);
        }
        var good = Image(LauncherUpdatePackage.BundleId);
        Unpack(good);
        Assert.AreEqual("new", File.ReadAllText(Path.Combine(target, "My game.app", "Contents", "Resources", "game.pck")));
        Assert.IsFalse(Directory.Exists(target + ".mount"), "unmounted");
        Assert.ThrowsExactly<InvalidDataException>(() => Unpack((good.Package with { Sha256 = new string('0', 64) }, good.Image)), "a changed file");
        Assert.ThrowsExactly<InvalidDataException>(() => Unpack(Image("org.example.other")), "another app");
        Assert.ThrowsExactly<InvalidDataException>(() => Unpack(Image(LauncherUpdatePackage.BundleId, app => File.AppendAllText(Path.Combine(app, "Contents", "Resources", "game.pck"), "x"))), "a broken seal");
        Assert.IsFalse(Directory.Exists(target + ".mount"), "unmounted after a refusal too");
        Directory.CreateDirectory(target + ".mount");
        Run("/usr/bin/hdiutil", "attach", good.Image, "-quiet", "-nobrowse", "-readonly", "-mountpoint", target + ".mount");
        Unpack(good); // what a killed launcher left is no hindrance
        Assert.IsFalse(Directory.Exists(target + ".mount"));
    }

    [TestMethod]
    [OSCondition(OperatingSystems.OSX)]
    public async Task Helper_ExchangesAMacApp()
    {
        const string name = LauncherUpdatePackage.MacProduct;
        var id = "org.arcanumsteamwoven.test" + Guid.NewGuid().ToString("N");
        WriteApp(Path.Combine(_game, name), "old", id);
        WriteApp(Path.Combine(Staging, "new", name), "new", id);
        Write(Path.Combine(_game, "reports", "report.md"), "mine");
        await LauncherUpdateExchange.WriteListsAsync(new(LauncherUpdatePlaceStatus.Ready, LauncherUpdateSystem.MacArm64, _game, name), TestContext.CancellationToken);
        using var launcher = Launcher();
        Assert.IsTrue(await LauncherUpdateExchange.StartHelperAsync(new(LauncherUpdatePlaceStatus.Ready, LauncherUpdateSystem.MacArm64, _game, name), _user, launcher.Id, TimeSpan.FromSeconds(60), 60, Started));
        launcher.Kill();
        var result = await Result();
        Assert.IsTrue(result.Updated, result.Detail);
        Assert.IsTrue(await Until(() => File.Exists(Path.Combine(_root, "started"))), "the new app runs");
        Assert.AreEqual("new -- --launcher", File.ReadAllText(Path.Combine(_root, "started")).Trim());
        Assert.AreEqual("old", File.ReadAllText(Path.Combine(Previous, name, "Contents", "Resources", "game.pck")));
        Assert.AreEqual("mine", File.ReadAllText(Path.Combine(_game, "reports", "report.md")));
    }
}
