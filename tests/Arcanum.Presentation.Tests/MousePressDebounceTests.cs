using Arcanum.Presentation;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

[TestClass]
public sealed class MousePressDebounceTests
{
    private const int Left = 0, Right = 1, Middle = 2;

    [TestMethod]
    public void A_second_press_without_a_release_is_a_duplicate_whatever_the_time()
    {
        var d = new MousePressDebounce();
        Assert.IsFalse(d.IsDuplicate(Left, true, 1));
        Assert.IsTrue(d.IsDuplicate(Left, true, 2));
        Assert.IsTrue(d.IsDuplicate(Left, true, 3));
    }

    [TestMethod]
    public void A_press_after_a_release_passes_however_close_so_two_real_clicks_in_a_hitch_frame_both_pass()
    {
        var d = new MousePressDebounce();
        Assert.IsFalse(d.IsDuplicate(Left, true, 1));
        Assert.IsFalse(d.IsDuplicate(Left, false, 2));
        Assert.IsFalse(d.IsDuplicate(Left, true, 3));
        Assert.IsFalse(d.IsDuplicate(Left, false, 4));
    }

    [TestMethod]
    public void A_second_release_is_a_duplicate_but_the_first_release_of_an_unknown_state_passes()
    {
        var d = new MousePressDebounce();
        Assert.IsFalse(d.IsDuplicate(Right, false, 1), "state unknown: a release whose press never reached the guard is kept");
        Assert.IsTrue(d.IsDuplicate(Right, false, 2));
        Assert.IsFalse(d.IsDuplicate(Right, true, 3));
        Assert.IsFalse(d.IsDuplicate(Right, false, 4));
    }

    [TestMethod]
    public void Buttons_are_independent_and_one_event_gets_one_verdict()
    {
        var d = new MousePressDebounce();
        Assert.IsFalse(d.IsDuplicate(Left, true, 1));
        Assert.IsFalse(d.IsDuplicate(Middle, true, 2));
        Assert.IsTrue(d.IsDuplicate(Left, true, 3));
        Assert.IsTrue(d.IsDuplicate(Left, true, 3), "the same event asked again (another node) gets the same verdict");
        Assert.IsFalse(d.IsDuplicate(Middle, false, 4));
        Assert.IsFalse(d.IsDuplicate(Middle, false, 4), "a passed event stays passed when asked again");
    }

    [TestMethod]
    public void Reset_forgets_a_held_button_so_a_press_after_a_lost_release_passes()
    {
        var d = new MousePressDebounce();
        Assert.IsFalse(d.IsDuplicate(Left, true, 1));
        d.Reset();
        Assert.IsFalse(d.IsDuplicate(Left, true, 2));
        Assert.IsTrue(d.IsDuplicate(Left, true, 3));
    }

    [TestMethod]
    public void Releases_of_left_and_right_are_independent_and_event_id_zero_is_never_cached()
    {
        var d = new MousePressDebounce();
        Assert.IsFalse(d.IsDuplicate(Left, false, 1));
        Assert.IsFalse(d.IsDuplicate(Right, false, 2));
        Assert.IsTrue(d.IsDuplicate(Left, false, 3));
        Assert.IsFalse(d.IsDuplicate(Middle, true, 0));
        Assert.IsTrue(d.IsDuplicate(Middle, true, 0), "id 0 asks again each time: the state decides");
    }
}
