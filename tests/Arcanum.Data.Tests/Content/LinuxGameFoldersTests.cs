using Arcanum.Data.Content;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Data.Tests.Content;

/// <summary>The game found on a synthetic SteamOS: Steam, Flatpak, a memory card, Heroic and Lutris. (ARC-DEV-7040)</summary>
[TestClass]
public sealed class LinuxGameFoldersTests
{
    private string _root = null!;

    [TestInitialize]
    public void Create() => Directory.CreateDirectory(_root = Path.Combine(Path.GetTempPath(), "arc-linux-folders-" + Guid.NewGuid().ToString("N")));

    [TestCleanup]
    public void Remove() => Directory.Delete(_root, recursive: true);

    private string At(params string[] parts) => Path.Combine([_root, .. parts]);
    private string Home(params string[] parts) => Path.Combine([_root, "home", "deck", .. parts]);

    private string[] Found() => [.. GameFolderLocator.Candidates(new(GameFolderPlatformKind.Linux, Home(), null, null, null, _ => null)).Select(candidate => candidate.Path)];

    /// <summary>Steam's list as it writes it, with the apps of a library that are of no interest.</summary>
    private static void Libraries(string steam, params string[] libraries)
    {
        Directory.CreateDirectory(Path.Combine(steam, "steamapps"));
        File.WriteAllText(Path.Combine(steam, "steamapps", "libraryfolders.vdf"), "\"libraryfolders\"\n{\n" + string.Concat(libraries.Select((library, at) =>
            $"\t\"{at}\"\n\t{{\n\t\t\"path\"\t\t\"{library.Replace("\\", "\\\\", StringComparison.Ordinal)}\"\n\t\t\"apps\"\n\t\t{{\n\t\t\t\"500810\"\t\t\"1199679598\"\n\t\t}}\n\t}}\n")) + "}\n");
    }

    [TestMethod]
    public void Steam_is_found_in_the_home_folder_on_a_memory_card_and_in_flatpak()
    {
        var (steam, flatpak, card) = (Home(".local", "share", "Steam"), Home(".var", "app", "com.valvesoftware.Steam", ".local", "share", "Steam"), At("run", "media", "deck", "CARD"));
        Assert.IsEmpty(Found(), "no home folder yet");
        var onCard = GameFolderLocatorTests.Game(Path.Combine(card, "steamapps", "common", "Arcanum"), gog: false);
        Libraries(steam, steam, card, At("run", "media", "deck", "not in the slot"), "//server/share", "relative");
        CollectionAssert.AreEqual(new[] { onCard }, Found());
        var own = GameFolderLocatorTests.Game(Path.Combine(steam, "steamapps", "common", "Arcanum"), gog: false);
        // The depot's own subfolder, and the older place of Flatpak's Steam.
        var sandboxed = GameFolderLocatorTests.Game(Path.Combine(flatpak, "steamapps", "common", "Arcanum", "Arcanum"), gog: false);
        CollectionAssert.AreEqual(new[] { own, onCard, sandboxed }, Found());
        var detected = GameFolderLocator.Detect(new(GameFolderPlatformKind.Linux, Home(), null, null, null, _ => null));
        Assert.AreEqual((own, GameFolderOrigin.DefaultFolder), (detected.Found!.Path, detected.Found.Origin));
    }

    [TestMethod]
    public void Names_in_other_letters_are_found_and_one_library_by_two_links_counts_once()
    {
        if (OperatingSystem.IsWindows()) return; // creating a link needs a privilege there
        var (steam, disk) = (Home(".local", "share", "Steam"), At("disk"));
        var game = Path.Combine(disk, "SteamApps", "Common", "ARCANUM");
        foreach (var name in new[] { "TIG.DAT", "ARCANUM1.DAT", "Arcanum2.dat", "MODULES/ARCANUM.DAT" })
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(game, name))!);
            File.WriteAllBytes(Path.Combine(game, name), [1]);
        }
        Directory.CreateSymbolicLink(At("the same disk"), disk);
        Libraries(steam, disk, At("the same disk"));
        Directory.CreateDirectory(Home(".steam"));
        Directory.CreateSymbolicLink(Home(".steam", "steam"), steam);
        Directory.CreateSymbolicLink(Home(".steam", "root"), Path.Combine("..", ".local", "share", "Steam"));
        var found = Found();
        Assert.HasCount(1, found, string.Join("; ", found));
        Assert.IsTrue(string.Equals(game, found[0], StringComparison.OrdinalIgnoreCase), found[0]);
        Assert.AreEqual(GameFolderStatus.Ready, GameFolderLocator.Check(found[0]).Status);
        // Links that lead round in a circle end the walk, not the start.
        Directory.CreateSymbolicLink(At("round"), At("about"));
        Directory.CreateSymbolicLink(At("about"), At("round"));
        Libraries(steam, At("round"), disk);
        Assert.HasCount(1, Found());
    }

    [TestMethod]
    public void Heroic_and_Lutris_have_the_copy_from_gog()
    {
        var card = GameFolderLocatorTests.Game(At("card", "My games", "Arcanum"));
        var list = Home(".var", "app", "com.heroicgameslauncher.hgl", "config", "heroic", "gog_store", "installed.json");
        Directory.CreateDirectory(Path.GetDirectoryName(list)!);
        void Installed(string path) => File.WriteAllText(list, System.Text.Json.JsonSerializer.Serialize(new { installed = new object[]
            { new { appName = "1", install_path = At("other") }, 7, new { appName = GameFolderLocator.GogProductId, platform = "windows", install_path = path } } }));
        Installed(card);
        var heroic = GameFolderLocatorTests.Game(Home("Games", "Heroic", "Arcanum"));
        var lutris = GameFolderLocatorTests.Game(Home("Games", "arcanum-of-steamworks-and-magick-obscura", "drive_c", "GOG Games", "Arcanum"));
        var gog = GameFolderLocatorTests.Game(Home("Games", "gog", "arcanum", "drive_c", "GOG Games", "Arcanum"));
        Directory.CreateDirectory(Home("Games", "Other"));
        CollectionAssert.AreEqual(new[] { card, heroic, lutris, gog }, Found());
        Installed(heroic);
        CollectionAssert.AreEqual(new[] { heroic, lutris, gog }, Found(), "once, though the list and the folder both name it");
        foreach (var odd in new[] { "", "[]", "{\"installed\":{}}", "{\"installed\":[{\"appName\":\"1207658829\",\"install_path\":\"../up\"}]}", "{\"installed\":[{\"appName\":\"1207658829\",\"install_path\":\"\\ud800\"}]}", "{\"installed\":" })
        {
            File.WriteAllText(list, odd);
            CollectionAssert.AreEqual(new[] { heroic, lutris, gog }, Found(), odd);
        }
    }

    [TestMethod]
    public void Without_a_home_folder_nothing_is_looked_at()
    {
        foreach (var home in new[] { null, "", "relative" })
            Assert.IsEmpty(GameFolderLocator.Candidates(new(GameFolderPlatformKind.Linux, home, null, null, null, _ => null)));
    }
}
