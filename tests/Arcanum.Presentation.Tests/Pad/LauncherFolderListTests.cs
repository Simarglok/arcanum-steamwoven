using Arcanum.Presentation.Pad;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests.Pad;

/// <summary>The launcher's own list of folders for the gamepad, over folders of the test's own.</summary>
[TestClass]
public sealed class LauncherFolderListTests
{
    private string _root = null!;

    [TestInitialize]
    public void Make()
    {
        _root = Path.TrimEndingDirectorySeparator(Directory.CreateTempSubdirectory("arcanum-folders-").FullName);
        foreach (var folder in new[] { "games/Arcanum/modules", "games/beta", "games/.hidden", "empty" }) Directory.CreateDirectory(At(folder));
        foreach (var file in new[] { "games/setup_arcanum.EXE", "games/notes.txt", "games/Arcanum/tig.dat" }) File.WriteAllText(At(file), "");
    }

    [TestCleanup]
    public void Remove() => Directory.Delete(_root, true);

    private string At(string path) => Path.Combine([_root, .. path.Split('/')]);
    private LauncherPlace[] Home => [new("Home", _root)];
    private static string[] Texts(LauncherFolderList list) => [.. list.Rows.Select(row => row.Text)];
    private static int Row(LauncherFolderList list, string text) => Array.IndexOf(Texts(list), text);

    [TestMethod]
    public void A_folder_is_opened_and_taken_and_files_are_not_shown()
    {
        var list = new LauncherFolderList(new("Choose"), Home, At("games"));
        CollectionAssert.AreEqual(new[] { "Up one level", "Use this folder", "Arcanum", "beta" }, Texts(list));
        Assert.AreEqual((2, ""), (list.Focus, list.Remark), "the first folder has the focus");
        Assert.IsNull(list.Choose(2));
        Assert.AreEqual(At("games/Arcanum"), list.Folder);
        Assert.AreEqual(At("games/Arcanum"), list.Choose(1));
        Assert.IsNull(list.Choose(99));
    }

    [TestMethod]
    public void Only_files_of_the_asked_kind_are_shown_and_a_folder_cannot_be_taken_for_one()
    {
        var list = new LauncherFolderList(new("Choose", ".exe"), Home, At("games"));
        CollectionAssert.AreEqual(new[] { "Up one level", "Arcanum", "beta", "setup_arcanum.EXE" }, Texts(list));
        Assert.AreEqual(At("games/setup_arcanum.EXE"), list.Choose(3));
        Assert.IsNull(list.Choose(1));
        Assert.AreEqual("No .exe file in this folder.", list.Remark);
    }

    [TestMethod]
    public void B_goes_up_to_the_folder_it_came_from_then_to_the_places_and_closes()
    {
        var list = new LauncherFolderList(new("Choose"), Home, At("games/Arcanum"));
        Assert.IsTrue(list.Back());
        Assert.AreEqual((At("games"), "Arcanum"), (list.Folder, list.Rows[list.Focus].Text));
        Assert.IsNull(list.Choose(0));
        Assert.AreEqual((_root, "games"), (list.Folder, list.Rows[list.Focus].Text), "the row Up does the same");
        Assert.IsTrue(list.Back());
        Assert.IsNull(list.Folder);
        CollectionAssert.AreEqual(new[] { "Home" }, Texts(list));
        Assert.IsFalse(list.Back(), "the top closes");
        Assert.IsNull(list.Choose(0));
        Assert.AreEqual(_root, list.Folder);
    }

    [TestMethod]
    public void It_begins_at_the_nearest_folder_that_can_be_read()
    {
        Assert.AreEqual(At("games"), new LauncherFolderList(new("Choose"), Home, At("games/gone/deeper")).Folder);
        Assert.IsNull(new LauncherFolderList(new("Choose"), Home, null).Folder);
        Assert.IsNull(new LauncherFolderList(new("Choose"), Home, "not/a/whole/path").Folder);
    }

    [TestMethod]
    public void A_folder_that_cannot_be_read_says_so_and_the_list_stays()
    {
        LauncherFolderContent Read(string folder) => folder.EndsWith("Arcanum", StringComparison.Ordinal) ? LauncherFolderContent.Unreadable : LauncherFolderList.Read(folder);
        var list = new LauncherFolderList(new("Choose"), Home, At("games"), Read);
        Assert.IsNull(list.Choose(2));
        Assert.AreEqual((At("games"), 2, At("games/Arcanum") + " cannot be read."), (list.Folder, list.Focus, list.Remark));
        list.Choose(3);
        Assert.AreEqual((At("games/beta"), ""), (list.Folder, list.Remark), "the next folder opens and the remark is gone");
        var top = new LauncherFolderList(new("Choose"), [new("Drive", At("no disk"))], null);
        top.Choose(0);
        Assert.IsNull(top.Folder, "a drive without a disk leaves the places");
        StringAssert.EndsWith(top.Remark, "cannot be read.");
        Assert.AreSame(LauncherFolderContent.Unreadable, LauncherFolderList.Read(At("gone")));
    }

    [TestMethod]
    public void A_new_folder_is_offered_by_a_free_name_and_not_made()
    {
        var list = new LauncherFolderList(new("Choose", NewFolder: "Arcanum"), Home, At("games"));
        Assert.AreEqual(At("games/Arcanum 2"), list.Choose(Row(list, "Use a new folder here: Arcanum 2")));
        Assert.IsFalse(Directory.Exists(At("games/Arcanum 2")));
        list = new(new("Choose", NewFolder: "Arcanum"), Home, At("empty"));
        Assert.AreEqual(At("empty/Arcanum"), list.Choose(list.Focus));
    }

    [TestMethod]
    public void A_folder_that_fits_begins_on_taking_it()
    {
        var list = new LauncherFolderList(new("Choose", Fits: folder => folder == At("games/Arcanum")), Home, At("games/Arcanum"));
        Assert.AreEqual("Use this folder", list.Rows[list.Focus].Text);
        list.Choose(2);
        Assert.IsTrue(list.Back());
        Assert.AreEqual("modules", list.Rows[list.Focus].Text, "coming up keeps the place");
        list.Back();
        Assert.IsNull(list.Choose(list.Focus));
        Assert.AreEqual(At("games/Arcanum"), list.Choose(list.Focus), "A twice opens it and takes it");
        var other = new LauncherFolderList(new("Choose", Fits: _ => throw new UnauthorizedAccessException()), Home, At("games"));
        Assert.AreEqual("Arcanum", other.Rows[other.Focus].Text, "a check that fails counts as no");
        var file = new LauncherFolderList(new("Choose", ".exe", Fits: _ => true), Home, At("games"));
        Assert.AreEqual("Arcanum", file.Rows[file.Focus].Text);
    }

    [TestMethod]
    public void A_very_full_folder_is_cut_and_says_so()
    {
        var names = Enumerable.Range(0, LauncherFolderList.MaxShown + 5).Select(at => $"f{at:0000}").ToArray();
        var list = new LauncherFolderList(new("Choose"), [], _root, _ => new(names, []));
        Assert.AreEqual(LauncherFolderList.MaxShown + 2, list.Rows.Count);
        Assert.AreEqual("This folder holds more than the list shows.", list.Remark);
    }

    [TestMethod]
    public void The_places_reach_every_drive_the_disks_and_the_home_folder()
    {
        string[] Paths(bool windows, bool mac, Func<IEnumerable<string>> drives, string there = "") => [.. LauncherFolderList.PlacesOf(windows, mac, _root, At("empty"), drives, path => path == there).Select(place => place.Path)];
        CollectionAssert.AreEqual(new[] { _root, At("empty"), @"C:\", @"D:\" }, Paths(true, false, () => [@"C:\", @"D:\"]));
        CollectionAssert.AreEqual(new[] { _root, At("empty"), "/Volumes" }, Paths(false, true, () => throw new InvalidOperationException()));
        CollectionAssert.AreEqual(new[] { _root, At("empty"), "/" }, Paths(false, false, () => throw new InvalidOperationException()));
        CollectionAssert.AreEqual(new[] { _root, At("empty"), "/run/media", "/" }, Paths(false, false, () => throw new InvalidOperationException(), "/run/media"), "the memory card of SteamOS");
        CollectionAssert.AreEqual(new[] { _root, At("empty") }, Paths(true, false, () => throw new IOException()));
    }

    [TestMethod]
    public void The_gaming_mode_is_known_by_what_it_tells_a_program()
    {
        static bool Says(string name, string value) => LauncherFolderList.GamingMode(asked => asked == name ? value : null);
        Assert.IsTrue(Says("XDG_CURRENT_DESKTOP", "gamescope"));
        Assert.IsTrue(Says("GAMESCOPE_WAYLAND_DISPLAY", "gamescope-0"));
        Assert.IsFalse(Says("XDG_CURRENT_DESKTOP", "KDE"));
        Assert.IsFalse(Says("PATH", "gamescope"));
    }
}
