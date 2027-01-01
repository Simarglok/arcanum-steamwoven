using Arcanum.Presentation.Hud;
using Arcanum.Presentation.Pad;

namespace Arcanum.Presentation.Tests.Pad;

[TestClass]
public sealed class PadStripRunTests
{
    private static PadStripRun At(int level, int progress)
    {
        var run = new PadStripRun();
        run.To(level, level * 1000 + progress, progress, afresh: true, still: false);
        return run;
    }

    private static void Gain(PadStripRun run, int level, int progress, bool still = false) => run.To(level, level * 1000 + progress, progress, afresh: false, still);

    private static (double Seconds, List<(double Line, int Lamps)> Way) Runs(PadStripRun run, double step = .005)
    {
        var (seconds, way) = (0d, new List<(double, int)>());
        for (; run.Growing && seconds < 9; seconds += step) { run.Step(step); way.Add((run.Line, run.Lamps)); }
        return (seconds, way);
    }

    private static int Starts(List<(double Line, int Lamps)> way) => way.Zip(way.Skip(1)).Count(pair => pair.Second.Line < pair.First.Line);

    [TestMethod]
    [DataRow(223, 260, 0)]
    [DataRow(223, 302, 1)]
    [DataRow(223, 400, 2)]
    [DataRow(100, 560, 5)]
    public void Each_lamp_that_is_won_has_a_run_of_its_own(int from, int to, int won)
    {
        var run = At(3, from);
        var before = run.Lamps;
        Gain(run, 3, to);
        var (seconds, way) = Runs(run);
        var (lamps, rest) = AreaExperienceStripLayout.Split(to);
        Assert.AreEqual((won, lamps, (double)rest, won), (Starts(way), run.Lamps, run.Line, run.Lamps - before));
        Assert.IsTrue(seconds <= (won < 2 ? 2 * StripLineRun.LongSeconds : PadStripRun.Longest) + .02, $"{seconds} seconds");
        for (var lamp = before; lamp < lamps; lamp++) Assert.IsTrue(double.IsFinite(run.Struck(lamp)) && (lamp == before || run.Struck(lamp) < run.Struck(lamp - 1)), "they light one after another");
        Assert.IsTrue(before == 0 || double.IsPositiveInfinity(run.Struck(before - 1)), "one that burned does not blink");
        Assert.IsEmpty(run.Tells);
    }

    [TestMethod]
    public void After_the_tenth_lamp_one_more_run_brings_the_level()
    {
        var run = At(13, 950);
        Assert.AreEqual(10, run.Lamps);
        Gain(run, 14, 30);
        run.Step(.1);
        Assert.IsEmpty(run.Tells, "it is told when the line is full");
        var (_, way) = Runs(run);
        Assert.AreEqual((1, 0), (Starts(way), run.Lamps));
        CollectionAssert.AreEqual(new[] { "New level: 14" }, run.Tells.ToArray());
        run.Step(PadStripRun.TellSeconds);
        Assert.IsEmpty(run.Tells);
    }

    [TestMethod]
    public void A_gain_of_more_lamps_than_the_time_holds_shows_the_last_run_and_its_sum()
    {
        var run = At(3, 100);
        Gain(run, 4, 300);
        Assert.AreEqual((2, 0d), (run.Lamps, run.Line));
        CollectionAssert.AreEqual(new[] { "New level: 4", "Experience +1200" }, run.Tells.ToArray());
        var (seconds, way) = Runs(run);
        Assert.IsTrue(Starts(way) == 1 && seconds <= PadStripRun.Longest + .02 && run.Lamps == 3, $"{seconds} seconds, {run.Lamps} lamps");
    }

    [TestMethod]
    public void The_sum_that_is_told_stays_when_a_small_gain_follows()
    {
        var run = At(3, 100);
        Gain(run, 4, 300);
        run.Step(1.3);
        Gain(run, 4, 301);
        CollectionAssert.Contains(run.Tells.ToArray(), "Experience +1200");
        run.Step(PadStripRun.TellSeconds - 1.3);
        Assert.IsFalse(run.Tells.Any(told => told.StartsWith("Experience", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void Another_game_a_loss_and_a_strip_that_does_not_move_stand_at_once()
    {
        var run = At(3, 100);
        Gain(run, 5, 500, still: true);
        Assert.AreEqual((5, false), (run.Lamps, run.Moving));
        CollectionAssert.AreEqual(new[] { "New level: 5" }, run.Tells.ToArray());
        run.To(2, 2100, 100, afresh: true, still: false);
        Assert.AreEqual((1, 10d, false, 0), (run.Lamps, run.Line, run.Moving, run.Tells.Count));
        Gain(run, 2, 700);
        Gain(run, 2, 50);
        Assert.AreEqual((0, 55d, false), (run.Lamps, run.Line, run.Moving));
        run.To(2, 2050, null, afresh: false, still: false);
        Assert.AreEqual((0, 0d, false), (run.Lamps, run.Line, run.Moving));
    }

    [TestMethod]
    public void A_gain_on_the_way_goes_on_and_one_long_frame_ends_at_the_same_value()
    {
        var run = At(3, 223);
        Gain(run, 3, 302);
        run.Step(.3);
        var line = run.Line;
        Gain(run, 3, 480);
        Assert.AreEqual(line, run.Line);
        run.Step(60);
        run.Step(double.NaN); run.Step(-1);
        var (lamps, rest) = AreaExperienceStripLayout.Split(480);
        Assert.AreEqual((lamps, (double)rest, false), (run.Lamps, run.Line, run.Moving));
    }
}
