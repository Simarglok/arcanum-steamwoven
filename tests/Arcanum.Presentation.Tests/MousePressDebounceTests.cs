using Arcanum.Presentation;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

[TestClass]
public sealed class MousePressDebounceTests
{
    [TestMethod]
    public void A_press_within_twenty_milliseconds_of_the_last_accepted_one_is_a_duplicate()
    {
        var d = new MousePressDebounce();
        Assert.IsFalse(d.IsDuplicate("Left", 1_000_000));
        Assert.IsTrue(d.IsDuplicate("Left", 1_007_600));
        Assert.IsTrue(d.IsDuplicate("Left", 1_019_900), "measured against the accepted press, not the dropped one");
        Assert.IsFalse(d.IsDuplicate("Left", 1_020_000));
    }

    [TestMethod]
    public void A_real_double_click_and_other_buttons_pass()
    {
        var d = new MousePressDebounce();
        Assert.IsFalse(d.IsDuplicate("Left", 1_000_000));
        Assert.IsFalse(d.IsDuplicate("Right", 1_002_000));
        Assert.IsFalse(d.IsDuplicate("Left", 1_080_000));
    }
}
