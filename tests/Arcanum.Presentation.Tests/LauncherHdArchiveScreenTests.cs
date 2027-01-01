using System.Diagnostics;
using System.Security.Cryptography;
using Arcanum.Data.Hd;
using Arcanum.Presentation;
using Arcanum.Session.Launcher;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>The words and buttons of the launcher's install from an archive, and one install of a real archive. (ARC-DEV-6658)</summary>
[TestClass]
public sealed class LauncherHdArchiveScreenTests
{
    private static readonly HdArchiveDescription Archive = new(new(2026, 12, 29, 12, 0, 0, TimeSpan.Zero), "p", new('0', 64), null, new('0', 64), 10, 3_410_000_000);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void An_install_shows_its_steps_and_its_end()
    {
        var screen = new LauncherHdArchiveScreen(windows: true);
        Assert.AreEqual(("Install from archive…", "", "", true, null), (screen.Button, screen.Line, screen.Message, screen.ButtonEnabled, screen.Progress));
        Assert.IsTrue(screen.Begin());
        Assert.IsFalse(screen.Begin(), "one at a time");
        Assert.AreEqual(("Cancel", "Checking…"), (screen.Button, screen.Line));
        screen.Report(1_230_000_000, 3_410_000_000, false, TimeSpan.FromSeconds(1));
        Assert.AreEqual(("1.2 of 3.4 GB", true), (screen.Line, screen.ButtonEnabled));
        Assert.AreEqual(.36, screen.Progress!.Value, .01);
        screen.Report(1_230_000_000, 3_410_000_000, false, TimeSpan.FromSeconds(7));
        Assert.AreEqual(("Waiting…", true), (screen.Line, screen.MessageIsProblem));
        StringAssert.Contains(screen.Message, "Available offline");
        screen.Report(1_240_000_000, 3_410_000_000, false, TimeSpan.FromSeconds(8));
        Assert.AreEqual(("1.2 of 3.4 GB", ""), (screen.Line, screen.Message), "the file gives data again");
        screen.Report(3_410_000_000, 3_410_000_000, true, TimeSpan.FromSeconds(9));
        Assert.AreEqual(("Putting in place…", false), (screen.Line, screen.ButtonEnabled));
        screen.Stop();
        Assert.AreEqual(LauncherHdArchiveState.Exchanging, screen.State, "the exchange is not cut off");
        screen.Ended(new(HdArchiveStatus.Installed, Archive), ["More."]);
        Assert.AreEqual(("HD of 2026-12-29", "The HD of 2026-12-29 is installed and HD is On. More.", false), (screen.Line, screen.Message, screen.MessageIsProblem));
        Assert.IsTrue(screen.Begin());
        screen.Stop();
        screen.Report(5, 10, false, TimeSpan.FromSeconds(1));
        Assert.AreEqual(("Stopping…", false), (screen.Line, screen.ButtonEnabled));
        screen.Ended(new(HdArchiveStatus.Cancelled));
        Assert.AreEqual(("HD of 2026-12-29", false), (screen.Line, screen.MessageIsProblem), "the old HD is still there");
    }

    [TestMethod]
    public void The_folder_has_one_line_for_each_state_and_the_button_installs_only_a_newer_one()
    {
        var screen = new LauncherHdArchiveScreen(windows: true);
        screen.Installed(Archive with { Created = new(2026, 12, 20, 12, 0, 0, TimeSpan.Zero) }, null, HdArchiveRepair.Nothing);
        Assert.IsFalse(screen.HasFolder);
        var folder = Path.Combine(Path.GetTempPath(), "Steamwoven");
        var file = Path.Combine(folder, "steamwoven-hd.zip");
        var changed = new DateTimeOffset(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);
        screen.Looked(new(HdArchiveLookStatus.Newer, file, Archive));
        Assert.IsNull(screen.Offer, "an answer nobody waits for changes nothing");
        foreach (var (result, line) in new (HdArchiveLookResult, string)[]
                 {
                     (new(HdArchiveLookStatus.Newer, file, Archive), "newer HD of 2026-12-29"),
                     (new(HdArchiveLookStatus.Newer, file, Archive, null, HdFilePlace.Unknown), "newer HD of 2026-12-29, may still be in the cloud"),
                     (new(HdArchiveLookStatus.Newer, file, Archive, null, HdFilePlace.CloudOnly), "newer HD of 2026-12-29, but only in the cloud"),
                     (new(HdArchiveLookStatus.Current, file, Archive), "no newer HD"),
                     (new(HdArchiveLookStatus.CloudOnly, file, null, changed), "steamwoven-hd.zip (2026-12-30) is only in the cloud"),
                     (new(HdArchiveLookStatus.CannotTell, file, null, changed), "steamwoven-hd.zip (2026-12-30) may be only in the cloud"),
                     (new(HdArchiveLookStatus.Unfinished, file), "steamwoven-hd.zip is not whole yet"),
                     (new(HdArchiveLookStatus.Unusable, file), "steamwoven-hd.zip is not for this build"),
                     (new(HdArchiveLookStatus.NoArchive), "no HD archive in it"),
                     (new(HdArchiveLookStatus.NoFolder), "the folder is not there"),
                 })
        {
            screen.Look(folder);
            Assert.AreEqual(("Steamwoven: looking…", true, "Install from archive…"), (screen.FolderLine, screen.HasFolder, screen.Button));
            screen.LookWaits();
            Assert.AreEqual("Steamwoven: the folder does not answer", screen.FolderLine);
            screen.Looked(result);
            Assert.AreEqual("Steamwoven: " + line, screen.FolderLine);
            Assert.AreEqual(result.Status == HdArchiveLookStatus.Newer ? "Install HD of 2026-12-29" : "Install from archive…", screen.Button);
            Assert.AreEqual(("", false, "HD of 2026-12-20"), (screen.Message, screen.Working, screen.Line), "no box and no install by itself");
        }

        void Offered() { screen.Look(folder); screen.Looked(new(HdArchiveLookStatus.Newer, file, Archive)); }
        Offered();
        screen.Begin();
        Assert.AreEqual("Cancel", screen.Button);
        screen.Ended(new(HdArchiveStatus.Cancelled));
        Assert.IsNotNull(screen.Offer, "a cancelled install is offered again");
        screen.Begin();
        screen.Ended(new(HdArchiveStatus.Damaged));
        Assert.AreEqual("Install from archive…", screen.Button, "after a refusal the player picks a file");
        Offered();
        screen.OnlineOnly();
        Assert.IsNull(screen.Offer);
        screen.Look(null);
        Assert.IsFalse(screen.HasFolder || screen.Looking);
        screen.Look(Path.Combine(Path.GetTempPath(), "GoogleDrive-somebody@example.com"));
        Assert.AreEqual("Cloud folder: looking…", screen.FolderLine, "no account is shown");
    }

    [TestMethod]
    public void The_place_of_a_file_is_told_without_a_read()
    {
        var folder = Directory.CreateTempSubdirectory("arc-place-").FullName;
        try
        {
            var file = Path.Combine(folder, "a file (1).zip");
            File.WriteAllText(file, "x");
            if (OperatingSystem.IsMacOS()) Assert.AreEqual(HdFilePlace.Here, HdFileProbe.Place(file));
            Assert.IsFalse(HdFileProbe.IsOnlineOnly(file));
            Assert.AreEqual(HdFilePlace.Unknown, HdFileProbe.Place(Path.Combine(folder, "missing.zip")));
            if (OperatingSystem.IsWindows()) return; // a link needs a right there
            File.CreateSymbolicLink(Path.Combine(folder, "link.zip"), file);
            Assert.AreEqual(HdFilePlace.Unknown, HdFileProbe.Place(Path.Combine(folder, "link.zip")));
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    /// <summary>Opt-in: looks into real folders (<c>ARC_HD_ARCHIVE_FOLDERS</c>, separated by a line break), which are only read; prints no name of them.</summary>
    [TestMethod, TestCategory("RealData")]
    public void Real_folders_give_an_answer_in_a_moment()
    {
        if (Environment.GetEnvironmentVariable("ARC_HD_ARCHIVE_FOLDERS") is not { Length: > 0 } folders) { Assert.Inconclusive("ARC_HD_ARCHIVE_FOLDERS is not set"); return; }
        foreach (var folder in folders.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var clock = Stopwatch.StartNew();
            var look = HdArchiveLook.In(folder, null, HdFileProbe.Place, cancel: TestContext.CancellationToken);
            TestContext.WriteLine($"{look.Status} created={look.Archive?.Created:O} ms={clock.ElapsedMilliseconds}");
            Assert.IsTrue(clock.Elapsed < TimeSpan.FromSeconds(5));
            Assert.IsTrue(look.Status is HdArchiveLookStatus.Newer or HdArchiveLookStatus.CloudOnly, look.Status.ToString());
        }
    }

    [TestMethod]
    public void Every_end_has_a_plain_sentence_of_its_own()
    {
        var said = new HashSet<string>();
        foreach (var status in Enum.GetValues<HdArchiveStatus>().Where(status => status != HdArchiveStatus.Installed))
        {
            var screen = new LauncherHdArchiveScreen(windows: false);
            screen.Begin();
            screen.Ended(new(status, null, "Detail for the log", 4_000_000_000));
            Assert.IsTrue(!screen.Working && said.Add(screen.Message), status.ToString());
            Assert.IsFalse(screen.Message.Contains("log", StringComparison.Ordinal) || screen.Message.Contains(status.ToString(), StringComparison.Ordinal), screen.Message);
            Assert.AreEqual(status is not (HdArchiveStatus.InUse or HdArchiveStatus.HalfDone), screen.Message.Contains("Nothing was changed.", StringComparison.Ordinal), screen.Message);
        }
        var cloud = new LauncherHdArchiveScreen(windows: false);
        cloud.Begin();
        cloud.OnlineOnly();
        Assert.IsTrue(!cloud.Working && cloud.MessageIsProblem);
        var linux = new LauncherHdArchiveScreen(windows: false, linux: true);
        linux.OnlineOnly();
        Assert.IsFalse(linux.Message.Contains("Finder", StringComparison.Ordinal) || linux.Message.Contains("OneDrive", StringComparison.Ordinal), linux.Message);
    }

    [TestMethod]
    public void The_start_names_the_installed_HD_and_what_is_wrong_with_it()
    {
        LauncherHdArchiveScreen Found(HdArchiveDescription? installed, string? problem, HdArchiveRepair repair)
        {
            var screen = new LauncherHdArchiveScreen(windows: true);
            screen.Installed(installed, problem, repair);
            return screen;
        }
        Assert.AreEqual(("", ""), (Found(null, null, HdArchiveRepair.Nothing).Line, Found(null, null, HdArchiveRepair.Nothing).Message));
        Assert.AreEqual(("HD of 2026-12-29", ""), (Found(Archive, null, HdArchiveRepair.Nothing).Line, Found(Archive, null, HdArchiveRepair.Nothing).Message));
        StringAssert.Contains(Found(Archive, "pack UnsupportedSchema", HdArchiveRepair.Nothing).Message, "does not fit this build of the game");
        StringAssert.Contains(Found(Archive, null, HdArchiveRepair.Restored).Message, "is back");
        StringAssert.Contains(Found(null, null, HdArchiveRepair.NotYet).Message, "without HD");
    }

    [TestMethod]
    public void The_note_on_the_pack_names_the_installed_one_only()
    {
        bool Names(string notice) => HdPackSourceChoice.Names(notice, HdPackSourceResolver.GameLabel, "redraw");
        Assert.IsTrue(Names("HD pack after a restart: game folder, redraw") && Names("HD pack after a restart: game folder, redraw; iCloud copy: no pack found"));
        Assert.IsFalse(Names("HD pack after a restart: game folder, redraw-old") || Names("HD pack after a restart: iCloud copy, redraw") || Names("HD pack after a restart: none; no pack found"));
    }

    /// <summary>The archive of <c>./arcanum hd-archive --out</c> into an empty folder. ARC_HD_ARCHIVE: the archive; ARC_HD_ARCHIVE_SOURCE_PACK and _KIT: what it was made of;
    /// ARC_HD_ARCHIVE_USER: a new folder on the disk to measure, removed at the end.</summary>
    [TestMethod, TestCategory("RealData")]
    public void A_real_archive_installs_and_every_file_equals_its_source()
    {
        string? Named(string name) => Environment.GetEnvironmentVariable("ARC_HD_ARCHIVE" + name);
        if (Named("") is not { Length: > 0 } archive || Named("_SOURCE_PACK") is not { } pack || Named("_SOURCE_KIT") is not { } kit || Named("_USER") is not { } user) { Assert.Inconclusive("ARC_HD_ARCHIVE..."); return; }
        Assert.IsFalse(Path.Exists(user), "a new folder");
        try
        {
            var installer = new HdArchiveInstaller(user, _ => GogInstallerUnpacker.DiskFreeSpace(Path.GetDirectoryName(user)!), SteamwovenKitCheck.Problem);
            for (var round = 1; round <= 2; round++) // into nothing, then over the first
            {
                var clock = Stopwatch.StartNew();
                var exchange = TimeSpan.Zero;
                var result = installer.Install(archive, null, () => exchange = clock.Elapsed, TestContext.CancellationToken);
                Assert.AreEqual(HdArchiveStatus.Installed, result.Status, result.Detail);
                TestContext.WriteLine($"install {round}: files={result.Archive!.Files} bytes={result.Archive.Bytes} seconds={clock.Elapsed.TotalSeconds:0.0} of them exchange and removal of the old {(clock.Elapsed - exchange).TotalSeconds:0.0}");
            }
            var look = Stopwatch.StartNew();
            Assert.AreEqual((true, null), (installer.Inspect().Installed is not null, installer.Inspect().Problem));
            TestContext.WriteLine($"two looks at the installed HD: {look.Elapsed.TotalSeconds:0.00} s");
            var files = 0;
            foreach (var (source, target) in new[] { (pack, Path.Combine(user, "hd-packs", Path.GetFileName(pack))) }.Concat(HdArchive.Steps.Select(step => (Path.Combine(kit, step), Path.Combine(user, "steamwoven-ui", "baked", step)))))
            {
                static string[] Names(string folder) => [.. Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(folder, f)).Where(f => Path.GetFileName(f) != ".DS_Store").Order(StringComparer.Ordinal)];
                var names = Names(source);
                CollectionAssert.AreEqual(names, Names(target));
                Parallel.ForEach(names, name => Assert.IsTrue(SHA256.HashData(File.ReadAllBytes(Path.Combine(source, name))).AsSpan().SequenceEqual(SHA256.HashData(File.ReadAllBytes(Path.Combine(target, name)))), name));
                files += names.Length;
            }
            TestContext.WriteLine($"compared {files} files with their sources");
        }
        finally { if (Directory.Exists(user)) Directory.Delete(user, recursive: true); }
    }
}
