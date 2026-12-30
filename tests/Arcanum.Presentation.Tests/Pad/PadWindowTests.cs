using Arcanum.Presentation.Pad;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests.Pad;

/// <summary>When the picture follows the device in hand.</summary>
[TestClass]
public sealed class PadWindowTests
{
    [TestMethod]
    public void The_picture_follows_a_device_that_stays_in_hand()
    {
        var window = new PadWindow();
        window.Update(true, 10);
        window.Update(true, 10 + PadWindow.Settles - .01);
        Assert.IsFalse(window.Whole);
        window.Update(true, 10 + PadWindow.Settles);
        Assert.IsTrue(window.Whole);
        window.Update(false, 20);
        Assert.IsTrue(window.Whole);
        window.Update(false, 20 + PadWindow.Settles);
        Assert.IsFalse(window.Whole);
    }

    [TestMethod]
    public void Two_devices_touched_in_turn_change_nothing()
    {
        var window = new PadWindow();
        for (var turn = 0; turn < 40; turn++)
        {
            window.Update(turn % 2 == 0, turn * .5);
            window.Update(turn % 2 == 0, turn * .5 + .45);
            Assert.IsFalse(window.Whole, $"turn {turn}");
        }
    }

    [TestMethod]
    public void A_clock_that_went_back_starts_the_delay_again()
    {
        var window = new PadWindow();
        window.Update(true, 100);
        window.Update(true, 1);
        Assert.IsFalse(window.Whole);
        window.Update(true, 1 + PadWindow.Settles);
        Assert.IsTrue(window.Whole);
    }
}
