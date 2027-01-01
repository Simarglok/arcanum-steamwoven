using System.Text.Json.Nodes;
using Arcanum.Data.Hd;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Data.Tests.Hd;

/// <summary>The look into a folder for a newer archive: every state, and that no file is opened whose bytes are not here. (ARC-DEV-6659)</summary>
public sealed partial class HdArchiveTests
{
    private string Watched => Path.Combine(_root, "watched");

    private string Put(string archive, string name = "steamwoven-hd.zip")
    {
        Directory.CreateDirectory(Watched);
        var path = Path.Combine(Watched, name);
        File.Copy(archive, path, overwrite: true);
        return path;
    }

    private HdArchiveLookResult Look(HdArchiveDescription? installed = null, HdFilePlace place = HdFilePlace.Here)
        => HdArchiveLook.In(Watched, installed, _ => place, cancel: TestContext.CancellationToken);

    [TestMethod]
    public void The_newest_archive_is_offered_only_with_a_later_date_and_another_content()
    {
        var (one, two) = (Files("one"), Files("two"));
        Assert.AreEqual(HdArchiveLookStatus.NoFolder, Look().Status);
        var first = Put(Archive(one));
        var installed = HdArchive.ReadDescription(first).Description!;
        Assert.AreEqual((HdArchiveLookStatus.Newer, first), (Look().Status, Look().File), "none is installed");
        Assert.AreEqual(HdArchiveLookStatus.Current, Look(installed).Status);
        Put(Archive(one, created: "2026-12-31T08:00:00Z"));
        Assert.AreEqual(HdArchiveLookStatus.Current, Look(installed).Status, "the same HD packed again");
        Put(Archive(two, created: "2026-12-28T08:00:00Z"));
        File.SetLastWriteTimeUtc(first, DateTime.UtcNow.AddDays(3));
        Assert.AreEqual(HdArchiveLookStatus.Current, Look(installed).Status, "an older HD in a younger file");
        var newer = Put(Archive(two, created: "2026-12-30T08:00:00Z"), "from-the-mac.ZIP");
        File.SetLastWriteTimeUtc(newer, DateTime.UtcNow.AddDays(-30));
        var found = Look(installed);
        Assert.AreEqual((HdArchiveLookStatus.Newer, newer, new DateTimeOffset(2026, 12, 30, 8, 0, 0, TimeSpan.Zero)), (found.Status, found.File, found.Archive!.Created), "the description decides, not the file's time or name");
        Put(Archive(one, created: "2026-12-31T08:00:00Z"));
        Assert.AreEqual(HdArchiveLookStatus.Current, Look(installed).Status, "the newest one is the installed HD");
        Assert.AreEqual(0, Directory.GetFileSystemEntries(_user).Length, "nothing is installed by a look");
    }

    [TestMethod]
    public void A_file_whose_bytes_are_not_here_is_named_and_never_opened()
    {
        var file = Put(Archive(Files("one")));
        using (new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) // an open of it would fail
        {
            Assert.AreEqual((HdArchiveLookStatus.CloudOnly, file), (Look(place: HdFilePlace.CloudOnly).Status, Look(place: HdFilePlace.CloudOnly).File));
            Assert.AreEqual(HdArchiveLookStatus.CannotTell, Look(place: HdFilePlace.Unknown).Status);
            Assert.IsNotNull(Look(place: HdFilePlace.Unknown).Changed);
            Assert.AreEqual(HdArchiveLookStatus.Unfinished, Look().Status, "a program still writes it");
        }
        File.Delete(file);
        File.WriteAllText(Path.Combine(Watched, "photos.zip"), "x");
        Assert.AreEqual(HdArchiveLookStatus.NoArchive, Look(place: HdFilePlace.CloudOnly).Status, "another zip in the cloud is not spoken of");
        File.WriteAllText(Path.Combine(Watched, ".steamwoven-hd.zip.icloud"), "x");
        Assert.AreEqual(HdArchiveLookStatus.CloudOnly, Look().Status);
    }

    [TestMethod]
    public void A_file_that_is_not_whole_or_not_ours_gives_one_state()
    {
        var file = Put(Archive(Files("one")));
        var whole = File.ReadAllBytes(file);
        foreach (var (name, bytes, status) in new (string, byte[], HdArchiveLookStatus)[]
                 {
                     ("empty", [], HdArchiveLookStatus.Unfinished),
                     ("cut", whole[..^40], HdArchiveLookStatus.Unfinished),
                     ("room made", [.. whole[..(whole.Length / 2)], .. new byte[whole.Length - whole.Length / 2]], HdArchiveLookStatus.Unfinished),
                     ("foreign", new byte[5000], HdArchiveLookStatus.Unusable),
                 })
        {
            File.WriteAllBytes(file, bytes);
            Assert.AreEqual(status, Look().Status, name);
        }
        File.Copy(Archive(Files("one"), head: head => head["schema"] = HdArchive.NewestSchema + 1), file, overwrite: true);
        Assert.AreEqual(HdArchiveLookStatus.Unusable, Look().Status, "another version");
        File.Delete(file);
        Assert.AreEqual(HdArchiveLookStatus.NoArchive, Look().Status);
        File.WriteAllBytes(Path.Combine(Watched, "steamwoven-hd.zip.crdownload"), whole);
        Assert.AreEqual(HdArchiveLookStatus.Unfinished, Look().Status);
        Put(Archive(Files("two")), "steamwoven-hd (1).zip");
        Assert.AreEqual(HdArchiveLookStatus.Newer, Look().Status, "a whole newer one beside it");
    }

    /// <summary>The description beside the archive as <c>./arcanum hd-archive --publish</c> writes it, with whatever a test spoils.</summary>
    private string Beside(string archive, Action<JsonObject>? spoil = null)
    {
        var note = new JsonObject
        {
            ["schema"] = 1, ["kind"] = HdArchive.NoteKind, ["archive"] = new JsonObject { ["file"] = "steamwoven-hd.zip", ["bytes"] = new FileInfo(archive).Length },
            ["description"] = JsonNode.Parse(HdArchive.ReadDescription(archive).Description!.Raw),
        };
        spoil?.Invoke(note);
        var path = Path.Combine(Watched, HdArchive.HeadFile);
        File.WriteAllText(path, note.ToJsonString());
        return path;
    }

    [TestMethod]
    public void The_description_beside_an_archive_that_may_not_be_opened_tells_what_it_is()
    {
        var file = Put(Archive(Files("one")));
        var installed = HdArchive.ReadDescription(file).Description!;
        Beside(file);
        Assert.AreEqual(HdArchiveLookStatus.Current, Look(installed, HdFilePlace.Unknown).Status, "the installed HD");
        Put(Archive(Files("two"), created: "2026-12-30T08:00:00Z"));
        var newer = Beside(file);
        using (new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) // an open of the archive would fail
            foreach (var place in new[] { HdFilePlace.CloudOnly, HdFilePlace.Unknown })
            {
                var found = Look(installed, place);
                Assert.AreEqual((HdArchiveLookStatus.Newer, file, new DateTimeOffset(2026, 12, 30, 8, 0, 0, TimeSpan.Zero), place), (found.Status, found.File, found.Archive!.Created, found.Place));
            }
        Assert.AreEqual(HdFilePlace.Here, Look(installed).Place);
        foreach (var bytes in new[] { 1, new FileInfo(file).Length + 1 })
        {
            Beside(file, note => note["archive"]!["bytes"] = bytes);
            Assert.AreEqual(HdArchiveLookStatus.Unfinished, Look(installed, HdFilePlace.Unknown).Status, "the description came before its archive");
        }
        File.Delete(newer);
        Assert.AreEqual(HdArchiveLookStatus.CannotTell, Look(installed, HdFilePlace.Unknown).Status, "no description beside it");
    }

    [TestMethod]
    public void A_wrong_description_beside_the_archive_is_as_none()
    {
        var file = Put(Archive(Files("one")));
        foreach (var (name, spoil) in new (string, Action<JsonObject>)[]
                 {
                     ("kind", note => note["kind"] = "other"), ("schema", note => note["schema"] = 2), ("a field more", note => note["more"] = 1), ("no archive", note => note.Remove("archive")),
                     ("another file", note => note["archive"]!["file"] = "../other.zip"), ("size", note => note["archive"]!["bytes"] = -1), ("size as text", note => note["archive"]!["bytes"] = "5"),
                     ("date", note => note["description"]!["createdUtc"] = "soon"), ("pack", note => note["description"]!["pack"]!["id"] = "../x"), ("too large", note => note["kind"] = new string('x', 70_000)),
                 })
        {
            Beside(file, spoil);
            Assert.AreEqual(HdArchiveLookStatus.CloudOnly, Look(place: HdFilePlace.CloudOnly).Status, name);
        }
        var path = Beside(file);
        var right = File.ReadAllText(path);
        // A name that is no text, inside and outside of the description.
        foreach (var text in new[] { "", "{", "[]", "null", right[..^1] + ",\"\\ud800\":1}", right[..^2] + ",\"\\ud800\":1}}", right.Replace(HdArchive.Kind + "\"", "\\ud800\"", StringComparison.Ordinal) })
        {
            File.WriteAllText(path, text);
            Assert.AreEqual(HdArchiveLookStatus.CannotTell, Look(place: HdFilePlace.Unknown).Status, text);
        }
        Assert.AreEqual(HdArchiveLookStatus.Newer, Look().Status, "an archive that is here speaks for itself");
    }

    [TestMethod]
    public void A_cancelled_look_ends()
    {
        Put(Archive(Files("one")));
        Assert.ThrowsExactly<OperationCanceledException>(() => HdArchiveLook.In(Watched, null, _ => HdFilePlace.Here, cancel: new(canceled: true)));
    }
}
