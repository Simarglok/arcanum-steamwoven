using Arcanum.Input;
using Arcanum.Presentation.Pad;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests.Pad;

/// <summary>The two sticks pressed in the world, without a target.</summary>
[TestClass]
public sealed class PadWorldSticksTests
{
    private sealed class World : IPadWorldHost
    {
        public List<string> Done { get; } = [];
        public PadGait Gait { get; } = new();
        public PadGaitChoice Choice { get; set; }
        public void Prowl() => Done.Add("prowl");
        public void NextZoom() => Done.Add("zoom");
        public void CentreView() => Done.Add("centre");
        public bool WeaponReady => false;
        public bool MayTurnWeapon => false;
        public void TurnWeapon() => Done.Add("weapon");
        public PadStack Stack() => new(PadOriginalPage.Pages(() => Done.Add("leave"), null, new PadWorldPage(new PadWorldPageTests.Port { Target = null }, this, Gait, () => Choice)));
    }

    [TestMethod]
    public void The_sticks_pressed_prowl_zoom_and_centre()
    {
        var world = new World();
        var pad = new PadDriver(world.Stack());
        pad.Wait(.1).Press(ControllerButtons.L3, ControllerButtons.R3);
        CollectionAssert.AreEqual(new[] { "prowl", "zoom" }, world.Done);
        pad.Hold(ControllerButtons.R3, .6);
        CollectionAssert.AreEqual(new[] { "prowl", "zoom", "centre" }, world.Done, "held it centres and does not zoom at the release");
    }

    [TestMethod]
    public void With_the_switch_the_left_stick_changes_the_gait_and_does_not_prowl()
    {
        var world = new World { Choice = PadGaitChoice.Switch };
        new PadDriver(world.Stack()).Wait(.1).Press(ControllerButtons.L3);
        Assert.AreEqual(0, world.Done.Count);
        Assert.IsTrue(world.Gait.Runs(.3, PadGaitChoice.Switch));
    }

    [TestMethod]
    public void With_holds_on_toggle_a_press_of_the_right_stick_zooms_at_once()
    {
        var world = new World();
        new PadDriver(world.Stack(), PadHoldMode.Toggle).Wait(.1).Hold(ControllerButtons.R3, .6);
        CollectionAssert.AreEqual(new[] { "zoom" }, world.Done);
    }

    [TestMethod]
    public void The_other_buttons_do_nothing_and_no_prompt_names_the_sticks()
    {
        var world = new World();
        var pad = new PadDriver(world.Stack());
        pad.Wait(.1).Press(ControllerButtons.A, ControllerButtons.B, ControllerButtons.X, ControllerButtons.Y);
        Assert.AreEqual(0, world.Done.Count);
        Assert.AreEqual("", pad.Prompts);
    }

    [TestMethod]
    public void A_window_over_the_world_takes_the_sticks_away()
    {
        var world = new World();
        var pad = new PadDriver(world.Stack());
        pad.Stack.Follow(PadPages.OutsidePanel);
        pad.Wait(.1).Press(ControllerButtons.L3, ControllerButtons.R3);
        Assert.AreEqual(0, world.Done.Count);
    }
}
