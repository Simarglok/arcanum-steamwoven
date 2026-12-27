using Arcanum.Input;
using GamepadLab.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>The pad's steps through a window (concept §0.5): neighbours, sections, and the place that outlives a redraw.</summary>
[TestClass]
public sealed class FocusMapTests
{
    private static FocusTarget At(string id, double x, double y, double width = 10, double height = 10, string section = "a") => new(id, section, new(x, y, width, height));

    // Rows of 20: a b c / d - f, and g beside the line of all, in another section.
    private static FocusMap Map() => new([At("a", 0, 0), At("b", 20, 0), At("c", 40, 0), At("d", 0, 20), At("f", 40, 20), At("g", 80, 45, section: "b")]);

    [TestMethod]
    [DataRow("a", FocusDirection.Right, "b")]
    [DataRow("c", FocusDirection.Left, "b")]
    [DataRow("a", FocusDirection.Down, "d")]
    [DataRow("d", FocusDirection.Right, "f", DisplayName = "over a gap in the row")]
    [DataRow("b", FocusDirection.Down, "d", DisplayName = "beside the line when nothing lies in it, the first of two as near")]
    [DataRow("f", FocusDirection.Up, "c")]
    [DataRow("f", FocusDirection.Right, "g", DisplayName = "another section only when its own has none")]
    [DataRow("a", FocusDirection.Left, null)]
    [DataRow("a", FocusDirection.Up, null)]
    [DataRow("g", FocusDirection.Down, null)]
    public void AStepGoesToTheNearestTargetInLine(string from, FocusDirection direction, string? to)
    {
        var map = Map();
        Assert.AreEqual(to, map.Neighbour(map.Find(from)!, direction)?.Id);
    }

    [TestMethod]
    public void RegionsThatOnlyTouchAreNotInLine()
    {
        var map = new FocusMap([At("a", 0, 0), At("under", 10, 10), At("far", 50, 0)]);
        Assert.AreEqual("far", map.Neighbour(map.Find("a")!, FocusDirection.Right)?.Id);
    }

    [TestMethod]
    public void ATargetIsDeclaredOnceAndHasAnArea()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new FocusMap([At("a", 0, 0), At("a", 20, 0)]));
        Assert.ThrowsExactly<ArgumentException>(() => new FocusMap([At("a", 0, 0, width: 0)]));
    }

    [TestMethod]
    public void ThePlaceOutlivesARedraw()
    {
        var pad = new FocusNavigator();
        pad.Show(Map());
        Assert.AreEqual("a", pad.Current!.Id, "a window starts at its first target");
        Assert.IsTrue(pad.Move(FocusDirection.Right));
        pad.Show(new([At("a", 0, 0), At("b", 60, 0)]));
        Assert.AreEqual(("b", 60d), (pad.Current.Id, pad.Current.Rect.X), "the same target at its new place");
        pad.Show(new([At("a", 0, 0), At("x", 50, 0), At("y", 62, 0, section: "b")]));
        Assert.AreEqual("x", pad.Current.Id, "a target that is gone leaves the focus to the nearest one of its section");
        pad.Show(FocusMap.Empty);
        Assert.IsNull(pad.Current);
    }

    [TestMethod]
    public void TheShouldersGoRoundTheSectionsAndComeBackToTheirLastPlace()
    {
        var pad = new FocusNavigator();
        pad.Show(Map());
        pad.Move(FocusDirection.Right);
        Assert.IsTrue(pad.ChangeSection(1));
        Assert.AreEqual("g", pad.Current!.Id);
        Assert.IsTrue(pad.ChangeSection(1));
        Assert.AreEqual("b", pad.Current.Id);
        Assert.IsTrue(pad.ChangeSection(-1));
        Assert.AreEqual("g", pad.Current.Id);
        pad.Show(new([At("only", 0, 0)]));
        Assert.IsFalse(pad.ChangeSection(1));
    }

    private static IntentFrame Pad(int down = 0, int side = 0, Vec2 stick = default, bool confirm = false, bool cancel = false, bool inspect = false, bool previous = false, bool next = false, int device = 0) =>
        new(default, default, confirm, cancel, inspect, previous, next, false, false, down, 0, InputMethod.Gamepad, true, "test") { MenuSide = side, MenuStick = stick, SourceDeviceId = device };

    [TestMethod]
    public void AHeldDirectionStepsAgainAfterTheDelay()
    {
        var input = new FocusInput(new(RepeatDelay: .4, RepeatInterval: .1));
        var steps = new List<int>();
        for (var frame = 0; frame <= 40; frame++)
            if (input.Read(Pad(down: 1), frame / 60d).Count > 0) steps.Add(frame);
        CollectionAssert.AreEqual(new[] { 0, 24, 30, 36 }, steps, "at once, after 0.4 s, then every 0.1 s");
    }

    [TestMethod]
    [DataRow(0, -1, 0d, 0d, FocusCommand.Left)]
    [DataRow(0, 1, 0d, 0d, FocusCommand.Right)]
    [DataRow(-1, 0, 0d, 0d, FocusCommand.Up)]
    [DataRow(1, 0, 0d, 0d, FocusCommand.Down)]
    [DataRow(0, 0, .9, .3, FocusCommand.Right)]
    [DataRow(0, 0, -.9, .3, FocusCommand.Left)]
    [DataRow(0, 0, .3, -.9, FocusCommand.Up)]
    [DataRow(0, 0, .5, .5, null, DisplayName = "the stick is not far enough")]
    [DataRow(1, 0, .9, 0d, FocusCommand.Down, DisplayName = "the D-pad before the stick")]
    public void ADirectionIsOneStep(int down, int side, double x, double y, FocusCommand? expected)
    {
        var commands = new FocusInput().Read(Pad(down, side, new(x, y)), 0);
        Assert.AreEqual(expected, commands.Count == 0 ? null : commands.Single());
    }

    [TestMethod]
    public void TheStickThatTremblesAtTheEdgeStepsOnce()
    {
        var input = new FocusInput();
        Assert.AreEqual(1, input.Read(Pad(stick: new(.61, 0)), 0).Count);
        Assert.AreEqual(0, input.Read(Pad(stick: new(.55, 0)), .02).Count);
        Assert.AreEqual(0, input.Read(Pad(stick: new(.61, 0)), .04).Count);
        Assert.AreEqual(0, input.Read(Pad(stick: new(.3, 0)), .06).Count);
        Assert.AreEqual(1, input.Read(Pad(stick: new(.61, 0)), .08).Count);
    }

    [TestMethod]
    public void AStickThatMovesThePointerTakesNoStep()
    {
        Assert.AreEqual(0, new FocusInput().Read(Pad(stick: new(1, 0)), 0, stick: false).Count);
        Assert.AreEqual(1, new FocusInput().Read(Pad(side: 1), 0, stick: false).Count);
    }

    [TestMethod]
    public void ADirectionHeldFromBeforeTheWindowDoesNothingUntilItIsLetGo()
    {
        var input = new FocusInput();
        input.Reset();
        Assert.AreEqual(0, input.Read(Pad(down: 1), 0).Count);
        Assert.AreEqual(0, input.Read(Pad(down: 1), 1).Count);
        Assert.AreEqual(0, input.Read(Pad(), 1.02).Count);
        Assert.AreEqual(1, input.Read(Pad(down: 1), 1.04).Count);
    }

    [TestMethod]
    public void TheKeyboardsFramesEndNoHold()
    {
        var input = new FocusInput();
        Assert.AreEqual(1, input.Read(Pad(down: 1), 0).Count);
        Assert.AreEqual(0, input.Read(Pad(device: -1), .01).Count);
        Assert.AreEqual(0, input.Read(Pad(down: 1), .02).Count);
    }

    [TestMethod]
    [DataRow(ControllerButtons.DpadLeft, -1)]
    [DataRow(ControllerButtons.DpadRight, 1)]
    [DataRow(ControllerButtons.None, 0)]
    public void TheReducerPassesTheSideAndTheStickToAModalWindow(ControllerButtons buttons, int side)
    {
        var reducer = new InputStateReducer();
        reducer.SetStartupDevices([3]);
        var intent = reducer.Reduce(new RawInputFrame(3, new(.7, -.1)) { ControllerButtons = buttons }, new InputContext(Modal: true));
        Assert.AreEqual((side, new Vec2(.7, -.1), default(Vec2), 3), (intent.MenuSide, intent.MenuStick, intent.Movement, intent.SourceDeviceId));
    }

    [TestMethod]
    public void TheButtonsAreCommands()
    {
        var input = new FocusInput();
        CollectionAssert.AreEqual(new[] { FocusCommand.Press }, input.Read(Pad(confirm: true), 0).ToArray());
        CollectionAssert.AreEqual(new[] { FocusCommand.Secondary }, input.Read(Pad(inspect: true), 0).ToArray());
        CollectionAssert.AreEqual(new[] { FocusCommand.PreviousSection }, input.Read(Pad(previous: true), 0).ToArray());
        CollectionAssert.AreEqual(new[] { FocusCommand.NextSection }, input.Read(Pad(next: true), 0).ToArray());
        CollectionAssert.AreEqual(new[] { FocusCommand.Back }, input.Read(Pad(cancel: true, confirm: true), 0).ToArray(), "back goes alone");
    }
}
