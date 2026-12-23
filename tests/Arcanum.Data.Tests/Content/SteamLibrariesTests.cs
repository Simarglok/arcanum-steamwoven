using System.Text;
using Arcanum.Data.Content;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Data.Tests.Content;

/// <summary>ARC-DEV-3517: Steam's library list and the installed copies in its libraries, on synthetic lists and folders only.</summary>
[TestClass]
public sealed class SteamLibrariesTests
{
    private string _root = null!;

    [TestInitialize]
    public void Create() => Directory.CreateDirectory(_root = Path.Combine(Path.GetTempPath(), "arc-steam-libraries-" + Guid.NewGuid().ToString("N")));

    [TestCleanup]
    public void Remove() => Directory.Delete(_root, recursive: true);

    private static string Quote(string text) => '"' + text.Replace(@"\", @"\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + '"';

    private static string List(params string[] paths)
        => "\"libraryfolders\"\n{\n" + string.Concat(paths.Select((path, i)
            => $"\t\"{i}\"\n\t{{\n\t\t\"path\"\t\t{Quote(path)}\n\t\t\"label\"\t\t\"\"\n\t\t\"contentid\"\t\t\"123\"\n\t\t\"apps\"\n\t\t{{\n\t\t\t\"500810\"\t\t\"1\"\n\t\t}}\n\t}}\n")) + "}\n";

    private static SteamLibraryList Parse(string text, SteamLibraryLimits? limits = null) => SteamLibraries.Parse(Encoding.UTF8.GetBytes(text), limits);

    private static void WriteList(string steam, string text)
    {
        Directory.CreateDirectory(Path.Combine(steam, "steamapps"));
        File.WriteAllText(Path.Combine(steam, "steamapps", SteamLibraries.ListFile), text);
    }

    private static string Installed(string library) => Path.Combine(library, "steamapps", "common", "Arcanum");

    private GameFolderPlatform Windows(string? steam) => new(GameFolderPlatformKind.Windows, null, null, null, Path.Combine(_root, "programs"), _ => null, () => steam);

    private string Bottle(string name) => Path.Combine(_root, "home", "Library", "Application Support", "CrossOver", "Bottles", name);

    private GameFolderPlatform Mac() => new(GameFolderPlatformKind.MacOS, Path.Combine(_root, "home"), null, null, null, _ => null);

    [TestMethod]
    public void The_list_gives_the_library_paths_only()
    {
        var list = Parse(List(@"C:\Program Files (x86)\Steam", "D:\\Игры \"x\""));
        Assert.AreEqual(SteamLibraryListStatus.Read, list.Status);
        CollectionAssert.AreEqual(new[] { @"C:\Program Files (x86)\Steam", "D:\\Игры \"x\"" }, list.Paths.ToArray());

        var old = Parse("\uFEFF// old form\n\"LibraryFolders\" { \"TimeNextStatsReport\" \"5\" \"ContentStatsID\" \"-7\" \"1\" \"D:\\\\Games\" }");
        CollectionAssert.AreEqual(new[] { @"D:\Games" }, old.Paths.ToArray(), old.Status.ToString());

        var odd = Parse("\"libraryfolders\" { \"other\" { \"path\" \"a\" } \"0\" { \"apps\" { \"path\" \"b\" } \"path\" \"c\" \"path\" \"d\" } }");
        CollectionAssert.AreEqual(new[] { "c" }, odd.Paths.ToArray(), "only a numbered library's own first path");
    }

    [TestMethod]
    public void A_damaged_list_or_one_over_a_limit_is_a_typed_failure_without_paths()
    {
        void Is(SteamLibraryListStatus status, string text, SteamLibraryLimits? limits = null)
        {
            var list = Parse(text, limits);
            Assert.AreEqual((status, 0), (list.Status, list.Paths.Count), text.Length > 80 ? text[..80] : text);
        }
        var good = List("/a", "/b");
        foreach (var text in new[]
                 {
                     "", "}", "text", "\"libraryfolders\"", "\"libraryfolders\" \"x\"", "\"users\" { }", good + good, good + "}", good[..^3],
                     "\"libraryfolders\" { \"0\" }", "\"libraryfolders\" { \"0\" \"open", "\"libraryfolders\" { \"0\" \"C:\\x\" }", "\"libraryfolders\" { \"0\" \"a\\",
                 }) Is(SteamLibraryListStatus.Damaged, text);
        Assert.AreEqual(SteamLibraryListStatus.Damaged, SteamLibraries.Parse([0x22, 0xff, 0x22]).Status, "not UTF-8");

        Is(SteamLibraryListStatus.TooLarge, good, new() { MaxBytes = good.Length - 1 });
        Is(SteamLibraryListStatus.TooDeep, good, new() { MaxDepth = 2 });
        Is(SteamLibraryListStatus.TooManyEntries, good, new() { MaxEntries = 12 });
        Is(SteamLibraryListStatus.TooManyEntries, good, new() { MaxLibraries = 1 });
        Assert.AreEqual(2, Parse(good, new() { MaxBytes = good.Length, MaxDepth = 3, MaxEntries = 13, MaxLibraries = 2 }).Paths.Count, "at the limits");
        Is(SteamLibraryListStatus.TooDeep, "\"libraryfolders\" " + string.Concat(Enumerable.Repeat("{ \"0\" ", 100_000)));

        Assert.AreEqual(SteamLibraryListStatus.Missing, SteamLibraries.ReadList(Path.Combine(_root, "none", "x.vdf")).Status);
        Assert.AreEqual(SteamLibraryListStatus.Unreadable, SteamLibraries.ReadList(_root).Status, "a folder");
        var file = Path.Combine(_root, "big.vdf");
        File.WriteAllText(file, good + new string(' ', SteamLibraryLimits.Default.MaxBytes));
        Assert.AreEqual(SteamLibraryListStatus.TooLarge, SteamLibraries.ReadList(file).Status);
    }

    [TestMethod]
    public void Windows_offers_the_installed_copy_of_every_library_after_the_gog_folders()
    {
        var steam = Path.Combine(_root, "Steam");
        string[] libraries = [Path.Combine(_root, "one"), Path.Combine(_root, "missing"), Path.Combine(_root, "partial"), Path.Combine(_root, "two")];
        WriteList(steam, List([steam, .. libraries]));
        var own = GameFolderLocatorTests.Game(Installed(steam), gog: false);
        var one = GameFolderLocatorTests.Game(Installed(libraries[0]), gog: false);
        Directory.CreateDirectory(Installed(libraries[2]));
        var two = GameFolderLocatorTests.Game(Path.Combine(Installed(libraries[3]), "Arcanum"), gog: false);

        var detection = GameFolderLocator.Detect(Windows(steam));
        CollectionAssert.AreEqual(new[] { own, one, Installed(libraries[2]), two }, detection.Checked.Skip(1).Select(check => check.Path).ToArray(),
            "after the GOG Galaxy folder; the depot's own Arcanum subfolder is found");
        CollectionAssert.AreEqual(new[] { own, one, two }, detection.Checked.Where(check => check.Ready).Select(check => check.Path).ToArray());
        Assert.AreEqual((own, GameFolderOrigin.DefaultFolder), (detection.Found!.Path, detection.Found.Origin));

        var gog = GameFolderLocatorTests.Game(Path.Combine(_root, "programs", "GOG Galaxy", "Games", "Arcanum"));
        Assert.AreEqual(gog, GameFolderLocator.Detect(Windows(steam)).Found!.Path, "a GOG folder stays first");

        WriteList(steam, "\"libraryfolders\" {");
        Assert.AreEqual(2, GameFolderLocator.Candidates(Windows(steam)).Count, "a damaged list leaves the Steam folder's own copy");
        var fallback = GameFolderLocatorTests.Game(Installed(Path.Combine(_root, "programs", "Steam")), gog: false);
        Assert.AreEqual(fallback, GameFolderLocator.Candidates(Windows(null))[^1].Path, "no registry value: Program Files (x86)");
    }

    [TestMethod]
    public void A_library_path_that_is_not_a_full_local_path_is_passed_over()
    {
        var steam = Path.Combine(_root, "Steam");
        GameFolderLocatorTests.Game(Installed(Path.Combine(_root, "outside")));
        WriteList(steam, List("", "outside", Path.Combine(_root, "Steam", "..", "outside"), "/" + Path.Combine(_root, "outside"), @"\\server\share",
            Path.Combine(_root, "outside") + "\n", "/" + new string('a', GameFolderLocator.MaxPathLength)));
        Assert.AreEqual(0, SteamLibraries.GameFolders(steam).Count);
        foreach (var folder in new[] { null, "", "Steam", "//server/Steam", steam + "/../outside" })
            Assert.AreEqual(0, SteamLibraries.GameFolders(folder).Count, folder);
    }

    [TestMethod]
    public void Only_a_path_from_a_drive_root_is_a_local_windows_path()
    {
        foreach (var path in new[] { "c:/program files (x86)/steam", @"D:\", @"E:\Games" }) Assert.IsTrue(SteamLibraries.OnDrive(path), path);
        foreach (var path in new[] { @"\\server\share", @"\/server\share", @"/\server\share", @"\??\UNC\server\share", @"\\?\C:\x", "C:", "C:x", "1:/x", "" })
            Assert.IsFalse(SteamLibraries.OnDrive(path), path);
    }

    [TestMethod]
    public void A_bottle_maps_its_drives_to_this_machine()
    {
        if (OperatingSystem.IsWindows()) Assert.Inconclusive("bottles are a macOS layout");
        var bottle = Bottle("b");
        var steam = Path.Combine(bottle, "drive_c", "Program Files (x86)", "Steam");
        var disk = Directory.CreateDirectory(Path.Combine(_root, "disk")).FullName;
        Directory.CreateDirectory(Path.Combine(bottle, "dosdevices"));
        Directory.CreateSymbolicLink(Path.Combine(bottle, "dosdevices", "d:"), disk);
        WriteList(steam, List(@"C:\Program Files (x86)\Steam", @"c:\Games", @"D:\Steam Library", @"E:\none", @"C:\..\..\outside", @"\\server\x", "/disk"));
        var own = GameFolderLocatorTests.Game(Installed(steam), gog: false);
        var games = GameFolderLocatorTests.Game(Installed(Path.Combine(bottle, "drive_c", "Games")), gog: false);
        var onDisk = GameFolderLocatorTests.Game(Installed(Path.Combine(disk, "Steam Library")), gog: false);
        GameFolderLocatorTests.Game(Installed(Path.Combine(_root, "home", "Library", "Application Support", "CrossOver", "outside")));

        var found = GameFolderLocator.Detect(Mac()).Checked.Where(check => check.Ready).ToArray();
        CollectionAssert.AreEqual(new[] { own, games, onDisk }, found.Select(check => check.Path).ToArray());
        Assert.IsTrue(found.All(check => check.Origin == GameFolderOrigin.CrossOverBottle));

        var second = GameFolderLocatorTests.Game(Path.Combine(Bottle("c"), "drive_c", "GOG Games", "Arcanum"));
        Assert.AreEqual(second, GameFolderLocator.Detect(Mac()).Found!.Path, "the GOG folders of every bottle stay first");
    }
}
