using Arcanum.Presentation.Hud;
using Arcanum.World;

namespace Arcanum.Presentation.Tests;

/// <summary>The bars' names and the pane's change come when the pointer has rested 36 ms (R6445-5, R6452-1).</summary>
[TestClass]
public sealed class PointerRestTests
{
    [TestMethod]
    public void A_rest_is_told_once_36_ms_after_the_last_move()
    {
        var rest = new PointerRest();
        Assert.IsNull(rest.Take(1000), "no move yet");
        Assert.IsNull(rest.MovedAt);
        rest.Move(1000, 5, 7);
        Assert.IsNull(rest.Take(1035));
        rest.Move(1035, 6, 8);
        Assert.AreEqual(1035, rest.MovedAt);
        Assert.IsNull(rest.Take(1070), "the move began the wait again");
        Assert.AreEqual((6, 8), rest.Take(1071));
        Assert.IsNull(rest.Take(2000), "told once");
        Assert.IsNull(rest.MovedAt, "no rest is waited for any more");
        rest.Move(3000, 1, 2);
        Assert.IsNull(rest.Take(3500), "the poll that finds the move tells no rest, however late it comes");
        Assert.AreEqual((1, 2), rest.Take(3501), "a late frame tells it all the same");
        rest.Move(4000, 1, 2); rest.Reset();
        Assert.IsNull(rest.Take(5000)); Assert.IsNull(rest.Take(5001));
    }

    [TestMethod]
    public void A_pointer_that_moves_in_every_frame_never_rests_however_slow_the_frames_are()
    {
        var rest = new PointerRest();
        long now = 0;
        for (var frame = 0; frame < 20; frame++)
        {
            rest.Move(now, frame, 0);
            now += 3 * PointerRest.RestMilliseconds;
            Assert.IsNull(rest.Take(now), $"frame {frame}");
            now += 16;
        }
        Assert.AreEqual((19, 0), rest.Take(now), "the first frame without a move tells the rest");
    }

    [TestMethod]
    public void A_pointer_crossing_the_bar_writes_no_name_and_leaves_the_pane_its_window()
    {
        var rest = new PointerRest();
        var bar = new AreaGameBar();
        var log = new AreaMessageLog();
        var names = new List<int>();
        void Poll(long now)
        {
            if (rest.Take(now) is not { } at) return;
            if (bar.HoverMessage is { } message) { names.Add(message); log.Post(AreaMessageEntry.Text(AreaMessageKind.Hover, "name"), now); }
            log.PointerRested(at.X, at.Y, paneButtonDown: true);
        }
        log.EnterPane();
        rest.Move(0, 60, 10); bar.Enter(AreaBarButton.Logbook); Poll(16);
        rest.Move(16, 90, 10); bar.Exit(AreaBarButton.Logbook); bar.Enter(AreaBarButton.Map); Poll(32);
        Assert.AreEqual(0, names.Count); Assert.IsTrue(log.PaneMode, "above the strip, not at rest yet");
        Poll(52);
        CollectionAssert.AreEqual(new[] { 1007 }, names);
        Assert.IsFalse(log.PaneMode, "the rest gave the window to the log"); Assert.IsNull(log.Shown, "the name came before that and was dropped");
        rest.Move(100, 91, 10); Poll(116); Poll(136);
        Assert.AreEqual("name", log.Shown?.Title, "the next rest writes it");
    }
}
