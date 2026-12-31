using Arcanum.Input;
using static Arcanum.Input.ControllerButtons;

namespace Arcanum.Presentation.Tests.Pad;

/// <summary>The steps of <see cref="PadSteps"/> while a thumb rolls over the D-pad and two directions are down at once.</summary>
[TestClass]
public sealed class PadStepsTests
{
    private const ControllerButtons All = DpadUp | DpadDown | DpadLeft | DpadRight;

    // One state for each frame of the client, a sixtieth of a second long.
    private static string Steps(PadSteps steps, params (ControllerButtons Down, int Frames)[] states)
    {
        var given = new List<string>();
        foreach (var (down, frames) in states)
            for (var i = 0; i < frames; i++)
                if (steps.Update(new PadFrame(down, 0, 0), All, stick: true, 1d / 60, out var again) is var step and not PadDirection.None) given.Add(step + (again ? "+" : ""));
        return string.Join(" ", given);
    }

    private static PadSteps Fresh() { var steps = new PadSteps(); Steps(steps, (None, 1)); return steps; }

    [TestMethod]
    [DataRow(DpadDown, DpadRight, "Down Right")]
    [DataRow(DpadRight, DpadDown, "Right Down")]
    [DataRow(DpadLeft, DpadRight, "Left Right")]
    [DataRow(DpadUp, DpadLeft, "Up Left")]
    public void EachPressOfARollIsOneStep(ControllerButtons first, ControllerButtons second, string expected)
    {
        Assert.AreEqual(expected, Steps(Fresh(), (first, 3), (first | second, 3), (second, 3), (None, 2)), "the first is let go first");
        Assert.AreEqual(expected, Steps(Fresh(), (first, 3), (first | second, 3), (first, 3), (None, 2)), "the second is let go first");
    }

    [TestMethod]
    public void ADirectionStillHeldRepeatsAnewAfterTheOtherIsLetGo()
    {
        Assert.AreEqual("Down Right Down+", Steps(Fresh(), (DpadDown, 3), (DpadDown | DpadRight, 3), (DpadDown, 26)));
        Assert.AreEqual("Down Right Right+", Steps(Fresh(), (DpadDown, 3), (DpadDown | DpadRight, 26)), "the newer one repeats while both are down");
    }

    [TestMethod]
    public void ARollBackAndForthLosesNothing() =>
        Assert.AreEqual("Down Right Right Right", Steps(Fresh(), (DpadDown, 2), (DpadDown | DpadRight, 2), (DpadDown, 2), (DpadDown | DpadRight, 2), (DpadDown, 2), (DpadDown | DpadRight, 2), (None, 1)));

    [TestMethod]
    public void WhatWasHeldOverAChangeOfTheLayerStaysQuietUntilItIsLetGo()
    {
        var steps = Fresh();
        Steps(steps, (DpadDown, 2)); steps.Drop();
        Assert.AreEqual("", Steps(steps, (DpadDown, 40), (DpadDown | DpadRight, 2)));
        Assert.AreEqual("Right", Steps(steps, (None, 1), (DpadRight, 2)));
    }
}
