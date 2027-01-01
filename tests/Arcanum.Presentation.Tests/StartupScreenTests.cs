using Arcanum.Presentation.Movies;

namespace Arcanum.Presentation.Tests;

[TestClass]
public sealed class StartupScreenTests
{
    private static int FramesUntilReleased(StartupMenuHold hold, Func<int, StartupMenuState> menu, double milliseconds = 16)
    {
        for (var frame = 1; frame <= 10_000; frame++) if (hold.Frame(menu(frame), milliseconds)) return frame;
        return -1;
    }

    [TestMethod]
    public void The_picture_goes_when_the_menu_under_it_was_drawn_whole()
    {
        Assert.AreEqual(StartupMenuHold.WholeCalls, FramesUntilReleased(new(), _ => StartupMenuState.Whole));
        // The first draw asks for pictures that are made elsewhere: the count begins again when they are there.
        Assert.AreEqual(50 + StartupMenuHold.WholeCalls, FramesUntilReleased(new(), frame => frame is > 1 and <= 50 ? StartupMenuState.Unfinished : StartupMenuState.Whole));
    }

    [TestMethod]
    public void The_picture_waits_as_long_as_something_loads()
    {
        Assert.AreEqual(-1, FramesUntilReleased(new(), _ => StartupMenuState.Loading, 1000));
        Assert.AreEqual(9_000 + StartupMenuHold.WholeCalls, FramesUntilReleased(new(), frame => frame <= 9_000 ? StartupMenuState.Loading : StartupMenuState.Whole, 1000));
    }

    [TestMethod]
    public void A_start_without_a_menu_and_a_picture_never_ready_do_not_hold_the_player()
    {
        Assert.AreEqual(1, FramesUntilReleased(new(), _ => StartupMenuState.None));
        Assert.AreEqual((int)(StartupMenuHold.UnfinishedLimitMilliseconds / 100), FramesUntilReleased(new(), _ => StartupMenuState.Unfinished, 100));
    }

    [TestMethod]
    public void A_released_picture_stays_released_until_the_next_start()
    {
        var hold = new StartupMenuHold();
        FramesUntilReleased(hold, _ => StartupMenuState.Whole);
        Assert.IsTrue(hold.Frame(StartupMenuState.Loading, 16));
        hold.Reset();
        Assert.IsFalse(hold.Frame(StartupMenuState.Loading, 16));
    }

    [TestMethod]
    public void A_menu_drawn_whole_under_the_last_movie_needs_no_picture_after_it()
    {
        var hold = new StartupMenuHold();
        for (var i = 0; i < StartupMenuHold.WholeCalls; i++) hold.Watch(StartupMenuState.Whole);
        Assert.IsFalse(hold.Released);
        Assert.IsFalse(hold.Frame(StartupMenuState.Unfinished, 16), "work began under the movie");
        for (var i = 0; i < StartupMenuHold.WholeCalls; i++) hold.Watch(StartupMenuState.Whole);
        Assert.IsTrue(hold.Frame(StartupMenuState.Whole, 16));
    }

    [TestMethod]
    public void The_log_names_each_step_with_its_time_and_the_screen()
    {
        var (now, lines) = (100.0, new List<string>());
        var times = new StartupTimes(() => now, lines.Add);
        times.Step("before the start", "black");
        times.Begin();
        now = 350; times.Step("world", "picture");
        times.Frame("picture");
        now = 600; times.Frame("picture");
        now = 1500; times.Frame("picture");
        now = 1550; times.Shown("menu shown", "menu");
        times.Shown("menu shown", "menu");
        CollectionAssert.AreEqual(new[]
        {
            "start-up begins at=100", "start-up step=world ms=250 at=350 screen=picture", "start-up long frame ms=900 at=1500 screen=picture", "start-up step=menu shown ms=1200 at=1550 screen=menu",
        }, lines);
        for (var i = 0; i < StartupTimes.FramesAfter; i++) times.Frame("menu");
        Assert.IsFalse(times.Running);
        now = 9000; times.Frame("menu");
        Assert.AreEqual(4, lines.Count);
    }
}
