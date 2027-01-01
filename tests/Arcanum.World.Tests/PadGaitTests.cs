using Arcanum.Input;
using GamepadLab.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>The gait the left stick chooses, and what the world's input gets of the pad while its interface plays.</summary>
[TestClass]
public sealed class PadGaitTests
{
    [TestMethod]
    public void A_push_runs_beyond_the_border_and_a_hand_on_it_does_not_flicker()
    {
        var gait = new PadGait();
        foreach (var (tilt, runs) in new[] { (.1, false), (.75, false), (.79, false), (.8, true), (.78, true), (.81, true), (.7, true), (.69, false), (.78, false), (1, true), (0, false), (.75, false), (double.NaN, false) })
            Assert.AreEqual(runs, gait.Runs(tilt, PadGaitChoice.Tilt), tilt.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    [TestMethod]
    public void A_quick_push_runs_a_little_earlier_and_a_quick_way_back_keeps_the_run()
    {
        // Frames of a sixtieth of a second: 3 whole pushes a second are .05 each.
        static void Plays(params (double Tilt, bool Runs)[] frames)
        {
            var gait = new PadGait();
            foreach (var (tilt, runs) in frames)
                Assert.AreEqual(runs, gait.Runs(tilt, PadGaitChoice.Tilt, 1d / 60), $"{tilt} of {string.Join(" ", frames)}");
        }
        Plays((.3, false), (.69, false), (.75, true), (.9, true));
        Plays((.4, false), (.75, true), (.75, true), (.75, false), (.79, false));
        Plays((.68, false), (.71, false), (.74, false), (.77, false));
        Plays((.5, false), (.5, false), (.5, false), (.78, false), (.72, false), (.79, false));
        Plays((1, true), (.6, true), (.2, true), (0, false), (.5, false));
        Plays((1, true), (.6, true), (.6, true), (.6, false), (.5, false));
        Plays((1, true), (.97, true), (.72, true), (.69, false));
    }

    [TestMethod]
    public void With_the_switch_the_tilt_chooses_nothing_and_a_press_does()
    {
        var gait = new PadGait();
        Assert.IsFalse(gait.Runs(1, PadGaitChoice.Switch));
        gait.Switch();
        Assert.IsTrue(gait.Runs(.1, PadGaitChoice.Switch));
        Assert.IsTrue(gait.Runs(0, PadGaitChoice.Switch), "it stays when the stick is let go");
        gait.Switch();
        Assert.IsFalse(gait.Runs(1, PadGaitChoice.Switch));
        gait.Switch();
        gait.Runs(0, PadGaitChoice.Tilt);
        Assert.IsFalse(gait.Runs(0, PadGaitChoice.Switch), "the other choice forgets the switch");
    }

    // The lightest push that moves the hero has a gait of its own, before any prompt shows the pad.
    [TestMethod]
    public void A_stick_that_moves_the_hero_chooses_the_gait_by_the_line_Controls_alone()
    {
        var gait = new PadGait();
        var direct = new ControlSchemeSettings();
        Assert.AreEqual(false, gait.Chosen(.01, direct));
        Assert.AreEqual(true, gait.Chosen(1, direct));
        Assert.IsNull(gait.Chosen(0, direct), "a stick at rest leaves it to the option");
        Assert.AreEqual(false, gait.Chosen(.75, direct), "and forgets that it ran");
        Assert.IsNull(gait.Chosen(1, new(ControlChoice.Original)));
    }

    [TestMethod]
    [DataRow(ControlChoice.Gamepad, ActiveDevice.Pad, true)]
    [DataRow(ControlChoice.Gamepad, ActiveDevice.KeyboardMouse, false)]
    [DataRow(ControlChoice.Original, ActiveDevice.Pad, false)]
    public void The_triggers_zoom_unless_the_interface_of_the_pad_plays(ControlChoice choice, ActiveDevice device, bool plays)
    {
        var foundation = new ControllerFoundation(_ => default, settings: new(choice));
        foundation.Observe(DeviceSignal.PadButton(1, 4)); foundation.Update(1.3);
        if (device == ActiveDevice.KeyboardMouse) { foundation.Observe(DeviceSignal.Key(5)); foundation.Update(5.3); }
        Assert.AreEqual(device, foundation.Device);
        Assert.AreEqual(plays, foundation.PadInterfacePlays);
        Assert.AreEqual(!plays, foundation.Tune(new()).TriggersZoom);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(5)]
    [DataRow(10)]
    public void The_tilt_goes_from_the_deadzone_to_the_edge_whatever_the_speed_of_the_stick(int speed)
    {
        var foundation = new ControllerFoundation(_ => default, settings: new ControlSchemeSettings { Preferences = new() { LeftStick = new(5, speed) } });
        var context = foundation.Tune(new());
        double Tilt(double x, InputContext how)
        {
            var reducer = new InputStateReducer();
            reducer.SetStartupDevices([3]);
            return reducer.Reduce(new RawInputFrame(3, new Vec2(x, 0)), how).StickTilt;
        }
        Assert.AreEqual(0, Tilt(.2, context));
        Assert.AreEqual(.5, Tilt(.6, context), 1e-9);
        Assert.AreEqual(1, Tilt(1, context), 1e-9);
        Assert.AreEqual(0, Tilt(1, context with { Modal = true }));
        Assert.AreEqual(0, Tilt(1, context with { Modal = true, ScrollUnderModal = true }));
    }
}
