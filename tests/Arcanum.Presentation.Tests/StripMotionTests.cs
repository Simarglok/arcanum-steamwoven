using Arcanum.Presentation.Hud;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>The movement of the bottom strip and the way of the experience line. (ARC-UI-6780)</summary>
[TestClass]
public sealed class StripMotionTests
{
    [TestMethod]
    public void A_column_boils_from_a_half_down_without_a_jump_and_the_most_from_a_tenth()
    {
        foreach (var calm in new[] { 0.5, 0.75, 1, 0, -1, double.NaN }) Assert.AreEqual(0, StripMotionRules.Boil(calm), $"{calm}");
        foreach (var most in new[] { 0.1, 0.05, 0.001 }) Assert.AreEqual(1, StripMotionRules.Boil(most), 1e-9, $"{most}");
        for (var share = 0.499; share > 0.1; share -= 0.001)
        {
            var (now, next) = (StripMotionRules.Boil(share), StripMotionRules.Boil(share - 0.001));
            Assert.IsTrue(next >= now && next - now < 0.005, $"at {share}: {now} to {next}");
        }
    }

    [TestMethod]
    public void The_same_time_gives_the_same_movement_it_comes_back_after_the_loop_and_stays_in_its_bounds()
    {
        for (var time = 0.0; time < StripMotionRules.Loop; time += 0.05)
        {
            for (var column = 0; column < 2; column++)
            {
                double Light(double at) => StripMotionRules.ColumnLight(at, column, 1, 150, 150);
                Assert.AreEqual(Light(time), Light(time + 40 * StripMotionRules.Loop), 1e-6);
                Assert.IsTrue(Light(time) is >= 0.17 and <= 2.25);
                Assert.AreEqual(1, StripMotionRules.ColumnLight(time, column, 1, 0, 0), "strength Off is the still light");
            }
            for (var lamp = 0; lamp < 10; lamp++)
            {
                Assert.AreEqual(StripMotionRules.Lamp(time, lamp, 100), StripMotionRules.Lamp(time + StripMotionRules.Loop, lamp, 100), 1e-6);
                Assert.IsTrue(StripMotionRules.Lamp(time, lamp, 100) is > 0.7 and < 1.12, $"lamp {lamp} at {time}: a faint flicker");
                Assert.AreEqual(1, StripMotionRules.Lamp(time, lamp, 0));
            }
        }
        Assert.AreEqual(0, StripMotionRules.Place(double.NaN));
    }

    [TestMethod]
    public void A_new_lamp_blinks_goes_dark_between_and_burns_steadily_within_two_seconds()
    {
        Assert.AreEqual(0, StripMotionRules.Strike(-0.1, 100));
        Assert.IsTrue(StripMotionRules.Strike(0.5, 100) > 0.9 && StripMotionRules.Strike(0.45, 100) < 0.05, "dark between two blinks");
        Assert.AreEqual(1, StripMotionRules.Strike(2 - StripMotionRules.StrikeSpread, 100), "the last of several is steady in time too");
        Assert.AreEqual(1, StripMotionRules.Strike(StripMotionRules.StrikeSeconds, 100));
        Assert.AreEqual(1, StripMotionRules.Strike(StripMotionRules.StrikeSeconds - 1e-4, 100), 0.01, "it settles without a jump");
        Assert.AreEqual(1, StripMotionRules.Strike(double.PositiveInfinity, 100));
        for (var age = LevelGlide.Seconds; age < 2; age += 0.01) Assert.AreEqual(1, StripMotionRules.Strike(age, 0), "Off only fades in");
    }

    private static List<(double Line, int Lamps)> Way(StripLineRun run, double seconds, double step = 0.02)
    {
        var way = new List<(double, int)>();
        for (var time = 0.0; time < seconds; time += step) { run.Step(step); way.Add((run.Line, run.Lamps)); }
        return way;
    }

    [TestMethod]
    public void The_line_grows_to_its_place_in_a_section_and_never_jumps()
    {
        var run = new StripLineRun();
        run.To(100, atOnce: false);
        Assert.AreEqual((10d, 1, false), (run.Line, run.Lamps, run.Moving), "a first value stands at once");
        run.To(160, atOnce: false);
        Assert.AreEqual(10d, run.Line);
        var last = 10d;
        foreach (var (line, lamps) in Way(run, StripLineRun.LongSeconds))
        {
            Assert.IsTrue(line >= last && line - last < 8 && lamps == 1, $"{last} to {line}");
            last = line;
        }
        Assert.AreEqual((76d, false), (run.Line, run.Moving));
        Assert.IsTrue(double.IsPositiveInfinity(run.Struck(0)), "no lamp blinks and nothing sparks at the end");
    }

    [TestMethod]
    [DataRow(223, 302, 3, 32)] // one lamp
    [DataRow(223, 560, 6, 16)] // several
    [DataRow(850, 120, 1, 32)] // a new level
    [DataRow(850, 0, 0, 0)]    // a new level and nothing over
    [DataRow(1000, 20, 0, 22)] // from a line that stands at its end
    public void A_gain_past_a_lamp_runs_once_to_the_end_then_once_from_the_left(int from, int to, int lamps, int line)
    {
        var run = new StripLineRun();
        run.To(from, atOnce: true);
        var before = run.Lamps;
        run.To(to, atOnce: false);
        var way = Way(run, 5);
        Assert.AreEqual(1, way.Zip(way.Skip(1)).Count(pair => pair.Second.Line < pair.First.Line), "one start from the left");
        Assert.IsTrue(way.Where(at => at.Lamps == before).Max(at => at.Line) > 95 && way.All(at => at.Lamps == before || at.Lamps == lamps), "the lamps change when the line is full");
        Assert.AreEqual((line, lamps, false), ((int)run.Line, run.Lamps, run.Moving));
    }

    [TestMethod]
    public void New_lamps_blink_from_left_to_right_and_those_that_burned_do_not()
    {
        var run = new StripLineRun();
        run.To(223, atOnce: true);
        run.To(700, atOnce: false);
        while (run.Lamps == 2) run.Step(0.01);
        Assert.IsTrue(double.IsPositiveInfinity(run.Struck(1)) && double.IsPositiveInfinity(run.Struck(7)));
        for (var lamp = 3; lamp < 7; lamp++) Assert.AreEqual(StripMotionRules.StrikeStep, run.Struck(lamp - 1) - run.Struck(lamp), 1e-9);
        run.Step(2);
        for (var lamp = 0; lamp < 7; lamp++) Assert.AreEqual(1, StripMotionRules.Strike(run.Struck(lamp), 100), "steady within two seconds");
    }

    [TestMethod]
    public void A_gain_on_the_way_goes_on_from_where_the_line_stands_and_another_game_stands_at_once()
    {
        var run = new StripLineRun();
        run.To(223, atOnce: true);
        run.To(302, atOnce: false);
        run.Step(0.3);
        var stood = run.Line;
        run.To(420, atOnce: false);
        Assert.AreEqual(stood, run.Line, "no jump");
        var way = Way(run, 5);
        Assert.IsTrue(way[0].Line >= stood && way.Zip(way.Skip(1)).Count(pair => pair.Second.Line < pair.First.Line) == 1, "still one run");
        Assert.AreEqual((62d, 4), (run.Line, run.Lamps));
        run.To(500, atOnce: false);
        run.Step(0.1);
        run.To(750, atOnce: true);
        Assert.AreEqual((25d, 8, false), (run.Line, run.Lamps, run.Moving));
        run.To(null, atOnce: false);
        Assert.AreEqual((0d, 0, false), (run.Line, run.Lamps, run.Moving));
    }
}
