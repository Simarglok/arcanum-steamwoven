using Arcanum.Data.Content;
using Arcanum.Presentation.Launcher;
using Arcanum.Session.Launcher;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Presentation.Tests.Launcher.LauncherKit;

namespace Arcanum.Presentation.Tests.Launcher;

/// <summary>The launcher's words and ways on SteamOS and other Linux systems. (ARC-DEV-7040)</summary>
[TestClass]
public sealed class LauncherLinuxTests
{
    private static LauncherState Linux(LauncherScreen screen) => State(screen) with { Linux = true };

    [TestMethod]
    public void Nothing_speaks_of_another_system()
    {
        var missing = Screen(none: true);
        missing.InstallToolMissing(GameFolderPlatformKind.Linux);
        var away = Screen(none: true);
        away.LookedAgain(new([]));
        foreach (var screen in new[] { Screen(), Screen(LauncherShowReason.FirstRun, LauncherSettings.Defaults), Screen(none: true), Screen(now: Broken("Arcanum")), missing, away })
            foreach (var hand in Enum.GetValues<LauncherHand>())
            {
                var state = Linux(screen) with { Hand = hand };
                foreach (var page in LauncherModel.Tabs)
                {
                    var view = LauncherModel.Page(page, state);
                    var words = view.Lines.SelectMany(line => new[] { line.Name, line.Help, line.Refused }.Concat(line.Choices.Select(choice => choice.Name + choice.Help)).Concat(line.Actions.Select(action => action.Text)))
                        .Concat(view.Sentences.SelectMany(sentence => new[] { sentence.Text, sentence.Help, sentence.Action?.Text ?? "" })).Append(view.Said);
                    // The folders of the test lie in the temporary folder of whatever system runs it.
                    foreach (var text in words.Select(text => text.Replace(At(""), "", StringComparison.Ordinal)))
                        foreach (var foreign in new[] { "brew", "Mac", "Cmd", "PATH", "registry", "Explorer", "Finder", "Steam console", ".app", @"C:\" })
                            Assert.IsFalse(text.Contains(foreign, StringComparison.Ordinal), $"{page}: {foreign} in: {text}");
                    Assert.IsFalse(view.Lines.Any(line => line.Opens == LauncherPage.Steam), "the steps with Steam's console are for the other systems");
                }
            }
    }

    [TestMethod]
    public void Without_the_game_Steam_s_own_install_is_named_with_a_look_again()
    {
        var page = LauncherModel.Page(LauncherPage.Play, Linux(Screen(none: true)));
        CollectionAssert.AreEqual(new[] { LauncherAsk.ChooseFolder, LauncherAsk.UnpackInstaller, LauncherAsk.LookAgain }, page.Sentences.Select(sentence => sentence.Action!.Command.Ask).ToArray());
        StringAssert.Contains(page.Sentences[2].Help, "memory card");
        Assert.AreEqual(LauncherAsk.LookAgain, Line(LauncherPage.Game, Linux(Screen()), LauncherLineId.SteamCopy).Actions.Single().Command.Ask);
    }

    [TestMethod]
    public void A_missing_innoextract_says_what_to_do()
    {
        var screen = Screen(none: true);
        screen.InstallToolMissing(GameFolderPlatformKind.Linux);
        StringAssert.Contains(screen.Notice, "Heroic");
        StringAssert.Contains(screen.Notice, ".local/bin");
        screen.InstallToolMissing(GameFolderPlatformKind.MacOS);
        StringAssert.Contains(screen.Notice, "brew install innoextract");
        screen.InstallToolMissing(GameFolderPlatformKind.Windows);
        StringAssert.Contains(screen.Notice, "PATH");
    }

    [TestMethod]
    public void A_look_again_takes_what_is_there_now_and_keeps_a_folder_that_can_be_played()
    {
        var screen = Screen(none: true);
        screen.LookedAgain(new([Broken("gone")]));
        Assert.IsNull(screen.Folder);
        StringAssert.Contains(LauncherModel.Page(LauncherPage.Play, Linux(screen)).Said, "was not found");
        screen.LookedAgain(new([Broken("gone"), Ready("Steam"), Ready("Heroic")]));
        Assert.IsTrue(screen.CanPlay);
        Assert.AreEqual((At("Steam"), 2), (screen.Folder!.Path, screen.Candidates.Count));
        StringAssert.Contains(screen.Notice, "the others are on the page Game");
        screen.UseCandidate(1);
        screen.LookedAgain(new([Ready("Steam")]));
        Assert.AreEqual(At("Heroic"), screen.Folder.Path, "the player's choice stays");
        screen.BeginInstall("a", "b");
        screen.LookedAgain(new([]));
        Assert.HasCount(1, screen.Candidates, "nothing changes during an installation");
    }

    [TestMethod]
    public void An_update_that_cannot_be_put_in_place_names_this_system_s_names()
    {
        var place = new LauncherUpdatePlace(LauncherUpdatePlaceStatus.Renamed, LauncherUpdateSystem.LinuxX64, "/home/deck/Games", "game");
        var build = Build with { Packages = [Build.Packages[0] with { System = LauncherUpdateSystem.LinuxX64 }] };
        LauncherUpdateScreen Looked(LauncherUpdatePlaceStatus status)
        {
            var update = new LauncherUpdateScreen(new(new string('b', 40), "2026-12-20") { Time = build.Time.AddDays(-9) }, place with { Status = status });
            update.Looked(new(LauncherUpdateStatus.Done, build));
            return update;
        }
        StringAssert.Contains(Looked(LauncherUpdatePlaceStatus.Renamed).Message, "Arcanum Steamwoven.x86_64");
        var full = Looked(LauncherUpdatePlaceStatus.Ready);
        full.Begin();
        full.Ended(LauncherUpdateStatus.CannotWrite);
        StringAssert.Contains(full.Message, "Games in your home folder");
    }
}
