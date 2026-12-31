using Arcanum.Input;
using GamepadLab.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>What must rest before the world listens to the pad again: after a break the game made a stick still held goes on, a button does not.</summary>
[TestClass]
public sealed class HeldStickRestTests
{
    private const int Pad = 3;
    private static readonly InputContext Context = new(Delta: .05, AdvanceTime: true) { WorldZoomEnabled = true };
    private static RawInputFrame Stick(double x) => new(Pad, new(x, 0));

    private static InputStateReducer Walking()
    {
        var reducer = new InputStateReducer(); reducer.SetStartupDevices([Pad]);
        Assert.IsTrue(reducer.Reduce(Stick(1), Context).Movement.Length > 0);
        return reducer;
    }

    // The frames until the stick moves him, at most ten.
    private static int FramesToMove(InputStateReducer reducer, RawInputFrame raw)
    {
        for (var i = 1; i <= 10; i++) if (reducer.Reduce(raw, Context).Movement.Length > 0) return i;
        return -1;
    }

    [TestMethod]
    public void A_stick_held_through_a_moved_window_walks_on_after_two_frames()
    {
        var reducer = Walking();
        reducer.Quarantine(sticksGoOn: true);
        Assert.IsFalse(reducer.SticksMustRest);
        Assert.IsFalse(reducer.MustRest(Stick(1), Context));
        Assert.AreEqual(3, FramesToMove(reducer, Stick(1)));
    }

    [TestMethod]
    public void A_button_held_with_it_must_still_be_let_go()
    {
        var reducer = Walking();
        reducer.Quarantine(sticksGoOn: true);
        var pressed = Stick(1) with { Confirm = true };
        Assert.IsTrue(reducer.MustRest(pressed, Context));
        Assert.AreEqual(-1, FramesToMove(reducer, pressed));
        Assert.AreEqual(3, FramesToMove(reducer, Stick(1)), "the stick is still held");
    }

    [TestMethod]
    public void After_another_device_or_its_settings_the_stick_must_rest()
    {
        var reducer = Walking();
        reducer.Quarantine();
        reducer.Quarantine(sticksGoOn: true);
        Assert.IsTrue(reducer.SticksMustRest && reducer.MustRest(Stick(1), Context), "a later break does not lift it");
        Assert.AreEqual(-1, FramesToMove(reducer, Stick(1)));
        reducer.Reduce(Stick(0), Context); reducer.Reduce(Stick(0), Context);
        Assert.AreEqual(1, FramesToMove(reducer, Stick(1)));
        reducer.Quarantine(sticksGoOn: true);
        Assert.AreEqual(3, FramesToMove(reducer, Stick(1)), "and the rest settled it");
    }

    [TestMethod]
    public void The_window_that_comes_back_to_the_front_lets_the_stick_go_on()
    {
        var reducer = Walking();
        reducer.FocusChanged(false);
        reducer.Reduce(Stick(1) with { Focused = false }, Context);
        reducer.FocusChanged(true);
        Assert.AreEqual(3, FramesToMove(reducer, Stick(1)));
    }
}
