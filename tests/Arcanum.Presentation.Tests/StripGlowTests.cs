using Arcanum.Presentation.Hud;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>The smooth level and the light of the bottom strip's columns and lamps. (ARC-UI-5807)</summary>
[TestClass]
public sealed class StripGlowTests
{
    [TestMethod]
    public void A_level_goes_to_its_value_in_the_same_time_however_far_it_is_and_ends_exactly_there()
    {
        foreach (var target in new double[] { 87, 1, 0 })
        {
            var glide = new LevelGlide();
            glide.To(88, atOnce: true);
            glide.To(target, atOnce: false);
            var last = glide.Shown;
            Assert.AreEqual(88, last, "the way starts at the level shown");
            for (var step = 0; step < 9; step++)
            {
                glide.Step(LevelGlide.Seconds / 10);
                Assert.IsTrue(glide.Moving && glide.Shown < last && glide.Shown > target, $"on the way to {target}: {glide.Shown}");
                last = glide.Shown;
            }
            glide.Step(LevelGlide.Seconds / 5);
            Assert.AreEqual((target, target, false), (glide.Shown, glide.Target, glide.Moving));
        }
    }

    [TestMethod]
    public void A_level_that_must_stand_at_once_has_no_way_and_a_new_value_starts_from_the_level_shown()
    {
        var glide = new LevelGlide();
        glide.To(40, atOnce: false);
        glide.Step(LevelGlide.Seconds / 2);
        var shown = glide.Shown;
        glide.To(40, atOnce: false);
        glide.Step(0);
        Assert.AreEqual(shown, glide.Shown, 1e-9, "the same value again does not start anew");
        glide.To(10, atOnce: false);
        Assert.AreEqual(shown, glide.Shown, 1e-9);
        glide.To(10, atOnce: true);
        Assert.AreEqual((10d, false), (glide.Shown, glide.Moving));
        glide.To(20, atOnce: false);
        glide.Step(double.NaN);
        Assert.AreEqual((20d, false), (glide.Shown, glide.Moving), "a bad time ends the way");
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => glide.To(double.NaN, atOnce: false));
    }

    [TestMethod]
    public void An_empty_column_has_no_light_and_the_light_follows_the_level_and_ends()
    {
        var gauge = AreaGameBarLayout.HealthGauge;
        Assert.IsNull(StripGlowRules.Liquid(gauge, 0));
        Assert.IsNull(StripGlowRules.Liquid(gauge, double.NaN));
        Assert.AreEqual((14f, 31f, 42f, 119f), StripGlowRules.Liquid(gauge, 88));
        Assert.AreEqual((14f, 97f, 42f, 119f), StripGlowRules.Liquid(gauge, 22));
        float At(float across, float along, double level) => StripGlowRules.Liquid(gauge, level) is { } lit ? StripGlowRules.Light(across, along, lit.Top, lit.Bottom, StripGlowRules.ColumnSoft, StripGlowRules.ColumnReach) : 0;
        Assert.AreEqual(0, At(0, 118, 0));
        Assert.IsTrue(At(2, 117, 2) < At(2, 117, 10) && At(2, 117, 10) < At(2, 117, 60), "more liquid, more light");
        Assert.IsTrue(At(1, 80, 88) > At(5, 80, 88) && At(5, 80, 88) > At(15, 80, 88), "it fades away from the glass");
        Assert.IsTrue(At(0, 80, 88) is > .9f and <= 1);
        Assert.AreEqual(0, At(StripGlowRules.ColumnReach, 80, 88));
        Assert.AreEqual(0, At(0, 119 + StripGlowRules.ColumnReach, 88));
    }

    [TestMethod]
    public void Each_tube_stands_inside_its_section_and_the_strengths_rise()
    {
        Assert.HasCount(10, StripGlowRules.Tubes);
        for (var i = 0; i < 10; i++)
        {
            var (left, right) = StripGlowRules.Tubes[i];
            var x = AreaExperienceStripLayout.Rows[i].X;
            Assert.IsTrue(left > x && right > left && right < x + 40, $"tube {i}: {left}..{right} in the section at {x}");
        }
        Assert.IsTrue(StripGlowRules.Gain(StripGlowStrength.Weak) < StripGlowRules.Gain(StripGlowStrength.Medium) && StripGlowRules.Gain(StripGlowStrength.Medium) < StripGlowRules.Gain(StripGlowStrength.Strong));
    }
}
