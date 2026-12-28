using System.Text;
using Arcanum.Presentation;
using Arcanum.Session.Launcher;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>The words and buttons of the launcher's update line (ARC-DEV-6399).</summary>
[TestClass]
public sealed class LauncherUpdateScreenTests
{
    private static readonly LauncherUpdateManifest Build = LauncherUpdateManifest.Parse(Encoding.UTF8.GetBytes(
        $$"""{"schema":1,"tag":"nightly-2026-12-29","commit":"{{new string('a', 40)}}","date":"2026-12-28","time":"2026-12-28T10:00:00Z","packages":[{"system":"windows-x64","file":"a.zip","bytes":114000000,"sha256":"{{new string('0', 64)}}"}]}"""))!;
    private static readonly LauncherUpdatePlace Place = new(LauncherUpdatePlaceStatus.Ready, LauncherUpdateSystem.WindowsX64, @"C:\Games\Arcanum Steamwoven", "Arcanum Steamwoven.exe");

    private static ViewerBuildInfo Running(string time) => ViewerBuildInfo.FromMetadata(
        [new(ViewerBuildInfo.CommitKey, new string('b', 40)), new(ViewerBuildInfo.DateKey, time[..10]), new(ViewerBuildInfo.TimeKey, time)]);

    private static LauncherUpdateScreen Looked(string running = "2026-12-28T09:59:59Z", LauncherUpdatePlace? place = null, LauncherUpdateLook? look = null)
    {
        var screen = new LauncherUpdateScreen(Running(running), place ?? Place);
        screen.Looked(look ?? new(LauncherUpdateStatus.Done, Build));
        return screen;
    }

    [TestMethod]
    public void Look_OffersOnlyANewerBuild()
    {
        var offered = Looked();
        Assert.AreEqual((LauncherUpdateState.Offered, "New build of 2026-12-28, 114 MB", "Download and install", ""), (offered.State, offered.Line, offered.Action, offered.Message));
        var byHand = Looked("2026-12-28T10:00:01Z");
        Assert.AreEqual((LauncherUpdateState.UpToDate, "This is the newest build.", null), (byHand.State, byHand.Line, byHand.Action));
        Assert.IsFalse(byHand.Begin(), "a build made by hand gets no step back");
    }

    [TestMethod]
    public void Look_WithoutAnAnswerShowsNothing()
    {
        foreach (var look in new LauncherUpdateLook[] { new(LauncherUpdateStatus.NoAnswer), new(LauncherUpdateStatus.Broken, Detail: "x"), new(LauncherUpdateStatus.ForeignAddress), new(LauncherUpdateStatus.Done) })
        {
            var screen = Looked(look: look);
            Assert.AreEqual((LauncherUpdateState.Hidden, "", null, ""), (screen.State, screen.Line, screen.Action, screen.Message), look.Status.ToString());
        }
        Assert.AreEqual(LauncherUpdateState.Hidden, Looked(place: Place with { System = LauncherUpdateSystem.MacArm64 }).State, "no package of this system");
    }

    [TestMethod]
    public void Look_AfterTheRememberedBuildConfirmsReplacesOrLeavesIt()
    {
        var screen = Looked();
        screen.Looked(new(LauncherUpdateStatus.NoAnswer));
        Assert.AreEqual((LauncherUpdateState.Offered, Build), (screen.State, screen.Build), "without an answer the remembered offer stays");
        screen.Looked(new(LauncherUpdateStatus.Done, Build with { Date = "2026-12-29" }));
        StringAssert.Contains(screen.Line, "2026-12-29");
        screen.Looked(new(LauncherUpdateStatus.Done));
        Assert.AreEqual((LauncherUpdateState.Hidden, null), (screen.State, screen.Build), "withdrawn");
        var blocked = Looked(place: Place with { Status = LauncherUpdatePlaceStatus.Renamed, Program = "Game.exe" });
        blocked.Looked(new(LauncherUpdateStatus.Done, Build with { Time = Build.Time.AddDays(-1) }));
        Assert.AreEqual((LauncherUpdateState.UpToDate, ""), (blocked.State, blocked.Message), "the explanation goes with the build it spoke of");
    }

    [TestMethod]
    public void Look_TheHiddenCopyOfMacOSGetsAnExplanationInsteadOfTheButton()
    {
        var mac = Build with { Packages = [Build.Packages[0] with { System = LauncherUpdateSystem.MacArm64 }] };
        var screen = Looked(place: new(LauncherUpdatePlaceStatus.Translocated, LauncherUpdateSystem.MacArm64, "/x", "y.app"), look: new(LauncherUpdateStatus.Done, mac));
        Assert.AreEqual((LauncherUpdateState.Blocked, null, true, true), (screen.State, screen.Action, screen.OffersPage, screen.MessageIsProblem));
        StringAssert.Contains(screen.Message, "Applications");
        Assert.IsFalse(screen.Begin());
        var renamed = Looked(place: Place with { Status = LauncherUpdatePlaceStatus.Renamed, Program = "Game.exe" });
        Assert.AreEqual((LauncherUpdateState.Blocked, null), (renamed.State, renamed.Action));
        StringAssert.Contains(renamed.Message, "Game.exe");
    }

    [TestMethod]
    public void Download_ShowsItsProgressAndEndsInTheRestart()
    {
        var screen = Looked();
        Assert.IsTrue(screen.Begin());
        Assert.IsFalse(screen.Begin(), "one at a time");
        screen.Downloaded(57_000_000);
        Assert.AreEqual(("Downloading: 57 of 114 MB", 0.5, "Cancel"), (screen.Line, screen.Progress, screen.Action));
        screen.Looked(new(LauncherUpdateStatus.Done));
        Assert.AreEqual(LauncherUpdateState.Downloading, screen.State, "a late look does not take the download away");
        screen.Unpacking();
        Assert.AreEqual((1.0, "Cancel"), (screen.Progress, screen.Action));
        screen.Ended(LauncherUpdateStatus.Done);
        Assert.AreEqual((LauncherUpdateState.Ready, "Restart now", null), (screen.State, screen.Action, screen.Progress));
        screen.TurnedOff();
        Assert.AreEqual(LauncherUpdateState.Ready, screen.State);
        screen.Restarting();
        Assert.IsNull(screen.Action);
        screen.RestartFailed();
        Assert.AreEqual((LauncherUpdateState.Failed, "Try again", true), (screen.State, screen.Action, screen.OffersPage));
    }

    [TestMethod]
    public void Download_EveryFailureSaysThatNothingChangedAndCancelOffersItAgain()
    {
        foreach (var status in Enum.GetValues<LauncherUpdateStatus>().Where(status => status is not (LauncherUpdateStatus.Done or LauncherUpdateStatus.Cancelled)))
        {
            var screen = Looked();
            screen.Begin();
            screen.Ended(status);
            Assert.AreEqual((LauncherUpdateState.Failed, true), (screen.State, screen.MessageIsProblem), status.ToString());
            StringAssert.Contains(screen.Message, "Nothing was changed.");
            Assert.IsTrue(screen.Begin(), "it can be tried again");
            Assert.AreEqual("", screen.Message);
        }
        var cancelled = Looked();
        cancelled.Begin();
        cancelled.Ended(LauncherUpdateStatus.Cancelled);
        Assert.AreEqual((LauncherUpdateState.Offered, ""), (cancelled.State, cancelled.Message));
        cancelled.TurnedOff();
        Assert.AreEqual((LauncherUpdateState.Hidden, ""), (cancelled.State, cancelled.Line));
    }

    [TestMethod]
    public void LastExchange_IsTold()
    {
        var screen = new LauncherUpdateScreen(ViewerBuildInfo.Source, Place);
        screen.LastExchange(new(true, "updated"));
        Assert.IsFalse(screen.MessageIsProblem);
        StringAssert.Contains(screen.Message, LauncherUpdateExchange.PreviousName);
        screen.LastExchange(new(false, "failed:previous build"));
        StringAssert.Contains(screen.Message, "the old build was kept");
        screen.LastExchange(new(false, "failed:x, and the old build could not be put back; it lies in /g/" + LauncherUpdateExchange.PreviousName));
        StringAssert.Contains(screen.Message, "move them back");
    }

    [TestMethod]
    public void RunningBuild_ReadsItsTime()
    {
        Assert.AreEqual(new DateTimeOffset(2026, 12, 28, 10, 0, 1, TimeSpan.Zero), Running("2026-12-28T10:00:01Z").Time);
        Assert.IsNull(ViewerBuildInfo.FromMetadata([new(ViewerBuildInfo.CommitKey, new string('b', 40)), new(ViewerBuildInfo.TimeKey, "today")]).Time);
        Assert.AreEqual(LauncherUpdateState.UpToDate, NoTime().State, "without its time nothing is offered");
        static LauncherUpdateScreen NoTime()
        {
            var screen = new LauncherUpdateScreen(new(new string('b', 40), "2026-12-01"), Place);
            screen.Looked(new(LauncherUpdateStatus.Done, Build));
            return screen;
        }
    }
}
