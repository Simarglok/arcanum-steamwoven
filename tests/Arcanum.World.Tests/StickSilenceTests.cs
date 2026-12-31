using GamepadLab.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>The gamepad's stick after an order of the player: silent until it was let go and pushed again, or is turned.</summary>
[TestClass]
public sealed class StickSilenceTests
{
    private static Vec2 At(double degrees, double tilt) => new(tilt * Math.Cos(degrees * Math.PI / 180), tilt * Math.Sin(degrees * Math.PI / 180));

    private static bool Hears(StickSilence stick, double degrees, double tilt) => stick.Heard(At(degrees, tilt), tilt) != default;

    private static StickSilence Ordered(double degrees = 20, double tilt = 1)
    {
        var stick = new StickSilence();
        Assert.IsTrue(Hears(stick, degrees, tilt));
        stick.Order(steers: true);
        Assert.IsTrue(stick.Silent);
        return stick;
    }

    [TestMethod]
    public void A_stick_that_rests_at_the_order_is_heard_at_its_next_push()
    {
        var stick = new StickSilence();
        stick.Heard(default, 0);
        stick.Order(steers: true);
        Assert.IsFalse(stick.Silent);
        Assert.IsTrue(Hears(stick, 0, .01), "a light push walks him as ever");
    }

    [TestMethod]
    public void A_held_stick_is_silent_through_a_shake_of_the_thumb_and_is_heard_after_a_turn_of_a_whole_direction()
    {
        var stick = Ordered();
        foreach (var degrees in new double[] { 20, 60, -20, 64, -24 }) Assert.IsFalse(Hears(stick, degrees, 1), $"{degrees}");
        Assert.IsTrue(Hears(stick, 65, 1));
        Assert.IsTrue(Hears(stick, 20, 1), "and goes on being heard");
    }

    [TestMethod]
    public void On_its_way_back_to_the_middle_its_angle_says_nothing()
    {
        var stick = Ordered();
        foreach (var (degrees, tilt) in new[] { (30.0, .8), (80, .49), (170, .1), (200, .3) }) Assert.IsFalse(Hears(stick, degrees, tilt), $"{degrees} {tilt}");
        Assert.IsFalse(Hears(stick, 0, 0));
        foreach (var degrees in new double[] { 200, 10, 120 }) Assert.IsFalse(Hears(stick, degrees, .19), "it swings past the middle and trembles there");
        Assert.IsTrue(Hears(stick, 20, .2), "a new push in the old direction");
        Assert.IsTrue(Hears(stick, 20, .05), "and then a light one too");
    }

    [TestMethod]
    public void A_second_order_counts_from_where_the_stick_is()
    {
        var stick = Ordered();
        Assert.IsFalse(Hears(stick, 60, 1));
        stick.Order(steers: false);
        Assert.IsFalse(Hears(stick, 100, 1));
        Assert.IsTrue(Hears(stick, 105, 1));
    }

    [TestMethod]
    public void Under_a_window_nothing_wakes_it_but_letting_it_go_counts()
    {
        var stick = Ordered();
        stick.Seen(At(200, 1));
        Assert.IsFalse(Hears(stick, 20, 1), "after the window it is still the same push");
        stick.Seen(default);
        Assert.IsTrue(stick.Silent);
        Assert.IsTrue(Hears(stick, 20, 1), "let go under the window and pushed again");
    }

    [TestMethod]
    public void An_order_given_in_a_window_silences_the_stick_that_is_pushed_there_and_no_other()
    {
        var stick = new StickSilence();
        stick.Seen(At(20, 1));
        stick.Order(steers: false);
        Assert.IsFalse(Hears(stick, 20, 1), "pushed before the order");
        stick = new();
        Assert.IsTrue(Hears(stick, 20, 1));
        stick.Seen(default);
        stick.Order(steers: false);
        Assert.IsTrue(Hears(stick, 20, 1), "pushed after it");
    }

    [TestMethod]
    public void A_push_is_later_than_what_the_game_repeats_in_its_first_frame()
    {
        var stick = new StickSilence();
        stick.Heard(default, 0);
        Assert.IsTrue(Hears(stick, 20, 1));
        stick.Order(steers: false);
        Assert.IsTrue(Hears(stick, 20, 1));
        stick.Order(steers: false);
        Assert.IsTrue(stick.Silent, "from the next frame on every order counts");
        Assert.IsTrue(Hears(stick, 110, 1), "turned");
        stick.Order(steers: false);
        Assert.IsFalse(stick.Silent, "a turn that wakes it is a push that begins");
    }
}
