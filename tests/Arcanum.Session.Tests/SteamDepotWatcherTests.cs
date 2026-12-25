using Arcanum.Data.Content;
using Arcanum.Session.Launcher;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Session.Tests;

/// <summary>ARC-DEV-3519: noticing a finished Steam download, over synthetic folders and a synthetic clock (no Steam, no waiting).</summary>
[TestClass]
public sealed class SteamDepotWatcherTests
{
    private static readonly (string Name, int Bytes)[] Files =
        [("tig.dat", 3), ("arcanum1.dat", 5), ("arcanum2.dat", 7), ("modules/Arcanum.dat", 11), ("Arcanum.exe", 13)];
    private static readonly long Total = Files.Sum(file => file.Bytes);

    private string _root = null!;
    private TimeSpan _now;
    private int _fullChecks;
    private string? _damaged;
    private long _full = Total;

    [TestInitialize]
    public void Create() => Directory.CreateDirectory(_root = Path.Combine(Path.GetTempPath(), "arc-steam-watch-" + Guid.NewGuid().ToString("N")));

    [TestCleanup]
    public void Remove() => Directory.Delete(_root, recursive: true);

    private string Depot(string name = "depot_500811") => Path.Combine(_root, name);

    private static void Write(string depot, string name, int bytes)
    {
        var path = Path.Combine(depot, "Arcanum", name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new byte[bytes]);
    }

    private static void WriteAll(string depot) { foreach (var (name, bytes) in Files) Write(depot, name, bytes); }

    private SteamDepotWatcher Watcher(params string[] depots) => new(() => depots, new SteamDepotImporter(new SteamImportOptions
    {
        MinimumBytes = Total, FreeSpace = _ => long.MaxValue, OpenContent = _ => null,
        VerifyArchives = (_, _, _) => { _fullChecks++; return _damaged; },
    }), new SteamWatchOptions { FullBytes = _full });

    /// <summary>One look two seconds after the last one.</summary>
    private SteamWatchReport Next(SteamDepotWatcher watcher) => watcher.Poll(_now += TimeSpan.FromSeconds(2));

    private List<SteamWatchState> Looks(SteamDepotWatcher watcher, int count) => [.. Enumerable.Range(0, count).Select(_ => Next(watcher).State)];

    [TestMethod]
    public void WithoutAFolderTheWatchWaits()
    {
        var watcher = Watcher(Depot());
        Assert.IsTrue(Looks(watcher, 30).All(state => state == SteamWatchState.Waiting));
        Assert.AreEqual(SteamWatchState.Waiting, Next(Watcher()).State);
    }

    [TestMethod]
    public void AGrowingFolderIsNeverFinishedAndACompleteOneOnlyOnceItHasSettled()
    {
        var watcher = Watcher(Depot());
        Next(watcher);
        for (var bytes = 1; bytes <= 20; bytes++)
        {
            Write(Depot(), "tig.dat", bytes);
            var growing = Next(watcher);
            Assert.AreEqual((SteamWatchState.Downloading, Depot(), (long)bytes), (growing.State, growing.Depot, growing.Bytes));
        }
        Assert.IsTrue(Looks(watcher, 20).All(state => state == SteamWatchState.Downloading), "a partial folder that stands still is not finished");
        Assert.IsFalse(watcher.Poll(_now).State == SteamWatchState.Finished);
        WriteAll(Depot());
        // Eight looks of two seconds after the one that sees the change are over fifteen seconds; the ninth is announced, the tenth checked.
        var states = Looks(watcher, 10);
        Assert.IsTrue(states.Take(8).All(state => state == SteamWatchState.Downloading), string.Join(",", states));
        Assert.AreEqual((SteamWatchState.Settled, SteamWatchState.Finished), (states[8], states[9]));
        Assert.AreEqual(SteamWatchState.Finished, Next(watcher).State);
        Assert.AreEqual(1, _fullChecks, "the slow check runs once for a state of the folder");
    }

    [TestMethod]
    public void AStandingUnfinishedDownloadIsReportedQuiet()
    {
        var watcher = Watcher(Depot());
        Next(watcher);
        Write(Depot(), "tig.dat", 3);
        Assert.IsFalse(Next(watcher).Quiet);
        Looks(watcher, 29);
        Assert.IsTrue(Next(watcher).Quiet);
        Write(Depot(), "tig.dat", 4);
        Assert.IsFalse(Next(watcher).Quiet);
    }

    [TestMethod]
    public void AFileRewrittenWithTheSameSizeStartsTheSettlingAgain()
    {
        var watcher = Watcher(Depot());
        Next(watcher);
        WriteAll(Depot());
        Looks(watcher, 8);
        File.SetLastWriteTimeUtc(Path.Combine(Depot(), "Arcanum", "arcanum1.dat"), new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        Assert.IsTrue(Looks(watcher, 8).All(state => state == SteamWatchState.Downloading));
        Assert.AreEqual(SteamWatchState.Settled, Next(watcher).State);
    }

    [TestMethod]
    public void ADownloadThatStalledJustShortOfTheWholeDepotIsOnlyOffered()
    {
        _full = Total + 1; // the import would accept it; the last loose file is not there
        var watcher = Watcher(Depot());
        Next(watcher);
        WriteAll(Depot());
        var states = Looks(watcher, 20);
        Assert.AreEqual(SteamWatchState.Short, states[^1]);
        Assert.IsFalse(states.Contains(SteamWatchState.Finished));
        Write(Depot(), "readme.txt", 1);
        Assert.IsTrue(Looks(watcher, 10).Contains(SteamWatchState.Finished));
    }

    [TestMethod]
    public void AnArchiveWithHolesIsStillDownloadingUntilItChanges()
    {
        _damaged = "arcanum1.dat: a hole";
        var watcher = Watcher(Depot());
        Next(watcher);
        WriteAll(Depot());
        Assert.IsFalse(Looks(watcher, 20).Contains(SteamWatchState.Finished));
        Assert.AreEqual(1, _fullChecks);
        _damaged = null;
        Write(Depot(), "arcanum1.dat", 6);
        Assert.IsTrue(Looks(watcher, 10).Contains(SteamWatchState.Finished));
    }

    [TestMethod]
    public void ADownloadFromBeforeIsOfferedAndFinishedOnlyAfterItChanges()
    {
        WriteAll(Depot());
        var watcher = Watcher(Depot());
        Assert.IsTrue(Looks(watcher, 30).All(state => state == SteamWatchState.Earlier));
        Assert.AreEqual(0, _fullChecks, "nothing slow runs for it");
        Write(Depot(), "tig.dat", 4);
        Assert.AreEqual(SteamWatchState.Downloading, Next(watcher).State);
        Assert.IsTrue(Looks(watcher, 10).Contains(SteamWatchState.Finished));
        // Removed and downloaded again: a new download.
        Directory.Delete(Depot(), recursive: true);
        Assert.AreEqual(SteamWatchState.Waiting, Next(watcher).State);
        WriteAll(Depot());
        Assert.AreEqual(SteamWatchState.Downloading, Next(watcher).State);
    }

    [TestMethod]
    public void AnAbandonedPartFromBeforeIsNoDownload()
    {
        Write(Depot(), "tig.dat", 3);
        Assert.IsTrue(Looks(Watcher(Depot()), 10).All(state => state == SteamWatchState.Waiting));
    }

    [TestMethod]
    public void OfTwoFoldersTheRunningDownloadCountsBeforeTheEarlierOne()
    {
        WriteAll(Depot("first"));
        var watcher = Watcher(Depot("first"), Depot("second"));
        Assert.AreEqual((SteamWatchState.Earlier, Depot("first")), (Next(watcher) is var before ? before.State : default, before.Depot));
        Write(Depot("second"), "tig.dat", 3);
        Assert.AreEqual(Depot("second"), Next(watcher).Depot);
        WriteAll(Depot("second"));
        Looks(watcher, 9);
        var done = Next(watcher);
        Assert.AreEqual((SteamWatchState.Finished, Depot("second")), (done.State, done.Depot));
    }

    [TestMethod]
    public void ALongGapBetweenTwoLooksDoesNotCountAsSettling()
    {
        var watcher = Watcher(Depot());
        Next(watcher);
        WriteAll(Depot());
        Next(watcher);
        _now += TimeSpan.FromHours(1);
        Assert.AreEqual(SteamWatchState.Downloading, Next(watcher).State);
    }

    [TestMethod]
    public void AFolderTheImportRefusesForGoodIsHandedOverForItsReason()
    {
        if (OperatingSystem.IsWindows()) Assert.Inconclusive("links need a privilege on Windows");
        var watcher = Watcher(Depot());
        Next(watcher);
        WriteAll(Depot());
        File.CreateSymbolicLink(Path.Combine(Depot(), "Arcanum", "link.dat"), Path.Combine(_root, "elsewhere"));
        Assert.IsTrue(Looks(watcher, 10).Contains(SteamWatchState.Finished));
    }

    [TestMethod]
    public void CancellingStopsALook()
    {
        WriteAll(Depot());
        Assert.ThrowsExactly<OperationCanceledException>(() => Watcher(Depot()).Poll(TimeSpan.Zero, new CancellationToken(true)));
    }

    [TestMethod]
    public void TheWatchedFoldersIncludeTheLibrariesOfSteamsList()
    {
        var steam = Path.Combine(_root, "Library", "Application Support", "Steam");
        var library = Path.Combine(_root, "second");
        Directory.CreateDirectory(Path.Combine(steam, "steamapps"));
        // Steam writes a backslash of a path doubled.
        static string Escaped(string path) => path.Replace("\\", "\\\\", StringComparison.Ordinal);
        File.WriteAllText(Path.Combine(steam, "steamapps", SteamLibraries.ListFile),
            $"\"libraryfolders\"\n{{\n\"0\"\n{{\n\"path\" \"{Escaped(steam)}\"\n}}\n\"1\"\n{{\n\"path\" \"{Escaped(library)}\"\n}}\n}}\n");
        var candidates = SteamDepot.Candidates(new(GameFolderPlatformKind.MacOS, _root, null, () => null));
        CollectionAssert.AreEqual(new[]
        {
            Path.Combine([steam, "Steam.AppBundle", "Steam", "Contents", "MacOS", .. SteamDepot.ContentParts]),
            Path.Combine([steam, .. SteamDepot.ContentParts]),
            Path.Combine([library, .. SteamDepot.ContentParts]),
        }, candidates.ToArray());
    }

    [TestMethod]
    public void TheUsualTargetIsTheFirstFolderWithoutFiles()
    {
        var mac = new SteamPlatform(GameFolderPlatformKind.MacOS, _root, null, () => null);
        var first = Path.Combine(_root, "Applications", "Arcanum");
        Assert.AreEqual(first, SteamDepot.DefaultTarget(mac));
        Directory.CreateDirectory(first);
        Assert.AreEqual(first, SteamDepot.DefaultTarget(mac), "an empty folder can be used");
        File.WriteAllBytes(Path.Combine(first, "tig.dat"), [1]);
        Assert.AreEqual(Path.Combine(_root, "Applications", "Arcanum Steam"), SteamDepot.DefaultTarget(mac));
        Assert.AreEqual(Path.Combine(_root, "Games", "Arcanum"), SteamDepot.DefaultTarget(mac with { Kind = GameFolderPlatformKind.Windows }));
        Assert.IsNull(SteamDepot.DefaultTarget(mac with { Home = null }));
    }
}
