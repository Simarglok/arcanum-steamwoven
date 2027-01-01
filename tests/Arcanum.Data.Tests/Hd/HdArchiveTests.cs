using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Arcanum.Data.Hd;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Data.Tests.Hd;

/// <summary>Archives of a synthetic HD: the install, every refusal, and an exchange cut off at each step. (ARC-DEV-6658)</summary>
[TestClass]
public sealed partial class HdArchiveTests
{
    private const string Id = "synthetic-pack", Packs = "hd-packs/" + Id + "/", Kit = "steamwoven-ui/baked/";
    private string _root = null!, _user = null!;

    public TestContext TestContext { get; set; } = null!;

    [TestInitialize]
    public void Create()
    {
        _root = Path.Combine(Path.GetTempPath(), "arc-hd-archive-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_user = Path.Combine(_root, "user"));
    }

    [TestCleanup]
    public void Remove() => Directory.Delete(_root, recursive: true);

    /// <summary>The files of an HD whose kit and pictures carry <paramref name="mark"/>.</summary>
    /// <param name="shared">A pack of version 2 whose two pictures are one WebP file.</param>
    private SortedDictionary<string, byte[]> Files(string mark, bool shared = false)
    {
        var pack = new SyntheticHdPack(Path.Combine(_root, "source-" + Guid.NewGuid().ToString("N")), id: Id);
        pack.Add(SyntheticHdPack.Legacy("critter" + mark, 6, 4, seed: 2), file: "interface/hud/a.png");
        pack.Add(SyntheticHdPack.Legacy("item" + mark, 3, 3, seed: 4));
        if (shared)
        {
            var webp = Encoding.ASCII.GetBytes("no picture: an install hashes the files and decodes none");
            pack.Manifest["schema"] = 2;
            foreach (var entry in pack.Entries)
            {
                File.Delete(Path.Combine(pack.Directory, (string)entry!["file"]!));
                (entry["file"], entry["sha256"], entry["bytes"]) = ("interface/hud/a.webp", SyntheticHdPack.Sha(webp), webp.Length);
                (entry["legacy"]!["width"], entry["legacy"]!["height"]) = (3, 3);
            }
            pack.WriteFile("interface/hud/a.webp", webp);
        }
        pack.Write();
        var files = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var file in Directory.GetFiles(pack.Directory, "*", SearchOption.AllDirectories))
            files[Packs + Path.GetRelativePath(pack.Directory, file).Replace(Path.DirectorySeparatorChar, '/')] = File.ReadAllBytes(file);
        files[Packs + "INDEX.md"] = Encoding.UTF8.GetBytes("index " + mark);
        foreach (var step in HdArchive.Steps)
        {
            files[Kit + step + "/manifest.json"] = Encoding.UTF8.GetBytes("{\"set\":\"" + mark + "\"}");
            files[Kit + step + "/strips/plate.one.png"] = Encoding.UTF8.GetBytes("plate " + step + mark);
        }
        return files;
    }

    private sealed record Row(string Name, byte[] Data, int Mode = 0);

    /// <summary>The archive as <c>./arcanum hd-archive</c> writes it, with whatever a test spoils.</summary>
    private string Archive(SortedDictionary<string, byte[]> files, Action<JsonObject>? head = null, Action<JsonArray>? list = null, Action<List<Row>>? entries = null, string created = "2026-12-29T18:00:00Z")
    {
        var rows = new JsonArray([.. files.Select(f => (JsonNode)new JsonObject { ["file"] = f.Key, ["bytes"] = f.Value.LongLength, ["sha256"] = SyntheticHdPack.Sha(f.Value) })]);
        list?.Invoke(rows);
        var listing = Encoding.UTF8.GetBytes(new JsonObject { ["schema"] = 1, ["kind"] = HdArchive.ListKind, ["files"] = rows }.ToJsonString());
        var description = new JsonObject
        {
            ["schema"] = 1, ["kind"] = HdArchive.Kind, ["createdUtc"] = created,
            ["pack"] = new JsonObject { ["id"] = Id, ["manifestSha256"] = SyntheticHdPack.Sha(files[Packs + "manifest.json"]), ["fontsSha256"] = null },
            ["kit"] = new JsonObject
            {
                ["sha256"] = new string('0', 64),
                ["steps"] = new JsonArray([.. HdArchive.Steps.Select(s => (JsonNode)new JsonObject { ["step"] = s, ["manifestSha256"] = SyntheticHdPack.Sha(files[Kit + s + "/manifest.json"]) })]),
            },
            ["files"] = new JsonObject
            {
                ["list"] = HdArchive.ListFile, ["listBytes"] = listing.Length, ["listSha256"] = SyntheticHdPack.Sha(listing),
                ["count"] = rows.Count, ["bytes"] = rows.Sum(r => r!["bytes"]!.GetValue<long>()),
            },
        };
        head?.Invoke(description);
        var all = files.Select(f => new Row(f.Key, f.Value)).ToList();
        entries?.Invoke(all);
        var path = Path.Combine(_root, Guid.NewGuid().ToString("N") + ".zip");
        using var zip = new ZipArchive(File.Create(path), ZipArchiveMode.Create);
        foreach (var (name, data, mode) in (Row[])[new(HdArchive.HeadFile, Encoding.UTF8.GetBytes(description.ToJsonString())), new(HdArchive.ListFile, listing), .. all])
        {
            var entry = zip.CreateEntry(name, CompressionLevel.NoCompression);
            entry.ExternalAttributes = mode << 16;
            using var stream = entry.Open();
            stream.Write(data);
        }
        return path;
    }

    private HdArchiveInstaller Installer(long? free = null, string? kitProblem = null, HdArchiveLimits? limits = null, Action<int>? step = null)
        => new(_user, _ => free, _ => kitProblem) { Limits = limits ?? new(), Step = step, MoveWait = TimeSpan.Zero };

    private HdArchiveResult Install(string archive, HdArchiveInstaller? installer = null)
    {
        var result = (installer ?? Installer()).Install(archive, cancel: TestContext.CancellationToken);
        TestContext.WriteLine($"{result.Status} {result.Detail}");
        return result;
    }

    /// <summary>The whole user folder but the lock.</summary>
    private Dictionary<string, string> Installed() => Directory.GetFiles(_user, "*", SearchOption.AllDirectories)
        .Where(f => Path.GetFileName(f) != HdArchiveInstaller.LockName).ToDictionary(f => Path.GetRelativePath(_user, f).Replace(Path.DirectorySeparatorChar, '/'), f => SyntheticHdPack.Sha(File.ReadAllBytes(f)));

    private void AssertInstalled(SortedDictionary<string, byte[]> files, string message = "")
    {
        var there = Installed();
        Assert.IsTrue(there.Remove(HdArchiveInstaller.NoteName), "the note " + message);
        CollectionAssert.AreEquivalent(files.ToDictionary(f => f.Key, f => SyntheticHdPack.Sha(f.Value)), there, message);
    }

    [TestMethod]
    public void An_archive_of_version_2_installs_a_pack_with_webp_and_shared_files()
    {
        var (png, webp) = (Files("one"), Files("two", shared: true));
        Assert.AreEqual(HdArchiveStatus.Installed, Install(Archive(png)).Status);
        Assert.AreEqual(HdArchiveStatus.Installed, Install(Archive(webp, head: h => h["schema"] = 2)).Status);
        AssertInstalled(webp);
        Assert.IsNotNull(Installer().Inspect().Installed, "the note of version 2 is read again");
        Assert.AreEqual(HdArchiveStatus.DoesNotFit, Install(Archive(webp, head: h => h["schema"] = 2), Installer(kitProblem: "x")).Status);
        AssertInstalled(webp, "a refused archive leaves it");
    }

    [TestMethod]
    public void An_archive_installs_whole_over_nothing_and_over_an_older_one()
    {
        var (first, second) = (Files("one"), Files("two"));
        var (done, exchanged) = (0L, 0);
        var result = Installer().Install(Archive(first), (now, all) => { Assert.IsTrue(now > done && now <= all); done = now; }, () => exchanged++, TestContext.CancellationToken);
        Assert.AreEqual((HdArchiveStatus.Installed, 1, first.Values.Sum(f => (long)f.Length)), (result.Status, exchanged, done), result.Detail);
        AssertInstalled(first);
        Assert.AreEqual(HdPackOpenStatus.Opened, HdPack.Open(Path.Combine(_user, "hd-packs", Id)).Status);
        Assert.IsTrue(HdPack.Open(Path.Combine(_user, "hd-packs", Id)).Pack!.VerifyIntegrity(TestContext.CancellationToken).Intact);

        File.WriteAllText(Path.Combine(_user, "saves.txt"), "mine");
        Directory.CreateDirectory(Path.Combine(_user, "hd-packs", "another"));
        var newer = Archive(second, created: "2026-12-30T08:00:00Z");
        Assert.AreEqual(HdArchiveStatus.Installed, Install(newer).Status);
        Assert.IsTrue(Directory.Exists(Path.Combine(_user, "hd-packs", "another")), "another pack stays");
        File.Delete(Path.Combine(_user, "saves.txt"));
        AssertInstalled(second);
        Assert.IsFalse(Directory.Exists(Path.Combine(_user, HdArchiveInstaller.WorkName)));

        var (installed, problem) = Installer().Inspect();
        Assert.AreEqual((new DateTimeOffset(2026, 12, 30, 8, 0, 0, TimeSpan.Zero), (string?)null), (installed!.Created, problem));
        Assert.AreEqual("kit old", Installer(kitProblem: "old").Inspect().Problem);
        Assert.AreEqual(HdArchiveHead.Read, HdArchive.ReadDescription(newer).Status);
        File.AppendAllText(Path.Combine(_user, "hd-packs", Id, "manifest.json"), " ");
        Assert.IsNull(Installer().Inspect().Installed, "a pack changed since is no longer the archive's");
    }

    [TestMethod]
    public void Every_wrong_archive_is_refused_and_the_old_HD_stays()
    {
        var old = Files("old");
        Assert.AreEqual(HdArchiveStatus.Installed, Install(Archive(old)).Status);
        var before = Installed();
        var files = Files("new");
        var picture = Packs + "interface/hud/a.png";
        byte[] some = [1, 2, 3];
        void Refused(HdArchiveStatus expected, string archive, string why, HdArchiveInstaller? installer = null)
        {
            Assert.AreEqual(expected, Install(archive, installer).Status, why);
            CollectionAssert.AreEquivalent(before, Installed(), why);
            Assert.IsFalse(Directory.Exists(Path.Combine(_user, HdArchiveInstaller.WorkName)), why);
        }

        string Raw(byte[] data) { var path = Path.Combine(_root, Guid.NewGuid().ToString("N")); File.WriteAllBytes(path, data); return path; }
        Refused(HdArchiveStatus.Empty, Raw([]), "empty");
        Refused(HdArchiveStatus.NotAnArchive, Raw(Encoding.ASCII.GetBytes(new string('x', 500))), "no zip");
        Refused(HdArchiveStatus.Unreadable, Path.Combine(_root, "none.zip"), "no file");
        var whole = File.ReadAllBytes(Archive(files));
        Refused(HdArchiveStatus.Damaged, Raw(whole[..^40]), "cut off at the end");
        Refused(HdArchiveStatus.Damaged, Raw(whole[..(whole.Length / 2)]), "cut off in the middle");
        Refused(HdArchiveStatus.OtherVersion, Archive(files, head: h => { h["schema"] = HdArchive.NewestSchema + 1; h["more"] = 1; }), "a later version");
        Refused(HdArchiveStatus.NotAnArchive, Archive(files, head: h => h["pack"]!["id"] = "../up"), "a pack id that leads out");
        Refused(HdArchiveStatus.NotAnArchive, Archive(files, head: h => h["pack"]!["id"] = "aux"), "a pack id that is a device");
        Refused(HdArchiveStatus.NotAnArchive, Archive(files), "too many files", Installer(limits: new() { Files = 5 }));
        Refused(HdArchiveStatus.NotAnArchive, Archive(files), "too many bytes", Installer(limits: new() { Bytes = 100 }));
        Refused(HdArchiveStatus.Damaged, Archive(files, head: h => h["files"]!["listSha256"] = new string('0', 64)), "another list");
        Refused(HdArchiveStatus.Damaged, Archive(files, entries: e => e[2] = e[2] with { Data = [.. e[2].Data.Select(b => (byte)~b)] }), "a changed file");
        Refused(HdArchiveStatus.Damaged, Archive(files, entries: e => e[2] = e[2] with { Data = some }), "a file of another size");
        Refused(HdArchiveStatus.Damaged, Archive(files, entries: e => e.RemoveAt(2)), "a missing entry");
        Refused(HdArchiveStatus.Refused, Archive(files, entries: e => e.Add(new("evil.dll", some))), "a foreign entry");
        Refused(HdArchiveStatus.Refused, Archive(files, entries: e => e.Add(new("../evil", some))), "a foreign entry that leads out");
        Refused(HdArchiveStatus.Refused, Archive(files, entries: e => e.Add(e[2])), "an entry twice");
        Refused(HdArchiveStatus.Refused, Archive(files, entries: e => e[2] = e[2] with { Name = e[2].Name.ToUpperInvariant() }), "an entry in other capitals");
        Refused(HdArchiveStatus.Refused, Archive(files, entries: e => e[2] = e[2] with { Mode = 0xA1FF }), "a link");
        foreach (var name in new[]
                 {
                     "evil.png", "/evil.png", "saves/evil.png", "hd-packs/other/evil.png", "hd-packs/" + Id, Packs + "../../evil.png", Packs + "a/../b.png", Packs + "./a.png", Packs + "a//b.png",
                     Packs + @"a\b.png", Packs + "c:evil.png", Packs + "a.png:stream", Packs + "aux.png", Packs + "NUL", Packs + "com1.txt", Packs + "end.", Packs + "end ", Packs + "é.png",
                     Packs + "\u212A.png", Packs + "a\nb.png", Kit + "x4/a.png", Kit + "x1", "steamwoven-ui/masters/a.png",
                 })
            Refused(HdArchiveStatus.Refused, Archive(new(files, StringComparer.Ordinal) { [name] = some }), JsonSerializer.Serialize(name));
        Refused(HdArchiveStatus.Refused, Archive(new(files, StringComparer.Ordinal) { [Packs + "interface/HUD/A.png"] = some }), "two names that are one on Windows");
        Refused(HdArchiveStatus.Refused, Archive(new(files, StringComparer.Ordinal) { [Packs + "Interface"] = some }), "a file and a folder of one name");
        Refused(HdArchiveStatus.Refused, Archive(files, list: l => l[0]!["bytes"] = 0L, head: h => h["files"]!["bytes"] = 5), "other sums");

        // The directory at the end claims, or holds, far more than the description says.
        void Patched(string why, Action<byte[]> patch) { var data = (byte[])whole.Clone(); patch(data); Refused(HdArchiveStatus.Refused, Raw(data), why); }
        Patched("a count of 60,000", data => BitConverter.TryWriteBytes(data.AsSpan(data.Length - 12), (ushort)60_000));
        var many = Archive(files, entries: e => { for (var i = 0; i < 5000; i++) e.Add(new($"x{i}", [])); });
        Refused(HdArchiveStatus.Refused, many, "thousands of foreign entries");
        var hidden = File.ReadAllBytes(many);
        BitConverter.TryWriteBytes(hidden.AsSpan(hidden.Length - 12), (ushort)(files.Count + 2));
        Refused(HdArchiveStatus.Refused, Raw(hidden), "and with a count that hides them");
        foreach (var disk in new[] { 18, 16 })
        {
            var disks = (byte[])whole.Clone();
            BitConverter.TryWriteBytes(disks.AsSpan(disks.Length - disk), ushort.MaxValue);
            Refused(HdArchiveStatus.Damaged, Raw(disks), "a disk number that leads the reader to another directory");
        }
        Refused(HdArchiveStatus.Damaged, Raw([.. whole, 1, 2, 3]), "more bytes after the end");

        var gone = new SortedDictionary<string, byte[]>(files, StringComparer.Ordinal);
        gone.Remove(picture);
        Refused(HdArchiveStatus.DoesNotFit, Archive(gone), "a picture of the manifest is not in the list");
        Refused(HdArchiveStatus.DoesNotFit, Archive(new(files, StringComparer.Ordinal) { [Packs + "fonts/fonts.json"] = Encoding.ASCII.GetBytes("{}") }), "a list of fonts that does not read");
        Refused(HdArchiveStatus.DoesNotFit, Archive(files), "a kit this build does not read", Installer(kitProblem: "x1: old"));
        Refused(HdArchiveStatus.DoesNotFit, Archive(files), "a pack this build does not read", new(_user, _ => null, _ => null) { PackOptions = new() { Scales = [4] } });

        var need = Install(Archive(files), Installer(free: 1000));
        Assert.AreEqual(HdArchiveStatus.NoSpace, need.Status);
        Assert.IsGreaterThan(files.Values.Sum(f => (long)f.Length), need.Needed);
        CollectionAssert.AreEquivalent(before, Installed(), "no space");
        Assert.AreEqual(HdArchiveStatus.Installed, Install(Archive(files)).Status, "and the right one installs");
    }

    [TestMethod]
    public void A_cancel_at_any_file_leaves_the_old_HD()
    {
        var old = Files("old");
        Install(Archive(old));
        var archive = Archive(Files("new"));
        foreach (var after in new[] { 0, 1, 5 })
        {
            using var cancel = new CancellationTokenSource();
            var files = 0;
            if (after == 0) cancel.Cancel();
            Assert.AreEqual(HdArchiveStatus.Cancelled, Installer().Install(archive, (_, _) => { if (++files == after) cancel.Cancel(); }, cancel: cancel.Token).Status);
            AssertInstalled(old, "after " + after);
        }
    }

    /// <summary>A cloud file whose provider stops giving data after some bytes.</summary>
    private sealed class Withheld(byte[] data, int given) : MemoryStream(data)
    {
        // The span overload of a derived stream comes here too.
        public override int Read(byte[] buffer, int offset, int count) => Position >= given ? throw new IOException("the cloud file provider is not running") : base.Read(buffer, offset, (int)Math.Min(count, given - Position));
    }

    [TestMethod]
    public void A_file_that_opens_but_does_not_read_is_told_apart_from_a_folder_that_does_not_write()
    {
        var old = Files("old");
        Install(Archive(old));
        var whole = File.ReadAllBytes(Archive(Files("new")));
        foreach (var given in new[] { 0, 100, whole.Length / 2 })
        {
            Assert.AreEqual(HdArchiveStatus.Unreadable, Install("x", new(_user, _ => null, _ => null) { Open = _ => new Withheld(whole, given) }).Status, $"{given}");
            AssertInstalled(old);
        }
    }

    private sealed class Killed : Exception;

    [TestMethod]
    public void An_exchange_cut_off_at_any_step_is_put_back_by_the_next_start()
    {
        foreach (var had in new[] { false, true })
        {
            var old = Files("old");
            if (had) Install(Archive(old));
            var before = Installed();
            var archive = Archive(Files("new"));
            for (var at = 0; at <= 6; at++)
            {
                // A killed game runs none of the installer's own cleaning: the mark stays, and so does the work folder.
                Assert.ThrowsExactly<Killed>(() => Install(archive, Installer(step: step => { if (step == at) throw new Killed(); })));
                Assert.IsTrue(Installer().HalfDone);
                Assert.IsNull(Installer().Inspect().Installed);
                Assert.AreEqual(HdArchiveRepair.Restored, Installer().Repair(), $"step {at}");
                Assert.AreEqual(HdArchiveRepair.Nothing, Installer().Repair());
                Installer().Sweep();
                CollectionAssert.AreEquivalent(before, Installed(), $"step {at}");
                Assert.IsFalse(Directory.Exists(Path.Combine(_user, HdArchiveInstaller.WorkName)));
            }
            // The next install repairs by itself too.
            Assert.ThrowsExactly<Killed>(() => Install(archive, Installer(step: step => { if (step == 2) throw new Killed(); })));
            Assert.AreEqual(HdArchiveStatus.Installed, Install(archive).Status);
        }
    }

    [TestMethod]
    public void A_move_that_fails_puts_the_old_HD_back_at_once()
    {
        var old = Files("old");
        Install(Archive(old));
        for (var at = 0; at <= 5; at++)
        {
            Assert.AreEqual(HdArchiveStatus.InUse, Install(Archive(Files("new")), Installer(step: step => { if (step == at) throw new IOException("used"); })).Status);
            AssertInstalled(old, "step " + at);
        }
        // Something takes the kit's place in the middle: neither is lost, and nothing is read until the next start could put it right.
        var place = Path.Combine(_user, "steamwoven-ui", "baked");
        var result = Install(Archive(Files("new")), Installer(step: step => { if (step == 3) { Directory.CreateDirectory(place); File.WriteAllText(Path.Combine(place, "x"), "x"); } }));
        Assert.AreEqual(HdArchiveStatus.HalfDone, result.Status);
        Assert.AreEqual(HdArchiveRepair.NotYet, Installer().Repair());
        Directory.Delete(place, recursive: true);
        Assert.AreEqual(HdArchiveRepair.Restored, Installer().Repair());
        Installer().Sweep();
        AssertInstalled(old);
    }

    [TestMethod]
    public void Another_install_a_link_and_the_owners_own_pack_stop_it()
    {
        var archive = Archive(Files("new"));
        using (new FileStream(Path.Combine(_user, HdArchiveInstaller.LockName), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
            Assert.AreEqual(HdArchiveStatus.Busy, Install(archive).Status);
        Directory.CreateDirectory(Path.Combine(_user, HdArchiveInstaller.ToolBackups));
        Assert.AreEqual(HdArchiveStatus.KeptByTools, Install(archive).Status);
        Directory.Delete(Path.Combine(_user, HdArchiveInstaller.ToolBackups));
        if (!OperatingSystem.IsWindows()) // a link there needs a right of its own
        {
            var elsewhere = Directory.CreateDirectory(Path.Combine(_root, "elsewhere")).FullName;
            Directory.CreateSymbolicLink(Path.Combine(_user, "hd-packs"), elsewhere);
            Assert.AreEqual(HdArchiveStatus.CannotWrite, Install(archive).Status);
            Assert.IsEmpty(Directory.GetFileSystemEntries(elsewhere));
            Directory.Delete(Path.Combine(_user, "hd-packs"));
        }
        // What a killed game left while it unpacked goes with the next install.
        var left = Path.Combine(_user, HdArchiveInstaller.WorkName, "new", "hd-packs");
        Directory.CreateDirectory(left);
        File.WriteAllText(Path.Combine(left, "half.png"), "half");
        Assert.AreEqual(HdArchiveRepair.Nothing, Installer().Repair());
        Assert.AreEqual(HdArchiveStatus.Installed, Install(archive).Status);
        Assert.IsFalse(Directory.Exists(Path.Combine(_user, HdArchiveInstaller.WorkName)));
    }
}
